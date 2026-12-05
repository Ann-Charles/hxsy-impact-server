"""Check the read-only SQLite MCP server through the official MCP client SDK.

Run through the same requirements the DSH profile uses::

    uvx --with "mcp>=2,<3" python scripts/dev/check_sqlite_mcp.py

The check starts ``scripts/dev/sqlite_mcp.py`` as a stdio subprocess, performs
the MCP handshake, lists the tool surface, compares a real resource lookup with
a direct read-only SQLite connection, exercises the row cap and the provenance
helper, and proves that every write path is rejected without changing the
database file. Exit code 0 means every check passed.
"""

from __future__ import annotations

import argparse
import asyncio
import hashlib
import json
import sqlite3
import sys
from pathlib import Path
from typing import Any

from mcp import ClientSession, StdioServerParameters
from mcp.client.stdio import stdio_client

ROOT = Path(__file__).resolve().parents[2]
SERVER = ROOT / "scripts/dev/sqlite_mcp.py"
DEFAULT_DATABASE = ROOT / "work/runtime/sqlite/impact_client_18_0_1_58.db"
UVX = Path(r"C:\Windows\System32\uvx.exe")
MCP_REQUIREMENT = "mcp>=2,<3"
EXPECTED_TOOLS = [
    "read_query",
    "list_tables",
    "describe_table",
    "database_info",
    "field_dictionary",
]
WRITE_ATTEMPTS = [
    "delete from data_item",
    "insert into dataset (singleton) values (9)",
    "update dataset set sample = 'x'",
    "drop table data_item",
    "attach database '/tmp/probe.db' as probe",
    "create table probe (id integer)",
    "pragma journal_mode = wal",
    "select 1; select 2",
]


def payload(result: Any) -> dict[str, Any]:
    structured = getattr(result, "structured_content", None) or getattr(
        result, "structuredContent", None
    )
    if structured is not None:
        return dict(structured)
    for item in result.content:
        text = getattr(item, "text", None)
        if text:
            return json.loads(text)
    return {}


def digest(path: Path) -> str:
    with path.open("rb") as handle:
        return hashlib.file_digest(handle, "sha256").hexdigest()


async def check(database: Path, uvx: Path) -> list[str]:
    failures: list[str] = []
    before = digest(database)

    direct = sqlite3.connect(f"{database.as_uri()}?mode=ro", uri=True)
    expected_name = direct.execute(
        "select display_name from items where client_id = 10067"
    ).fetchone()[0]
    expected_count = direct.execute("select count(*) from data_item").fetchone()[0]
    direct.close()

    parameters = StdioServerParameters(
        command=str(uvx),
        args=["--with", MCP_REQUIREMENT, "python", str(SERVER), "--db-path", str(database)],
        cwd=str(ROOT),
    )
    async with stdio_client(parameters, errlog=sys.stderr) as (read, write):
        async with ClientSession(read, write) as session:
            handshake = await session.initialize()
            print("protocol:", handshake.protocol_version)
            print("server:", handshake.server_info.name, handshake.server_info.version)

            names = sorted(tool.name for tool in (await session.list_tools()).tools)
            print("tools:", names)
            if names != sorted(EXPECTED_TOOLS):
                failures.append(f"unexpected tool surface: {names}")

            info = payload(await session.call_tool("database_info", {}))
            print("database_info:", {key: info.get(key) for key in ("access", "table_count")})
            if info.get("path", "").lower() != str(database).lower():
                failures.append(f"database_info path mismatch: {info.get('path')}")
            if "read-only" not in str(info.get("access", "")):
                failures.append(f"database_info does not report read-only: {info.get('access')}")

            lookup = payload(
                await session.call_tool(
                    "read_query",
                    {"sql": "select client_id, display_name from items where client_id = 10067"},
                )
            )
            if lookup.get("rows") != [[10067, expected_name]]:
                failures.append(f"resource lookup mismatch: {lookup}")
            else:
                print("read_query:", json.dumps(lookup["rows"], ensure_ascii=False))

            counted = payload(
                await session.call_tool(
                    "read_query", {"sql": "select count(*) as n from data_item"}
                )
            )
            if counted.get("rows") != [[expected_count]]:
                failures.append(f"row count mismatch: {counted}")

            capped = payload(
                await session.call_tool(
                    "read_query", {"sql": "select client_id from data_item", "max_rows": 3}
                )
            )
            print("row cap:", {key: capped.get(key) for key in ("returned", "truncated")})
            if capped.get("returned") != 3 or not capped.get("truncated"):
                failures.append(f"row cap not enforced: {capped}")

            tables = payload(await session.call_tool("list_tables", {"name_like": "data_item"}))
            if tables.get("count", 0) < 1:
                failures.append(f"list_tables found nothing: {tables}")

            described = payload(await session.call_tool("describe_table", {"table": "items"}))
            print(
                "describe_table:",
                described.get("table"),
                len(described.get("columns", [])),
                "columns",
            )
            if described.get("error") or not described.get("columns"):
                failures.append(f"describe_table failed: {described}")

            fields = payload(
                await session.call_tool(
                    "field_dictionary",
                    {"source_table": "C_Item.ini", "sql_table": "data_item", "limit": 5},
                )
            )
            print("field_dictionary:", {key: fields.get(key) for key in ("available", "returned")})
            if not fields.get("available") or fields.get("returned", 0) < 1:
                failures.append(f"field_dictionary failed: {fields}")

            unknown = payload(await session.call_tool("describe_table", {"table": "no_such_table"}))
            if "error" not in unknown:
                failures.append("unknown table was not reported as an error")

            for statement in WRITE_ATTEMPTS:
                body = payload(await session.call_tool("read_query", {"sql": statement}))
                print(f"rejected [{statement[:34]}]:", str(body.get("error", body))[:80])
                if "error" not in body:
                    failures.append(f"write path not rejected: {statement} -> {body}")

    after = digest(database)
    print("database unchanged:", before == after)
    if before != after:
        failures.append("database file changed during the check")
    return failures


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--db-path", type=Path, default=DEFAULT_DATABASE)
    parser.add_argument("--uvx", type=Path, default=UVX)
    arguments = parser.parse_args()
    database = arguments.db_path.resolve()
    if not database.is_file():
        raise SystemExit(f"SQLite database not found: {database}")
    if not arguments.uvx.is_file():
        raise SystemExit(f"uvx not found: {arguments.uvx}")
    failures = asyncio.run(check(database, arguments.uvx))
    print("FAILURES:", failures or "none")
    return 1 if failures else 0


if __name__ == "__main__":
    raise SystemExit(main())
