"""Review retained native dedicated-route evidence; never accesses game state."""
import argparse
import ctypes
import datetime as dt
import hashlib
import json
import math
import re
import struct
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]

def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))

def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def stamp(value):
    return dt.datetime.fromisoformat(value.replace("Z", "+00:00"))

def u16(data, offset):
    return struct.unpack_from("<H", data, offset)[0]

def u32(data, offset):
    return struct.unpack_from("<I", data, offset)[0]

def native_rank(frames, skill, before_utc):
    """Replay actual value deltas plus explicit removals, never erase absent deltas.

    Current S61419/140439570 updates only listed keys. S26144 replaces the
    learned key set and S49406 replaces an exact old/new key. These are distinct
    operations in player-skill-registration.18.0.1.58.md.
    """
    rank, evidence = 0, None
    for frame in frames:
        if stamp(frame["Utc"]) > stamp(before_utc):
            continue
        raw, opcode = bytes.fromhex(frame["Hex"]), frame["Id"]
        if opcode == 61419:
            assert len(raw) == 4 + 4 * u16(raw, 2)
            for off in range(4, len(raw), 4):
                if u16(raw, off) == skill:
                    rank, evidence = u16(raw, off + 2), frame
        elif opcode == 49406:
            assert len(raw) == 12 and u16(raw, 2) == u16(raw, 6) and u16(raw, 4) == u16(raw, 8)
            if u16(raw, 2) == skill:
                rank, evidence = 0, frame
            if u16(raw, 4) == skill:
                rank, evidence = u16(raw, 10), frame
        elif opcode == 26144:
            keys, offset = set(), 8
            for _ in range(u16(raw, 6)):
                keys.add(u16(raw, offset))
                offset += 4 + 2 * u16(raw, offset + 2)
            if skill not in keys:
                rank, evidence = 0, frame
    return rank, evidence

def parse_log_date(value):
    """Normalize an explicit original UTC+8 date, preserving the omitted default."""
    for pattern, fmt in ((r"[0-9]{8}", "%Y%m%d"), (r"[0-9]{4}-[0-9]{2}-[0-9]{2}", "%Y-%m-%d")):
        if re.fullmatch(pattern, value):
            try:
                return dt.datetime.strptime(value, fmt).date()
            except ValueError:
                break
    raise argparse.ArgumentTypeError("Use an actual calendar date in YYYYMMDD or YYYY-MM-DD form")


def explicit_log_date_binding(original, log_date):
    """Bind every actual input and any existing receipt timestamp; invent no receipt."""
    actual_inputs = original["Inputs"]
    assert isinstance(actual_inputs, list) and actual_inputs, "Dedicated date binding needs original actual inputs"
    values = {f"Input[{index}]": item["Utc"] for index, item in enumerate(actual_inputs)}
    receipt = original.get("Receipt")
    if receipt is not None:
        assert isinstance(receipt, dict)
        if "RequestSentUtc" in receipt:
            values["ReceiptRequestSentUtc"] = receipt["RequestSentUtc"]
    for name, value in values.items():
        assert isinstance(value, str), f"{name} requires an original timestamp string"
        when = stamp(value)
        assert when.tzinfo is not None and when.utcoffset() is not None, f"{name} requires an explicit timezone"
        assert when.astimezone(dt.timezone(dt.timedelta(hours=8))).date() == log_date, f"{name} differs from explicit UTC+8 log date"
    return {"LogDate": log_date.isoformat(), "TimeZone": "UTC+08:00", "ActualInputTimes": values}


def selected_skill(ids, explicit):
    """Keep the legacy one-item gate unless one exact listed skill is selected."""
    if explicit is None:
        assert len(ids) == 1, "One accepted item per retained run/review"
        return ids[0]
    assert ids and all(type(value) is int and 0 < value <= 0xFFFF for value in ids)
    assert len(ids) == len(set(ids)), "Explicit selection needs an unambiguous original wrapper skill list"
    assert explicit in ids, "Explicit skill is absent from this original wrapper"
    return explicit


def selected_input_path(base, character, skill):
    """Select exactly one original owner/skill file; never search a different run."""
    paths = list(base.glob(f"dedicated-input-{character}-{skill}.json"))
    assert len(paths) == 1, "Explicit selection needs one exact original dedicated input file"
    return paths[0]


