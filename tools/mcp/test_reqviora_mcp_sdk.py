#!/usr/bin/env python3
"""Independent official MCP Python SDK client against synthetic loopback fixture."""
import asyncio
import json
import sys

from mcp import ClientSession, StdioServerParameters
from mcp.client.stdio import stdio_client
from test_reqviora_mcp_stdio import BRIDGE, PROJECT, BridgeTests


async def exercise(env):
    parameters = StdioServerParameters(command=sys.executable, args=[str(BRIDGE)], env=env)
    async with stdio_client(parameters) as (read, write):
        async with ClientSession(read, write) as session:
            initialized = await session.initialize()
            if initialized.serverInfo.name != "reqviora-readonly":
                raise AssertionError("Unexpected server identity")
            listing = await session.list_tools()
            if {tool.name for tool in listing.tools} != {
                "reqviora.project.overview", "reqviora.blueprint.current", "reqviora.validation.latest"
            }:
                raise AssertionError("Unexpected tool allowlist")
            result = await session.call_tool("reqviora.project.overview", {})
            if result.isError or json.loads(result.content[0].text)["approvedRevisionId"] != "fixture-revision":
                raise AssertionError("Unexpected tool result")
            denied = await session.call_tool("reqviora.validation.latest", {})
            if not denied.isError or "private upstream" in denied.content[0].text:
                raise AssertionError("Upstream errors were not sanitized")


def main():
    fixture = BridgeTests()
    fixture.setUp()
    try:
        # Only the explicitly named synthetic values are passed to the child.
        env = {name: fixture.env[name] for name in (
            "REQVIORA_MCP_BASE_URL", "REQVIORA_MCP_PROJECT_ID",
            "REQVIORA_MCP_ACCESS_TOKEN", "REQVIORA_MCP_GRANT"
        )}
        asyncio.run(asyncio.wait_for(exercise(env), timeout=30))
        if len(fixture.server.requests) != 2 or any(
            path != "/api/mcp/v1/tools/call" or body["projectId"] != PROJECT
            for path, body in fixture.server.requests
        ):
            raise AssertionError("Unexpected upstream calls")
        print("Official MCP SDK client handshake, listing, read and denial fixture passed.")
    finally:
        fixture.tearDown()


if __name__ == "__main__":
    main()
