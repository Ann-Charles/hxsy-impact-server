#!/usr/bin/env python3
"""Rebuild packageindex from FileListPC.txt when packageindex is missing.

Reads the client's FileListPC.txt and reconstructs the binary packageindex
by computing resource hashes and reading actual file containers.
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
    """Parse FileListPC.txt and return { resource_hash: (offset, size, checksum, stamp) }"""
    lines = path.read_text(encoding="utf-8").strip().split("\n")
    count = int(lines[0])
    if len(lines) != count + 1:
        raise ValueError(f"FileListPC.txt header mismatch: declared {count}, got {len(lines) - 1}")
    
    entries = {}
    nfs_base = path.parent / "nfs"
    
    for line_no, line in enumerate(lines[1:], start=2):
        parts = line.split(",")
        if len(parts) != 8:
            raise ValueError(f"Line {line_no}: expected 8 fields, got {len(parts)}")
        
        name, subdir, hash_id_hex, offset_str, size_str, checksum_hex, stamp_hex, _ = parts
        
        try:
            hash_id = int(hash_id_hex, 16)
            offset = int(offset_str)
            size = int(size_str)
            checksum = int(checksum_hex, 16)
            stamp = int(stamp_hex, 16)
        except ValueError as e:
            raise ValueError(f"Line {line_no}: parse error: {e}") from e
        
        # Validate offset/size match actual file
        container_subdir = hash_id_hex[0]
        container_name = hash_id_hex
        container_path = nfs_base / container_subdir / container_name
        
        if not container_path.is_file():
            raise ValueError(
                f"Line {line_no} ({name}): container missing: "
                f"{container_path.relative_to(path.parent)}"
            )
        
        file_size = container_path.stat().st_size
        if offset + size > file_size:
            raise ValueError(
                f"Line {line_no} ({name}): resource OOB in {container_path.name}: "
                f"offset {offset} + size {size} > file {file_size}"
            )
        
        # Compute resource hash: name_hash(name.lower() + subdir.lower())
        resource_hash = name_hash(name.lower() + subdir.lower())
        
        if resource_hash in entries:
            raise ValueError(
                f"Line {line_no} ({name}): duplicate resource hash {resource_hash:016x}"
            )
        
        entries[resource_hash] = (offset, size, checksum, stamp)
        if line_no % 10000 == 0:
            print(f"  parsed {line_no - 1} entries...", file=sys.stderr)
    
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
    parser.add_argument("--install", type=Path, required=True, help="Client installation directory")
    parser.add_argument("--output", type=Path, help="Output packageindex path (default: install/packageindex)")
    args = parser.parse_args()
    
    install = args.install.resolve()
    output = args.output or (install / "packageindex")
    filelist = install / "FileListPC.txt"
    
    if not filelist.is_file():
        print(f"error: FileListPC.txt not found in {install}", file=sys.stderr)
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
    print(f"packageindex SHA256: {index_hash}", file=sys.stderr)


if __name__ == "__main__":
    main()
