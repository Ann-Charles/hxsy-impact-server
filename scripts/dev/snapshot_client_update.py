"""Snapshot client resources from an install using catalog or pinned name locators."""

import argparse
import hashlib
import itertools
import json
import re
import shutil
import sqlite3
import string
import struct
import sys
from collections import Counter
from datetime import UTC, datetime
from pathlib import Path

from client_reference_encoding import detect_encoding

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "src" / "tools"))
from nfs_tables import name_hash, read_index, read_table, resource_location  # noqa: E402


def digest(path: Path) -> str:
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def save(path: Path, value: dict) -> None:
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def pipe_rows(raw: bytes):
    codec = detect_encoding(raw)
    tokens = raw.decode("cp950" if codec == "big5" else codec).lstrip("\ufeff|").split("|")
    width = int(tokens[1])
    if not tokens[0].startswith("V") or tokens[-1].strip() or (len(tokens) - 3) % width:
        raise ValueError("Updated pipe table has an invalid header/field count")
    return [tokens[at : at + width] for at in range(2, len(tokens) - 1, width)]


def read_locator_manifest(path: Path) -> dict:
    plan = json.loads(path.read_text(encoding="utf-8"))
    if plan["format_version"] != 1:
        raise ValueError("Unsupported client bootstrap manifest format")
    for item in plan["references"]:
        if (
            item["kind"] not in {"data", "config"}
            or not re.fullmatch(r"[A-Za-z0-9_.-]+", item["name"])
            or item["name"] in {".", ".."}
            or not re.fullmatch(r"nfs/[0-9a-f]/[0-9a-f]{8}", item["container"])
            or not re.fullmatch(r"[0-9a-f]{16}", item["resource_hash"])
        ):
            raise ValueError("Invalid reference locator in the client bootstrap manifest")
    for model in plan["model_paths"]:
        if not re.fullmatch(r"(?:[a-z0-9_-]+/)+[a-z0-9_-]+\.kfm", model):
            raise ValueError(f"Invalid model locator: {model}")
    for name in plan["collision_names"]:
        if not re.fullmatch(r"[a-z0-9_.-]+\.(?:smp|fsmp)", name):
            raise ValueError(f"Invalid collision locator: {name}")
    return plan


def revision_difference(plan: dict, game: str, index_hash: str) -> str:
    if plan["game_sha256"] != game:
        return (
            "game-and-index-changed"
            if plan["packageindex_sha256"] != index_hash
            else "game-changed"
        )
    return "index-changed" if plan["packageindex_sha256"] != index_hash else "exact"


def load_bootstrap_manifest(path: Path, install: Path) -> tuple[dict, str, str]:
    plan = read_locator_manifest(path)
    game, index_hash = digest(install / "game.bin"), digest(install / "packageindex")
    difference = revision_difference(plan, game, index_hash)
    if difference != "exact":
        raise ValueError(
            f"Client revision {difference}. game.bin SHA-256: {game} "
            f"(expected {plan['game_sha256']}); packageindex SHA-256: {index_hash} "
            f"(expected {plan['packageindex_sha256']}). "
            "Use --candidate on bootstrap_client_reference.py to inspect the installed revision."
        )
    index = read_index(install / "packageindex")
    for item in plan["references"]:
        if int(item["resource_hash"], 16) not in index:
            raise ValueError(f"Required resource missing from packageindex: {item['name']}")
        if not (install / item["container"]).is_file():
            raise ValueError(f"Client download lacks resource container: {item['container']}")
    for model in plan["model_paths"]:
        directory, basename = model.rsplit("/", 1)
        check_bootstrap_resource(install, basename, directory, index)
    for name in plan["collision_names"]:
        check_bootstrap_resource(install, name, "map/sknodemap", index)
    return plan, game, index_hash


