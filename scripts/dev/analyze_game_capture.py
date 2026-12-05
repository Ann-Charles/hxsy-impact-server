"""Summarize captured game TCP metadata without extracting or decoding payloads."""

import argparse
import csv
import io
import ipaddress
import json
import subprocess
import tempfile
from collections import Counter, defaultdict
from datetime import UTC, datetime
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
CAPTURE_ROOT = ROOT / "work" / "captures"
TSHARK = Path("C:/Program Files/Wireshark/tshark.exe")
FIELDS = (
    "frame.number",
    "tcp.stream",
    "frame.time_epoch",
    "ip.src",
    "ip.dst",
    "tcp.srcport",
    "tcp.dstport",
    "tcp.len",
    "tcp.flags.syn",
    "tcp.flags.ack",
    "tcp.flags.fin",
    "tcp.flags.reset",
    "tcp.analysis.lost_segment",
    "tcp.analysis.retransmission",
    "tcp.analysis.fast_retransmission",
    "frame.interface_id",
    "frame.interface_name",
)


def endpoint(address: str, port: str | int) -> tuple[str, int]:
    return address, int(port)


def endpoints(row: dict) -> tuple[tuple[str, int], tuple[str, int]]:
    return endpoint(row["ip.src"], row["tcp.srcport"]), endpoint(row["ip.dst"], row["tcp.dstport"])


def flag(row: dict, name: str) -> bool:
    return row.get(name, "") not in ("", "0", "False", "false")


def utc_time(epoch: float) -> str:
    return datetime.fromtimestamp(epoch, UTC).isoformat()


def endpoint_record(value: tuple[str, int]) -> dict:
    return {"address": value[0], "port": value[1]}


def write_metadata(path: Path, text: str) -> None:
    # Replace our output file rather than writing through an existing hard link.
    temporary = None
    try:
        with tempfile.NamedTemporaryFile(
            mode="w", encoding="utf-8", dir=path.parent, prefix=f".{path.name}.", delete=False
        ) as output:
            temporary = Path(output.name)
            output.write(text)
        temporary.replace(path)
    finally:
        if temporary is not None:
            temporary.unlink(missing_ok=True)


def summarize_stream(stream_id: int, rows: list[dict]) -> dict:
    first_source, first_destination = endpoints(rows[0])
    syn_rows = [row for row in rows if flag(row, "tcp.flags.syn")]
    initial_syns = [row for row in syn_rows if not flag(row, "tcp.flags.ack")]
    complete_handshake = False
    handshake_frames = None
    for initial_syn in initial_syns:
        client, server = endpoints(initial_syn)
        syn_number = int(initial_syn["frame.number"])
        for syn_ack in syn_rows:
            syn_ack_number = int(syn_ack["frame.number"])
            if (
                not flag(syn_ack, "tcp.flags.ack")
                or endpoints(syn_ack) != (server, client)
                or syn_ack_number <= syn_number
            ):
                continue
            for acknowledgement in rows:
                ack_number = int(acknowledgement["frame.number"])
                if (
                    ack_number > syn_ack_number
                    and endpoints(acknowledgement) == (client, server)
                    and flag(acknowledgement, "tcp.flags.ack")
                    and not flag(acknowledgement, "tcp.flags.syn")
                    and not flag(acknowledgement, "tcp.flags.reset")
                ):
                    complete_handshake = True
                    handshake_frames = [syn_number, syn_ack_number, ack_number]
                    break
            if complete_handshake:
                break
        if complete_handshake:
            break

    if complete_handshake:
        coverage = "new_connection_complete_handshake"
    elif initial_syns:
        coverage = "new_connection_incomplete_handshake"
    else:
        coverage = "preexisting_connection_or_missing_initial_syn"

    directions = defaultdict(lambda: {"frames": 0, "tcp_payload_bytes_captured": 0})
    interfaces = set()
    for row in rows:
        direction = directions[endpoints(row)]
        direction["frames"] += 1
        direction["tcp_payload_bytes_captured"] += int(row["tcp.len"] or 0)
        interfaces.add((row["frame.interface_id"], row["frame.interface_name"]))
    first_epoch = float(rows[0]["frame.time_epoch"])
    last_epoch = float(rows[-1]["frame.time_epoch"])
    return {
        "tcp_stream": stream_id,
        "endpoints": [endpoint_record(first_source), endpoint_record(first_destination)],
        "coverage": coverage,
        "handshake_frame_numbers": handshake_frames,
        "first_frame": int(rows[0]["frame.number"]),
        "last_frame": int(rows[-1]["frame.number"]),
        "first_utc": utc_time(first_epoch),
        "last_utc": utc_time(last_epoch),
        "duration_seconds": last_epoch - first_epoch,
        "frame_count": len(rows),
        "tcp_payload_bytes_captured": sum(int(row["tcp.len"] or 0) for row in rows),
        "syn_frames": len(syn_rows),
        "fin_frames": sum(flag(row, "tcp.flags.fin") for row in rows),
        "rst_frames": sum(flag(row, "tcp.flags.reset") for row in rows),
        "lost_segment_indications": sum(flag(row, "tcp.analysis.lost_segment") for row in rows),
        "retransmission_indications": sum(
            flag(row, "tcp.analysis.retransmission")
            or flag(row, "tcp.analysis.fast_retransmission")
            for row in rows
        ),
        "interfaces": [
            {"id": interface_id, "name": name} for interface_id, name in sorted(interfaces)
        ],
        "directions": [
            {"source": endpoint_record(source), "destination": endpoint_record(dest), **counts}
            for (source, dest), counts in directions.items()
        ],
    }