def explicit_selection_binding(original, whole, character, skill, accepted, frequency):
    """Bind current route and every decisive original frame to this owner's whole stream."""
    assert original["Character"] == character and original["Skill"] == skill
    route = original["Route"]
    if skill in (62005, 62006):
        assert route["Kind"] == "actual-ground-or-air-jump"
        assert route["Ground"] == accepted[0]["Motion"] and route["Last"] == accepted[-1]["Motion"], "Jump route differs from its decoded actual motions"
        decisive = [item[key] for item in accepted for key in ("Start", "Action", "Result", "Motion")]
        team = None
    else:
        assert skill == 62029 and route["Kind"] == "actual-owned-partner-summon-and-recall"
        item = accepted[0]
        assert route["Slot"] == u16(bytes.fromhex(item["SummonRequest"]["Hex"]), 2)
        assert route["Partner"] == item["Partner"]
        assert all(route["Born"][key] == item["Born"][key] for key in ("Actor", "Owner", "Level", "Picture", "Hp", "MaxHp")), "Eidolon route differs from the decoded original own birth"
        decisive = [item["Born"]["Frame"], *item["States"], item["ExactRemove"]]
        team = item["TeamRegistration"]
        assert team["Character"] == character and team in whole, "Team registration belongs to another whole stream"
    decisive.sort(key=lambda frame: frame["At"])
    assert original["StartedAt"] < original["EndedAt"]
    anchor = original["Inputs"][0]
    anchor_utc = stamp(anchor["Utc"])
    assert anchor_utc.tzinfo is not None and anchor_utc.utcoffset() is not None
    start = anchor_utc + dt.timedelta(seconds=(original["StartedAt"] - anchor["At"]) / frequency)
    end = anchor_utc + dt.timedelta(seconds=(original["EndedAt"] - anchor["At"]) / frequency)
    window = [(index, frame) for index, frame in enumerate(whole)
              if frame["Character"] == character and start <= stamp(frame["Utc"]) <= end]
    cursor, matches = 0, []
    for frame in decisive:
        assert frame in original["Frames"] and original["StartedAt"] <= frame["At"] <= original["EndedAt"]
        raw = bytes.fromhex(frame["Hex"])
        assert u16(raw, 0) == frame["Opcode"]
        found = next(((index, item, offset) for offset, (index, item) in enumerate(window[cursor:], cursor)
                      if item["Id"] == frame["Opcode"] and bytes.fromhex(item["Hex"]) == raw), None)
        assert found is not None, "A decisive dedicated observation frame is absent from the exact own whole-stream window"
        index, item, offset = found
        cursor = offset + 1
        matches.append({"Opcode": frame["Opcode"], "NativeAt": frame["At"], "WholeIndex": index, "WholeUtc": item["Utc"], "Hex": frame["Hex"]})
    # The whole collector can omit unrelated packet classes. Report that
    # boundary without accepting a missing frame used by the actual verdict.
    available = {}
    for _, frame in window:
        key = (frame["Id"], bytes.fromhex(frame["Hex"]))
        available[key] = available.get(key, 0) + 1
    unbound = {}
    for frame in original["Frames"]:
        key = (frame["Opcode"], bytes.fromhex(frame["Hex"]))
        if available.get(key, 0):
            available[key] -= 1
        else:
            label = str(frame["Opcode"])
            unbound[label] = unbound.get(label, 0) + 1
    return {"Character": character, "Skill": skill, "RouteKind": route["Kind"],
            "ObservationUtcStart": start.isoformat(), "ObservationUtcEnd": end.isoformat(),
            "DecisiveWholeMatches": matches, "WholeTeamRegistration": team,
            "OtherObservationFramesAbsentFromWholeByOpcode": unbound,
            "Boundary": "All existing verdict frames match the exact own whole-stream observation window in order. Other observer packets remain in the original and cancellation checks; they are not relabeled as whole-collected."}


