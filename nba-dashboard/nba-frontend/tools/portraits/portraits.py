"""Prints newsprint portraits for the site. See README.md in this folder.

  portraits.py add    --photos DIR --preview OUT.jpg ID [ID ...]   print and register players
  portraits.py remove ID [ID ...]                                  go back to the jersey
  portraits.py jersey                                              reprint the two blank jerseys

DIR holds manifest.json, wide/<id>.jpg and, to pick the right face in a group, crops/<id>.webp.
"""
import argparse, json, os, re, shutil, subprocess, sys, tempfile, urllib.request
from concurrent.futures import ProcessPoolExecutor
from multiprocessing import get_context
from pathlib import Path

import cv2
import numpy as np
from PIL import Image

HERE = Path(__file__).resolve().parent
SRC = HERE.parents[1] / "src"
IMAGES = SRC / "assets" / "portraits"
RECORDS = SRC / "data" / "portraits.json"
MODELS = HERE / "models"
SEG = ("isnet-general-use.onnx", "https://github.com/danielgatis/rembg/releases/download/v0.0.0/isnet-general-use.onnx")
FACE = ("face_landmarker.task", "https://storage.googleapis.com/mediapipe-models/face_landmarker/face_landmarker/float16/1/face_landmarker.task")

N = 900        # working size
SIZE = 640     # published size
PITCH = 7.5    # distance between dots
CHIN = 0.53    # how far down the frame the chin sits
HEIGHT = 0.30  # face height as a share of the frame
PAPER, INK = np.array([250, 247, 239]), np.array([32, 30, 25])


def model(entry):
    name, url = entry
    path = MODELS / name
    if not path.exists():
        MODELS.mkdir(exist_ok=True)
        part = path.with_suffix(".part")
        urllib.request.urlretrieve(url, part)
        part.rename(path)
    return str(path)


def landmarks(folder, ids):
    """Finds the player's face. With several faces, takes the one that matches the tight crop."""
    import mediapipe as mp
    from mediapipe.tasks.python import BaseOptions, vision
    finder = vision.FaceLandmarker.create_from_options(vision.FaceLandmarkerOptions(
        base_options=BaseOptions(model_asset_path=model(FACE)), num_faces=6,
        min_face_detection_confidence=0.3, min_face_presence_confidence=0.3))

    def faces(path):
        image = cv2.imread(str(path)) if path.exists() else None
        if image is None:
            return None, []
        h, w = image.shape[:2]
        found = finder.detect(mp.Image(image_format=mp.ImageFormat.SRGB, data=cv2.cvtColor(image, cv2.COLOR_BGR2RGB)))
        return cv2.cvtColor(image, cv2.COLOR_BGR2GRAY), [np.array([[p.x * w, p.y * h] for p in face]) for face in found.face_landmarks]

    def patch(gray, points):
        x0, y0, x1, y1 = [int(max(0, v)) for v in (*points.min(0), *points.max(0))]
        return cv2.resize(gray[y0:y1, x0:x1], (48, 64), interpolation=cv2.INTER_AREA).astype("f4").ravel()

    result = {}
    for key in ids:
        gray, found = faces(folder / "wide" / f"{key}.jpg")
        crop, known = faces(folder / "crops" / f"{key}.webp")
        if not found:
            result[key] = None
            continue
        h, w = gray.shape
        if known:
            target = patch(crop, max(known, key=lambda p: np.ptp(p[:, 1])))
            score = lambda p: np.corrcoef(patch(gray, p), target)[0, 1]
        else:
            score = lambda p: (np.ptp(p[:, 1]) - 0.3 * np.hypot(*(p.mean(0) - [w / 2, h * 0.4]))) / h
        p = max(found, key=score)
        result[key] = dict(box=[*p.min(0), *p.max(0)], eyes=[p[33], p[263]], chin=p[152], top=p[10], match=float(score(p)) if known else None)
    return result