def compare_connection_samples(path: Path, streams: dict[int, list[dict]]) -> dict:
    if not path.is_file():
        return {"source": str(path), "available": False, "game_targets": []}
    stream_targets = defaultdict(set)
    stream_flows = defaultdict(set)
    for stream_id, rows in streams.items():
        for row in rows:
            source, destination = endpoints(row)
            stream_targets[source].add(stream_id)
            stream_targets[destination].add(stream_id)
            stream_flows[frozenset((source, destination))].add(stream_id)

    targets = {}
    excluded = Counter()
    record_count = 0
    with path.open(encoding="utf-8-sig") as observations:
        for line_number, line in enumerate(observations, 1):
            if not line.strip():
                continue
            record_count += 1
            try:
                record = json.loads(line)
                remote = endpoint(record["remoteAddr"], record["remotePort"])
                local = endpoint(record["localAddr"], record["localPort"])
                remote_ip = ipaddress.ip_address(remote[0])
                local_ip = ipaddress.ip_address(local[0])
            except (ValueError, KeyError, TypeError) as error:
                raise ValueError(f"Invalid connection record on line {line_number}.") from error
            if remote[1] == 443:
                excluded["https_443"] += 1
                continue
            if remote_ip.is_loopback or local_ip.is_loopback:
                excluded["loopback"] += 1
                continue
            if remote_ip.is_unspecified or remote[1] == 0:
                excluded["no_remote_endpoint"] += 1
                continue
            if remote not in targets:
                targets[remote] = {
                    "sample_count": 0,
                    "pids": set(),
                    "known_executable_paths": set(),
                    "null_executable_path_samples": 0,
                    "states": Counter(),
                    "local_endpoints": set(),
                    "matching_process_flow_streams": set(),
                    "first_sample_utc": record["utcTime"],
                    "last_sample_utc": record["utcTime"],
                }
            target = targets[remote]
            target["sample_count"] += 1
            target["pids"].add(record["pid"])
            known_path = record.get("knownExecutablePath")
            if known_path is None:
                target["null_executable_path_samples"] += 1
            else:
                target["known_executable_paths"].add(known_path)
            target["states"][record["state"]] += 1
            target["local_endpoints"].add(local)
            target["matching_process_flow_streams"].update(
                stream_flows.get(frozenset((local, remote)), set())
            )
            target["first_sample_utc"] = min(target["first_sample_utc"], record["utcTime"])
            target["last_sample_utc"] = max(target["last_sample_utc"], record["utcTime"])

    game_targets = []
    for remote, target in sorted(targets.items()):
        target["pids"] = sorted(target["pids"])
        target["known_executable_paths"] = sorted(target["known_executable_paths"])
        target["local_endpoints"] = [
            endpoint_record(value) for value in sorted(target["local_endpoints"])
        ]
        target["matching_process_flow_streams"] = sorted(target["matching_process_flow_streams"])
        captured_streams = sorted(stream_targets.get(remote, set()))
        game_targets.append(
            {
                "remote_endpoint": endpoint_record(remote),
                "captured": bool(captured_streams),
                "captured_streams": captured_streams,
                **target,
            }
        )
    return {
        "source": str(path),
        "available": True,
        "record_count": record_count,
        "excluded_records": dict(excluded),
        "game_targets": game_targets,
    }


