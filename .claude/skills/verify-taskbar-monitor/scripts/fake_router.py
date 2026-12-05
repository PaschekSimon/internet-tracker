"""Fake ZTE router for verifying RouterTaskbarMonitor.

Serves the two goform endpoints the tray app uses, checks the login hash
the same way the real router does, and logs every request as JSON lines.

Usage:
  python -I fake_router.py --port 18080 --password test-password --log <run-dir>/requests.jsonl

Control (from the verifier, never from the app):
  GET  /__health                 -> {"ok": true, "mode": ...}
  POST /__control  {"mode": M}   -> M is one of:
       ok            normal: login accepted, metrics served
       reject_login  existing sessions expire and login answers {"result":"3"} (as after a password change)
       logout_once   next signal request answers {"loginfo":"logout"}, then back to ok
"""
import argparse
import base64
import hashlib
import json
import threading
import time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, urlparse

SIGNAL = {
    "network_type": "LTE",
    "rssi": "", "rscp": "", "lte_rsrp": "-95",
    "Z_rssi": "-67", "Z_rscp": "", "Z_rsrp": "-95", "Z_rsrq": "-11",
    "wan_lte_ca": "ca_activated",
    "lte_ca_pcell_bandwidth": "20", "lte_ca_pcell_band": "3",
    "lte_ca_scell_bandwidth": "10", "lte_ca_scell_band": "20",
    "ZCELLINFO_band": "B3",
}
SPEED = {
    "realtime_tx_bytes": "123456789", "realtime_rx_bytes": "987654321",
    "realtime_time": "3725",
    "realtime_tx_thrpt": "100000", "realtime_rx_thrpt": "1000000",
    "wifi_access_sta_num": "3", "wifi_mesh_lan_access_num": "1",
    "wan_ipaddr": "10.20.30.40",
}
COOKIE = "stok=fake-session-1"


def expected_hash(password: str) -> str:
    b64 = base64.b64encode(password.encode("utf-8"))
    return hashlib.sha256(b64).hexdigest().upper()


class State:
    def __init__(self, password, log_path):
        self.hash = expected_hash(password)
        self.mode = "ok"
        self.log_path = log_path
        self.lock = threading.Lock()

    def log(self, entry):
        entry["t"] = time.time()
        with self.lock, open(self.log_path, "a", encoding="utf-8") as f:
            f.write(json.dumps(entry) + "\n")


def make_handler(state: State):
    class Handler(BaseHTTPRequestHandler):
        def log_message(self, *args):
            pass

        def send_json(self, obj, status=200, cookie=None):
            body = json.dumps(obj).encode("utf-8")
            self.send_response(status)
            self.send_header("Content-Type", "application/json")
            self.send_header("Content-Length", str(len(body)))
            if cookie:
                self.send_header("Set-Cookie", cookie + "; path=/; HttpOnly")
            self.end_headers()
            self.wfile.write(body)

        def do_GET(self):
            url = urlparse(self.path)
            if url.path == "/__health":
                return self.send_json({"ok": True, "mode": state.mode})
            if url.path != "/goform/goform_get_cmd_process":
                return self.send_json({"error": "not found"}, 404)
            cmd = parse_qs(url.query).get("cmd", [""])[0]
            cookie = self.headers.get("Cookie")
            kind = "signal" if "lte_rsrp" in cmd else "speed" if "realtime_rx_thrpt" in cmd else "other"
            if cookie != COOKIE or state.mode == "reject_login" or state.mode == "logout_once" and kind == "signal":
                if state.mode == "logout_once" and kind == "signal":
                    state.mode = "ok"
                state.log({"kind": kind, "cookie": cookie, "answer": "logout"})
                return self.send_json({"loginfo": "logout", "lte_rsrp": "", "Z_rsrp": ""})
            state.log({"kind": kind, "cookie": cookie, "answer": "data"})
            data = SIGNAL if kind == "signal" else SPEED if kind == "speed" else {}
            return self.send_json(data)

        def do_POST(self):
            url = urlparse(self.path)
            length = int(self.headers.get("Content-Length") or 0)
            raw = self.rfile.read(length).decode("utf-8")
            if url.path == "/__control":
                mode = json.loads(raw or "{}").get("mode", "ok")
                if mode not in ("ok", "reject_login", "logout_once"):
                    return self.send_json({"error": "bad mode"}, 400)
                state.mode = mode
                state.log({"kind": "control", "mode": mode})
                return self.send_json({"ok": True, "mode": mode})
            if url.path != "/goform/goform_set_cmd_process":
                return self.send_json({"error": "not found"}, 404)
            form = parse_qs(raw)
            pw = form.get("password", [""])[0]
            hash_ok = pw == state.hash
            accepted = hash_ok and form.get("goformId", [""])[0] == "LOGIN" and state.mode != "reject_login"
            state.log({"kind": "login", "hash_ok": hash_ok, "accepted": accepted})
            if accepted:
                return self.send_json({"result": "0"}, cookie=COOKIE)
            return self.send_json({"result": "3"})

    return Handler


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--port", type=int, default=18080)
    ap.add_argument("--password", default="test-password")
    ap.add_argument("--log", required=True)
    a = ap.parse_args()
    state = State(a.password, a.log)
    ThreadingHTTPServer(("127.0.0.1", a.port), make_handler(state)).serve_forever()


if __name__ == "__main__":
    main()
