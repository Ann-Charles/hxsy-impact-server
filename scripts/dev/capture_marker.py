"""Record observed gameplay phases inside the active, private official capture."""

import argparse
import json
import stat
import uuid
from datetime import UTC, datetime
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
ACTIONS = (
    "baseline",
    "singleJump",
    "doubleJump",
    "runJump",
    "panel",
    "equip",
    "costume",
    "shop",
    "mall",
    "questAccept",
    "questComplete",
    "combat",
    "mapTransition",
    "respawn",
    "note",
)


def validate_end_marker(events_path: Path, operation_id: str, action: str) -> None:
    """Only close one unfinished start recorded in this capture."""
    try:
        events = [
            json.loads(line)
            for line in events_path.read_text(encoding="utf-8-sig").splitlines()
            if line.strip()
        ]
    except FileNotFoundError:
        raise ValueError("This capture has no start marker for the operation.") from None
    except (OSError, json.JSONDecodeError):
        raise ValueError("Cannot validate this capture's recorded markers.") from None
    if not all(isinstance(event, dict) for event in events):
        raise ValueError("Cannot validate this capture's recorded markers.")
    matching = [event for event in events if event.get("operationId") == operation_id]
    if any(event.get("phase") == "end" for event in matching):
        raise ValueError("This operation already has an end marker in this capture.")
    starts = [event for event in matching if event.get("phase") == "start"]
    if len(starts) != 1:
        raise ValueError("An end marker requires exactly one start in this capture.")
    if starts[0].get("action") != action:
        raise ValueError("The end marker action must match its start marker.")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("label")
    parser.add_argument("--action", choices=ACTIONS, default="note")
    parser.add_argument("--phase", choices=("start", "end", "note"), default="note")
    parser.add_argument("--operation", type=uuid.UUID)
    parser.add_argument("--result", choices=("success", "failed", "unknown"), default="unknown")
    parser.add_argument("--notes", default="")
    args = parser.parse_args()
    if len(args.label) > 200 or len(args.notes) > 2000:
        parser.error("Marker label or notes are too long.")
    if args.phase == "end" and args.operation is None:
        parser.error("An end marker requires the operation UUID from its start marker.")

    state = json.loads(
        (ROOT / "work/runtime/official-capture.json").read_text(encoding="utf-8-sig")
    )
    directory = Path(state["directory"])
    capture_root = (ROOT / "work/captures").resolve()
    if not directory.is_absolute() or not directory.resolve().is_relative_to(capture_root):
        parser.error("The capture must be inside this workspace work/captures directory.")
    for ancestor in (directory, *directory.parents):
        info = ancestor.lstat()
        if (
            stat.S_ISLNK(info.st_mode)
            or getattr(info, "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT
        ):
            parser.error("The capture path must not traverse a junction or symbolic link.")

    manifest = json.loads((directory / "manifest.json").read_text(encoding="utf-8-sig"))
    started = datetime.fromisoformat(manifest["startedUtc"])
    now = datetime.now(UTC)
    elapsed = (now - started).total_seconds()
    if manifest.get("endedUtc") or elapsed > manifest["durationSeconds"] + 30:
        parser.error("The recorded official capture has ended.")
    if not (directory / "game.pcapng").is_file():
        parser.error("Packet capture has not started yet.")

    operation = args.operation or uuid.uuid4()
    events_path = directory / "events.jsonl"
    if args.phase == "end":
        try:
            validate_end_marker(events_path, str(operation), args.action)
        except ValueError as error:
            parser.error(str(error))
    event = {
        "schemaVersion": 1,
        "eventId": str(uuid.uuid4()),
        "operationId": str(operation),
        "phase": args.phase,
        "action": args.action,
        "label": args.label,
        "utc": now.isoformat(),
        "localTime": now.astimezone().isoformat(),
        "elapsedMsFromCaptureStart": round(elapsed * 1000),
        "result": args.result,
        "notes": args.notes,
    }
    with events_path.open("a", encoding="utf-8", newline="\n") as output:
        output.write(json.dumps(event, ensure_ascii=False) + "\n")
    print(json.dumps({"operationId": str(operation), "phase": args.phase, "utc": event["utc"]}))


if __name__ == "__main__":
    main()
