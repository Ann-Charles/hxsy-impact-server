"""Reject local artifacts even when they were force-added to Git."""

import sys
from pathlib import PurePosixPath

LOCAL_ROOTS = {"work", ".venv", ".task", ".ruff_cache", ".pytest_cache", "build", "dist"}
ARTIFACT_SUFFIXES = {
    ".exe",
    ".dll",
    ".bin",
    ".pdb",
    ".i64",
    ".idb",
    ".id0",
    ".id1",
    ".id2",
    ".nam",
    ".til",
    ".pcap",
    ".pcapng",
    ".dmp",
    ".db",
    ".sqlite",
    ".sqlite3",
    ".db-wal",
    ".db-shm",
    ".db-journal",
    ".sqlite-wal",
    ".sqlite-shm",
    ".sqlite-journal",
    ".sqlite3-wal",
    ".sqlite3-shm",
    ".sqlite3-journal",
}


def main() -> int:
    rejected = []
    for name in sys.argv[1:]:
        path = PurePosixPath(name.replace("\\", "/"))
        parts = [part.casefold() for part in path.parts]
        if (
            (parts and parts[0] in LOCAL_ROOTS)
            or path.suffix.casefold() in ARTIFACT_SUFFIXES
            or "__pycache__" in parts
        ):
            rejected.append(name)
    for name in rejected:
        print(f"Local artifact must stay outside Git: {name}")
    return int(bool(rejected))


if __name__ == "__main__":
    raise SystemExit(main())
