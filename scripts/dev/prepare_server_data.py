"""Publish the server's Data directory from a matching client and its raw asset exports."""

import argparse
import json
import shutil
import sys
from pathlib import Path
from tempfile import TemporaryDirectory
from uuid import uuid4

from bootstrap_client_reference import MANIFEST, check_storage, require_installed_client, run, snapshot_reference
from export_cutscene_timings import digest
from snapshot_client_update import ROOT, load_bootstrap_manifest


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8"))


def inside(root, relative):
    path = (root / relative).resolve()
    if not path.is_relative_to(root):
        raise ValueError(f"Data path escapes its root: {relative}")
    return path


def copy_checked(source, target, expected, size=None):
    target.parent.mkdir(parents=True, exist_ok=True)
    if target.exists():
        raise ValueError(f"Duplicate resource path: {target}")
    shutil.copyfile(source, target)
    if (size is not None and target.stat().st_size != size) or digest(target) != expected:
        raise ValueError(f"Resource bytes differ: {source}")


def require_identity(document, game, index):
    if (document["game_sha256"], document["packageindex_sha256"]) != (game, index):
        raise ValueError("Asset export identity differs from the selected client")


def binaries(exports, stage, category, game, index):
    metadata = read_json(exports / f"{category}.json")
    require_identity(metadata, game, index)
    result = []
    for row in metadata["resources"]:
        model = category == "models"
        virtual = row["virtual_path"]
        name = virtual if model else row["resource_name"]
        path = "models/" + virtual if model else "NodeMap/" + name
        copy_checked(inside(exports, f"{category}/{virtual}"), inside(stage, path),
                     row["resource_sha256"], row["uncompressed_size"])
        result.append({"Name": name, "File": path, "ResourceHash": row["resource_hash"],
                       "Sha256": row["resource_sha256"], "Container": row["container"],
                       "ContainerSha256": row["container_sha256"], "Offset": row["offset"],
                       "CompressedSize": row["compressed_size"], "UncompressedSize": row["uncompressed_size"],
                       "IndexChecksumRaw": row["index_checksum_raw"], "IndexStampRaw": row["index_stamp_raw"]})
    return result


def populate(stage, install, exports, plan, game, index):
    reference = (exports / "reference").resolve(strict=True)
    summary = read_json(reference / "summary.json")
    require_identity(summary, game, index)
    if summary["format_version"] != 3:
        raise ValueError("Unsupported raw export format")

    sources = []
    for row in summary["sources"]:
        name = row["name"]
        if Path(name).name != name or row["kind"] not in ("data", "config", "scene"):
            raise ValueError(f"Invalid static resource identity: {name}")
        path = ("scene/" if row["kind"] == "scene" else "db/") + name
        copy_checked(inside(reference, row["file"]), inside(stage, path), row["sha256"], row["uncompressed_size"])
        sources.append({"Name": name, "Kind": row["kind"], "ResourceHash": row["resource_hash"],
                        "Sha256": row["sha256"], "Encoding": row["encoding"], "Translation": row["translation"],
                        "File": path, "SceneKey": row.get("scene_key")})
    maps = [{"MapClientId": row["map_client_id"], "SceneKey": row["scene_key"]} for row in summary["map_scene_links"]]
    models = binaries(exports, stage, "models", game, index)
    collisions = binaries(exports, stage, "collisions", game, index)
    cutscenes = exports / "cutscenes.json"
    if not cutscenes.is_file():
        scene_options = [option for scene in plan["cutscene_scenes"] for option in ("--scene", scene)]
        run(sys.executable, ROOT / "scripts/dev/export_cutscene_timings.py", "--reference-export", reference,
            "--install", install, "--output", cutscenes, *scene_options)
    movies = read_json(cutscenes)
    if (movies["GameSha256"], movies["PackageIndexSha256"]) != (game, index):
        raise ValueError("Cutscene export identity differs from the selected client")
    counts = {"sources": len(sources), "map_scene_links": len(maps), "models": len(models),
              "collisions": len(collisions), "cutscenes": len(movies["Resources"])}
    if counts != plan["coverage"]:
        raise ValueError(f"Data coverage differs from the selected client: {counts}")
    cutscene_hash = digest(cutscenes)
    copy_checked(cutscenes, stage / "cutscene/manifest.json", cutscene_hash)
    copy_checked(install / "packageindex", stage / "packageindex", index)
    manifest = {"FormatVersion": 1, "GameSha256": game, "PackageIndexSha256": index, "Sources": sources,
                "MapScenes": maps, "Collisions": collisions, "Models": models, "CutscenesSha256": cutscene_hash}
    (stage / "manifest.json").write_text(json.dumps(manifest, ensure_ascii=False), encoding="utf-8")
    return counts


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--install", required=True, type=Path)
    parser.add_argument("--exports", type=Path, help="Reuse matching raw files under work/exports")
    args = parser.parse_args()
    try:
        install = args.install.resolve(strict=True)
        require_installed_client(install)
        plan, game, index = load_bootstrap_manifest(MANIFEST, install)
        target = ROOT / "work/runtime/Data"
        if target.exists() or target.is_symlink():
            raise FileExistsError(f"Data is already present: {target}")
        check_storage()
        operation = "server-data-" + uuid4().hex
        if args.exports:
            exports = args.exports.resolve(strict=True)
            if not exports.is_relative_to(ROOT / "work/exports"):
                raise ValueError("Use an asset export directory under work/exports")
        else:
            exports = ROOT / "work/exports" / operation
            snapshot_reference(install, False, "--sample", ROOT / "work/samples" / operation, "--output", exports)
        target.parent.mkdir(parents=True, exist_ok=True)
        with TemporaryDirectory(prefix="." + operation + "-", dir=target.parent.resolve()) as temporary:
            stage = Path(temporary) / "Data"
            stage.mkdir()
            if not stage.resolve().is_relative_to(target.parent.resolve()):
                raise ValueError("Staged Data must reside within the runtime directory")
            counts = populate(stage, install, exports, plan, game, index)
            stage.rename(target)
        check_storage()
        print(f"Data ready: {target} ({counts})")
        return 0
    except (OSError, ValueError, RuntimeError, KeyError) as error:
        print(f"Server Data preparation failed: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
