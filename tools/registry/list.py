"""The game's web service: the public server list (in memory) and, under /api/, accounts (accounts.py)."""
import json, os, time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

import accounts

TTL, MAX_SERVERS, MAX_BODY, MAX_API_BODY = 75, 100, 1024, 8192
servers = {}  # address -> (entry, seen at)


def alive():
    now = time.monotonic()
    for address, (_, seen) in list(servers.items()):
        if now - seen > TTL:
            servers.pop(address, None)
    return [entry for entry, _ in list(servers.values())]


def add(body):
    """Keeps only the known fields, cut to size; False for junk or a full list."""
    try:
        d = json.loads(body)
        entry = {"name": str(d["name"])[:40], "address": str(d["address"])[:80],
                 "players": max(0, min(int(d["players"]), 100)), "inMatch": bool(d["inMatch"]),
                 "protocol": int(d["protocol"])}
    except (ValueError, KeyError, TypeError, OverflowError):
        return False
    alive()
    if not entry["address"] or (entry["address"] not in servers and len(servers) >= MAX_SERVERS):
        return False
    servers[entry["address"]] = (entry, time.monotonic())
    return True


class Handler(BaseHTTPRequestHandler):
    timeout = 10

    def reply(self, code, data):
        body = json.dumps(data).encode()
        self.send_response(code)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def do_GET(self):
        self.reply(200, alive() if self.path in ("/", "/servers") else [])

    def do_POST(self):
        n = int(self.headers.get("Content-Length") or 0)
        if self.path.startswith("/api/") and 0 <= n <= MAX_API_BODY:
            return self.api(n)
        ok = self.path == "/servers" and 0 < n <= MAX_BODY and add(self.rfile.read(n))
        self.reply(200 if ok else 400, {"ok": ok})

    def api(self, n):
        try:
            body = json.loads(self.rfile.read(n) or b"{}")
        except ValueError:
            return self.reply(400, {"error": "bad_request"})
        token = (self.headers.get("Authorization") or "").removeprefix("Bearer ")
        # behind the panel's proxy every connection comes from the proxy
        ip = self.headers.get("CF-Connecting-IP") or self.headers.get("X-Forwarded-For") or self.client_address[0]
        self.reply(*accounts.handle(self.path[5:], body, token, ip))


if __name__ == "__main__":
    data = os.environ.get("DATA_DIR", "/data")
    os.makedirs(data, exist_ok=True)
    accounts.open_db(os.path.join(data, "accounts.db"))
    ThreadingHTTPServer(("0.0.0.0", int(os.environ.get("PORT", 8080))), Handler).serve_forever()
