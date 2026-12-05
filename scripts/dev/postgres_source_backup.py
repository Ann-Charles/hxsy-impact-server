"""Take consistent SQLite business/mall backups for an explicitly authorized PG cutover."""

import hashlib
import json
import sqlite3
from datetime import datetime
from pathlib import Path


def main() -> None:
    root = Path(__file__).resolve().parents[2]
    stamp = datetime.now().strftime("%Y%m%d-%H%M%S")
    target = root / "work/runtime/sqlite/backups" / f"pg-cutover-{stamp}"
    target.mkdir(parents=True, exist_ok=False)
    entries = []
    for name in ("impact.db", "mall.db"):
        source = root / "work/runtime/sqlite" / name
        with sqlite3.connect(source.resolve().as_uri() + "?mode=ro", uri=True) as original:
            with sqlite3.connect(target / name) as backup:
                original.backup(backup)
                if backup.execute("PRAGMA integrity_check").fetchone()[0] != "ok":
                    raise RuntimeError(f"Invalid backup: {name}")
                if backup.execute("PRAGMA foreign_key_check").fetchall():
                    raise RuntimeError(f"Backup foreign key violation: {name}")
                version = backup.execute("PRAGMA user_version").fetchone()[0]
        digest = hashlib.file_digest((target / name).open("rb"), "sha256").hexdigest()
        entries.append({"file": name, "schema_version": version, "sha256": digest})
    (target / "manifest.json").write_text(
        json.dumps({"created": stamp, "databases": entries}, indent=2), encoding="utf-8"
    )
    print(target.relative_to(root).as_posix())


if __name__ == "__main__":
    main()
