"""Call IDA MCP and archive read-only analysis results under work/exports/."""

import argparse
import json
import sys
from pathlib import Path
from urllib.request import Request

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts" / "dev"))
from check_ida_mcp import (  # noqa: E402
    DEFAULT_HANDSHAKE_TIMEOUT,
    HOST,
    PORT,
    add_connection_arguments,
    check_connection,
    mcp_endpoint,
    open_mcp_request,
    parse_timeout,
)

DEFAULT_QUERY_TIMEOUT = 300.0


def request(
    method: str,
    params: dict,
    request_id: int = 1,
    *,
    host: str = HOST,
    port: int = PORT,
    timeout: float = DEFAULT_QUERY_TIMEOUT,
) -> dict:
    endpoint = mcp_endpoint(host, port)
    timeout = parse_timeout(timeout)
    payload = {"jsonrpc": "2.0", "id": request_id, "method": method, "params": params}
    message = Request(
        endpoint,
        data=json.dumps(payload).encode(),
        headers={"Content-Type": "application/json", "Accept": "application/json"},
    )
    try:
        with open_mcp_request(message, timeout=timeout) as response:
            result = json.load(response)
    except TimeoutError as error:
        raise SystemExit(
            f"IDA MCP response timed out at {endpoint} after {timeout:g}s; "
            "the IDA task may still be running. Notify the user and stop dependent analysis; "
            "do not automatically retry or queue more work."
        ) from error
    except OSError as error:
        raise SystemExit(f"IDA MCP unavailable at {endpoint}; notify the user: {error}") from error
    if "error" in result:
        raise RuntimeError(result["error"])
    return result["result"]


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("tool", help="Tool name, or 'list' for tools/list")
    parser.add_argument("--args", default="{}", help="JSON tool arguments")
    parser.add_argument("--output", type=Path, required=True)
    add_connection_arguments(parser)
    parser.add_argument(
        "--timeout",
        type=parse_timeout,
        default=DEFAULT_QUERY_TIMEOUT,
        help="HTTP response timeout per query in seconds (default: 300)",
    )
    parser.add_argument(
        "--handshake-timeout",
        type=parse_timeout,
        default=DEFAULT_HANDSHAKE_TIMEOUT,
        help="MCP handshake timeout in seconds (default: 5)",
    )
    arguments = parser.parse_args()
    output = arguments.output.resolve()
    if not output.is_relative_to((ROOT / "work" / "exports").resolve()):
        parser.error("--output must be inside work/exports/")
    if check_connection(
        arguments.port,
        host=arguments.host,
        timeout=arguments.handshake_timeout,
        connect_timeout=arguments.connect_timeout,
    ):
        raise SystemExit(1)
    request(
        "initialize",
        {
            "protocolVersion": "2025-06-18",
            "capabilities": {},
            "clientInfo": {"name": "hxsy-ida-research", "version": "0.1.0"},
        },
        host=arguments.host,
        port=arguments.port,
        timeout=arguments.handshake_timeout,
    )
    result = (
        request(
            "tools/list", {}, host=arguments.host, port=arguments.port, timeout=arguments.timeout
        )
        if arguments.tool == "list"
        else request(
            "tools/call",
            {"name": arguments.tool, "arguments": json.loads(arguments.args)},
            host=arguments.host,
            port=arguments.port,
            timeout=arguments.timeout,
        )
    )
    output.parent.mkdir(parents=True, exist_ok=True)
    output.write_text(json.dumps(result, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    if arguments.tool == "list":
        print(json.dumps(result, ensure_ascii=False))
    else:
        for content in result.get("content", []):
            if content.get("type") == "text":
                print(content["text"])
    if result.get("isError"):
        raise SystemExit(1)
