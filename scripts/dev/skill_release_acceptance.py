"""Build an evidence ledger view; game definitions remain in the current Catalog.

The inventory and old native snapshots are read-only inputs. Only explicit new
reviewed release records can produce a passed mark. No game/PG/network access.
"""
from __future__ import annotations

import argparse
import copy
import datetime as dt
import hashlib
import json
import os
import re
import struct
import tempfile
import uuid
from collections import Counter, defaultdict
from contextlib import contextmanager
from decimal import Decimal, InvalidOperation
from pathlib import Path

from skill_release_tiers import (TIER_FIELDS, linked_qualification, make_derivative, native_qualification,
                                normalized_linked, qualify_existing_rows, tier_data)

ROOT = Path(__file__).resolve().parents[2]
DEFAULT_LEDGER = ROOT / "docs/modules/combat-skill-release-acceptance.json"
MAX_RECORD_FILE_BYTES = 128 * 1024
MAX_MANIFEST_BYTES = 512 * 1024
MAX_LINKED_DEFINITIONS = 8192
MAX_LINKED_CONTEXTS = 4096
MAX_LINKED_DEPTH = 12
GROUND_FIELD_KIND = "current-explicit-linked-ground-field"
TYPED_LINKED_KINDS = {"current-explicit-linked-impact-projectile", "current-explicit-linked-self-command",
                      "current-explicit-linked-self-effect", GROUND_FIELD_KIND}
LINKED_INVENTORY_FIELDS = {"LinkedContextSchemaVersion", "LinkedDefinitions", "LinkedContexts", "LinkedContextSource"}
STATES = {"已通过", "失败", "待验", "待复验", "专项验证", "来源待核", "被替换", "选择入口", "不适用"}
PASS_FACTS = ("LegalSource", "Accepted", "ActionOrQualifiedActionlessEffect",
              "FullObservation", "NoUnexpectedFailureOrCancellation", "ActualConfirmedRelease")