def cutout(session, image):
    h, w = image.shape[:2]
    x = cv2.resize(image, (1024, 1024), interpolation=cv2.INTER_CUBIC)[:, :, ::-1].astype("f4") / 255 - 0.5
    m = session.run(None, {session.get_inputs()[0].name: x.transpose(2, 0, 1)[None]})[0][0, 0]
    m = (m - m.min()) / (np.ptp(m) + 1e-6)
    return (cv2.resize(m, (w, h)) * 255).astype("u1")


def dots(shape=N):
    yy, xx = np.mgrid[0:shape, 0:shape].astype("f4")
    t = np.pi / 4
    u = (xx * np.cos(t) + yy * np.sin(t)) * 2 * np.pi / PITCH
    v = (-xx * np.sin(t) + yy * np.cos(t)) * 2 * np.pi / PITCH
    return (np.cos(u) + np.cos(v)) / 4 + 0.5


def layers(tone, alpha):
    """Black dots, and the shadow plate that lets the team color through, printed slightly off register."""
    ink = np.clip((dots() - tone * 1.06 + 0.03) * 7 + 0.5, 0, 1)
    spot = np.clip((0.50 - cv2.GaussianBlur(tone, (0, 0), 4)) * 9 + 0.5, 0, 1) * alpha
    return ink, cv2.warpAffine(spot, np.float32([[1, 0, -6], [0, 1, 5]]), (N, N))


def save(path, ink, spot, alpha):
    """One picture: opaque paper and ink, see-through wherever the team color belongs."""
    see = (alpha * (1 - spot * (1 - ink))).astype("f4")
    small = cv2.resize(see, (SIZE, SIZE), interpolation=cv2.INTER_AREA)
    black = cv2.resize((ink * see).astype("f4"), (SIZE, SIZE), interpolation=cv2.INTER_AREA) / np.maximum(small, 1e-3)
    black = np.clip(black, 0, 1)[..., None]
    rgba = np.dstack([PAPER * (1 - black) + INK * black, small * 255]).round().astype("u1")
    path.parent.mkdir(parents=True, exist_ok=True)
    Image.fromarray(rgba).save(path, "WEBP", method=6, quality=40, alpha_quality=40)


