# A stand-in for api.telegram.org. Tests push taps and messages; everything the bot sends is kept.
import http.server
import itertools
import json
import re
import ssl
import threading
import time

Q = []
SENT = []
ids = itertools.count(100)
upd = itertools.count(1)
down = False
lock = threading.Lock()


def form(raw, kind):
    """The fields of an upload. A picture is kept as its size."""
    out = {}
    mark = b"--" + kind.split("boundary=")[1].strip('"').encode()
    for part in raw.split(mark)[1:-1]:
        head, value = part.strip(b"\r\n").split(b"\r\n\r\n", 1) if b"\r\n\r\n" in part.strip(b"\r\n") else (part, b"")
        name = re.search(rb'name="?([^";\r\n]+)', head)[1].decode()
        if name == "photo":
            out[name] = {"jpeg": value[:2] == b"\xff\xd8", "bytes": len(value)}
            continue
        try:
            out[name] = json.loads(value)
        except ValueError:
            out[name] = value.decode()
    return out


class H(http.server.BaseHTTPRequestHandler):
    protocol_version = "HTTP/1.1"

    def log_message(s, *a):
        pass

    def out(s, o, c=200):
        b = json.dumps(o).encode()
        s.send_response(c)
        s.send_header("content-type", "application/json")
        s.send_header("content-length", str(len(b)))
        s.end_headers()
        s.wfile.write(b)

    def do_POST(s):
        global down
        te = s.headers.get("transfer-encoding")
        if te:
            raw = b""
            while True:
                n = int(s.rfile.readline(), 16)
                raw += s.rfile.read(n)
                s.rfile.readline()
                if not n:
                    break
        else:
            raw = s.rfile.read(int(s.headers.get("content-length", 0)))
        kind = s.headers.get("content-type", "")
        b = form(raw, kind) if kind.startswith("multipart/") else json.loads(raw or b"{}")
        m = s.path.split("/")[-1]
        if s.path == "/control/push":
            with lock:
                Q.append(dict(b, update_id=next(upd)))
            return s.out({"ok": True})
        if s.path == "/control/log":
            return s.out(SENT)
        if s.path == "/control/pending":
            return s.out(len(Q))
        if s.path == "/control/down":
            down = b["down"]
            return s.out({})
        if s.path == "/control/reset":
            Q.clear()
            SENT.clear()
            down = False
            return s.out({})
        if down:
            return s.out({"ok": False, "description": "Bad Gateway"}, 502)
        if m == "getUpdates":
            for _ in range(8):
                with lock:
                    while Q and Q[0]["update_id"] < b.get("offset", 0):
                        Q.pop(0)
                    if Q:
                        return s.out({"ok": True, "result": Q[:1]})
                time.sleep(0.25)
            return s.out({"ok": True, "result": []})
        r = {"ok": True, "result": True}
        if m in ("sendMessage", "sendPhoto"):
            r["result"] = {"message_id": next(ids)}
        SENT.append({"method": m, "body": b, "result": r["result"]})
        s.out(r)


srv = http.server.ThreadingHTTPServer(("0.0.0.0", 443), H)
c = ssl.SSLContext(ssl.PROTOCOL_TLS_SERVER)
c.load_cert_chain("/c/cert.pem", "/c/key.pem")
srv.socket = c.wrap_socket(srv.socket, server_side=True)
threading.Thread(target=http.server.ThreadingHTTPServer(("0.0.0.0", 8080), H).serve_forever, daemon=True).start()
srv.serve_forever()
