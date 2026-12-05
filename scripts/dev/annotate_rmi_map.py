"""Join the immutable Impact RMI registry with version-bound research annotations."""

from __future__ import annotations

import argparse
import csv
import hashlib
import io
import json
from collections import Counter
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
GAME_HASH = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2"
COUNTS = {"Login": 9, "World": 139, "Zone": 992}
KNOWLEDGE = {"unknown", "partial", "confirmed"}
HANDLING = {"unimplemented", "parsedOnly", "rejectOnly", "partial", "implemented"}
VALIDATION = {"pending", "packetObserved", "confirmedSubset"}
ADDED_COLUMNS = [
    "annotation_status",
    "direction",
    "analysis_name",
    "name_origin",
    "wire_status",
    "semantic_status",
    "codec_implemented",
    "handling",
    "implementation_scope",
    "client_validation",
    "client_validation_scope",
    "local_policies_json",
    "field_annotations_json",
    "evidence_json",
]


def require(condition: bool, message: str) -> None:
    if not condition:
        raise ValueError(message)


def hex_number(value: object) -> int:
    require(isinstance(value, str) and value.startswith("0x"), "Invalid hexadecimal address.")
    try:
        result = int(value[2:], 16)
    except ValueError as error:
        raise ValueError("Invalid hexadecimal address.") from error
    require(result >= 0, "Invalid hexadecimal address.")
    return result


def relative_evidence(value: object) -> str:
    require(isinstance(value, str) and bool(value), "Missing evidence path.")
    require(
        not Path(value).is_absolute()
        and ":" not in value
        and "\\" not in value
        and all(part not in {"", ".", ".."} for part in value.split("/")),
        "Evidence paths must remain workspace-relative.",
    )
    return value


def channel(value: object) -> str:
    require(isinstance(value, str), "Missing RMI channel.")
    result = value.capitalize()
    require(result in COUNTS, "Unknown RMI channel.")
    return result


def compact(value: object) -> str:
    return json.dumps(value, ensure_ascii=False, separators=(",", ":"))


def join_rows(raw: dict, catalog: dict, map_hash: str) -> list[dict]:
    summary = raw["summary"]
    require(
        summary["sample_sha256"] == GAME_HASH
        and hex_number(summary["imagebase"]) == 0x140000000
        and summary["items"] == sum(COUNTS.values())
        and summary["mapped_items"] == summary["items"]
        and not summary["unmapped"],
        "The source map differs from the verified Impact sample.",
    )
    require(
        catalog["schemaVersion"] == 1
        and catalog["module"] == "game.bin"
        and catalog["version"] == "18.0.1.58"
        and catalog["gameSha256"] == GAME_HASH
        and hex_number(catalog["imageBase"]) == 0x140000000
        and catalog["registryCounts"] == COUNTS
        and catalog["registryMapSha256"] == map_hash,
        "Catalog sample, schema or immutable source-map hash differs.",
    )
    relative_evidence(catalog["registryMapPath"])
    original = {}
    wire_keys = set()
    observed = Counter()
    for row in raw["items"]:
        name = channel(row["channel"])
        ordinal, wire_id = row["ordinal"], row["wire_id"]
        require(
            type(ordinal) is int
            and 0 <= ordinal < COUNTS[name]
            and type(wire_id) is int
            and 0 <= wire_id <= 65535,
            "Invalid source-map identity.",
        )
        key = (name, ordinal)
        wire_key = (name, wire_id)
        require(key not in original and wire_key not in wire_keys, "Duplicate source-map identity.")
        require(hex_number(row["factory_rva"]) > 0, "Missing source-map factory.")
        original[key] = row
        wire_keys.add(wire_key)
        observed[name] += 1
    require(dict(observed) == COUNTS, "Incomplete source-map channel counts.")
    for name, count in COUNTS.items():
        require(
            summary["channels"][name]["items"] == count
            and summary["channels"][name]["mapped"] == count,
            "Source summary channel count differs.",
        )

    annotations = {}
    annotated_wire_keys = set()
    for annotation in catalog["annotations"]:
        name = channel(annotation["channel"])
        key = (name, annotation["ordinal"])
        wire_key = (name, annotation["wireId"])
        require(
            key in original and key not in annotations and wire_key not in annotated_wire_keys,
            "Duplicate annotation or annotation absent from the registry.",
        )
        row = original[key]
        require(
            annotation["wireId"] == row["wire_id"]
            and hex_number(annotation["factoryRva"]) == hex_number(row["factory_rva"]),
            "Annotation wire ID or factory differs from its source registration.",
        )
        require(
            annotation["direction"].lower() in {"c2s", "s2c"}
            and annotation["nameOrigin"] == "analysis"
            and bool(annotation["analysisName"].strip())
            and bool(annotation["layout"].strip())
            and annotation["wireStatus"] in KNOWLEDGE
            and annotation["semanticStatus"] in KNOWLEDGE,
            "Invalid annotation name, direction or knowledge status.",
        )
        implementation = annotation["implementation"]
        validation = annotation["clientValidation"]
        require(
            type(implementation["codecImplemented"]) is bool
            and implementation["handling"] in HANDLING
            and bool(implementation["scope"].strip())
            and validation["status"] in VALIDATION
            and bool(validation["scope"].strip())
            and all(
                isinstance(policy, str) and policy.strip()
                for policy in implementation["localPolicies"]
            ),
            "Implementation and client validation need explicit scopes.",
        )
        field_names = set()
        for field in annotation["fields"]:
            field_name = field["name"]
            require(
                field_name not in field_names
                and bool(field_name.strip())
                and bool(field["wireType"].strip())
                and bool(field["meaning"].strip())
                and field["meaningStatus"] in KNOWLEDGE,
                "Invalid or duplicated field annotation.",
            )
            field_names.add(field_name)
            if field["meaningStatus"] == "unknown":
                require(
                    field_name.startswith("Field") or field_name == "OpaquePayload",
                    "Unknown fields must retain their offset or opaque-payload name.",
                )
            for offset in ("bodyOffset", "objectOffset"):
                value = field.get(offset)
                require(
                    value is None or (type(value) is int and value >= 0), "Invalid field offset."
                )
        evidence = annotation["evidence"]
        require(bool(evidence["documents"]), "Annotation requires a protocol evidence document.")
        for path in evidence["documents"] + evidence["sourceFiles"]:
            relative_evidence(path)
        for address in evidence["addresses"]:
            require(hex_number(address) >= 0x140000000, "Evidence address is not a sample VA.")
        annotations[key] = annotation
        annotated_wire_keys.add(wire_key)

    result = []
    for row in raw["items"]:
        item = dict(row)
        annotation = annotations.get((channel(row["channel"]), row["ordinal"]))
        item.update(dict.fromkeys(ADDED_COLUMNS, ""))
        item.update(annotation_status="unmarked", wire_status="unknown", semantic_status="unknown")
        if annotation is not None:
            implementation = annotation["implementation"]
            validation = annotation["clientValidation"]
            item.update(
                annotation_status="marked",
                direction=annotation["direction"],
                analysis_name=annotation["analysisName"],
                name_origin=annotation["nameOrigin"],
                wire_status=annotation["wireStatus"],
                semantic_status=annotation["semanticStatus"],
                codec_implemented=implementation["codecImplemented"],
                handling=implementation["handling"],
                implementation_scope=implementation["scope"],
                client_validation=validation["status"],
                client_validation_scope=validation["scope"],
                local_policies_json=compact(implementation["localPolicies"]),
                field_annotations_json=compact(annotation["fields"]),
                evidence_json=compact(annotation["evidence"]),
            )
        result.append(item)
    return result


