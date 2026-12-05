"""Reassemble a captured Impact TCP stream and apply a supplied local RC4 candidate.

This tool is offline. Plaintext and key-search metadata stay under ignored work/;
console output contains packet counts and message IDs, never payloads or keys.
"""

import argparse
import csv
import hashlib
import io
import ipaddress
import json
import shutil
import struct
import subprocess
import tempfile
import unittest
from collections import Counter
from dataclasses import dataclass
from datetime import UTC, datetime
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
WORK_ROOT = ROOT / "work"
CAPTURE_ROOT = WORK_ROOT / "captures"
TSHARK = Path("C:/Program Files/Wireshark/tshark.exe")
FIELDS = (
    "frame.number",
    "tcp.stream",
    "ip.src",
    "ip.dst",
    "tcp.srcport",
    "tcp.dstport",
    "tcp.seq",
    "tcp.payload",
)
HANDSHAKE_FIELDS = FIELDS + ("tcp.flags.syn", "tcp.flags.ack", "tcp.flags.reset")
MAX_STREAM_BYTES = 512 * 1024 * 1024


class CaptureError(ValueError):
    """A metadata-only error safe to display without captured payloads."""


@dataclass(frozen=True)
class Segment:
    frame: int
    offset: int
    payload: bytes
    keep_alive: bool = False


@dataclass(frozen=True)
class Span:
    start: int
    end: int
    frame: int


class Rc4:
    def __init__(self, key: bytes):
        if not key:
            raise CaptureError("RC4 requires a nonempty supplied key.")
        self.state = list(range(256))
        position = 0
        for index in range(256):
            position = (position + self.state[index] + key[index % len(key)]) & 255
            self.state[index], self.state[position] = self.state[position], self.state[index]
        self.i = 0
        self.j = 0

    def transform(self, data: bytes) -> bytes:
        result = bytearray(len(data))
        for index, value in enumerate(data):
            self.i = (self.i + 1) & 255
            self.j = (self.j + self.state[self.i]) & 255
            self.state[self.i], self.state[self.j] = self.state[self.j], self.state[self.i]
            output = self.state[(self.state[self.i] + self.state[self.j]) & 255]
            result[index] = value ^ output
        return bytes(result)


def sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as source:
        for block in iter(lambda: source.read(1024 * 1024), b""):
            digest.update(block)
    return digest.hexdigest()


def read_json(path: Path) -> dict:
    try:
        result = json.loads(path.read_text(encoding="utf-8-sig"))
    except (OSError, UnicodeError, json.JSONDecodeError) as error:
        raise CaptureError(f"Cannot read JSON metadata file {path.name}.") from error
    if not isinstance(result, dict):
        raise CaptureError(f"Expected an object in metadata file {path.name}.")
    return result


def local_path(path: Path, root: Path, *, directory: bool = False) -> Path:
    path = path.resolve(strict=True)
    resolved_root = root.resolve(strict=True)
    if not resolved_root.is_relative_to(ROOT) or not path.is_relative_to(resolved_root):
        raise CaptureError(
            "Input paths must remain inside the designated workspace work directory."
        )
    if directory != path.is_dir() or (not directory and not path.is_file()):
        raise CaptureError("Input path has the wrong file or directory type.")
    return path


def atomic_write(path: Path, data: bytes) -> None:
    if path.is_symlink() or path.is_junction():
        raise CaptureError("Output files cannot be links.")
    temporary = None
    try:
        with tempfile.NamedTemporaryFile(
            dir=path.parent, prefix=f".{path.name}.", delete=False
        ) as out:
            temporary = Path(out.name)
            out.write(data)
        temporary.replace(path)
    finally:
        if temporary is not None:
            temporary.unlink(missing_ok=True)


def write_json(path: Path, value: dict) -> None:
    atomic_write(path, (json.dumps(value, ensure_ascii=False, indent=2) + "\n").encode("utf-8"))


