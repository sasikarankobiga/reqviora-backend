# Local MCP stdio bridge (BE-06)

The existing authenticated REST routes remain unchanged. The optional local bridge translates legacy MCP JSON-RPC stdio tool requests (2025-06-18, 2025-03-26, 2024-11-05) into those routes. It is not a remote Streamable HTTP server and does not expose resource or prompt capabilities. It binds one configured project per process; every tool read still passes the API's bearer authentication, payment gate, project authorization, and active grant checks. No new production feature flag is enabled.

Run the offline fixture test:

```sh
python3 tools/mcp/test_reqviora_mcp_stdio.py
```

For an authorized local MCP client, configure command `python3` with argument `/absolute/path/tools/mcp/reqviora_mcp_stdio.py`. Inject the following variables securely into the subprocess environment, not into committed client configuration:

- REQVIORA_MCP_BASE_URL: approved HTTPS backend origin, or explicit loopback IP for disposable local testing.
- REQVIORA_MCP_PROJECT_ID: one approved project UUID.
- REQVIORA_MCP_ACCESS_TOKEN: current authenticated user's short-lived backend bearer token.
- REQVIORA_MCP_GRANT: active owner-issued grant for that project and approved revision.

The bridge disallows arbitrary tool names, project overrides, redirects and environment proxies. It bounds input and response size, keeps credentials out of protocol errors, and does not refresh credentials automatically. The offline fixture exercises initialization, tools/list, tools/call, deny cases and credential forwarding to a synthetic loopback server. It does not certify an independent client or the deployed API. Real MCP client acceptance with an authorized isolated backend, product approval of the protocol/scope, and exact-release CI remain required. Do not enable production MCP based solely on these tests.

Reference: https://modelcontextprotocol.io/specification/2025-06-18/basic/transports

## Independent client and native CI evidence

Backend CI now runs the dependency-free wire tests and an independent MCP Python SDK client (test-only isolated venv, pinned 1.30.0) against the same synthetic loopback fixture. This demonstrates client transport interoperability only after the exact CI run passes. It does not validate hosted API credentials or real approved project data. The HTTPS native PostgreSQL fixture also samples readiness latency over two API processes; that is not a workload-capacity benchmark.
