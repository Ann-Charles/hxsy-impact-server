"""Scoped regressions for common inventory and character-currency state exits."""

import contextlib
import importlib.util
import io
import sys
import unittest
from pathlib import Path
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[1]
SPEC = importlib.util.spec_from_file_location(
    "server_reuse", ROOT / "scripts/dev/check_server_reuse.py"
)
assert SPEC and SPEC.loader
CHECK = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(CHECK)


class ServerReuseTests(unittest.TestCase):
    def check(self, filename: str, source: str) -> int:
        args = [
            "check",
            "--files",
            f"src/server/Compatibility/Impact.Server.Compatibility/Hosting/{filename}",
        ]
        with (
            patch.object(sys, "argv", args),
            patch.object(Path, "read_text", return_value=source),
            contextlib.redirect_stdout(io.StringIO()),
        ):
            return CHECK.main()

    def test_business_inventory_encoding_is_rejected(self):
        self.assertEqual(self.check("ZoneSession.cs", "InventoryPackets.Updates(a,b,c)"), 1)
        self.assertEqual(
            self.check("InventoryStatePublisher.cs", "InventoryPackets.Updates(a,b,c)"), 0
        )

    def test_currency_business_aliases_are_rejected(self):
        for codec in [
            "CurrencyPackets.Balance",
            "StrengtheningPackets.Gold",
            "ItemUsePackets.Currency",
        ]:
            with self.subTest(codec=codec):
                self.assertEqual(self.check("ZoneSession.cs", f"{codec}(value)"), 1)

    def test_currency_owner_and_common_exit_are_admitted(self):
        self.assertEqual(
            self.check("CurrencyStatePublisher.cs", "CurrencyPackets.Balance(key,value)"), 0
        )
        self.assertEqual(
            self.check(
                "ZoneSession.cs", "CurrencyStatePublisher.PublishBalanceAsync(c,1,value,ct)"
            ),
            0,
        )

    def test_derived_stats_have_one_encoding_exit(self):
        self.assertEqual(
            self.check("ZoneSceneRuntime.cs", "InitialStatsPackets.DerivedStats(p)"), 1
        )
        self.assertEqual(
            self.check("PlayerDerivedStatsPublisher.cs", "InitialStatsPackets.DerivedStats(p)"), 0
        )


if __name__ == "__main__":
    unittest.main()
