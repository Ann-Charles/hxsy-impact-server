"""Recheck retained accepted contexts against current registration replay rules."""
import argparse
import json
import re
import sys
from pathlib import Path

sys.dont_write_bytecode = True
from review_dedicated_skill_release import ROOT, read, sha, native_rank
from skill_release_acceptance import load_ledger

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--expected-contexts", type=int)
    parser.add_argument("--output", type=Path, default=ROOT / "work/tmp/skill-release-registration-replay-027.json")
    args = parser.parse_args()
    ledger = load_ledger(ROOT / "docs/modules/combat-skill-release-acceptance.json")
    current = {}
    for row in ledger["Records"]:
        current[(row["ClassMask"], row["Branch"], row["SkillId"])] = row
    rows, cache = [], {}
    for key, record in current.items():
        if record["Status"] != "已通过":
            continue
        source_skill = record.get("TriggerSource", {}).get("ParentSkillId", record["SkillId"])
        frame_path = next(p for p in record["Evidence"] if p.endswith("/frames.json"))
        if frame_path not in cache:
            cache[frame_path] = read(ROOT / frame_path)
        inputs = []
        for name in record["Evidence"]:
            if not re.match(r"(?:ordered-input|input|dedicated-input)-\d+-", Path(name).name):
                continue
            original = read(ROOT / name)
            value = original.get("NativeInput", original)
            if not value:
                continue
            if value.get("Plan", {}).get("Skill") == source_skill:
                expected = value["ReleaseObservation"]["Context"]["ActualRank"]
            elif value.get("Skill") == source_skill and "NativeRegisteredValue" in value:
                expected = value["NativeRegisteredValue"]
            else:
                continue
            rank, frame = native_rank(cache[frame_path], source_skill, value["Inputs"][0]["Utc"])
            assert rank > 0 and rank == expected, (key, name, rank, expected)
            inputs.append({"Input": name, "InputSha256": sha(ROOT / name), "Rank": rank,
                           "LastApplicableFrame": frame})
        assert inputs, (key, "No exact parent or own original input")
        rows.append({"ClassMask": key[0], "Branch": key[1], "Skill": key[2], "InputSkill": source_skill,
                     "Frames": frame_path, "FramesSha256": sha(ROOT / frame_path), "Inputs": inputs})
    if args.expected_contexts is not None:
        assert len(rows) == args.expected_contexts
    result = {"AcceptedContexts": len(rows), "DistinctOriginalFrameSets": len(cache), "Rows": rows,
              "Boundary": "Read-only original replay, no game request. S61419 updates listed values; absent keys in unrelated deltas are retained. Explicit zero, S26144 omission and S49406 replacement are separate removal gates. Every current accepted context retains its actual positive own/parent rank."}
    output = args.output.resolve()
    assert output.is_relative_to(ROOT / "work")
    output.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"AcceptedContexts": len(rows), "DistinctOriginalFrameSets": len(cache), "Output": output.relative_to(ROOT).as_posix()}))

if __name__ == "__main__":
    main()
