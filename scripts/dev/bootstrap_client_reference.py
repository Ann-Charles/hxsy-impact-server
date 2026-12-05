"""Build the first local reference database from a matching client installation."""

import argparse
import os
import sqlite3
import subprocess
import sys
from contextlib import closing
from pathlib import Path
from uuid import uuid4

from snapshot_client_update import ROOT, load_bootstrap_manifest

MANIFEST = ROOT / "config/client-reference-steam-20250402.json"
BUILD_ROOT = ROOT / "work/build/client-data-tools"
DATABASE_DIRECTORY = ROOT / "work/runtime/sqlite"


def run(*arguments: str | Path) -> None:
    command = [str(argument) for argument in arguments]
    result = subprocess.run(command, cwd=ROOT, check=False)
    if result.returncode:
        raise RuntimeError(f"{Path(command[0]).name} command failed (exit {result.returncode})")


def snapshot_reference(install: Path, candidate: bool, *arguments: str | Path) -> None:
    run(
        sys.executable,
        ROOT / "scripts/dev/snapshot_client_update.py",
        "--install",
        install,
        "--candidate-manifest" if candidate else "--bootstrap-manifest",
        MANIFEST,
        *arguments,
    )


def check_storage() -> None:
    run(sys.executable, "-X", "utf8", ROOT / "scripts/dev/workspace_storage.py", "--check")


def require_installed_client(install: Path) -> None:
    if install == ROOT or ROOT.is_relative_to(install) or install.is_relative_to(ROOT / "work"):
        raise ValueError("Choose the independently installed client directory")


def export_candidate(install: Path) -> None:
    check_storage()
    label = "candidate-" + uuid4().hex
    sample = ROOT / "work/samples" / label
    output = ROOT / "work/exports" / label
    snapshot_reference(install, True, "--sample", sample, "--output", output)
    check_storage()
    print(f"Client revision candidate report: {output / 'update-report.json'}")


def verify_database(database: Path, plan: dict) -> None:
    with closing(sqlite3.connect(database.as_uri() + "?mode=ro", uri=True)) as connection:
        identity = connection.execute(
            "SELECT game_sha256,packageindex_sha256 FROM dataset WHERE singleton=1"
        ).fetchone()
        if identity != (plan["game_sha256"], plan["packageindex_sha256"]):
            raise ValueError("The staged database has a different client identity")
        counts = {
            "sources": "SELECT count(*) FROM source_tables",
            "map_scene_links": "SELECT count(*) FROM map_scene_links",
            "models": "SELECT count(*) FROM model_resources",
            "collisions": "SELECT count(*) FROM scene_collision_resources",
            "cutscenes": "SELECT count(*) FROM cutscene_resources",
        }
        for category, query in counts.items():
            actual = connection.execute(query).fetchone()[0]
            if actual != plan["coverage"][category]:
                raise ValueError(f"Staged {category} count differs: {actual}")
        for table in ("model_actions", "package_resource_index"):
            if not connection.execute(f"SELECT EXISTS(SELECT 1 FROM {table})").fetchone()[0]:
                raise ValueError(f"Required extension has no data: {table}")
        if connection.execute("PRAGMA quick_check").fetchall() != [("ok",)]:
            raise ValueError("The staged SQLite quick_check failed")
        if connection.execute("PRAGMA foreign_key_check").fetchone() is not None:
            raise ValueError("The staged SQLite foreign_key_check failed")


def require_new_database(database: Path) -> None:
    for suffix in ("", "-wal", "-shm", "-journal"):
        path = Path(str(database) + suffix)
        if path.exists() or path.is_symlink():
            raise FileExistsError(f"Existing reference database or transaction file: {path}")


def bootstrap(install: Path, plan: dict, index_sha256: str) -> Path:
    filename = (
        f"impact_client_{plan['client_version'].replace('.', '_')}_idx_{index_sha256[:12]}.db"
    )
    database = DATABASE_DIRECTORY / filename
    require_new_database(database)
    check_storage()

    operation = uuid4().hex  # 32-char hex format without hyphens
    label = f"bootstrap-{index_sha256[:12]}-{operation[:16]}"
    sample = ROOT / "work/samples" / label
    output = ROOT / "work/exports" / label
    stage = DATABASE_DIRECTORY / f".bootstrap-{operation}"
    stage.mkdir(parents=True)
    staging_database = stage / filename
    tool = BUILD_ROOT / "Impact.ClientData/bin/Debug/net8.0/Impact.ClientData.dll"
    project = ROOT / "src/tools/Impact.ClientData/Impact.ClientData.csproj"
    build_property = f"-p:HxsyBuildRoot={BUILD_ROOT.as_posix()}/"
    compatibility = "-p:HxsySqliteCompatibility=true"
    run("dotnet", "restore", project, compatibility, build_property)
    run("dotnet", "build", project, "--no-restore", compatibility, build_property)

    snapshot_reference(
        install,
        False,
        "--sample",
        sample,
        "--output",
        output,
    )
    run("dotnet", tool, "bootstrap-import", output / "reference", sample, staging_database)
    run("dotnet", tool, "model-append", staging_database, sample, output / "models.json")
    run("dotnet", tool, "collision-append", staging_database, sample, output / "collisions.json")
    run("dotnet", tool, "item-icons-append", staging_database, sample)

    cutscenes = output / "cutscenes.json"
    scene_arguments = [arg for scene in plan["cutscene_scenes"] for arg in ("--scene", scene)]
    run(
        sys.executable,
        ROOT / "scripts/dev/export_cutscene_timings.py",
        "--database",
        staging_database,
        "--install",
        install,
        "--output",
        cutscenes,
        *scene_arguments,
    )
    run("dotnet", tool, "cutscene-append", staging_database, sample, cutscenes)
    verify_database(staging_database, plan)
    for suffix in ("-wal", "-shm", "-journal"):
        if Path(str(staging_database) + suffix).exists():
            raise ValueError("Unexpected SQLite transaction file in bootstrap staging")

    require_new_database(database)
    # Publish the validated file on the same volume without replacing a file
    # created by another invocation between the check and publish.
    os.link(staging_database, database)
    staging_database.unlink()
    stage.rmdir()
    check_storage()
    return database


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--install", required=True, type=Path, help="Directory of the installed client"
    )
    parser.add_argument(
        "--check",
        action="store_true",
        help="Check the supported SHA-256 and required containers only",
    )
    parser.add_argument(
        "--candidate",
        action="store_true",
        help="Inspect and extract a different client revision without importing a database",
    )
    args = parser.parse_args()
    try:
        install = args.install.resolve(strict=True)
        require_installed_client(install)
        if args.check:
            snapshot_reference(install, args.candidate, "--check")
            return 0
        if args.candidate:
            export_candidate(install)
            return 0
        plan, _, index = load_bootstrap_manifest(MANIFEST, install)
        print(f"Reference database ready: {bootstrap(install, plan, index)}")
        return 0
    except (OSError, ValueError, RuntimeError, sqlite3.Error) as error:
        print(f"Client reference bootstrap failed: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