def read(path: Path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def write(path: Path, value):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(value, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


def relative(path: Path) -> str:
    try:
        return path.resolve().relative_to(ROOT).as_posix()
    except ValueError:
        return str(path)


def digest(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def _json_bytes(value):
    return (json.dumps(value, ensure_ascii=False, indent=2) + "\n").encode("utf-8")


def _strict_json(payload, label):
    def pairs(items):
        result = {}
        for name, value in items:
            if name in result:
                raise ValueError(f"Duplicate JSON member in {label}: {name}")
            result[name] = value
        return result

    return json.loads(payload.decode("utf-8-sig"), object_pairs_hook=pairs)


def _record_identities(records):
    if not isinstance(records, list):
        raise ValueError("Ledger Records must be an explicit array")
    seen = set()
    for row in records:
        if not isinstance(row, dict):
            raise ValueError("Each ledger record must be an object")
        if (type(row.get("ClassMask")) is not int or row["ClassMask"] <= 0
                or type(row.get("SkillId")) is not int or row["SkillId"] <= 0
                or type(row.get("Branch")) is not int or row["Branch"] not in (0, 1)
                or not isinstance(row.get("Batch"), str) or not row["Batch"]):
            raise ValueError("Ledger record identity requires explicit profession/branch/skill/batch")
        identity = (row["ClassMask"], row["Branch"], row["SkillId"], row["Batch"])
        if identity in seen:
            raise ValueError(f"Repeated context in one batch: {identity}")
        seen.add(identity)
    return seen


def _shard_path(ledger_path, value, index, sha256):
    directory = ledger_path.stem + ".records"
    expected_name = f"records-{index:06d}-{sha256}.json"
    if not isinstance(value, str) or value != f"{directory}/{expected_name}":
        raise ValueError(f"RecordFiles path must be the exact relative shard path: {value!r}")
    parent = ledger_path.resolve().parent
    expected = parent / directory / expected_name
    resolved = expected.resolve()
    if resolved != expected:
        raise ValueError(f"RecordFiles path escapes or aliases its shard directory: {value}")
    return resolved


def load_ledger(path: Path):
    """Strictly load Schema1 or an explicit Schema2 manifest, returning Records.

    RecordFiles is authoritative; unreferenced staged/superseded files are never
    scanned. Saved evidence is checked separately by validate_ledger(inventory).
    """
    path = Path(path)
    manifest_bytes = path.read_bytes()
    ledger = _strict_json(manifest_bytes, str(path))
    if not isinstance(ledger, dict) or type(ledger.get("SchemaVersion")) is not int:
        raise ValueError("Ledger needs an explicit integer SchemaVersion")
    version = ledger["SchemaVersion"]
    if version == 1:
        if any(name in ledger for name in ("RecordFiles", "RecordCount", "RecordFileMaxBytes")):
            raise ValueError("Schema1 cannot contain a shard manifest")
        _record_identities(ledger["Records"])
        return ledger
    if version != 2:
        raise ValueError(f"Unsupported ledger SchemaVersion: {version}")
    if len(manifest_bytes) > MAX_MANIFEST_BYTES:
        raise ValueError("Schema2 manifest exceeds512KiB")
    if "Records" in ledger:
        raise ValueError("Schema2 must not contain inline Records")
    count, limit, files = ledger.get("RecordCount"), ledger.get("RecordFileMaxBytes"), ledger.get("RecordFiles")
    if type(count) is not int or count < 0 or type(limit) is not int or not 0 < limit <= MAX_RECORD_FILE_BYTES:
        raise ValueError("Schema2 needs an exact RecordCount and a bounded RecordFileMaxBytes")
    if not isinstance(files, list) or bool(files) != bool(count):
        raise ValueError("Schema2 needs explicit RecordFiles matching its nonempty count")
    records, seen_paths, seen_hashes = [], set(), set()
    for index, entry in enumerate(files, 1):
        if not isinstance(entry, dict):
            raise ValueError("Each RecordFiles entry must be an object")
        sha256, size, part_count = entry.get("Sha256"), entry.get("Bytes"), entry.get("Count")
        if not isinstance(sha256, str) or not re.fullmatch(r"[0-9a-f]{64}", sha256):
            raise ValueError("RecordFiles requires a lowercase SHA256")
        if type(size) is not int or not 0 < size <= limit or type(part_count) is not int or part_count <= 0:
            raise ValueError("RecordFiles needs a positive bounded byte size and count")
        shard = _shard_path(path, entry.get("Path"), index, sha256)
        if shard in seen_paths or sha256 in seen_hashes:
            raise ValueError("Repeated RecordFiles path or payload")
        seen_paths.add(shard)
        seen_hashes.add(sha256)
        if shard.stat().st_size != size:
            raise ValueError(f"RecordFiles byte size changed: {entry['Path']}")
        payload = shard.read_bytes()
        if len(payload) != size or hashlib.sha256(payload).hexdigest() != sha256:
            raise ValueError(f"RecordFiles hash changed: {entry['Path']}")
        part = _strict_json(payload, entry["Path"])
        if (not isinstance(part, dict) or set(part) != {"SchemaVersion", "Records"}
                or type(part.get("SchemaVersion")) is not int or part["SchemaVersion"] != 1):
            raise ValueError(f"Unsupported record shard schema: {entry['Path']}")
        rows = part.get("Records")
        if not isinstance(rows, list) or len(rows) != part_count:
            raise ValueError(f"RecordFiles count changed: {entry['Path']}")
        records.extend(rows)
    if len(records) != count:
        raise ValueError("Schema2 total RecordCount differs from its explicit shards")
    _record_identities(records)
    return {**ledger, "Records": records}


@contextmanager
def _ledger_lock(path):
    lock = path.with_name(path.name + ".lock")
    lock.parent.mkdir(parents=True, exist_ok=True)
    # No stale-lock override: inspect the recorded PID and operation before
    # manually retiring a lock after an interrupted writer.
    descriptor = os.open(lock, os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600)
    try:
        with os.fdopen(descriptor, "w", encoding="utf-8") as stream:
            json.dump({"Pid": os.getpid(), "Ledger": relative(path)}, stream)
            stream.flush()
            os.fsync(stream.fileno())
        yield
    finally:
        lock.unlink()


def _atomic_bytes(path, payload):
    path.parent.mkdir(parents=True, exist_ok=True)
    staged = None
    try:
        with tempfile.NamedTemporaryFile(prefix=f".{path.name}.", suffix=".tmp", dir=path.parent, delete=False) as stream:
            staged = Path(stream.name)
            stream.write(payload)
            stream.flush()
            os.fsync(stream.fileno())
        os.replace(staged, path)
    finally:
        if staged is not None and staged.exists():
            staged.unlink()


def _partition_records(records, limit):
    parts, current = [], []
    for row in records:
        candidate = [*current, row]
        if len(_json_bytes({"SchemaVersion": 1, "Records": candidate})) > limit:
            if not current:
                raise ValueError("One acceptance record exceeds the record-file byte limit")
            parts.append(current)
            current = [row]
            if len(_json_bytes({"SchemaVersion": 1, "Records": current})) > limit:
                raise ValueError("One acceptance record exceeds the record-file byte limit")
        else:
            current = candidate
    if current:
        parts.append(current)
    return parts


def _sharded_manifest(path, ledger, previous=None, limit=MAX_RECORD_FILE_BYTES):
    if type(limit) is not int or not 0 < limit <= MAX_RECORD_FILE_BYTES:
        raise ValueError("Record-file limit must be positive and at most128KiB")
    _record_identities(ledger["Records"])
    files, tail = [], ledger["Records"]
    if previous and previous.get("RecordFiles"):
        files = list(previous["RecordFiles"][:-1])
        tail = tail[sum(entry["Count"] for entry in files):]
    for rows in _partition_records(tail, limit):
        payload = _json_bytes({"SchemaVersion": 1, "Records": rows})
        sha256 = hashlib.sha256(payload).hexdigest()
        index = len(files) + 1
        name = f"{path.stem}.records/records-{index:06d}-{sha256}.json"
        shard = _shard_path(path, name, index, sha256)
        if shard.exists():
            if shard.read_bytes() != payload:
                raise ValueError(f"Existing content-addressed shard differs: {name}")
        else:
            _atomic_bytes(shard, payload)
        files.append({"Path": name, "Count": len(rows), "Bytes": len(payload), "Sha256": sha256})
    manifest = {name: value for name, value in ledger.items() if name not in ("Records", "RecordFiles", "RecordCount", "RecordFileMaxBytes")}
    manifest.update(SchemaVersion=2, RecordCount=len(ledger["Records"]), RecordFileMaxBytes=limit, RecordFiles=files)
    return manifest


def save_ledger(path: Path, ledger, *, expected_sha256):
    """Append records/update metadata without replacing any saved record.

    Writers serialize through one exclusive file lock; an optimistic digest
    also refuses callers whose source manifest was changed outside this tool.
    Schema2 stages immutable tail files before atomically replacing the index.
    """
    path = Path(path)
    with _ledger_lock(path):
        if digest(path) != expected_sha256:
            raise ValueError("Ledger changed since it was loaded; reload before writing")
        previous = load_ledger(path)
        if ledger.get("SchemaVersion") != previous["SchemaVersion"]:
            raise ValueError("Schema changes require the explicit migration command")
        records = ledger["Records"]
        if len(records) < len(previous["Records"]) or records[:len(previous["Records"])] != previous["Records"]:
            raise ValueError("Saved ledger records are append-only; preserve all historical records")
        audits, previous_audits = _validate_verification_audits(ledger), _validate_verification_audits(previous)
        if len(audits) < len(previous_audits) or audits[:len(previous_audits)] != previous_audits:
            raise ValueError("Saved verification audits are append-only; preserve their exact historical prefix")
        _record_identities(records)
        if previous["SchemaVersion"] == 2:
            output = _sharded_manifest(path, ledger, previous, previous["RecordFileMaxBytes"])
        else:
            output = ledger
        payload = _json_bytes(output)
        if len(payload) > MAX_MANIFEST_BYTES:
            raise ValueError("Ledger index exceeds512KiB; explicitly migrate Schema1 before appending")
        if digest(path) != expected_sha256:
            raise ValueError("Ledger changed before index commit; staged shards are not authoritative")
        _atomic_bytes(path, payload)


def migrate(args):
    path = args.ledger
    with _ledger_lock(path):
        original = path.read_bytes()
        ledger = load_ledger(path)
        if ledger["SchemaVersion"] != 1:
            raise ValueError("Explicit migration requires Schema1; existing Schema2 is left untouched")
        validate_ledger(ledger, read(args.inventory))
        backup = args.backup.resolve()
        if not backup.is_relative_to((ROOT / "work/tmp").resolve()):
            raise ValueError("The exact premigration canonical copy must stay under work/tmp")
        backup.parent.mkdir(parents=True, exist_ok=True)
        with backup.open("xb") as stream:
            stream.write(original)
            stream.flush()
            os.fsync(stream.fileno())
        manifest = _sharded_manifest(path, ledger, limit=args.max_shard_bytes)
        payload = _json_bytes(manifest)
        if len(payload) > MAX_MANIFEST_BYTES or path.read_bytes() != original:
            raise ValueError("Ledger changed or manifest is oversized before migration commit")
        _atomic_bytes(path, payload)
    migrated = load_ledger(path)
    if migrated["Records"] != ledger["Records"]:
        raise ValueError("Migrated record roundtrip differs")
    print(json.dumps({"SchemaVersion": 2, "Records": len(migrated["Records"]),
                      "RecordFiles": len(migrated["RecordFiles"]), "Ledger": relative(path),
                      "PremigrationCopy": relative(backup), "PremigrationSha256": hashlib.sha256(original).hexdigest(),
                      "ManifestSha256": digest(path)}, ensure_ascii=False))


def ordinary_context_keys(inventory):
    return {key(p["ClassMask"], branch, s["SkillId"])
            for p in inventory["Classes"] for s in p["Skills"] for branch in (0, 1)
            if s["Classification"] != "non-panel-source-unclassified"}


def _linked_roots(raw):
    if not raw:
        return []
    values = raw.split(";")
    if any(not re.fullmatch(r"[0-9]+", value) or not 0 < int(value) <= 0xFFFFFFFF for value in values):
        raise ValueError("Linked source has an invalid original root-effect vector")
    roots = list(map(int, values))
    if len(set(roots)) != len(roots):
        raise ValueError("Linked source repeats a root-effect ID")
    return roots


def _linked_tokens(raw):
    match = re.fullmatch(r"([0-9]+)\$([0-9]+)\$([01])", raw)
    if match is None or not all(0 < int(match[index]) <= 0xFFFF for index in (1, 2)):
        raise ValueError(f"Linked source has an unqualified original compound: {raw!r}")
    return int(match[1]), int(match[2]), int(match[3])


def _linked_family(parent, child, control):
    """Static candidate classification only; reviewers still qualify the full runtime family."""
    mapped = child.get("Catalog", {})
    if mapped.get("Available") is not True:
        return "unresolved-linked-family"
    mode, shape = mapped.get("TargetMode"), mapped.get("AreaShapeMode")
    if control == 1:
        return "current-explicit-linked-target-anchor"
    if mode == 4 and shape == 11:
        return "current-explicit-linked-orbit"
    if mode == 4 and shape == 1:
        return ("current-explicit-linked-impact-projectile" if parent["RawFields"][28] == "2"
                else "current-explicit-linked-directional-projectile")
    if mode == 1 and shape == 0 and mapped.get("AnimationSelector") == 0:
        damage = mapped.get("Damage", {})
        if all(damage.get(name) == 0 for name in ("AttackOffset", "Damage", "AttrPlus", "AttrPlusRate")):
            return "current-explicit-linked-self-command"
    if mode == 4 and shape == 13:
        return "current-explicit-linked-radial"
    if shape == 14:
        return "current-explicit-linked-ground-field"
    return "unresolved-linked-family"


def legal_linked_seeds(profession, branch):
    """Existing branch registrations plus bidirectionally recorded controller choices.

    A temporary choice remains conditional. This source inventory does not prove
    that the retained actor currently owns its temporary native registration.
    Road-only and unknown sources do not become branch registrations here.
    """
    own = {row["SkillId"]: row for row in profession["Skills"]}
    seeds = branch.get("EffectiveRegistrationCandidates", [])
    if (not isinstance(seeds, list) or any(type(value) is not int or not 0 < value <= 0xFFFF for value in seeds)
            or len(set(seeds)) != len(seeds)):
        raise ValueError("Legal linked parent set must be unique original skill IDs")
    swaps = {row["From"] for row in branch.get("Swaps", [])}
    if any(seed not in own or seed in swaps for seed in seeds):
        raise ValueError("Legal linked parent is absent or replaced")
    legal = {sid: [] for sid in seeds}
    for _ in range(MAX_LINKED_DEPTH):
        discovered = False
        for parent in sorted(legal):
            choices = own[parent].get("ControllerChoices", [])
            if not isinstance(choices, list) or any(type(value) is not int or not 0 < value <= 0xFFFF for value in choices):
                raise ValueError("Controller choice source must retain original skill IDs")
            for child in choices:
                if child not in own or parent not in own[child].get("ControllerParents", []):
                    raise ValueError("Controller choice lacks its bidirectional current source")
                if child in swaps:
                    continue
                if child not in legal:
                    legal[child], discovered = [parent], True
                elif child not in seeds and parent not in legal[child]:
                    legal[child].append(parent)
        if not discovered:
            return {sid: sorted(parents) for sid, parents in legal.items()}
    raise ValueError("Controller source graph exceeds the bounded legal seed depth")


def derive_linked_contexts(inventory, definitions):
    """Derive exact owner/branch/child keys from the existing legal parents, never grants."""
    if not isinstance(definitions, list) or len(definitions) > MAX_LINKED_DEFINITIONS:
        raise ValueError("LinkedDefinitions must be an explicit bounded array")
    source = next((row for row in inventory["Sources"] if row["Name"] == "C_Spell.ini"), None)
    if source is None:
        raise ValueError("Linked projection needs the original C_Spell source identity")
    by_id = {}
    for definition in definitions:
        sid, fields = definition.get("SkillId"), definition.get("RawFields")
        if (type(sid) is not int or not 0 < sid <= 0xFFFF or sid in by_id
                or not isinstance(fields, list) or len(fields) != 87 or any(not isinstance(v, str) for v in fields)
                or fields[0] != str(sid) or definition.get("ClientKey") != str(sid)
                or type(definition.get("SourceRow")) is not int or definition["SourceRow"] <= 0
                or definition.get("SourceSha256") != source["Sha256"]
                or type(definition.get("ShapeFormulaKey")) is not int or not 0 < definition["ShapeFormulaKey"] <= 0xFFFF
                or not isinstance(definition.get("Name"), str)):
            raise ValueError(f"Linked definition lacks exact original identity/layout: {sid!r}")
        _linked_roots(fields[62])
        by_id[sid] = definition
    contexts = {}
    for profession in inventory["Classes"]:
        mask = profession["ClassMask"]
        own = {row["SkillId"]: row for row in profession["Skills"]}
        for branch in profession["Branches"]:
            if branch.get("Qualified") is not True:
                continue
            side = branch["Branch"]
            if type(side) is not int or side not in (0, 1):
                raise ValueError("Linked projection has an invalid legal branch")
            seeds = legal_linked_seeds(profession, branch)
            for seed in sorted(seeds):
                row = own.get(seed)
                if not row.get("LinkedRaw"):
                    continue
                if seed not in by_id or by_id[seed]["RawFields"][52] != row["LinkedRaw"]:
                    raise ValueError(f"Linked parent differs from original inventory: {mask}/{side}/{seed}")
                if by_id[seed]["RawFields"][33] not in ("0", str(mask)):
                    raise ValueError("Linked seed belongs to another profession")

                def visit(parent_id, path):
                    if len(path) >= MAX_LINKED_DEPTH:
                        raise ValueError(f"Linked graph exceeds depth{MAX_LINKED_DEPTH}: {path}")
                    parent = by_id.get(parent_id)
                    if parent is None:
                        raise ValueError(f"Linked graph omitted a source definition: {parent_id}")
                    raw = parent["RawFields"][52]
                    if not raw:
                        return
                    child_id, limit, control = _linked_tokens(raw)
                    if child_id in path:
                        raise ValueError(f"Linked graph cycle: {path + [child_id]}")
                    child = by_id.get(child_id)
                    if child is None:
                        raise ValueError(f"Linked graph omitted a child definition: {child_id}")
                    row_key = key(mask, side, child_id)
                    route = {"SeedSkillId": seed, "ParentSkillId": parent_id, "ChildSkillId": child_id,
                             "SeedInputKind": "conditional-granted-input" if seeds[seed] else "branch-registration",
                             "SeedControllerParentSkillIds": seeds[seed],
                             "SkillPath": path + [child_id], "RawLink": raw, "MaximumTriggers": limit,
                             "Control": control, "ParentRootEffectIds": _linked_roots(parent["RawFields"][62]),
                             "ChildRootEffectIds": _linked_roots(child["RawFields"][62]),
                             "FamilyCandidate": _linked_family(parent, child, control),
                             "ShapeFormulaKey": child["ShapeFormulaKey"]}
                    context = contexts.setdefault(row_key, {"Key": row_key, "OwnerClassMask": mask,
                        "Branch": side, "ChildSkillId": child_id, "SkillId": child_id, "Name": child["Name"],
                        "RawClassMask": child["RawFields"][33], "DirectInput": False, "Sources": []})
                    if route not in context["Sources"]:
                        context["Sources"].append(route)
                    if len(contexts) > MAX_LINKED_CONTEXTS:
                        raise ValueError("Linked context budget exceeded")
                    visit(child_id, path + [child_id])

                visit(seed, [seed])
    return [contexts[value] for value in sorted(contexts,
            key=lambda value: tuple(map(int, value.split(":"))))]


def _legacy_linked_contexts(inventory):
    if not any(name in inventory for name in ("LinkedContextSchemaVersion", "LinkedDefinitions", "LinkedContexts", "LinkedContextSource")):
        return {}
    if inventory.get("LinkedContextSchemaVersion") != 1:
        raise ValueError("Unsupported linked-context schema")
    origin = inventory.get("LinkedContextSource", {})
    if (origin.get("GameSha256") != inventory["GameSha256"]
            or origin.get("PackageIndexSha256") != inventory["PackageIndexSha256"]
            or any(not re.fullmatch(r"[0-9a-fA-F]{64}", str(origin.get(name, "")))
                   for name in ("InputInventorySha256", "CatalogEvidenceSha256", "CoreSha256"))):
        raise ValueError("Linked context source identity is incomplete or mismatched")
    originals = {}
    for path_name, hash_name in (("InputInventory", "InputInventorySha256"), ("CatalogEvidence", "CatalogEvidenceSha256")):
        value = origin.get(path_name)
        if not isinstance(value, str) or not value or Path(value).is_absolute():
            raise ValueError("Linked context source needs canonical workspace-relative evidence paths")
        path = evidence_path(value)
        if relative(path) != value or digest(path).lower() != origin[hash_name].lower():
            raise ValueError("Linked context original evidence identity changed")
        originals[path_name] = read(path)
    baseline, evidence = originals["InputInventory"], originals["CatalogEvidence"]
    unchanged = {name: value for name, value in inventory.items() if name not in LINKED_INVENTORY_FIELDS | TIER_FIELDS}
    if (baseline != unchanged or evidence.get("SchemaVersion") != 1
            or evidence.get("InventorySha256") != origin["InputInventorySha256"]
            or str(evidence.get("CoreSha256", "")).lower() != origin["CoreSha256"].lower()
            or evidence.get("GameSha256") != inventory["GameSha256"]
            or evidence.get("PackageIndexSha256") != inventory["PackageIndexSha256"]
            or evidence.get("SpellSource") != next(row for row in baseline["Sources"] if row["Name"] == "C_Spell.ini")
            or evidence.get("LinkedDefinitions") != inventory.get("LinkedDefinitions")):
        raise ValueError("Linked projection changed its immutable original inventory or Catalog definitions")
    expected = derive_linked_contexts(inventory, inventory.get("LinkedDefinitions"))
    if inventory.get("LinkedContexts") != expected:
        raise ValueError("Linked contexts differ from the complete legal parent closure")
    return {row["Key"]: row for row in expected}


def linked_contexts(inventory):
    """Effective source registry; original LinkedContexts/Classes stay immutable.

    Duplicate legacy routes keep their exact old shape for historical reviews.
    New tier-only routes retain their level bounds and candidate-family label.
    No route union is authority for a native invocation's actual level.
    """
    original = _legacy_linked_contexts(inventory)
    tiers = tier_data(inventory, ROOT)
    if tiers is None:
        return original
    result = copy.deepcopy(original)
    identity_fields = ("SeedSkillId", "ParentSkillId", "ChildSkillId", "SkillPath", "RawLink",
                       "Control", "ParentRootEffectIds", "ChildRootEffectIds", "FamilyCandidate")
    for row_key, context in normalized_linked(tiers).items():
        current = result.setdefault(row_key, {**context, "Sources": []})
        for route in context["Sources"]:
            # A static tier nomination must not duplicate an already qualified
            # route and make historical reviewers' exact-one matching ambiguous.
            if not any(all(old.get(k) == route.get(k) for k in identity_fields) for old in current["Sources"]):
                current["Sources"].append(route)
    return result


class ContextKeys(set):
    """A normal key set carrying the source boundary for callers of validate_record."""
    def __init__(self, ordinary, linked, inventory=None):
        super().__init__(ordinary | set(linked))
        self.ordinary = ordinary
        self.linked = linked
        self.inventory = inventory
        self.prior_records = []


def _ordinary_validation_keys(inventory):
    ordinary = ordinary_context_keys(inventory)
    tiers = tier_data(inventory, ROOT)
    if tiers:
        # A raw old panel row does not turn an exclusively linked child into
        # a manually registered input merely because its Key already existed.
        ordinary -= set(tiers["Linked"]) - set(tiers["Registrations"])
        ordinary |= set(tiers["Registrations"])
    return ordinary


def context_keys(inventory):
    return ContextKeys(_ordinary_validation_keys(inventory), linked_contexts(inventory), inventory)


def evidence_path(value):
    path = (ROOT / value).resolve()
    if not path.is_relative_to(ROOT):
        raise ValueError("Evidence must stay inside this workspace")
    return path


def _validate_verification_audits(ledger):
    """Bind supplementary read-only audits without adding acceptance records."""
    audits = ledger.get("VerificationAudits", [])
    if not isinstance(audits, list):
        raise ValueError("VerificationAudits must be an explicit array")
    seen = set()
    for entry in audits:
        if not isinstance(entry, dict) or set(entry) != {"Path", "Sha256"}:
            raise ValueError("Each verification audit requires its exact Path and Sha256")
        value, sha256 = entry["Path"], entry["Sha256"]
        if (not isinstance(value, str) or not value or Path(value).is_absolute()
                or not isinstance(sha256, str) or not re.fullmatch(r"[0-9a-fA-F]{64}", sha256)):
            raise ValueError("Verification audit needs a workspace-relative path and legal SHA256")
        path = evidence_path(value)
        if value != relative(path) or path in seen:
            raise ValueError("Verification audit paths must be unique canonical workspace-relative paths")
        seen.add(path)
        if digest(path).lower() != sha256.lower():
            raise ValueError(f"Verification audit hash changed: {value}")
    return audits


def _validate_ground_field_record(row, known, saved):
    """Require a complete formal typed review, not static TierLinked membership.

    This binds the independent review's original sources and audited lifecycle
    to the exact already-recorded parent. It does not rerun a native input or
    promote a candidate graph, an observed rank or a partial field window.
    """
    def require(value, message):
        if not value:
            raise ValueError('Ground-field acceptance: ' + message)

    def number(value):
        require(type(value) in (str, int, float, Decimal), 'missing typed finite timing/value')
        try:
            result = Decimal(str(value))
        except InvalidOperation as error:
            raise ValueError('Ground-field acceptance: invalid finite timing/value') from error
        require(result.is_finite(), 'nonfinite timing/value')
        return result

    def near(a, b):
        return abs(number(a) - number(b)) <= Decimal('0.000002')

    def raw_frame(frame, opcode):
        require(isinstance(frame, dict) and frame.get('Opcode') == opcode and type(frame.get('At')) is int,
                'missing exact native frame/opcode/clock')
        raw = bytes.fromhex(frame['Hex'])
        require(len(raw) >= 2 and struct.unpack_from('<H', raw)[0] == opcode, 'raw native opcode differs')
        return raw

    def u32(raw, offset):
        return struct.unpack_from('<I', raw, offset)[0]

    def integer(value):
        return type(value) is int and value > 0

    def source_token(value):
        require(isinstance(value, str), 'missing actor incarnation')
        token = uuid.UUID(value)
        require(token.int != 0, 'empty actor incarnation')
        return token

    inventory = getattr(known, 'inventory', None)
    require(inventory is not None, 'immutable tier inventory is required')
    source = row['TriggerSource']
    parent, child = source['ParentSkillId'], source['ChildSkillId']
    require(source.get('SeedSkillId') == parent and source.get('SkillPath') == [parent, child],
            'explicit separate seed/parent/child route is required')
    require(not any(k in source for k in ('CarrierEffectId', 'RootEffectId', 'EffectPath')),
            'legacy carrier/single-root paths cannot substitute for separate root vectors')
    require(row['Facts'].get('PositiveNativeRegistration') is False, 'child registration must not be inferred')
    for fact in ('CompleteGroundFieldLifetime', 'NaturalExpiredRetirement', 'ExactGroundFieldNativeVisual', 'WholeChildStreamBijection'):
        require(row['Facts'].get(fact) is True, 'missing independent fact ' + fact)
    if saved:
        review_path = evidence_path(row['Review']['Path'])
        require(digest(review_path).lower() == row['Review']['Sha256'].lower(), 'saved formal review hash changed')
        reviewed = read(review_path)
    else:
        pending = getattr(known, 'pending_review', None)
        require(pending is not None, 'formal review document must be supplied by record(), not static facts')
        review_path, reviewed = pending
        review_path = Path(review_path).resolve()
        require(read(review_path) == reviewed, 'pending formal review changed')
    require(reviewed.get('Status') == 'proven' and len(reviewed.get('Records', [])) == 1,
            'formal reviewer must produce exactly one proven record')
    comparable = {k:v for k,v in row.items() if k not in ('Review', 'EvidenceHashes')}
    require(reviewed['Records'][0] == comparable, 'record differs from exact formal reviewed output')
    hashes = reviewed.get('OriginalHashes')
    require(isinstance(hashes, dict) and hashes, 'complete original source hashes are required')
    for value, expected in hashes.items():
        path = evidence_path(value)
        require(relative(path) == value and isinstance(expected, str) and re.fullmatch(r'[0-9a-f]{64}', expected)
                and digest(path) == expected, 'original source hash changed: ' + value)
    require(row['Evidence'] == list(hashes) + [relative(review_path)], 'evidence does not bind all originals and this review')
    contract = reviewed.get('GroundFieldContract', {})
    require(contract.get('SchemaVersion') == 1 and contract.get('Kind') == 'typed-linked-ground-field-lifetime',
            'formal typed lifetime contract is absent')
    documents, paths = {}, {}
    for label in ('ParentReview', 'Catalog', 'Sources', 'Inventory', 'Input', 'Admission', 'Release', 'Wrapper'):
        bound = contract.get(label, {})
        require(set(bound) == {'Path', 'Sha256'} and hashes.get(bound.get('Path')) == bound.get('Sha256'),
                'contract lacks exact original binding ' + label)
        paths[label] = evidence_path(bound['Path'])
        documents[label] = read(paths[label])
    require(documents['Inventory'] == inventory, 'formal review used another inventory')
    wrapper, catalog, actual, parent_review, release, admission = (documents[k] for k in
        ('Wrapper', 'Catalog', 'Sources', 'ParentReview', 'Release', 'Admission'))
    data = documents['Input'].get('NativeInput', documents['Input'])
    actor = data.get('Receipt', {}).get('Character')
    require(integer(actor) and wrapper.get('ExitCode') == 0 and row['Batch'] == 'skill-release-' + wrapper['Run'],
            'actual retained run/owner/batch differs')
    require(all(paths[k].parent == paths['Wrapper'].parent for k in ('Sources','Input','Admission','Release')),
            'original native documents belong to different runs')
    require(actual['Profile']['ClassMask'] == row['ClassMask']
            and actual['Profile']['WeaponExpert']['SelectedBranch'] == wrapper['Branch'] == row['Branch'],
            'actual source profession/branch differs')
    qualified = linked_qualification(inventory, actual, parent, child, ROOT, seed=parent)
    require(reviewed.get('TierLinkedQualification') == qualified, 'actual selected-level linked qualification differs')
    exact_routes = [r for r in qualified['Routes'] if r['SeedSkillId'] == r['ParentSkillId'] == parent
        and r['ChildSkillId'] == child and r['SkillPath'] == [parent,child] and r['Control'] == 0
        and r['RawLink'] == source['RawLink'] and r['ParentRootEffectIds'] == source['ParentRootEffectIds']
        and r['ChildRootEffectIds'] == source['ChildRootEffectIds']]
    require(exact_routes, 'actual tier seed/parent/child/root path differs')
    parent_rows = parent_review.get('Records', [])
    require(len(parent_rows) == 1, 'one independent parent review is required')
    prior = [r for r in known.prior_records if r['ClassMask'] == row['ClassMask'] and r['Branch'] == row['Branch']
             and r['SkillId'] == parent and r['Status'] == '已通过' and r['Counted'] is True
             and all(r['Facts'].get(k) is True for k in PASS_FACTS + ('PositiveNativeRegistration',))]
    require(prior, 'this parent Key must already have a passed ledger record before the child')
    # A new complete child window can reuse the already-passed parent Key.
    # Its actual parent input still needs its own exact same-run independent
    # review; recording that parent green a second time is not required.
    actual_parent = parent_rows[0]
    require(actual_parent['ClassMask'] == row['ClassMask'] and actual_parent['Branch'] == row['Branch']
            and actual_parent['SkillId'] == parent and actual_parent['Batch'] == row['Batch']
            and actual_parent['Status'] == '已通过' and actual_parent['Counted'] is True,
            'independent actual parent review belongs to another owner/branch/skill/run')
    validate_record(actual_parent, known)
    expected_registration = native_qualification(inventory,actual,parent,ROOT)
    require(actual_parent.get('RegistrationQualification') == expected_registration
            and parent_review['Audit'].get('RegistrationQualification') == expected_registration,
            'same-run actual parent source/level review differs')
    require(all(parent_rows[0]['Facts'].get(k) is True for k in PASS_FACTS + ('PositiveNativeRegistration',))
            and contract['Sources']['Path'] in parent_rows[0]['Evidence'], 'parent source/positive registration proof differs')
    require(catalog.get('StaticOnly') is False and catalog.get('CurrentPublicGroundFieldQualified') is True
            and catalog.get('CompleteChildGraphsQualified') is True
            and catalog.get('ParentReviewSha256', '').lower() == contract['ParentReview']['Sha256']
            and catalog.get('CoreSha256', '').lower() == wrapper.get('Core', '').lower(),
            'static nomination, unqualified graph, parent hash or actual Core is not a formal typed proof')
    for field in ('GameSha256','PackageIndexSha256'):
        require(catalog.get(field) == inventory[field], 'current client source identity differs')
    p, ch = catalog['Parent'], catalog['Child']
    require(p['Skill'] == parent and ch['Skill'] == child and p['EffectIds'] == source['ParentRootEffectIds']
            and ch['EffectIds'] == source['ChildRootEffectIds'] and p['RawFields'][52] == source['RawLink']
            and len(p['RawFields']) == len(ch['RawFields']) == 87
            and _linked_roots(p['RawFields'][62]) == p['EffectIds'] and _linked_roots(ch['RawFields'][62]) == ch['EffectIds']
            and ch['Kind'] in (2,18) and ch['TargetMode'] in (4,5)
            and ch['TargetMode'] == int(ch['RawFields'][32]) and ch['AreaShapeMode'] == 14
            and ch['AnimationSelector'] == 0, 'exact current typed field source/shape/roots differ')
    metadata = {s['Name']:s for s in catalog['SourceInfo']}
    require(p['SpellSha256'] == ch['SpellSha256'] == metadata['C_Spell.ini']['Sha256']
            and p['FormulaSha256'] == ch['FormulaSha256'] == metadata['C_SpellFormula.ini']['Sha256'],
            'current spell/formula hashes differ')
    for original in inventory['Sources']:
        if original['Name'] in metadata:
            require(all(metadata[original['Name']][k] == original[k] for k in ('Version','ColumnCount','Sha256','ResourceHash')),
                    'original source metadata differs')
    tools = reviewed.get('ReviewTools', {}).get('Sources')
    require(isinstance(tools, list) and tools, 'frozen executed reviewer/dependency provenance is absent')
    tool_by_original = {}
    for item in tools:
        require(item['FrozenSource'] in hashes and hashes[item['FrozenSource']] == item['Sha256']
                and item['FrozenSource'].startswith('work/tmp/linked-ground-field-review-tools/')
                and item['OriginalSource'] not in tool_by_original, 'frozen executed dependency identity differs')
        tool_by_original[item['OriginalSource']] = item
    for name in ('review_linked_ground_field_skill_release.py', 'review_native_skill_release.py',
                 'review_linked_self_command_skill_release.py', 'skill_release_acceptance.py', 'skill_release_tiers.py',
                 'export_linked_ground_field_acceptance_catalog.ps1'):
        require('scripts/dev/' + name in tool_by_original, 'missing frozen executed/public dependency ' + name)
    require(catalog['HelperSha256'].lower() == tool_by_original['scripts/dev/export_linked_ground_field_acceptance_catalog.ps1']['Sha256'],
            'typed Catalog helper differs from frozen source')
    core_path = Path(catalog['CorePath'])
    core_path = core_path.resolve() if core_path.is_absolute() else evidence_path(catalog['CorePath'])
    require(core_path.is_relative_to(ROOT) and hashes.get(relative(core_path)) == catalog['CoreSha256'].lower(),
            'actual typed Core bytes are unbound')
    audit = reviewed.get('Audit', {})
    frequency = reviewed.get('QpcFrequency')
    require(integer(frequency) and audit.get('WholeChildStreamBijection') is True
            and audit.get('Release') == release == parent_review['Audit']['Release'], 'QPC/full stream/exact release audit differs')
    require(release.get('Confirmed') is True and release.get('Retained') is True and release['Owner']['OwnerPresent'] is False
            and release['Owner']['LeaseUntilUtcMs'] == 0 and admission['Before']['OwnerPresent'] is False
            and admission['After']['OwnerPresent'] is True
            and release['Owner']['OwnerEpoch'] == admission['After']['OwnerEpoch'] == admission['Before']['OwnerEpoch'] + 1
            and release['Owner']['AssetVersion'] >= admission['After']['AssetVersion'], 'normal exact Confirmed owner release is absent')
    trigger = audit['Parent']
    require(trigger['Skill'] == parent and integer(trigger['Rank']) and integer(trigger['Cast'])
            and trigger['Request'] == parent_review['Audit']['Request'] and trigger['Action'] == parent_review['Audit']['Actions'][0]
            and trigger['ActualEndAt'] == parent_review['Audit']['ActualEndAt'] == data['ReleaseObservation']['EndedAt'],
            'exact parent positive input/full release audit differs')
    require(data['Receipt']['Skill'] == parent and data['Plan']['Skill'] == parent, 'actual input is not the exact parent')
    period, lifetime = number(catalog['GroundField']['PeriodSeconds']), number(catalog['GroundField']['LifetimeSeconds'])
    require(0 < period <= lifetime and near(period, number(ch['RawFields'][47])/10)
            and near(lifetime, number(ch['RawFields'][48])/10), 'actual period/lifetime differs from original typed mapping')
    fields, cuts = audit.get('Fields'), audit.get('CommittedCuts')
    require(isinstance(fields, list) and fields and isinstance(cuts,list) and cuts
            and len({f['FieldKey'] for f in fields}) == len(fields), 'complete actual fields/cuts are absent or repeated')
    focused = data['Frames']
    focused_identities = Counter((f['Opcode'],f['Hex'].upper()) for f in focused
        if trigger['Request']['At'] <= f['At'] <= trigger['ActualEndAt'])
    required_native, original_cuts, lifecycle_lines = [], [], []
    source_incarnations = set()
    for field in fields:
        events = [field['Created']] + field['Cuts'] + [field['Retired']]
        born, retired = field['Created']['Value'], field['Retired']['Value']
        require(born['Phase'] == 'created' and retired['Phase'] == 'retired' and retired['Reason'] == 'expired'
                and field['Cuts'] and born['FieldKey'] == retired['FieldKey'] == field['FieldKey'], 'field creation/natural expiry differs')
        require(trigger['Action']['At'] <= born['StopwatchAt'] <= retired['StopwatchAt'] <= trigger['ActualEndAt']
                and trigger['ActualEndAt'] - retired['StopwatchAt'] >= frequency*1500//1000
                and number(field['PostRetirementMilliseconds']) >= 1500, 'complete natural expiry plus1500ms tail is absent')
        next_at = number(born['BornAt'])
        require(near(number(born['ExpiresAt'])-next_at,lifetime), 'full finite source lifetime is absent')
        for event in events:
            value = event['Value']
            require(value['Source'] == actor and value['SourceAlive'] is True and value['ParentSkill'] == parent
                    and value['ParentCast'] == trigger['Cast'] and value['ChildSkill'] == child
                    and value['FieldKey'] == field['FieldKey'] and value['StopwatchFrequency'] == frequency
                    and near(value['Period'],period) and near(value['Lifetime'],lifetime), 'lifecycle source/cast/period identity differs')
            source_incarnations.add(source_token(value['SourceIncarnation']))
            match = re.fullmatch(r'\[([^]]+)\] linked ground field lifecycle: (.+)',event['Line'])
            require(match and match[1] == event['Utc'] and json.loads(match[2]) == value, 'lifecycle value differs from exact raw Map line')
            lifecycle_lines.append(event['Line'])
        for event in field['Cuts']:
            value = event['Value']
            elapsed = number(value['Elapsed'])
            require(value['Phase'] == 'cut-committed' and value['Reason'] is None and value['Cuts']
                    and near(value['NextAt'],next_at) and next_at <= elapsed < number(born['ExpiresAt'])
                    and elapsed-next_at < period, 'incomplete or invalid successful period cut')
            for hit in value['Cuts']:
                source_token(hit['TargetIncarnation'])
                require(hit['ChildRootEffects'] == source['ChildRootEffectIds'] and type(hit['Damage']) is int
                        and hit['Outcome'] in ('Miss','Hit','Critical') and hit['BeforeHp']-hit['AfterHp'] == hit['Damage']
                        and ((hit['Outcome']=='Miss' and hit['Damage']==0)
                             or (hit['Outcome']!='Miss' and hit['Damage']>0))
                        and hit['AfterHp'] > 0, 'cut root/incarnation/outcome/actual HP change differs')
                original_cuts.append({'FieldKey':field['FieldKey'],'Elapsed':value['Elapsed'],
                    'CommittedAt':value['StopwatchAt'],**hit})
            next_at = elapsed+period
        require(next_at >= number(born['ExpiresAt']) and near(retired['NextAt'],next_at)
                and 0 <= number(retired['Elapsed'])-number(retired['ExpiresAt']) < period, 'last eligible period/natural expiry is missing')
        native = field['NativeField']
        raw = raw_frame(native,35255)
        require(len(raw) == 45 and u32(raw,2) == field['FieldKey'] and struct.unpack_from('<H',raw,6)[0] == child
                and u32(raw,8) == actor and born['StopwatchAt'] <= native['At'] < retired['StopwatchAt'],
                'actual native field key/child/source/window differs')
        required_native.append((35255,native['Hex'].upper()))
    require(len(source_incarnations) == 1 and len(lifecycle_lines) == len(set(lifecycle_lines)), 'source incarnation/field events are ambiguous')
    original_cuts.sort(key=lambda v:(v['CommittedAt'],v['Target']))
    require([{k:v for k,v in cut.items() if k != 'NativeResult'} for cut in cuts] == original_cuts,
            'committed cuts differ from complete raw period sequence')
    positive_cuts = [c for c in cuts if c['Outcome'] != 'Miss' and c['Damage'] > 0]
    require(positive_cuts and audit['ChildCutCount'] == len(cuts)
            and audit['ChildMissCount'] == sum(c['Outcome']=='Miss' for c in cuts)
            and audit['ChildPositiveCount'] == len(positive_cuts)
            and audit['ChildPositiveSum'] == sum(c['Damage'] for c in positive_cuts),
            'child cut/miss/positive counters differ from actual complete cuts')
    child_damage = Counter()
    for cut in cuts:
        native = cut['NativeResult']
        raw = raw_frame(native,8941)
        flags = u32(raw,16)
        valid_outcome = flags == 8 if cut['Outcome']=='Miss' else (
            bool(flags&1) and not flags&(8|512) and bool(flags&256)==(cut['Outcome']=='Critical'))
        require(len(raw) == 26 and struct.unpack_from('<H',raw,2)[0] == child and u32(raw,4) == cut['Target']
                and u32(raw,8) == actor and struct.unpack_from('<i',raw,12)[0] == cut['Damage']
                and valid_outcome
                and cut['CommittedAt'] <= native['At'] <= cut['CommittedAt']+int(period*frequency),
                'exact committed cut/native result differs')
        require(any(f == native for f in focused), 'audited native result is absent from focused original')
        required_native.append((8941,native['Hex'].upper()))
        child_damage[str(cut['Target'])] += cut['Damage']
    root_frames = audit.get('NativeChildRootFrames')
    require(isinstance(root_frames,list) and root_frames, 'actual child root/native-source publications are absent')
    for native in root_frames:
        raw = raw_frame(native,17501)
        require(len(raw) in (34,38) and u32(raw,6) in source['ChildRootEffectIds'] and u32(raw,25) > 0
                and any(f == native for f in focused), 'actual child target/root/native-source publication differs')
    direct, native_hp, effect_hp = (audit.get(k) for k in ('DirectOwnSpellDamageByTarget','NativeHpDeltaByTarget','EffectHpDeltaByTarget'))
    require(all(isinstance(v,dict) for v in (direct,native_hp,effect_hp)), 'independent native HP channels are absent')
    before = {str(t['Actor']):t for t in data['HostileGeometryBeforeInput']['Targets']}
    after = {str(t['Actor']):t for t in data['HostileGeometryAfterObservation']['Targets']}
    require(before.keys() == after.keys() and child_damage, 'actual stationary HP endpoints differ')
    for target, initial in before.items():
        require(initial['Hp'] > after[target]['Hp'] > 0 and direct.get(target,0) >= child_damage[target]
                and native_hp.get(target,0) == -direct.get(target,0)
                and after[target]['Hp']-initial['Hp'] == native_hp.get(target,0)+effect_hp.get(target,0),
                'actual parent/child/native/effect HP channels do not close')
    related = lambda op,raw: (op == 35255 and len(raw)>=8 and struct.unpack_from('<H',raw,6)[0] == child
                             or op == 8941 and len(raw)>=4 and struct.unpack_from('<H',raw,2)[0] == child)
    focused_related = Counter((op,h) for (op,h),count in focused_identities.items()
        if related(op,bytes.fromhex(h)) for _ in range(count))
    require(focused_related == Counter(required_native), 'whole focused child/field audit is not bijective')
    whole_path = paths['Wrapper'].parent/'frames.json'
    require(relative(whole_path) in hashes, 'whole original native stream is unbound')
    began_utc = dt.datetime.fromisoformat(trigger['Request']['Utc'].replace('Z','+00:00'))
    ended_utc = dt.datetime.fromisoformat(data['ReleaseObservation']['EndedUtc'].replace('Z','+00:00'))
    whole_related = Counter((f['Id'],f['Hex'].upper()) for f in read(whole_path)
        if f['Character'] == actor and began_utc <= dt.datetime.fromisoformat(f['Utc'].replace('Z','+00:00')) <= ended_utc
        and related(f['Id'],bytes.fromhex(f['Hex'])))
    require(whole_related == focused_related, 'whole/focused child field/result stream is not bijective')
    raw_lines = []
    for entry in wrapper['Appends']:
        path = paths['Wrapper'].parent / entry['File']
        require(path.resolve().parent == paths['Wrapper'].parent and hashes.get(relative(path)) == entry['Sha256'].lower(),
                'exact complete Map append is unbound')
        raw_lines.extend(path.read_text(encoding='utf-8-sig').splitlines())
    require(all(line in raw_lines for line in lifecycle_lines), 'lifecycle audit lines are absent from hashed whole Map append')


def validate_record(row, known, saved=False, *, linked=None, ordinary_known=None):
    if linked is None:
        linked = getattr(known, "linked", {})
    if ordinary_known is None:
        ordinary_known = getattr(known, "ordinary", None)
    if row["Status"] not in STATES or type(row["Branch"]) is not int or row["Branch"] not in (0, 1):
        raise ValueError("Unknown acceptance state or branch")
    if key(row["ClassMask"], row["Branch"], row["SkillId"]) not in known:
        raise ValueError(f"Unknown acceptance context: {row['ClassMask']}:{row['Branch']}:{row['SkillId']}")
    if not isinstance(row["Batch"], str) or not row["Batch"] or type(row["Counted"]) is not bool:
        raise ValueError("Acceptance needs an explicit batch and counted scope")
    row_key = key(row["ClassMask"], row["Branch"], row["SkillId"])
    linked = linked or {}
    selector_variant = row.get('ReviewKind') == 'typed-selector8-resource-release'
    actual_level_variant = row.get('ReviewKind') in {'typed-actual-level-native-release', 'typed-actual-level-dedicated-release'}
    queue_control_variant = row.get('ReviewKind') == 'typed-resource-queue-control'
    paired_marker_variant = row.get('ReviewKind') == 'typed-paired-marker-resource-choice'
    resonance_variant = row.get('ReviewKind') == 'typed-resonance-ordered-note-choice'
    linked_self_effect_variant = row.get('ReviewKind') == 'typed-linked-self-effect'
    ordinary_auto_preparation_variant = row.get('ReviewKind') == 'typed-ordinary-auto-preparation-release'
    if (row.get('InputKind') == 'ordinary-auto-preparation' or 'OrdinaryAutoPreparation' in row
            or 'OrdinaryAutoPreparationContract' in row) and not ordinary_auto_preparation_variant:
        raise ValueError("Ordinary automatic preparation requires its explicit independently replayed capability")
    if 'PairedMarkerChoice' in row and not paired_marker_variant:
        raise ValueError("Paired-marker temporary qualification requires its explicit raw-replayed capability")
    if 'ResonanceChoiceContract' in row and not resonance_variant:
        raise ValueError("Ordered-note temporary qualification requires its explicit raw-replayed capability")
    trigger_source = row.get('TriggerSource')
    if isinstance(trigger_source, dict) and trigger_source.get('SourceKind') == 'current-explicit-linked-self-effect' and not linked_self_effect_variant:
        raise ValueError("Linked self effects require their explicit independently replayed capability")
    if 'LinkedSelfEffect' in row and not linked_self_effect_variant:
        raise ValueError("Linked self effect qualification requires its explicit capability")
    if 'ResourceQueueControl' in row and not queue_control_variant:
        raise ValueError("Resource queue control requires its explicit independently replayed capability version")
    if ('ActualLevelRegistrationQualification' in row or 'NativeBatch' in row or 'OriginalRun' in row or 'RawReview' in row) and not actual_level_variant:
        raise ValueError("Actual-level qualification requires its explicit independently replayed review version")
    if (row.get('InputKind') == 'selector8-resource-variant' or 'SelectorEntitlement' in row) and not selector_variant:
        raise ValueError("Selector preparation entitlement requires its explicit typed version")
    if row_key in linked and ordinary_known is not None and row_key not in ordinary_known and not selector_variant:
        if row.get("InputKind") != "source-triggered-skill" or row["Counted"] is not True:
            raise ValueError("A linked-only context cannot become an ordinary or granted input")
    dt.datetime.fromisoformat(row["VerifiedAt"])
    if row["Status"] == "已通过":
        queue_source = next((skill for profession in (getattr(known, 'inventory', None) or {}).get('Classes', [])
            if profession['ClassMask'] == row['ClassMask'] for skill in profession['Skills']
            if skill['SkillId'] == row['SkillId'] and skill.get('Selector') == 3
            and skill.get('ClassMaskRaw') == '64' and skill.get('Kind') == 2
            and skill.get('TargetModeRaw') == '1' and skill.get('RootsRaw') == ''), None)
        if (queue_source is not None or row.get('InputKind') in {'resource-queue-control', 'current-resource-queue-controller'}) and not queue_control_variant:
            raise ValueError("Current actionless resource controller cannot become a legacy ordinary pass")
        source_triggered = row.get("InputKind") == "source-triggered-skill"
        source_facts = (("ParentLegalExecutionQualification", "CurrentLinkedSelfEffectFamilyQualified",
                         "ActualConditionSourcesQualified", "ExactTriggeredSelfEffect", "NoDirectChildRequest")
                        if linked_self_effect_variant else ("ParentPositiveNativeRegistration",
                         "CurrentTriggerGraphQualified", "SourceActiveAtInvocation", "ExactTriggeredSkillResult",
                         "NoDirectChildRequest")) if source_triggered else (("ParentPositiveNativeRegistration",)
                         if selector_variant or paired_marker_variant or resonance_variant else ("PositiveNativeRegistration",))
        for name in PASS_FACTS + source_facts:
            if row["Facts"].get(name) is not True:
                raise ValueError(f"Passed mark lacks {name}: {row['SkillId']}")
        if actual_level_variant:
            from skill_release_actual_levels import validate_record as validate_actual_level_record
            validate_actual_level_record(row, known, saved, ROOT)
        if selector_variant:
            from skill_release_selector_preparation import validate_record as validate_selector_record
            validate_selector_record(row,known,saved,ROOT)
        if queue_control_variant:
            from skill_release_book_queue_control import validate_record as validate_queue_control_record
            validate_queue_control_record(row,known,saved,ROOT)
        if paired_marker_variant:
            from skill_release_lance_paired_marker_release import validate_record as validate_paired_marker_record
            validate_paired_marker_record(row,known,saved,ROOT)
        if resonance_variant:
            from skill_release_resonance_ordered_note_release import validate_record as validate_resonance_record
            validate_resonance_record(row,known,saved,ROOT)
        if linked_self_effect_variant:
            from skill_release_linked_self_effect import validate_record as validate_self_effect_record
            validate_self_effect_record(row,known,saved,ROOT)
        if ordinary_auto_preparation_variant:
            from skill_release_ordinary_auto_preparation import validate_record as validate_auto_preparation_record
            validate_auto_preparation_record(row,known,saved,ROOT)
        if row.get('ReviewKind') in {'typed-owned-summon-producer', 'typed-pure-target-command'}:
            from skill_release_typed_ordinary import validate_typed_ordinary_record
            validate_typed_ordinary_record(row, known, saved, ROOT)
        source_inventory = getattr(known,'inventory',None)
        direct_source = next((skill for profession in (source_inventory or {}).get('Classes',[])
            if profession['ClassMask'] == row['ClassMask'] for skill in profession['Skills']
            if skill['SkillId'] == row['SkillId'] and skill.get('Selector') == 8), None)
        if direct_source is not None and row.get('InputKind') == 'ordinary' and row.get('ReviewKind') != 'typed-direct-normal-release':
            raise ValueError("Selector8 ordinary release requires its explicit typed normal version; no downgrade to the legacy ordinary gate")
        if row.get('ReviewKind') == 'typed-direct-normal-release':
            from skill_release_direct_normal import validate_record as validate_direct_normal_record
            validate_direct_normal_record(row,known,saved,ROOT)
        elif 'DirectNormalAudit' in row:
            raise ValueError("Direct normal audit requires its explicit reviewed capability version")
        if row.get('ReviewKind') == 'typed-road-native-release':
            from skill_release_road_sources import validate_record as validate_road_record
            validate_road_record(row,known,saved,ROOT)
        elif 'RoadRegistrationQualification' in row:
            raise ValueError("Road qualification requires its explicit reviewed capability version")
        if "RegistrationQualification" in row:
            inventory = getattr(known, "inventory", None)
            if inventory is None:
                raise ValueError("Tier registration review needs its immutable inventory")
            actual_sources = [evidence_path(p) for p in row["Evidence"]
                              if re.fullmatch(r"sources-[0-9]+\.json", Path(p).name)]
            if len(actual_sources) != 1:
                raise ValueError("Tier registration needs one exact saved actual sources Profile")
            expected = native_qualification(inventory, read(actual_sources[0]), row["SkillId"], ROOT,
                                            conditional=row.get("InputKind") == "conditional-granted-input")
            if row["RegistrationQualification"] != expected:
                raise ValueError("Tier registration review differs from actual saved selected branch/level")
        if source_triggered:
            source = row["TriggerSource"]
            if not isinstance(source, dict):
                raise ValueError("Triggered acceptance source must be an explicit object")
            parent, child = (source.get(name) for name in ("ParentSkillId", "ChildSkillId"))
            if (type(parent) is not int or not 0 < parent <= 0xFFFF or parent == row["SkillId"]
                    or type(child) is not int or child != row["SkillId"] or not 0 < child <= 0xFFFF):
                raise ValueError("Triggered acceptance lacks an exact separate source path")
            source_kind = source.get("SourceKind", "event-carrier")
            linked_only = row_key in linked and ordinary_known is not None and row_key not in ordinary_known
            if linked_only and source_kind not in TYPED_LINKED_KINDS | {"current-explicit-linked-orbit"}:
                raise ValueError("A linked-only context requires a reviewed explicit-linked source family")
            if source_kind in TYPED_LINKED_KINDS:
                context = linked.get(row_key)
                parent_roots, child_roots = source.get("ParentRootEffectIds"), source.get("ChildRootEffectIds")
                def legal_roots(values):
                    return (isinstance(values, list) and values
                            and all(type(value) is int and 0 < value <= 0xFFFFFFFF for value in values)
                            and len(set(values)) == len(values))
                if (context is None or not legal_roots(parent_roots) or not legal_roots(child_roots)
                        or "CarrierEffectId" in source):
                    raise ValueError("Typed linked acceptance lacks its current owner/branch/root context")
                routes = [route for route in context["Sources"]
                          if route["ParentSkillId"] == parent and route["ChildSkillId"] == child
                          and ((route["SeedSkillId"] == parent and route["SkillPath"] == [parent, child]
                                and "SkillPath" not in source and "SeedSkillId" not in source)
                               or (source.get("SkillPath") == route["SkillPath"]
                                   and source.get("SeedSkillId") == route["SeedSkillId"]))
                          and route["Control"] == 0 and (route["FamilyCandidate"] == source_kind
                              or linked_self_effect_variant and source_kind == "current-explicit-linked-self-effect"
                              and route["FamilyCandidate"] == "current-explicit-linked-self-command")
                          and route["RawLink"] == source.get("RawLink")
                          and route["ParentRootEffectIds"] == parent_roots and route["ChildRootEffectIds"] == child_roots]
                if not routes:
                    raise ValueError("Typed linked review does not match an exact current legal source path")
                if "RootEffectId" in source and source["RootEffectId"] not in parent_roots:
                    raise ValueError("Legacy optional parent root differs from typed linked source")
                if "EffectPath" in source and source["EffectPath"] != parent_roots + child_roots:
                    raise ValueError("Typed linked effect path must contain effect IDs, not a substituted skill ID")
                if source_kind == GROUND_FIELD_KIND:
                    _validate_ground_field_record(row, known, saved)
            else:
                root, path = source.get("RootEffectId"), source.get("EffectPath")
                if (type(root) is not int or not 0 < root <= 0xFFFFFFFF or not isinstance(path, list) or not path
                        or any(type(effect) is not int or not 0 < effect <= 0xFFFFFFFF for effect in path)
                        or path[0] != root):
                    raise ValueError("Triggered acceptance lacks an exact separate source path")
            if source_kind == "event-carrier":
                carrier = source.get("CarrierEffectId")
                if type(carrier) is not int or not 0 < carrier <= 0xFFFFFFFF or path[-1] != carrier:
                    raise ValueError("Event-triggered acceptance lacks its exact terminal carrier")
            elif source_kind == "current-explicit-linked-orbit":
                # This is the reviewed parent-root -> linked child route, not
                # an event1999 carrier. Raw C_Spell[52] uses child$count$0;
                # full Catalog qualification remains bound in the review.
                raw_link = source.get("RawLink")
                link = re.fullmatch(r"([0-9]+)\$([0-9]+)\$0", raw_link) if isinstance(raw_link, str) else None
                if (link is None or int(link[1]) != child or not 0 < int(link[2]) <= 0xFFFF
                        or path != [root, child] or "CarrierEffectId" in source):
                    raise ValueError("Linked-orbit acceptance lacks its exact raw child route")
                if linked_only and not any(route["ParentSkillId"] == parent and route["SeedSkillId"] == parent
                        and route["SkillPath"] == [parent, child] and route["RawLink"] == raw_link
                        and route["FamilyCandidate"] == source_kind and root in route["ParentRootEffectIds"]
                        and child in route["ChildRootEffectIds"] for route in linked[row_key]["Sources"]):
                    raise ValueError("Linked-only orbit differs from its current owner/branch source")
            elif source_kind not in TYPED_LINKED_KINDS:
                raise ValueError(f"Unknown triggered acceptance source kind: {source_kind!r}")
        if row.get("InputKind") == "conditional-granted-input":
            source = row["GrantSource"]
            if (source["ParentSkillId"] == row["SkillId"] or source["ChildSkillId"] != row["SkillId"]
                    or not source["OwnedActors"] or source["RegisteredRank"] <= 0
                    or any(row["Facts"].get(name) is not True for name in ("CurrentGrantEffectQualified", "ActualOwnedSourceAtInvocation"))):
                raise ValueError("Conditional input lacks its actual owned grant source")
    paths = row["Evidence"]
    if not paths or len(set(paths)) != len(paths):
        raise ValueError("Acceptance marks require unique original evidence paths")
    if saved:
        hashes = row["EvidenceHashes"]
        if [entry["Path"] for entry in hashes] != [relative(evidence_path(p)) for p in paths]:
            raise ValueError("Stored evidence manifest differs from reviewed paths")
        from skill_release_evidence import resolve_saved_evidence
        for entry in hashes:
            resolve_saved_evidence(ROOT, entry, row, load_ledger=load_ledger)
        proof = row["Review"]
        if digest(evidence_path(proof["Path"])).lower() != proof["Sha256"].lower():
            raise ValueError(f"Stored independent review hash changed: {proof['Path']}")


def validate_ledger(ledger, inventory):
    if ledger["GameSha256"] != inventory["GameSha256"] or ledger["PackageIndexSha256"] != inventory["PackageIndexSha256"]:
        raise ValueError("Ledger belongs to another current client resource identity")
    _validate_verification_audits(ledger)
    linked = linked_contexts(inventory)
    ordinary = _ordinary_validation_keys(inventory)
    known, seen = ContextKeys(ordinary, linked, inventory), set()
    known.road_source_policy = ledger.get('CurrentRoadSourcePolicy')
    known.selector_preparation_policy = ledger.get('CurrentSelectorPreparationPolicy')
    known.actual_level_source_policy = ledger.get('CurrentActualLevelSourcePolicy')
    for row in ledger["Records"]:
        validate_record(row, known, saved=True, linked=linked, ordinary_known=ordinary)
        identity = (key(row["ClassMask"], row["Branch"], row["SkillId"]), row["Batch"])
        if identity in seen:
            raise ValueError(f"Repeated context in one batch: {identity}")
        seen.add(identity)
        known.prior_records.append(row)
    return known, seen


def key(mask, branch, skill):
    return f"{mask}:{branch}:{skill}"


def utc_order(row):
    return row.get("RequestSentUtc") or row.get("Batch", "")


def kind_name(raw):
    return {
        "held-full-key-up": "蓄力后松键", "keeping-start-stop": "持续施放后停止",
        "ordinary": "普通施放", "current-choice-controller": "选择入口",
        "ordinary-preparation": "准备后施放", "temporary-choice": "资源条件选择",
        "ordinary-auto-preparation": "准备后施放",
        "paired-marker-resource-choice": "双印记资源条件选择",
        "resonance-ordered-note-choice": "三音资源条件选择",
        "native-ground-jump": "原生跳跃", "native-air-jump": "原生二段跳", "native-eidolon-summon-recall": "源神实际召收",
        "source-triggered-skill": "条件触发子技",
        "selector8-resource-variant": "selector8满资源派生变体",
        "conditional-granted-input": "来源授予后施放",
        "resource-queue-control": "真实队尾资源控制",
    }.get(raw, raw or "按当前输入规划")


def append_linked_projection(inventory, records, skills, summary):
    """Append source contexts after every existing row; never rewrite ordinary rows."""
    contexts = _legacy_linked_contexts(inventory)
    if not contexts:
        return skills, summary
    existing = {row["Key"] for row in skills}
    current = {key(row["ClassMask"], row["Branch"], row["SkillId"]): row for row in records}
    names = {row["ClassMask"]: row["Name"] for row in inventory["Classes"]}
    result = list(skills)
    additions = defaultdict(list)
    for row_key, context in contexts.items():
        if row_key in existing:
            continue
        owner, branch, sid = context["OwnerClassMask"], context["Branch"], context["SkillId"]
        parents = sorted({route["ParentSkillId"] for route in context["Sources"]})
        issue = "需真实合法父来源及独立子结果审核：" + ",".join(map(str, parents))
        if any(route["SeedInputKind"] == "conditional-granted-input" for route in context["Sources"]):
            issue += "；先核原选择入口及本次真实临时登记"
        if any(len(route["SkillPath"]) > 2 for route in context["Sources"]):
            issue += "；递归触发链另需逐边证据，不能伪造中间父登记"
        if any(route["FamilyCandidate"] == "unresolved-linked-family" for route in context["Sources"]):
            issue += "；当前触发能力待核"
        rec = current.get(row_key)
        row = {"Key": row_key, "Profession": names[owner], "ClassMask": owner,
               "Branch": "左" if branch == 0 else "右", "BranchValue": branch, "SkillId": sid,
               "Name": context["Name"], "InputKind": "条件触发子技", "Status": "待验",
               "EffectStatus": "待验", "Issue": issue, "EvidenceBatch": "", "VerifiedAt": "", "Counted": True}
        if rec:
            row.update(Status=rec["Status"], EffectStatus=rec.get("EffectStatus", "待验"),
                       Issue=rec.get("Issue", ""), EvidenceBatch=rec["Batch"], VerifiedAt=rec["VerifiedAt"],
                       InputKind=kind_name(rec.get("InputKind")), Counted=rec["Counted"])
        result.append(row)
        existing.add(row_key)
        additions[owner].append(sid)
    updated = []
    for previous in summary:
        owner = previous["ClassMask"]
        if not additions[owner]:
            updated.append(previous)
            continue
        rows = [row for row in result if row["ClassMask"] == owner]
        counted = [row for row in rows if row["Counted"]]
        counts = Counter(row["Status"] for row in counted)
        # TotalSkillRows is the original profession/raw inventory identity.
        # Derived source contexts expand the acceptance denominator, not that source count.
        updated.append({**previous, "InputContexts": len(counted), "Passed": counts["已通过"], "Failed": counts["失败"],
            "Pending": counts["待验"] + counts["待复验"],
            "Special": sum(row["Status"] == "专项验证" for row in rows),
            "Unresolved": sum(row["Status"] == "来源待核" for row in rows)})
    if result[:len(skills)] != skills:
        raise ValueError("Linked projection rewrote an existing context")
    return result, updated


def augment_linked(args):
    """Create a new inventory derivative; the original Classes and acceptance records stay untouched."""
    original = args.inventory.read_bytes()
    inventory = _strict_json(original, str(args.inventory))
    if any(name in inventory for name in ("LinkedContextSchemaVersion", "LinkedDefinitions", "LinkedContexts", "LinkedContextSource")):
        raise ValueError("Start linked augmentation from the unchanged original inventory, not a previous derivative")
    evidence_bytes = args.catalog_evidence.read_bytes()
    evidence = _strict_json(evidence_bytes, str(args.catalog_evidence))
    if (evidence.get("SchemaVersion") != 1 or evidence.get("InventorySha256") != hashlib.sha256(original).hexdigest()
            or evidence.get("GameSha256") != inventory["GameSha256"]
            or evidence.get("PackageIndexSha256") != inventory["PackageIndexSha256"]
            or not re.fullmatch(r"[0-9a-fA-F]{64}", str(evidence.get("CoreSha256", "")))):
        raise ValueError("Read-only linked Catalog evidence does not match the original inventory/client identity")
    spell = next(row for row in inventory["Sources"] if row["Name"] == "C_Spell.ini")
    if evidence.get("SpellSource") != spell:
        raise ValueError("Read-only linked Catalog Spell source identity differs from the original inventory")
    definitions = evidence.get("LinkedDefinitions")
    contexts = derive_linked_contexts(inventory, definitions)
    output = copy.deepcopy(inventory)
    output.update(LinkedContextSchemaVersion=1, LinkedDefinitions=definitions, LinkedContexts=contexts,
        LinkedContextSource={"InputInventory": relative(args.inventory), "InputInventorySha256": hashlib.sha256(original).hexdigest(),
            "CatalogEvidence": relative(args.catalog_evidence), "CatalogEvidenceSha256": hashlib.sha256(evidence_bytes).hexdigest(),
            "CoreSha256": evidence["CoreSha256"], "GameSha256": inventory["GameSha256"],
            "PackageIndexSha256": inventory["PackageIndexSha256"],
            "Boundary": "Current read-only parent/link closure only; original Classes unchanged, no learned/granted skill or acceptance promotion. Static shape FormulaKey is not an observed native rank."})
    linked_contexts(output)
    if output["Classes"] != inventory["Classes"] or not ordinary_context_keys(inventory) <= context_keys(output):
        raise ValueError("Linked inventory derivative changed original profession/input sources")
    destination = args.output.resolve()
    if not destination.is_relative_to((ROOT / "work").resolve()) or destination.suffix.lower() != ".json":
        raise ValueError("The new linked inventory derivative must stay under work as JSON")
    if destination.exists() or destination == args.inventory.resolve():
        raise ValueError("Never overwrite an existing inventory or derived output")
    if args.inventory.read_bytes() != original:
        raise ValueError("Original inventory changed while deriving linked contexts")
    destination.parent.mkdir(parents=True, exist_ok=True)
    with destination.open("xb") as stream:
        stream.write(_json_bytes(output))
    print(json.dumps({"Output": relative(destination), "Sha256": digest(destination), "LinkedContexts": len(contexts),
                      "OriginalClassesUnchanged": True, "OrdinaryContextKeysPreserved": len(ordinary_context_keys(inventory))}, ensure_ascii=False))


def augment_tiers(args):
    """Create an immutable five-field tier layer on the existing linked inventory."""
    original = args.inventory.read_bytes()
    baseline = _strict_json(original, str(args.inventory))
    _legacy_linked_contexts(baseline)
    result = make_derivative(baseline,args.inventory,args.catalog_evidence,args.catalog_proof,ROOT)
    destination = args.output.resolve()
    if (not destination.is_relative_to((ROOT / "work").resolve()) or destination.suffix.lower() != '.json'
            or destination.exists() or destination == args.inventory.resolve()):
        raise ValueError("Tier augmentation needs a new JSON under work; original inventories are immutable")
    if args.inventory.read_bytes() != original:
        raise ValueError("Original inventory changed during tier augmentation")
    destination.parent.mkdir(parents=True,exist_ok=True)
    with destination.open('xb') as stream:
        stream.write(_json_bytes(result))
    print(json.dumps({"Output":relative(destination),"Sha256":digest(destination),
        "TierRanges":len(result['TierRanges']),"TierRegistrationContexts":len(result['TierRegistrationContexts']),
        "TierLinkedContexts":len(result['TierLinkedContexts']),"OriginalFieldsUnchanged":True},ensure_ascii=False))


def build(args):
    inventory = read(args.inventory)
    seed = read(args.seed) if args.seed else {"Inputs": []}
    if args.ledger.exists():
        ledger = load_ledger(args.ledger)
    else:
        ledger = {"SchemaVersion": 1, "GameSha256": inventory["GameSha256"],
                  "PackageIndexSha256": inventory["PackageIndexSha256"],
                  "CurrentProfession": "双枪", "CurrentClassMask": 16,
                  "Policy": "逐职业木桩释放验收；无Boss。释放与效果分别记，旧顶层完成/退出0不自动标通过。",
                  "Records": []}
        write(args.ledger, ledger)
    configured_policy = ledger.get('CurrentSourcePolicy')
    if ledger.get('CurrentActualLevelSourcePolicy') is not None and (
            configured_policy is None or not args.source_policy or not args.source_policy_proof):
        raise ValueError("Actual-level source policy requires the unchanged exact tail policy and a fresh combined proof")
    if configured_policy is not None:
        if (not isinstance(configured_policy, dict) or set(configured_policy) != {'Path','Sha256'}
                or not isinstance(configured_policy.get('Path'), str)
                or not re.fullmatch(r'[0-9a-f]{64}', str(configured_policy.get('Sha256','')))):
            raise ValueError("Ledger CurrentSourcePolicy needs its exact path/hash")
        configured_path = evidence_path(configured_policy['Path'])
        if (relative(configured_path) != configured_policy['Path']
                or digest(configured_path) != configured_policy['Sha256']
                or not args.source_policy or not args.source_policy_proof
                or args.source_policy.resolve() != configured_path.resolve()
                or digest(args.source_policy) != configured_policy['Sha256']):
            raise ValueError("Configured current source policy requires the same --source-policy and a fresh --source-policy-proof; legacy build cannot restore historical green")
    if args.source_policy:
        if not args.source_policy_proof:
            raise ValueError("Current source policy requires a unique proof for every build")
        proof_destination = args.source_policy_proof.resolve()
        if not proof_destination.is_relative_to((ROOT/'work/tmp').resolve()) or proof_destination.exists():
            raise ValueError("Current source-policy proof must be unique under work/tmp")
    if ledger.get('CurrentRoadSourcePolicy') is not None:
        from skill_release_road_sources import bound as road_bound, read as road_read
        road_policy = road_read(road_bound(ROOT,ledger['CurrentRoadSourcePolicy']))
        if not args.source_policy or not args.source_policy_proof or road_policy['TailPolicy'] != configured_policy:
            raise ValueError("Independent Road policy requires its exact unchanged tail policy and a fresh combined proof")
    if ledger.get('CurrentSelectorPreparationPolicy') is not None:
        if configured_policy is None or not args.source_policy or not args.source_policy_proof:
            raise ValueError("Selector source policy requires the unchanged exact tail policy and a fresh combined proof; legacy build cannot remove it")
        from skill_release_selector_preparation import bound as selector_bound, read as selector_read, policy_implementation
        selector_policy = selector_read(selector_bound(ROOT,ledger['CurrentSelectorPreparationPolicy']))
        policy_implementation(ROOT,selector_policy).validate_policy(selector_policy,ROOT,inventory)
    validate_ledger(ledger, inventory)
    current = {}
    for rec in ledger["Records"]:
        current[key(rec["ClassMask"], rec["Branch"], rec["SkillId"])] = rec
    historical = defaultdict(list)
    for item in seed.get("Inputs", []):
        historical[key(item["ClassMask"], item["Branch"], item["Skill"])].append(item)
    skills, sources, summary = [], [], []
    for profession in inventory["Classes"]:
        mask, name = profession["ClassMask"], profession["Name"]
        by_id = {row["SkillId"]: row for row in profession["Skills"]}
        if len(by_id) != len(profession["Skills"]):
            raise ValueError(f"Duplicate class/skill ID: {name}")
        branch_map = {row["Branch"]: row for row in profession["Branches"]}
        class_rows = []
        for skill in sorted(by_id.values(), key=lambda x: x["SkillId"]):
            classification = skill["Classification"]
            if classification == "non-panel-source-unclassified":
                sources.append({"Profession": name, "SkillId": skill["SkillId"], "Name": skill["Name"],
                                "Kind": skill["Kind"], "Classification": "非直接面板来源",
                                "ParentIds": ",".join(map(str, skill.get("LinkedParents", []))),
                                "Issue": "保留原来源；不冒充可手动释放的技能，也不自动认作被动。"})
                continue
            for branch in (0, 1):
                projection = branch_map[branch]
                sid = skill["SkillId"]
                row_key = key(mask, branch, sid)
                relevant = sid in projection.get("EffectiveRegistrationCandidates", [])
                swaps = {row["From"]: row["To"] for row in projection.get("Swaps", [])}
                controller = bool(skill.get("ControllerChoices"))
                temporary = skill.get("ControllerParents", [])
                dedicated = skill.get("IncludedBy") == "common-effective-registration"
                counted, status, issue = False, "来源待核", "未取得本分支可直接输入的合法来源"
                if dedicated:
                    status, issue = "专项验证", "跳跃、空中追击或源神召收使用各自原生入口，另行验收"
                elif sid in swaps:
                    status, issue = "被替换", f"本分支合法替换为{swaps[sid]}，不同时强授原键"
                elif controller:
                    status, issue = "选择入口", "需按实际资源选择合法子技能：" + ",".join(map(str, skill["ControllerChoices"]))
                elif skill.get("TargetMode") is not None and (relevant or temporary):
                    counted, status = True, "待验"
                    issue = ("需由真实父入口及资源/临时登记解锁：" + ",".join(map(str, temporary))) if temporary else "需本次实际正登记及合法目标/资源/冷却"
                elif skill.get("RoadGrantPaths"):
                    issue = "Road授予候选；需核当前路径、实际登记及专用输入能力"
                if not projection.get("Qualified", False):
                    counted, status, issue = False, "来源待核", "当前专精静态来源未通过资格；不得强授"
                attempts = sorted(historical.get(row_key, []), key=utc_order)
                positive = [a for a in attempts if a.get("Accepted") and not a.get("Rejected")
                            and not a.get("Failures") and not a.get("Cancellations")
                            and not a.get("ObservationInterrupted")]
                chosen = (positive or attempts)[-1] if attempts else None
                effect, batch, input_kind = "待验", "", ""
                if chosen:
                    batch, input_kind = chosen["Batch"], chosen.get("InputKind", "")
                    if chosen.get("ExactOwnPositiveDirectResultCount", 0) > 0:
                        effect = "已见本体正伤；完整效果另验"
                    elif chosen.get("ExactOwnMissCount", 0) > 0:
                        effect = "已见合法Miss；命中效果未证"
                    elif chosen.get("EffectResults") or chosen.get("BuffFrames"):
                        effect = "已见效果/状态；全部语义另验"
                    if counted:
                        status = "待复验"
                        issue = "历史已有真实输入；缺少本次明确完整End验收门" if positive else "历史有拒绝/未完成输入；按当前源复验"
                rec = current.get(row_key)
                verified = ""
                if rec:
                    status, issue = rec["Status"], rec.get("Issue", "")
                    batch, verified = rec["Batch"], rec["VerifiedAt"]
                    effect = rec.get("EffectStatus", effect)
                    input_kind = rec.get("InputKind", input_kind)
                    counted = bool(rec.get("Counted", counted))
                class_rows.append({"Key": row_key, "Profession": name, "ClassMask": mask,
                                   "Branch": "左" if branch == 0 else "右", "BranchValue": branch,
                                   "SkillId": sid, "Name": skill["Name"],
                                   "InputKind": kind_name(input_kind) if input_kind else ("专项原生入口" if dedicated else "资源条件选择" if temporary else "选择入口" if controller else "按当前输入规划"),
                                   "Status": status, "EffectStatus": effect, "Issue": issue,
                                   "EvidenceBatch": batch, "VerifiedAt": verified, "Counted": counted})
        skills.extend(class_rows)
        counts = Counter(row["Status"] for row in class_rows if row["Counted"])
        summary.append({"Profession": name, "ClassMask": mask, "TotalSkillRows": len(by_id),
                        "InputContexts": sum(r["Counted"] for r in class_rows),
                        "Passed": counts["已通过"], "Failed": counts["失败"],
                        "Pending": counts["待验"] + counts["待复验"],
                        "Special": sum(r["Status"] == "专项验证" for r in class_rows),
                        "Unresolved": sum(r["Status"] == "来源待核" for r in class_rows)})
    skills, summary = append_linked_projection(inventory, ledger["Records"], skills, summary)
    original_skills = copy.deepcopy(skills)
    baseline_view = read(args.qualification_baseline_view) if args.qualification_baseline_view else None
    if bool(args.qualification_baseline_view) != bool(args.qualification_proof):
        raise ValueError("Qualification migration needs both an exact baseline view and a new proof path")
    if baseline_view is not None:
        if (baseline_view['Skills'] != original_skills or baseline_view['Sources'] != sources
                or baseline_view['InventorySha256'] != inventory.get('TierContextSource',{}).get('InputInventorySha256')
                or baseline_view['InventorySource'] != inventory.get('TierContextSource',{}).get('InputInventory')
                or baseline_view.get('LinkedContextSource') != inventory.get('LinkedContextSource')
                or baseline_view.get('LinkedContexts') != inventory.get('LinkedContexts')):
            raise ValueError("Baseline view does not exactly reproduce the unchanged pre-tier inventory/ledger")
        for destination in (args.output,args.markdown,args.qualification_proof):
            if not destination.resolve().is_relative_to((ROOT/'work/tmp').resolve()) or destination.exists():
                raise ValueError("Qualification preview and proof must be new files within work/tmp")
        if len({p.resolve() for p in (args.output,args.markdown,args.qualification_proof)}) != 3:
            raise ValueError("Qualification view/markdown/proof paths must be distinct")
    skills,summary,qualification_changes,appenditions = qualify_existing_rows(inventory,skills,summary,ledger['Records'],ROOT)
    if len({r["Key"] for r in skills}) != len(skills):
        raise ValueError("Duplicate release context")
    view = {"GeneratedAt": args.date, "CurrentProfession": ledger["CurrentProfession"],
            "InventorySource": relative(args.inventory), "InventorySha256": digest(args.inventory),
            "GameSha256": inventory["GameSha256"], "PackageIndexSha256": inventory["PackageIndexSha256"],
            "Summary": summary, "Skills": skills, "Sources": sources,
            "SourceGaps": inventory["Gaps"], "Boundary": ledger["Policy"]}
    if "LinkedContextSource" in inventory:
        view["LinkedContextSource"] = inventory["LinkedContextSource"]
        view["LinkedContexts"] = inventory["LinkedContexts"]
    if "TierContextSource" in inventory:
        view["TierContextSource"] = inventory["TierContextSource"]
        view["QualificationChanges"] = qualification_changes
    source_policy_proof = None
    if args.source_policy:
        if baseline_view is not None or not args.source_policy_proof:
            raise ValueError("Current policy overlay needs its own proof, separate from tier qualification migration")
        destination = args.source_policy_proof.resolve()
        if not destination.is_relative_to((ROOT/'work/tmp').resolve()) or destination.exists():
            raise ValueError("Current source-policy proof must be a new file under work/tmp")
        paired_originals = {}
        resonance_originals = {}
        self_effect_originals = {}
        if any(r.get('ReviewKind') == 'typed-paired-marker-resource-choice' for r in ledger['Records']):
            from skill_release_lance_paired_marker_release import capture_source_scope
            paired_originals = capture_source_scope(view, ledger)
        if any(r.get('ReviewKind') == 'typed-resonance-ordered-note-choice' for r in ledger['Records']):
            from skill_release_resonance_ordered_note_release import capture_source_scope
            resonance_originals = capture_source_scope(view, ledger)
        if any(r.get('ReviewKind') == 'typed-linked-self-effect' for r in ledger['Records']):
            from skill_release_linked_self_effect import capture_source_scope
            self_effect_originals = capture_source_scope(view, ledger)
        if ledger.get('CurrentActualLevelSourcePolicy') is not None:
            from skill_release_actual_levels import apply_tail_with_actual_levels
            source_policy_proof = apply_tail_with_actual_levels(view, ledger, args.source_policy, args.inventory, ROOT)
        else:
            from skill_release_source_policy import apply_policy
            source_policy_proof = apply_policy(view, ledger, args.source_policy, args.inventory, ROOT)
        if ledger.get('CurrentRoadSourcePolicy') is not None:
            from skill_release_road_sources import apply_policy as apply_road_policy, bound as road_bound
            tail_stage = copy.deepcopy(source_policy_proof)
            road_path = road_bound(ROOT,ledger['CurrentRoadSourcePolicy'])
            road_proof = apply_road_policy(view,ledger,road_path,args.inventory,ROOT)
            source_policy_proof.update(Kind='current-source-policy-overlay-with-road',
                RoadSourcePolicy=view['RoadSourcePolicy'], TailStage=tail_stage, RoadStage=road_proof,
                Changes=view['SourcePolicyChanges'])
        if ledger.get('CurrentSelectorPreparationPolicy') is not None:
            from skill_release_selector_preparation import bound as selector_bound, read as selector_read, policy_implementation
            selector_path = selector_bound(ROOT,ledger['CurrentSelectorPreparationPolicy'])
            selector_policy = selector_read(selector_path)
            previous_stage = copy.deepcopy(source_policy_proof)
            selector_stage = policy_implementation(ROOT,selector_policy).apply_policy(view,ledger,selector_path,args.inventory,ROOT)
            source_policy_proof.update(Kind='current-source-policy-overlay-with-selector-preparation',
                PriorSourceStage=previous_stage, SelectorStage=selector_stage,
                SelectorPreparationSourcePolicy=view['SelectorPreparationSourcePolicy'],
                Changes=view['SourcePolicyChanges'])
        if paired_originals:
            from skill_release_lance_paired_marker_release import apply_source_overlay
            prior_stage = copy.deepcopy(source_policy_proof)
            paired_stage = apply_source_overlay(view, ledger, args.inventory, args.source_policy, ROOT, paired_originals)
            source_policy_proof.update(Kind='current-source-policy-overlay-with-paired-marker-choice',
                PriorSourceStage=prior_stage, PairedMarkerChoiceStage=paired_stage,
                PairedMarkerChoiceSourcePolicy=view['PairedMarkerChoiceSourcePolicy'],
                Changes=view['SourcePolicyChanges'])
        if resonance_originals:
            from skill_release_resonance_ordered_note_release import apply_source_overlay
            prior_stage = copy.deepcopy(source_policy_proof)
            resonance_stage = apply_source_overlay(view, ledger, args.inventory, args.source_policy, ROOT, resonance_originals)
            source_policy_proof.update(Kind='current-source-policy-overlay-with-resonance-ordered-notes',
                PriorSourceStage=prior_stage, ResonanceOrderedNoteStage=resonance_stage,
                ResonanceOrderedNoteSourcePolicy=view['ResonanceOrderedNoteSourcePolicy'],
                Changes=view['SourcePolicyChanges'])
        if self_effect_originals:
            from skill_release_linked_self_effect import apply_source_overlay
            prior_stage = copy.deepcopy(source_policy_proof)
            self_effect_stage = apply_source_overlay(view, ledger, args.inventory, args.source_policy, ROOT, self_effect_originals)
            source_policy_proof.update(Kind='current-source-policy-overlay-with-linked-self-effect',
                PriorSourceStage=prior_stage, LinkedSelfEffectStage=self_effect_stage,
                LinkedSelfEffectQualificationPolicy=view['LinkedSelfEffectQualificationPolicy'],
                Changes=view['SourcePolicyChanges'])
        summary, skills = view['Summary'], view['Skills']
    elif args.source_policy_proof:
        raise ValueError("A source-policy proof cannot exist without an exact policy")
    write(args.output, view)
    if source_policy_proof is not None:
        source_policy_proof.update(Ledger={'Path':relative(args.ledger),'Sha256':digest(args.ledger),
            'RecordCount':len(ledger['Records'])}, CurrentView={'Path':relative(args.output),'Sha256':digest(args.output)},
            HistoricalSummary=view['HistoricalSummary'], CurrentSummary=view['Summary'])
        with args.source_policy_proof.open('x',encoding='utf-8') as stream:
            json.dump(source_policy_proof,stream,ensure_ascii=False,indent=2);stream.write('\n')
    if baseline_view is not None:
        previous_inventory = inventory['TierContextSource']['InputInventory']
        proof = {'SchemaVersion':1,'Kind':'tier-existing-key-qualification',
            'BaselineView':{'Path':relative(args.qualification_baseline_view),'Sha256':digest(args.qualification_baseline_view)},
            'PreviousInventory':{'Path':previous_inventory,'Sha256':inventory['TierContextSource']['InputInventorySha256']},
            'CurrentInventory':{'Path':relative(args.inventory),'Sha256':digest(args.inventory)},
            'CurrentView':{'Path':relative(args.output),'Sha256':digest(args.output)},
            'Changes':qualification_changes,'PreservedPassedKeys':[r['Key'] for r in original_skills if r['Status']=='已通过'],
            'Appenditions':appenditions,'TierContextSource':inventory['TierContextSource'],
            'Boundary':'Only existing uncounted Keys gain pending source qualification from frozen tier nominations. All old counted/passed rows, order, source rows and historical evidence remain unchanged. Appenditions are excluded from Skills/counts; actual native selected level and full typed review are separate.'}
        with args.qualification_proof.open('xb') as stream:
            stream.write(_json_bytes(proof))
    lines = ["# 职业技能释放验收", "", f"更新日期：{args.date}。当前按职业逐个在木桩验收，当前职业：**{ledger['CurrentProfession']}**。本阶段不运行Boss。", "",
             *([f"**当前首要目标：{ledger['Goal']['Objective']}**", "", ledger['Goal']['CompletionGate'], ""] if ledger.get("Goal") else []),
             "技能全集由当前规范库的Catalog导出，验收账本入口为同目录的 `combat-skill-release-acceptance.json`；Schema2由该入口按明确顺序、数量、UTF8字节数和SHA256读取 `combat-skill-release-acceptance.records/` 分片。工作簿是这份账本和当前资料的可筛选视图；更新记录后重新导出，不另建游戏静态定义。", "",
             "## 标记规则", "",
             "- **已通过**：直接/专项输入核本分支合法来源和正登记、真实接纳及完整结束；条件触发子技另核真实父输入正登记、当前完整触发图、生效来源及准确子结果，不伪造子技能登记/直接输入。均需无非预期失败/取消及准确Confirmed。合法Miss不证明命中效果。",
             "- **待复验**：历史有输入事实，但缺少新明确End门或仍有失败待核；不能由退出0、存在receipt或整个批次完成自动标绿。",
             "- **待验**：已知合法输入候选，还未取得完整验收证据。效果列单独保存伤害、恢复、控制、增益等边界。",
             "- **选择入口／专项验证／来源待核／被替换**：分别保留条件子键、专用原生流程、未知来源、当前分支替换；不盲发、不伪授，也不计作普通施法失败。", "",
             "## 职业进度", "", "| 职业 | 来源技能行 | 已纳入验收项 | 已通过 | 失败 | 待验/复验 | 专项 | 来源待核 |", "| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |"]
    for r in summary:
        lines.append(f"| {r['Profession']} | {r['TotalSkillRows']} | {r['InputContexts']} | {r['Passed']} | {r['Failed']} | {r['Pending']} | {r['Special']} | {r['Unresolved']} |")
    lines += ["", "同一技能左右分支分别验收；已纳入项包括已识别直接/专项输入及合法条件触发上下文，不是原始C_Spell行数。未核来源与未纳入专项继续另列，触发子技不冒充玩家手动输入。", "", f"## 当前职业：{ledger['CurrentProfession']}", "", "| 分支 | ID | 技能 | 释放方式 | 释放验收 | 效果边界 | 证据批次 |", "| --- | ---: | --- | --- | --- | --- | --- |"]
    for r in skills:
        if r["Profession"] == ledger["CurrentProfession"]:
            vals = [r[k] for k in ("Branch", "SkillId", "Name", "InputKind", "Status", "EffectStatus", "EvidenceBatch")]
            lines.append("| " + " | ".join(str(v).replace("|", "／").replace("\n", " ") for v in vals) + " |")
    lines += ["", "## 执行顺序", "", "先核原角色和真实登记，再逐项施放当前职业左分支、右分支及其合法资源/临时选择；失败先按公共机制修复并复验，再转下一职业。已有未失效的准确证据可复用，不启动Boss、不删除角色或业务数据。"]
    if checkpoint := ledger.get("Checkpoint"):
        lines += ["", f"{checkpoint['RecordedAt']}已记录[本批停止位点]({checkpoint['Document']})。下次：{checkpoint['Next']}"]
    lines += ["",
              "2026-10-19旧暂停位点和Boss失败仍保留：[原批位点](../history/validation/remaining-professions-pause-checkpoint-20261019.md)。这份释放表不改写旧失败，不代表所有职业特性、Road、长期效果、图形表现均已验收。", ""]
    args.markdown.parent.mkdir(parents=True, exist_ok=True)
    args.markdown.write_text("\n".join(lines), encoding="utf-8")
    print(json.dumps({"Classes": len(summary), "Rows": len(skills), "IndirectRows": len(sources),
                      "CountedContexts": sum(s["InputContexts"] for s in summary),
                      "Passed": sum(s["Passed"] for s in summary), "View": relative(args.output)}, ensure_ascii=False))


def record(args):
    before = digest(args.ledger)
    ledger, reviewed = load_ledger(args.ledger), read(args.review)
    inventory = read(args.inventory)
    known, seen = validate_ledger(ledger, inventory)
    linked, ordinary = linked_contexts(inventory), _ordinary_validation_keys(inventory)
    from skill_release_review_intake import reviewed_record_items
    items = reviewed_record_items(args.review, reviewed, ROOT)
    for original_review_path, original_review, row in items:
        known.pending_review = (original_review_path, original_review)
        validate_record(row, known, linked=linked, ordinary_known=ordinary)
        identity = (key(row["ClassMask"], row["Branch"], row["SkillId"]), row["Batch"])
        if identity in seen:
            raise ValueError(f"Repeated context in one batch: {identity}")
        seen.add(identity)
        paths = row["Evidence"]
        row["EvidenceHashes"] = [{"Path": relative(evidence_path(p)), "Sha256": digest(evidence_path(p))} for p in paths]
        row["Review"] = {"Path": relative(original_review_path), "Sha256": digest(original_review_path)}
        ledger["Records"].append(row)
        known.prior_records.append(row)
    save_ledger(args.ledger, ledger, expected_sha256=before)
    print(json.dumps({"Recorded": len(items), "Ledger": relative(args.ledger)}, ensure_ascii=False))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest="command", required=True)
    plan = sub.add_parser("build")
    plan.add_argument("--inventory", type=Path, required=True)
    plan.add_argument("--seed", type=Path)
    plan.add_argument("--ledger", type=Path, default=DEFAULT_LEDGER)
    plan.add_argument("--output", type=Path, default=ROOT / "work/exports/skill-release-acceptance/current-view.json")
    plan.add_argument("--markdown", type=Path, default=ROOT / "docs/modules/combat-skill-release-acceptance.md")
    plan.add_argument("--date", default="2026-10-20")
    plan.add_argument("--qualification-baseline-view", type=Path)
    plan.add_argument("--qualification-proof", type=Path)
    plan.add_argument("--source-policy", type=Path)
    plan.add_argument("--source-policy-proof", type=Path)
    rec = sub.add_parser("record")
    rec.add_argument("--inventory", type=Path, required=True)
    rec.add_argument("--ledger", type=Path, default=DEFAULT_LEDGER)
    rec.add_argument("--review", type=Path, required=True)
    linked = sub.add_parser("augment-linked", help="Create a new additive inventory derivative from read-only current Catalog evidence")
    linked.add_argument("--inventory", type=Path, required=True)
    linked.add_argument("--catalog-evidence", type=Path, required=True)
    linked.add_argument("--output", type=Path, required=True, help="New JSON under work; existing inventories are never overwritten")
    tiers = sub.add_parser("augment-tiers", help="Add immutable current21 all-tier sources without changing original inventory fields")
    tiers.add_argument("--inventory", type=Path, required=True)
    tiers.add_argument("--catalog-evidence", type=Path, required=True)
    tiers.add_argument("--catalog-proof", type=Path, required=True)
    tiers.add_argument("--output", type=Path, required=True)
    migration = sub.add_parser("migrate", help="Explicitly migrate Schema1 to bounded immutable record shards")
    migration.add_argument("--inventory", type=Path, required=True)
    migration.add_argument("--ledger", type=Path, default=DEFAULT_LEDGER)
    migration.add_argument("--backup", type=Path, required=True, help="Exact premigration copy under work/tmp; must not exist")
    migration.add_argument("--max-shard-bytes", type=int, default=MAX_RECORD_FILE_BYTES)
    road_policy = sub.add_parser("road-source-policy", help="Compose unchanged lane-tail policy with explicit actual Road registration qualification")
    for name in ('inventory','tail-policy','output'):
        road_policy.add_argument('--'+name,type=Path,required=True)
    road_policy.add_argument('--ledger',type=Path,default=DEFAULT_LEDGER)
    policy = sub.add_parser("source-policy", help="Bind an actual current lane-tail source export without rewriting formal inventories")
    for name in ('inventory','current-export','current-export-proof','product-proof','product-sources','policy-implementation','baseline-view','output'):
        policy.add_argument('--'+name,type=Path,required=True)
    policy.add_argument('--ledger',type=Path,default=DEFAULT_LEDGER)
    args = parser.parse_args()
    if args.command == 'road-source-policy':
        from skill_release_road_sources import prepare_policy
        result = prepare_policy(ROOT,args.inventory,args.tail_policy,load_ledger(args.ledger),args.output)
        print(json.dumps({'Policy':result}))
        return
    if args.command == 'source-policy':
        from skill_release_source_policy import prepare_policy
        return prepare_policy(args, ROOT, load_ledger)
    {"build": build, "record": record, "migrate": migrate, "augment-linked": augment_linked,"augment-tiers":augment_tiers}[args.command](args)


if __name__ == "__main__":
    main()