def safe_path(value: str, subtree: str) -> Path:
    root = (ROOT / subtree).resolve()
    path = (ROOT / value).resolve()
    require(path.is_relative_to(root) and path != root, f"Path must remain inside {subtree}/.")
    return path


def self_test() -> None:
    items = []
    for name, count in COUNTS.items():
        for ordinal in range(count):
            items.append(
                {
                    "channel": name,
                    "ordinal": ordinal,
                    "wire_id": 12767 if ordinal == 0 else ordinal,
                    "factory_rva": hex(0x1000 + len(items)),
                }
            )
    raw = {
        "summary": {
            "sample_sha256": GAME_HASH,
            "imagebase": "0x140000000",
            "items": 1140,
            "mapped_items": 1140,
            "unmapped": [],
            "channels": {name: {"items": count, "mapped": count} for name, count in COUNTS.items()},
        },
        "items": items,
    }
    annotations = []
    for name in ("World", "Zone"):
        row = next(row for row in items if row["channel"] == name)
        annotations.append(
            {
                "channel": name.lower(),
                "ordinal": 0,
                "wireId": 12767,
                "factoryRva": row["factory_rva"],
                "direction": "c2S",
                "analysisName": name,
                "nameOrigin": "analysis",
                "wireStatus": "confirmed",
                "semanticStatus": "partial",
                "layout": "u32 Field32",
                "fields": [
                    {
                        "name": "Field32",
                        "wireType": "u32",
                        "meaningStatus": "unknown",
                        "meaning": "Unknown",
                        "objectOffset": 32,
                    }
                ],
                "implementation": {
                    "codecImplemented": True,
                    "handling": "parsedOnly",
                    "scope": "No business effect",
                    "localPolicies": [],
                },
                "clientValidation": {"status": "pending", "scope": "Not visually validated"},
                "evidence": {
                    "documents": ["docs/protocols/rmi-catalog.md"],
                    "sourceFiles": [],
                    "addresses": ["0x140001000"],
                },
            }
        )
    catalog = {
        "schemaVersion": 1,
        "module": "game.bin",
        "version": "18.0.1.58",
        "gameSha256": GAME_HASH,
        "imageBase": "0x140000000",
        "registryCounts": COUNTS,
        "registryMapSha256": "a" * 64,
        "registryMapPath": "work/exports/map.json",
        "annotations": annotations,
    }
    rows = join_rows(raw, catalog, "a" * 64)
    marked = [row for row in rows if row["annotation_status"] == "marked"]
    require(len(rows) == 1140 and len(marked) == 2, "Unannotated rows were lost.")
    require({row["analysis_name"] for row in marked} == {"World", "Zone"}, "Channels merged.")
    require(all(row["semantic_status"] == "partial" for row in marked), "Status was upgraded.")
    for mutation in ("factory", "duplicate", "sample", "unknown_name"):
        changed = json.loads(json.dumps(catalog))
        if mutation == "factory":
            changed["annotations"][0]["factoryRva"] = "0x9999"
        elif mutation == "duplicate":
            changed["annotations"].append(changed["annotations"][0])
        elif mutation == "sample":
            changed["gameSha256"] = "b" * 64
        else:
            changed["annotations"][0]["fields"][0]["name"] = "InventedMeaning"
        try:
            join_rows(raw, changed, "a" * 64)
        except ValueError:
            continue
        raise AssertionError(f"Invalid catalog accepted: {mutation}")
    print("RMI annotation self-test: PASS (join, channel identity, status, rejection guards)")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--map", default="work/exports/18.0.1.58_21b311448cd9/rmi-function-map.json"
    )
    parser.add_argument("--catalog", default="docs/protocols/rmi-semantics.18.0.1.58.json")
    parser.add_argument("--output", help="New marked CSV under work/exports/; never overwrites")
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args()
    if args.self_test:
        self_test()
        return
    if args.output is None:
        parser.error("--output is required unless --self-test is supplied")
    map_path = safe_path(args.map, "work")
    output = safe_path(args.output, "work/exports")
    require(output.suffix.lower() == ".csv", "Output must be a new CSV.")
    manifest_path = output.with_suffix(".manifest.json")
    require(
        not output.exists() and not manifest_path.exists(),
        "Output already exists; choose a new name.",
    )
    catalog_path = (ROOT / args.catalog).resolve()
    require(catalog_path.is_relative_to(ROOT), "Catalog must remain inside the workspace.")
    raw_bytes, catalog_bytes = map_path.read_bytes(), catalog_path.read_bytes()
    map_hash = hashlib.sha256(raw_bytes).hexdigest()
    raw, catalog = json.loads(raw_bytes), json.loads(catalog_bytes)
    require(
        (ROOT / catalog["registryMapPath"]).resolve() == map_path,
        "Catalog source-map path differs.",
    )
    rows = join_rows(raw, catalog, map_hash)
    for annotation in catalog["annotations"]:
        evidence = annotation["evidence"]
        for value in evidence["documents"] + evidence["sourceFiles"]:
            path = (ROOT / value).resolve()
            require(
                path.is_relative_to(ROOT) and path.is_file(), "Referenced evidence file is missing."
            )
    buffer = io.StringIO(newline="")
    writer = csv.DictWriter(buffer, fieldnames=list(rows[0]))
    writer.writeheader()
    writer.writerows(rows)
    csv_bytes = buffer.getvalue().encode("utf-8-sig")
    marked = sum(row["annotation_status"] == "marked" for row in rows)
    manifest = {
        "schemaVersion": 1,
        "version": catalog["version"],
        "gameSha256": GAME_HASH,
        "registryMapPath": map_path.relative_to(ROOT).as_posix(),
        "registryMapSha256": map_hash,
        "catalogPath": catalog_path.relative_to(ROOT).as_posix(),
        "catalogSha256": hashlib.sha256(catalog_bytes).hexdigest(),
        "outputPath": output.relative_to(ROOT).as_posix(),
        "outputSha256": hashlib.sha256(csv_bytes).hexdigest(),
        "rows": len(rows),
        "marked": marked,
        "unmarked": len(rows) - marked,
        "channelCounts": COUNTS,
        "markedChannelCounts": dict(
            Counter(row["channel"] for row in rows if row["annotation_status"] == "marked")
        ),
        "note": "Marked means independently annotated, not fully understood or implemented.",
    }
    output.parent.mkdir(parents=True, exist_ok=True)
    # Re-resolve after parent creation so a redirected parent cannot escape work/exports.
    require(
        output.resolve() == output and manifest_path.resolve() == manifest_path,
        "Output parent was redirected.",
    )
    with output.open("xb") as stream:
        stream.write(csv_bytes)
    with manifest_path.open("x", encoding="utf-8", newline="\n") as stream:
        stream.write(json.dumps(manifest, ensure_ascii=False, indent=2) + "\n")
    print(f"RMI rows={len(rows)} marked={marked} unmarked={len(rows) - marked}")
    print(f"CSV: {output.relative_to(ROOT).as_posix()}")
    print(f"Manifest: {manifest_path.relative_to(ROOT).as_posix()}")


if __name__ == "__main__":
    main()