def extract_rows(tshark: Path, capture: Path, display_filter: str, fields=FIELDS) -> list[dict]:
    command = [
        str(tshark),
        "-n",
        "-o",
        "tcp.relative_sequence_numbers:FALSE",
        "-r",
        str(capture),
        "-Y",
        display_filter,
        "-T",
        "fields",
        "-E",
        "header=y",
        "-E",
        "separator=/t",
        "-E",
        "occurrence=f",
    ]
    for field in fields:
        command.extend(("-e", field))
    try:
        result = subprocess.run(
            command, check=True, capture_output=True, text=True, encoding="utf-8"
        )
    except (OSError, subprocess.CalledProcessError) as error:
        raise CaptureError("Local tshark could not extract the requested stream.") from error
    return list(csv.DictReader(io.StringIO(result.stdout), delimiter="\t"))


def endpoint(row: dict, source: bool) -> tuple[str, int]:
    address_key, port_key = ("ip.src", "tcp.srcport") if source else ("ip.dst", "tcp.dstport")
    try:
        address = ipaddress.ip_address(row[address_key])
        port = int(row[port_key])
        if address.version != 4 or not 1 <= port <= 65535:
            raise ValueError
    except (KeyError, ValueError, TypeError) as error:
        raise CaptureError("Expected IPv4 TCP endpoints in the captured stream.") from error
    return str(address), port


def integer(row: dict, field: str) -> int:
    try:
        return int(row[field])
    except (KeyError, ValueError, TypeError) as error:
        raise CaptureError(f"Invalid TCP metadata field {field}.") from error


def boolean(row: dict, field: str) -> bool:
    value = str(row.get(field, "")).lower()
    if value in ("true", "1"):
        return True
    if value in ("false", "0"):
        return False
    raise CaptureError(f"Invalid TCP flag field {field}.")


def initial_handshake(
    summary: dict, stream: int, tshark: Path, capture: Path
) -> tuple[tuple[str, int], tuple[str, int], dict[str, int], list[int]]:
    matches = [item for item in summary.get("streams", []) if item.get("tcp_stream") == stream]
    if len(matches) != 1:
        raise CaptureError("The selected stream is not uniquely recorded in tcp-summary.json.")
    record = matches[0]
    frames = record.get("handshake_frame_numbers")
    if (
        record.get("coverage") != "new_connection_complete_handshake"
        or not isinstance(frames, list)
        or len(frames) != 3
        or any(type(frame) is not int or frame < 1 for frame in frames)
        or not frames[0] < frames[1] < frames[2]
    ):
        raise CaptureError("The capture lacks a complete initial TCP handshake for this stream.")
    selected = " || ".join(f"frame.number == {frame}" for frame in frames)
    rows = extract_rows(
        tshark, capture, f"tcp.stream == {stream} && ({selected})", HANDSHAKE_FIELDS
    )
    by_frame = {integer(row, "frame.number"): row for row in rows}
    if len(rows) != 3 or set(by_frame) != set(frames):
        raise CaptureError("Recorded handshake frames are missing from the selected PCAP stream.")
    syn, syn_ack, acknowledgement = (by_frame[frame] for frame in frames)
    client, server = endpoint(syn, True), endpoint(syn, False)
    if (
        not boolean(syn, "tcp.flags.syn")
        or boolean(syn, "tcp.flags.ack")
        or not boolean(syn_ack, "tcp.flags.syn")
        or not boolean(syn_ack, "tcp.flags.ack")
        or boolean(acknowledgement, "tcp.flags.syn")
        or not boolean(acknowledgement, "tcp.flags.ack")
        or any(boolean(row, "tcp.flags.reset") for row in rows)
        or (endpoint(syn_ack, True), endpoint(syn_ack, False)) != (server, client)
        or (endpoint(acknowledgement, True), endpoint(acknowledgement, False)) != (client, server)
    ):
        raise CaptureError("Recorded frames do not form the expected SYN, SYN/ACK, ACK directions.")
    sequences = {"c2s": integer(syn, "tcp.seq"), "s2c": integer(syn_ack, "tcp.seq")}
    if any(not 0 <= sequence <= 0xFFFFFFFF for sequence in sequences.values()):
        raise CaptureError("Initial TCP sequence number is out of range.")
    return client, server, sequences, frames


