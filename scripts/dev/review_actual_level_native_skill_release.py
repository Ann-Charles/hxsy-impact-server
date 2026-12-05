"""Independently review one retained native skill input and complete release window."""
import argparse
import ctypes
import datetime as dt
import json
import re
import struct
import sys
from decimal import Decimal
from pathlib import Path

sys.dont_write_bytecode = True
from review_actual_level_dedicated_skill_release import ROOT, read, sha, stamp, u16, u32, native_rank
from skill_release_tiers import native_qualification


def native_buff_source(raw, opcode=None):
    """Decode the current BuffPackets wire discriminator, never a caster/cast ID.

    buffs.md lists body offsets; these offsets include the two-byte message ID.
    Add has DWORD source at 25, Remove has the same DWORD source at 15.
    """
    assert len(raw) >= 2
    message = u16(raw, 0)
    assert opcode is None or message == opcode, "Buff metadata differs from its raw opcode"
    if message == 17501:
        assert len(raw) >= 34 and len(raw) == (38 if raw[33] else 34), "Incomplete or trailing S17501 fields"
        source_key, group = u32(raw, 25), u32(raw, 17)
    else:
        assert message == 28356 and len(raw) == 23, "Incomplete or unsupported Buff source packet"
        source_key, group = u32(raw, 15), u32(raw, 11)
    return {"Actor": u32(raw, 2), "Effect": u32(raw, 6), "SourceKey": source_key, "Group": group}


def active_native_buff_sources(whole, before_utc):
    """Replay exact observed Add/Remove keys at invocation, not merely old Adds."""
    active = {}
    for frame in whole:
        if stamp(frame["Utc"]) > stamp(before_utc):
            continue
        raw = bytes.fromhex(frame["Hex"])
        opcode = frame["Id"]
        if opcode in (17501, 28356):
            buff = native_buff_source(raw, opcode)
            key = tuple(buff[name] for name in ("Actor", "Effect", "SourceKey", "Group"))
            if opcode == 17501:
                active[key] = {"Buff": buff, "Frame": frame}
            else:
                active.pop(key, None)
        elif opcode == 34024:
            assert u16(raw, 0) == opcode and len(raw) >= 6
            actor = u32(raw, 2)
            active = {key: value for key, value in active.items() if key[0] != actor}
    return list(active.values())


def qualified_actionless_buff_sources(frames, character, allowed, before, anchor):
    """Require a genuinely new exact nonzero native source after the release gate."""
    qualified = []
    for frame, raw in frames:
        if frame["Opcode"] != 17501:
            continue
        buff = native_buff_source(raw, frame["Opcode"])
        identity = tuple(buff[name] for name in ("Actor", "Effect", "SourceKey"))
        if (buff["Actor"] == character and buff["Effect"] in allowed and buff["Group"] == 0
                and buff["SourceKey"] != 0 and identity not in before and frame["At"] >= anchor):
            qualified.append({"Frame": frame, "Effect": buff["Effect"], "SourceKey": buff["SourceKey"]})
    return qualified


def action_identity(raw):
    """Read the native own-player cast/skill, including variable S42606 targets."""
    opcode = u16(raw, 0)
    if opcode == 16863:
        assert len(raw) >= 32
        return u32(raw, 2), u16(raw, 10)
    if opcode == 42606:
        assert len(raw) >= 8
        skill_offset = 8 + 4 * u16(raw, 6)
        assert skill_offset + 2 <= len(raw)
        return u32(raw, 2), u16(raw, skill_offset)
    return None

def qualified_keeping_definition(definition):
    """Classify only the two current, source-qualified native stop families.

    A legacy reason0 remains a cancellation-shaped packet. This definition
    gate never substitutes for the exact Map release/tail/emission audit below.
    """
    fields = definition["Source"]["RawFields"]
    assert len(fields) == 87, "Keeping requires the current complete spell source"
    kind, flags = definition["Kind"], int(definition["Flags"])
    assert 0 <= flags <= 0xFFFFFFFFFFFFFFFF
    assert (re.fullmatch(r"[0-9]+", fields[28]) and int(fields[28]) == kind
            and re.fullmatch(r"[0-9]+", fields[30]) and int(fields[30]) == flags), "Keeping Kind/flags differ from the complete original spell row"
    if flags & (1 << 36):
        assert kind in (2, 18), "Current bounded bit36 keeping requires a direct Kind2/18 source"
        # Match the complete selector0/key0 duration shape admitted by the
        # public profession hook. Nonzero selectors need independently
        # qualified pursuit/resource roots; this audit cannot infer those.
        assert fields[31] == "0", "Bit36 keeping needs the qualified current selector0 bounded family"
        values = fields[79].split(';')
        if values[-1] == "":
            values.pop()  # current native splitter omits one empty final token
        assert (len(values) == 1 and re.fullmatch(r"[0-9]+", values[0])
                and 0 < int(values[0]) <= 0x7FFF
                and all(fields[index] == "" for index in (80, 81, 82))), "Bounded keeping requires exactly one positive short key0 duration and no omitted parameters"
        return {"Family": "kind18-bit36" if kind == 18 else "kind2-bit36-bounded", "ExpectedNativeReason": 10,
                "Kind": kind, "DefinitionFlags": flags, "RequiredFormRaw": fields[34],
                "Selector": 0, "MaximumKeepingTenths": int(values[0]), "MaximumKeepingRaw": fields[79]}
    required_raw = fields[34]
    assert (kind in (2, 18) and flags & (1 << 41)
            and re.fullmatch(r"[0-9]+", required_raw)
            and 0 < int(required_raw) <= 0xFFFF), "Legacy keeping requires bit41 and a current positive ushort form mask"
    return {"Family": "required-form-bit41", "ExpectedNativeReason": 0,
            "Kind": kind, "DefinitionFlags": flags, "RequiredFormRaw": required_raw,
            "RequiredFormMask": int(required_raw)}


def qualified_keeping_terminals(definition, terminals, character, skill):
    """Bind the one terminal to this native owner/skill and its source family."""
    qualified = qualified_keeping_definition(definition)
    assert len(terminals) == 1, "Keeping needs exactly one native terminal"
    for frame, raw in terminals:
        assert (len(raw) == 9 and u16(raw, 0) == frame["Opcode"] == 63186
                and u32(raw, 2) == character and u16(raw, 6) == skill
                and raw[8] == qualified["ExpectedNativeReason"]), "Keeping terminal identity or source-qualified reason differs"
    return qualified


