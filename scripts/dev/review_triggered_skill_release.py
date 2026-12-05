"""Review source-qualified automatic child results without inventing learned keys."""
import argparse
import ctypes
import json
import re
import struct
import sys
from pathlib import Path

sys.dont_write_bytecode = True
from review_dedicated_skill_release import ROOT, read, sha, stamp, u16, u32, native_rank

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--run", required=True)
    parser.add_argument("--inventory", type=Path, required=True)
    parser.add_argument("--catalog-evidence", type=Path, required=True)
    parser.add_argument("--node", type=int, required=True)
    parser.add_argument("--root", type=int, required=True)
    parser.add_argument("--parent", type=int, required=True)
    parser.add_argument("--child", type=int, required=True)
    parser.add_argument("--additional-catalog", type=Path)
    parser.add_argument("--consumption-path", help="Exact counter/condition/carrier path, separate from the retained source marker")
    parser.add_argument("--branch-marker", type=int)
    args = parser.parse_args()
    assert re.fullmatch(r"[A-Za-z0-9-]+", args.run)
    base = ROOT / "work/logs/20261020" / ("skill-release-" + args.run)
    wrapper, setup = read(base / "wrapper-batch.json"), read(base / "setup.json")
    assert wrapper["ExitCode"] == 0 and len(setup["Members"]) == 1
    character = setup["Members"][0]["Id"]
    inventory, catalog = read(args.inventory), read(args.catalog_evidence)
    if args.additional_catalog:
        extra = read(args.additional_catalog)
        for name in ("GameSha256", "PackageIndexSha256"):
            assert extra[name] == catalog[name]
        assert not set(e["Effect"] for e in catalog["Effects"]) & set(e["Effect"] for e in extra["Effects"])
        catalog["Effects"] += extra["Effects"]
    for name in ("GameSha256", "PackageIndexSha256"):
        assert setup[name] == inventory[name] == catalog[name]
    source = read(base / f"sources-{character}.json")
    mask = source["Profile"]["ClassMask"]
    branch = source["Profile"]["WeaponExpert"]["SelectedBranch"]
    assert branch == wrapper["Branch"]
    profession = next(p for p in inventory["Classes"] if p["ClassMask"] == mask)
    node = next(n for n in profession["Road"]["Nodes"] if n["Position"] == args.node)
    assert node["Qualified"] and args.root in node["DefinitionIds"]
    assert args.node in source["Profile"]["AdventureRoadNodes"]
    road_evidence = []
    native_road = base / f"road-native-{character}.json"
    if native_road.exists():
        road = read(native_road)
        assert sorted(road["Expected"]) == sorted(road["Actual"])
        assert args.node in road["Actual"]
        response = bytes.fromhex(road["NativeWire"][-1]["ResponseHex"])
        assert u16(response, 0) == 52112 and len(response) == 8 + 4 * u16(response, 6)
        assert sorted(u32(response, off) for off in range(8, len(response), 4)) == sorted(road["Actual"])
        retained = read(base / f"road-persisted-{character}.json")
        assert retained["Matched"] and retained["Retained"] and args.node in retained["Actual"]
        road_evidence = [native_road, base / f"road-persisted-{character}.json"]
    else:
        assert args.node in source["OriginalRoad"], "Existing retained source, never a planned-only source"
    root = next(effect for effect in catalog["Effects"] if effect["Effect"] == args.root)
    assert root["Gaps"] == []
    counter_audit = None
    if args.consumption_path:
        path_ids = [int(value) for value in args.consumption_path.split(",")]
        assert len(path_ids) == 6 and len(set(path_ids)) == 6 and args.branch_marker
        nodes = [next(e for e in catalog["Effects"] if e["Effect"] == key) for key in path_ids]
        assert all(e["Gaps"] == [] for e in nodes)
        def has(index, kind, check):
            return any(m["Kind"] == kind and check(m["Parameters"]) for m in nodes[index]["Macros"])
        assert has(0, 3103, lambda p: p[0] == args.root and p[1] == p[2] == 0)
        assert has(0, 7011, lambda p: p[0] == path_ids[1])
        assert has(1, 3103, lambda p: p[0] == path_ids[0] and p[1] == p[2] == 5)
        assert has(1, 7020, lambda p: path_ids[2] in p[:5])
        assert has(2, 3103, lambda p: p[0] == args.branch_marker and p[1] == p[2] == 0)
        assert has(2, 7011, lambda p: p[0] == path_ids[3])
        assert has(3, 2215, lambda p: any(p[i] == args.parent and p[i + 1] == path_ids[4] for i in (0, 3)))
        assert has(4, 1083, lambda p: p[0] == path_ids[0] and p[2] == path_ids[5])
        assert has(5, 1999, lambda p: p[0] == args.child)
        carrier, effect_path = path_ids[-1], [args.root] + path_ids
    else:
        assert root["EventTrigger"] is not None
        choices = [int(value) for macro in root["EventMacros"] if macro["Kind"] == 7011
                   for value in macro["Parameters"][:4] if value > 0]
        carriers = [effect for effect in catalog["Effects"] if effect["Effect"] in choices and effect["Gaps"] == []
                    and any(m["Kind"] == 1999 and int(m["Parameters"][0]) == args.child for m in effect["Macros"])]
        assert len(carriers) == 1
        carrier = carriers[0]["Effect"]
        effect_path = [args.root, carrier]
    child_definition = next(s for s in catalog["Spells"] if s["Skill"] == args.child)
    assert child_definition["Kind"] in (2, 18)
    whole = read(base / "frames.json")
    if args.consumption_path:
        stacks, active, qualified_results = [], False, []
        for frame in whole:
            raw = bytes.fromhex(frame["Hex"])
            if frame["Id"] == 17501 and u32(raw, 2) == character:
                effect = u32(raw, 6)
                if effect == path_ids[0]:
                    stacks.append({"Stacks": raw[15], "Frame": frame})
                if effect == path_ids[3]:
                    assert any(s["Stacks"] == 5 for s in stacks), "No real five-stack condition before activation"
                    active = True
            if frame["Id"] == 28356 and u32(raw, 2) == character and u32(raw, 6) == path_ids[3]:
                active = False
            if frame["Id"] == 8941 and u16(raw, 2) == args.child and u32(raw, 8) == character:
                assert active, "Child observed without its actual current carrier alive"
                qualified_results.append(frame)
        assert {1, 2, 3, 4, 5}.issubset({s["Stacks"] for s in stacks})
        assert qualified_results
        counter_audit = {"Path": effect_path, "BranchMarker": args.branch_marker, "ActualStackFrames": stacks,
                         "CarrierQualifiedResults": qualified_results,
                         "Boundary": "First path edge is the current source-marker requirement; remaining edges are exact current child/condition/2215/trigger macros. Native stacks and carrier lifetime are observed; no stack or marker is injected."}
    files = sorted(base.glob(f"ordered-input-{character}-*-{args.parent}.json"))
    assert files
    frequency = ctypes.c_longlong()
    assert ctypes.windll.kernel32.QueryPerformanceFrequency(ctypes.byref(frequency))
    frequency = frequency.value
    attempts, results = [], []
    for path in files:
        row = read(path)
        current = row["NativeInput"]
        assert current and current["Error"] is None
        mains = [item for item in current["Inputs"] if item["Phase"].endswith("/actual-input")]
        assert len(mains) == 1
        request = mains[0]
        packet = bytes.fromhex(request["Hex"])
        assert u16(packet, 0) == 59811 and u16(packet, 2) == args.parent
        target = u32(packet, 4)
        rank, registration = native_rank(whole, args.parent, request["Utc"])
        observation = current["ReleaseObservation"]
        assert rank > 0 and observation["Context"]["ActualRank"] == rank
        assert row["RegisteredBeforeInput"] == rank and current["Plan"]["NativeRegisteredValue"] == rank
        assert observation["DroppedFrames"] == 0 and not observation["TimedOut"]
        frames = [(frame, bytes.fromhex(frame["Hex"])) for frame in current["Frames"] if frame["At"] >= request["At"]]
        assert not any(frame["Opcode"] in (1978, 63186) for frame, _ in frames)
        starts = [frame for frame, raw in frames if frame["Opcode"] == 40994 and u16(raw, 2) == args.parent
                  and len(raw) == 14 and raw[12] != 0]
        actions = [(frame, raw) for frame, raw in frames if frame["Opcode"] == 16863 and u16(raw, 10) == args.parent]
        assert len(starts) == len(actions) == 1
        action, raw_action = actions[0]
        timing = observation["Context"]["Timing"]
        assert timing["Skill"] == args.parent and timing["Registered"] == rank
        assert timing["MotionSha256"] and timing["KfmSha256"] and not timing["Actionless"]
        assert timing["PreparationMilliseconds"] == 0 and u32(raw_action, 28) == timing["Action"]
        assert timing["EndMilliseconds"] >= timing["LastHitMilliseconds"] > 0
        required = action["At"] + int((max(timing["EndMilliseconds"], timing["LastHitMilliseconds"]) + 1500) * frequency / 1000)
        assert observation["EndedAt"] >= max(required, request["At"] + 4000 * frequency / 1000)
        found = []
        for frame, raw in frames:
            if frame["Opcode"] != 8941 or len(raw) != 26 or u16(raw, 2) != args.child:
                continue
            assert u32(raw, 8) == character and u32(raw, 4) == target
            value, flags = struct.unpack_from("<iI", raw, 12)
            assert action["At"] <= frame["At"] <= observation["EndedAt"]
            if value > 0 and flags & (0x8 | 0x200) == 0:
                found.append({"Frame": frame, "Source": character, "Target": target, "Value": value, "Flags": flags,
                              "ParentRequestAt": request["At"], "ParentActionAt": action["At"]})
        results.extend(found)
        attempts.append({"Input": path.relative_to(ROOT).as_posix(), "Request": request, "Rank": rank,
                         "Action": action, "RequiredEndAt": required, "EndedAt": observation["EndedAt"], "ExactPositiveChildResults": found})
    assert results, "No exact positive result for this child; keep it unaccepted"
    admission, release = read(base / f"admission-{character}.json"), read(base / f"release-{character}.json")
    assert release["Confirmed"] and release["Retained"] and not release["Owner"]["OwnerPresent"]
    assert release["Owner"]["LeaseUntilUtcMs"] == 0
    assert release["Owner"]["OwnerEpoch"] == admission["After"]["OwnerEpoch"] == admission["Before"]["OwnerEpoch"] + 1
    for entry in wrapper["Appends"]:
        path = base / entry["File"]
        assert sha(path).upper() == entry["Sha256"].upper() and path.stat().st_size == entry["End"] - entry["Start"]
    lines = (base / "wrapper-map-whole-append.log").read_text(encoding="utf-8-sig").splitlines()
    errors = [line for line in lines if re.search(r"faulted|exception|degraded|unresolved|reject|refus|aborted|consumer-unavailable|unqualified", line, re.I)]
    assert not errors, errors
    output = ROOT / "work/tmp" / f"skill-release-{args.run}-triggered-{args.child}-review.json"
    evidence = [p.relative_to(ROOT).as_posix() for p in files + road_evidence]
    evidence += [(base / name).relative_to(ROOT).as_posix() for name in ["frames.json", f"sources-{character}.json",
                 f"admission-{character}.json", f"release-{character}.json", "wrapper-batch.json", "wrapper-map-whole-append.log"]]
    evidence += [args.catalog_evidence.resolve().relative_to(ROOT).as_posix(), output.relative_to(ROOT).as_posix()]
    if args.additional_catalog:
        evidence.append(args.additional_catalog.resolve().relative_to(ROOT).as_posix())
    total = sum(item["Value"] for item in results)
    facts = {name: True for name in ["LegalSource", "Accepted", "ActionOrQualifiedActionlessEffect", "FullObservation",
             "NoUnexpectedFailureOrCancellation", "ActualConfirmedRelease", "ParentPositiveNativeRegistration",
             "CurrentTriggerGraphQualified", "SourceActiveAtInvocation", "ExactTriggeredSkillResult", "NoDirectChildRequest"]}
    facts["PositiveNativeRegistration"] = False
    record = {"ClassMask": mask, "Branch": branch, "SkillId": args.child, "Status": "已通过", "Counted": True,
              "Batch": "skill-release-" + args.run, "VerifiedAt": "2026-10-20", "InputKind": "source-triggered-skill",
              "EffectStatus": f"当前合法来源实际触发{len(results)}次正结果/合计{total}；概率、精确公式及全部条件另验",
              "Issue": "自动子技，无手动子请求；不冒充子技能学习或正登记。",
              "TriggerSource": {"ParentSkillId": args.parent, "ChildSkillId": args.child, "RootEffectId": args.root,
                                "CarrierEffectId": carrier, "EffectPath": effect_path, "RoadNode": args.node},
              "Facts": facts, "Evidence": evidence}
    output.write_text(json.dumps({"Audit": {"ParentAttempts": attempts, "CurrentSourceRoot": args.root,
        "Carrier": carrier, "CounterAudit": counter_audit, "ExactChildResults": results, "Release": release,
        "Boundary": "Current retained source selection plus complete current trigger graph and exact own child results. No direct child registration/input, official chance/formula or GUI acceptance is claimed."},
        "Records": [record]}, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"Review": output.relative_to(ROOT).as_posix(), "Child": args.child, "Count": len(results), "Value": total}, ensure_ascii=False))

if __name__ == "__main__":
    main()
