"""Check only supplied C# files; without arguments, check the whole solution."""

import os
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]


def selected_files(names: list[str]) -> list[str]:
    files = []
    seen = set()
    for name in names:
        if not name.strip():
            raise ValueError("Empty file path")
        path = (ROOT / name).resolve()
        if not path.is_relative_to(ROOT):
            raise ValueError(f"File must stay inside the workspace: {name}")
        if path.suffix.casefold() != ".cs" or not path.exists():
            continue
        if not path.is_file():
            raise ValueError(f"Not a C# file: {name}")
        key = os.path.normcase(str(path))
        if key not in seen:
            files.append(str(path))
            seen.add(key)
    return files


def main() -> int:
    names = sys.argv[1:]
    command = ["dotnet", "format", "Hxsy.sln", "--verify-no-changes", "--no-restore"]
    if names:
        try:
            files = selected_files(names)
        except (OSError, ValueError) as error:
            print(f"C# formatting: {error}", file=sys.stderr)
            return 2
        if not files:
            print("No existing C# files selected; skipping formatting.")
            return 0
        command.extend(["--include", *files])
    return subprocess.run(command, cwd=ROOT).returncode


if __name__ == "__main__":
    raise SystemExit(main())