def current_request_geometry(definition, plan, request, character):
    """Derive native request/context from current target mode, including mode0."""
    fields = definition["Source"]["RawFields"]
    assert len(fields) == 87 and definition["Kind"] in (2, 18)
    raw_mode = int(fields[32] or 0)
    assert 0 <= raw_mode <= 0xFFFFFFFF
    mode = {7: 4, 8: 5}.get(raw_mode, raw_mode)
    targeting = definition["Targeting"]
    assert targeting["SourceTargetMode"] == raw_mode and targeting["TargetMode"] == mode
    assert plan["TargetMode"] == mode
    raw = bytes.fromhex(request["Hex"])
    assert len(raw) == 10 and u16(raw, 2) == plan["Skill"]
    centered = mode <= 3
    assert u16(raw, 0) == (41097 if centered else 59811), "Held request differs from current caster-centered/targeted dispatch"
    target = u32(raw, 4)
    assert target == 0 if centered else target != 0
    return {"SourceTargetMode": raw_mode, "TargetMode": mode, "CasterCentered": centered,
            "RequestOpcode": u16(raw, 0), "PreparationContextActor": character if centered else target}


def qualified_concurrent_movement(definition, timing, saved, catalog, character):
    """Independently resolve the same public pre-action single-move family."""
    fields = definition["Source"]["RawFields"]
    assert len(fields) == 87 and not timing["Actionless"] and timing["PreparationMilliseconds"] == 0
    assert int(fields[38] or 0) == 1 and fields[14] == ""
    visual_match = re.fullmatch(r"E([0-9]+)", fields[8])
    assert visual_match and 0 < int(visual_match[1]) <= 0xFFFFFF
    assert int(fields[3]) == timing["Action"] > 0
    moving = []
    for root_id in [int(value) for value in fields[62].split(';') if value]:
        root = next(effect for effect in catalog["Effects"] if effect["Effect"] == root_id)
        assert root["Gaps"] == []
        for macro in root["Macros"]:
            if macro["Kind"] in (1802, 1809):
                p = macro["Parameters"]
                assert len(p) == 6 and p[1] == 2 and p[0] != 0
                assert p[2] == int(p[2]) and 0 <= p[2] <= 999
                if macro["Kind"] == 1809:
                    assert p[4:] == [0, 0]
                moving.append((root_id, macro))
    assert len(moving) == 1, "Concurrent action needs exactly one current self102 pre-action move"
    root_id, macro = moving[0]
    expected = {"Owner": character, "Skill": definition["SkillId"], "Mode": 106,
        "Speed": int(macro["Parameters"][2]) or 100, "StartAction": timing["Action"],
        "EndAction": 0xFFFFFFFF, "Visual": int(visual_match[1]), "Distance": float(macro["Parameters"][0]),
        "EffectIds": [root_id], "SpellSha256": definition["Source"]["SourceSha256"],
        "Policy": "current-single-instant-self-102-shape1-single-E/v1"}
    assert all(saved[key] == value for key, value in expected.items()), "Saved concurrent action differs from current source graph"
    return {**expected, "MovementMacro": macro}


def concurrent_movement_frame(raw, expected):
    """The epoch/coordinates are never interpreted as a cast or a skill."""
    return (len(raw) == 34 and u16(raw, 0) == 44113 and u32(raw, 2) == expected["Owner"]
        and u16(raw, 10) == expected["Mode"] and u16(raw, 12) == 0
        and u32(raw, 18) == expected["Speed"] and u32(raw, 22) == expected["StartAction"]
        and u32(raw, 26) == expected["EndAction"] and u32(raw, 30) == expected["Visual"])


def concurrent_movement_map_audit(expected, actions, frames, lines, request, ended_at, frequency):
    """Bind real owner motion to the exact Map cast using independent logs."""
    assert len(actions) == 1
    began = stamp(request["Utc"])
    ended = began + dt.timedelta(seconds=(ended_at - request["At"]) / frequency)
    movements = []
    for line in lines:
        match = re.fullmatch(r"\[([^]]+)\] local skill concurrent movement sent: cast=(\d+), skill=(\d+), mode=(\d+), action=(\d+), visual=E(\d+)", line)
        if (match and began <= stamp(match[1]) <= ended
                and tuple(map(int, match.group(3, 4, 5, 6))) == (expected["Skill"], expected["Mode"], expected["StartAction"], expected["Visual"])):
            movements.append({"Utc": match[1], "Cast": int(match[2]), "Line": line})
    assert len(movements) == 1, "Need one exact current motion/action/resource Map send in this input window"
    cast = movements[0]["Cast"]
    bindings = []
    for line in lines:
        match = re.fullmatch(r"\[([^]]+)\] skill cooldown synchronized: actor=(\d+), skill=(\d+), cast=(\d+), remainingTenths=0", line)
        if (match and began <= stamp(match[1]) <= ended
                and tuple(map(int, match.group(2, 3, 4))) == (expected["Owner"], expected["Skill"], cast)):
            bindings.append({"Utc": match[1], "Actor": int(match[2]), "Skill": int(match[3]), "Cast": int(match[4]), "Line": line})
    assert len(bindings) == 1, "The movement Map cast needs an exact owner/skill/cast binding; S44113 carries no cast"
    zero = struct.pack("<HHHIHHI", 3857, 1, 1, 0, 1, 1, expected["Skill"])
    cooldowns = [frame for frame, raw in frames if raw == zero and actions[0][0]["At"] <= frame["At"] <= ended_at]
    assert len(cooldowns) == 1, "Need the original own-stream zero-cooldown frame for this bound Map cast"
    return {"DefinitionGate": expected, "NativeMovementFrame": actions[0][0], "MapMovementSend": movements[0],
        "MapOwnerSkillCastBinding": bindings[0], "NativeZeroCooldown": cooldowns[0], "Cast": cast,
        "Boundary": "Real own-actor S44113 action/resource plus exact Map owner/skill/cast association. S44113 has no cast field; its epoch is not a cast. End is timed from the actual movement-action frame, never a Map log or positive result."}


