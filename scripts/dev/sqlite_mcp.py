"""Serve one SQLite database to MCP clients over stdio, strictly read-only.

Launched by the DeepSeek Harness MCP client (``@deepseek-ai/dsh-mcp-client``)::

    uvx --with "mcp>=2,<3" python scripts/dev/sqlite_mcp.py --db-path <database>

Every connection opens the file with SQLite ``mode=ro``, sets ``PRAGMA
query_only`` and denies write opcodes through an authorizer, so no tool can
change the canonical client reference database. Ad-hoc resource lookups
therefore no longer need a throwaway script under ``work/tmp``.

The tool surface mirrors the usual SQLite MCP shape (``read_query``,
``list_tables``, ``describe_table``) plus the provenance helpers this project
requires before reading a value out of an unconfirmed column. Rejections and
dataset errors come back as ``{"error": ...}`` payloads so the caller sees the
reason instead of a generic transport failure.
"""

from __future__ import annotations

import argparse
import hashlib
import sqlite3
from datetime import UTC, datetime
from pathlib import Path
from typing import Any

from mcp.server.mcpserver import MCPServer

DEFAULT_MAX_ROWS = 200
MAX_MAX_ROWS = 2000
MAX_CELL_CHARS = 400
MAX_EVIDENCE_CHARS = 600

# Persistent-write opcodes the authorizer always denies. Reads never trigger
# them, so denying them cannot break a legitimate query.
DENIED_ACTIONS = frozenset(
    {
        sqlite3.SQLITE_INSERT,
        sqlite3.SQLITE_UPDATE,
        sqlite3.SQLITE_DELETE,
        sqlite3.SQLITE_CREATE_INDEX,
        sqlite3.SQLITE_CREATE_TABLE,
        sqlite3.SQLITE_CREATE_TEMP_INDEX,
        sqlite3.SQLITE_CREATE_TEMP_TABLE,
        sqlite3.SQLITE_CREATE_TEMP_TRIGGER,
        sqlite3.SQLITE_CREATE_TEMP_VIEW,
        sqlite3.SQLITE_CREATE_TRIGGER,
        sqlite3.SQLITE_CREATE_VIEW,
        sqlite3.SQLITE_DROP_INDEX,
        sqlite3.SQLITE_DROP_TABLE,
        sqlite3.SQLITE_DROP_TEMP_INDEX,
        sqlite3.SQLITE_DROP_TEMP_TABLE,
        sqlite3.SQLITE_DROP_TEMP_TRIGGER,
        sqlite3.SQLITE_DROP_TEMP_VIEW,
        sqlite3.SQLITE_DROP_TRIGGER,
        sqlite3.SQLITE_DROP_VIEW,
        sqlite3.SQLITE_ALTER_TABLE,
        sqlite3.SQLITE_REINDEX,
        sqlite3.SQLITE_ANALYZE,
        sqlite3.SQLITE_ATTACH,
        sqlite3.SQLITE_DETACH,
        sqlite3.SQLITE_SAVEPOINT,
    }
)

INSTRUCTIONS = (
    "只读规范资料库入口。先用 list_tables/describe_table 确认表名与列，"
    "再用 field_dictionary 核对 source_tables/source_layouts/field_dictionary "
    "确认字段语义，最后用 read_query 按原始 client_id/client_key 查询；"
    "库内自增 id 不是客户端 ID。任何写操作都会被拒绝。"
)

server = MCPServer(name="sqlite-reference", version="1.0.0", instructions=INSTRUCTIONS)

_db_path: Path | None = None


def _authorize(
    action: int,
    arg1: str | None,
    arg2: str | None,
    db: str | None,
    trigger: str | None,
) -> int:
    del arg1, arg2, db, trigger
    return sqlite3.SQLITE_DENY if action in DENIED_ACTIONS else sqlite3.SQLITE_OK


def _connect() -> sqlite3.Connection:
    if _db_path is None:
        raise RuntimeError("no database bound; start the server with --db-path")
    connection = sqlite3.connect(f"{_db_path.as_uri()}?mode=ro", uri=True)
    connection.row_factory = sqlite3.Row
    connection.execute("pragma query_only = on")
    connection.set_authorizer(_authorize)
    return connection


def _failure(error: Exception) -> dict[str, Any]:
    return {"error": f"{type(error).__name__}: {error}"}


def _cell(value: Any) -> Any:
    if isinstance(value, (bytes, bytearray, memoryview)):
        return f"<blob {len(bytes(value))} bytes>"
    if isinstance(value, str) and len(value) > MAX_CELL_CHARS:
        return f"{value[:MAX_CELL_CHARS]}…<{len(value) - MAX_CELL_CHARS} chars omitted>"
    return value


