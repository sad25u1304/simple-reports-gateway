"""Diagnostic replacement for an unconnected module. No AMQP dependency."""
import base64
import json
import os
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import parse_qs, urlsplit

MODULE = os.environ.get("MODULE", "Test Backend")


class Handler(BaseHTTPRequestHandler):
    def respond(self, status, data):
        payload = json.dumps(data, ensure_ascii=False).encode()
        self.send_response(status)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(payload)))
        self.end_headers()
        if self.command != "HEAD":
            self.wfile.write(payload)

    def dispatch(self):
        target = urlsplit(self.path)
        if target.path == "/health":
            return self.respond(200, {"service": MODULE, "stub": True})
        if target.path != "/echo":
            return self.respond(404, {"error": "stub_route_not_found", "service": MODULE})
        query = parse_qs(target.query, keep_blank_values=True)
        status_text = query.get("status", ["200"])[0]
        if status_text not in {"200", "201", "202", "400", "409", "418", "422", "503"}:
            return self.respond(400, {"error": "unsupported_test_status"})
        body = self.rfile.read(int(self.headers.get("Content-Length", 0)))
        self.respond(int(status_text), {"service": MODULE, "method": self.command, "path": target.path,
                                      "query": query, "bodyBase64": base64.b64encode(body).decode()})

    do_GET = do_HEAD = do_POST = do_PUT = do_PATCH = do_DELETE = do_OPTIONS = dispatch


if __name__ == "__main__":
    ThreadingHTTPServer(("0.0.0.0", int(os.environ.get("PORT", "8080"))), Handler).serve_forever()
