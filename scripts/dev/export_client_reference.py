"""Snapshot and export the audited Impact client reference resources, without changing inputs."""

import argparse
import hashlib
import json
import shutil
import sys
from datetime import UTC, datetime
from pathlib import Path

from client_reference_encoding import detect_encoding

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "src" / "tools"))
from nfs_tables import read_index, read_table  # noqa: E402


def digest(path: Path) -> str:
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def inside(path: Path, directory: str) -> Path:
    path = path.resolve()
    if not path.is_relative_to((ROOT / directory).resolve()):
        raise ValueError(f"Path must be inside {directory}: {path}")
    return path


def encoding(data: bytes) -> str:
    return detect_encoding(data)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--install", type=Path, required=True)
    parser.add_argument("--coverage", type=Path, required=True)
    parser.add_argument("--scene-index", type=Path, required=True)
    parser.add_argument("--sample", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    coverage_path = inside(args.coverage, "work/exports")
    scene_index_path = inside(args.scene_index, "work/exports")
    sample = inside(args.sample, "work/samples")
    output = inside(args.output, "work/exports")
    if sample.exists() or output.exists():
        raise FileExistsError(
            "Use new snapshot and export directories; existing artifacts are immutable."
        )
    install = args.install.resolve()
    coverage = json.loads(coverage_path.read_text(encoding="utf-8-sig"))
    expected = {
        "game.bin": coverage["game_sha256"],
        "packageindex": coverage["packageindex_sha256"],
    }
    for name, sha in expected.items():
        if digest(install / name) != sha:
            raise ValueError(f"Installed {name} differs from audited client.")
    index = read_index(install / "packageindex")
    resources = []
    for entry in coverage["tables"]:
        if entry["name"] == "lic1.ini":
            continue
        name = entry["name"] or "resource_" + entry["resource_hash"]
        kind = "data" if entry["name"] is None or name.startswith(("C_", "T_")) else "config"
        relative = "tables/" + (entry["name"] or entry["resource_hash"] + ".bin")
        resources.append(
            {
                "name": name,
                "kind": kind,
                "virtual_path": "data/db/" + name if entry["name"] else None,
                "file": relative,
                "resource_hash": entry["resource_hash"],
                "container": entry["container"],
                "offset": entry["offset"],
                "uncompressed_size": entry["size"],
                "sha256": entry["raw_sha256"],
                "translation": name.startswith("T_"),
            }
        )
    scene_index = json.loads(scene_index_path.read_text(encoding="utf-8-sig"))
    scenes = {entry["scene_key"]: entry for entry in scene_index}
    for key, entry in sorted(scenes.items()):
        resources.append(
            {
                "name": key + ".ini",
                "kind": "scene",
                "scene_key": key,
                "virtual_path": "data/scene/" + key + ".ini",
                "file": "scenes/" + key + ".ini",
                "resource_hash": entry["resource_hash"],
                "container": entry["container"],
                "offset": entry["offset"],
                "uncompressed_size": entry["uncompressed_size"],
                "translation": False,
            }
        )
    containers = sorted({entry["container"] for entry in resources})
    sample.mkdir(parents=True)
    output.mkdir(parents=True)
    manifest_files = []
    for relative in [
        "game.bin",
        "packageindex",
        "FileListPC.txt",
        "GameDataTranslateFileList_cn.txt",
        *containers,
    ]:
        source = install / relative
        target = sample / relative
        if not target.resolve().is_relative_to(sample):
            raise ValueError("Unsafe container path")
        target.parent.mkdir(parents=True, exist_ok=True)
        before = digest(source)
        shutil.copyfile(source, target)
        copied = digest(target)
        if before != copied or digest(source) != before:
            raise ValueError(f"Source changed while snapshotting: {relative}")
        manifest_files.append({"path": relative, "size": target.stat().st_size, "sha256": copied})
        if len(manifest_files) % 50 == 0:
            print(f"Snapshotted {len(manifest_files) - 4}/{len(containers)} containers", flush=True)
    hashes = {entry["path"]: entry["sha256"] for entry in manifest_files}
    grouped: dict[str, list[dict]] = {}
    for entry in resources:
        grouped.setdefault(entry["container"], []).append(entry)
    for relative, entries in grouped.items():
        blob = (sample / relative).read_bytes()
        for entry in entries:
            resource_hash = int(entry["resource_hash"], 16)
            offset, size, checksum, stamp = index[resource_hash]
            if (offset, size) != (entry["offset"], entry["uncompressed_size"]):
                raise ValueError("Audit and source index differ")
            raw, compressed = read_table(blob, offset, resource_hash, size)
            sha = hashlib.sha256(raw).hexdigest()
            if "sha256" in entry and entry["sha256"] != sha:
                raise ValueError("Audited table content changed")
            entry.update(
                {
                    "sha256": sha,
                    "container_sha256": hashes[relative],
                    "compressed_size": compressed,
                    "encoding": encoding(raw),
                    "index_checksum_raw": f"{checksum:08x}",
                    "index_stamp_raw": f"{stamp:08x}",
                }
            )
            target = output / entry["file"]
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_bytes(raw)
    for name, sha in expected.items():
        if digest(install / name) != sha or hashes[name] != sha:
            raise ValueError("Client changed during export")
    for relative in containers:
        if digest(install / relative) != hashes[relative]:
            raise ValueError(f"Installed container changed during export: {relative}")
    manifest = {
        "sample": sample.name,
        "created_utc": datetime.now(UTC).isoformat(),
        "scope": (
            "191 audited reference/configuration resources and all 975 C_Node scenes; "
            "partial client snapshot"
        ),
        "coverage_sha256": digest(coverage_path),
        "scene_index_sha256": digest(scene_index_path),
        "files": manifest_files,
    }
    (sample / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8")
    summary = {
        "format_version": 3,
        "sample": sample.name,
        "game_sha256": expected["game.bin"],
        "packageindex_sha256": expected["packageindex"],
        "manifest_sha256": digest(sample / "manifest.json"),
        "validation": (
            "stable snapshot hashes, resource headers/index, zlib EOF/length/Adler32; "
            "custom checksum unverified"
        ),
        "sources": sorted(resources, key=lambda entry: (entry["kind"], entry["name"])),
        "map_scene_links": [
            {"map_client_id": entry["map_id"], "scene_key": entry["scene_key"]}
            for entry in scene_index
        ],
    }
    (output / "summary.json").write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8")
    print(
        json.dumps(
            {
                "sample": str(sample),
                "output": str(output),
                "resources": len(resources),
                "containers": len(containers),
            }
        )
    )


if __name__ == "__main__":
    main()
