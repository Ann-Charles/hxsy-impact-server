"""Select verified Impact .58 mall messages after offline transport decryption.

Generic S54475 fragments are reassembled before selection. Non-mall payloads and
raw fragment wrappers are never copied to the mall-only output. Inputs and all
private output stay inside work/captures; console output contains counts only.
"""

import argparse
import hashlib
import json
import struct
import unittest
from collections import Counter
from datetime import UTC, datetime
from pathlib import Path

from decrypt_game_capture import (
    CAPTURE_ROOT,
    CaptureError,
    atomic_write,
    local_path,
    read_json,
    sha256,
    write_json,
)

SAMPLE = "21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2"
# Verified .58 World transaction/catalog IDs, Zone mall initialization and
# independent ItemMallDressRoom requests / catalog / state replies.
# See docs/protocols/item-mall-transactions.md and
# docs/history/implementation/items/item-mall-gp-lp-open.md.
# Dress room evidence: docs/history/implementation/items/item-mall-dressroom-capture-20261011.md.
# Shared Payback activity evidence: item-mall-activities-capture-20261011.md.
# Alchemy / ConsumeFortuneBagWnd / SkyFortuneBagWnd evidence: same finding.
PROFILE = {
    "c2s": {1844, 54370, 25463, 7200, 43615, 59694, 28319, 63745, 52494, 27414},
    "s2c": {
        362,
        48600,
        59851,
        33356,
        46355,
        46230,
        34943,
        64442,
        33343,
        13481,
        51223,
        56795,
        38570,
        46458,
        56218,
        3391,
        51664,
    },
}
MAX_PENDING_BYTES = 64 * 1024 * 1024
SHARED_ACTIVITY = {
    "c2s": {33784: {2}},
    "s2c": {47484: set(range(4, 11))},
}
METEOR_SELECTORS = {17886: (8, 28), 51252: (12, 16)}
SECTION_IDS = {
    "alchemy": {63745, 13481, 51223, 56795},
    "hero_expedition": {27414, 52494, 38570, 46458, 56218, 3391},
    "meteor_garden": {17886, 51252, 51664},
    "dress_room": {59694, 28319, 64442, 33343},
    "limited_offer": {33784, 47484},
}


def meteor_selector(direction: str, message_id: int, payload: bytes):
    """Shared Sky catalog/state messages belong here only for categories 61..63."""
    if direction != "s2c" or message_id not in METEOR_SELECTORS:
        return None
    offset, minimum = METEOR_SELECTORS[message_id]
    if len(payload) < minimum:
        raise CaptureError("Shared Sky message has an incomplete selector header.")
    selector = struct.unpack_from("<H", payload, offset)[0]
    return selector if selector in (61, 62, 63) else None


def mall_activity_type(direction: str, message_id: int, payload: bytes):
    """Keep verified Payback subtypes without copying Radar/GrowthFund noise."""
    allowed = SHARED_ACTIVITY[direction].get(message_id)
    if allowed is None:
        return None
    if len(payload) < 10:
        raise CaptureError("Shared activity message has an incomplete length or type.")
    length, activity_type = struct.unpack_from("<II", payload, 2)
    if length != len(payload) - 6:
        raise CaptureError("Shared activity byte-vector length differs.")
    return activity_type if activity_type in allowed else None


