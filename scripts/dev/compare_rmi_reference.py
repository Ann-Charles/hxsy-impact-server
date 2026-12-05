"""Compare MCP-exported V15 network registrations with the Impact registry.

Sequence ranges are research candidates under an explicit insertions-only
hypothesis. They never establish a current message name, direction, or layout.
"""

from __future__ import annotations

import argparse
import csv
import hashlib
import json
import re
import tempfile
from collections import Counter
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
IMPACT_HASH = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2"
V15_HASH = "363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f"
PURECALL = "0x1401f5bec"


def require(condition: bool, message: str) -> None:
    if not condition:
        raise ValueError(message)


def read_json(path: Path) -> object:
    return json.loads(path.read_text(encoding="utf-8-sig"))


def sha256(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def write_new(path: Path, value: object) -> None:
    with path.open("x", encoding="utf-8", newline="") as stream:
        json.dump(value, stream, ensure_ascii=False, indent=2)
        stream.write("\n")


def write_csv(path: Path, rows: list[dict]) -> None:
    require(bool(rows), "Empty table.")
    with path.open("x", encoding="utf-8-sig", newline="") as stream:
        writer = csv.DictWriter(stream, fieldnames=list(rows[0]))
        writer.writeheader()
        for row in rows:
            writer.writerow(
                {
                    key: json.dumps(value, ensure_ascii=False)
                    if isinstance(value, (list, dict))
                    else value
                    for key, value in row.items()
                }
            )


def direction_rows(registry: dict, evidence: list[dict], annotations: dict) -> list[dict]:
    require(registry["summary"]["sample_sha256"] == IMPACT_HASH, "Impact sample mismatch.")
    require(annotations["gameSha256"] == IMPACT_HASH, "Annotation sample mismatch.")
    lookup = {(row["channel"], row["ordinal"]): row for row in evidence}
    require(len(lookup) == len(evidence) == len(registry["items"]), "Direction coverage mismatch.")
    known = {(row["channel"], row["ordinal"]): row for row in annotations["annotations"]}
    rows = []
    for item in registry["items"]:
        proof = lookup[(item["channel"], item["ordinal"])]
        require(
            proof["factory_va"] == item["factory_va"] and proof["wire_id"] == item["wire_id"],
            "Direction identity mismatch.",
        )
        events = [row for row in proof["event_vtables"] if row["dispatch"] != PURECALL]
        require(len(events) <= 1, "Ambiguous concrete event vtable.")
        require(events or len(proof["non_event_vtables"]) >= 2, "Unclassified factory.")
        direction = "s2c" if events else "c2s"
        annotation = known.get((item["channel"].lower(), item["ordinal"]), {})
        require(
            not annotation or annotation["direction"] == direction, "Annotation direction mismatch."
        )
        rows.append(
            {
                "channel": item["channel"],
                "ordinal": item["ordinal"],
                "wire_id": item["wire_id"],
                "direction": direction,
                "factory_va": item["factory_va"],
                "factory_rva": item["factory_rva"],
                "event_vtable": events[0]["va"] if events else "",
                "dispatch_va": events[0]["dispatch"] if events else "",
                "analysis_name": annotation.get("analysisName", ""),
                "semantic_status": annotation.get("semanticStatus", "unknown"),
                "evidence": annotation.get("evidence", []),
            }
        )
    return rows


def v15_rows(pc: dict, other: list[dict], factories: list[dict]) -> list[dict]:
    require(pc["module"] == "ZoneServer" and pc["sha256"] == V15_HASH, "V15 sample mismatch.")
    factory_lookup = {}
    for entry in factories:
        match = re.search(
            r"CNetCommandGeneratorImpl<lapis::(CN[CE]_[A-Za-z0-9_]+)>::operator",
            entry.get("demangled") or "",
        )
        if match:
            require(match[1] not in factory_lookup, "Duplicate factory class.")
            factory_lookup[match[1]] = entry["va"]
    rows = []
    for item in pc["pc_registrations"]:
        require(len(item["classes"]) == 1, "Ambiguous V15 registration.")
        class_name = item["classes"][0]
        require(item["factory"]["va"] == factory_lookup[class_name], "PC factory mismatch.")
        rows.append(
            {
                "table": "PC",
                "ordinal": item["ordinal"],
                "wire_id": item["ordinal"],
                "direction": "s2c" if item["template_direction"] == "C" else "c2s",
                "template_index": item["template_index"],
                "class_name": class_name,
                "factory_va": factory_lookup[class_name],
                "registration_entry": pc["registration_entry"],
                "registration_site": item["registration_call"],
                "constructor_va": item["constructor_va"],
                "id_global": item["ncid_refs"][0]["va"],
            }
        )
    for table in other:
        for ordinal, item in enumerate(table["registrations"]):
            require(
                len(item["refs"]) == 1 and item["refs"][0]["asm"].startswith("mov "),
                "Unexpected NCID write.",
            )
            rows.append(
                {
                    "table": table["table"],
                    "ordinal": ordinal,
                    "wire_id": ordinal,
                    "direction": "interserver"
                    if table["table"] != "GMTool"
                    else "gm_bidirectional",
                    "template_index": "",
                    "class_name": item["class"],
                    "factory_va": factory_lookup[item["class"]],
                    "registration_entry": table["entry"],
                    "registration_site": item["refs"][0]["va"],
                    "constructor_va": "",
                    "id_global": item["id_global"],
                }
            )
    require(len({row["class_name"] for row in rows}) == len(rows), "Duplicate registered class.")
    require(len({row["factory_va"] for row in rows}) == len(rows), "Duplicate registered factory.")
    return rows


def sequence_candidates(v15: list[dict], current: list[dict], catalog: dict) -> list[dict]:
    require(
        catalog["v15Sha256"] == V15_HASH and catalog["impactSha256"] == IMPACT_HASH,
        "Crosswalk sample mismatch.",
    )
    anchors = {row["v15Class"]: row for row in catalog["pairs"]}
    require(len(anchors) == len(catalog["pairs"]), "Duplicate anchor class.")
    require(
        len({row["impactWireId"] for row in catalog["pairs"]}) == len(anchors),
        "Duplicate anchor target.",
    )
    require(
        set(anchors).issubset({row["class_name"] for row in v15 if row["table"] == "PC"}),
        "Anchor class is absent from the V15 PC registry.",
    )
    current_by_id = {(row["channel"], row["wire_id"]): row for row in current}
    result = []
    for direction in ("c2s", "s2c"):
        old_rows = sorted(
            [row for row in v15 if row["table"] == "PC" and row["direction"] == direction],
            key=lambda row: row["template_index"],
        )
        new_rows = [
            row for row in current if row["channel"] == "Zone" and row["direction"] == direction
        ]
        new_ranks = {row["wire_id"]: rank for rank, row in enumerate(new_rows)}
        positions = [(-1, -1, None)]
        for rank, row in enumerate(old_rows):
            anchor = anchors.get(row["class_name"])
            if anchor:
                target = current_by_id[("Zone", anchor["impactWireId"])]
                require(target["direction"] == direction, "Anchor direction mismatch.")
                positions.append((rank, new_ranks[target["wire_id"]], anchor))
        positions.append((len(old_rows), len(new_rows), None))
        for left, right in zip(positions, positions[1:], strict=False):
            require(right[1] > left[1], "Anchor ordering conflicts; sequence hypothesis rejected.")
        for rank, row in enumerate(old_rows):
            anchor = anchors.get(row["class_name"])
            if anchor:
                target = current_by_id[("Zone", anchor["impactWireId"])]
                targets = [target]
                status = anchor["status"]
                proof = anchor["evidence"]
                reason = "Independent business evidence or explicitly marked business candidate."
            else:
                left = max((p for p in positions if p[0] < rank), key=lambda p: p[0])
                right = min((p for p in positions if p[0] > rank), key=lambda p: p[0])
                start = left[1] + rank - left[0]
                end = right[1] - (right[0] - rank)
                targets = new_rows[start : end + 1] if end >= start else []
                status = "sequence_candidate" if targets else "unmapped"
                proof = []
                reason = (
                    "Order range under candidate anchors and the insertions-only hypothesis."
                    if targets
                    else "No insertion range; check candidate anchors and consumers."
                )
            result.append(
                {
                    "v15_direction": direction,
                    "v15_template_index": row["template_index"],
                    "v15_wire_id": row["wire_id"],
                    "v15_class": row["class_name"],
                    "v15_factory_va": row["factory_va"],
                    "mapping_status": status,
                    "mapping_reason": reason,
                    "impact_candidate_count": len(targets),
                    "impact_ordinals": [target["ordinal"] for target in targets],
                    "impact_wire_ids": [target["wire_id"] for target in targets],
                    "impact_factory_vas": [target["factory_va"] for target in targets],
                    "impact_names": [target["analysis_name"] for target in targets],
                    "evidence": proof,
                }
            )
    return result


def self_test() -> None:
    old = [
        {
            "table": "PC",
            "direction": "c2s",
            "template_index": i,
            "wire_id": i,
            "class_name": name,
            "factory_va": hex(i + 1),
        }
        for i, name in enumerate(("First", "Middle", "Last"))
    ]
    new = [
        {
            "channel": "Zone",
            "direction": "c2s",
            "ordinal": i,
            "wire_id": i + 10,
            "factory_va": hex(i + 10),
            "analysis_name": "",
        }
        for i in range(4)
    ]
    catalog = {
        "v15Sha256": V15_HASH,
        "impactSha256": IMPACT_HASH,
        "pairs": [
            {"v15Class": "First", "impactWireId": 10, "status": "candidate", "evidence": []},
            {"v15Class": "Last", "impactWireId": 13, "status": "candidate", "evidence": []},
        ],
    }
    result = sequence_candidates(old, new, catalog)
    require(result[1]["impact_wire_ids"] == [11, 12], "Insertion ambiguity lost.")
    catalog["pairs"][1]["impactWireId"] = 10
    try:
        sequence_candidates(old, new, catalog)
    except ValueError:
        pass
    else:
        raise AssertionError("Conflicting anchors accepted.")
    with tempfile.TemporaryDirectory(dir=ROOT / "work" / "tmp") as task_directory:
        path = Path(task_directory) / "existing.json"
        write_new(path, {})
        try:
            write_new(path, {})
        except FileExistsError:
            pass
        else:
            raise AssertionError("Existing export overwritten.")
    print("V15 / Impact RMI comparison self-test passed.")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--self-test", action="store_true")
    for name in (
        "pc",
        "other",
        "factories",
        "map",
        "directions",
        "annotations",
        "catalog",
        "output-dir",
    ):
        parser.add_argument(f"--{name}", type=Path)
    args = parser.parse_args()
    if args.self_test:
        self_test()
        return
    paths = {
        key: getattr(args, key.replace("-", "_"))
        for key in ("pc", "other", "factories", "map", "directions", "annotations", "catalog")
    }
    require(
        all(paths.values()) and args.output_dir is not None,
        "All input paths and output-dir are required.",
    )
    paths = {key: path.resolve() for key, path in paths.items()}
    output = args.output_dir.resolve()
    require(
        output.is_relative_to((ROOT / "work" / "exports").resolve()),
        "Output must remain under work/exports.",
    )
    require(not output.exists(), "Output directory must be new.")
    current = direction_rows(
        read_json(paths["map"]), read_json(paths["directions"]), read_json(paths["annotations"])
    )
    v15 = v15_rows(read_json(paths["pc"]), read_json(paths["other"]), read_json(paths["factories"]))
    candidates = sequence_candidates(v15, current, read_json(paths["catalog"]))
    output.mkdir(parents=True)
    for name, rows in (
        ("impact-registry", current),
        ("v15-network-registry", v15),
        ("pc-sequence-crosswalk", candidates),
    ):
        write_csv(output / f"{name}.csv", rows)
        write_new(output / f"{name}.json", rows)
    summary = {
        "v15Sha256": V15_HASH,
        "impactSha256": IMPACT_HASH,
        "impactScopedMessages": len(current),
        "impactUniqueWireNumbers": len({row["wire_id"] for row in current}),
        "impactDirections": dict(
            Counter(f"{row['channel']}/{row['direction']}" for row in current)
        ),
        "v15ScopedMessages": len(v15),
        "v15UniqueWireNumbers": len({row["wire_id"] for row in v15}),
        "v15Tables": dict(Counter(row["table"] for row in v15)),
        "v15PcDirections": dict(Counter(row["direction"] for row in v15 if row["table"] == "PC")),
        "crosswalkStatus": dict(Counter(row["mapping_status"] for row in candidates)),
        "sequenceHypothesis": (
            "Preserve direction-specific template order; insertions only. "
            "Candidate ranges do not establish semantics, compatibility, "
            "or continued feature availability."
        ),
        "inputs": {
            key: {"path": path.relative_to(ROOT).as_posix(), "sha256": sha256(path)}
            for key, path in paths.items()
        },
        "outputs": {path.name: sha256(path) for path in output.iterdir()},
    }
    write_new(output / "manifest.json", summary)
    print(json.dumps({"summary": summary, "output": str(output)}, ensure_ascii=False))


if __name__ == "__main__":
    main()
