"""Independently verify canonical KFM bytes/provenance and unchanged core SQLite rows."""

import argparse
import hashlib
import importlib.util
import json
import sqlite3
import struct
from datetime import UTC, datetime
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
EXTENSION = {"model_resource_metadata", "model_resource_fields", "model_resources"}
HEADER = b";Gamebryo KFM File Version 2.2.0.0b\n"


def sha(data):
    return hashlib.sha256(data).hexdigest()


def inside(path, folder):
    absolute = Path(path).resolve()
    if not absolute.is_relative_to((ROOT / folder).resolve()):
        raise ValueError(f"Path must remain under {folder}")
    return absolute


def core_fingerprints(connection):
    tables = [
        row[0]
        for row in connection.execute(
            "SELECT name FROM sqlite_master WHERE type='table' ORDER BY name"
        )
        if row[0] not in EXTENSION
    ]
    result = {}
    for table in tables:
        quoted = '"' + table.replace('"', '""') + '"'
        query = f"SELECT * FROM {quoted}" + (
            " ORDER BY name" if table == "sqlite_sequence" else " ORDER BY id"
        )
        digest = hashlib.sha256()
        count = 0
        for row in connection.execute(query):
            if table == "sqlite_sequence" and row[0] in EXTENSION:
                continue
            values = [
                {"blobSha256": sha(value), "bytes": len(value)}
                if isinstance(value, bytes)
                else value
                for value in row
            ]
            digest.update(
                json.dumps(values, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
                + b"\n"
            )
            count += 1
        result[table] = {"rows": count, "sha256": digest.hexdigest()}
    return result


def verify_resources(connection, manifest, sample):
    specification = importlib.util.spec_from_file_location(
        "current_nfs_verifier", ROOT / "src/tools/nfs_tables.py"
    )
    nfs = importlib.util.module_from_spec(specification)
    specification.loader.exec_module(nfs)
    index = nfs.read_index(sample / "packageindex")
    installed = Path(manifest["installed_identity"]["source"])
    assert sha((installed / "game.bin").read_bytes()) == manifest["game_sha256"]
    assert sha((installed / "packageindex").read_bytes()) == manifest["packageindex_sha256"]
    rows = connection.execute(
        "SELECT id,virtual_path,resource_hash,sha256,container_path,container_sha256,"
        "container_offset,compressed_size,uncompressed_size,index_checksum_raw,index_stamp_raw,"
        "payload,kfm_version,nif_path,model_key,nif_byte_offset,nif_byte_length "
        "FROM model_resources ORDER BY virtual_path"
    ).fetchall()
    expected = sorted(manifest["resources"], key=lambda row: row["virtual_path"])
    assert len(rows) == len(expected)
    containers = {}
    result = []
    for row, source in zip(rows, expected, strict=True):
        (
            resource_id,
            path,
            key,
            payload_sha,
            container,
            container_sha,
            offset,
            compressed,
            size,
            checksum,
            stamp,
            payload,
            version,
            nif,
            model,
            string_start,
            string_size,
        ) = row
        assert resource_id > 0 and path == source["virtual_path"] and key == source["resource_hash"]
        assert (
            payload_sha == source["resource_sha256"] == sha(payload)
            and size == len(payload) == source["uncompressed_size"]
        )
        assert payload == inside(source["raw_file"], "work").read_bytes()
        directory, filename = path.split("/")
        assert filename == source["filename"] and (
            directory == "biology"
            or directory == "char"
            and filename in {"g.kfm", "b.kfm", "l.kfm", "s.kfm"}
        ), "Only the evidenced current biology/player-body model bindings are supported"
        actual_key, relative, actual_offset, actual_size, actual_checksum, actual_stamp = (
            nfs.resource_location(filename, directory, index)
        )
        assert (
            key == f"{actual_key:016x}"
            and Path(container).resolve() == (installed / relative).resolve()
        )
        assert container == source["container"] and container_sha == source["container_sha256"]
        assert (
            offset == source["offset"] == actual_offset
            and compressed == source["compressed_size"]
            and size == actual_size
        )
        assert (
            checksum == source["index_checksum_raw"] == f"{actual_checksum:08x}"
            and stamp == source["index_stamp_raw"] == f"{actual_stamp:08x}"
        )
        if container not in containers:
            containers[container] = Path(container).read_bytes()
        assert sha(containers[container]) == container_sha
        unpacked, actual_compressed = nfs.read_table(
            containers[container], offset, actual_key, size
        )
        assert unpacked == payload and actual_compressed == compressed
        assert payload.startswith(HEADER) and payload[len(HEADER)] == 1
        length = struct.unpack_from("<i", payload, len(HEADER) + 1)[0]
        start = len(HEADER) + 5
        assert length > 0 and start + length <= len(payload)
        actual_nif = payload[start : start + length].decode("ascii")
        assert all(32 <= ord(value) <= 126 for value in actual_nif)
        basename = actual_nif.replace("\\", "/").rsplit("/", 1)[-1]
        assert basename.lower().endswith(".nif") and len(basename) > 4
        actual_model = "".join(
            chr(ord(value) + 32) if "A" <= value <= "Z" else value for value in basename[:-4]
        )
        assert (version, nif, model, string_start, string_size) == (
            "2.2.0.0b",
            actual_nif,
            actual_model,
            start,
            length,
        )
        result.append(
            {
                "id": resource_id,
                "virtualPath": path,
                "sha256": payload_sha,
                "nifPath": nif,
                "modelKey": model,
                "rowSha256": sha(
                    json.dumps(
                        [sha(value) if isinstance(value, bytes) else value for value in row],
                        ensure_ascii=False,
                        separators=(",", ":"),
                    ).encode("utf-8")
                ),
            }
        )
    assert connection.execute(
        "SELECT singleton,extension_version FROM model_resource_metadata"
    ).fetchall() == [(1, 1)]
    dictionary = connection.execute(
        "SELECT sql_column,meaning_status FROM model_resource_fields ORDER BY id"
    ).fetchall()
    assert dictionary == [
        (name, "confirmed")
        for name in (
            "virtual_path",
            "payload",
            "nif_path",
            "model_key",
            "nif_byte_offset",
            "nif_byte_length",
        )
    ]
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--database", required=True)
    parser.add_argument("--manifest", required=True)
    parser.add_argument("--sample", required=True)
    parser.add_argument("--output", required=True)
    parser.add_argument("--baseline")
    parser.add_argument(
        "--capture-existing",
        action="store_true",
        help="Verify the already-imported manifest and capture a pre-extension baseline",
    )
    args = parser.parse_args()
    database = inside(args.database, "work/runtime/sqlite")
    manifest_path = inside(args.manifest, "work/exports")
    sample = inside(args.sample, "work/samples")
    output = inside(args.output, "work/exports")
    assert not output.exists()
    manifest = json.loads(manifest_path.read_text(encoding="utf-8-sig"))
    before = sha(database.read_bytes())
    with sqlite3.connect(database.as_uri() + "?mode=ro", uri=True) as connection:
        assert connection.execute("PRAGMA user_version").fetchone()[0] == 5
        assert connection.execute("PRAGMA application_id").fetchone()[0] == 0x48585344
        assert connection.execute(
            "SELECT game_sha256,packageindex_sha256 FROM dataset"
        ).fetchall() == [(manifest["game_sha256"], manifest["packageindex_sha256"])]
        assert sha((sample / "game.bin").read_bytes()) == manifest["game_sha256"]
        assert sha((sample / "packageindex").read_bytes()) == manifest["packageindex_sha256"]
        assert connection.execute("PRAGMA integrity_check").fetchall() == [("ok",)]
        assert not connection.execute("PRAGMA foreign_key_check").fetchall()
        for name, sql in connection.execute(
            "SELECT name,sql FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%'"
        ):
            assert "id INTEGER PRIMARY KEY AUTOINCREMENT" in sql, name
        core = core_fingerprints(connection)
        if args.baseline or args.capture_existing:
            assert not (args.baseline and args.capture_existing)
            resources = verify_resources(connection, manifest, sample)
            model_sequence = connection.execute(
                "SELECT seq FROM sqlite_sequence WHERE name='model_resources'"
            ).fetchone()[0]
        else:
            model_sequence = None
        previous_resources = []
        if args.baseline:
            baseline_path = inside(args.baseline, "work/exports")
            baseline = json.loads(baseline_path.read_text(encoding="utf-8-sig"))
            assert baseline["coreTables"] == core, (
                "Existing core bytes/IDs/field dictionary changed"
            )
            previous_resources = baseline.get("modelResources", [])
            current_resources = {row["virtualPath"]: row for row in resources}
            for row in previous_resources:
                assert row["virtualPath"] in current_resources, (
                    "An existing model resource was removed"
                )
                assert all(
                    current_resources[row["virtualPath"]].get(key) == value
                    for key, value in row.items()
                ), "Existing model bytes/provenance/ID changed"
            if baseline.get("modelResourceSequence") is not None:
                assert model_sequence == baseline["modelResourceSequence"] + len(resources) - len(
                    previous_resources
                ), "Existing model AUTOINCREMENT sequence was not preserved"
        elif not args.capture_existing:
            assert not connection.execute(
                "SELECT name FROM sqlite_master WHERE name IN "
                "('model_resource_metadata','model_resource_fields','model_resources')"
            ).fetchall()
            resources = []
    assert before == sha(database.read_bytes()), "Read-only verification changed canonical DB"
    report = {
        "verifiedUtc": datetime.now(UTC).isoformat(),
        "result": "passed",
        "databaseSha256": before,
        "manifestSha256": sha(manifest_path.read_bytes()),
        "coreSchemaVersion": 5,
        "modelExtensionVersion": 1 if resources else None,
        "coreTables": core,
        "modelResources": resources,
        "modelResourceSequence": model_sequence,
        "existingModelRowsAndIdsUnchanged": bool(args.baseline and previous_resources),
        "coreRowsAndIdsUnchanged": bool(args.baseline),
        "nativeAnimationEligibility": False,
    }
    output.parent.mkdir(parents=True, exist_ok=True)
    with output.open("x", encoding="utf-8", newline="\n") as stream:
        stream.write(json.dumps(report, ensure_ascii=False, indent=2) + "\n")
    print(
        json.dumps(
            {
                "output": str(output),
                "sha256": sha(output.read_bytes()),
                "databaseSha256": before,
                "coreTables": len(core),
                "modelResources": len(resources),
                "result": "passed",
            }
        )
    )


if __name__ == "__main__":
    main()