def payload_filter(stream: int) -> str:
    return f"tcp.stream == {stream} && tcp.len > 0 && not tcp.analysis.keep_alive"


def reassemble(segments: list[Segment]) -> tuple[bytes, list[Span], dict]:
    selected = sorted(
        (segment for segment in segments if not segment.keep_alive and segment.payload),
        key=lambda segment: (segment.offset, segment.frame),
    )
    if not selected:
        raise CaptureError("The selected direction contains no non-keepalive payload.")
    data = bytearray()
    spans = []
    duplicates = 0
    for segment in selected:
        start = segment.offset
        end = start + len(segment.payload)
        if start < 0 or end > MAX_STREAM_BYTES:
            raise CaptureError("TCP sequence range exceeds the supported stream size.")
        if start > len(data):
            raise CaptureError(
                f"TCP payload gap at offset {len(data)} before frame {segment.frame}."
            )
        overlap = min(len(segment.payload), len(data) - start)
        if data[start : start + overlap] != segment.payload[:overlap]:
            raise CaptureError(f"Conflicting TCP overlap at frame {segment.frame}.")
        duplicates += overlap
        if end > len(data):
            previous = len(data)
            data.extend(segment.payload[overlap:])
            spans.append(Span(previous, end, segment.frame))
    return (
        bytes(data),
        spans,
        {
            "tcp_payload_frames": len(selected),
            "bytes": len(data),
            "duplicate_bytes_removed": duplicates,
            "first_payload_frame": min(segment.frame for segment in selected),
            "last_payload_frame": max(segment.frame for segment in selected),
            "sha256": hashlib.sha256(data).hexdigest(),
        },
    )


def rsa_prefixes(c2s: bytes, s2c: bytes) -> dict:
    if len(s2c) < 8:
        raise CaptureError("The server RSA hello header is incomplete.")
    modulus_length, exponent_length = struct.unpack_from("<II", s2c)
    if not 64 <= modulus_length <= 1024 or not 1 <= exponent_length <= 8:
        raise CaptureError("The stream does not start with supported RSA modulus/exponent lengths.")
    hello_length = 8 + modulus_length + exponent_length
    if len(s2c) < hello_length or len(c2s) < modulus_length:
        raise CaptureError(
            "The initial RSA public key or client encrypted-key block is incomplete."
        )
    if not any(s2c[8 : 8 + modulus_length]) or not any(s2c[8 + modulus_length : hello_length]):
        raise CaptureError("The RSA public key prefix is invalid.")
    return {
        "modulus_bytes": modulus_length,
        "exponent_bytes": exponent_length,
        "s2c_rsa_hello_bytes": hello_length,
        "c2s_rsa_ciphertext_bytes": modulus_length,
    }


def supplied_key(path: Path, stream: int, capture_hash: str) -> tuple[bytes, dict]:
    path = local_path(path, WORK_ROOT)
    record = read_json(path)
    candidates = record.get("candidates")
    if record.get("schemaVersion") != 1 or not isinstance(candidates, list) or len(candidates) != 1:
        raise CaptureError(
            "Key search must return exactly one candidate; missing or ambiguous keys stop."
        )
    candidate = candidates[0]
    try:
        encoded = candidate["keyHex"]
        if not isinstance(encoded, str) or len(encoded) != 10:
            raise ValueError
        key = bytes.fromhex(encoded)
        if len(key) != 5:
            raise ValueError
    except (KeyError, ValueError, TypeError) as error:
        raise CaptureError("The supplied candidate must contain exactly five key bytes.") from error
    metadata = record.get("metadata", {})
    if not isinstance(metadata, dict):
        raise CaptureError("Optional key-search metadata must be an object.")
    for bindings in (record, metadata):
        for field in ("stream", "validatedTcpStream"):
            if field in bindings and bindings[field] != stream:
                raise CaptureError("Key-search stream binding does not match the selected stream.")
        if "captureSha256" in bindings:
            binding = bindings["captureSha256"]
            if not isinstance(binding, str) or binding.lower() != capture_hash:
                raise CaptureError("Key-search PCAP binding does not match the selected capture.")
    return key, {
        "source_file": str(path.relative_to(ROOT)),
        "source_file_sha256": sha256(path),
        "candidate_count": 1,
        "search_skip_keystream_bytes": record.get("skipKeystreamBytes"),
        "external_validation_present": isinstance(record.get("validation"), dict),
        "validation_status": "supplied candidate applied; protocol validation is external",
    }


