"""Check explicitly selected server files and confirmed canonical field names."""

import argparse
import re
import sqlite3
from pathlib import Path


def scene_event_polling_problems(text: str) -> list[str]:
    problems = []
    if re.search(r"\bnextQuestSceneScan\b", text):
        problems.append("do not restore timed scene-event database discovery")
    # Narrow regression guards for the known dispatcher; these are not a
    # whole-program SQL/call-graph analysis. Runtime tests cover idle and delay.
    take = text.find("questSceneInbox.Take()")
    for query in (
        "QueueSceneArrival(now)",
        "itemUse.PendingSceneEvents(",
        "questServices.SceneEventStore.Pending(",
    ):
        at = text.find(query)
        if at >= 0 and (take < 0 or take > at):
            problems.append("consume committed scene-event notifications before pending reads")
    due = text.find("run.Schedule.HasDue(now)")
    state = text.find("questServices.ReadStore.GetAll(")
    if state >= 0 and (due < 0 or due > state):
        problems.append("guard scene-event mission reads with an in-memory due deadline")
    return problems


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--files", nargs="+", default=[])
    parser.add_argument("--database", type=Path)
    args = parser.parse_args()
    if not args.files and args.database is None:
        parser.error("Select changed files or a canonical reference database.")
    root = Path(__file__).resolve().parents[2]
    owners = {"InventoryStore.cs", "InventoryConsumption.cs"}
    problems = []
    for name in args.files:
        path = (root / name).resolve()
        if not path.is_relative_to(root / "src/server"):
            parser.error(f"Not a server source: {name}")
        text = path.read_text(encoding="utf-8-sig")
        application_source = (
            "Hosting" in path.parts
            or (
                path.is_relative_to(root / "src/server/Services/Impact.Game")
                and bool(
                    {"Characters", "SceneCompatibility", "Composition", "Legacy", "Scenes"}
                    & set(path.parts)
                )
            )
            or path.is_relative_to(root / "src/server/Services/Impact.Map")
        )
        if path.name in {
            "NativeQuestProjection.cs",
            "ZoneSession.QuestProjection.cs",
        } and re.search(
            r"\bBusinessDatabase\.Open\s*\(|\b(?:ReadClientSnapshot|ReadInventoryGoals|RefreshActive|ReadProfile|ReadCounts|FlushAsync|FlushThroughAsync|EnterTransaction|PrepareAsync)\s*\(",
            text,
        ):
            problems.append(
                f"{name}: live quest projections must use supplied memory facts, "
                "without database reads or flushes"
            )
        if path.name == "ZoneSession.QuestSceneEvents.cs":
            problems.extend(f"{name}: {problem}" for problem in scene_event_polling_problems(text))
        if path.name != "CombatDamageCalculator.cs" and re.search(
            r"\bCandidate(?:OrdinaryMelee|PlayerMelee|PlayerTargetSkill|FuryReceived)Damage\."
            r"(?:Resolve|ResolveEffectDamage|ApplyOrdinaryMobCut)\s*\(",
            text,
        ):
            problems.append(f"{name}: calculate combat through CombatDamageCalculator.Resolve")
        if path.name not in owners and re.search(
            r"DELETE\s+FROM\s+inventory_items|UPDATE\s+inventory_items\s+SET\s+quantity", text, re.I
        ):
            problems.append(f"{name}: use InventoryConsumptionStore for business consumption")
        if re.search(r"(?:TemplateId|[Ii]temId)\s*==\s*[1-9][0-9]{2,}\b", text):
            problems.append(f"{name}: literal item-ID branch needs a resource-family algorithm")
        if application_source and re.search(
            r"\bBuffPackets\.(?:AddOrRefresh|AddFinite|AddPermanent|Remove|"
            r"RemoveWithPresentationRefresh|RemovalPresentationRefresh)\s*\(",
            text,
        ):
            problems.append(f"{name}: publish buff source snapshots through BuffStatePublisher")
        if (
            application_source
            and path.name != "InventoryStatePublisher.cs"
            and re.search(r"\bInventoryPackets\.Updates\s*\(", text)
        ):
            problems.append(f"{name}: publish inventory deltas through InventoryStatePublisher")
        if (
            application_source
            and path.name != "CurrencyStatePublisher.cs"
            and re.search(
                r"\b(?:CurrencyPackets\.Balance|StrengtheningPackets\.Gold|ItemUsePackets\.Currency)\s*\(",
                text,
            )
        ):
            problems.append(f"{name}: publish character balances through CurrencyStatePublisher")
        if (
            application_source
            and path.name != "PlayerDerivedStatsPublisher.cs"
            and re.search(
                r"\b(?:InitialStatsPackets\.DerivedStats|PlayerPanelAttributePackets\.DerivedAttributeRates)\s*\(",
                text,
            )
        ):
            problems.append(
                f"{name}: publish derived snapshots through PlayerDerivedStatsPublisher"
            )
    if args.database:
        database = args.database.resolve()
        with sqlite3.connect(database.as_uri() + "?mode=ro", uri=True) as db:
            for source, column in db.execute(
                "SELECT source_table,source_column FROM field_dictionary "
                "WHERE meaning_status='confirmed' AND sql_column GLOB 'field_[0-9]*'"
            ):
                problems.append(f"{source}/{column}: confirmed field still has an ordinal SQL name")
    for problem in problems:
        print(problem)
    if problems:
        return 1
    print(
        f"PASS server reuse boundaries: {len(args.files)} selected files; "
        f"semantic fields checked={bool(args.database)}"
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
