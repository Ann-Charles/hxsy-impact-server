"""Focused checks for configurable IDA MCP waits and fail-stop timeout behavior."""

import argparse
import importlib.util
import io
import sys
import unittest
from pathlib import Path
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[1]
SPEC = importlib.util.spec_from_file_location("hxsy_ida_transport", ROOT / "scripts/ida/mcp.py")
assert SPEC and SPEC.loader
MCP = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(MCP)
CHECK = sys.modules["check_ida_mcp"]


class IdaMcpTimeoutTests(unittest.TestCase):
    def test_timeout_accepts_positive_seconds_only(self):
        self.assertEqual(CHECK.parse_timeout("300"), 300)
        self.assertEqual(CHECK.parse_timeout("0.5"), 0.5)
        for value in ("0", "-1", "nan", "inf", "oops", True, None):
            with self.subTest(value=value), self.assertRaises(argparse.ArgumentTypeError):
                CHECK.parse_timeout(value)

    def test_query_forwards_custom_timeout_and_keeps_selected_endpoint(self):
        response = io.BytesIO(b'{"result": {"content": []}}')
        with patch.object(MCP, "open_mcp_request", return_value=response) as open_request:
            self.assertEqual(
                MCP.request("tools/list", {}, port=13338, timeout=420), {"content": []}
            )
        message = open_request.call_args.args[0]
        self.assertEqual(message.full_url, "http://192.168.1.5:13338/mcp")
        self.assertEqual(open_request.call_args.kwargs["timeout"], 420)

    def test_response_timeout_stops_without_retry_and_reports_possible_running_task(self):
        with patch.object(
            MCP, "open_mcp_request", side_effect=TimeoutError("timed out")
        ) as open_request:
            with self.assertRaises(SystemExit) as error:
                MCP.request("tools/call", {}, timeout=300)
        open_request.assert_called_once()
        self.assertIn("after 300s", str(error.exception))
        self.assertIn("may still be running", str(error.exception))
        self.assertIn("do not automatically retry", str(error.exception))

    def test_handshake_and_connect_waits_are_independent(self):
        response = io.BytesIO(
            b'{"jsonrpc":"2.0","id":1,"result":'
            b'{"protocolVersion":"2025-06-18","serverInfo":{"name":"test"}}}'
        )
        with (
            patch.object(CHECK.socket, "create_connection") as connect,
            patch.object(CHECK, "open_mcp_request", return_value=response) as open_request,
            patch("builtins.print"),
        ):
            self.assertEqual(CHECK.check_connection(13336, timeout=30), 0)
        connect.assert_called_once_with(("192.168.1.5", 13336), timeout=10)
        self.assertEqual(open_request.call_args.args[0].full_url, "http://192.168.1.5:13336/mcp")
        self.assertEqual(open_request.call_args.kwargs["timeout"], 30)

    def test_explicit_host_is_used_by_probe_handshake_and_query(self):
        response = io.BytesIO(
            b'{"jsonrpc":"2.0","id":1,"result":'
            b'{"protocolVersion":"2025-06-18","serverInfo":{"name":"test"}}}'
        )
        with (
            patch.object(CHECK.socket, "create_connection") as connect,
            patch.object(CHECK, "open_mcp_request", return_value=response) as open_request,
            patch("builtins.print"),
        ):
            self.assertEqual(
                CHECK.check_connection(13339, host="ida.example", timeout=30, connect_timeout=12), 0
            )
        connect.assert_called_once_with(("ida.example", 13339), timeout=12)
        self.assertEqual(open_request.call_args.args[0].full_url, "http://ida.example:13339/mcp")
        with patch.object(
            MCP, "open_mcp_request", return_value=io.BytesIO(b'{"result":{"content":[]}}')
        ) as open_request:
            MCP.request("tools/list", {}, host="ida.example", port=13339)
        self.assertEqual(open_request.call_args.args[0].full_url, "http://ida.example:13339/mcp")

    def test_host_rejects_urls_ports_and_paths(self):
        for host in ("", "http://192.168.1.5", "ida:13336", "ida/mcp", "user@ida", "ida?x", None):
            with self.subTest(host=host), self.assertRaises(argparse.ArgumentTypeError):
                CHECK.parse_host(host)
        self.assertEqual(CHECK.mcp_endpoint("::1", 13336), "http://[::1]:13336/mcp")

    def test_tcp_timeout_stops_before_http_and_identifies_phase(self):
        with (
            patch.object(
                CHECK.socket, "create_connection", side_effect=TimeoutError("timed out")
            ) as connect,
            patch.object(CHECK, "open_mcp_request") as http,
            patch("builtins.print") as output,
        ):
            self.assertEqual(CHECK.check_connection(connect_timeout=12, timeout=30), 1)
        connect.assert_called_once()
        http.assert_not_called()
        self.assertIn("TCP连接失败", output.call_args_list[0].args[0])
        self.assertIn("连接限时12s", output.call_args_list[0].args[0])


if __name__ == "__main__":
    unittest.main()