def main(argv=None, *, replay_only=False, actual_tools=None):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--run", required=True)
    parser.add_argument("--log-date", type=parse_log_date, help="Explicit original UTC+8 date; omitted retains 20261020 behavior")
    parser.add_argument("--skill", type=int, help="One exact original wrapper skill; omitted retains the single-item gate")
    parser.add_argument("--output", type=Path, help="New review path under work/tmp; existing evidence is immutable")
    parser.add_argument("--inventory", type=Path, required=True)
    parser.add_argument("--actual-level-catalog", type=Path, help="Explicit actual character-level source; existing dedicated route gates stay mandatory")
    args = parser.parse_args(argv)
    assert re.fullmatch(r"[A-Za-z0-9-]+", args.run)
    log_folder = args.log_date.strftime("%Y%m%d") if args.log_date is not None else "20261020"
    verified_at = args.log_date.isoformat() if args.log_date is not None else "2026-10-20"
    base = ROOT / "work/logs" / log_folder / ("skill-release-" + args.run)
    wrapper, setup = read(base / "wrapper-batch.json"), read(base / "setup.json")
    assert wrapper["ExitCode"] == 0
    ids = [int(value) for value in wrapper["Skills"].split(",")]
    skill = selected_skill(ids, args.skill)
    member = setup["Members"][0]
    character = member["Id"]
    assert len(setup["Members"]) == 1
    branch = wrapper["Branch"]
    inventory = read(args.inventory)
    assert setup["GameSha256"] == inventory["GameSha256"]
    assert setup["PackageIndexSha256"] == inventory["PackageIndexSha256"]
    source = read(base / f"sources-{character}.json")
    mask = source["Profile"]["ClassMask"]
    assert source["Profile"]["WeaponExpert"]["SelectedBranch"] == branch
    legal = next(p for p in inventory["Classes"] if p["ClassMask"] == mask)
    definition = next(s for s in legal["Skills"] if s["SkillId"] == skill)
    assert definition["IncludedBy"] == "common-effective-registration"
    actual_qualification = None
    if args.actual_level_catalog:
        from skill_release_actual_levels import qualify
        actual_qualification = qualify(inventory,source,skill,args.actual_level_catalog,ROOT,dedicated=True)
    input_path = (selected_input_path(base, character, skill) if args.skill is not None
                  else base / f"dedicated-input-{character}-{skill}.json")
    original = read(input_path)
    assert original["Character"] == character and original["Skill"] == skill
    assert original["DroppedFrames"] == 0 and original["Error"] is None
    inputs = original["Inputs"]
    log_date_binding = explicit_log_date_binding(original, args.log_date) if args.log_date is not None else None
    whole = read(base / "frames.json")
    rank, registration = native_rank(whole, skill, inputs[0]["Utc"])
    assert rank > 0 and original["NativeRegisteredValue"] == rank
    frames = [(frame, bytes.fromhex(frame["Hex"])) for frame in original["Frames"]]
    assert all(u16(packet, 0) == frame["Opcode"] for frame, packet in frames)
    assert not any(frame["Opcode"] in (1978, 63186) for frame, _ in frames)
    frequency = ctypes.c_longlong()
    assert ctypes.windll.kernel32.QueryPerformanceFrequency(ctypes.byref(frequency))
    frequency = frequency.value
    accepted = []
    if skill in (62005, 62006):
        mains = [(item, bytes.fromhex(item["Hex"])) for item in inputs
                 if u16(bytes.fromhex(item["Hex"]), 0) == 41097]
        assert [u16(packet, 2) for _, packet in mains] == ([62005] if skill == 62005 else [62005, 62006])
        motions = []
        for request, sent in mains:
            key = u16(sent, 2)
            assert len(sent) == 10 and sent[4:] == bytes(6)
            height_reports = [(item, bytes.fromhex(item["Hex"])) for item in inputs
                              if item["At"] < request["At"] and u16(bytes.fromhex(item["Hex"]), 0) == 36684]
            report, packet = height_reports[-1]
            assert len(packet) == 6 and (request["At"] - report["At"]) / frequency <= .250
            height = struct.unpack_from("<f", packet, 2)[0]
            window = [(frame, raw) for frame, raw in frames if frame["At"] >= request["At"]]
            starts = [frame for frame, raw in window if frame["Opcode"] == 40994 and u16(raw, 2) == key
                      and len(raw) == 14 and raw[12] != 0]
            actions = [frame for frame, raw in window if frame["Opcode"] == 16863 and u16(raw, 10) == key
                       and u32(raw, 28) == (602 if key == 62005 else 603)]
            results = [frame for frame, raw in window if frame["Opcode"] == 8941 and u16(raw, 2) == key
                       and u32(raw, 4) == character and u32(raw, 8) == character]
            motion = next((frame, raw) for frame, raw in window if frame["Opcode"] == 47983
                          and len(raw) == 20 and u32(raw, 2) == character and u16(raw, 18) == 4)
            assert len(starts) == len(actions) == len(results) == 1
            assert math.isfinite(height)
            if key == 62005:
                assert height == 0
            else:
                ground, ground_raw = motions[0]
                elapsed = (report["At"] - ground["At"]) / frequency
                prediction = struct.unpack_from("<f", ground_raw, 6)[0] + 17.5 * struct.unpack_from("<f", ground_raw, 10)[0] * elapsed - 17.5 * elapsed * elapsed
                assert height > 0 and abs(height - prediction) < .1
            assert abs(struct.unpack_from("<f", motion[1], 6)[0] - height) < .001
            motions.append(motion)
            accepted.append({"Skill": key, "Request": request, "Start": starts[0], "Action": actions[0], "Result": results[0], "Motion": motion[0]})
        last, raw = motions[-1]
        height, velocity_parameter = struct.unpack_from("<ff", raw, 6)
        velocity = 17.5 * velocity_parameter
        flight_seconds = (velocity + math.sqrt(velocity * velocity + 70 * height)) / 35
        assert (original["EndedAt"] - last["At"]) / frequency >= flight_seconds + .25
        kind = "native-ground-jump" if skill == 62005 else "native-air-jump"
        effect = "真实原生起跳/动作/结果及当前飞行结束窗通过；没有落地ACK或图形表现证明"
    elif skill == 62029:
        mains = [(item, bytes.fromhex(item["Hex"])) for item in inputs]
        assert len(mains) == 2 and all(u16(raw, 0) == 13189 and len(raw) == 6 for _, raw in mains)
        slot = u16(mains[0][1], 2)
        assert u16(mains[1][1], 2) == slot
        # Existing adapter operation values; exact current ACK/birth/removal
        # below are independent acceptance facts, not an official-server claim.
        assert [u16(raw, 4) for _, raw in mains] == [1, 0]
        native_team = [(frame, bytes.fromhex(frame["Hex"])) for frame in whole
                       if frame["Id"] == 62569 and stamp(frame["Utc"]) <= stamp(mains[0][0]["Utc"])]
        team = [(frame, raw) for frame, raw in native_team if len(raw) == 13 and u16(raw, 2) == slot and raw[12] == 0]
        assert team
        partner = u32(team[-1][1], 8)
        assert partner > 0
        births = []
        for frame, raw in frames:
            if frame["Opcode"] != 36124 or u16(raw, 6) != 63500:
                continue
            offset = 34
            offset += 2 + u16(raw, offset)
            level, picture = u16(raw, offset), u32(raw, offset + 2)
            offset += 6 + 8 + 8 + 12 + 2
            mask_bytes = raw[offset:offset + 3]
            assert mask_bytes[0] & 3 == 3 and mask_bytes[0] & 0x20
            offset += 3
            hp, maximum = u32(raw, offset), u32(raw, offset + 4)
            offset += 8 + (4 if mask_bytes[0] & 0x10 else 0)
            owner = u32(raw, offset)
            assert owner == character and level > 0 and maximum > 0 and 0 < hp <= maximum
            assert mains[0][0]["At"] <= frame["At"] < mains[1][0]["At"]
            births.append({"Frame": frame, "Actor": u32(raw, 2), "Owner": owner,
                           "Level": level, "Picture": picture, "Hp": hp, "MaxHp": maximum})
        assert len(births) == 1
        born = births[0]
        removes = [frame for frame, raw in frames if frame["Opcode"] == 34024
                   and len(raw) == 6 and u32(raw, 2) == born["Actor"] and frame["At"] >= mains[1][0]["At"]]
        assert len(removes) == 1
        states = []
        for (request, _), state in zip(mains, (1, 0)):
            matching = [frame for frame, raw in frames if frame["Opcode"] == 554 and len(raw) == 9
                        and raw[2] == state and u16(raw, 3) == slot and frame["At"] >= request["At"]]
            assert matching
            states.append(matching[0])
        assert (original["EndedAt"] - removes[0]["At"]) / frequency >= .45
        assert original["Route"]["Born"]["Actor"] == born["Actor"]
        assert original["Route"]["Partner"] == partner
        cooldown = original["Route"]["CooldownTenths"]
        assert (mains[1][0]["At"] - states[0]["At"]) / frequency >= cooldown / 10
        accepted = [{"TeamRegistration": team[-1][0], "Partner": partner, "Born": born,
                     "SummonRequest": mains[0][0], "RecallRequest": mains[1][0],
                     "States": states, "ExactRemove": removes[0], "CooldownTenths": cooldown}]
        kind = "native-eidolon-summon-recall"
        effect = "真实本人源神出场、状态回执、冷却后准确收回通过；源神战斗/成长效果另验"
    else:
        raise ValueError("Dedicated route review not implemented; keep unaccepted")
    selection_binding = (explicit_selection_binding(original, whole, character, skill, accepted, frequency)
                         if args.skill is not None else None)
    admission, released = read(base / f"admission-{character}.json"), read(base / f"release-{character}.json")
    assert admission["After"]["OwnerEpoch"] == admission["Before"]["OwnerEpoch"] + 1
    assert released["Confirmed"] and released["Retained"] and not released["Owner"]["OwnerPresent"]
    assert released["Owner"]["LeaseUntilUtcMs"] == 0
    assert released["Owner"]["OwnerEpoch"] == admission["After"]["OwnerEpoch"]
    for item in wrapper["Appends"]:
        path = base / item["File"]
        assert sha(path).upper() == item["Sha256"].upper()
        assert path.stat().st_size == item["End"] - item["Start"]
    map_logs = ["wrapper-map-whole-append.log", "wrapper-map-whole-append.stderr.log"]
    map_lines = [line for name in map_logs
                 for line in (base / name).read_text(encoding="utf-8-sig").splitlines()]
    runtime_errors = [line for line in map_lines if re.search(r"faulted|exception|degraded|unresolved|reject|refus|aborted|consumer-unavailable|unqualified", line, re.I)]
    assert not runtime_errors, runtime_errors
    output = args.output.resolve() if args.output else ROOT / "work/tmp" / f"skill-release-{args.run}-dedicated-review.json"
    assert output.is_relative_to((ROOT / "work/tmp").resolve()) and (replay_only or not output.exists()), "Use a new review path under work/tmp; preserve original evidence"
    evidence = [(base / name).relative_to(ROOT).as_posix() for name in
                [f"dedicated-input-{character}-{skill}.json", "frames.json", f"sources-{character}.json",
                 f"admission-{character}.json", f"release-{character}.json", "wrapper-batch.json", *map_logs]]
    record = {"ClassMask": mask, "Branch": branch, "SkillId": skill, "Status": "已通过",
              "Batch": "skill-release-" + args.run, "VerifiedAt": verified_at, "InputKind": kind,
              "EffectStatus": effect, "Counted": True, "Issue": "专项入口独审；不以普通Spell回执数量判定。",
              "Facts": {name: True for name in ["LegalSource", "PositiveNativeRegistration", "Accepted",
                        "ActionOrQualifiedActionlessEffect", "FullObservation", "NoUnexpectedFailureOrCancellation", "ActualConfirmedRelease"]},
              "Evidence": evidence + [output.relative_to(ROOT).as_posix()]}
    review = {"Audit": {"NativeRegistration": registration, "Requests": accepted,
        "Frequency": frequency, "Release": released, "WholeMapRuntimeErrors": runtime_errors,
        "Originals": [{"Path": p, "Sha256": sha(ROOT / p)} for p in evidence],
        **({"LogDateBinding": log_date_binding} if log_date_binding is not None else {}),
        **({"ExplicitSelectionBinding": selection_binding} if selection_binding is not None else {}),
        "Boundary": "Calculated native flight interval and exact source transition only; no synthetic landing ACK or full graphics/physics proof."},
        "Records": [record]}
    if actual_qualification is not None:
        from skill_release_actual_levels import make_formal
        record['ActualLevelRegistrationQualification'] = actual_qualification
        review['Audit']['ActualLevelRegistrationQualification'] = actual_qualification
        review = make_formal(review,args.actual_level_catalog,args.inventory,output,ROOT,dedicated=True,tools=actual_tools)
    if replay_only:
        assert actual_qualification is not None, "Non-writing dedicated replay needs its explicit actual-level contract"
        return review
    output.write_text(json.dumps(review, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"Review": output.relative_to(ROOT).as_posix(), "Skill": skill, "Branch": branch, "Passed": True}, ensure_ascii=False))

if __name__ == "__main__":
    main()
