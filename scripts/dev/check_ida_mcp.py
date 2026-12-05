"""Verify the required IDA MCP connection without invoking analysis tools."""

import argparse
import ipaddress
import json
import math
import re
import socket
import time
from urllib.error import URLError
from urllib.request import ProxyHandler, Request, build_opener

HOST = "192.168.1.5"
PORT = 13336
DEFAULT_HANDSHAKE_TIMEOUT = 5.0
DEFAULT_CONNECT_TIMEOUT = 10.0
_DIRECT_HTTP = build_opener(ProxyHandler({}))


def open_mcp_request(message: Request, *, timeout: float):
    """Connect directly to the selected IDA host, without workstation HTTP proxies."""
    return _DIRECT_HTTP.open(message, timeout=timeout)


def parse_host(value: str) -> str:
    if not isinstance(value, str):
        raise argparse.ArgumentTypeError(
            "host must be a hostname or IP address, without a URL or port"
        )
    host = value.strip()
    try:
        return str(ipaddress.ip_address(host))
    except ValueError:
        labels = host.rstrip(".").split(".")
        if len(host) <= 253 and all(
            re.fullmatch(r"[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?", label)
            for label in labels
        ):
            return host
    raise argparse.ArgumentTypeError("host must be a hostname or IP address, without a URL or port")


def mcp_endpoint(host: str = HOST, port: int = PORT) -> str:
    host = parse_host(host)
    port = parse_port(port)
    authority = f"[{host}]" if ":" in host else host
    return f"http://{authority}:{port}/mcp"


def add_connection_arguments(parser: argparse.ArgumentParser) -> None:
    parser.add_argument(
        "--host",
        type=parse_host,
        default=HOST,
        help=f"MCP hostname or IP address (default: {HOST})",
    )
    parser.add_argument("--port", type=parse_port, default=PORT, help=f"MCP port (default: {PORT})")
    parser.add_argument(
        "--connect-timeout",
        type=parse_timeout,
        default=DEFAULT_CONNECT_TIMEOUT,
        help="TCP reachability probe timeout in seconds (default: 10; separate from HTTP waits)",
    )


def parse_port(value: str | int) -> int:
    try:
        if not isinstance(value, (str, int)) or isinstance(value, bool):
            raise ValueError
        port = int(value)
        if not 1 <= port <= 65535:
            raise ValueError
    except (TypeError, ValueError) as error:
        raise argparse.ArgumentTypeError("port must be an integer from 1 to 65535") from error
    return port


def parse_timeout(value: str | float) -> float:
    try:
        if isinstance(value, bool):
            raise ValueError
        timeout = float(value)
        if not math.isfinite(timeout) or timeout <= 0:
            raise ValueError
    except (TypeError, ValueError) as error:
        raise argparse.ArgumentTypeError(
            "timeout must be a finite number greater than zero"
        ) from error
    return timeout


def check_connection(
    port: int = PORT,
    *,
    host: str = HOST,
    timeout: float = DEFAULT_HANDSHAKE_TIMEOUT,
    connect_timeout: float = DEFAULT_CONNECT_TIMEOUT,
) -> int:
    host = parse_host(host)
    port = parse_port(port)
    timeout = parse_timeout(timeout)
    connect_timeout = parse_timeout(connect_timeout)
    endpoint = mcp_endpoint(host, port)
    started = time.monotonic()
    try:
        with socket.create_connection((host, port), timeout=connect_timeout):
            pass
    except OSError as error:
        print(
            f"ERROR: IDA MCP {endpoint} TCP连接失败，耗时{time.monotonic() - started:.2f}s，"
            f"连接限时{connect_timeout:g}s：{type(error).__name__}: {error}"
        )
        print("请在 IDA 中启动 MCP 服务；在连接恢复前停止依赖 IDA 的分析。")
        return 1

    payload = {
        "jsonrpc": "2.0",
        "id": 1,
        "method": "initialize",
        "params": {
            "protocolVersion": "2025-06-18",
            "capabilities": {},
            "clientInfo": {"name": "hxsy-mcp-check", "version": "0.1.0"},
        },
    }
    request = Request(
        endpoint,
        data=json.dumps(payload).encode("utf-8"),
        headers={"Content-Type": "application/json", "Accept": "application/json"},
        method="POST",
    )
    started = time.monotonic()
    try:
        with open_mcp_request(request, timeout=timeout) as response:
            message = json.load(response)
        if not isinstance(message, dict):
            raise ValueError("响应不是 JSON-RPC 对象")
        result = message.get("result")
        if (
            message.get("jsonrpc") != "2.0"
            or message.get("id") != 1
            or "error" in message
            or not isinstance(result, dict)
            or not isinstance(result.get("serverInfo"), dict)
            or not result.get("protocolVersion")
        ):
            raise ValueError(f"无效的 MCP 初始化响应：{message}")
    except (URLError, OSError, ValueError) as error:
        print(
            f"ERROR: {endpoint} TCP可连接，但IDA MCP握手失败，"
            f"耗时{time.monotonic() - started:.2f}s，"
            f"握手限时{timeout:g}s：{type(error).__name__}: {error}"
        )
        print(f"请检查 {endpoint}；在 MCP 恢复前停止依赖 IDA 的分析。")
        return 1

    server = result["serverInfo"]
    print(f"IDA MCP OK: {endpoint} ({server.get('name')}, {server.get('version')})")
    return 0


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    add_connection_arguments(parser)
    parser.add_argument(
        "--timeout",
        type=parse_timeout,
        default=DEFAULT_HANDSHAKE_TIMEOUT,
        help="MCP handshake timeout in seconds (default: 5; TCP probe configured separately)",
    )
    arguments = parser.parse_args()
    raise SystemExit(
        check_connection(
            arguments.port,
            host=arguments.host,
            timeout=arguments.timeout,
            connect_timeout=arguments.connect_timeout,
        )
    )