def _rows(cursor: sqlite3.Cursor, limit: int) -> tuple[list[list[Any]], bool]:
    fetched = cursor.fetchmany(limit + 1)
    truncated = len(fetched) > limit
    return [[_cell(value) for value in row] for row in fetched[:limit]], truncated


def _quote(identifier: str) -> str:
    return '"' + identifier.replace('"', '""') + '"'


def _resolve_table(connection: sqlite3.Connection, table: str) -> str:
    row = connection.execute(
        "select name from sqlite_master where type in ('table','view') and lower(name) = lower(?)",
        (table,),
    ).fetchone()
    if row is None:
        raise ValueError(f"unknown table or view: {table}")
    return str(row["name"])


def _has_table(connection: sqlite3.Connection, table: str) -> bool:
    row = connection.execute(
        "select 1 from sqlite_master where type = 'table' and name = ?", (table,)
    ).fetchone()
    return row is not None


def _read_query(sql: str, max_rows: int) -> dict[str, Any]:
    limit = max(1, min(int(max_rows), MAX_MAX_ROWS))
    statement = sql.strip().rstrip(";").strip()
    if not statement:
        raise ValueError("SQL must not be empty")
    keyword = statement.split(None, 1)[0].lower()
    if keyword not in {"select", "with", "explain", "pragma"}:
        raise ValueError(f"only SELECT/WITH/EXPLAIN/PRAGMA is allowed, got: {keyword}")
    with _connect() as connection:
        try:
            cursor = connection.execute(statement)
        except sqlite3.ProgrammingError as error:
            raise ValueError(f"one statement per call only: {error}") from error
        if cursor.description is None:
            raise ValueError(f"statement returns no rows: {keyword}")
        columns = [item[0] for item in cursor.description]
        rows, truncated = _rows(cursor, limit)
    return {
        "columns": columns,
        "rows": rows,
        "returned": len(rows),
        "truncated": truncated,
        "row_cap": limit,
    }


@server.tool(description="只读执行单条查询语句（SELECT/WITH/EXPLAIN 或只读 PRAGMA）。")
def read_query(sql: str, max_rows: int = DEFAULT_MAX_ROWS) -> dict[str, Any]:
    """Run one read-only statement and return capped rows as JSON.

    Args:
        sql: One SELECT/WITH/EXPLAIN/PRAGMA statement; no trailing second statement.
        max_rows: Row cap for this call (1..2000); the reply reports truncation.
    """
    try:
        return _read_query(sql, max_rows)
    except (ValueError, sqlite3.Error) as error:
        return _failure(error)


@server.tool(description="列出资料库的表和视图，可按名称子串过滤。")
def list_tables(name_like: str = "") -> dict[str, Any]:
    """List tables and views, optionally filtered by a case-insensitive substring.

    Args:
        name_like: Substring matched against the table or view name; empty lists everything.
    """
    try:
        with _connect() as connection:
            rows, truncated = _rows(
                connection.execute(
                    "select name, type from sqlite_master where type in ('table','view') "
                    "and name not like 'sqlite_%' and name like ? order by type, name",
                    (f"%{name_like}%",),
                ),
                MAX_MAX_ROWS,
            )
    except (ValueError, sqlite3.Error) as error:
        return _failure(error)
    return {
        "tables": [{"name": name, "type": kind} for name, kind in rows],
        "count": len(rows),
        "truncated": truncated,
    }


def _describe_table(table: str) -> dict[str, Any]:
    with _connect() as connection:
        name = _resolve_table(connection, table)
        columns = [
            {
                "name": row["name"],
                "type": row["type"],
                "not_null": bool(row["notnull"]),
                "default": row["dflt_value"],
                "primary_key": int(row["pk"]),
            }
            for row in connection.execute(f"pragma table_info({_quote(name)})")
        ]
        indexes = []
        for index in connection.execute(f"pragma index_list({_quote(name)})"):
            index_name = str(index["name"])
            index_columns = [
                str(item["name"])
                for item in connection.execute(f"pragma index_info({_quote(index_name)})")
            ]
            indexes.append(
                {"name": index_name, "unique": bool(index["unique"]), "columns": index_columns}
            )
        try:
            row_count: int | None = int(
                connection.execute(f"select count(*) from {_quote(name)}").fetchone()[0]
            )
        except sqlite3.DatabaseError:
            row_count = None
    return {"table": name, "columns": columns, "indexes": indexes, "row_count": row_count}


@server.tool(description="查看单表列定义、索引和当前行数。")
def describe_table(table: str) -> dict[str, Any]:
    """Describe one table or view: columns, indexes and current row count.

    Args:
        table: Table or view name as reported by list_tables.
    """
    try:
        return _describe_table(table)
    except (ValueError, sqlite3.Error) as error:
        return _failure(error)


