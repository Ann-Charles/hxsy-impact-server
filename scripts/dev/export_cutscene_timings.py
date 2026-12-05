"""Archive current cutscene bytes referenced by canonical scene scripts."""
import argparse
import base64
import hashlib
import json
import re
import sqlite3
import struct
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "src" / "tools"))
from nfs_tables import read_index, read_table, resource_location

MOVIE = re.compile(r"Event_Play(?:Event)?CutScene\s+([A-Za-z0-9_]+)(?:\s+[^:\r\n,]*)?")
SECTION = re.compile(r"^\[([^\]]+)\],?\s*$")


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def collect(rows, references):
    for scene_key, event, table, table_sha, raw in rows:
        for match in MOVIE.finditer(raw or ""):
            stem = match[1]
            group = references.setdefault(stem.lower(), {"stem": stem, "sources": []})
            source = {"SceneKey": scene_key, "EventKey": event, "SourceTable": table,
                      "SourceTableSha256": table_sha, "RawMacro": match[0].rstrip()}
            if source not in group["sources"]:
                group["sources"].append(source)


def file_events(root, source):
    path = (root / source["file"]).resolve(strict=True)
    if not path.is_relative_to(root):
        raise ValueError("Scene file escapes its reference export")
    payload = path.read_bytes()
    if hashlib.sha256(payload).hexdigest() != source["sha256"]:
        raise ValueError(f"Scene bytes differ: {source['name']}")
    declared = source["encoding"]
    encodings = ("utf-8-sig", "cp950", "latin-1") if declared == "latin-1" else ("cp950" if declared == "big5" else declared,)
    for codec in encodings:
        try:
            text = payload.decode(codec)
            break
        except UnicodeDecodeError:
            if codec == encodings[-1]:
                raise
    section = None
    for raw in text.lstrip("\ufeff").split("\n"):
        raw = raw.rstrip("\r")
        header = SECTION.match(raw)
        if header:
            section = header[1]
        elif section == "event" and raw.strip():
            yield source["scene_key"], raw.split(",", 1)[0], source["name"], source["sha256"], raw


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    source = parser.add_mutually_exclusive_group(required=True)
    source.add_argument("--database", type=Path)
    source.add_argument("--reference-export", type=Path)
    parser.add_argument("--install", type=Path, required=True)
    parser.add_argument("--scene", action="append", required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    output = args.output.resolve()
    if not output.is_relative_to(ROOT / "work" / "exports") or output.exists():
        raise ValueError("Use a fresh output file under work/exports.")
    references = {}
    if args.reference_export:
        reference = args.reference_export.resolve(strict=True)
        summary = json.loads((reference / "summary.json").read_text(encoding="utf-8"))
        game, index_sha = summary["game_sha256"], summary["packageindex_sha256"]
        sources = {entry["scene_key"]: entry for entry in summary["sources"] if entry["kind"] == "scene"}
        for scene in args.scene:
            collect(file_events(reference, sources[scene.removesuffix(".ini")]), references)
    else:
        with sqlite3.connect(args.database.resolve().as_uri() + "?mode=ro", uri=True) as db:
            game, index_sha = db.execute("SELECT game_sha256,packageindex_sha256 FROM dataset").fetchone()
            for scene in args.scene:
                rows = db.execute("""SELECT e.resource_scene_key,e.client_key,s.table_name,s.table_sha256,e.raw_text
                    FROM scene_event e JOIN source_tables s ON s.id=e.source_id
                    WHERE e.resource_scene_key=? ORDER BY e.source_row""", (scene.removesuffix(".ini"),))
                collect(rows, references)
    if not references:
        raise ValueError("The selected canonical scenes reference no cutscene resources.")
    install = args.install.resolve()
    if digest(install / "game.bin") != game or digest(install / "packageindex") != index_sha:
        raise ValueError("Current installation differs from canonical dataset hashes.")
    index = read_index(install / "packageindex")
    rows, containers = [], {}
    for group in (references[key] for key in sorted(references)):
        stem = group["stem"]
        try:
            key, relative, offset, size, checksum, stamp = resource_location(stem + ".txt", "cutscene", index)
        except KeyError:
            continue
        if not 0 < size <= 16 * 1024 * 1024:
            raise ValueError(f"Unqualified cutscene original size: {stem}/{size}")
        container = install / relative
        containers.setdefault(str(container), None)
        if containers[str(container)] is None:
            containers[str(container)] = digest(container)
        with container.open("rb") as stream:
            stream.seek(offset)
            header = stream.read(16)
            if len(header) != 16:
                raise ValueError(f"Truncated original container header: {stem}")
            compressed_length = struct.unpack_from("<I", header, 12)[0] ^ (key & 0xFFFFFFFF)
            if not 0 < compressed_length <= 16 * 1024 * 1024:
                raise ValueError(f"Unqualified compressed resource size: {stem}/{compressed_length}")
            payload, compressed = read_table(header + stream.read(compressed_length), 0, key, size)
        rows.append({"Stem": stem, "ResourceHash": f"{key:016x}", "Sha256": hashlib.sha256(payload).hexdigest(),
                     "ContainerPath": str(container), "ContainerSha256": containers[str(container)],
                     "ContainerOffset": offset, "CompressedSize": compressed,
                     "UncompressedSize": size, "IndexChecksumRaw": f"{checksum:08x}", "IndexStampRaw": f"{stamp:08x}",
                     "References": group["sources"], "Payload": base64.b64encode(payload).decode("ascii")})
    if digest(install / "game.bin") != game or digest(install / "packageindex") != index_sha:
        raise ValueError("Current sample changed during extraction.")
    output.parent.mkdir(parents=True, exist_ok=True)
    with output.open("x", encoding="utf-8") as stream:
        json.dump({"GameSha256": game, "PackageIndexSha256": index_sha, "Installation": str(install), "Resources": rows}, stream)
    print(json.dumps({"resources": len(rows), "sourceReferences": sum(len(row["References"]) for row in rows),
                      "stems": [row["Stem"] for row in rows], "manifest": str(output)}))


if __name__ == "__main__":
    main()
