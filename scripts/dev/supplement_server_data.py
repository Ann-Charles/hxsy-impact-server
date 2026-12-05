"""Inventory the installed NFS package and add identifiable static content to server Data."""

import argparse
import csv
import hashlib
import itertools
import json
import re
import struct
import sys
import zlib
from collections import Counter, defaultdict
from pathlib import Path
from uuid import uuid4

from prepare_server_data import digest, read_json
from snapshot_client_update import ROOT, detect_encoding, name_hash, read_index, read_table


HASH = re.compile(r"[0-9a-fA-F]{16}\Z")
BUCKET = re.compile(r"[0-9a-fA-F]{1,8}\Z")
TABLE = re.compile(rb"\|?V\.[^|,\r\n]{1,12}\|[0-9]+\||V\.[^|,\r\n]{1,12},[0-9]+,")
SCENE = re.compile(rb"(?im)^\[globe_data\],?\s*\r?$")
CONFIG = re.compile(rb"^\[[A-Za-z_][A-Za-z0-9 _.-]{0,63}\][,\r\n \t]")
SCRIPT = re.compile(rb"(?m)^(?:local\s+function|function\s+[A-Za-z_]|--\[\[|#![^\r\n]*\b(?:lua|python)|function\s*\(|var\s+[A-Za-z_]\w*\s*=)")
PATH_MAP_HEADER = b"PathMapVer0001"


def locations(install, index):
    entries = {}
    languages = {}
    sources = [install / "FileListPC.txt", *sorted(install.glob("GameDataTranslateFileList_*.txt"))]
    for path in sources:
        language = path.stem.removeprefix("GameDataTranslateFileList_") if path != sources[0] else None
        with path.open(encoding="utf-8-sig", newline="") as stream:
            next(stream)
            for row in csv.reader(stream):
                if len(row) < 2 or not HASH.fullmatch(row[0]) or not BUCKET.fullmatch(row[1]):
                    continue
                key = int(row[0], 16)
                if key not in index:
                    continue
                group = f"{int(row[1], 16):08x}"
                if key in entries and entries[key] != group:
                    raise ValueError(f"Resource {key:016x} has conflicting container references")
                entries[key] = group
                if language:
                    languages[key] = language
    groups = defaultdict(list)
    for key, group in entries.items():
        groups[group].append(key)
    return groups, languages, set(index) - set(entries)


def candidate_names(index, baseline):
    candidates = {}
    for source in baseline["Sources"]:
        name = source["Name"]
        if source["Kind"] == "data" and name.startswith("T_") and name.endswith("_cn.ini"):
            for lang in ("cn", "de", "en", "es", "fr", "pt", "th"):
                localized = name[:-6] + lang + ".ini"
                candidates[name_hash(localized.lower() + "data/db")] = localized
    scene_names = {Path(source["Name"]).stem for source in baseline["Sources"] if source["Kind"] == "scene"}
    scene_names.update(Path(entry["Name"]).stem for entry in baseline["Collisions"])
    for stem in sorted(scene_names):
        if not re.fullmatch(r"S[0-9]{3,5}", stem, re.IGNORECASE):
            continue
        name = f"{stem.upper()}.pgp"
        key = name_hash(name.lower() + "map/sknodemap")
        if key in index:
            candidates[key] = name
    for identifier in range(1, 100000):
        for width in range(3, 6):
            stem = f"S{identifier:0{width}d}"
            for extension in ("ini", "csm"):
                name = f"{stem}.{extension}"
                key = name_hash(name.lower() + "data/scene")
                if key in index:
                    candidates[key] = name
            if len(stem) >= 6:
                break
    return candidates


def classify(prefix, language, name):
    if prefix.startswith(PATH_MAP_HEADER):
        return "path-map", ".pgp"
    text = prefix.removeprefix(b"\xef\xbb\xbf").lstrip(b"\r\n\t ")
    if language:
        return "translation", ".ini"
    if SCENE.search(text):
        return "scene", ".ini"
    if TABLE.match(text):
        return "table", ".ini"
    if text.startswith(b"[CutScene]<"):
        return "cutscene", ".txt"
    if (name and name.endswith(".csm")) or text.startswith(b"[Version]\r\n//"):
        return "scene-script", ".csm"
    if prefix[:8] in (b"\x06\x00SMP2.0", b"\x06\x00SMP1.0"):
        return "collision", ".smp"
    if prefix.startswith(b"\x1bLua") or b"\0" not in text and SCRIPT.search(text):
        return "script", ".lua" if prefix.startswith(b"\x1bLua") or b"function" in text else ".txt"
    if b"\0" not in text and CONFIG.match(text):
        return "config", ".ini"
    return None


def install_resource(data, relative, payload):
    target = data / relative
    target.parent.mkdir(parents=True, exist_ok=True)
    sha = hashlib.sha256(payload).hexdigest()
    if not target.exists():
        with target.open("xb") as stream:
            stream.write(payload)
    elif digest(target) != sha:
        raise ValueError(f"Data file already has different content: {relative}")
    return sha