def select_packets(rows, stream: int):
    """Validate decoded ordering and reconstruct bounded, interleaved S54475 groups."""
    selected = []
    pending = {}
    pending_bytes = 0
    counts = {direction: Counter() for direction in PROFILE}
    digests = {direction: hashlib.sha256() for direction in PROFILE}
    frames = {direction: -1 for direction in PROFILE}
    indices = dict.fromkeys(PROFILE, 0)
    fragment_count = 0
    completed_groups = 0
    total = 0
    for row in rows:
        total += 1
        if not isinstance(row, dict):
            raise CaptureError("Decoded packet must be an object.")
        direction = row.get("direction")
        if direction not in PROFILE:
            raise CaptureError("Unknown packet direction.")
        numeric = (
            "packet_index",
            "direction_index",
            "captured_completion_frame",
            "tcp_stream",
            "length",
            "message_id",
        )
        if any(type(row.get(field)) is not int for field in numeric):
            raise CaptureError("Decoded packet metadata must contain integers.")
        try:
            payload = bytes.fromhex(row["plaintext_hex"])
        except (KeyError, TypeError, ValueError):
            raise CaptureError("Invalid decoded packet hex.") from None
        indices[direction] += 1
        frame = row["captured_completion_frame"]
        if (
            row["tcp_stream"] != stream
            or row["packet_index"] != total
            or row["direction_index"] != indices[direction]
            or frame < frames[direction]
            or frame < 0
            or not 2 <= len(payload) <= 65535
            or row["length"] != len(payload)
            or row["message_id"] != struct.unpack_from("<H", payload)[0]
        ):
            raise CaptureError("Decoded packet stream, ordering, length or ID differs.")
        frames[direction] = frame
        message_id = row["message_id"]
        counts[direction][message_id] += 1
        digests[direction].update(payload)
        trace = {
            "packet_index": total,
            "direction_index": indices[direction],
            "captured_completion_frame": frame,
            "plaintext_sha256": hashlib.sha256(payload).hexdigest(),
        }
        sources = [trace]
        if direction == "s2c" and message_id == 54475:
            fragment_count += 1
            if len(payload) < 10:
                raise CaptureError("Incomplete S54475 header.")
            group, stage, length = struct.unpack_from("<HHI", payload, 2)
            if stage > 2 or length != len(payload) - 10:
                raise CaptureError("Invalid S54475 stage or length.")
            if stage == 0:
                if group in pending:
                    raise CaptureError("Duplicate S54475 group start.")
                pending[group] = (bytearray(), [])
            if group not in pending:
                raise CaptureError("S54475 continuation without start.")
            pending_bytes += length
            if pending_bytes > MAX_PENDING_BYTES:
                raise CaptureError("S54475 pending data exceeds the bounded limit.")
            data, sources = pending[group]
            data.extend(payload[10:])
            sources.append({**trace, "group": group, "stage": stage})
            if stage != 2:
                continue
            payload = bytes(data)
            pending_bytes -= len(data)
            del pending[group]
            completed_groups += 1
            if len(payload) < 2:
                raise CaptureError("Reassembled S54475 message has no ID.")
            message_id = struct.unpack_from("<H", payload)[0]
        activity_type = mall_activity_type(direction, message_id, payload)
        selector = meteor_selector(direction, message_id, payload)
        if message_id in PROFILE[direction] or activity_type is not None or selector is not None:
            selected.append(
                {
                    "tcp_stream": stream,
                    "direction": direction,
                    "message_id": message_id,
                    "length": len(payload),
                    "captured_completion_frame": frame,
                    "source_packets": sources,
                    "mall_section": next(
                        (name for name, ids in SECTION_IDS.items() if message_id in ids),
                        "ordinary_mall",
                    ),
                    "plaintext_hex": payload.hex(),
                    **({"activity_type": activity_type} if activity_type is not None else {}),
                    **({"activity_selector": selector} if selector is not None else {}),
                }
            )
    if pending:
        raise CaptureError("Unfinished S54475 groups; mall output is not published.")
    summary = {
        "input_packet_counts": indices,
        "input_message_id_counts": counts,
        "input_plaintext_sha256": {d: digest.hexdigest() for d, digest in digests.items()},
        "input_packets": total,
        "fragment_packets": fragment_count,
        "completed_fragment_groups": completed_groups,
        "mall_messages": len(selected),
        "mall_section_counts": dict(Counter(r["mall_section"] for r in selected)),
        "mall_message_counts": {
            d: dict(Counter(r["message_id"] for r in selected if r["direction"] == d))
            for d in PROFILE
        },
    }
    return selected, summary