def decode_packets(
    data: bytes, start: int, key: bytes, direction: str, spans: list[Span]
) -> list[dict]:
    cipher = Rc4(key)
    packets = []
    offset = start
    while offset < len(data):
        if len(data) - offset < 2:
            raise CaptureError(f"Incomplete frame length in {direction} at offset {offset}.")
        length = struct.unpack_from("<H", data, offset)[0]
        if length < 2:
            raise CaptureError(f"Frame payload in {direction} is too short for a message ID.")
        end = offset + 2 + length
        if end > len(data):
            raise CaptureError(f"Incomplete application frame in {direction} at offset {offset}.")
        plaintext = cipher.transform(data[offset + 2 : end])
        contributing_frames = [
            span.frame for span in spans if span.start < end and span.end > offset
        ]
        packets.append(
            {
                "direction": direction,
                "direction_index": len(packets) + 1,
                "message_id": struct.unpack_from("<H", plaintext)[0],
                "length": length,
                "stream_offset": offset,
                "captured_completion_frame": max(contributing_frames, default=0),
                "plaintext_hex": plaintext.hex(),
            }
        )
        offset = end
    return packets


def process_capture(directory: Path, stream: int, tshark: Path, key_file: Path | None) -> dict:
    directory = local_path(directory, CAPTURE_ROOT, directory=True)
    capture_files = [
        path for path in directory.iterdir() if path.suffix.lower() in (".pcapng", ".pcap")
    ]
    if len(capture_files) != 1:
        raise CaptureError("The capture directory must contain exactly one PCAP/PCAPNG file.")
    capture = local_path(capture_files[0], directory)
    capture_hash = sha256(capture)
    capture_manifest = read_json(local_path(directory / "manifest.json", directory))
    sample_hash = capture_manifest.get("clientSha256")
    if not isinstance(sample_hash, str) or len(sample_hash) != 64:
        raise CaptureError("Capture manifest must identify the client's SHA-256 sample.")
    try:
        bytes.fromhex(sample_hash)
    except ValueError as error:
        raise CaptureError("Capture manifest sample SHA-256 is invalid.") from error
    expected_hash = capture_manifest.get("packetFileSha256")
    if expected_hash is not None and expected_hash.lower() != capture_hash:
        raise CaptureError(
            "PCAP SHA-256 differs from the capture manifest; refusing stale evidence."
        )
    summary = read_json(local_path(directory / "tcp-summary.json", directory))
    client, server, sequences, handshake_frames = initial_handshake(
        summary, stream, tshark, capture
    )
    rows = extract_rows(tshark, capture, payload_filter(stream))
    segments = {"c2s": [], "s2c": []}
    for row in rows:
        endpoints = endpoint(row, True), endpoint(row, False)
        if endpoints == (client, server):
            direction = "c2s"
        elif endpoints == (server, client):
            direction = "s2c"
        else:
            raise CaptureError("Unexpected endpoint pair in the selected TCP stream.")
        if integer(row, "tcp.stream") != stream:
            raise CaptureError("Unexpected stream number in tshark payload output.")
        sequence = integer(row, "tcp.seq")
        if not 0 <= sequence <= 0xFFFFFFFF:
            raise CaptureError("TCP sequence number is out of range.")
        offset = (sequence - sequences[direction] - 1) & 0xFFFFFFFF
        try:
            payload = bytes.fromhex(row["tcp.payload"].replace(":", ""))
        except (KeyError, ValueError, TypeError) as error:
            raise CaptureError("Invalid tshark TCP payload representation.") from error
        segments[direction].append(Segment(integer(row, "frame.number"), offset, payload))
    assembled = {direction: reassemble(values) for direction, values in segments.items()}
    prefixes = rsa_prefixes(assembled["c2s"][0], assembled["s2c"][0])
    packets = []
    key_metadata = None
    if key_file is not None:
        key, key_metadata = supplied_key(key_file, stream, capture_hash)
        for direction, prefix in (
            ("c2s", prefixes["c2s_rsa_ciphertext_bytes"]),
            ("s2c", prefixes["s2c_rsa_hello_bytes"]),
        ):
            packets.extend(
                decode_packets(
                    assembled[direction][0], prefix, key, direction, assembled[direction][1]
                )
            )
        packets.sort(
            key=lambda packet: (packet["captured_completion_frame"], packet["direction_index"])
        )
        for index, packet in enumerate(packets, 1):
            packet["packet_index"] = index
            packet["tcp_stream"] = stream
    output_directory = directory / "decryption"
    if output_directory.is_symlink() or output_directory.is_junction():
        raise CaptureError("The decryption directory cannot be a link.")
    output_directory.mkdir(exist_ok=True)
    if output_directory.resolve() != output_directory or not output_directory.is_dir():
        raise CaptureError("Decryption output must remain inside the selected capture directory.")
    generated = datetime.now(UTC).isoformat()
    reassembly = {
        "schema_version": 1,
        "generated_utc": generated,
        "tcp_stream": stream,
        "sample_sha256": sample_hash.lower(),
        "capture_file": str(capture.relative_to(ROOT)),
        "capture_sha256": capture_hash,
        "tcp_summary_sha256": sha256(directory / "tcp-summary.json"),
        "client": {"address": client[0], "port": client[1]},
        "server": {"address": server[0], "port": server[1]},
        "handshake_frame_numbers": handshake_frames,
        "directions": {direction: result[2] for direction, result in assembled.items()},
        "rsa_prefixes": prefixes,
        "keep_alive_policy": "tshark tcp.analysis.keep_alive excluded before sequence reassembly",
    }
    for direction, result in assembled.items():
        atomic_write(output_directory / f"stream-{stream}-{direction}.bin", result[0])
    write_json(output_directory / f"stream-{stream}-reassembly.json", reassembly)
    counts = {
        direction: Counter(
            packet["message_id"] for packet in packets if packet["direction"] == direction
        )
        for direction in ("c2s", "s2c")
    }
    if key_file is not None:
        lines = "".join(json.dumps(packet, separators=(",", ":")) + "\n" for packet in packets)
        atomic_write(output_directory / f"stream-{stream}-packets.jsonl", lines.encode("utf-8"))
        for direction in ("c2s", "s2c"):
            plaintext = b"".join(
                bytes.fromhex(packet["plaintext_hex"])
                for packet in sorted(packets, key=lambda packet: packet["direction_index"])
                if packet["direction"] == direction
            )
            atomic_write(output_directory / f"stream-{stream}-{direction}-plaintext.bin", plaintext)
    manifest = {
        **reassembly,
        "mode": "prepare" if key_file is None else "supplied_candidate_decryption",
        "key_search": key_metadata,
        "rc4": {"independent_directions": True, "continuous_payload_state": True, "drop_bytes": 0},
        "packet_counts": {direction: sum(values.values()) for direction, values in counts.items()},
        "message_id_counts": {direction: dict(values) for direction, values in counts.items()},
        "packet_numbering": "ordered by capture completion frame, using retained reassembly spans",
        "plaintext_bin_format": "message IDs and fields concatenated; frame lengths omitted",
        "privacy": "Private plaintext may contain accounts/tokens; retain under ignored work/.",
    }
    write_json(output_directory / f"stream-{stream}-manifest.json", manifest)
    return manifest