def portrait(job):
    source, mask, found, out = job
    cv2.setNumThreads(1)
    image = cv2.imread(str(source))
    h, w = image.shape[:2]
    chin, top, box = np.array(found["chin"]), np.array(found["top"]), found["box"]
    left, right = np.array(found["eyes"])
    # Same face size, same chin line, level eyes for everyone.
    scale = float(HEIGHT * N / max(np.hypot(*(chin - top)), (box[3] - box[1]) * 0.97))
    angle = float(np.clip(np.degrees(np.arctan2(right[1] - left[1], right[0] - left[0])), -12, 12))
    cx = float(0.4 * (left[0] + right[0]) / 2 + 0.6 * (box[0] + box[2]) / 2)
    M = cv2.getRotationMatrix2D((cx, float(chin[1])), angle, scale)
    M[:, 2] += [N / 2 - cx, CHIN * N - chin[1]]
    warp = lambda x: cv2.warpAffine(x, M, (N, N), flags=cv2.INTER_CUBIC, borderMode=cv2.BORDER_REPLICATE)
    g, alpha = warp(image), warp(mask).astype("f4") / 255
    # Where the photo runs out, the print fades away in dots.
    inside = cv2.warpAffine(np.ones((h, w), "u1"), M, (N, N), flags=cv2.INTER_NEAREST)
    edge = cv2.distanceTransform(cv2.copyMakeBorder(inside, 1, 1, 1, 1, cv2.BORDER_REPLICATE), cv2.DIST_L2, 3)[1:-1, 1:-1]
    fade = np.clip(edge / 70, 0, 1) if inside.min() == 0 else np.ones((N, N), "f4")
    alpha = np.clip((cv2.GaussianBlur(alpha, (0, 0), 4) - 0.5) * 6 + 0.35, 0, 1)
    # Keep only the piece that holds the face.
    _, labels, _, _ = cv2.connectedComponentsWithStats((alpha > 0.6).astype("u1"))
    fy = int(CHIN * N - 0.45 * HEIGHT * N)
    if labels[fy, N // 2]:
        alpha = alpha * (labels == labels[fy, N // 2])
    face = np.zeros((N, N), "u1")
    cv2.ellipse(face, (N // 2, fy), (int(0.30 * HEIGHT * N), int(0.42 * HEIGHT * N)), 0, 0, 360, 1, -1)
    # Same contrast for everyone. The middle tone keeps some of the original light or dark.
    light = cv2.cvtColor(cv2.bilateralFilter(g, 9, 18, 7), cv2.COLOR_BGR2LAB)[..., 0]
    middle = np.median(light[face > 0])
    l = cv2.createCLAHE(1.6, (4, 4)).apply(light).astype("f4")
    q5, qm, q95 = np.percentile(l[face > 0], [3, 50, 97])
    n = np.clip((l - q5) / (q95 - q5 + 1e-3), 0, 1)
    n = n ** (np.log(0.56 + 0.16 * np.clip((middle - 70) / 110, 0, 1)) / np.log(np.clip((qm - q5) / (q95 - q5), 0.2, 0.9)))
    n = n + 0.75 * (n - cv2.GaussianBlur(n, (0, 0), 7))
    n = np.clip(n * 0.95 + 0.06, 0, 1).astype("f4")
    alpha = np.where(fade < 1, np.clip((dots() - (1 - fade) * 1.15 + 0.1) * 7 + 0.5, 0, 1), 1) * alpha
    ink, spot = layers(n, alpha)
    save(Path(out), ink * (alpha > 0.5), spot, alpha)


def record(entry):
    """The credit the site prints beside the picture."""
    author = re.fullmatch(r"Photo: (.+), " + re.escape(entry["licence"]) + r", via Wikimedia Commons.*", entry["credit"])
    if not author or not entry["sourceUrl"].startswith("https://commons.wikimedia.org/"):
        raise SystemExit(f"{entry['name']}: the credit or source link is not in the expected form")
    licence = "CC0 1.0" if entry["licence"] == "CC0" else entry["licence"]
    return dict(name=entry["name"], author=author[1], year=entry.get("photoYear"), licence=licence,
                licenceUrl=entry.get("licenceUrl") or None, sourceUrl=entry["sourceUrl"])


def write_records(records):
    rows = [f"  {json.dumps(k)}: {json.dumps(records[k], ensure_ascii=False)}" for k in sorted(records, key=int)]
    RECORDS.write_text("{\n" + ",\n".join(rows) + "\n}\n", encoding="utf-8")


def add(folder, ids, preview):
    import onnxruntime as ort
    manifest = json.loads((folder / "manifest.json").read_text(encoding="utf-8"))["players"]
    unknown = [k for k in ids if k not in manifest or not (folder / "wide" / f"{k}.jpg").exists()]
    if unknown:
        raise SystemExit("No photo or manifest entry for " + ", ".join(unknown))
    credits = {k: record(manifest[k]) for k in ids}
    found = landmarks(folder, ids)
    session = ort.InferenceSession(model(SEG))
    done = [k for k in ids if found[k]]
    jobs = [(folder / "wide" / f"{k}.jpg", cutout(session, cv2.imread(str(folder / "wide" / f"{k}.jpg"))), found[k], IMAGES / f"{k}.webp") for k in done]
    # Forking after the models have started their threads would hang.
    with ProcessPoolExecutor(mp_context=get_context("spawn")) as pool:
        list(pool.map(portrait, jobs))
    records = json.loads(RECORDS.read_text(encoding="utf-8"))
    records.update({k: credits[k] for k in done})
    write_records(records)
    for k in ids:
        if not found[k]:
            print(f"{k} {manifest[k]['name']}: no clear face, not added")
        elif found[k]["match"] is not None and found[k]["match"] < 0.6:
            print(f"{k} {manifest[k]['name']}: check that this is the right face")
    if preview and done:
        sheet(done, credits, preview)
    print(f"{len(done)} added")


def sheet(ids, credits, out):
    cells = []
    for k in ids:
        art = Image.open(IMAGES / f"{k}.webp").convert("RGBA").resize((300, 300))
        cell = Image.new("RGBA", (300, 330), "#faf7ef")
        cell.paste("#c8102e", (0, 0, 300, 300))
        cell.alpha_composite(art)
        cell = cv2.cvtColor(np.array(cell.convert("RGB")), cv2.COLOR_RGB2BGR)
        label = credits[k]["name"].encode("ascii", "replace").decode()
        cells.append(cv2.putText(cell, label, (8, 320), cv2.FONT_HERSHEY_SIMPLEX, 0.55, (25, 30, 32), 1, cv2.LINE_AA))
    cells += [np.full_like(cells[0], 240)] * (-len(cells) % 6)
    cv2.imwrite(str(out), np.vstack([np.hstack(cells[i:i + 6]) for i in range(0, len(cells), 6)]))


def remove(ids):
    records = json.loads(RECORDS.read_text(encoding="utf-8"))
    for k in ids:
        if records.pop(k, None) is None:
            print(f"{k}: no portrait to remove")
        (IMAGES / f"{k}.webp").unlink(missing_ok=True)
    write_records(records)


def jersey():
    """Two blank jerseys. The site sets the name and number in type on top."""
    chrome = next((p for p in map(shutil.which, ("google-chrome", "chromium", "chromium-browser")) if p), None)
    if not chrome:
        raise SystemExit("Chrome or Chromium is needed to draw the jerseys")
    rng = np.random.default_rng(4)
    for name, cloth, trim, fold in (("dark", "#2b2b2b", "#f2f2f2", ("#777", "#000")), ("light", "#e9e9e9", "#3a3a3a", ("#8a8a8a", "#777"))):
        svg = (HERE / "jersey.svg").read_text().replace("CLOTH", cloth).replace("TRIM", trim).replace("FOLD-A", fold[0]).replace("FOLD-B", fold[1])
        with tempfile.TemporaryDirectory() as tmp:
            page, shot = Path(tmp, "p.html"), Path(tmp, "p.png")
            page.write_text(f"<style>body{{margin:0;background:#0f0}}</style>{svg}")
            subprocess.run([chrome, "--headless", "--no-sandbox", "--hide-scrollbars", f"--user-data-dir={tmp}/chrome", f"--window-size={N},{N}",
                            f"--screenshot={shot}", page.as_uri()], check=True, stderr=subprocess.DEVNULL)
            b, g, r = cv2.split(cv2.imread(str(shot)).astype("f4"))
        alpha = np.clip((1 - np.clip((g - np.maximum(r, b)) / 120, 0, 1)) * 1.3 - 0.2, 0, 1)
        tone = np.where(alpha > 0.4, np.minimum(g, np.maximum(r, b) + 25), 200).astype("f4") / 255
        grain = sum(cv2.resize(rng.normal(size=(s, s)).astype("f4"), (N, N), interpolation=cv2.INTER_CUBIC) * k for s, k in ((120, 0.045), (300, 0.05)))
        tone = np.clip(cv2.GaussianBlur(tone, (0, 0), 1.5) * 1.04 + grain, 0.03, 1)
        ink, spot = layers(tone, alpha)
        save(IMAGES / f"jersey-{name}.webp", ink * alpha, spot, alpha)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("action", choices=("add", "remove", "jersey"))
    parser.add_argument("ids", nargs="*")
    parser.add_argument("--photos", type=Path)
    parser.add_argument("--preview", type=Path)
    args = parser.parse_args()
    if any(not k.isdigit() for k in args.ids):
        sys.exit("Player ids are numbers")
    if args.action != "jersey" and not args.ids:
        sys.exit("Give at least one player id")
    if args.action == "add":
        if not args.photos:
            sys.exit("--photos is needed")
        add(args.photos, args.ids, args.preview)
    elif args.action == "remove":
        remove(args.ids)
    else:
        jersey()
