"""Read crash metadata from a local AMD64 minidump, without dumping memory or strings."""

from __future__ import annotations

import argparse
import hashlib
import json
import struct
from pathlib import Path

WORK = Path(__file__).resolve().parents[2] / "work"


def in_work(value: str) -> Path:
    path = Path(value).resolve()
    if not path.is_relative_to(WORK.resolve()):
        raise ValueError("Dump and output paths must stay inside work/.")
    return path


def read_dump(path: Path) -> dict:
    return parse_dump(path.read_bytes())


def parse_dump(data: bytes) -> dict:

    def take(offset: int, size: int) -> bytes:
        if offset < 0 or size < 0 or offset + size > len(data):
            raise ValueError("Minidump location is outside the file.")
        return data[offset : offset + size]

    def unpack(fmt: str, offset: int) -> tuple:
        return struct.unpack(fmt, take(offset, struct.calcsize(fmt)))

    signature, version, count, directory, _, timestamp, flags = unpack("<IIIIIIQ", 0)
    if signature != 0x504D444D:
        raise ValueError("Not a Windows minidump.")
    if (version & 0xFFFF) != 0xA793:
        raise ValueError("Unsupported minidump version.")
    streams: dict[int, tuple[int, int]] = {}
    for index in range(count):
        kind, size, rva = unpack("<III", directory + index * 12)
        take(rva, size)
        if kind == 0 and size == 0:
            continue
        if kind in streams:
            raise ValueError("Duplicate minidump stream type.")
        streams[kind] = (size, rva)
    if 6 not in streams or 7 not in streams:
        raise ValueError("ExceptionStream and SystemInfoStream are required.")
    system_size, system_rva = streams[7]
    if system_size < 2 or unpack("<H", system_rva)[0] != 9:
        raise ValueError("Only AMD64 minidumps are supported.")
    exception_size, exception_rva = streams[6]
    if exception_size < 168:
        raise ValueError("Truncated ExceptionStream.")
    thread_id = unpack("<I", exception_rva)[0]
    code, exception_flags, _, address, parameter_count, _ = unpack("<IIQQII", exception_rva + 8)
    if parameter_count > 15:
        raise ValueError("Invalid exception parameter count.")
    context_size, context_rva = unpack("<II", exception_rva + 160)
    if context_size < 256:
        raise ValueError("Truncated AMD64 exception context.")
    take(context_rva, context_size)
    context_flags = unpack("<I", context_rva + 48)[0]
    if context_flags & 0x100003 != 0x100003:
        raise ValueError("AMD64 control and integer register context is required.")
    register_names = [
        "rax",
        "rcx",
        "rdx",
        "rbx",
        "rsp",
        "rbp",
        "rsi",
        "rdi",
        "r8",
        "r9",
        "r10",
        "r11",
        "r12",
        "r13",
        "r14",
        "r15",
        "rip",
    ]
    registers = dict(zip(register_names, unpack("<17Q", context_rva + 120), strict=True))
    modules = []
    if 4 in streams:
        module_size, module_rva = streams[4]
        module_count = unpack("<I", module_rva)[0]
        if module_size < 4 + module_count * 108:
            raise ValueError("Truncated ModuleListStream.")
        for index in range(module_count):
            base, size, _, _, name_rva = unpack("<QIIII", module_rva + 4 + index * 108)
            name_size = unpack("<I", name_rva)[0]
            if name_size % 2:
                raise ValueError("Invalid UTF-16 module name.")
            name = take(name_rva + 4, name_size).decode("utf-16-le")
            basename = name.replace("\\", "/").rsplit("/", 1)[-1]
            modules.append({"name": basename, "base": base, "size": size})
    fault_module = next(
        (
            module
            for module in modules
            if module["base"] <= registers["rip"] < module["base"] + module["size"]
        ),
        None,
    )
    game_module = next(
        (module for module in modules if module["name"].lower() in {"game.bin", "game.exe"}),
        None,
    )

    def hex_module(module: dict | None) -> dict | None:
        if module is None:
            return None
        return {"name": module["name"], "base": f"0x{module['base']:X}", "size": module["size"]}

    result = {
        "schemaVersion": 1,
        "dumpSha256": hashlib.sha256(data).hexdigest(),
        "dumpBytes": len(data),
        "timestamp": timestamp,
        "dumpFlags": f"0x{flags:X}",
        "streamTypes": sorted(streams),
        "threadId": thread_id,
        "exceptionCode": f"0x{code:08X}",
        "exceptionFlags": f"0x{exception_flags:X}",
        "exceptionAddress": f"0x{address:X}",
        "contextFlags": f"0x{context_flags:X}",
        "registers": {name: f"0x{value:X}" for name, value in registers.items()},
        "faultModule": hex_module(fault_module),
        "faultModuleRva": None
        if fault_module is None
        else f"0x{registers['rip'] - fault_module['base']:X}",
        "gameModule": hex_module(game_module),
        "gameRva": None
        if game_module is None or fault_module != game_module
        else f"0x{registers['rip'] - game_module['base']:X}",
    }
    if code == 0xC0000005 and parameter_count >= 2:
        operation, target = unpack("<QQ", exception_rva + 40)
        result["accessViolation"] = {
            "operation": {0: "read", 1: "write", 8: "execute"}.get(operation, "unknown"),
            "address": f"0x{target:X}",
        }
    return result


