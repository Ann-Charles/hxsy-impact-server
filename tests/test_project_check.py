"""Regression checks for Windows command limits and complete pre-commit coverage."""

import importlib.util
import subprocess
import unittest
from pathlib import Path
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[1]
SPEC = importlib.util.spec_from_file_location("project_check", ROOT / "scripts/dev/check.py")
assert SPEC and SPEC.loader
CHECK = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(CHECK)


class ProjectCheckTests(unittest.TestCase):
    def test_many_quoted_unicode_paths_fit_and_are_all_checked(self):
        files = [f'docs/带空格的路径 🐇 {index}/report "draft".md' for index in range(600)]
        seen = []

        def run(command, **kwargs):
            self.assertLessEqual(
                len(subprocess.list2cmdline(command).encode("utf-16-le")) // 2, 800
            )
            self.assertEqual(kwargs["cwd"], ROOT)
            seen.extend(command[5:])
            return subprocess.CompletedProcess(command, 0)

        with patch.object(CHECK.subprocess, "run", side_effect=run), patch("builtins.print"):
            self.assertEqual(CHECK.run_checks(files, command_limit=800), 0)
        self.assertEqual(seen, files)

    def test_failed_batch_does_not_hide_later_files_or_exit_successfully(self):
        files = [f"docs/{index}/" + "x" * 60 + ".md" for index in range(40)]
        seen = []

        def run(command, **_kwargs):
            seen.extend(command[5:])
            return subprocess.CompletedProcess(command, 1 if len(seen) < len(files) else 0)

        with patch.object(CHECK.subprocess, "run", side_effect=run), patch("builtins.print"):
            self.assertEqual(CHECK.run_checks(files, command_limit=350), 1)
        self.assertEqual(seen, files)

    def test_unlaunchable_single_path_fails_before_any_check(self):
        with patch.object(CHECK.subprocess, "run") as run, self.assertRaises(ValueError):
            CHECK.run_checks(["x" * 1000], command_limit=350)
        run.assert_not_called()


if __name__ == "__main__":
    unittest.main()