class ReassemblyTests(unittest.TestCase):
    def test_tshark_boolean_flag_representations(self):
        for true_value, false_value in (("True", "False"), ("1", "0")):
            self.assertTrue(boolean({"flag": true_value}, "flag"))
            self.assertFalse(boolean({"flag": false_value}, "flag"))
        with self.assertRaises(CaptureError):
            boolean({"flag": ""}, "flag")

    def test_rc4_rfc6229(self):
        cipher = Rc4(bytes.fromhex("0102030405"))
        self.assertEqual(cipher.transform(bytes(16)).hex(), "b2396305f03dc027ccc3524a0a1118a8")
        self.assertEqual(cipher.transform(bytes(16)).hex(), "6982944f18fc82d589c403a47a0d0919")

    def test_continuous_frames_and_independent_directions(self):
        data = bytes.fromhex("0400ba39c9be0300f23d0c")
        key = bytes.fromhex("0102030405")
        for direction in ("c2s", "s2c"):
            packets = decode_packets(data, 0, key, direction, [Span(0, len(data), 12)])
            self.assertEqual([packet["message_id"] for packet in packets], [8, 2])
            self.assertEqual(
                [packet["plaintext_hex"] for packet in packets], ["0800aabb", "0200cc"]
            )
        with self.assertRaises(CaptureError):
            decode_packets(data[:-1], 0, key, "c2s", [])

    def test_out_of_order_duplicates_overlap_and_keepalive(self):
        segments = [Segment(4, 3, b"def"), Segment(2, 0, b"abcd"), Segment(3, 0, b"abcd")]
        segments.append(Segment(5, 5, b"x", keep_alive=True))
        data, _, summary = reassemble(segments)
        self.assertEqual(data, b"abcdef")
        self.assertEqual(summary["duplicate_bytes_removed"], 5)
        self.assertEqual(summary["tcp_payload_frames"], 3)
        self.assertIn("not tcp.analysis.keep_alive", payload_filter(3))

    def test_gap_conflict_and_missing_initial_bytes(self):
        for segments in (
            [Segment(1, 0, b"ab"), Segment(2, 3, b"d")],
            [Segment(1, 0, b"abc"), Segment(2, 2, b"Xd")],
            [Segment(1, 1, b"abc")],
        ):
            with self.assertRaises(CaptureError):
                reassemble(segments)

    def test_rsa_prefix_completeness(self):
        hello = struct.pack("<II", 256, 3) + bytes([1]) * 256 + b"\x01\x00\x01"
        self.assertEqual(rsa_prefixes(bytes(256), hello)["s2c_rsa_hello_bytes"], 267)
        with self.assertRaises(CaptureError):
            rsa_prefixes(bytes(255), hello)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("capture_directory", type=Path, nargs="?")
    parser.add_argument("--stream", type=int)
    parser.add_argument("--key-file", type=Path)
    parser.add_argument("--prepare", action="store_true", help="Reassemble only; never decrypt.")
    parser.add_argument("--tshark", type=Path, default=Path(shutil.which("tshark") or TSHARK))
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args()
    if args.self_test:
        result = unittest.TextTestRunner().run(
            unittest.defaultTestLoader.loadTestsFromTestCase(ReassemblyTests)
        )
        parser.exit(0 if result.wasSuccessful() else 1)
    if args.capture_directory is None or args.stream is None or args.stream < 0:
        parser.error("capture_directory and a nonnegative --stream are required.")
    if args.prepare == (args.key_file is not None):
        parser.error("Choose --prepare or --key-file, exclusively.")
    try:
        manifest = process_capture(args.capture_directory, args.stream, args.tshark, args.key_file)
    except (OSError, CaptureError) as error:
        parser.exit(1, f"Offline stream processing failed: {error}\n")
    if args.prepare:
        counts = {
            direction: data["tcp_payload_frames"]
            for direction, data in manifest["directions"].items()
        }
        print(f"stream={args.stream}; TCP payload frames={counts}")
    else:
        print(
            f"stream={args.stream}; packets={manifest['packet_counts']}; "
            f"IDs={manifest['message_id_counts']}"
        )


if __name__ == "__main__":
    main()
