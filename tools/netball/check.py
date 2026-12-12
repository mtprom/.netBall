#!/usr/bin/env python3
"""Compare local checks against a per-task baseline. No restores or service startup."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import secrets
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET

APP = Path(__file__).resolve().parents[2] / "nba-dashboard"
UI = APP / "nba-frontend"


def execute(directory, name, cwd, command):
    print("+", *command, flush=True)
    log = directory / (name + ".log")
    with log.open("x") as stream:
        result = subprocess.run(command, cwd=cwd, stdout=stream, stderr=subprocess.STDOUT,
                                timeout=300)
    output = log.read_text(errors="replace")
    if result.returncode:
        print(output[-2400:], flush=True)
    return result.returncode, output


def test_results(path, code):
    if not path.is_file():
        raise ValueError("VSTest produced no report. Check build, dependencies and socket permissions.")
    root = ET.parse(path).getroot()
    cases = {}
    for row in root.findall("./{*}Results/{*}UnitTestResult"):
        name, outcome = row.attrib["testName"], row.attrib["outcome"]
        if name in cases or outcome not in ("Passed", "Failed", "NotExecuted"):
            raise ValueError(f"Ambiguous or incomplete result for {name}")
        message = row.findtext("./{*}Output/{*}ErrorInfo/{*}Message") or ""
        cases[name] = outcome if outcome != "Failed" else "Failed: " + message.strip()
    failed = sum(value.startswith("Failed") for value in cases.values())
    summary = root.find("./{*}ResultSummary/{*}Counters")
    # xUnit also emits an Error RunInfo for every ordinary assertion failure.
    unexpected = [row for row in root.findall(".//{*}RunInfo[@outcome='Error']")
                  if not (row.findtext("./{*}Text") or "").strip().endswith("[FAIL]")]
    if (not cases or summary is None or int(summary.get("total", "-1")) != len(cases)
            or int(summary.get("failed", "-1")) != failed or unexpected
            or code != int(bool(failed)) or any(int(summary.get(k, "0")) for k in
                                                 ("aborted", "error", "timeout", "disconnected"))):
        raise ValueError("Empty, aborted or inconsistent test run. Inspect the test log.")
    print(f"{len(cases)} discovered, {failed} failed, {list(cases.values()).count('NotExecuted')} skipped")
    return cases


def backend(directory, focus=None):
    label = "focused" if focus else "solution"
    command = ["dotnet", "test", "NbaDashboard.sln", "--no-restore", "-m:1", "--nologo",
               "--results-directory", str(directory), "--logger", f"trx;LogFileName={label}.trx"]
    if focus:
        command.extend(["--filter", "FullyQualifiedName~" + focus])
    code, _ = execute(directory, label, APP, command)
    return test_results(directory / (label + ".trx"), code)


def frontend(directory):
    checks = {
        "build": ["npm", "run", "build", "--", "--outDir", str(directory / "dist")],
        "types": ["./node_modules/.bin/tsc", "--noEmit", "--pretty", "false"],
        "lint": ["npm", "run", "lint"],
    }
    results = {}
    for name, command in checks.items():
        code, output = execute(directory, name, UI, command)
        digest = hashlib.sha256(output.replace(str(directory), "<run>").encode()).hexdigest()
        results["frontend/" + name] = "Passed" if code == 0 else f"Exit {code}: {digest}"
    return results


def run_checks(directory, scope, focus):
    results = {}
    if scope in ("backend", "both"):
        if focus:
            focused = backend(directory, focus)
            (directory / "focused.json").write_text(json.dumps(sorted(focused)))
            previous = directory.parent / "verify" / "focused.json"
            if directory.name == "repair" and previous.exists():
                lost = set(json.loads(previous.read_text())) - focused.keys()
                if lost:
                    raise ValueError(f"Focused tests disappeared: {sorted(lost)}")
            if any(v != "Passed" for v in focused.values()):
                raise ValueError("Focused checks must pass before broad verification.")
        results.update(backend(directory))
        if focus and not focused.keys() <= results.keys():
            raise ValueError("Focused tests missing from the full run.")
    if scope in ("frontend", "both"):
        results.update(frontend(directory))
    return results


def regressions(before, after):
    missing = before.keys() - after.keys()
    changed = {k for k, v in after.items() if v != "Passed" and before.get(k) != v}
    return sorted(missing | changed)


def verify(run, focus):
    baseline = json.loads((run / "baseline.json").read_text())
    if (baseline["app"] != str(APP) or not baseline.get("checks")
            or baseline["scope"] not in ("backend", "frontend", "both")):
        raise ValueError("Missing baseline or different checkout.")
    if focus and baseline["scope"] == "frontend":
        raise ValueError("A test focus requires a backend run.")
    first = run / "verify"
    directory = first if not first.exists() else run / "repair"
    if directory.exists():
        raise ValueError("Repair budget exhausted. Stop and report remaining issues.")
    if directory != first and json.loads((first / "focus.json").read_text()) != focus:
        raise ValueError("Use the same focus as the initial verification.")
    directory.mkdir()
    (directory / "focus.json").write_text(json.dumps(focus))
    after = run_checks(directory, baseline["scope"], focus)
    (directory / "results.json").write_text(json.dumps(after, indent=2))
    issues = regressions(baseline["checks"], after)
    if directory != first and (first / "results.json").exists():
        prior = json.loads((first / "results.json").read_text())
        issues = sorted(set(issues) | (prior.keys() - after.keys()))
    for name in issues:
        print("NEW, CHANGED OR MISSING", name)
    for name, result in after.items():
        if result != "Passed" and name not in issues:
            print("EXISTING", name)
    if issues:
        return 1
    if any(v != "Passed" for v in after.values()):
        print("No new failures. Existing failures or skips remain.")
        return 1
    print("All checks passed.")
    return 0


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    actions = parser.add_subparsers(dest="action", required=True)
    actions.add_parser("baseline").add_argument("scope", choices=("backend", "frontend", "both"))
    check = actions.add_parser("verify")
    check.add_argument("run_id")
    check.add_argument("--focus", help="xUnit class or method, e.g. DeskTests")
    args = parser.parse_args()
    if args.action == "verify" and (not re.fullmatch("[a-f0-9]{16}", args.run_id)
            or (args.focus is not None and not re.fullmatch(r"[\w.]+", args.focus))):
        parser.error("Invalid run ID or focus.")
    key = secrets.token_hex(8) if args.action == "baseline" else args.run_id
    run = Path(tempfile.gettempdir()) / ("netball-check-" + key)
    print("Run", key, "• logs in", run, flush=True)
    if args.action == "verify":
        return verify(run, args.focus)
    run.mkdir(mode=0o700)
    results = run_checks(run, args.scope, None)
    data = {"app": str(APP), "scope": args.scope, "checks": results}
    (run / "baseline.json").write_text(json.dumps(data, indent=2))
    print("Captured baseline. Non-passing checks:", sum(v != "Passed" for v in results.values()))
    return 0


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (OSError, ValueError, ET.ParseError, subprocess.TimeoutExpired, KeyError) as error:
        print("BLOCKED:", error, file=sys.stderr)
        sys.exit(2)