def self_test() -> None:
    data = bytearray(704)
    struct.pack_into("<IIIIIIQ", data, 0, 0x504D444D, 0xA793, 5, 32, 0, 0, 0)
    for index, entry in enumerate([(7, 56, 92), (6, 168, 148), (4, 112, 572)]):
        struct.pack_into("<III", data, 32 + index * 12, *entry)
    # Two unused directory entries are legitimate in MiniDumpWriteDump output.
    struct.pack_into("<H", data, 92, 9)
    struct.pack_into("<I", data, 148, 42)
    struct.pack_into("<IIQQII", data, 156, 0xC0000005, 0, 0, 0x100000123, 2, 0)
    struct.pack_into("<QQ", data, 188, 0, 0x68)
    struct.pack_into("<II", data, 308, 256, 316)
    struct.pack_into("<I", data, 364, 0x100003)
    struct.pack_into("<Q", data, 564, 0x100000123)
    struct.pack_into("<I", data, 572, 1)
    struct.pack_into("<QIIII", data, 576, 0x100000000, 0x1000, 0, 0, 684)
    name = "game.bin".encode("utf-16-le")
    struct.pack_into("<I", data, 684, len(name))
    data[688:704] = name
    result = parse_dump(bytes(data))
    assert result["threadId"] == 42
    assert result["exceptionCode"] == "0xC0000005"
    assert result["gameRva"] == "0x123"
    assert result["registers"]["rax"] == "0x0"
    assert result["accessViolation"] == {"operation": "read", "address": "0x68"}
    try:
        parse_dump(bytes(data[:500]))
    except ValueError:
        pass
    else:
        raise AssertionError("Truncated dump was accepted.")
    struct.pack_into("<H", data, 92, 12)
    try:
        parse_dump(bytes(data))
    except ValueError:
        pass
    else:
        raise AssertionError("Non-AMD64 context was accepted.")
    print("PASS AMD64 exception/context/RVA, unused streams, truncation and architecture guards")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("dump", nargs="?")
    parser.add_argument("--output")
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args()
    if args.self_test:
        self_test()
        return
    if args.dump is None or args.output is None:
        parser.error("dump and --output are required unless --self-test is used.")
    source = in_work(args.dump)
    output = in_work(args.output)
    if source == output:
        parser.error("Output must differ from the source dump.")
    if source.suffix.lower() != ".dmp":
        parser.error("Source must be a .dmp file.")
    result = read_dump(source)
    output.parent.mkdir(parents=True, exist_ok=True)
    output.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(
        json.dumps(
            {
                "exceptionCode": result["exceptionCode"],
                "rip": result["registers"]["rip"],
                "gameRva": result["gameRva"],
                "faultModule": result["faultModule"],
                "accessViolation": result.get("accessViolation"),
                "registers": result["registers"],
            }
        )
    )


if __name__ == "__main__":
    main()