def process_capture(directory: Path, stream: int) -> tuple[Path, dict]:
    directory = local_path(directory, CAPTURE_ROOT, directory=True)
    manifest_path = local_path(directory / "manifest.json", directory)
    source_manifest_path = local_path(
        directory / "decryption" / f"stream-{stream}-manifest.json", directory
    )
    packets_path = local_path(
        directory / "decryption" / f"stream-{stream}-packets.jsonl", directory
    )
    capture = read_json(manifest_path)
    source = read_json(source_manifest_path)
    capture_hash = sha256(local_path(directory / "game.pcapng", directory))
    if (
        capture.get("clientSha256") != SAMPLE
        or source.get("sample_sha256") != SAMPLE
        or capture.get("packetFileSha256") != capture_hash
        or source.get("capture_sha256") != capture_hash
        or source.get("schema_version") != 1
        or source.get("tcp_stream") != stream
        or source.get("mode") != "supplied_candidate_decryption"
    ):
        raise CaptureError("Capture identity differs or .58 decoded provenance is unavailable.")
    try:
        with packets_path.open(encoding="utf-8-sig") as packets:
            selected, summary = select_packets(
                (json.loads(line) for line in packets if line.strip()), stream
            )
    except json.JSONDecodeError:
        raise CaptureError("Malformed decoded packet JSON; payload is not displayed.") from None
    if summary["input_packet_counts"] != source.get("packet_counts"):
        raise CaptureError("Decoded packet counts differ from the source manifest.")
    for direction in PROFILE:
        plain = local_path(
            directory / "decryption" / f"stream-{stream}-{direction}-plaintext.bin", directory
        )
        expected_counts = {
            str(k): v for k, v in summary["input_message_id_counts"][direction].items()
        }
        if (
            expected_counts != source.get("message_id_counts", {}).get(direction)
            or sha256(plain) != summary["input_plaintext_sha256"][direction]
        ):
            raise CaptureError("Decoded message index differs from original plaintext or counts.")
    stamp = datetime.now(UTC).strftime("%Y%m%dT%H%M%S-%fZ")
    output = directory / f"mall-only-stream-{stream}-{stamp}"
    output.mkdir(exist_ok=False)
    atomic_write(
        output / "packets.jsonl",
        ("".join(json.dumps(row, separators=(",", ":")) + "\n" for row in selected)).encode(
            "utf-8"
        ),
    )
    catalogs = []
    for index, row in enumerate(selected, 1):
        if row["direction"] == "s2c" and row["message_id"] in (362, 46230):
            name = f"S{row['message_id']}-{index}.bin"
            payload = bytes.fromhex(row["plaintext_hex"])
            atomic_write(output / name, payload)
            catalogs.append({"file": name, "bytes": len(payload), "sha256": sha256(output / name)})
    result = {
        "schema_version": 1,
        "profile": "impact-18.0.1.58-mall",
        "generated_utc": datetime.now(UTC).isoformat(),
        "sample_sha256": SAMPLE,
        "capture_sha256": capture_hash,
        "tcp_stream": stream,
        "capture_manifest_sha256": sha256(manifest_path),
        "decryption_manifest_sha256": sha256(source_manifest_path),
        "source_packets_sha256": sha256(packets_path),
        "profile_message_ids": {d: sorted(ids) for d, ids in PROFILE.items()},
        "shared_activity_subtypes": {
            d: {str(mid): sorted(types) for mid, types in messages.items()}
            for d, messages in SHARED_ACTIVITY.items()
        },
        "shared_meteor_selectors": {str(mid): [61, 62, 63] for mid in METEOR_SELECTORS},
        "catalogs": catalogs,
        **summary,
        "policy": "Only verified directional mall IDs, limited-offer Payback subtypes "
        "and Sky selectors 61..63; Payback is not hero expedition. "
        "S54475 selected by reconstructed inner ID. "
        "Shared inventory, login, movement, Radar and GrowthFund payloads are excluded. "
        "Unknown IDs remain in the private raw capture for subsequent evidence review.",
    }
    write_json(output / "summary.json", result)
    return output, result