def held_full_release_gate(original, definition, request, accepted, raw_accepted, actions, timing,
                           character, frequency):
    """Qualify full preparation without treating key-up as the only release cause."""
    plan, observation = original["Plan"], original["ReleaseObservation"]
    assert plan["InputKind"] == "held-full-key-up"
    fields = definition["Source"]["RawFields"]
    assert len(fields) == 87 and (int(fields[31] or 0) == 34 or int(definition["Flags"]) & (1 << 34)), "Current source is not a held input"
    assert re.fullmatch(r"[0-9]+(?:\.[0-9]+)?", fields[36])
    assert plan["PreparationWarningBaseRaw"] == fields[36]
    assert 0 < plan["PreparationTenths"] == int(fields[36].split(".", 1)[0]) <= 300
    preparation = u32(raw_accepted, 4)
    assert len(raw_accepted) == 14 and u16(raw_accepted, 0) == 40994
    assert u16(raw_accepted, 2) == plan["Skill"] and raw_accepted[12:] == b"\x01\x01"
    assert preparation > 0 and preparation * 100 == timing["PreparationMilliseconds"]
    assert original["NativePreparationTenths"] == preparation, "Saved native preparation differs from raw S40994"
    assert observation["RequestAt"] == request["At"]
    assert request["At"] <= accepted["At"] <= observation["EndedAt"]
    geometry = current_request_geometry(definition, plan, request, character)
    expected_context = geometry["PreparationContextActor"]
    assert expected_context != 0 and u32(raw_accepted, 8) == expected_context, "Raw S40994 names another preparation target/context"
    assert original["ExpectedPreparationContextActor"] == expected_context
    for saved in (original["AcceptedPreparationFrame"], observation["Accepted"]):
        assert saved == accepted, "Saved native preparing frame differs from the exact raw admission"
    ups = [item for item in original["Inputs"] if item["Phase"].endswith("/actual-key-up")]
    assert len(ups) == 1 and bytes.fromhex(ups[0]["Hex"]) == struct.pack("<H", 44639)
    up = ups[0]
    assert original["PreparationKeyUpInput"] == up, "Saved key-up differs from the actual input"
    # Integer ceiling preserves the exact lower boundary even for an unusual
    # QPC frequency. Both the real release and key-up must reach this same gate.
    full_at = accepted["At"] + (preparation * frequency + 9) // 10
    assert full_at <= up["At"] <= observation["EndedAt"], "Key-up did not follow full native preparation within this window"
    assert stamp(request["Utc"]) <= stamp(up["Utc"])
    assert all(frame["At"] >= full_at for frame, raw in actions), "A native action preceded full preparation"
    return {"FullPreparationGateAt": full_at, "NativePreparationTenths": preparation,
            "RequestGeometry": geometry,
            "PreparationContextActor": expected_context, "AcceptedPreparationFrame": accepted, "KeyUp": up,
            "ActualRank": observation["Context"]["ActualRank"],
            "ServerTimingCause": "not-recorded-by-this-audit",
            "Boundary": "Native QPC admission/full-preparation/release ordering only. The frozen shared scheduler can advance a fully held skill before key-up; that implementation explains eligibility, but is not an observed exact Map timing-cause log."}

def finish_held_release_audit(audit, actions, qualified_effects):
    """Name the observed ordering; never invent an authoritative server cause."""
    releases = [(frame["At"], "native-action") for frame, raw in actions]
    releases += [(item["Frame"]["At"], "qualified-new-actionless-effect") for item in qualified_effects]
    assert releases and all(at >= audit["FullPreparationGateAt"] for at, kind in releases)
    audit["ObservedReleaseFrames"] = [{"At": at, "Kind": kind} for at, kind in sorted(releases)]
    audit["ObservedReleaseOrdering"] = ("after-full-preparation-before-key-up"
        if min(at for at, kind in releases) < audit["KeyUp"]["At"] else "at-or-after-key-up")
    audit["ObservedReleaseStatement"] = ("观察到满蓄后、keyup之前的释放"
        if audit["ObservedReleaseOrdering"] == "after-full-preparation-before-key-up"
        else "观察到满蓄且keyup之后（含同刻）的释放")
    return audit

def parse_log_date(value):
    """Normalize an explicit real calendar date; omitted dates retain legacy behavior."""
    formats = ((r"[0-9]{8}", "%Y%m%d"), (r"[0-9]{4}-[0-9]{2}-[0-9]{2}", "%Y-%m-%d"))
    for pattern, fmt in formats:
        if re.fullmatch(pattern, value):
            try:
                return dt.datetime.strptime(value, fmt).date()
            except ValueError:
                break
    raise argparse.ArgumentTypeError("Use an actual calendar date in YYYYMMDD or YYYY-MM-DD form")


def explicit_log_date_binding(request, receipt, log_date):
    """Bind both original sent timestamps to the selected UTC+8 log date."""
    values = {"ActualInputUtc": request["Utc"], "ReceiptRequestSentUtc": receipt["RequestSentUtc"]}
    for name, value in values.items():
        assert isinstance(value, str), f"{name} must be an original timestamp string"
        when = stamp(value)
        assert when.tzinfo is not None and when.utcoffset() is not None, f"{name} requires an explicit timezone"
        assert when.astimezone(dt.timezone(dt.timedelta(hours=8))).date() == log_date, f"{name} differs from explicit UTC+8 log date"
    return {"LogDate": log_date.isoformat(), "TimeZone": "UTC+08:00", **values}


