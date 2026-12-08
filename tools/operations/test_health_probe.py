#!/usr/bin/env python3
"""Synthetic fixtures for the monitoring probe; no external requests."""
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import threading
import unittest

from health_probe import check, origin


class Handler(BaseHTTPRequestHandler):
    def log_message(self, *_):
        pass

    def do_GET(self):
        self.server.paths.append(self.path)
        status, body = self.server.responses.get(self.path, (404, b"Not found"))
        self.send_response(status)
        if status == 302:
            self.send_header("Location", "/unexpected")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)


class HealthProbeTests(unittest.TestCase):
    def setUp(self):
        self.server = ThreadingHTTPServer(("127.0.0.1", 0), Handler)
        self.server.paths = []
        self.server.responses = {"/health/live": (200, b"Healthy"), "/health/ready": (200, b"Healthy")}
        self.thread = threading.Thread(target=self.server.serve_forever, daemon=True)
        self.thread.start()
        self.base = "http://127.0.0.1:" + str(self.server.server_port)

    def tearDown(self):
        self.server.shutdown()
        self.server.server_close()
        self.thread.join(timeout=5)

    def test_healthy_endpoints(self):
        self.assertTrue(all(item["healthy"] for item in check(self.base, 2, allow_loopback_http=True).values()))
        self.assertEqual(["/health/live", "/health/ready"], self.server.paths)

    def test_unhealthy_degraded_fake_success_and_redirect(self):
        for status, body in ((503, b"Unhealthy"), (200, b"Degraded"), (200, b"<html>OK</html>"), (302, b"")):
            self.server.responses["/health/ready"] = (status, body)
            result = check(self.base, 2, allow_loopback_http=True)
            self.assertTrue(result["live"]["healthy"])
            self.assertFalse(result["ready"]["healthy"])
            self.assertEqual(status, result["ready"]["http_status"])
        self.assertNotIn("/unexpected", self.server.paths)

    def test_origin_validation(self):
        for bad in ("http://example.invalid", "https://user@example.invalid", "https://example.invalid/path",
                    "https://example.invalid?x=1", "https://example.invalid#fragment", "https://example.invalid:99999"):
            with self.assertRaises(ValueError):
                origin(bad, True)
        with self.assertRaises(ValueError):
            origin(self.base)


if __name__ == "__main__":
    unittest.main()
