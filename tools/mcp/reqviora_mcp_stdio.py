#!/usr/bin/env python3
"""Local, project-bound MCP stdio bridge for the existing authenticated REST API."""
import json
import os
import sys
import urllib.error
import urllib.parse
import urllib.request
import uuid

MAX_MESSAGE = 1024 * 1024
MAX_RESPONSE = 8 * 1024 * 1024
VERSIONS = ("2025-06-18", "2025-03-26", "2024-11-05")
TOOLS = {
    "reqviora.project.overview": "Read approved project revision metadata.",
    "reqviora.blueprint.current": "Read the immutable approved Blueprint snapshot.",
    "reqviora.validation.latest": "Read validation metadata for the approved revision.",
}


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


class Backend:
    def __init__(self, env):
        base = urllib.parse.urlsplit(env["REQVIORA_MCP_BASE_URL"])
        if (base.scheme not in ("https", "http") or not base.hostname
                or base.username is not None or base.password is not None
                or base.path not in ("", "/") or base.query or base.fragment):
            raise ValueError("Invalid backend origin")
        # Only explicit loopback IPs may use HTTP. Never disable TLS verification.
        if base.scheme == "http" and base.hostname not in ("127.0.0.1", "::1"):
            raise ValueError("HTTPS required")
        self.url = urllib.parse.urlunsplit((base.scheme, base.netloc, "/api/mcp/v1/tools/call", "", ""))
        self.project_id = str(uuid.UUID(env["REQVIORA_MCP_PROJECT_ID"]))
        self.token = env["REQVIORA_MCP_ACCESS_TOKEN"]
        self.grant = env["REQVIORA_MCP_GRANT"]
        for credential in (self.token, self.grant):
            if not credential or not credential.isascii() or any(ord(c) < 33 or ord(c) > 126 for c in credential):
                raise ValueError("Invalid credential")
        # Do not allow environment proxy settings to redirect credentials.
        self.opener = urllib.request.build_opener(urllib.request.ProxyHandler({}), NoRedirect())

    def call(self, name):
        if name not in TOOLS:
            raise ValueError("Tool not allowed")
        req = urllib.request.Request(
            self.url,
            data=json.dumps({"name": name, "projectId": self.project_id}).encode("utf-8"),
            headers={"Content-Type": "application/json", "Accept": "application/json",
                     "Authorization": "Bearer " + self.token, "X-MCP-Grant": self.grant},
            method="POST",
        )
        try:
            with self.opener.open(req, timeout=15) as response:
                if response.status != 200:
                    raise ValueError("Unexpected HTTP status")
                data = response.read(MAX_RESPONSE + 1)
                if len(data) > MAX_RESPONSE:
                    raise ValueError("Response too large")
                result = json.loads(data)
                if not isinstance(result, dict):
                    raise ValueError("Expected JSON object")
                return {"content": [{"type": "text", "text": json.dumps(result, ensure_ascii=False)}]}
        except urllib.error.HTTPError as error:
            status = error.code
            error.close()
            return failure("Backend rejected the tool call (HTTP %d)." % status)
        except (OSError, ValueError, UnicodeError, RecursionError):
            return failure("Backend response unavailable or invalid.")


def failure(message):
    return {"isError": True, "content": [{"type": "text", "text": message}]}


class Session:
    def __init__(self, backend):
        self.backend = backend
        self.state = "new"

    def handle(self, request):
        def err(code, message):
            return {"jsonrpc": "2.0", "id": request_id, "error": {"code": code, "message": message}}

        request_id = request.get("id") if isinstance(request, dict) else None
        if (not isinstance(request, dict) or request.get("jsonrpc") != "2.0"
                or not isinstance(request.get("method"), str)
                or ("id" in request and (isinstance(request_id, bool) or not isinstance(request_id, (int, str))))):
            request_id = None
            return err(-32600, "Invalid request")
        method = request["method"]
        params = request.get("params", {})
        # Notifications never produce a response or invoke backend tools.
        if "id" not in request:
            if method == "notifications/initialized" and self.state == "initializing":
                self.state = "ready"
            return None
        if not isinstance(params, dict):
            return err(-32602, "Invalid params")
        if method == "ping":
            result = {}
        elif method == "initialize":
            if self.state != "new" or not isinstance(params.get("protocolVersion"), str):
                return err(-32602, "Invalid initialization")
            version = params["protocolVersion"]
            self.state = "initializing"
            result = {"protocolVersion": version if version in VERSIONS else VERSIONS[0],
                      "capabilities": {"tools": {"listChanged": False}},
                      "serverInfo": {"name": "reqviora-readonly", "version": "1.0.0"}}
        elif self.state != "ready":
            return err(-32002, "Session not initialized")
        elif method == "tools/list":
            result = {"tools": [{"name": name, "description": description,
                                  "inputSchema": {"type": "object", "properties": {}, "additionalProperties": False},
                                  "annotations": {"readOnlyHint": True, "destructiveHint": False,
                                                  "idempotentHint": True, "openWorldHint": False}}
                                 for name, description in TOOLS.items()]}
        elif method == "tools/call":
            name = params.get("name")
            args = params.get("arguments", {})
            if not isinstance(name, str) or name not in TOOLS or not isinstance(args, dict) or args:
                return err(-32602, "Unknown tool or invalid arguments")
            result = self.backend.call(name)
        else:
            return err(-32601, "Method not found")
        return {"jsonrpc": "2.0", "id": request_id, "result": result}


def main():
    try:
        backend = Backend(os.environ)
    except (KeyError, ValueError):
        print("REQVIORA MCP bridge configuration is missing or invalid.", file=sys.stderr)
        return 2
    session = Session(backend)
    while True:
        raw = sys.stdin.buffer.readline(MAX_MESSAGE + 1)
        if not raw:
            return 0
        if len(raw) > MAX_MESSAGE:
            print("REQVIORA MCP message exceeds limit.", file=sys.stderr)
            return 2
        try:
            response = session.handle(json.loads(raw))
        except (ValueError, UnicodeError, RecursionError):
            response = {"jsonrpc": "2.0", "id": None,
                        "error": {"code": -32700, "message": "Parse error"}}
        if response is not None:
            print(json.dumps(response, ensure_ascii=True, allow_nan=False), flush=True)


if __name__ == "__main__":
    sys.exit(main())
