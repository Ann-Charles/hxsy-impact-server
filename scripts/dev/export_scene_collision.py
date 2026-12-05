"""Export current SMP2.0 collision bytes referenced by the canonical scene catalog."""

import argparse
import hashlib
import json
import sqlite3
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "src" / "tools"))
from nfs_tables import name_hash, read_index, read_table  # noqa: E402


def digest(path):
    with path.open("rb") as source:
        return hashlib.file_digest(source, "sha256").hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--database", type=Path, required=True)
    parser.add_argument("--install", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    output = args.output.resolve()
    if not output.is_relative_to(ROOT / "work" / "exports") or output.exists():
        raise ValueError("Use a fresh export directory under work/exports.")
    with sqlite3.connect(args.database.resolve().as_uri() + "?mode=ro", uri=True) as db:
        game, index_hash = db.execute(
            "SELECT game_sha256,packageindex_sha256 FROM dataset"
        ).fetchone()
        columns = {
            r[0]
            for r in db.execute(
                "SELECT DISTINCT sql_column FROM field_dictionary "
                "WHERE sql_table='scene_globe_data' AND source_column=5"
            )
        }
        if len(columns) != 1 or not columns <= {"field_005", "collision_resource_name_raw"}:
            raise ValueError("Scene collision reference layout differs.")
        column = columns.pop()
        rows = list(
            db.execute(
                f'SELECT s.scene_key,g.client_key,g."{column}" FROM scene_globe_data g '
                "JOIN source_tables s ON s.id=g.source_id"
            )
        )
    install = args.install.resolve()
    if digest(install / "game.bin") != game or digest(install / "packageindex") != index_hash:
        raise ValueError("Installation differs from the canonical current sample.")
    references = {}
    for scene, model, explicit in rows:
        name = explicit or Path(model).stem + ".smp"
        for selected in [name, Path(name).stem + ".fsmp"]:
            references.setdefault(selected.lower(), []).append(scene)
    index = read_index(install / "packageindex")
    # Impact .58 1402F6230 decodes map\\sknodemap\\ and calls
    # 140EB4ED0(2); 140EB4E70/DE0 format SMP/FSMP from that path.
    # Internal header labels can be copied between resources and never bind identity.
    output.mkdir(parents=True)
    payload_dir = output / "resources"
    payload_dir.mkdir()
    result = []
    found = set()
    containers = {}
    for name, scenes in sorted(references.items()):
        key = name_hash(name + "map/sknodemap")
        entry = index.get(key)
        if entry is None:
            continue
        bucket = name_hash(name[:4], 32)
        container = install / "nfs" / f"{bucket >> 28:x}" / f"{bucket:08x}"
        if not container.exists():
            continue
        if bucket not in containers:
            blob = container.read_bytes()
            containers.clear()
            containers[bucket] = (blob, hashlib.sha256(blob).hexdigest())
        blob, container_hash = containers[bucket]
        payload, compressed = read_table(blob, entry[0], key, entry[1])
        if payload[:8] != b"\x06\x00SMP2.0":
            raise ValueError(f"Unsupported current SMP version: {name}")
        path = payload_dir / f"{key:016x}.bin"
        path.write_bytes(payload)
        result.append(
            {
                "resource_name": name,
                "resource_hash": f"{key:016x}",
                "resource_sha256": hashlib.sha256(payload).hexdigest(),
                "container": str(container),
                "container_sha256": container_hash,
                "offset": entry[0],
                "compressed_size": compressed,
                "uncompressed_size": len(payload),
                "index_checksum_raw": f"{entry[2]:08x}",
                "index_stamp_raw": f"{entry[3]:08x}",
                "raw_file": str(path),
                "scenes": sorted(set(scenes)),
            }
        )
        found.add(name)
    if digest(install / "game.bin") != game or digest(install / "packageindex") != index_hash:
        raise ValueError("Installation changed during export.")
    manifest = {
        "game_sha256": game,
        "packageindex_sha256": index_hash,
        "installation": str(install),
        "resources": result,
        "missing": {name: scenes for name, scenes in references.items() if name not in found},
    }
    (output / "manifest.json").write_text(
        json.dumps(manifest, ensure_ascii=False, indent=2), encoding="utf-8"
    )
    print(
        json.dumps(
            {
                "resources": len(result),
                "missing": len(manifest["missing"]),
                "manifest": str(output / "manifest.json"),
            }
        )
    )


if __name__ == "__main__":
    main()