def supplement(install, data, report_path):
    manifest_path = data / "manifest.json"
    base = read_json(manifest_path)
    game = digest(install / "game.bin")
    package = digest(install / "packageindex")
    if game != base["GameSha256"] or package != base["PackageIndexSha256"]:
        raise ValueError("The installed game and Data directory have different fingerprints")
    idx = read_index(install / "packageindex")
    groups, languages, unlocated = locations(install, idx)
    known = set(int(entry["ResourceHash"], 16) for entry in itertools.chain(base["Sources"], base["Collisions"], base["Models"]))
    named = candidate_names(idx, base)
    assets = []
    new_sources = []
    unreadable = []
    scanned = 0
    last_marker = 0
    for group, keys in sorted(groups.items()):
        bucket = install / "nfs" / group[0] / group
        if not bucket.is_file():
            unreadable.extend((f"{key:016x}", "missing-container") for key in keys)
            continue
        with bucket.open("rb") as stream:
            size_on_disk = bucket.stat().st_size
            bucket_hash = None
            for key in sorted(keys, key=lambda value: idx[value][0]):
                offset, size, checksum, stamp = idx[key]
                stream.seek(offset)
                header = stream.read(16)
                if len(header) != 16 or struct.unpack_from("<Q", header)[0] != key:
                    unreadable.append((f"{key:016x}", "package-header-mismatch"))
                    continue
                length = struct.unpack_from("<I", header, 12)[0] ^ (key & 0xFFFFFFFF)
                if offset + 16 + length > size_on_disk:
                    unreadable.append((f"{key:016x}", "truncated-resource"))
                    continue
                scanned += 1
                if scanned // 20000 != last_marker:
                    last_marker = scanned // 20000
                    print(f"Scanned {scanned}/{len(idx)} entries", flush=True)
                if key in known:
                    continue
                compressed = stream.read(min(4096, length))
                try:
                    prefix = zlib.decompressobj().decompress(compressed, 4096)
                except zlib.error:
                    unreadable.append((f"{key:016x}", "unsupported-resource-compression"))
                    continue
                identified = classify(prefix, languages.get(key), named.get(key))
                if identified is None:
                    continue
                kind, suffix = identified
                name = named.get(key)
                if name is None or not name.endswith(suffix):
                    name = f"resource_{key:016x}{suffix}"
                location = {"table": "db/extra", "config": "db/extra", "scene": "scene/extra",
                            "scene-script": "scene/extra", "collision": "NodeMap/extra", "cutscene": "cutscene/extra",
                            "path-map": "NodeMap/extra", "script": "script",
                            "translation": "db/translations/" + languages.get(key, "unknown")}[kind]
                stream.seek(offset + 16)
                payload, _ = read_table(header + stream.read(length), 0, key, size)
                relative = f"{location}/{name}"
                sha = install_resource(data, relative, payload)
                asset = {"Name": name, "File": relative, "Kind": kind, "ResourceHash": f"{key:016x}", "Sha256": sha}
                if kind in ("collision", "path-map"):
                    if bucket_hash is None:
                        bucket_hash = digest(bucket)
                    asset.update(Container=f"nfs/{group[0]}/{group}", ContainerSha256=bucket_hash, Offset=offset,
                                 CompressedSize=length, UncompressedSize=size,
                                 IndexChecksumRaw=f"{checksum:08x}", IndexStampRaw=f"{stamp:08x}")
                assets.append(asset)
                if kind in ("table", "config", "scene", "translation"):
                    new_sources.append({**asset, "Kind": "data" if kind in ("table", "translation") else kind,
                                        "Encoding": detect_encoding(payload), "Translation": kind == "translation",
                                        "SceneKey": Path(name).stem if kind == "scene" else None})
    if game != digest(install / "game.bin") or package != digest(install / "packageindex"):
        raise ValueError("The installation changed during extraction")
    if not assets and not base.get("SupplementalAssets"):
        raise ValueError("No supplemental resources found")
    same_name = {source["Name"].lower() for source in base["Sources"]}
    new_sources = [source for source in new_sources if source["Name"].lower() not in same_name]
    existing = {asset["ResourceHash"]: asset for asset in base.get("SupplementalAssets", [])}
    existing.update((asset["ResourceHash"], asset) for asset in assets)
    base["Sources"].extend(new_sources)
    base["SupplementalAssets"] = list(existing.values())
    staged = data / f".manifest-{uuid4().hex}.json"
    staged.write_text(json.dumps(base, ensure_ascii=False), encoding="utf-8")
    staged.replace(manifest_path)
    report = {"IndexEntries": len(idx), "ScannedEntries": scanned, "Unlocated": sorted(f"{key:016x}" for key in unlocated),
              "Unreadable": unreadable, "SupplementalCounts": dict(Counter(asset["Kind"] for asset in existing.values())),
              "RuntimeCatalogSources": len(base["Sources"])}
    with report_path.open("x", encoding="utf-8") as stream:
        json.dump(report, stream, ensure_ascii=False, indent=2)
    print(json.dumps({key: value for key, value in report.items() if key not in ("Unlocated", "Unreadable")}, ensure_ascii=False))
    print(f"Unlocated: {len(unlocated)}. Unreadable: {len(unreadable)}. Report: {report_path}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--install", type=Path, required=True)
    parser.add_argument("--report", type=Path, required=True)
    args = parser.parse_args()
    data = ROOT / "work/runtime/Data"
    report = args.report.resolve()
    if report.exists() or not report.is_relative_to(ROOT / "work/exports"):
        parser.error("Use a new report file under work/exports")
    try:
        supplement(args.install.resolve(strict=True), data, report)
        return 0
    except (OSError, ValueError, KeyError) as error:
        print(f"Server Data supplementation failed: {error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
