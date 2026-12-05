#!/usr/bin/env python3
"""Rebuild packageindex binary from FileListPC.txt by parsing the actual container structure.

The Steam client stores resources in FileListPC.txt with:
  name,dir,container_id,offset,size,checksum,stamp,00000000

Where container_id is an 8-digit hex ID that maps to nfs/{high_nibble}/{container_id}.
This script reconstructs the packageindex that the server bootstrap process expects.
"""

import argparse
import hashlib
import struct
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "src" / "tools"))
from nfs_tables import name_hash  # noqa: E402


def parse_filelist(path: Path) -> dict[int, tuple[int, int, int, int]]:
    """Parse FileListPC.txt and build resource_hash -> (offset, size, checksum, stamp) map."""
    lines = path.read_text(encoding="utf-8").strip().split("\n")
    count = int(lines[0])
    if len(lines) != count + 1:
        raise ValueError(f"FileListPC.txt header mismatch: declared {count}, got {len(lines) - 1}")

    entries = {}
    nfs_base = path.parent / "nfs"
    file_errors = []

    for line_no, line in enumerate(lines[1:], start=2):
        parts = line.split(",")
        if len(parts) != 8:
            file_errors.append(f"Line {line_no}: expected 8 fields, got {len(parts)}")
            continue

        name, subdir, container_id_hex, offset_str, size_str, checksum_hex, stamp_hex, _ = parts

        try:
            container_id = int(container_id_hex, 16)
            offset = int(offset_str)
            size = int(size_str)
            checksum = int(checksum_hex, 16)
            stamp = int(stamp_hex, 16)
        except ValueError as e:
            file_errors.append(f"Line {line_no}: parse error: {e}")
            continue

        # container_id is an 8-digit hex; use high nibble (bits 28-31) to pick subdirectory
        container_subdir = (container_id >> 28) & 0xF
        container_path = nfs_base / f"{container_subdir:x}" / f"{container_id:08x}"

        if not container_path.is_file():
            file_errors.append(
                f"Line {line_no} ({name}): container missing: "
                f"nfs/{container_subdir:x}/{container_id:08x}"
            )
            continue

        file_size = container_path.stat().st_size
        if offset + size > file_size:
            file_errors.append(
                f"Line {line_no} ({name}): resource OOB: "
                f"offset {offset} + size {size} > file {file_size}"
            )
            continue

        # Compute resource hash: name_hash(name.lower() + dir.lower())
        resource_hash = name_hash(name.lower() + subdir.lower())

        if resource_hash in entries:
            file_errors.append(
                f"Line {line_no} ({name}): duplicate resource hash {resource_hash:016x}"
            )
            continue

        entries[resource_hash] = (offset, size, checksum, stamp)

        if line_no % 20000 == 0:
            print(f"  parsed {line_no - 1} entries...", file=sys.stderr)

    if file_errors:
        print(f"Errors during parsing (first 10):", file=sys.stderr)
        for err in file_errors[:10]:
            print(f"  {err}", file=sys.stderr)
        if len(file_errors) > 10:
            print(f"  ... and {len(file_errors) - 10} more errors", file=sys.stderr)
        raise ValueError(f"Parse failed: {len(file_errors)} errors in FileListPC.txt")

    return entries


def build_packageindex(entries: dict[int, tuple[int, int, int, int]]) -> bytes:
    """Build binary packageindex from parsed entries."""
    output = struct.pack("<I", 0x20190503)  # magic

    for resource_hash in sorted(entries.keys()):
        offset, size, checksum, stamp = entries[resource_hash]
        # XOR encoding: offset and size are encoded with (hash & 0xFFFFFFFF)
        xor_key = resource_hash & 0xFFFFFFFF
        encoded_offset = offset ^ xor_key
        encoded_size = size ^ xor_key

        output += struct.pack(
            "<QIIII",
            resource_hash,
            encoded_offset,
            encoded_size,
            checksum,
            stamp,
        )

    return output


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--install",
        type=Path,
        required=True,
        help="Client installation directory containing FileListPC.txt and nfs/",
    )
    parser.add_argument(
        "--output", type=Path, help="Output packageindex path (default: install/packageindex)"
    )
    args = parser.parse_args()

    install = args.install.resolve()
    output = args.output or (install / "packageindex")
    filelist = install / "FileListPC.txt"

    if not filelist.is_file():
        print(f"error: FileListPC.txt not found in {install}", file=sys.stderr)
        sys.exit(1)

    if not (install / "nfs").is_dir():
        print(f"error: nfs/ directory not found in {install}", file=sys.stderr)
        sys.exit(1)

    if output.exists():
        print(f"error: output already exists: {output}", file=sys.stderr)
        sys.exit(1)

    print(f"parsing {filelist}...", file=sys.stderr)
    entries = parse_filelist(filelist)
    print(f"✓ parsed {len(entries)} entries", file=sys.stderr)

    print(f"building packageindex...", file=sys.stderr)
    index_bytes = build_packageindex(entries)
    print(f"✓ built {len(index_bytes)} bytes", file=sys.stderr)

    output.write_bytes(index_bytes)
    index_hash = hashlib.sha256(index_bytes).hexdigest()
    print(f"✓ wrote {output}", file=sys.stderr)
    print(f"packageindex SHA256: {index_hash}")


if __name__ == "__main__":
    main()
