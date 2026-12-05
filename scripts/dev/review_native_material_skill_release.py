"""Independently audit one retained native material cast and Confirmed inventory.

No game connection, PG, native input or ledger writes. Existing ordinary release
evidence is replayed in memory; the only output is a new immutable cost review.
"""
import argparse
import contextlib
import copy
import ctypes
import datetime as dt
import hashlib
import io
import json
import re
import struct
import sys
from pathlib import Path
from unittest.mock import patch

sys.dont_write_bytecode = True
import review_native_skill_release as release_tool
from review_dedicated_skill_release import ROOT, read, sha, stamp, u16, u32


def require(value, message):
    if not value:
        raise ValueError(message)


def workspace(path):
    path = Path(path).resolve()
    require(path.is_relative_to(ROOT), "Evidence must stay in the workspace")
    return path


class Reader:
    def __init__(self, raw):
        self.raw, self.at = raw, 0

    def take(self, size):
        require(0 <= size <= len(self.raw) - self.at, "Truncated native inventory field")
        value = self.raw[self.at:self.at + size]
        self.at += size
        return value

    def number(self, size):
        return int.from_bytes(self.take(size), "little")

    def string(self):
        return self.take(self.number(2))


def data_item(reader):
    """Decode the complete current public InventoryPackets DataItem subset.

    Unknown optional masks fail explicitly; they never become guessed lengths.
    RawCount is compared to the real zero-durability snapshot, not named an ID.
    """
    start = reader.at
    template = reader.number(4)
    if template == 0:
        return {"Template": 0, "Raw": reader.raw[start:reader.at], "Offset": start}
    count, field58 = reader.number(2), reader.number(2)
    require(reader.string() == b"", "Unsupported current DataItem text")
    bind = reader.number(1)
    mask = reader.number(7)
    enchantment = sum(1 << bit for bit in range(6, 16))
    combos = sum(1 << bit for bit in range(18, 26))
    allowed = (1 << 0) | (1 << 5) | enchantment | (1 << 16) | combos | sum(1 << bit for bit in (26, 27, 30, 31))
    require(mask & ~allowed == 0 and mask & (1 << 0) and mask & (1 << 30), "Unknown current DataItem optional mask")
    require(mask & enchantment in (0, enchantment) and mask & combos in (0, combos), "Partial current DataItem optional vector")
    require(reader.number(4) == 0xFFFFFFFF, "Unexpected current DataItem base default")
    if mask & (1 << 5):
        reader.take(4)
    if mask & enchantment:
        reader.take(28)
    if mask & (1 << 16):
        reader.take(4)
    if mask & combos:
        reader.take(20)
    if mask & (1 << 26):
        reader.take(2)
    if mask & (1 << 27):
        reader.take(8)
    require(reader.number(2) == 1, "Unexpected current DataItem tail default")
    if mask & (1 << 31):
        reader.take(4)
    return {"Template": template, "RawCount": count, "Field58": field58, "BindFlags": bind,
            "Raw": reader.raw[start:reader.at], "Offset": start}


