import base64
import contextlib
import http.client
import json
import pathlib
import sys
import threading
import unittest
from http.server import ThreadingHTTPServer

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parents[1] / "stub"))
from server import Handler


class QuietHandler(Handler):
    def log_message(self, fmt, *args):
        pass


class StubTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.server = ThreadingHTTPServer(("127.0.0.1", 0), QuietHandler)
        cls.thread = threading.Thread(target=cls.server.serve_forever, daemon=True)
        cls.thread.start()

    @classmethod
    def tearDownClass(cls):
        cls.server.shutdown()
        cls.thread.join()
        cls.server.server_close()

    def request(self, method, path, body=None):
        with contextlib.closing(http.client.HTTPConnection(*self.server.server_address, timeout=3)) as conn:
            conn.request(method, path, body=body)
            response = conn.getresponse()
            return response.status, json.loads(response.read())

    def test_roundtrip(self):
        body = '{"тест":1}'.encode()
        code, data = self.request("PATCH", "/echo?status=422&tag=x%2By&tag=z", body)
        self.assertEqual(code, 422)
        self.assertEqual(data["method"], "PATCH")
        self.assertEqual(data["query"]["tag"], ["x+y", "z"])
        self.assertEqual(base64.b64decode(data["bodyBase64"]), body)

    def test_unknown(self):
        self.assertEqual(self.request("GET", "/missing")[0], 404)

    def test_health(self):
        self.assertTrue(self.request("GET", "/health")[1]["stub"])
