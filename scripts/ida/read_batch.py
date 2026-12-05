"""Archive a batch of read-only IDA MCP queries supplied in a private JSON job."""

import argparse
import json
import time
from datetime import UTC, datetime
from pathlib import Path

from mcp import (
    DEFAULT_HANDSHAKE_TIMEOUT,
    DEFAULT_QUERY_TIMEOUT,
    ROOT,
    add_connection_arguments,
    check_connection,
    parse_timeout,
    request,
)

READ_TOOLS = {
    "server_health",
    "py_eval",
    "decompile",
    "disasm",
    "xrefs_to",
    "find_regex",
    "survey_binary",
    "func_query",
}


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("job", type=Path)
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
    args = parser.parse_args()
    job = args.job.resolve()
    export_root = (ROOT / "work" / "exports").resolve()
    if not job.is_relative_to(export_root):
        parser.error("job must be inside work/exports/")
    queries = json.loads(job.read_text(encoding="utf-8-sig"))
    if check_connection(
        args.port,
        host=args.host,
        timeout=args.handshake_timeout,
        connect_timeout=args.connect_timeout,
    ):
        raise SystemExit(1)
    for index, query in enumerate(queries, start=1):
        if query["tool"] not in READ_TOOLS:
            parser.error("unsupported tool")
        output = (job.parent / query["output"]).resolve()
        if not output.is_relative_to(export_root) or output.exists():
            parser.error("output must be a new file inside work/exports/")
        print(
            json.dumps(
                {
                    "phase": "query_start",
                    "utc": datetime.now(UTC).isoformat(),
                    "index": index,
                    "tool": query["tool"],
                    "output": output.name,
                },
                ensure_ascii=False,
            ),
            flush=True,
        )
        started = time.monotonic()
        result = request(
            "tools/call",
            {"name": query["tool"], "arguments": query["args"]},
            host=args.host,
            port=args.port,
            timeout=args.timeout,
        )
        output.write_text(json.dumps(result, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
        structured = result.get("structuredContent")
        print(
            json.dumps(
                {
                    "phase": "query_end",
                    "index": index,
                    "elapsed_seconds": round(time.monotonic() - started, 3),
                    "output": output.name,
                    "result": structured or result,
                },
                ensure_ascii=False,
            ),
            flush=True,
        )
        if result.get("isError"):
            raise SystemExit(1)


if __name__ == "__main__":
    main()