def final_state(raw):
    reader = Reader(raw)
    require(reader.number(2) == 8383, "Expected an original S8383")
    items, groups = {}, set()
    for _ in range(reader.number(1)):
        capacity, group, size = reader.number(2), reader.number(2), reader.number(2)
        require(group not in groups and size == (capacity + 7) // 8 and capacity > 0, "Invalid native bag group/bitmap")
        groups.add(group)
        bitmap = reader.take(size)
        require(not any(bitmap[i // 8] & (0x80 >> (i % 8)) for i in range(capacity, size * 8)), "Native bag has out-of-capacity items")
        for slot in range(capacity):
            if bitmap[slot // 8] & (0x80 >> (slot % 8)):
                item = data_item(reader)
                require(item["Template"] > 0, "Occupied native bag slot is empty")
                items[(0, group, slot)] = item
    # Public auxiliary attachment groups have a separate, non-DataItem layout.
    auxiliary = set()
    for _ in range(reader.number(1)):
        group, capacity = reader.number(1), reader.number(2)
        require(group not in auxiliary, "Duplicate auxiliary group")
        auxiliary.add(group)
        for _ in range(capacity):
            if reader.number(4):
                require(reader.string() == b"", "Unsupported attachment text")
                reader.take(3)
    require(reader.string() == b"" and reader.at == len(raw), "Incomplete/trailing S8383")
    return items


def inventory_mutation(raw):
    opcode = u16(raw, 0)
    if opcode == 17962:
        reader = Reader(raw)
        reader.take(2)
        address = tuple(reader.number(2) for _ in range(3))  # kind/group/slot
        item = data_item(reader)
        require(reader.at == len(raw), "Trailing S17962")
        return address, item
    if opcode == 52719:
        require(len(raw) == 13 and raw[12] == 1, "Invalid S52719")
        return (u16(raw, 2), u16(raw, 10), u16(raw, 4)), None
    require(opcode == 8831 and len(raw) == 9 and raw[8] == 1, "Invalid S8831")
    return (u16(raw, 2), u16(raw, 6), u16(raw, 4)), None


def material_view(view, actor, material):
    require(view["Material"] == material and view["EligibleInternalContainers"] == [0], "Wrong material or eligible domain")
    containers = {value["Id"]: value for value in view["Containers"]}
    require(len(containers) == len(view["Containers"]) and 0 in containers and containers[0]["Kind"] == 0, "Missing/duplicate real bag container")
    require(len({(value["Kind"], value["GroupId"]) for value in containers.values()}) == len(containers), "Aliased wire containers")
    seen, addresses = set(), set()
    for item in view["Items"]:
        require(type(item["InstanceId"]) is int and item["InstanceId"] > 0 and item["InstanceId"] not in seen, "Invalid/duplicate real instance")
        seen.add(item["InstanceId"])
        require(item["CharacterId"] == actor and item["TemplateId"] == material and type(item["Quantity"]) is int
                and 0 < item["Quantity"] <= 0xFFFF, "Material instance belongs to another source")
        container = containers[item["ContainerId"]]
        address = (item["Kind"], item["Group"], item["Slot"])
        require(address not in addresses and item["Kind"] == container["Kind"] and item["Group"] == container["GroupId"]
                and 0 <= item["Slot"] < container["Capacity"], "Invalid/duplicate real inventory address")
        addresses.add(address)
        require(item["EligibleForCurrentCast"] is (item["ContainerId"] == 0), "False eligible inventory address")
    require(view["EligibleQuantity"] == sum(item["Quantity"] for item in view["Items"] if item["ContainerId"] == 0)
            and view["AllContainerQuantity"] == sum(item["Quantity"] for item in view["Items"]), "Material quantity summary disagrees with instances")
    return containers


def audit_material(bundle):
    """Pure audit of detached evidence; no IO and no success-summary inference."""
    setup, before, cost = bundle["Setup"], bundle["Before"], bundle["Cost"]
    require(len(setup["Members"]) == 1 and setup["Persistent"] and setup["Retained"] and setup["ReleaseAcceptance"], "Need one retained release identity")
    actor, account = setup["Members"][0]["Id"], setup["Members"][0]["AccountId"]
    parent = bundle["ReleaseReview"]
    require(len(parent["Records"]) == 1, "Need one independently passed release record")
    record, audit = parent["Records"][0], parent["Audit"]
    skill = record["SkillId"]
    require(record["Status"] == "已通过" and record["Batch"] == bundle["Batch"] and record["Branch"] == setup["Branch"], "Release context differs")
    definition = next(value for value in bundle["Source"]["Skills"] if value["SkillId"] == skill)
    fields, source = definition["Source"]["RawFields"], definition["Source"]
    require(len(fields) == 87 and definition["Kind"] in (2, 18) and int(fields[28]) == definition["Kind"]
            and int(fields[30]) == int(definition["Flags"]), "Incomplete/inconsistent typed current spell")
    require(re.fullmatch(r"[0-9]+", fields[35]) and 0 < int(fields[35]) <= 0xFFFFFFFF, "Current spell has no qualified material")
    material = int(fields[35])
    require(before["Id"] == cost["Id"] == actor and before["AccountId"] == cost["AccountId"] == account, "Wrong cost character/account")
    require(cost["Before"] == before, "The captured before snapshot changed")
    require(len(before["ActualRequests"]) == len(cost["ActualRequests"]) == 1 and before["ActualRequests"] == cost["ActualRequests"], "Cost audit requires exactly its one original request")
    request = cost["ActualRequests"][0]
    raw_request = bytes.fromhex(request["Hex"])
    actual_input = bundle["Input"].get("NativeInput", bundle["Input"])
    requests = [item for item in actual_input["Inputs"] if item["Phase"].endswith('/actual-input')]
    require(len(requests) == 1 and requests[0] == audit["Request"] and request["At"] == audit["Request"]["At"]
            and request["Hex"] == audit["Request"]["Hex"] and request["Utc"] == audit["Request"]["Utc"], "Cost request does not equal the exact original release request")
    require(len(raw_request) == 10 and u16(raw_request, 0) in (41097, 59811) and u16(raw_request, 2) == skill == request["Skill"]
            and request["Material"] == material and request["RequiredItemRaw"] == fields[35], "Wrong actual request skill/material/family")
    provenance = {key: source[key] for key in ('ClientKey', 'SourceRow', 'SourceTable', 'SourceVersion', 'SourceSha256', 'ResourceHash')}
    require(request["Source"] == {**provenance, "SourceFieldIndex": 35, "RequiredItemRaw": fields[35]}, "Cost provenance differs from typed current source")
    require(source["SourceSha256"] == setup["Source"]["Sha256"] and source["SourceTable"] == 'C_Spell.ini'
            and source["SourceVersion"] == setup["Source"]["Version"], "Cost source is not the current setup source")
    observation = actual_input["ReleaseObservation"]
    receipt = actual_input["Receipt"]
    require(receipt["Character"] == actor and receipt["Skill"] == skill and receipt["RequestHex"] == request["Hex"]
            and receipt["RequestSentTimestamp"] == request["At"] and receipt["RequestSentUtc"] == request["Utc"]
            and receipt["RequestOpcode"] == u16(raw_request, 0), "Cost request differs from the exact actual receipt")
    # The receipt is settled just after the continuous observer completes.
    # Those two recorded instants are distinct, not an invented same-time gate.
    require(request["ObservationEndAt"] == receipt["ObservationEndTimestamp"]
            and observation["EndedAt"] == audit["ActualEndAt"] <= request["ObservationEndAt"]
            and before["ReadStartedAt"] <= before["ReadEndedAt"] < request["At"] < request["ObservationEndAt"], "Invalid original request/read window")
    require(stamp(before["ReadStartedUtc"]) <= stamp(before["ReadEndedUtc"]) < stamp(request["Utc"]), "Invalid pre-login inventory read time")
    admission, release = bundle["Admission"], bundle["Release"]
    require(release["Confirmed"] is True and release["Retained"] is True and audit["Release"] == release, "No exact retained Confirmed release")
    offline, admitted, released = admission["Before"], admission["After"], release["Owner"]
    after = cost["After"]
    require(before["OfflineOwner"] == offline and before["AdmittedOwner"] == admitted, "Wrong before/admitted owner")
    require(offline["OwnerPresent"] is False and offline["LeaseUntilUtcMs"] == 0 and admitted["OwnerPresent"] is True
            and admitted["OwnerEpoch"] == offline["OwnerEpoch"] + 1 and admitted["LeaseUntilUtcMs"] > 0, "Original next owner epoch is not established")
    require(released["OwnerPresent"] is False and released["LeaseUntilUtcMs"] == 0 and released["OwnerEpoch"] == admitted["OwnerEpoch"]
            and released["AssetVersion"] >= admitted["AssetVersion"] >= offline["AssetVersion"]
            and after["OwnerAtConfirmedRelease"] == released == after["OwnerAfterInventoryRead"], "Released owner epoch/version changed across persisted read")
    require(request["ObservationEndAt"] < after["ReadStartedAt"] <= after["ReadEndedAt"]
            and stamp(request["Utc"]) < stamp(after["ReadStartedUtc"]) <= stamp(after["ReadEndedUtc"]), "Persisted after read precedes the original observation")
    require(cost["ConfirmedReleaseWasAwaited"] is True and cost["DroppedInventoryFrames"] == 0 and not before["UnqualifiedSourcesOrRequests"]
            and not cost["UnqualifiedSourcesOrRequests"] and cost["PlanningError"] is None, "Incomplete cost capture/normal release path")
    require(len(before["Materials"]) == len(after["Materials"]) == 1, "Cost material projection is ambiguous")
    first, last = before["Materials"][0], after["Materials"][0]
    containers = material_view(first, actor, material)
    require(containers == material_view(last, actor, material), "Material containers changed")
    eligible = sorted((item for item in first["Items"] if item["ContainerId"] == 0), key=lambda item: item["Slot"])
    require(eligible, "No actual eligible material instance")
    chosen = eligible[0]
    quantity = chosen["Quantity"]
    require(type(quantity) is int and 1 <= quantity <= 0xFFFF, "Unsupported native material quantity")
    expected = [dict(item, Quantity=item["Quantity"] - 1) if item["InstanceId"] == chosen["InstanceId"] else item
                for item in first["Items"] if item["InstanceId"] != chosen["InstanceId"] or quantity > 1]
    require(sorted(expected, key=lambda item: item["InstanceId"]) == sorted(last["Items"], key=lambda item: item["InstanceId"]), "Persisted instance/address/quantity differs from the public one-unit debit")
    require(first["EligibleQuantity"] - last["EligibleQuantity"] == first["AllContainerQuantity"] - last["AllContainerQuantity"] == 1,
            "Actual persisted material delta is not exactly minus one")
    require(len(cost["ExpectedCostSteps"]) == 1 and cost["ExpectedCostSteps"][0]["Request"] == request, "Unbound public planner snapshot")
    plans = cost["ExpectedCostSteps"][0]["PlannedInstances"]
    require(len(plans) == 1 and plans[0]["Consumed"] == 1 and plans[0]["Remaining"] == quantity - 1, "Wrong one-unit planner instance")
    complete_before = plans[0]["Before"]
    require(all(complete_before[key] == chosen[key] for key in ('InstanceId', 'CharacterId', 'TemplateId', 'ContainerId', 'Slot', 'Quantity'))
            and complete_before["Durability"] == 0, "Planner instance differs from the real quantity snapshot")
    wire = cost["ActualInventoryFrames"]
    require(wire and [frame["Sequence"] for frame in wire] == list(range(1, len(wire) + 1))
            and all(a["At"] <= b["At"] and stamp(a["Utc"]) <= stamp(b["Utc"]) for a, b in zip(wire, wire[1:])), "Inventory frame order is incomplete")
    require(all(frame["Opcode"] in (4480, 8383, 17962, 52719, 8831) and u16(bytes.fromhex(frame["Hex"]), 0) == frame["Opcode"] for frame in wire), "Wire metadata differs from original opcode")
    # Both collectors subscribe to the same complete own-player stream before
    # login. Require coverage in BOTH directions: a whole-stream-only debit
    # must not disappear merely because the narrower observer omitted it.
    # UTC is a second observer's timestamp, never a server deadline.
    whole_inventory = [frame for frame in bundle["Whole"] if frame['Id'] in (4480, 8383, 17962, 52719, 8831)]
    require(len(whole_inventory) == len(wire), "Whole/observer inventory coverage differs")
    for frame, original in zip(wire, whole_inventory):
        require(original['Character'] == actor and original['Id'] == frame['Opcode'] and original['Hex'] == frame['Hex']
                and abs((stamp(original['Utc']) - stamp(frame['Utc'])).total_seconds()) < .05,
                "Whole/observer inventory order, bytes or own-player identity differs")
    finals = [frame for frame in wire if frame["Opcode"] == 8383]
    require(len(finals) == 1 and before["ReadEndedAt"] < finals[0]["At"] < request["At"]
            and finals[0]["Hex"] == before["ExpectedInitialFinalStateHex"], "Missing exact pre-request native inventory baseline")
    initial = final_state(bytes.fromhex(finals[0]["Hex"]))
    real_material = {address: item for address, item in initial.items() if item["Template"] == material}
    expected_material = {(item["Kind"], item["Group"], item["Slot"]): item for item in first["Items"] if item["Kind"] == 0}
    require(set(real_material) == set(expected_material), "Native initial material addresses differ from actual before snapshot")
    require(all(real_material[address]["RawCount"] == item["Quantity"] for address, item in expected_material.items()), "Native initial material counts differ from real quantities")
    address = (chosen["Kind"], chosen["Group"], chosen["Slot"])
    raw_before = real_material[address]
    require(raw_before["Field58"] == complete_before["Field58"] and raw_before["BindFlags"] == complete_before["BindFlags"], "Native instance metadata differs from real snapshot")
    if quantity > 1:
        item_after = bytearray(raw_before["Raw"])
        struct.pack_into('<H', item_after, 4, quantity - 1)
        expected_packets = [struct.pack('<HHHH', 17962, *address) + item_after,
            struct.pack('<HHHHHHB', 52719, address[0], address[2], quantity - 1, complete_before["Field58"], address[1], 1)]
        branch = 'quantity-decrement-same-instance'
    else:
        expected_packets = [struct.pack('<HHHHB', 8831, address[0], address[2], address[1], 1),
            struct.pack('<HHHHI', 17962, *address, 0)]
        branch = 'last-unit-instance-removed'
    related = []
    for frame in wire:
        if frame["Opcode"] not in (17962, 52719, 8831):
            continue
        raw = bytes.fromhex(frame["Hex"])
        frame_address, item = inventory_mutation(raw)
        if frame_address in expected_material or item is not None and item["Template"] == material:
            related.append(frame)
    require([bytes.fromhex(frame["Hex"]) for frame in related] == expected_packets, "Exact native material debit notifications are missing, reordered or duplicated")
    require(all(request["At"] <= frame["At"] <= observation["EndedAt"] for frame in related), "Native debit belongs to another request window")
    require(all(frame["At"] < after["ReadStartedAt"] for frame in wire), "Inventory observer continued across the persisted read")
    return {"Character": actor, "AccountId": account, "Skill": skill, "Material": material,
        "CurrentSpellSource": provenance, "ActualRequest": request, "Branch": branch,
        "ActualBeforeInstance": chosen, "ActualAfterInstance": next((item for item in last["Items"] if item["InstanceId"] == chosen["InstanceId"]), None),
        "BeforeEligible": first["EligibleQuantity"], "AfterEligible": last["EligibleQuantity"],
        "BeforeAllContainers": first["AllContainerQuantity"], "AfterAllContainers": last["AllContainerQuantity"],
        "QuantityConsumed": 1, "NativeInitialFrame": finals[0], "ExactNativeDebitFrames": related,
        "ConfirmedOwner": released, "AfterReadOwner": after["OwnerAfterInventoryRead"],
        "RawBeforeDataItemHex": raw_before["Raw"].hex().upper(), "QpcReleaseObservationEndAt": request["ObservationEndAt"],
        "WholeInventoryCoverage": {"WholeFrames": len(whole_inventory), "ObserverFrames": len(wire),
            "Policy": 'all-five-opcode-complete-ordered-bidirectional/v2', "ObserverUtcAssociationMilliseconds": 50},
        "IgnoredAsSuccessProof": ['CostEvidenceEstablished', 'OwnerEpochAndVersionMatched', 'InitialFinalStateMatched',
            'NativeCostUpdatesMatched', 'PersistedMaterialInstancesAndQuantitiesMatched', 'MaterialDeltas', 'ExpectedNativeUpdates'],
        "Boundary": 'One exact current material request, original native inventory/address/count and same normally Confirmed owner persisted instances. No grants/refunds, concurrent cost/durability/exhaustion rate/general effect lifetime/GUI acceptance. Native inventory carries address, not PG InstanceId.'}


def replay_release(bundle, args):
    """Execute the full ordinary reviewer without writing another passed review."""
    original = bundle['ReleaseReview']
    output = ROOT / 'work/tmp' / ('material-release-replay-' + args.run + '-never-written.json')
    require(not output.exists(), 'In-memory replay path already exists')
    argv = ['review_native_skill_release.py', '--run', args.run, '--log-date', args.log_date,
        '--skill', str(original['Records'][0]['SkillId']),
        '--inventory', str(args.inventory), '--output', str(output)]
    if 'NativeInput' in bundle['Input']:
        argv.append('--ordered')
    catalog = args.catalog_evidence
    if catalog is None:
        for value in original['Records'][0]['Evidence']:
            path = ROOT / value
            if 'catalog' in path.name.lower() and path.suffix.lower() == '.json':
                candidate = read(path)
                if 'Effects' in candidate:
                    catalog = path
                    break
    if catalog:
        argv += ['--catalog-evidence', str(catalog)]
    captured = []

    def no_write(path, text, *unused, **kwargs):
        require(path.resolve() == output.resolve(), 'Unexpected ordinary reviewer write')
        captured.append(json.loads(text))
        return len(text)

    with patch.object(sys, 'argv', argv), patch.object(Path, 'write_text', no_write), contextlib.redirect_stdout(io.StringIO()):
        release_tool.main()
    require(len(captured) == 1 and not output.exists(), 'Ordinary replay did not stay in memory')
    replayed = captured[0]
    for name in ('Request', 'Registration', 'Accepted', 'Actions', 'Timing', 'CalculatedRequiredEndAt', 'ActualEndAt', 'Release'):
        require(replayed['Audit'][name] == original['Audit'][name], 'Original ordinary audit differs from full replay: ' + name)
    for name in ('ClassMask', 'Branch', 'SkillId', 'Status', 'Counted', 'Batch', 'InputKind', 'Facts'):
        require(replayed['Records'][0][name] == original['Records'][0][name], 'Original ordinary record differs from full replay: ' + name)
    return {'CompleteReplay': True, 'NoOutputWritten': True, 'Skill': original['Records'][0]['SkillId']}


def freeze_tools(paths):
    sources = {workspace(path): workspace(path).read_bytes() for path in paths}
    identity = '\n'.join(path.relative_to(ROOT).as_posix() + ':' + hashlib.sha256(data).hexdigest() for path, data in sorted(sources.items()))
    folder = ROOT / 'work/tmp/native-material-review-tools' / hashlib.sha256(identity.encode()).hexdigest()
    folder.mkdir(parents=True, exist_ok=True)
    require(len({path.name for path in sources}) == len(sources), 'Tool source basename collision')
    rows, mapping = [], {}
    for path, data in sorted(sources.items()):
        target = folder / path.name
        if target.exists():
            require(target.read_bytes() == data, 'Frozen tool source changed')
        else:
            with target.open('xb') as stream:
                stream.write(data)
        mapping[path] = target
        rows.append({'OriginalSource': path.relative_to(ROOT).as_posix(), 'FrozenSource': target.relative_to(ROOT).as_posix(), 'Sha256': sha(target)})
    metadata = {'Scope': 'Exact executed audit sources and current public codec/planner provenance; mutable original paths are metadata only', 'Sources': rows}
    manifest = folder / 'manifest.json'
    if manifest.exists():
        require(read(manifest) == metadata, 'Frozen tool manifest changed')
    else:
        with manifest.open('x', encoding='utf-8') as stream:
            json.dump(metadata, stream, ensure_ascii=False, indent=2)
            stream.write('\n')
    return mapping, manifest, metadata


def load_bundle(args):
    base = ROOT / 'work/logs' / args.log_date / ('skill-release-' + args.run)
    setup = read(base / 'setup.json')
    require(len(setup['Members']) == 1, 'Need one actual setup identity')
    actor = setup['Members'][0]['Id']
    parent = read(workspace(args.release_review))
    require(len(parent['Records']) == 1, 'Need one ordinary release row')
    input_paths = [workspace(ROOT / value) for value in parent['Records'][0]['Evidence']
        if Path(value).name.startswith(('input-', 'ordered-input-')) and Path(value).suffix == '.json']
    require(len(input_paths) == 1 and input_paths[0].parent == base, 'Original input is missing or ambiguous')
    paths = {'Setup': base / 'setup.json', 'Before': base / f'cast-cost-before-{actor}.json',
        'Cost': base / f'cast-cost-after-{actor}.json', 'Admission': base / f'admission-{actor}.json',
        'Release': base / f'release-{actor}.json', 'Source': base / f'sources-{actor}.json',
        'Whole': base / 'frames.json', 'Wrapper': base / 'wrapper-batch.json', 'Input': input_paths[0]}
    return {'Batch': 'skill-release-' + args.run, 'ReleaseReview': parent, **{key: read(value) for key, value in paths.items()}}, base


def negative_checks(bundle):
    rejected = []

    def negative(name, mutate):
        candidate = copy.deepcopy(bundle)
        mutate(candidate)
        try:
            audit_material(candidate)
        except (ValueError, AssertionError, KeyError, IndexError, StopIteration):
            rejected.append(name)
            return
        raise AssertionError('Unexpected material acceptance: ' + name)

    negative('wrong-setup-character', lambda b: b['Setup']['Members'][0].update(Id=b['Setup']['Members'][0]['Id'] + 1))
    negative('wrong-account', lambda b: b['Before'].update(AccountId=b['Before']['AccountId'] + 1))
    negative('cost-before-replaced', lambda b: b['Cost']['Before'].update(Id=1))
    for name, key, change in [('wrong-request-timestamp', 'At', lambda v: v + 1), ('wrong-request-hex', 'Hex', lambda v: v[:-2] + '01'),
            ('wrong-request-skill', 'Skill', lambda v: v + 1), ('wrong-material', 'Material', lambda v: v + 1),
            ('wrong-observation-end', 'ObservationEndAt', lambda v: v - 1)]:
        def mutate(b, key=key, change=change):
            request = b['Cost']['ActualRequests'][0]
            request[key] = change(request[key])
            b['Before']['ActualRequests'] = copy.deepcopy(b['Cost']['ActualRequests'])
            b['Cost']['Before'] = copy.deepcopy(b['Before'])
        negative(name, mutate)
    negative('unconfirmed-release', lambda b: b['Release'].update(Confirmed=False))
    negative('retained-owner-present', lambda b: b['Release']['Owner'].update(OwnerPresent=True))
    negative('different-after-read-epoch', lambda b: b['Cost']['After']['OwnerAfterInventoryRead'].update(OwnerEpoch=1))
    negative('different-after-read-asset-version', lambda b: b['Cost']['After']['OwnerAfterInventoryRead'].update(AssetVersion=1))
    negative('after-read-before-observation-end', lambda b: b['Cost']['After'].update(ReadStartedAt=b['Cost']['ActualRequests'][0]['At']))
    negative('dropped-inventory-frame', lambda b: b['Cost'].update(DroppedInventoryFrames=1))
    negative('planning-error-is-not-green', lambda b: b['Cost'].update(PlanningError='derived failure'))
    negative('wrong-persisted-quantity', lambda b: b['Cost']['After']['Materials'][0]['Items'][0].update(Quantity=999))
    negative('wrong-persisted-instance', lambda b: b['Cost']['After']['Materials'][0]['Items'][0].update(InstanceId=1))
    negative('wrong-persisted-address', lambda b: b['Cost']['After']['Materials'][0]['Items'][0].update(Slot=29))
    negative('durability-is-not-quantity', lambda b: b['Cost']['ExpectedCostSteps'][0]['PlannedInstances'][0]['Before'].update(Durability=1))
    negative('missing-native-final-state', lambda b: b['Cost'].update(ActualInventoryFrames=[f for f in b['Cost']['ActualInventoryFrames'] if f['Opcode'] != 8383]))
    negative('missing-native-quantity-or-remove', lambda b: b['Cost'].update(ActualInventoryFrames=[f for f in b['Cost']['ActualInventoryFrames'] if f['Opcode'] not in (52719, 8831)]))
    negative('frame-not-in-original-own-stream', lambda b: b.update(Whole=[]))
    negative('original-source-changed', lambda b: b['Cost']['ActualRequests'][0]['Source'].update(SourceSha256='0' * 64))
    negative('summary-green-with-no-real-cost', lambda b: b['Cost'].update(ActualInventoryFrames=[]))
    def replace_wire(candidate, frame, raw):
        old_opcode, old_hex = frame['Opcode'], frame['Hex']
        matches = [value for value in candidate['Whole'] if value['Id'] == old_opcode and value['Hex'] == old_hex
            and abs((stamp(value['Utc']) - stamp(frame['Utc'])).total_seconds()) < .05]
        require(len(matches) == 1, 'Derived wire mutation is ambiguous')
        frame['Opcode'], frame['Hex'] = u16(raw, 0), raw.hex().upper()
        matches[0]['Id'], matches[0]['Hex'] = frame['Opcode'], frame['Hex']

    def wrong_count(b):
        frame = next(value for value in b['Cost']['ActualInventoryFrames'] if value['Opcode'] == 52719)
        raw = bytearray.fromhex(frame['Hex'])
        struct.pack_into('<H', raw, 6, u16(raw, 6) + 1)
        replace_wire(b, frame, raw)
    negative('original-stream-wrong-absolute-native-count', wrong_count)

    def wrong_slot(b):
        frame = next(value for value in b['Cost']['ActualInventoryFrames'] if value['Opcode'] == 17962)
        raw = bytearray.fromhex(frame['Hex'])
        struct.pack_into('<H', raw, 6, u16(raw, 6) + 1)
        replace_wire(b, frame, raw)
    negative('original-stream-wrong-native-address', wrong_slot)

    def before_request(b):
        frame = next(value for value in b['Cost']['ActualInventoryFrames'] if value['Opcode'] == 17962)
        frame['At'] = b['Cost']['ActualRequests'][0]['At'] - 1
    negative('real-native-debit-before-exact-request', before_request)

    def after_window(b):
        frame = next(value for value in b['Cost']['ActualInventoryFrames'] if value['Opcode'] == 52719)
        value = b['Input'].get('NativeInput', b['Input'])
        frame['At'] = value['ReleaseObservation']['EndedAt'] + 1
    negative('real-native-debit-after-complete-observation', after_window)

    def duplicate_update(b):
        wire = b['Cost']['ActualInventoryFrames']
        frame = copy.deepcopy(next(value for value in wire if value['Opcode'] == 52719))
        frame['Sequence'] = len(wire) + 1
        wire.append(frame)
        actual = next(value for value in b['Whole'] if value['Id'] == frame['Opcode'] and value['Hex'] == frame['Hex'])
        b['Whole'].append(copy.deepcopy(actual))
    negative('duplicate-real-native-debit-notification', duplicate_update)

    def whole_only_extra(b):
        index = next(i for i, frame in enumerate(b['Whole']) if frame['Id'] in (52719, 8831))
        extra = copy.deepcopy(b['Whole'][index])
        raw = bytearray.fromhex(extra['Hex'])
        if extra['Id'] == 52719:
            struct.pack_into('<H', raw, 6, max(0, u16(raw, 6) - 1))
        extra['Hex'] = raw.hex().upper()
        extra['Utc'] = (stamp(extra['Utc']) + dt.timedelta(milliseconds=1)).isoformat()
        b['Whole'].insert(index + 1, extra)
    negative('whole-only-additional-same-address-debit', whole_only_extra)

    def whole_only_duplicate(b):
        index = next(i for i, frame in enumerate(b['Whole']) if frame['Id'] == 17962)
        b['Whole'].insert(index + 1, copy.deepcopy(b['Whole'][index]))
    negative('whole-only-duplicate-slot-update', whole_only_duplicate)

    def whole_only_other_address(b):
        index = next(i for i, frame in enumerate(b['Whole']) if frame['Id'] == 17962)
        extra = copy.deepcopy(b['Whole'][index])
        raw = bytearray.fromhex(extra['Hex'])
        struct.pack_into('<H', raw, 6, u16(raw, 6) + 1)
        extra['Hex'] = raw.hex().upper()
        b['Whole'].insert(index + 1, extra)
    negative('whole-only-additional-other-address-update', whole_only_other_address)

    def whole_only_drop(b):
        index = next(i for i, frame in enumerate(b['Whole']) if frame['Id'] == 17962)
        b['Whole'].pop(index)
    negative('whole-only-missing-observed-update', whole_only_drop)

    def whole_only_reorder(b):
        indices = [i for i, frame in enumerate(b['Whole']) if frame['Id'] in (17962, 52719, 8831)]
        b['Whole'][indices[0]], b['Whole'][indices[1]] = b['Whole'][indices[1]], b['Whole'][indices[0]]
    negative('whole-only-reordered-debit', whole_only_reorder)
    return rejected


def positive_boundary_checks(bundle):
    """Derived parser/audit boundaries, explicitly never real native records."""
    # Show that optimistic booleans and expected update summaries are not proof.
    candidate = copy.deepcopy(bundle)
    for key in ('CostEvidenceEstablished', 'OwnerEpochAndVersionMatched', 'InitialFinalStateMatched',
                'NativeCostUpdatesMatched', 'PersistedMaterialInstancesAndQuantitiesMatched'):
        candidate['Cost'][key] = False
    candidate['Cost']['MaterialDeltas'] = []
    candidate['Cost']['ExpectedCostSteps'][0]['ExpectedNativeUpdates'] = []
    audit_material(candidate)

    candidate = copy.deepcopy(bundle)
    baseline = audit_material(candidate)
    chosen = baseline['ActualBeforeInstance']
    require(chosen['Quantity'] > 1, 'Derived last-unit boundary needs a nondepleted original baseline')
    material = baseline['Material']
    before, cost = candidate['Before'], candidate['Cost']
    address = (chosen['Kind'], chosen['Group'], chosen['Slot'])
    first = next(value for value in before['Materials'][0]['Items'] if value['InstanceId'] == chosen['InstanceId'])
    first['Quantity'] = 1
    last = cost['After']['Materials'][0]
    last['Items'] = [value for value in last['Items'] if value['InstanceId'] != chosen['InstanceId']]
    for view in (before['Materials'][0], last):
        view['EligibleQuantity'] = sum(value['Quantity'] for value in view['Items'] if value['ContainerId'] == 0)
        view['AllContainerQuantity'] = sum(value['Quantity'] for value in view['Items'])
    cost['Before'] = copy.deepcopy(before)
    plan = cost['ExpectedCostSteps'][0]['PlannedInstances'][0]
    plan['Before']['Quantity'], plan['Consumed'], plan['Remaining'] = 1, 1, 0

    def replace_wire(frame, raw):
        match = [value for value in candidate['Whole'] if value['Id'] == frame['Opcode'] and value['Hex'] == frame['Hex']
            and abs((stamp(value['Utc']) - stamp(frame['Utc'])).total_seconds()) < .05]
        require(len(match) == 1, 'Derived depletion frame is ambiguous')
        frame['Opcode'], frame['Hex'] = u16(raw, 0), raw.hex().upper()
        match[0]['Id'], match[0]['Hex'] = frame['Opcode'], frame['Hex']

    initial = next(value for value in cost['ActualInventoryFrames'] if value['Opcode'] == 8383)
    raw = bytearray.fromhex(initial['Hex'])
    parsed = final_state(raw)[address]
    struct.pack_into('<H', raw, parsed['Offset'] + 4, 1)
    replace_wire(initial, raw)
    before['ExpectedInitialFinalStateHex'] = initial['Hex']
    cost['Before'] = copy.deepcopy(before)
    updates = baseline['ExactNativeDebitFrames']
    actual_updates = [next(value for value in cost['ActualInventoryFrames'] if value['Sequence'] == old['Sequence']) for old in updates]
    replace_wire(actual_updates[0], struct.pack('<HHHHB', 8831, address[0], address[2], address[1], 1))
    replace_wire(actual_updates[1], struct.pack('<HHHHI', 17962, *address, 0))
    result = audit_material(candidate)
    require(result['Branch'] == 'last-unit-instance-removed' and result['ActualAfterInstance'] is None, 'Last-unit branch failed')
    # A fake zero-count retained instance is never the depleted branch.
    invalid = copy.deepcopy(candidate)
    invalid['Cost']['After']['Materials'][0]['Items'].append(dict(chosen, Quantity=0))
    try:
        audit_material(invalid)
    except ValueError:
        pass
    else:
        raise AssertionError('A depleted zero-count instance was accepted')
    return ['summary-success-booleans-not-used-as-proof', 'derived-last-unit-remove-then-empty-slot-not-real-native',
            'depleted-zero-count-retained-instance-rejected']


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--run', required=True)
    parser.add_argument('--release-review', '--ordinary-review', required=True, type=Path)
    parser.add_argument('--inventory', required=True, type=Path)
    parser.add_argument('--catalog-evidence', type=Path)
    parser.add_argument('--log-date', default='20261020')
    parser.add_argument('--output', type=Path)
    parser.add_argument('--negative-checks', action='store_true')
    args = parser.parse_args()
    require(re.fullmatch(r'[A-Za-z0-9-]+', args.run) and re.fullmatch(r'[0-9]{8}', args.log_date),
            'Explicit original run and YYYYMMDD log directory required')
    require(dt.datetime.strptime(args.log_date, '%Y%m%d').strftime('%Y%m%d') == args.log_date,
            'Original log date must be a valid calendar day')
    output = workspace(args.output or ROOT / 'work/tmp' / ('skill-release-' + args.run + '-material-review.json'))
    require(output.is_relative_to(ROOT / 'work/tmp') and not output.exists(), 'Use a new output under work/tmp; never overwrite retained reviews')
    bundle, base = load_bundle(args)
    wrapper = bundle['Wrapper']
    require(wrapper['ExitCode'] == 0 and wrapper['Run'] == args.run, 'Original native wrapper did not complete')
    originals = list(base.iterdir()) + [workspace(args.release_review), workspace(args.inventory)]
    originals += [workspace(ROOT / value) for value in bundle['ReleaseReview']['Records'][0]['Evidence']]
    if args.catalog_evidence:
        originals.append(workspace(args.catalog_evidence))
    for key, digest in (('BuildProof', 'BuildProofSha256'), ('SourceManifest', 'SourceManifestSha256')):
        path = workspace(ROOT / wrapper[key])
        require(sha(path) == wrapper[digest].lower(), 'Original frozen build/source identity changed')
        originals.append(path)
    build = read(ROOT / wrapper['BuildProof'])
    require(build['BuildExitCode'] == 0 and build['Core'].lower() == wrapper['Core'].lower()
            and build['Dll'].lower() == wrapper['Harness'].lower(), 'Original product/tool pin differs')
    for entry in wrapper['Appends']:
        path = workspace(base / entry['File'])
        require(path.parent == base and sha(path) == entry['Sha256'].lower()
                and path.stat().st_size == entry['End'] - entry['Start'], 'Original append hash/length changed')
    tool_paths = [Path(__file__), ROOT / 'scripts/dev/review_native_skill_release.py',
        ROOT / 'scripts/dev/review_dedicated_skill_release.py', ROOT / 'scripts/dev/skill_release_acceptance.py',
        ROOT / 'src/server/Shared/Impact.Gameplay.Core/Protocol/InventoryPackets.cs',
        ROOT / 'src/server/Shared/Impact.Gameplay.Core/Protocol/AuxiliaryInventoryPackets.cs',
        ROOT / 'src/server/Shared/Impact.Gameplay.Core/Persistence/InventoryConsumption.cs',
        ROOT / 'src/server/Shared/Impact.Gameplay.Core/Persistence/PlayerWeaponResourceStore.Snapshot.cs',
        ROOT / 'tests/Impact.Server.Tests/FiveServiceLiveProtocolTests.RemainingCastCostEvidence.cs']
    tool_paths += [path for path in originals if not path.is_relative_to(ROOT / 'work')]
    mapping, manifest, metadata = freeze_tools(tool_paths)
    executing = {path: sha(path) for path in mapping}
    originals = [mapping.get(path.resolve(), path.resolve()) for path in originals if path.is_file()] + list(mapping.values()) + [manifest]
    hashes = {path.relative_to(ROOT).as_posix(): sha(path) for path in dict.fromkeys(originals)}
    replay = replay_release(bundle, args)
    result = audit_material(bundle)
    negatives = negative_checks(bundle) if args.negative_checks else []
    positives = positive_boundary_checks(bundle) if args.negative_checks else []
    require(all(sha(ROOT / path) == value for path, value in hashes.items()), 'Original evidence changed during material audit')
    require(all(sha(path) == value for path, value in executing.items()), 'Executing audit dependency changed')
    row = copy.deepcopy(bundle['ReleaseReview']['Records'][0])
    row['Facts'].update(ActualNativeQuantityCostMatched=True, SameConfirmedEpochPersistentQuantityMatched=True)
    row['Evidence'] = list(hashes) + [output.relative_to(ROOT).as_posix()]
    before = result['ActualBeforeInstance']
    after = result['ActualAfterInstance']
    row['EffectStatus'] += f"；真实材料{result['Material']}实例{before['InstanceId']}数量{before['Quantity']}→{after['Quantity'] if after else 0}，原生包/同Confirmed持久核对；完整效果另验"
    with output.open('x', encoding='utf-8') as stream:
        json.dump({'Status': 'proven', 'Audit': result, 'OrdinaryReleaseReplay': replay,
            'ReleaseReview': {'Path': workspace(args.release_review).relative_to(ROOT).as_posix(), 'Sha256': sha(args.release_review)},
            'ReviewTools': metadata, 'OriginalHashes': hashes, 'NegativeInMemoryVariantsRejected': negatives,
            'DerivedInMemoryBoundaryChecks': positives,
            'Records': [row]}, stream, ensure_ascii=False, indent=2)
        stream.write('\n')
    print(json.dumps({'Status': 'proven', 'Review': output.relative_to(ROOT).as_posix(), 'Skill': result['Skill'],
        'Material': result['Material'], 'Branch': result['Branch'], 'Before': before['Quantity'], 'After': after['Quantity'] if after else 0,
        'NegativeRejected': len(negatives)}, ensure_ascii=False))
    return 0


if __name__ == '__main__':
    sys.exit(main())
