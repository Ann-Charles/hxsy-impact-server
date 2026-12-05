"""Repair legacy Latin-1 config/scene imports from hash-verified archived bytes."""

import argparse
import hashlib
import json
import sqlite3
from pathlib import Path

from client_reference_encoding import resolve_encoding
from verify_client_reference import parse, quote

ROOT = Path(__file__).resolve().parents[2]


def repair(connection: sqlite3.Connection, game: str, index: str) -> list[dict]:
    identity = connection.execute(
        "SELECT game_sha256,packageindex_sha256 FROM dataset WHERE singleton=1"
    ).fetchone()
    if identity != (game, index):
        raise ValueError("Client identity differs")
    results = []
    with connection:
        connection.execute("BEGIN IMMEDIATE")
        sources = connection.execute(
            "SELECT s.id,s.table_name,s.kind,s.table_sha256,p.payload "
            "FROM source_tables s JOIN source_payloads p ON p.source_id=s.id "
            "WHERE s.encoding='latin-1' ORDER BY s.id"
        ).fetchall()
        for sid, name, kind, sha, payload in sources:
            if hashlib.sha256(payload).hexdigest() != sha:
                raise ValueError(f"Archived source hash differs: {name}")
            codec = resolve_encoding(payload, "latin-1")
            if codec == "latin-1":
                continue
            if kind not in ("config", "scene"):
                raise ValueError(f"Typed data source needs business projection rebuild: {name}")
            old = parse({"name": name, "kind": kind, "encoding": "latin-1"}, payload)
            new = parse({"name": name, "kind": kind, "encoding": codec}, payload)
            layouts = connection.execute(
                "SELECT section_name,sql_table,record_count FROM source_layouts WHERE source_id=?",
                (sid,),
            ).fetchall()
            if {row[0] for row in layouts} != set(old) or set(new) != set(old):
                raise ValueError(f"Source sections differ: {name}")
            changed = 0
            for section, table, count in layouts:
                dictionary = connection.execute(
                    "SELECT source_column,sql_table,sql_column FROM field_dictionary "
                    "WHERE source_id=? AND section_name=? ORDER BY source_column",
                    (sid, section),
                ).fetchall()
                if [row[0] for row in dictionary] != list(range(1, len(dictionary) + 1)):
                    raise ValueError(f"Non-contiguous field dictionary: {name}/{section}")
                if any(row[1] != table for row in dictionary):
                    raise ValueError(f"Overflow fields require explicit repair: {name}/{section}")
                fields = [row[2] for row in dictionary]
                columns = ["field_count", "entry_key", "value_raw", "raw_text", *fields]
                rows = connection.execute(
                    f"SELECT source_row,{','.join(map(quote, columns))} FROM {quote(table)} "
                    "WHERE source_id=? AND section_name=? ORDER BY source_row",
                    (sid, section),
                ).fetchall()
                if len(rows) != count or len(old[section]) != count or len(new[section]) != count:
                    raise ValueError(f"Source row count differs: {name}/{section}")
                for stored, previous, corrected in zip(
                    rows, old[section], new[section], strict=True
                ):
                    row, values, key, value, raw = previous
                    expected = (row, len(values), key, value, raw, *values)
                    expected += (None,) * (len(stored) - len(expected))
                    if stored != expected:
                        raise ValueError(f"Stored fields differ from archived bytes: {name}:{row}")
                    new_row, new_values, new_key, new_value, new_raw = corrected
                    if new_row != row or len(new_values) != len(values):
                        raise ValueError(f"Encoding changes row structure: {name}:{row}")
                    updated = (len(new_values), new_key, new_value, new_raw, *new_values)
                    updated += (None,) * (len(columns) - len(updated))
                    if updated == stored[1:]:
                        continue
                    cursor = connection.execute(
                        f"UPDATE {quote(table)} SET "
                        + ",".join(f"{quote(col)}=?" for col in columns)
                        + " WHERE source_id=? AND section_name=? AND source_row=?",
                        (*updated, sid, section, row),
                    )
                    if cursor.rowcount != 1:
                        raise ValueError(f"Non-unique source row: {name}:{row}")
                    checked = connection.execute(
                        f"SELECT {','.join(map(quote, columns))} FROM {quote(table)} "
                        "WHERE source_id=? AND section_name=? AND source_row=?",
                        (sid, section, row),
                    ).fetchone()
                    if checked != updated:
                        raise ValueError(f"Repaired fields differ: {name}:{row}")
                    changed += 1
            connection.execute("UPDATE source_tables SET encoding=? WHERE id=?", (codec, sid))
            results.append({"source": name, "sha256": sha, "encoding": codec, "rows": changed})
    return results


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--database", type=Path, required=True)
    parser.add_argument("--game-sha256", required=True)
    parser.add_argument("--packageindex-sha256", required=True)
    parser.add_argument("--backup", type=Path, required=True)
    args = parser.parse_args()
    database, backup = args.database.resolve(), args.backup.resolve()
    if not database.is_relative_to(ROOT / "work/runtime/sqlite") or not database.is_file():
        raise ValueError("Use an existing canonical database under work/runtime/sqlite")
    if not backup.is_relative_to(ROOT / "work/runtime/sqlite/backups") or backup.exists():
        raise ValueError("Use a new backup path under work/runtime/sqlite/backups")
    if any(Path(str(database) + suffix).exists() for suffix in ("-wal", "-shm", "-journal")):
        raise ValueError("Stop database consumers and checkpoint SQLite first")
    backup.parent.mkdir(parents=True, exist_ok=True)
    with sqlite3.connect(database, timeout=1) as connection:
        with sqlite3.connect(backup) as saved:
            connection.backup(saved)
        result = repair(connection, args.game_sha256, args.packageindex_sha256)
        if connection.execute("PRAGMA quick_check").fetchone() != ("ok",):
            raise ValueError("SQLite integrity check failed")
    print(json.dumps({"backup": str(backup), "sources": result}, ensure_ascii=True))


if __name__ == "__main__":
    main()