class MallFilterTests(unittest.TestCase):
    @staticmethod
    def row(index, payload, direction="s2c", direction_index=None):
        return {
            "packet_index": index,
            "direction_index": direction_index or index,
            "captured_completion_frame": index,
            "tcp_stream": 7,
            "direction": direction,
            "message_id": struct.unpack_from("<H", payload)[0],
            "length": len(payload),
            "plaintext_hex": payload.hex(),
        }

    @staticmethod
    def fragment(group, stage, payload):
        return struct.pack("<HHHI", 54475, group, stage, len(payload)) + payload

    def test_only_mall_direction_and_excludes_shared_inventory(self):
        rows = [
            self.row(1, struct.pack("<H", 17962)),
            self.row(2, struct.pack("<H", 362)),
            self.row(3, struct.pack("<H", 362), "c2s", 1),
        ]
        selected, _ = select_packets(rows, 7)
        self.assertEqual([r["message_id"] for r in selected], [362])

    def test_interleaved_groups_and_split_inner_id(self):
        rows = [
            self.row(1, self.fragment(4, 0, b"\x6a")),
            self.row(2, self.fragment(5, 0, struct.pack("<H", 17962))),
            self.row(3, self.fragment(4, 1, b"\x01abc")),
            self.row(4, self.fragment(5, 2, b"noise")),
            self.row(5, self.fragment(4, 2, b"def")),
        ]
        selected, summary = select_packets(rows, 7)
        self.assertEqual(len(selected), 1)
        self.assertEqual(selected[0]["plaintext_hex"], b"\x6a\x01abcdef".hex())
        self.assertEqual([r["packet_index"] for r in selected[0]["source_packets"]], [1, 3, 5])
        self.assertEqual(summary["completed_fragment_groups"], 2)

    def test_independent_dressroom_messages_and_noise_exclusion(self):
        rows = [
            self.row(1, struct.pack("<HH", 59694, 0), "c2s", 1),
            self.row(2, struct.pack("<HH", 28319, 65535), "c2s", 2),
            self.row(3, struct.pack("<HHH", 64442, 1, 0) + b"\x01", direction_index=1),
            self.row(4, struct.pack("<HHQ", 33343, 0, 0), direction_index=2),
            self.row(5, struct.pack("<H", 44113), direction_index=3),
        ]
        selected, _ = select_packets(rows, 7)
        self.assertEqual([r["message_id"] for r in selected], [59694, 28319, 64442, 33343])

    def test_shared_activity_selects_payback_and_excludes_other_windows(self):
        def activity(mid, kind):
            body = struct.pack("<IHH", kind, 0, 1)
            return struct.pack("<HI", mid, len(body)) + body

        rows = [
            self.row(1, activity(47484, 1)),
            self.row(2, activity(47484, 2)),
            self.row(3, activity(47484, 3)),
            self.row(4, activity(47484, 6)),
            self.row(5, activity(47484, 8)),
            self.row(6, activity(33784, 1), "c2s", 1),
            self.row(7, activity(33784, 2), "c2s", 2),
        ]
        selected, _ = select_packets(rows, 7)
        self.assertEqual([r["activity_type"] for r in selected], [6, 8, 2])

    def test_shared_activity_invalid_length_or_missing_type_fails(self):
        for payload in (
            struct.pack("<H", 47484),
            struct.pack("<HII", 47484, 0, 6),
            struct.pack("<HI", 33784, 0),
        ):
            direction = "c2s" if struct.unpack_from("<H", payload)[0] == 33784 else "s2c"
            with self.assertRaises(CaptureError):
                select_packets([self.row(1, payload, direction)], 7)

    def test_fragmented_shared_activity_uses_inner_subtype(self):
        inner = struct.pack("<HIIH", 47484, 6, 6, 2)
        rows = [
            self.row(1, self.fragment(1, 0, inner[:5])),
            self.row(2, self.fragment(1, 2, inner[5:])),
        ]
        selected, _ = select_packets(rows, 7)
        self.assertEqual(selected[0]["activity_type"], 6)
        self.assertEqual(len(selected[0]["source_packets"]), 2)

    def test_alchemy_hero_and_unrelated_candidates(self):
        rows = [
            self.row(1, struct.pack("<H", 63745), "c2s", 1),
            self.row(2, struct.pack("<HII", 52494, 0, 0), "c2s", 2),
            self.row(3, struct.pack("<H", 13481), direction_index=1),
            self.row(4, struct.pack("<H", 46458), direction_index=2),
            self.row(5, struct.pack("<H", 20249), direction_index=3),
            self.row(6, struct.pack("<H", 8933), direction_index=4),
            self.row(7, struct.pack("<H", 30651), "c2s", 3),
            self.row(8, struct.pack("<H", 3391), direction_index=5),
        ]
        selected, summary = select_packets(rows, 7)
        self.assertEqual([r["message_id"] for r in selected], [63745, 52494, 13481, 46458, 3391])
        self.assertEqual(summary["mall_section_counts"], {"alchemy": 2, "hero_expedition": 3})

    def test_shared_sky_selectors_and_wrong_direction(self):
        catalog = struct.pack("<HHIH", 17886, 1, 0, 61) + bytes(18)
        noise = struct.pack("<HHIH", 17886, 1, 0, 51) + bytes(18)
        state = struct.pack("<HHIIHH", 51252, 1, 0, 0, 63, 0)
        rows = [
            self.row(1, catalog),
            self.row(2, noise),
            self.row(3, state),
            self.row(4, catalog, "c2s", 1),
        ]
        selected, _ = select_packets(rows, 7)
        self.assertEqual([r["activity_selector"] for r in selected], [61, 63])
        self.assertTrue(all(r["mall_section"] == "meteor_garden" for r in selected))
        for payload in (catalog[:9], state[:13]):
            with self.assertRaises(CaptureError):
                select_packets([self.row(1, payload)], 7)

    def test_fragmented_sky_catalog_selects_inner_category(self):
        payload = struct.pack("<HHIH", 17886, 1, 0, 62) + bytes(18)
        rows = [
            self.row(1, self.fragment(9, 0, payload[:9])),
            self.row(2, self.fragment(9, 2, payload[9:])),
        ]
        selected, _ = select_packets(rows, 7)
        self.assertEqual(selected[0]["activity_selector"], 62)
        self.assertEqual(len(selected[0]["source_packets"]), 2)

    def test_unfinished_duplicate_or_missing_start_fails(self):
        start = self.fragment(1, 0, struct.pack("<H", 46230))
        for rows in (
            [self.row(1, start)],
            [self.row(1, start), self.row(2, start)],
            [self.row(1, self.fragment(1, 2, b"ab"))],
        ):
            with self.assertRaises(CaptureError):
                select_packets(rows, 7)

    def test_bad_fragment_stage_and_length_fail(self):
        for payload in (
            struct.pack("<H", 54475),
            self.fragment(1, 3, b"ab"),
            struct.pack("<HHHI", 54475, 1, 0, 99) + b"ab",
        ):
            with self.assertRaises(CaptureError):
                select_packets([self.row(1, payload)], 7)

    def test_corrupted_packet_metadata_fails(self):
        for key, value in (
            ("length", 999),
            ("message_id", 1),
            ("packet_index", 2),
            ("direction_index", 2),
            ("tcp_stream", 8),
        ):
            row = self.row(1, struct.pack("<H", 362))
            row[key] = value
            with self.assertRaises(CaptureError):
                select_packets([row], 7)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("capture_directory", type=Path, nargs="?")
    parser.add_argument("--stream", type=int)
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args()
    if args.self_test:
        result = unittest.TextTestRunner().run(
            unittest.defaultTestLoader.loadTestsFromTestCase(MallFilterTests)
        )
        parser.exit(0 if result.wasSuccessful() else 1)
    if args.capture_directory is None or args.stream is None or args.stream < 0:
        parser.error("capture_directory and a nonnegative --stream are required.")
    try:
        output, result = process_capture(args.capture_directory, args.stream)
    except (OSError, CaptureError) as error:
        parser.exit(1, f"Mall filtering failed: {error}\n")
    print(
        f"Mall output: {output}; selected messages={result['mall_messages']}; "
        f"reassembled groups={result['completed_fragment_groups']}"
    )


if __name__ == "__main__":
    main()
