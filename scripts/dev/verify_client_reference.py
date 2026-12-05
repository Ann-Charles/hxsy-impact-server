"""Independently compare every exported reference field and archived byte with SQLite."""

import argparse
import hashlib
import json
import re
import sqlite3
from collections import Counter
from datetime import UTC, datetime
from pathlib import Path

from client_reference_encoding import resolve_encoding

ROOT = Path(__file__).resolve().parents[2]


def inside(path: Path, root: str) -> Path:
    path = path.resolve()
    if not path.is_relative_to((ROOT / root).resolve()):
        raise ValueError(f"Path must be inside {root}")
    return path


def quote(value: str) -> str:
    return '"' + value.replace('"', '""') + '"'


def parse(source: dict, payload: bytes) -> dict:
    # The Windows client and .NET use code page 950; Python's plain big5 differs
    # for characters such as A145 (U+2027 in CP950, U+2022 in big5).
    codec = "cp950" if source["encoding"] == "big5" else source["encoding"]
    text = payload.decode(codec).lstrip("\ufeff")
    if source["kind"] == "data":
        header = re.match(r"^\|?(V[^|,\r\n]+)\|([0-9]+)\|", text)
        if header:
            width = int(header[2])
            tokens = text.lstrip("|").split("|")
            assert not tokens[-1].strip() and (len(tokens) - 3) % width == 0
            start = 2 + (width if source["translation"] else 0)
            rows = []
            for position in range(start, len(tokens) - 1, width):
                fields = tokens[position : position + width]
                fields[0] = fields[0].strip("\r\n")
                rows.append((len(rows), fields, None, None, None))
            return {"": rows}
        header = re.match(r"^(V[^,\r\n]+),([0-9]+),", text)
        assert header, source["name"]
        width = int(header[2])
        rows = []
        for line in text.split("\n")[1:]:
            line = line.rstrip("\r")
            if not line.strip():
                continue
            fields = line.split(",")
            if len(fields) == width + 1 and fields[-1] == "":
                fields.pop()
            assert len(fields) == width
            rows.append((len(rows), fields, None, None, line))
        return {"": rows}
    sections = {}
    section = "preamble"
    for position, line in enumerate(text.split("\n")):
        line = line.rstrip("\r")
        header = re.fullmatch(r"\[([^\]]+)\](?:,)?\s*", line)
        if header:
            section = header[1]
            sections.setdefault(section, [])
            continue
        if not line.strip():
            continue
        key = value = None
        if source["kind"] == "config" and "=" in line:
            key, value = line.split("=", 1)
            fields = [key, *value.split(",")]
        else:
            fields = line.split(",")
            if len(fields) > 1 and fields[-1] == "":
                fields.pop()
        sections.setdefault(section, []).append((position, fields, key, value, line))
    return sections or {"preamble": []}


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--export", type=Path, required=True)
    parser.add_argument("--database", type=Path, required=True)
    parser.add_argument("--report", type=Path, required=True)
    args = parser.parse_args()
    export = inside(args.export, "work/exports")
    database = inside(args.database, "work/runtime/sqlite")
    report = inside(args.report, "work/exports")
    summary = json.loads((export / "summary.json").read_text(encoding="utf-8"))
    connection = sqlite3.connect(database.as_uri() + "?mode=ro", uri=True)
    assert connection.execute("PRAGMA user_version").fetchone() == (5,)
    assert connection.execute("PRAGMA application_id").fetchone() == (1213748036,)
    assert connection.execute("PRAGMA integrity_check").fetchall() == [("ok",)]
    assert connection.execute("PRAGMA foreign_key_check").fetchall() == []
    identity = connection.execute(
        "SELECT sample,game_sha256,packageindex_sha256 FROM dataset"
    ).fetchall()
    assert identity == [(summary["sample"], summary["game_sha256"], summary["packageindex_sha256"])]
    schema = connection.execute(
        "SELECT name,sql FROM sqlite_master WHERE type='table' AND name<>'sqlite_sequence'"
    ).fetchall()
    assert all("id INTEGER PRIMARY KEY AUTOINCREMENT" in sql for _, sql in schema)
    assert connection.execute("SELECT count(*) FROM source_tables").fetchone() == (
        len(summary["sources"]),
    )
    physical = Counter()
    counts = Counter()
    details = []
    for source in summary["sources"]:
        path = (export / source["file"]).resolve()
        assert path.is_relative_to(export)
        payload = path.read_bytes()
        assert hashlib.sha256(payload).hexdigest() == source["sha256"]
        source = {**source, "encoding": resolve_encoding(payload, source["encoding"])}
        archived = connection.execute(
            "SELECT s.id,s.resource_hash,s.table_sha256,s.encoding,p.payload "
            "FROM source_tables s JOIN source_payloads p ON p.source_id=s.id "
            "WHERE s.table_name=?",
            (source["name"],),
        ).fetchone()
        assert archived and archived[1:] == (
            source["resource_hash"],
            source["sha256"],
            source["encoding"],
            payload,
        )
        source_id = archived[0]
        sections = parse(source, payload)
        layouts = connection.execute(
            "SELECT section_name,sql_table,column_count,record_count FROM source_layouts "
            "WHERE source_id=?",
            (source_id,),
        ).fetchall()
        assert {layout[0] for layout in layouts} == set(sections)
        source_records = 0
        for section, table, width, record_count in layouts:
            expected = sections[section]
            assert len(expected) == record_count
            dictionary = connection.execute(
                "SELECT source_column,sql_table,sql_column FROM field_dictionary "
                "WHERE source_id=? AND section_name=? ORDER BY source_column",
                (source_id, section),
            ).fetchall()
            assert [entry[0] for entry in dictionary] == list(range(1, width + 1))
            columns = [entry[2] for entry in dictionary if entry[1] == table]
            assert len(columns) == min(width, 256)
            assert all(
                entry[1:] == ("source_extra_fields", "value")
                for entry in dictionary[len(columns) :]
            )
            extras = iter(
                connection.execute(
                    "SELECT source_row,field_ordinal,value FROM source_extra_fields "
                    "WHERE source_id=? AND section_name=? ORDER BY source_row,field_ordinal",
                    (source_id, section),
                )
            )
            rows = connection.execute(
                "SELECT id,source_row,field_count,entry_key,value_raw,raw_text,client_id,"
                + ",".join(map(quote, columns))
                + f" FROM {quote(table)} WHERE source_id=? AND section_name=? ORDER BY source_row",
                (source_id, section),
            )
            actual_count = 0
            for row in rows:
                position, fields, key, value, raw = expected[actual_count]
                assert row[0] > 0 and row[1:6] == (
                    position,
                    len(fields),
                    key,
                    value,
                    raw,
                ), (source["name"], section, position)
                client_id = (
                    int(fields[0])
                    if re.fullmatch(r"[0-9]{1,10}", fields[0]) and int(fields[0]) <= 0xFFFFFFFF
                    else None
                )
                assert row[6] == client_id
                # Shared scene tables can be wider than this particular source layout.
                assert list(row[7:]) == fields[: len(columns)] + [None] * max(
                    0, len(columns) - len(fields)
                ), (source["name"], section, position)
                for index in range(len(columns), len(fields)):
                    assert next(extras) == (position, index + 1, fields[index])
                    counts["extra_fields"] += 1
                counts["source_fields"] += len(fields)
                actual_count += 1
            assert actual_count == len(expected) and next(extras, None) is None
            physical[table] += actual_count
            source_records += actual_count
        counts["records"] += source_records
        details.append({"name": source["name"], "records": source_records})
        if len(details) % 100 == 0:
            print(f"Verified {len(details)}/{len(summary['sources'])} sources", flush=True)
    for table, count in physical.items():
        assert connection.execute(f"SELECT count(*) FROM {quote(table)}").fetchone() == (count,)
    assert connection.execute("SELECT count(*) FROM source_extra_fields").fetchone() == (
        counts["extra_fields"],
    )
    links = connection.execute(
        "SELECT l.map_client_id,s.scene_key,n.client_id FROM map_scene_links l "
        "JOIN source_tables s ON s.id=l.scene_source_id JOIN data_node n ON n.id=l.map_row_id "
        "ORDER BY l.map_client_id"
    ).fetchall()
    assert links == [
        (entry["map_client_id"], entry["scene_key"], entry["map_client_id"])
        for entry in sorted(summary["map_scene_links"], key=lambda entry: entry["map_client_id"])
    ]
    result = {
        "verified_utc": datetime.now(UTC).isoformat(),
        "database": str(database),
        "database_sha256": hashlib.file_digest(database.open("rb"), "sha256").hexdigest(),
        "schema_version": 5,
        "game_sha256": summary["game_sha256"],
        "packageindex_sha256": summary["packageindex_sha256"],
        "sources": len(details),
        "source_kinds": dict(Counter(source["kind"] for source in summary["sources"])),
        "encodings": dict(Counter(source["encoding"] for source in summary["sources"])),
        "physical_data_tables": len(physical),
        "all_tables": len(schema),
        "map_scene_links": len(links),
        **counts,
        "source_records": details,
    }
    report.parent.mkdir(parents=True, exist_ok=True)
    with report.open("x", encoding="utf-8") as stream:
        json.dump(result, stream, ensure_ascii=False, indent=2)
        stream.write("\n")
    print(json.dumps({key: value for key, value in result.items() if key != "source_records"}))


if __name__ == "__main__":
    main()