def analyze_capture(directory: Path, tshark: Path) -> dict:
    directory = directory.resolve(strict=True)
    if not directory.is_dir() or not directory.is_relative_to(CAPTURE_ROOT):
        raise ValueError("Capture directory must be inside this workspace work/captures/.")
    capture_files = sorted(
        path for path in directory.iterdir() if path.suffix.lower() in (".pcapng", ".pcap")
    )
    if len(capture_files) != 1:
        raise ValueError("Capture directory must contain exactly one .pcapng or .pcap file.")
    capture = capture_files[0]
    if not capture.is_file() or not capture.resolve().is_relative_to(directory):
        raise ValueError("Capture file must remain inside the selected capture directory.")
    output_paths = [directory / "tcp-frames.tsv", directory / "tcp-summary.json"]
    if any(path.is_symlink() for path in output_paths):
        raise ValueError("Summary output files must not be symbolic links.")
    command = [str(tshark), "-n", "-r", str(capture), "-Y", "tcp", "-T", "fields"]
    command += ["-E", "header=y", "-E", "separator=/t", "-E", "occurrence=f"]
    for field in FIELDS:
        command += ["-e", field]
    result = subprocess.run(command, check=True, capture_output=True, text=True, encoding="utf-8")
    rows = list(csv.DictReader(io.StringIO(result.stdout), delimiter="\t"))
    streams = defaultdict(list)
    skipped_rows = 0
    for row in rows:
        if not row["ip.src"] or not row["ip.dst"] or not row["tcp.stream"]:
            skipped_rows += 1
            continue
        streams[int(row["tcp.stream"])].append(row)
    summary = {
        "schema_version": 1,
        "generated_utc": datetime.now(UTC).isoformat(),
        "capture_file": str(capture),
        "analysis_scope": "TCP metadata only; no payload extraction, key recovery, or decoding.",
        "tcp_frame_count": len(rows),
        "skipped_non_ipv4_or_unassigned_stream_frames": skipped_rows,
        "stream_count": len(streams),
        "streams": [summarize_stream(number, frames) for number, frames in sorted(streams.items())],
        "process_sample_comparison": compare_connection_samples(
            directory / "connections.jsonl", streams
        ),
        "limitations": [
            "No SYN can mean a preexisting connection or a missing handshake in the capture.",
            "Handshake completeness is based on ordered SYN, SYN/ACK, and ACK flags/directions.",
            "TCP byte counts include retransmissions; they do not identify application messages.",
            "Lost-segment markers are tshark indications, not capture-device drop counts.",
            "IPv6 TCP frames remain in the TSV but are excluded from IPv4 stream summaries.",
            "Network metadata cannot confirm successful game initialization.",
        ],
    }
    write_metadata(output_paths[0], result.stdout)
    write_metadata(output_paths[1], json.dumps(summary, ensure_ascii=False, indent=2) + "\n")
    return summary


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("capture_directory", type=Path)
    parser.add_argument("--tshark", type=Path, default=TSHARK)
    args = parser.parse_args()
    try:
        summary = analyze_capture(args.capture_directory, args.tshark)
    except (OSError, ValueError, subprocess.CalledProcessError) as error:
        parser.exit(1, f"Capture analysis failed: {error}\n")
    coverage = Counter(stream["coverage"] for stream in summary["streams"])
    comparison = summary["process_sample_comparison"]
    missing_targets = sum(not target["captured"] for target in comparison["game_targets"])
    print(
        f"TCP frames={summary['tcp_frame_count']}; streams={summary['stream_count']}; "
        f"coverage={dict(coverage)}; sampled targets missing from PCAP={missing_targets}"
    )
    print(f"Summary: {Path(summary['capture_file']).parent / 'tcp-summary.json'}")


if __name__ == "__main__":
    main()