def check_bootstrap_resource(install: Path, basename: str, directory: str, index: dict) -> None:
    _, path, *_ = resource_location(basename, directory, index)
    if not (install / path).is_file():
        raise ValueError(f"Client download lacks resource container: {path.as_posix()}")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--install", type=Path, required=True)
    source = parser.add_mutually_exclusive_group(required=True)
    source.add_argument("--baseline-db", type=Path)
    source.add_argument("--bootstrap-manifest", type=Path)
    source.add_argument("--candidate-manifest", type=Path)
    parser.add_argument("--sample", type=Path)
    parser.add_argument("--output", type=Path)
    parser.add_argument("--check", action="store_true", help="Only verify the input resource plan")
    parser.add_argument(
        "--models-only",
        action="store_true",
        help="Snapshot all filenames in BiologyList plus player bodies",
    )
    args = parser.parse_args()
    install = args.install.resolve()
    if not args.check:
        if args.sample is None or args.output is None:
            parser.error("--sample and --output are required when writing a snapshot")
        sample, output = args.sample.resolve(), args.output.resolve()
        for path, parent in ((sample, "work/samples"), (output, "work/exports")):
            if not path.is_relative_to((ROOT / parent).resolve()) or path.exists():
                raise ValueError(f"Use a new directory under {parent}: {path}")
    candidate = args.candidate_manifest is not None
    locators = args.bootstrap_manifest or args.candidate_manifest
    difference = "exact" if args.bootstrap_manifest else None
    if locators is not None:
        baseline = locators.resolve()
        if candidate:
            locator_plan = read_locator_manifest(baseline)
            game, index_hash = digest(install / "game.bin"), digest(install / "packageindex")
            difference = revision_difference(locator_plan, game, index_hash)
            plan = None
        else:
            locator_plan, game, index_hash = load_bootstrap_manifest(baseline, install)
            plan = locator_plan
        old_sources = locator_plan["references"]
        old_models = set(locator_plan["model_paths"])
        old_collisions = set(locator_plan["collision_names"])
        old_hashes = {entry["name"]: entry["sha256"] for entry in old_sources}
    else:
        baseline = args.baseline_db.resolve()
        if not baseline.is_relative_to((ROOT / "work/runtime/sqlite").resolve()):
            raise ValueError("Baseline database must be under work/runtime/sqlite")
        plan = None
        game, index_hash = digest(install / "game.bin"), digest(install / "packageindex")
        with sqlite3.connect(baseline.as_uri() + "?mode=ro", uri=True) as db:
            old_sources = json.loads(
                db.execute("SELECT source_summary_json FROM dataset").fetchone()[0]
            )["sources"]
            old_models = {row[0] for row in db.execute("SELECT virtual_path FROM model_resources")}
            old_collisions = {
                row[0] for row in db.execute("SELECT resource_name FROM scene_collision_resources")
            }
            old_hashes = dict(db.execute("SELECT table_name,table_sha256 FROM source_tables"))
    index = read_index(install / "packageindex")
    sources = {}
    missing = []

    def add_source(name, kind, virtual_path, key, container, scene_key=None):
        index_missing = key not in index
        container_missing = candidate and not (install / container).is_file()
        if index_missing or container_missing:
            missing.append(
                {
                    "kind": kind,
                    "name": name,
                    "resource_hash": f"{key:016x}",
                    "reason": "not-in-index" if index_missing else "container-unavailable",
                }
            )
            return
        sources[key] = {
            "name": name,
            "kind": kind,
            "virtual_path": virtual_path,
            "resource_hash": f"{key:016x}",
            "container": str(container).replace("\\", "/"),
            "translation": name.startswith("T_"),
        }
        if scene_key is not None:
            sources[key]["scene_key"] = scene_key

    for old in old_sources:
        if old["kind"] != "scene":
            add_source(
                old["name"],
                old["kind"],
                old["virtual_path"],
                int(old["resource_hash"], 16),
                old["container"],
            )
    if plan is None:
        # Discover tables and check the translation manifest on revision updates.
        # The bootstrap manifest already names the complete, exact revision.
        for first, second in itertools.product(string.ascii_lowercase + string.digits, repeat=2):
            group = name_hash("c_" + first + second, 32)
            relative = f"nfs/{group >> 28:x}/{group:08x}"
            path = install / relative
            if not path.exists():
                continue
            blob = path.read_bytes()
            for key, (offset, _size, _checksum, _stamp) in index.items():
                # Only the active index offset and exact header key establish a resource.
                if offset + 16 > len(blob) or struct.unpack_from("<Q", blob, offset)[0] != key:
                    continue
                if key not in sources:
                    add_source("resource_" + f"{key:016x}", "data", None, key, relative)
        translation = install / "GameDataTranslateFileList_cn.txt"
        lines = (
            translation.read_text(encoding="utf-8-sig").splitlines()[1:]
            if not candidate or translation.is_file()
            else []
        )
        for line in lines:
            if not line.strip():
                continue
            fields = line.split(",")
            key, group = int(fields[0], 16), int(fields[1], 16)
            if key not in sources:
                if candidate:
                    missing.append(
                        {
                            "kind": "translation",
                            "resource_hash": f"{key:016x}",
                            "reason": "translation-name-not-resolved",
                        }
                    )
                    continue
                raise ValueError(
                    f"Unmapped Chinese table name: {key:016x}/{group:08x}; "
                    "preserve translation header semantics before import"
                )

    def read_live(entry):
        key = int(entry["resource_hash"], 16)
        offset, size, _, _ = index[key]
        return read_table((install / entry["container"]).read_bytes(), offset, key, size)[0]

    def discover_scenes():
        node = next((entry for entry in sources.values() if entry["name"] == "C_Node.ini"), None)
        if node is None:
            raise ValueError("C_Node source is missing")
        # Validate the known layout before adding any derived links.
        scene_links = []
        for row in pipe_rows(read_live(node)):
            scene_key = row[11]
            if not scene_key:
                continue
            if not re.fullmatch(r"[A-Za-z0-9_]+", scene_key):
                raise ValueError(f"Invalid C_Node scene key: {scene_key!r}")
            scene_links.append((int(row[0].strip()), scene_key))
        links = []
        for map_id, scene_key in scene_links:
            name = scene_key + ".ini"
            key = name_hash(name.lower() + "data/scene")
            if candidate and key not in index:
                missing.append({"kind": "scene", "name": name, "reason": "not-in-index"})
                continue
            key, container, *_ = resource_location(name, "data/scene", index)
            add_source(name, "scene", "data/scene/" + name, key, container, scene_key)
            if key in sources:
                links.append({"map_client_id": map_id, "scene_key": scene_key})
        return links

    try:
        links = discover_scenes()
    except (IndexError, ValueError) as error:
        if not candidate:
            raise
        missing.append({"kind": "scene-discovery", "reason": str(error)})
        links = []

    biology_models = next(
        (entry for entry in sources.values() if entry["name"] == "BiologyList.ini"), None
    )
    model_paths = old_models | {"char/" + name + ".kfm" for name in ("g", "b", "l", "s")}
    # C_Biology references picture keys, not KFM filenames. BiologyList supplies
    # the actual mapping, including multiple appearances sharing one model.
    try:
        if biology_models is None:
            raise ValueError("BiologyList source is missing")
        model_text = read_live(biology_models).decode("utf-8-sig")
        for line in model_text.splitlines():
            if not re.match(r"^DB[0-9]+=", line):
                continue
            filename = line.split("=", 1)[1].split(",")[1].lower()
            if not re.fullmatch(r"[a-z0-9_-]+\.kfm", filename):
                raise ValueError(f"Unsupported BiologyList KFM basename: {filename}")
            model_paths.add("biology/" + filename)
    except (IndexError, ValueError) as error:
        if not candidate:
            raise
        missing.append({"kind": "model-discovery", "reason": str(error)})
    collision_names = set(old_collisions)
    for entry in list(sources.values()):
        if entry["kind"] != "scene":
            continue
        raw = read_live(entry)
        codec = detect_encoding(raw)
        text = raw.decode("cp950" if codec == "big5" else codec)
        match = re.search(r"(?im)^\[globe_data\],?\s*\r?\n([^\r\n]+)", text)
        if match:
            fields = match[1].split(",")
            name = fields[4] if len(fields) > 4 and fields[4] else Path(fields[0]).stem + ".smp"
            if not re.fullmatch(r"[A-Za-z0-9_.]+", name):
                if candidate:
                    missing.append(
                        {"kind": "collision-discovery", "name": name, "reason": "invalid-basename"}
                    )
                    continue
                raise ValueError(f"Invalid collision filename: {name}")
            collision_names.update((name.lower(), Path(name).stem.lower() + ".fsmp"))

    def binary_entries(paths, kind):
        result = []
        for virtual in sorted(paths):
            directory, name = virtual.rsplit("/", 1)
            key = name_hash(name.lower() + directory.lower())
            if key not in index:
                missing.append({"kind": kind, "name": virtual, "resource_hash": f"{key:016x}"})
                continue
            _, container, *_ = resource_location(name, directory, index)
            if candidate and not (install / container).is_file():
                missing.append({"kind": kind, "name": virtual, "reason": "container-unavailable"})
                continue
            result.append(
                {
                    "virtual_path": virtual,
                    "filename": name,
                    "resource_name": name,
                    "resource_hash": f"{key:016x}",
                    "container": container.as_posix(),
                }
            )
        return result

    models = binary_entries(model_paths, "model")
    collisions = (
        []
        if args.models_only
        else binary_entries({"map/sknodemap/" + name for name in collision_names}, "collision")
    )
    resources = list(sources.values())
    if args.models_only:
        resources, collisions = [], []
    containers = sorted({entry["container"] for entry in resources + models + collisions})
    actual = {
        "sources": len(resources),
        "map_scene_links": len(links),
        "models": len(models),
        "collisions": len(collisions),
    }
    if plan is not None and not args.models_only:
        for category, count in actual.items():
            if plan["coverage"][category] != count:
                raise ValueError(f"Pinned {category} coverage differs: {count}")
    if args.check:
        for relative in containers:
            if not (install / relative).is_file():
                raise ValueError(f"Client download lacks resource container: {relative}")
        report = {"game_sha256": game, "packageindex_sha256": index_hash, **actual}
        if candidate:
            report.update(
                candidate_only=True, identity_difference=difference, missing_count=len(missing)
            )
        print(json.dumps(report))
        return
    sample.mkdir(parents=True)
    output.mkdir(parents=True)
    manifest_files = []
    names = ["game.bin", "packageindex"]
    if args.baseline_db is not None:
        names += ["FileListPC.txt", "GameDataTranslateFileList_cn.txt"]
    names += containers
    for at, relative in enumerate(names):
        source, target = install / relative, sample / relative
        target.parent.mkdir(parents=True, exist_ok=True)
        before = digest(source)
        shutil.copyfile(source, target)
        if digest(target) != before or digest(source) != before:
            raise ValueError(f"Source changed while snapshotting: {relative}")
        manifest_files.append({"path": relative, "size": target.stat().st_size, "sha256": before})
        if at % 50 == 0:
            print(f"Snapshot {at}/{len(names)}", flush=True)
    hashes = {entry["path"]: entry["sha256"] for entry in manifest_files}
    if hashes["game.bin"] != game or hashes["packageindex"] != index_hash:
        raise ValueError("Client identity changed before snapshot completion")
    for category, entries in (
        ("reference", resources),
        ("models", models),
        ("collisions", collisions),
    ):
        by_container = {}
        for entry in entries:
            by_container.setdefault(entry["container"], []).append(entry)
        for relative, grouped in by_container.items():
            blob = (sample / relative).read_bytes()
            for entry in grouped:
                key = int(entry["resource_hash"], 16)
                offset, size, checksum, stamp = index[key]
                raw, compressed = read_table(blob, offset, key, size)
                sha = hashlib.sha256(raw).hexdigest()
                entry.update(
                    offset=offset,
                    compressed_size=compressed,
                    uncompressed_size=size,
                    container_sha256=hashes[relative],
                    index_checksum_raw=f"{checksum:08x}",
                    index_stamp_raw=f"{stamp:08x}",
                )
                if category == "reference":
                    if plan is not None and entry["name"] in old_hashes:
                        if old_hashes[entry["name"]] != sha:
                            raise ValueError(f"Pinned resource SHA differs: {entry['name']}")
                    entry.update(sha256=sha, encoding=detect_encoding(raw))
                    entry["file"] = ("scenes/" if entry["kind"] == "scene" else "tables/") + entry[
                        "name"
                    ]
                    destination = output / "reference" / entry["file"]
                else:
                    destination = output / category / entry["virtual_path"]
                    entry.update(
                        resource_sha256=sha,
                        raw_file=str(destination),
                        container=str(sample / relative),
                    )
                destination.parent.mkdir(parents=True, exist_ok=True)
                destination.write_bytes(raw)
        print(f"Exported {category}: {len(entries)}", flush=True)
    for relative, sha in hashes.items():
        if digest(install / relative) != sha:
            raise ValueError(f"Installation changed during export: {relative}")
    manifest = {
        "sample": sample.name,
        "created_utc": datetime.now(UTC).isoformat(),
        "scope": (
            "Current table/config/scene snapshot and referenced KFM/collision resources; "
            "not all client assets"
        ),
        "files": manifest_files,
    }
    save(sample / "manifest.json", manifest)
    identity = {"game_sha256": game, "packageindex_sha256": index_hash}
    summary = {
        "format_version": 3,
        "sample": sample.name,
        **identity,
        "manifest_sha256": digest(sample / "manifest.json"),
        "validation": (
            "stable snapshot hashes; current NFS headers/index; zlib EOF/length/Adler32; "
            "custom checksum unverified"
        ),
        "sources": sorted(resources, key=lambda entry: (entry["kind"], entry["name"])),
        "map_scene_links": links,
    }
    if candidate:
        summary.update(candidate_only=True, identity_difference=difference)
    if not args.models_only:
        save(output / "reference" / "summary.json", summary)
    save(
        output / "models.json",
        {**identity, "installed_identity": {"source": str(sample)}, "resources": models},
    )
    save(
        output / "collisions.json",
        {**identity, "installation": str(sample), "resources": collisions},
    )
    changed = [
        entry["name"] for entry in resources if old_hashes.get(entry["name"]) != entry["sha256"]
    ]
    report = {
        **identity,
        ("locator_manifest" if locators is not None else "baseline_database"): str(baseline),
        "mode": "models-only" if args.models_only else "reference-models-collisions",
        "sample": str(sample),
        "output": str(output),
        "sources": dict(Counter(entry["kind"] for entry in resources)),
        "map_links": len(links),
        "models": len(models),
        "collisions": len(collisions),
        "containers": len(containers),
        "changed_sources": changed,
        "unchanged_sources": len(resources) - len(changed),
        "missing": missing,
    }
    if candidate:
        report.update(mode="version-candidate", candidate_only=True, identity_difference=difference)
    save(output / "update-report.json", report)
    print(
        json.dumps(
            {
                key: value
                for key, value in report.items()
                if key not in ("changed_sources", "missing")
            }
        ),
        flush=True,
    )


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, KeyError, IndexError, sqlite3.Error) as error:
        print(f"Client resource snapshot failed: {error}", file=sys.stderr)
        raise SystemExit(1) from None
