"""Initialize directories and inspect the development setup only."""

import argparse
import subprocess
import sys
from pathlib import Path

from check_ida_mcp import check_connection

ROOT = Path(__file__).resolve().parents[2]
WORK_DIRS = (
    "samples",
    "database",
    "captures",
    "exports",
    "logs",
    "cache",
    "tmp",
    "build",
    "runtime/sqlite",
)


def initialize() -> int:
    for name in WORK_DIRS:
        (ROOT / "work" / name).mkdir(parents=True, exist_ok=True)
    print(f"Local work directories ready: {ROOT / 'work'}")
    return 0


def doctor() -> int:
    print(f"Workspace: {ROOT}")
    print(f"Python: {sys.version.split()[0]}")
    for command in (["git", "--version"], ["uv", "--version"], ["task", "--version"]):
        subprocess.run(command, cwd=ROOT, check=True)
    subprocess.run([sys.executable, "-m", "pre_commit", "--version"], cwd=ROOT, check=True)
    hook_result = subprocess.run(
        ["git", "rev-parse", "--git-path", "hooks/pre-commit"],
        cwd=ROOT,
        check=True,
        capture_output=True,
        text=True,
    )
    hook = Path(hook_result.stdout.strip())
    if not hook.is_absolute():
        hook = ROOT / hook
    failures = []
    if not hook.is_file() or "pre-commit" not in hook.read_text(encoding="utf-8"):
        failures.append("Git pre-commit hook is missing; run setup.")
    for name in WORK_DIRS:
        if not (ROOT / "work" / name).is_dir():
            failures.append(f"Missing directory: work/{name}")
    ignored = subprocess.run(
        ["git", "check-ignore", "-q", "work/database/gamebin/game.bin"], cwd=ROOT
    )
    if ignored.returncode != 0:
        failures.append("Client sample is not ignored by Git.")
    for failure in failures:
        print(f"ERROR: {failure}")
    # IDA MCP is optional for this checkout (no reverse-engineering host is
    # required to build, run or fix the server). Report it, never fail on it.
    if check_connection() != 0:
        print("WARNING: IDA MCP unavailable; IDA-dependent analysis stays paused.")
    if not failures:
        print("Workspace setup OK.")
    return int(bool(failures))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("command", choices=("init", "doctor"))
    arguments = parser.parse_args()
    raise SystemExit(initialize() if arguments.command == "init" else doctor())
