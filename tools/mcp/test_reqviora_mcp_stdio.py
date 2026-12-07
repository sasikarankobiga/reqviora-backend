#!/usr/bin/env python3
"""Offline subprocess wire and HTTP fixture checks; no live credentials required."""
import json
import os
from pathlib import Path
import subprocess
import sys
import threading
import unittest
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

BRIDGE = Path(__file__).with_name("reqviora_mcp_stdio.py")
PROJECT = "11111111-1111-1111-1111-111111111111"


class Fixture(BaseHTTPRequestHandler):
    def log_message(self, *_):
        pass

    def do_POST(self):
        body = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
        self.server.requests.append((self.path, body))
        if self.headers.get("Authorization") != "Bearer synthetic-token" or self.headers.get("X-MCP-Grant") != "synthetic-grant":
            self.send_error(403)
            return
        if body["name"] == "reqviora.validation.latest":
            self.send_response(403)
            self.end_headers()
            self.wfile.write(b"private upstream failure details")
            return
        if body["name"] == "reqviora.blueprint.current":
            self.send_response(302)
            self.send_header("Location", "/unexpected")
            self.end_headers()
            return
        self.send_response(200)
        self.send_header("Content-Type", "application/json")
        self.end_headers()
        self.wfile.write(b'{"approvedRevisionId":"fixture-revision"}')


class BridgeTests(unittest.TestCase):
    def setUp(self):
        self.server = ThreadingHTTPServer(("127.0.0.1", 0), Fixture)
        self.server.requests = []
        self.thread = threading.Thread(target=self.server.serve_forever, daemon=True)
        self.thread.start()
        self.env = dict(os.environ)
        self.env.update(REQVIORA_MCP_BASE_URL="http://127.0.0.1:%d" % self.server.server_port,
                        REQVIORA_MCP_PROJECT_ID=PROJECT,
                        REQVIORA_MCP_ACCESS_TOKEN="synthetic-token",
                        REQVIORA_MCP_GRANT="synthetic-grant")

    def tearDown(self):
        self.server.shutdown()
        self.server.server_close()
        self.thread.join(timeout=5)

    def exchange(self, messages, env=None):
        return subprocess.run([sys.executable, str(BRIDGE)], env=env or self.env,
                              input="".join(json.dumps(m) + "\n" for m in messages),
                              capture_output=True, text=True, timeout=30)

    def test_protocol_and_security(self):
        def request(i, method, params=None):
            return {"jsonrpc": "2.0", "id": i, "method": method, "params": params or {}}
        messages = [
            request(1, "tools/list"),
            request(2, "initialize", {"protocolVersion": "2025-06-18", "capabilities": {}, "clientInfo": {"name": "test", "version": "1"}}),
            {"jsonrpc": "2.0", "method": "notifications/initialized"},
            request(3, "tools/list"),
            request(4, "tools/call", {"name": "reqviora.project.overview"}),
            request(5, "tools/call", {"name": "reqviora.project.overview", "arguments": {"projectId": "other"}}),
            request(6, "tools/call", {"name": "reqviora.project.delete"}),
            {"jsonrpc": "2.0", "method": "tools/call", "params": {"name": "reqviora.project.overview"}},
            request(7, "tools/call", {"name": "reqviora.validation.latest"}),
            request(8, "tools/call", {"name": "reqviora.blueprint.current"}),
        ]
        run = self.exchange(messages)
        self.assertEqual(0, run.returncode, run.stderr)
        replies = {m["id"]: m for m in map(json.loads, run.stdout.splitlines())}
        self.assertEqual(set(range(1, 9)), set(replies))
        self.assertEqual(-32002, replies[1]["error"]["code"])
        self.assertEqual("2025-06-18", replies[2]["result"]["protocolVersion"])
        self.assertEqual(3, len(replies[3]["result"]["tools"]))
        self.assertEqual("fixture-revision", json.loads(replies[4]["result"]["content"][0]["text"])["approvedRevisionId"])
        self.assertEqual(-32602, replies[5]["error"]["code"])
        self.assertEqual(-32602, replies[6]["error"]["code"])
        self.assertTrue(replies[7]["result"]["isError"])
        self.assertTrue(replies[8]["result"]["isError"])
        self.assertNotIn("private upstream", run.stdout)
        self.assertNotIn("synthetic-token", run.stdout)
        self.assertEqual(3, len(self.server.requests))
        self.assertTrue(all(path == "/api/mcp/v1/tools/call" and body["projectId"] == PROJECT
                            for path, body in self.server.requests))

    def test_reject_non_https_remote_and_path_override(self):
        for base in ("http://example.invalid", "https://example.invalid/other", "https://user@example.invalid"):
            run = self.exchange([], dict(self.env, REQVIORA_MCP_BASE_URL=base))
            self.assertEqual(2, run.returncode)
            self.assertEqual("", run.stdout)
        self.assertEqual([], self.server.requests)


if __name__ == "__main__":
    unittest.main()