def main(argv=None, *, replay_only=False, road_tools=None, direct_tools=None, actual_tools=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--run", required=True)
    parser.add_argument("--log-date", type=parse_log_date, help="Explicit original UTC+8 log date; omitted retains the legacy 20261020 behavior")
    parser.add_argument("--skill", required=True, type=int)
    parser.add_argument("--inventory", required=True, type=Path)
    parser.add_argument("--catalog-evidence", type=Path)
    parser.add_argument("--catalog-evidence-proof", type=Path, help="Explicit current read-only effect graph proof for actual-level reviews")
    parser.add_argument("--direct-normal-catalog", type=Path, help="Explicit selector8 immediate-normal source/timing contract")
    parser.add_argument("--road-catalog", type=Path, help="Explicit actual saved-Road v1 qualification; never a tier fallback")
    parser.add_argument("--actual-level-catalog", type=Path, help="Explicit independently bound Catalog at the saved actual character level")
    parser.add_argument("--ordered", action="store_true")
    parser.add_argument("--grant-effect", type=int)
    parser.add_argument("--parent-review", type=Path)
    parser.add_argument("--output", type=Path, help="New review path within work/tmp; existing reviews are never replaced")
    args = parser.parse_args(argv)
    if args.actual_level_catalog:
        assert not any((args.road_catalog, args.direct_normal_catalog, args.grant_effect, args.parent_review)), "Actual-level ordinary source is a separate explicit contract"
        assert bool(args.catalog_evidence) == bool(args.catalog_evidence_proof), "Actual-level effect graph and its proof must be provided together"
    else:
        assert args.catalog_evidence_proof is None, "Effect graph proof belongs to the explicit actual-level source contract"
    if args.direct_normal_catalog:
        assert not args.road_catalog and not args.grant_effect and not args.parent_review, "Direct-normal source is a separate explicit contract"
        if args.catalog_evidence is None:
            args.catalog_evidence = args.direct_normal_catalog
    assert re.fullmatch(r"[A-Za-z0-9-]+", args.run)
    log_folder = args.log_date.strftime("%Y%m%d") if args.log_date is not None else "20261020"
    verified_at = args.log_date.isoformat() if args.log_date is not None else "2026-10-20"
    base = ROOT / "work/logs" / log_folder / ("skill-release-" + args.run)
    wrapper, setup, inventory = read(base / "wrapper-batch.json"), read(base / "setup.json"), read(args.inventory)
    assert wrapper["ExitCode"] == 0 and len(setup["Members"]) == 1
    for field in ("GameSha256", "PackageIndexSha256"):
        assert setup[field] == inventory[field]
    character, skill = setup["Members"][0]["Id"], args.skill
    source = read(base / f"sources-{character}.json")
    mask = source["Profile"]["ClassMask"]
    branch = source["Profile"]["WeaponExpert"]["SelectedBranch"]
    assert branch == wrapper["Branch"]
    # The original inventory's branch60 probe is a source inventory, never this
    # invocation's authority. Read the actual selected branch's saved level and
    # bind exactly one frozen current-Catalog interval, including replacements.
    road_qualification = None
    actual_qualification = None
    if args.road_catalog:
        assert not args.grant_effect and not args.parent_review, "Permanent Road is a separate source contract"
        from skill_release_road_sources import qualify
        road_qualification = qualify(inventory,source,skill,args.road_catalog,ROOT)
        registration_qualification = None
    elif args.actual_level_catalog:
        from skill_release_actual_levels import qualify
        actual_qualification = qualify(inventory,source,skill,args.actual_level_catalog,ROOT)
        registration_qualification = None
    else:
        registration_qualification = native_qualification(inventory,source,skill,ROOT,conditional=bool(args.grant_effect))
    definition = next(s for s in source["Skills"] if s["SkillId"] == skill)
    assert definition["ClassMask"] == mask and definition["Kind"] in (2, 18)
    paths = list(base.glob(f"ordered-input-{character}-*-{skill}.json" if args.ordered else f"input-{character}-{skill}-*.json"))
    assert len(paths) == 1, "Separate repeated/ordered contexts need their own review"
    stored = read(paths[0])
    original = stored["NativeInput"] if args.ordered else stored
    assert original["Error"] is None and original["Plan"]["Skill"] == skill
    assert original["Receipt"]["Character"] == character and original["Receipt"]["Skill"] == skill
    inputs = original["Inputs"]
    mains = [i for i in inputs if i["Phase"].endswith("/actual-input")]
    assert len(mains) == 1
    request = mains[0]
    log_date_binding = (explicit_log_date_binding(request, original["Receipt"], args.log_date)
                        if args.log_date is not None else None)
    packet = bytes.fromhex(request["Hex"])
    assert len(packet) == 10 and u16(packet, 0) in (59811, 41097) and u16(packet, 2) == skill
    direct_control = u16(packet, 8)
    if direct_control != 0:
        assert direct_control == 1 and args.direct_normal_catalog, "Nonzero control requires the explicit typed direct-normal contract"
    if args.direct_normal_catalog:
        assert direct_control == 1, "Direct-normal Catalog cannot relabel a held/default control0 input"
    whole = read(base / "frames.json")
    grant_audit = None
    if args.grant_effect:
        assert args.catalog_evidence and args.parent_review and args.ordered
        catalog = read(args.catalog_evidence)
        for field in ("GameSha256", "PackageIndexSha256"):
            assert catalog[field] == setup[field]
        grant = next(e for e in catalog["Effects"] if e["Effect"] == args.grant_effect)
        assert grant["Gaps"] == [] and any(m["Kind"] == 2301 and skill in m["Parameters"][:5] for m in grant["Macros"])
        parent = read(args.parent_review)
        parent_record = parent["Records"][0]
        assert parent_record["Status"] == "已通过" and parent_record["ClassMask"] == mask and parent_record["Branch"] == branch
        assert parent_record["SkillId"] != skill and parent["Audit"]["ActualEndAt"] <= request["At"]
        births = []
        for frame in whole:
            if stamp(frame["Utc"]) > stamp(request["Utc"]):
                continue
            raw = bytes.fromhex(frame["Hex"])
            if frame["Id"] == 34024:
                births = [birth for birth in births if u32(bytes.fromhex(birth["Hex"]), 2) != u32(raw, 2)]
            elif frame["Id"] == 36124 and stamp(frame["Utc"]) >= stamp(parent["Audit"]["Request"]["Utc"]):
                offset = 34
                offset += 2 + u16(raw, offset) + 6 + 8 + 8 + 12 + 2
                masks = raw[offset:offset + 3]
                offset += 3
                if masks[0] & 3 != 3:
                    continue
                assert 0 < u32(raw, offset) <= u32(raw, offset + 4)
                offset += 8
                if masks[0] & 0x10: offset += 4
                if masks[0] & 0x20: offset += 4
                if masks[0] & 0x80: offset += 4
                if masks[1] & 1 and u32(raw, offset) == character:
                    births.append(frame)
        live_buffs = active_native_buff_sources(whole, request["Utc"])
        grants = [item for item in live_buffs if item["Buff"]["Actor"] == character
            and item["Buff"]["Effect"] == args.grant_effect and item["Buff"]["Group"] == 0
            and item["Buff"]["SourceKey"] != 0]
        assert len(grants) == 1 and births, "Need one exact live native grant and actual owned summon before the child input"
        native_grant, grant_key = grants[0]["Frame"], grants[0]["Buff"]["SourceKey"]
        owned_sources = []
        for birth in births:
            actor = u32(bytes.fromhex(birth["Hex"]), 2)
            for item in live_buffs:
                buff, frame = item["Buff"], item["Frame"]
                if (buff["Actor"] == actor and buff["Group"] == 0 and buff["SourceKey"] == grant_key
                        and stamp(frame["Utc"]) >= stamp(birth["Utc"])):
                    owned_sources.append({"Actor": actor, "Birth": birth, "SameSourceBuff": frame})
        assert owned_sources, "Grant source must correlate with this real owned actor, not merely a same-ID Buff"
        grant_audit = {"Definition": grant, "NativeGrant": native_grant, "NativeSourceKey": grant_key,
                       "OwnedSources": owned_sources, "ParentReview": args.parent_review.as_posix()}
    rank, registration = native_rank(whole, skill, request["Utc"])
    assert rank > 0
    if args.ordered:
        assert stored["RegisteredBeforeInput"] == rank
    else:
        assert original["Plan"]["NativeRegisteredValue"] == rank
    observation = original["ReleaseObservation"]
    assert observation["Context"]["ActualRank"] == rank and observation["DroppedFrames"] == 0
    assert not observation["TimedOut"]
    frames = [(f, bytes.fromhex(f["Hex"])) for f in original["Frames"]
              if request["At"] <= f["At"] <= observation["EndedAt"]]
    assert all(u16(raw, 0) == f["Opcode"] for f, raw in frames)
    assert not any(f["Opcode"] == 1978 for f, raw in frames)
    keeping = original["Plan"]["InputKind"] == "keeping-and-native-stop"
    terminals = [(f, raw) for f, raw in frames if f["Opcode"] == 63186]
    keeping_definition = None
    if keeping:
        keeping_definition = qualified_keeping_terminals(definition, terminals, character, skill)
        assert original["Plan"]["SourceKind"] == keeping_definition["Kind"]
        if keeping_definition["ExpectedNativeReason"] == 10:
            assert original["Plan"]["Selector"] == keeping_definition["Selector"]
            assert original["Plan"]["KeepingMaximumTenths"] == keeping_definition["MaximumKeepingTenths"], "Planned keeping duration differs from the complete current source"
        assert observation["Context"]["KeepingInput"] is True
        assert observation["Context"]["ExpectedKeepingStopReason"] == keeping_definition["ExpectedNativeReason"]
    else:
        assert not terminals, "Ordinary cancellation or unqualified keeping terminal remains unaccepted"
    starts = [(f, raw) for f, raw in frames if f["Opcode"] == 40994 and u16(raw, 2) == skill]
    assert len(starts) == 1 and len(starts[0][1]) == 14 and starts[0][1][12] != 0
    accepted, raw_accepted = starts[0]
    actions = [(f, raw) for f, raw in frames if f["Opcode"] in (16863, 42606) and action_identity(raw)[1] == skill]
    assert all(f["At"] >= accepted["At"] for f, raw in actions), "A pre-admission action cannot prove this input"
    assert len({action_identity(raw)[0] for f, raw in actions}) <= 1, "Several native casts cannot prove one original input"
    frequency = ctypes.c_longlong()
    assert ctypes.windll.kernel32.QueryPerformanceFrequency(ctypes.byref(frequency))
    frequency = frequency.value
    timing = observation["Context"]["Timing"]
    assert timing["Skill"] == skill and timing["Registered"] == rank
    concurrent_definition = None
    if observation["Context"].get("ConcurrentMovement") is not None:
        assert args.catalog_evidence and not keeping and original["Plan"]["InputKind"] == "ordinary"
        catalog = read(args.catalog_evidence)
        assert all(catalog[key] == setup[key] for key in ("GameSha256", "PackageIndexSha256"))
        concurrent_definition = qualified_concurrent_movement(definition, timing,
            observation["Context"]["ConcurrentMovement"], catalog, character)
        assert not actions, "A concurrent movement action must not gain a second ordinary native action"
        actions = [(frame, raw) for frame, raw in frames if concurrent_movement_frame(raw, concurrent_definition)]
        assert len(actions) == 1 and actions[0][0]["At"] >= accepted["At"]
    assert actions or timing["Actionless"]
    required = request["At"] + wrapper["ObserveMilliseconds"] * frequency / 1000
    held = original["Plan"]["InputKind"] == "held-full-key-up"
    held_audit = None
    if held:
        held_audit = held_full_release_gate(original, definition, request, accepted, raw_accepted,
            actions, timing, character, frequency)
    else:
        assert timing["PreparationMilliseconds"] == 0, "Prepared/keeping inputs have separate release causes"
    qualified_effects = []
    if timing["Actionless"]:
        assert args.catalog_evidence, "Actionless acceptance requires current exact source graph evidence"
        catalog = read(args.catalog_evidence)
        for field in ("GameSha256", "PackageIndexSha256"):
            assert catalog[field] == setup[field]
        root_ids = [int(value) for value in definition["Source"]["RawFields"][62].split(";") if value]
        # Root storage can be elided for a command-only effect. Only direct,
        # deterministic current self children with a new exact own source count.
        allowed = set(root_ids)
        graph = []
        for root_id in root_ids:
            root = next(e for e in catalog["Effects"] if e["Effect"] == root_id)
            assert root["Gaps"] == []
            for macro in root["Macros"]:
                p = macro["Parameters"]
                if macro["Kind"] == 1084 and p[0] == 100 and p[1] > 0 and p[2] > 0:
                    child = next(e for e in catalog["Effects"] if e["Effect"] == int(p[1]))
                    assert child["Gaps"] == []
                    allowed.add(int(p[1]))
                    graph.append({"Root": root_id, "Macro": macro, "Child": int(p[1])})
        before = {(s["Actor"], s["Effect"], s["SourceKey"]) for s in observation["Context"]["BuffSourcesBefore"]}
        # Effects and the action can be published within the same committed
        # cut in either order. Held releases may precede key-up, never full prep.
        anchor = held_audit["FullPreparationGateAt"] if held else max(accepted["At"], request["At"])
        qualified_effects = qualified_actionless_buff_sources(frames, character, allowed, before, anchor)
        assert qualified_effects, "Neither an exact current root nor a qualified new self-child was established"
        assert all(frame["Opcode"] == 16863 and u32(raw, 28) == 0xFFFFFFFF for frame, raw in actions)
        required = max(required, accepted["At"] + (timing["PreparationMilliseconds"] + timing["CastGateMilliseconds"] + 1500) * frequency / 1000)
    else:
        assert timing["MotionSha256"] and timing["KfmSha256"]
        assert int(definition["Source"]["RawFields"][3]) == timing["Action"]
        if concurrent_definition is None:
            assert all(frame["Opcode"] == 42606 or u32(raw, 28) == timing["Action"] for frame, raw in actions)
        assert timing["EndMilliseconds"] >= timing["LastHitMilliseconds"] >= 0
        required = max(required, max(f["At"] for f, raw in actions) + (max(timing["EndMilliseconds"], timing["LastHitMilliseconds"]) + 1500) * frequency / 1000)
        graph = []
    if held_audit is not None:
        held_audit = finish_held_release_audit(held_audit, actions, qualified_effects)
    assert observation["EndedAt"] >= required
    admission, release = read(base / f"admission-{character}.json"), read(base / f"release-{character}.json")
    assert release["Confirmed"] and release["Retained"] and not release["Owner"]["OwnerPresent"]
    assert release["Owner"]["LeaseUntilUtcMs"] == 0
    assert release["Owner"]["OwnerEpoch"] == admission["After"]["OwnerEpoch"] == admission["Before"]["OwnerEpoch"] + 1
    for entry in wrapper["Appends"]:
        path = base / entry["File"]
        assert sha(path).upper() == entry["Sha256"].upper() and path.stat().st_size == entry["End"] - entry["Start"]
    lines = []
    for entry in wrapper["Appends"]:
        if entry["File"].endswith(".log"):
            lines.extend((base / entry["File"]).read_text(encoding="utf-8-sig").splitlines())
    concurrent_audit = None if concurrent_definition is None else concurrent_movement_map_audit(
        concurrent_definition, actions, frames, lines, request, observation["EndedAt"], frequency)
    keeping_audit = None
    if keeping:
        assert keeping_definition is not None and not timing["Actionless"]
        stops = [i for i in inputs if i["Phase"].endswith("/actual-keeping-stop")]
        assert len(stops) == 1 and bytes.fromhex(stops[0]["Hex"]) == struct.pack("<H", 52904)
        assert request["At"] < stops[0]["At"] < observation["EndedAt"]
        assert terminals and min(f["At"] for f, raw in actions) < stops[0]["At"] <= terminals[0][0]["At"]
        assert max(f["At"] for f, raw in actions) <= terminals[0][0]["At"]
        required = max(required, terminals[0][0]["At"] + 1.5 * frequency)
        casts = {u32(raw, 2) for f, raw in actions}
        assert len(casts) == 1
        cast = next(iter(casts))
        releases, completions, cycles, tails, emits = [], [], [], [], []
        number = r"(-?\d+(?:\.\d+)?)"
        for line in lines:
            match = re.fullmatch(r"\[([^]]+)\] skill keeping released: actor=(\d+), cast=(\d+), cycle=(\d+), elapsed=" + number, line)
            if match and (int(match[2]), int(match[3])) == (character, cast):
                releases.append({"Utc": match[1], "Cycle": int(match[4]), "Elapsed": match[5], "Line": line})
            match = re.fullmatch(r"\[([^]]+)\] local keeping completed: actor=(\d+), skill=(\d+), cast=(\d+), cycle=(\d+), reason=(\S+), elapsed="
                + number + r", startedAt=" + number + r", lastHit=" + number + r", motionEnd=" + number + r", endAt=" + number, line)
            if match and tuple(map(int, match.group(2, 3, 4))) == (character, skill, cast):
                completions.append({"Utc": match[1], "Cycle": int(match[5]), "Reason": match[6], "Elapsed": match[7],
                    "StartedAt": match[8], "LastHit": match[9], "MotionEnd": match[10], "EndAt": match[11], "Line": line})
            match = re.fullmatch(r"\[([^]]+)\] local keeping action sent: actor=(\d+), cast=(\d+), cycle=(\d+), scheduled="
                + number + r", observed=" + number + r", lagMs=" + number, line)
            if match and (int(match[2]), int(match[3])) == (character, cast):
                cycles.append({"Utc": match[1], "Cycle": int(match[4]), "Scheduled": match[5], "Observed": match[6], "Line": line})
            match = re.fullmatch(r"\[([^]]+)\] skill keeping cycle tail: actor=(\d+), skill=(\d+), cast=(\d+), cycle=(\d+), elapsed="
                + number + r", startedAt=" + number + r", lastHit=" + number + r", motionEnd=" + number + r", endAt=" + number, line)
            if match and tuple(map(int, match.group(2, 3, 4))) == (character, skill, cast):
                tails.append({"Utc": match[1], "Cycle": int(match[5]), "Elapsed": match[6], "StartedAt": match[7],
                    "LastHit": match[8], "MotionEnd": match[9], "EndAt": match[10], "Line": line})
            match = re.fullmatch(r"\[([^]]+)\] local keeping terminal emitting: actor=(\d+), skill=(\d+), cast=(\d+), cycle=(\d+), eventAt="
                + number + r", endAt=" + number + r", stopwatchAt=(\d+), stopwatchFrequency=(\d+)", line)
            if match and tuple(map(int, match.group(2, 3, 4))) == (character, skill, cast):
                emits.append({"Utc": match[1], "Cycle": int(match[5]), "EventAt": match[6], "EndAt": match[7],
                    "StopwatchAt": int(match[8]), "StopwatchFrequency": int(match[9]), "Line": line})
        assert len(releases) == len(completions) == 1 and completions[0]["Reason"] == "release"
        assert releases[0]["Cycle"] == completions[0]["Cycle"]
        assert [c["Cycle"] for c in cycles] == list(range(completions[0]["Cycle"] + 1))
        assert len(cycles) == len(actions)
        assert [tail["Cycle"] for tail in tails] == [cycle["Cycle"] for cycle in cycles], "Missing exact Map Motion End tail evidence"
        assert len(emits) == 1 and emits[0]["Cycle"] == completions[0]["Cycle"]
        completion, emit = completions[0], emits[0]
        for tail, cycle in zip(tails, cycles):
            end = Decimal(tail["StartedAt"]) + max(Decimal(tail["LastHit"]), Decimal(tail["MotionEnd"]))
            assert abs(end - Decimal(tail["EndAt"])) <= Decimal("0.0000002")
            assert abs(Decimal(tail["StartedAt"]) - Decimal(cycle["Scheduled"])) <= Decimal("0.0005")
            assert abs(1000 * Decimal(tail["LastHit"]) - timing["LastHitMilliseconds"]) <= 1
            assert abs(1000 * Decimal(tail["MotionEnd"]) - timing["EndMilliseconds"]) <= 1
            assert Decimal(cycle["Observed"]) + Decimal("0.0000002") >= Decimal(cycle["Scheduled"]), "A keeping action was sent before its scheduled cycle"
        # Seven-decimal Map timestamps allow only print precision here, not
        # client receipt lag or an arbitrary scheduling grace period.
        assert all(Decimal(cycle["Scheduled"]) + Decimal("0.0000002") >= Decimal(tail["EndAt"])
            for tail, cycle in zip(tails, cycles[1:])), "A keeping cycle started before the previous complete Motion End"
        assert Decimal(releases[0]["Elapsed"]) + Decimal("0.0000002") >= Decimal(cycles[-1]["Scheduled"]), "Authoritative stop preceded the final scheduled cycle"
        assert all(Decimal(cycle["Observed"]) <= Decimal(releases[0]["Elapsed"]) for cycle in cycles), "A new cycle followed authoritative stop processing"
        assert completion["EndAt"] == tails[-1]["EndAt"] == emit["EndAt"]
        assert emit["EventAt"] == completion["Elapsed"], "Terminal emission does not name the exact committed Map completion"
        assert Decimal(completion["Elapsed"]) >= Decimal(completion["EndAt"]), "Map completed before current Motion End"
        assert Decimal(emit["EventAt"]) >= Decimal(emit["EndAt"]), "Native terminal event was produced before Motion End"
        assert emit["StopwatchFrequency"] == frequency
        assert stops[0]["At"] <= emit["StopwatchAt"] <= terminals[0][0]["At"] <= observation["EndedAt"], "Native terminal precedes its exact Map send gate"
        assert stamp(request["Utc"]) <= stamp(cycles[0]["Utc"]) < stamp(stops[0]["Utc"])
        assert stamp(stops[0]["Utc"]) <= stamp(releases[0]["Utc"]) <= stamp(completions[0]["Utc"])
        required = max(required, request["At"] + ((stamp(completions[0]["Utc"]) - stamp(request["Utc"])).total_seconds() + 1.5) * frequency)
        assert observation["EndedAt"] >= required
        keeping_audit = {"Cast": cast, "StopInput": stops[0], "TerminalFrame": terminals[0][0], "Cycles": cycles,
                         "Release": releases[0], "Completion": completions[0], "Tails": tails, "TerminalEmission": emit,
                         "DefinitionGate": keeping_definition,
                         "Boundary": "Exact native stop and Map completion cause=release with the same actor/cast and full final-cycle tail; maximum duration/exhaustion/death cleanup remain separate."}
    errors = [line for line in lines if re.search(r"faulted|exception|degraded|unresolved|reject|refus|aborted|consumer-unavailable|unqualified", line, re.I)]
    # One batch may contain several independently observed inputs. A named
    # abort is separate only when its exact source/cast belongs to another
    # saved native request, and its timestamp lies outside this input's full
    # observation window. Unbound or overlapping failures remain blockers.
    own_start = stamp(request["Utc"])
    own_end = own_start + dt.timedelta(seconds=(observation["EndedAt"] - request["At"]) / frequency)
    separate_errors, separate_paths, blocking_errors = [], [], []
    for line in errors:
        match = re.fullmatch(r"\[([^]]+)\] local targeted skill aborted: skill=(\d+), cast=(\d+), source=0x([0-9A-Fa-f]+), target=0x[0-9A-Fa-f]+, reason=.+", line)
        separate = None
        if match:
            when, other_skill, other_cast, other_source = stamp(match[1]), int(match[2]), int(match[3]), int(match[4], 16)
            if other_source == character and other_skill != skill and not own_start <= when <= own_end:
                for other_path in base.glob(f"input-{character}-{other_skill}-*.json"):
                    other = read(other_path)
                    other_requests = [i for i in other["Inputs"] if i["Phase"].endswith("/actual-input")]
                    if len(other_requests) != 1:
                        continue
                    other_request = other_requests[0]
                    raw_request = bytes.fromhex(other_request["Hex"])
                    other_end = stamp(other_request["Utc"]) + dt.timedelta(seconds=(other["ReleaseObservation"]["EndedAt"] - other_request["At"]) / frequency)
                    raw_actions = [(frame, bytes.fromhex(frame["Hex"])) for frame in other["Frames"]
                        if other_request["At"] <= frame["At"] <= other["ReleaseObservation"]["EndedAt"]
                        and frame["Opcode"] in (16863, 42606)]
                    matching_actions = [frame for frame, raw in raw_actions
                        if u16(raw, 0) == frame["Opcode"] and action_identity(raw) == (other_cast, other_skill)
                        and stamp(other_request["Utc"]) + dt.timedelta(seconds=(frame["At"] - other_request["At"]) / frequency) <= when]
                    if (len(raw_request) == 10 and u16(raw_request, 0) in (59811, 41097) and u16(raw_request, 2) == other_skill
                            and other["Plan"]["Skill"] == other_skill and other["Receipt"]["Character"] == character
                            and stamp(other_request["Utc"]) <= when <= other_end
                            and matching_actions):
                        separate = {"Line": line, "Input": other_path.relative_to(ROOT).as_posix(), "Skill": other_skill,
                            "Cast": other_cast, "RawAction": matching_actions[0]}
                        separate_paths.append(other_path.relative_to(ROOT).as_posix())
                        break
        if separate:
            separate_errors.append(separate)
        else:
            blocking_errors.append(line)
    assert not blocking_errors, blocking_errors
    direct = []
    for frame, raw in frames:
        if frame["Opcode"] == 8941 and len(raw) == 26 and u16(raw, 2) == skill and u32(raw, 8) == character:
            value, flags = struct.unpack_from("<iI", raw, 12)
            if value > 0 and not flags & (0x8 | 0x200):
                direct.append(value)
    direct_normal_audit = None
    if args.direct_normal_catalog:
        from skill_release_direct_normal import inspect_catalog, gate
        direct_catalog = read(args.direct_normal_catalog)
        inspect_catalog(ROOT,direct_catalog,inventory,source,base,paths[0],wrapper)
        direct_normal_audit = gate(definition,original,whole,request,accepted,raw_accepted,actions,timing,
            frequency,direct_catalog,character,concurrent_audit)
    output = args.output.resolve() if args.output else ROOT / "work/tmp" / f"skill-release-{args.run}-{skill}-review.json"
    assert output.is_relative_to((ROOT / "work/tmp").resolve()) and (replay_only or not output.exists()), "Use a new --output within work/tmp; retained reviews are immutable"
    evidence = [paths[0].relative_to(ROOT).as_posix()]
    evidence += [(base / name).relative_to(ROOT).as_posix() for name in ["frames.json", f"sources-{character}.json",
                 f"admission-{character}.json", f"release-{character}.json", "wrapper-batch.json", "wrapper-map-whole-append.log"]]
    evidence += [(base / entry["File"]).relative_to(ROOT).as_posix() for entry in wrapper["Appends"]
                 if (base / entry["File"]).relative_to(ROOT).as_posix() not in evidence]
    if args.catalog_evidence:
        evidence.append(args.catalog_evidence.resolve().relative_to(ROOT).as_posix())
    if args.parent_review:
        evidence.append(args.parent_review.resolve().relative_to(ROOT).as_posix())
        parent_input = parent_record["Evidence"][0]
        if parent_input not in evidence:
            evidence.append(parent_input)
    for source_path in (args.inventory.resolve(),
                        ROOT / inventory['TierContextSource']['CatalogEvidence'],
                        ROOT / inventory['TierContextSource']['CatalogProof']):
        value = source_path.relative_to(ROOT).as_posix()
        if value not in evidence:
            evidence.append(value)
    evidence += [path for path in dict.fromkeys(separate_paths) if path not in evidence]
    evidence.append(output.relative_to(ROOT).as_posix())
    record = {"ClassMask": mask, "Branch": branch, "SkillId": skill, "Status": "已通过", "Counted": True,
              "Batch": "skill-release-" + args.run, "VerifiedAt": verified_at, "InputKind": original["Plan"]["InputKind"],
              "EffectStatus": f"本体{len(direct)}次正结果/合计{sum(direct)}；完整效果另验" if direct else "已确认释放及本次动作/合法状态；完整效果另验",
              "Issue": "原工具本体root门未捕获；由当前确定性self-child图与准确新原生状态独立证明释放。" if qualified_effects and not observation["ActionlessRootEffects"] else "",
              "RegistrationQualification":registration_qualification,
              "Facts": {name: True for name in ["LegalSource", "PositiveNativeRegistration", "Accepted", "ActionOrQualifiedActionlessEffect", "FullObservation", "NoUnexpectedFailureOrCancellation", "ActualConfirmedRelease"]}, "Evidence": evidence}
    if grant_audit:
        record["InputKind"] = "conditional-granted-input"
        record["Issue"] = f"真实召唤来源效果{args.grant_effect}授予后，实际正登记{rank}再手动施放；未强授。"
        record["GrantSource"] = {"ParentSkillId": parent_record["SkillId"], "ChildSkillId": skill,
                                 "GrantEffectId": args.grant_effect, "NativeSourceKey": grant_audit["NativeSourceKey"],
                                 "OwnedActors": sorted({item["Actor"] for item in grant_audit["OwnedSources"]}), "RegisteredRank": rank}
        record["Facts"].update({"CurrentGrantEffectQualified": True, "ActualOwnedSourceAtInvocation": True})
    audit = {"Registration": registration,"RegistrationQualification":registration_qualification,
             "Request": request, "Inputs": inputs, "Accepted": accepted,
             "Actions": [f for f, raw in actions], "Timing": timing, "CalculatedRequiredEndAt": required,
             "ActualEndAt": observation["EndedAt"], "QualifiedSelfGraph": graph, "QualifiedEffects": qualified_effects,
             "SeparateInputFailures": separate_errors,
             "HeldReleaseAudit": held_audit,
             "KeepingAudit": keeping_audit,
             "ConcurrentMovementAudit": concurrent_audit,
             "BuffSourceLayout": {"Add": "S17501/u32@25/34-or-38-bytes", "Remove": "S28356/u32@15/23-bytes",
                 "Meaning": "native multisource discriminator, not actor/cast identity",
                 "Evidence": ["src/server/Shared/Impact.Client.Protocol/Codecs/BuffPackets.cs", "docs/protocols/buffs.md"]},
             "GrantAudit": grant_audit, "Release": release, "Boundary": "Exact native source/input/accepted/complete End or qualified actionless self graph only. Damage formula, control, summon lifetime and GUI acceptance remain separate. Raw tool ReleasePassed is not the criterion."}
    if log_date_binding is not None:
        audit["LogDateBinding"] = log_date_binding
    review = {"Audit": audit, "Records": [record]}
    if actual_qualification is not None:
        from skill_release_actual_levels import make_formal as make_actual_formal
        record.pop('RegistrationQualification')
        record['ActualLevelRegistrationQualification'] = actual_qualification
        audit.pop('RegistrationQualification')
        audit['ActualLevelRegistrationQualification'] = actual_qualification
        review = make_actual_formal(review,args.actual_level_catalog,args.inventory,output,ROOT,tools=actual_tools,
                                   catalog_evidence=args.catalog_evidence,catalog_evidence_proof=args.catalog_evidence_proof)
    if road_qualification is not None:
        from skill_release_road_sources import REVIEW_KIND, make_formal
        record.pop('RegistrationQualification')
        record.update(ReviewKind=REVIEW_KIND, RoadRegistrationQualification=road_qualification)
        record['Facts'].update(ActualSavedRoadSourceQualified=True, ExactPermanentRoadGrantPath=True)
        audit.pop('RegistrationQualification')
        audit['RoadRegistrationQualification'] = road_qualification
        review = make_formal(review,args.road_catalog,args.inventory,output,ROOT,tools=road_tools)
    if direct_normal_audit is not None:
        from skill_release_direct_normal import KIND as DIRECT_KIND, make_formal as make_direct_formal
        record.update(ReviewKind=DIRECT_KIND, DirectNormalAudit=direct_normal_audit)
        record['Facts'].update({k:True for k in ('ActualDirectNormalMaster','ExactNormalInstantStart',
            'CurrentSelector8Family','ActualResourcePreValueObserved')})
        audit['DirectNormalAudit'] = direct_normal_audit
        review = make_direct_formal(review,args.direct_normal_catalog,args.inventory,output,ROOT,tools=direct_tools)
    if replay_only:
        assert road_qualification is not None or direct_normal_audit is not None or actual_qualification is not None, "Non-writing replay needs an explicit reviewed contract"
        return review
    output.write_text(json.dumps(review, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"Review": output.relative_to(ROOT).as_posix(), "Skill": skill, "DirectCount": len(direct), "DirectSum": sum(direct)}, ensure_ascii=False))

if __name__ == "__main__":
    main()