def _database_info(include_hash: bool, include_dataset: bool) -> dict[str, Any]:
    if _db_path is None:
        raise RuntimeError("no database bound; start the server with --db-path")
    stat = _db_path.stat()
    with _connect() as connection:
        application_id = int(connection.execute("pragma application_id").fetchone()[0])
        user_version = int(connection.execute("pragma user_version").fetchone()[0])
        table_count = int(
            connection.execute(
                "select count(*) from sqlite_master where type = 'table' "
                "and name not like 'sqlite_%'"
            ).fetchone()[0]
        )
        dataset: dict[str, Any] | None = None
        if include_dataset and _has_table(connection, "dataset"):
            row = connection.execute(
                "select sample, game_sha256, packageindex_sha256, imported_utc from dataset limit 1"
            ).fetchone()
            if row is not None:
                dataset = {key: _cell(row[key]) for key in row.keys()}
    info: dict[str, Any] = {
        "path": str(_db_path),
        "size_bytes": stat.st_size,
        "modified_utc": datetime.fromtimestamp(stat.st_mtime, UTC).isoformat(),
        "access": "read-only (mode=ro, query_only)",
        "application_id": hex(application_id),
        "schema_user_version": user_version,
        "table_count": table_count,
    }
    if dataset is not None:
        info["dataset"] = dataset
    if include_hash:
        with _db_path.open("rb") as handle:
            info["sha256"] = hashlib.file_digest(handle, "sha256").hexdigest()
    return info


@server.tool(
    description="报告库文件身份：路径、大小、修改时间、application_id、schema 版本、可选 SHA-256。"
)
def database_info(include_hash: bool = False, include_dataset: bool = True) -> dict[str, Any]:
    """Report the served database identity and, on request, its content hash.

    Args:
        include_hash: Compute the full-file SHA-256 (slow on the full reference database).
        include_dataset: Include the dataset identity row when the database has one.
    """
    try:
        return _database_info(include_hash, include_dataset)
    except (ValueError, OSError, sqlite3.Error) as error:
        return _failure(error)


def _field_dictionary(source_table: str, sql_table: str, limit: int) -> dict[str, Any]:
    cap = max(1, min(int(limit), MAX_MAX_ROWS))
    with _connect() as connection:
        required = ("source_tables", "source_layouts", "field_dictionary")
        missing = [name for name in required if not _has_table(connection, name)]
        if missing:
            return {"available": False, "missing_tables": missing, "path": str(_db_path)}
        sources, _ = _rows(
            connection.execute(
                "select id, table_name, kind, virtual_path, column_count, record_count "
                "from source_tables where table_name like ? or virtual_path like ? "
                "order by table_name limit ?",
                (f"%{source_table}%", f"%{source_table}%", cap),
            ),
            cap,
        )
        layouts, _ = _rows(
            connection.execute(
                "select s.table_name, l.section_name, l.sql_table, l.column_count, "
                "l.record_count from source_layouts l join source_tables s on s.id = l.source_id "
                "where s.table_name like ? or l.sql_table like ? "
                "order by s.table_name, l.section_name limit ?",
                (f"%{source_table}%", f"%{sql_table}%", cap),
            ),
            cap,
        )
        fields, truncated = _rows(
            connection.execute(
                "select source_table, section_name, source_column, sql_table, sql_column, "
                "meaning_status, substr(evidence, 1, ?) as evidence from field_dictionary "
                "where source_table like ? and sql_table like ? order by source_table, id limit ?",
                (MAX_EVIDENCE_CHARS, f"%{source_table}%", f"%{sql_table}%", cap),
            ),
            cap,
        )
    return {
        "available": True,
        "sources": sources,
        "layouts": layouts,
        "fields": fields,
        "returned": len(fields),
        "truncated": truncated,
        "row_cap": cap,
    }


@server.tool(
    description="按来源核对字段：source_tables/source_layouts/field_dictionary 的来源与确认状态。"
)
def field_dictionary(
    source_table: str = "", sql_table: str = "", limit: int = 300
) -> dict[str, Any]:
    """Return source provenance, layout and field semantics for a source or SQL table.

    Args:
        source_table: Source file name substring, for example C_Item.ini.
        sql_table: SQL table substring, for example data_item.
        limit: Row cap for the field rows (1..2000).
    """
    try:
        return _field_dictionary(source_table, sql_table, limit)
    except (ValueError, sqlite3.Error) as error:
        return _failure(error)


def main() -> None:
    global _db_path
    parser = argparse.ArgumentParser(description="Read-only SQLite MCP server over stdio.")
    parser.add_argument("--db-path", type=Path, required=True, help="SQLite database file to serve")
    arguments = parser.parse_args()
    resolved = arguments.db_path.expanduser().resolve()
    if not resolved.is_file():
        raise SystemExit(f"SQLite database not found: {resolved}")
    _db_path = resolved
    server.run(transport="stdio")


if __name__ == "__main__":
    main()
