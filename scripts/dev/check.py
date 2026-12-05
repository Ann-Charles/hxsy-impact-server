"""Check project files, including new scaffolding before its first commit."""

import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


def run_checks(files: list[str], command_limit: int = 24_000) -> int:
    prefix = [sys.executable, "-m", "pre_commit", "run", "--files"]

    def length(command: list[str]) -> int:
        return len(subprocess.list2cmdline(command).encode("utf-16-le")) // 2

    batches: list[list[str]] = []
    batch: list[str] = []
    for name in files:
        if length([*prefix, name]) > command_limit:
            raise ValueError(f"Check path exceeds command-line limit: {name}")
        if batch and length([*prefix, *batch, name]) > command_limit:
            batches.append(batch)
            batch = []
        batch.append(name)
    if batch:
        batches.append(batch)
    failed = False
    for index, selected in enumerate(batches, 1):
        print(
            f"Project file checks: batch {index}/{len(batches)} ({len(selected)} files)", flush=True
        )
        result = subprocess.run([*prefix, *selected], cwd=ROOT)
        failed = failed or result.returncode != 0
    return 1 if failed else 0


def main() -> int:
    result = subprocess.run(
        ["git", "ls-files", "-z", "--cached", "--others", "--exclude-standard"],
        cwd=ROOT,
        check=True,
        capture_output=True,
    )
    files = sorted(
        {
            name
            for name in result.stdout.decode("utf-8").split("\0")
            if name and (ROOT / name).is_file()
        }
    )
    if not files:
        print("No project files to check.")
        return 0
    return run_checks(files)


if __name__ == "__main__":
    raise SystemExit(main())
