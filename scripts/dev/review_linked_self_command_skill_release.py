"""Read-only review of an explicit linked self cooldown reset and early native recast.

No damage result, visible Buff, child registration or direct child input is
invented. Missing trigger/early-recast proof produces Records=[] and exit 2.
"""
import argparse
from collections import Counter
import copy
import ctypes
from decimal import Decimal
import hashlib
import json
from pathlib import Path
import re
import struct
import sys
import uuid

sys.dont_write_bytecode = True
from review_dedicated_skill_release import ROOT, native_rank, read, sha, stamp, u16, u32
from review_native_skill_release import concurrent_movement_frame, concurrent_movement_map_audit


class Unproven(Exception):
    """A valid candidate has insufficient actual trigger/early-recast evidence."""


def require(value, message):
    if not value:
        raise AssertionError(message)


def guid(value):
    require(isinstance(value, str), "Missing actual GUID identity")
    result = uuid.UUID(value)
    require(result.int != 0, "Empty GUID is not actual source proof")
    return result


def seconds(value):
    require(isinstance(value, str), "Missing actual TimeSpan")
    match = re.fullmatch(r"(?:(\d+)\.)?(\d{2}):(\d{2}):(\d{2})(?:\.(\d{1,7}))?", value)
    require(match is not None, "Invalid current TimeSpan layout")
    days, hours, minutes, secs, fraction = match.groups()
    require(int(hours) < 24 and int(minutes) < 60 and int(secs) < 60, "TimeSpan component outside domain")
    return (Decimal(int(days or 0) * 86400 + int(hours) * 3600 + int(minutes) * 60 + int(secs))
            + Decimal("0." + (fraction or "0")))


def native_input(document):
    result = document.get("NativeInput", document)
    require(isinstance(result, dict) and isinstance(result.get("Inputs"), list), "Missing actual input document")
    return result


def request_of(data):
    requests = [item for item in data["Inputs"] if item["Phase"].endswith("/actual-input")]
    require(len(requests) == 1, "Need one precise actual input per document")
    return requests[0]


def parsed_logs(lines):
    result = []
    for line in lines:
        match = re.fullmatch(r"\[([^]]+)\] skill cooldown (reset committed|publication sent): (.+)", line)
        if match:
            value = json.loads(match[3], parse_float=Decimal)
            require(isinstance(value, dict), "Invalid actual cooldown JSON log")
            result.append({"Kind": match[2], "Utc": match[1], "Value": value, "Line": line})
    return result


def spell_source(source, skill):
    definitions = [item for item in source["Skills"] if item["SkillId"] == skill]
    require(len(definitions) == 1, "Missing exact original spell source")
    definition = definitions[0]
    fields = definition["Source"]["RawFields"]
    require(len(fields) == 87 and fields[0] == str(skill), "Current complete spell layout differs")
    require(definition["Kind"] in (2, 18), "This review needs an ordinary current parent/recast")
    return definition


def frame_pairs(data, whole, actor):
    request = request_of(data)
    ended = data["ReleaseObservation"]["EndedAt"]
    frames = [(frame, bytes.fromhex(frame["Hex"])) for frame in data["Frames"]
              if request["At"] <= frame["At"] <= ended]
    require(frames and all(type(f["At"]) is int and len(raw) >= 2 and u16(raw, 0) == f["Opcode"]
                           for f, raw in frames), "Raw native frames differ from their metadata")
    require([f["At"] for f, _ in frames] == sorted(f["At"] for f, _ in frames), "Native frame order moved backwards")
    # QPC is captured by the focused observer, UTC by the original whole-stream
    # recorder. Match actual bytes/counts without inventing a delivery offset.
    actual = Counter((f["Id"], f["Hex"].upper()) for f in whole if f["Character"] == actor)
    focused = Counter((f["Opcode"], f["Hex"].upper()) for f, _ in frames)
    require(all(actual[key] >= count for key, count in focused.items()), "Focused bytes/counts missing from whole native original")
    require(not any(f["Opcode"] in (1978, 63186) for f, _ in frames), "Actual failure or cancellation remains")
    return frames


def inspect_input(data, whole, source, actor, skill, frequency, lines, parent_review=None,
                  *, allow_caster_centered=False):
    require(data["Error"] is None and data["Plan"]["Skill"] == skill, "Actual input identity/error differs")
    require(data["Plan"]["InputKind"] == "ordinary", "Other input families need their own precise review")
    require(data["Receipt"]["Character"] == actor and data["Receipt"]["Skill"] == skill,
            "Receipt owner/skill differs from actual bytes")
    require(data["Receipt"]["Accepted"] and not data["Receipt"]["Rejected"]
            and data["Receipt"]["Failures"] == data["Receipt"]["Cancellations"] == 0,
            "Receipt contains rejection/failure/cancellation; it is not acceptance proof by itself")
    definition = spell_source(source, skill)
    fields = definition["Source"]["RawFields"]
    request = request_of(data)
    packet = bytes.fromhex(request["Hex"])
    require(len(packet) == 10 and u16(packet, 2) == skill,
            "Strict ordinary native request length/skill differs")
    source_mode = definition["Targeting"]["TargetMode"]
    caster_centered = allow_caster_centered and source_mode in (0, 1, 2, 3)
    if caster_centered:
        require(parent_review is not None and u16(packet, 0) == 41097
                and u32(packet, 4) == 0 and u16(packet, 8) == 0
                and data["Plan"]["TargetMode"] == source_mode,
                "Caster-centered ordinary parent needs its exact current request and independent review")
        # The zero request target dispatches at the current caster. The actual
        # action must name that actor; a hostile target is never substituted.
        target = actor
    else:
        require(u16(packet, 0) == 59811, "Strict targeted ordinary native request differs")
        target = u32(packet, 4)
        require(target not in (0, actor) and source_mode == 4,
                "Ordinary source/target geometry differs")
    rank, registration = native_rank(whole, skill, request["Utc"])
    observation = data["ReleaseObservation"]
    timing = observation["Context"]["Timing"]
    require(rank > 0 and rank == data["Plan"]["NativeRegisteredValue"] == timing["Registered"]
            == observation["Context"]["ActualRank"], "Actual positive native registration/rank differs")
    require(timing["Skill"] == skill and not timing["Actionless"] and timing["PreparationMilliseconds"] == 0
            and timing["Action"] == int(fields[3]), "Current complete action timing differs")
    require(re.fullmatch(r"[0-9a-fA-F]{64}", timing["MotionSha256"])
            and re.fullmatch(r"[0-9a-fA-F]{64}", timing["KfmSha256"]), "Current Motion/KFM identity is absent")
    require(observation["WindowComplete"] and not observation["TimedOut"] and observation["DroppedFrames"] == 0,
            "Incomplete native End window or dropped frames")
    frames = frame_pairs(data, whole, actor)
    accepts = [(f, raw) for f, raw in frames if f["Opcode"] == 40994 and u16(raw, 2) == skill]
    require(len(accepts) == 1 and len(accepts[0][1]) == 14 and accepts[0][1][4:12] == bytes(8)
            and accepts[0][1][12:] == b"\x01\x00", "Need the one actual successful instant S40994")
    accepted = accepts[0][0]
    scalar = [(f, raw) for f, raw in frames if f["Opcode"] == 16863 and u16(raw, 10) == skill]
    movement_audit = None
    if scalar:
        require(len(scalar) == 1, "Repeated/unbound own scalar action")
        action, raw_action = scalar[0]
        require(len(raw_action) == 39 and u32(raw_action, 6) == target and u32(raw_action, 28) == timing["Action"]
                and raw_action[32:] == bytes(7), "Actual scalar target/action/skip-cooldown layout differs")
        cast, cooldown = u32(raw_action, 2), u32(raw_action, 12)
    elif any(f["Opcode"] == 42606 for f, raw in frames):
        # The public DirectionalAction codec carries one target0 plus one
        # finite XY endpoint. It owns a full action, not a movement packet.
        vector = [(f, raw) for f, raw in frames if f["Opcode"] == 42606]
        require(len(vector) == 1 and parent_review is not None,
                "Directional parent needs one independently reviewed action")
        action, raw_action = vector[0]
        require(fields[38] == '1' and len(raw_action) == 37 and u16(raw_action, 6) == 1 and u32(raw_action, 8) == 0
                and u16(raw_action, 12) == skill and u16(raw_action, 18) == u16(raw_action, 24) == 1
                and u16(raw_action, 30) == 0 and u32(raw_action, 32) == 0xFFFFFFFF and raw_action[36] == 0
                and all(abs(struct.unpack_from('<f', raw_action, p)[0]) <= 3.4028235e38 for p in (20, 26)),
                "Directional parent complete vector layout differs")
        cast, cooldown = u32(raw_action, 2), u32(raw_action, 14)
    else:
        require(parent_review is not None, "The initial/recast must have its own scalar CD/action")
        movement_audit = parent_review["Audit"]["ConcurrentMovementAudit"]
        require(movement_audit is not None, "Parent has no exact independently reviewed movement binding")
        gate = movement_audit["DefinitionGate"]
        require(gate["Owner"] == actor and gate["Skill"] == skill and gate["StartAction"] == timing["Action"]
                and gate["SpellSha256"] == definition["Source"]["SourceSha256"], "Parent movement source changed")
        moving = [(f, raw) for f, raw in frames if concurrent_movement_frame(raw, gate)]
        require(len(moving) == 1, "Need one actual current own movement/action/resource frame")
        action = moving[0][0]
        check = concurrent_movement_map_audit(gate, moving, frames, lines, request, observation["EndedAt"], frequency)
        require(check == movement_audit, "Original parent movement Map cast/owner binding differs")
        cast, cooldown = check["Cast"], None
    require(type(cast) is int and cast > 0 and accepted["At"] <= action["At"], "Action precedes admission or lacks its exact cast")
    required_end = action["At"] + (max(timing["LastHitMilliseconds"], timing["EndMilliseconds"]) + 1500) * frequency // 1000
    require(observation["EndedAt"] >= required_end, "Observation ended before the final full Motion End/tail")
    require(stamp(observation["EndedUtc"]) > stamp(request["Utc"]), "Actual UTC window moved backwards")
    if parent_review is not None:
        audit = parent_review["Audit"]
        require(audit["Request"] == request and audit["Accepted"] == accepted and audit["Actions"] == [action]
                and audit["Timing"] == timing and audit["ActualEndAt"] == observation["EndedAt"],
                "Passed parent review is not this precise actual input")
    return {"Skill": skill, "Request": request, "Registration": registration, "Rank": rank,
            "Accepted": accepted, "Action": action, "Cast": cast, "CooldownTenths": cooldown,
            "Target": target, "Timing": timing, "ActualEndAt": observation["EndedAt"],
            "CalculatedRequiredEndAt": required_end, "ConcurrentMovementAudit": movement_audit}


def qualify_catalog(bundle, parent, child):
    catalog, source, wrapper, setup = (bundle[name] for name in ("Catalog", "Source", "Wrapper", "Setup"))
    require(catalog["CurrentPublicSelfCommandQualified"] is True and catalog["CompleteChildGraphsQualified"] is True,
            "Current public self-command/full child graph qualification is absent")
    require(catalog["CoreSha256"].lower() == wrapper["Core"].lower(), "Catalog is not the actual original native product")
    for field in ("GameSha256", "PackageIndexSha256"):
        require(catalog[field] == setup[field], "Current resource identity differs")
    p, c = catalog["Parent"], catalog["Child"]
    require(p["Skill"] == parent and c["Skill"] == child and parent != child, "Exact separate parent/child differs")
    original_parent = spell_source(source, parent)
    require(p["RawFields"] == original_parent["Source"]["RawFields"] and len(c["RawFields"]) == 87
            and c["RawFields"][0] == str(child), "Current complete parent/child source differs")
    link = re.fullmatch(r"([0-9]+)\$([0-9]+)\$0", p["RawFields"][52])
    require(link is not None and int(link[1]) == child and 0 < int(link[2]) <= 65535, "Exact current RawLink differs")
    require(bundle["Parent"]["Plan"]["LinkedRaw"] == p["RawFields"][52]
            and child in bundle["Parent"]["Plan"]["LinkedChildren"], "Actual linked input plan differs")
    require(c["Kind"] in (2, 18) and c["TargetMode"] == 1 and c["AreaShapeMode"] == 0
            and c["AnimationSelector"] == 0 and c["RawFields"][3] == "-1", "Other linked result family is not self-command")
    require(c["Damage"]["Attribute"] == 7 and all(c["Damage"][key] == 0 for key in
            ("AttackOffset", "Damage", "AttrPlus", "AttrPlusRate")) and c["AdditionalRootEffects"] is None,
            "Self-command cannot substitute for a damage or extra-root family")
    for name in ("SpellSha256", "FormulaSha256"):
        require(p[name] == c[name] and re.fullmatch(r"[0-9a-fA-F]{64}", p[name]), "Current spell/formula identity differs")
    sources = {row["Name"]: row["Sha256"] for row in catalog["SourceInfo"]}
    require(sources["C_Spell.ini"] == p["SpellSha256"] == original_parent["Source"]["SourceSha256"]
            and sources["C_SpellFormula.ini"] == p["FormulaSha256"], "Original Catalog sources differ")
    require(p["EffectIds"] == [int(v) for v in p["RawFields"][62].split(';') if v]
            and c["EffectIds"] == [int(v) for v in c["RawFields"][62].split(';') if v], "Effect ID arrays were replaced by skill IDs")
    require(len(c["EffectIds"]) == len(catalog["Effects"]) == 1, "This strict family needs one complete direct-command root")
    root = catalog["Effects"][0]
    require(root["Effect"] == c["EffectIds"][0] and root["Gaps"] == [] and len(root["RawFields"]) == 63
            and root["RawFields"][0] == str(root["Effect"]) and root["SourceSha256"] == sources["C_Enchant.ini"]
            and root["PeriodicCount"] == root["EndCount"] == 0, "Root source/complete no-tail graph differs")
    reset = root["CooldownReset"]
    require(reset["RequiredProfessionMask"] == 0 and reset["ClearDestinyReleaseGate"] is False,
            "Additional profession reset semantics require another typed review")
    macros = root["Macros"]
    require(len(macros) == 1 and macros[0]["Kind"] == 1085 and macros[0]["Slot"] == reset["SourceSlot"],
            "Exact direct 1085 command/slot differs")
    parameters = macros[0]["Parameters"]
    require(len(parameters) == 6 and all(type(v) in (int, float) and 0 <= v <= 65535 and int(v) == v for v in parameters)
            and reset["Skills"] == [int(v) for v in parameters if v] and reset["Skills"], "Original reset skill array differs")
    fields = c["RootEffects"]
    require(fields is not None and fields["ProbabilityByte"] == int(c["RawFields"][63] or 0)
            and fields["DurationBits"] == int(c["RawFields"][64] or 0)
            and 0 < fields["CandidateProbabilityPercent"] <= 100 and fields["CandidateDurationTenths"] > 0,
            "Current root probability/duration candidate differs")
    return root


def qualify_context(inventory, setup, source, wrapper, catalog, parent, child):
    from skill_release_acceptance import linked_contexts
    for field in ("GameSha256", "PackageIndexSha256"):
        require(inventory[field] == setup[field], "Inventory uses different resources")
    # The common validator also checks the source Catalog/baseline hashes and
    # independently re-derives all legal owner/branch routes.
    contexts = linked_contexts(inventory)
    key = f"{source['Profile']['ClassMask']}:{wrapper['Branch']}:{child}"
    require(key in contexts, "The legal child is absent from the canonical linked contexts")
    context = contexts[key]
    matches = [route for route in context["Sources"] if route["SeedSkillId"] == route["ParentSkillId"] == parent
               and route["ChildSkillId"] == child and route["SkillPath"] == [parent, child]
               and route["Control"] == 0 and route["FamilyCandidate"] == "current-explicit-linked-self-command"
               and route["RawLink"] == catalog["Parent"]["RawFields"][52]
               and route["ParentRootEffectIds"] == catalog["Parent"]["EffectIds"]
               and route["ChildRootEffectIds"] == catalog["Child"]["EffectIds"]]
    require(len(matches) == 1 and context["DirectInput"] is False, "Exact legal branch/root route differs")
    return {"Key": key, "Context": context, "ExactRoute": matches[0]}


def audit_execution(bundle, parent, child, frequency):
    require(type(frequency) is int and frequency > 0, "Actual QPC frequency unavailable")
    wrapper, setup, source, admission, released = (bundle[k] for k in ("Wrapper", "Setup", "Source", "Admission", "Release"))
    require(wrapper["ExitCode"] == 0 and setup["Persistent"] and setup["Retained"] and len(setup["Members"]) == 1,
            "Actual retained singleton native run did not complete")
    actor = setup["Members"][0]["Id"]
    require(source["Profile"]["WeaponExpert"]["SelectedBranch"] == wrapper["Branch"] == setup["Branch"],
            "Actual branch differs")
    require(released["Confirmed"] and released["Retained"] and not released["Owner"]["OwnerPresent"]
            and released["Owner"]["LeaseUntilUtcMs"] == 0 and not admission["Before"]["OwnerPresent"]
            and admission["Before"]["LeaseUntilUtcMs"] == 0 and admission["After"]["OwnerPresent"]
            and released["Owner"]["OwnerEpoch"] == admission["After"]["OwnerEpoch"] == admission["Before"]["OwnerEpoch"] + 1
            and released["Owner"]["AssetVersion"] >= admission["After"]["AssetVersion"], "Exact Confirmed/retained owner lifecycle differs")
    records = bundle["ParentReview"]["Records"]
    require(len(records) == 1 and records[0]["SkillId"] == parent and records[0]["Status"] == "已通过"
            and records[0]["ClassMask"] == source["Profile"]["ClassMask"] and records[0]["Branch"] == wrapper["Branch"],
            "Passed parent review belongs to a different exact input")
    require(all(records[0]["Facts"].get(k) is True for k in ("LegalSource", "PositiveNativeRegistration", "Accepted",
            "ActionOrQualifiedActionlessEffect", "FullObservation", "NoUnexpectedFailureOrCancellation", "ActualConfirmedRelease")),
            "Passed parent lacks its complete independent gates")
    root = qualify_catalog(bundle, parent, child)
    reset_skill = bundle["Initial"]["Plan"]["Skill"]
    require(reset_skill == bundle["Recast"]["Plan"]["Skill"] and reset_skill != child
            and reset_skill in root["CooldownReset"]["Skills"], "Recast is not an actual current reset target")
    for item in bundle["AllInputs"]:
        raw = bytes.fromhex(item["Hex"])
        require(not (len(raw) >= 4 and u16(raw, 0) in (41097, 59811) and u16(raw, 2) == child), "Direct child request is not automatic linked proof")
    lines = bundle["Lines"]
    require(not any(re.search(r"faulted|exception|degraded|unresolved|reject|refus|aborted|consumer-unavailable|unqualified", line, re.I)
                    for line in lines), "Original Map runtime error/rejection remains")
    whole = bundle["Whole"]
    require(whole and all(f["Character"] == actor and u16(bytes.fromhex(f["Hex"]), 0) == f["Id"] for f in whole),
            "Whole original belongs to another connection or differs from raw opcodes")
    first = inspect_input(bundle["Initial"], whole, source, actor, reset_skill, frequency, lines)
    trigger = inspect_input(bundle["Parent"], whole, source, actor, parent, frequency, lines, bundle["ParentReview"])
    recast = inspect_input(bundle["Recast"], whole, source, actor, reset_skill, frequency, lines)
    require(first["Request"]["At"] < first["ActualEndAt"] <= trigger["Request"]["At"]
            < trigger["ActualEndAt"] <= recast["Request"]["At"], "Initial/parent/recast windows overlap or are unordered")
    require(first["Target"] == trigger["Target"] == recast["Target"] and first["Cast"] != recast["Cast"],
            "Recast substituted its target or reused the prior cast")
    require(first["CooldownTenths"] > 0 and first["Timing"] == recast["Timing"], "Original real cooldown/action source is absent or changed")
    require(first["Rank"] == trigger["Rank"] == recast["Rank"] == bundle["Catalog"]["Parent"]["FormulaKey"]
            == bundle["Catalog"]["Child"]["FormulaKey"], "Actual registered formula references differ")
    # Input send is earlier than server admission: this is a conservative
    # earliest expiry, rather than delaying the CD start to a received action.
    natural_deadline = first["Request"]["At"] + first["CooldownTenths"] * frequency // 10
    events = parsed_logs(lines)
    matches = []
    for event in events:
        if event["Kind"] != "reset committed":
            continue
        value = event["Value"]
        diagnostic = value.get("Diagnostic", {})
        origin = diagnostic.get("Source")
        if (isinstance(origin, dict) and value.get("Skill") == reset_skill
                and origin.get("ParentSkillId") == parent and origin.get("ParentCastId") == trigger["Cast"]
                and origin.get("ChildSkillId") == child):
            matches.append(event)
    if not matches:
        raise Unproven("No exact linked child reset committed; a probability miss is not a passed child")
    require(len(matches) == 1, "More than one root/command commit makes this strict source ambiguous")
    commit = matches[0]
    cv, diagnostic = commit["Value"], commit["Value"]["Diagnostic"]
    origin = diagnostic["Source"]
    correlation, instance = guid(origin["Correlation"]), guid(origin["SourceInstanceId"])
    owner = cv["Owner"]
    require(owner["ActorId"] == actor, "Committed reset owner differs")
    token = guid(owner["Token"])
    for name in ("Caster", "Target"):
        require(origin[name]["ActorId"] == actor and guid(origin[name]["Incarnation"]) == token,
                "Committed command caster/target incarnation differs")
    require(origin["SpellSkillId"] == origin["ChildSkillId"] == child
            and origin["RootEffectId"] == origin["SourceEffectId"] == root["Effect"]
            and origin["SourceSlot"] == root["CooldownReset"]["SourceSlot"], "Actual child/root/command slot provenance differs")
    require(diagnostic["RequestedSkillId"] == diagnostic["CooldownGroup"] == reset_skill
            and diagnostic["PublicationRevision"] == cv["Revision"] > 0 and cv["ResetDiagnosticsOmitted"] == 0,
            "Actual command target/group/revision is incomplete")
    applied, previous = seconds(diagnostic["AppliedAt"]), seconds(diagnostic["PreviousEndsAt"])
    require(applied == Decimal(str(cv["SceneElapsedSeconds"])) == Decimal(str(cv["EndsAtSeconds"]))
            and previous > applied, "This exact source did not clear an active old cooldown")
    require(diagnostic["PreviousRepeatUntil"] is None and diagnostic["PreviousRepeatFullCooldownUntil"] is None,
            "Alias/repeat-window resets require a separate full prior-window review")
    require(cv["StopwatchFrequency"] == frequency and trigger["Action"]["At"] <= cv["StopwatchAt"] <= trigger["ActualEndAt"],
            "Reset committed outside the exact admitted parent window or QPC domain")
    require(stamp(trigger["Request"]["Utc"]) <= stamp(commit["Utc"]) <= stamp(bundle["Parent"]["ReleaseObservation"]["EndedUtc"]),
            "Commit UTC is outside this actual parent input")
    publications = []
    for event in events:
        if event["Kind"] == "publication sent" and event["Value"].get("Skill") == reset_skill:
            for entry in event["Value"].get("ResetDiagnostics", []):
                if isinstance(entry.get("Source"), dict) and entry["Source"].get("Correlation") == str(correlation):
                    publications.append(event)
    require(len(publications) == 1, "Need exactly one successfully sent cooldown publication containing this source")
    publication = publications[0]
    pv = publication["Value"]
    require(pv["Observer"] == owner and pv["ResetDiagnosticsOmitted"] == 0 and pv["RemainingTenths"] == 0
            and pv["StopwatchFrequency"] == frequency, "Published owner, complete source set or zero value differs")
    require(pv["ResetDiagnostics"] and diagnostic in pv["ResetDiagnostics"]
            and pv["Revision"] == max(entry["PublicationRevision"] for entry in pv["ResetDiagnostics"]),
            "Actual sent revision did not include the precise committed diagnostic")
    require([entry["PublicationRevision"] for entry in pv["ResetDiagnostics"]]
            == sorted(set(entry["PublicationRevision"] for entry in pv["ResetDiagnostics"])), "Coalesced diagnostic order/uniqueness differs")
    coalesced = []
    for entry in pv["ResetDiagnostics"]:
        prior = [e for e in events if e["Kind"] == "reset committed" and e["Value"].get("Owner") == owner
                 and e["Value"].get("Skill") == reset_skill and e["Value"].get("Revision") == entry["PublicationRevision"]
                 and e["Value"].get("Diagnostic") == entry]
        require(len(prior) == 1 and prior[0]["Value"]["StopwatchAt"] <= pv["SendStartedAt"],
                "Coalesced source has no actual earlier commit/revision")
        coalesced.append(prior[0])
    expected_hex = struct.pack("<HHHIHHI", 3857, 1, 1, 0, 1, 1, reset_skill).hex().upper()
    require(pv["Hex"] == expected_hex and Decimal(str(pv["EndsAtSeconds"])) == applied
            and applied <= Decimal(str(pv["SceneElapsedSeconds"]))
            and cv["StopwatchAt"] <= pv["SendStartedAt"] <= pv["SendCompletedAt"] <= trigger["ActualEndAt"],
            "Actual successful send frame, endpoint or send interval differs")
    clears = [f for f, raw in frame_pairs(bundle["Parent"], whole, actor)
              if raw.hex().upper() == expected_hex and pv["SendStartedAt"] <= f["At"] <= trigger["ActualEndAt"]]
    require(len(clears) == 1, "Need the unique actual native S3857 for this successful reset publication")
    clear = clears[0]
    require(clear["At"] <= recast["Request"]["At"] and pv["SendCompletedAt"] <= recast["Request"]["At"],
            "Early recast was not subsequent to the actual reset publication and clear")
    require(trigger["ActualEndAt"] >= pv["SendCompletedAt"] + 1500 * frequency // 1000,
            "The actual command/publication has no complete observation tail")
    if not (cv["StopwatchAt"] < natural_deadline and clear["At"] < natural_deadline
            and recast["Request"]["At"] < recast["Accepted"]["At"] <= recast["Action"]["At"] < natural_deadline):
        raise Unproven("Reset/accepted recast was not before the conservative earliest old-CD expiry; natural waiting cannot prove reset")
    child_rank, child_registration = native_rank(whole, child, trigger["Request"]["Utc"])
    return {"Initial": first, "Parent": trigger, "Recast": recast, "CommittedReset": commit,
            "SuccessfulPublication": publication, "CoalescedCommits": coalesced, "NativeClear": clear,
            "OriginalWireCooldownTenths": first["CooldownTenths"], "ConservativeNaturalDeadlineAt": natural_deadline,
            "NaturalDeadlinePolicy": "earliest original request send plus actual original wire CD; never a late received action start",
            "RecastActionBeforeEarliestExpiryMilliseconds": (natural_deadline - recast["Action"]["At"]) * 1000 / frequency,
            "CommandPublicationTailMilliseconds": (trigger["ActualEndAt"] - pv["SendCompletedAt"]) * 1000 / frequency,
            "ObservedChildNativeRank": child_rank, "ObservedChildRegistrationFrame": child_registration,
            "SourceCorrelation": str(correlation), "SourceInstance": str(instance), "Release": released,
            "Boundary": "Exact real linked self-command commit and successful publication, original S3857 and genuinely early admitted recast, with complete parent/recast windows. No child damage/Buff/direct request or positive registration is invented. One source/target and cooldown-one family; probability rate, other legal parents, repeat aliases, full effects/formulas and GUI acceptance remain separate."}


def workspace(path):
    path = path.resolve()
    require(path.is_relative_to(ROOT), "Evidence must stay inside the workspace")
    return path


def freeze_tools(paths):
    """Retain exact executed sources without pinning mutable public scripts."""
    sources = {workspace(path): path.read_bytes() for path in paths}
    identity = "\n".join(path.relative_to(ROOT).as_posix() + ":" + hashlib.sha256(content).hexdigest()
                         for path, content in sorted(sources.items()))
    directory = ROOT / "work/tmp/linked-self-command-review-tools" / hashlib.sha256(identity.encode()).hexdigest()
    directory.mkdir(parents=True, exist_ok=True)
    require(len({path.name for path in sources}) == len(sources), "Frozen source names collide")
    mapping, rows = {}, []
    for path, content in sorted(sources.items()):
        snapshot = directory / path.name
        if snapshot.exists():
            require(snapshot.read_bytes() == content, "An existing immutable tool snapshot changed")
        else:
            with snapshot.open("xb") as stream:
                stream.write(content)
        mapping[path] = snapshot
        rows.append({"OriginalSource": path.relative_to(ROOT).as_posix(),
                     "FrozenSource": snapshot.relative_to(ROOT).as_posix(), "Sha256": hashlib.sha256(content).hexdigest()})
    manifest = directory / "manifest.json"
    metadata = {"Scope": "Exact read-only audit execution source evidence; public scripts remain maintainable",
                "Sources": rows}
    if manifest.exists():
        require(read(manifest) == metadata, "An existing immutable tool manifest changed")
    else:
        with manifest.open("x", encoding="utf-8") as stream:
            json.dump(metadata, stream, ensure_ascii=False, indent=2)
            stream.write("\n")
    return mapping, manifest, metadata


def negative_checks(bundle, parent, child, frequency):
    """Mutate only detached in-memory real evidence; never original files."""
    baseline = audit_execution(bundle, parent, child, frequency)
    rejected = []

    def negative(label, mutate):
        candidate = copy.deepcopy(bundle)
        mutate(candidate)
        try:
            audit_execution(candidate, parent, child, frequency)
        except (AssertionError, Unproven, ValueError, KeyError, TypeError, struct.error):
            rejected.append(label)
            return
        raise AssertionError("Negative variant accepted: " + label)

    def alter_log(candidate, kind, mutate):
        for index, line in enumerate(candidate["Lines"]):
            match = re.fullmatch(r"(\[[^]]+\] skill cooldown " + kind + r": )(.+)", line)
            if match:
                value = json.loads(match[2])
                # Select the actual target reset publication, not a different
                # repeat-window/ordinary cooldown update in the same batch.
                if value.get("Skill") == baseline["Recast"]["Skill"]:
                    mutate(value)
                    candidate["Lines"][index] = match[1] + json.dumps(value, separators=(",", ":"))
                    return
        raise AssertionError("Negative setup could not locate its actual log")

    def source_change(candidate, field, value):
        alter_log(candidate, "reset committed", lambda log: log["Diagnostic"]["Source"].__setitem__(field, value))

    negative("missing-current-public-self-command-qualification", lambda b: b["Catalog"].update(CurrentPublicSelfCommandQualified=False))
    negative("missing-complete-child-graph", lambda b: b["Catalog"].update(CompleteChildGraphsQualified=False))
    negative("wrong-current-rawlink", lambda b: b["Catalog"]["Parent"]["RawFields"].__setitem__(52, f"{child + 1}$1$0"))
    negative("wrong-root-array", lambda b: b["Catalog"]["Child"]["EffectIds"].__setitem__(0, child))
    negative("wrong-direct-command-slot", lambda b: b["Catalog"]["Effects"][0]["CooldownReset"].update(SourceSlot=99))
    negative("extra-end-command", lambda b: b["Catalog"]["Effects"][0].update(EndCount=1))
    negative("wrong-root-probability-raw", lambda b: b["Catalog"]["Child"]["RootEffects"].update(ProbabilityByte=0))
    negative("wrong-parent-cast", lambda b: source_change(b, "ParentCastId", baseline["Parent"]["Cast"] + 1))
    negative("wrong-parent-skill", lambda b: source_change(b, "ParentSkillId", parent + 1))
    negative("wrong-child-skill", lambda b: source_change(b, "ChildSkillId", child + 1))
    negative("wrong-executing-spell", lambda b: source_change(b, "SpellSkillId", parent))
    negative("wrong-root-source-effect", lambda b: source_change(b, "SourceEffectId", child))
    negative("wrong-admitted-root", lambda b: source_change(b, "RootEffectId", child))
    negative("wrong-actual-command-slot", lambda b: source_change(b, "SourceSlot", 99))
    negative("null-source-instance", lambda b: source_change(b, "SourceInstanceId", None))
    negative("empty-source-instance", lambda b: source_change(b, "SourceInstanceId", str(uuid.UUID(int=0))))
    negative("wrong-source-instance-versus-publication", lambda b: source_change(b, "SourceInstanceId", str(uuid.uuid4())))
    negative("wrong-command-correlation", lambda b: source_change(b, "Correlation", str(uuid.uuid4())))
    negative("wrong-source-owner-incarnation", lambda b: alter_log(b, "reset committed",
             lambda log: log["Diagnostic"]["Source"]["Caster"].update(Incarnation=str(uuid.uuid4()))))
    negative("missing-original-active-deadline", lambda b: alter_log(b, "reset committed", lambda log: log["Diagnostic"].update(PreviousEndsAt=None)))
    negative("deadline-already-expired", lambda b: alter_log(b, "reset committed",
             lambda log: log["Diagnostic"].update(PreviousEndsAt=log["Diagnostic"]["AppliedAt"])))
    negative("wrong-publication-revision", lambda b: alter_log(b, "publication sent", lambda log: log.update(Revision=log["Revision"] + 1)))
    negative("wrong-publication-source", lambda b: alter_log(b, "publication sent",
             lambda log: log["ResetDiagnostics"][0]["Source"].update(Correlation=str(uuid.uuid4()))))
    negative("wrong-published-owner-lease", lambda b: alter_log(b, "publication sent",
             lambda log: log["Observer"].update(Token=str(uuid.uuid4()))))
    negative("duplicate-coalesced-revision", lambda b: alter_log(b, "publication sent",
             lambda log: log["ResetDiagnostics"].append(copy.deepcopy(log["ResetDiagnostics"][0]))))
    negative("source-list-truncated", lambda b: alter_log(b, "publication sent", lambda log: log.update(ResetDiagnosticsOmitted=1)))
    negative("publication-nonzero-cooldown", lambda b: alter_log(b, "publication sent", lambda log: log.update(RemainingTenths=1)))
    negative("publication-wrong-frame", lambda b: alter_log(b, "publication sent", lambda log: log.update(Hex="0000")))
    negative("publication-start-after-native-clear", lambda b: alter_log(b, "publication sent",
             lambda log: log.update(SendStartedAt=baseline["NativeClear"]["At"] + 1,
                                    SendCompletedAt=baseline["NativeClear"]["At"] + 2)))
    negative("missing-successful-publication", lambda b: b["Lines"].__setitem__(slice(None), [line for line in b["Lines"]
             if "skill cooldown publication sent:" not in line]))
    negative("no-trigger-is-unproven", lambda b: b["Lines"].__setitem__(slice(None), [line for line in b["Lines"]
             if "skill cooldown reset committed:" not in line]))
    negative("missing-original-native-clear", lambda b: b["Parent"]["Frames"].__setitem__(slice(None), [f for f in b["Parent"]["Frames"]
             if f["Hex"].upper() != baseline["NativeClear"]["Hex"].upper()]))
    negative("direct-child-request", lambda b: b["AllInputs"].append({"Hex": struct.pack("<HHIH", 41097, child, 0, 0).hex()}))
    negative("whole-stream-other-owner", lambda b: b["Whole"][0].update(Character=1))
    negative("recast-window-one-tick-short", lambda b: b["Recast"]["ReleaseObservation"].update(EndedAt=baseline["Recast"]["CalculatedRequiredEndAt"] - 1))
    negative("recast-dropped-frame", lambda b: b["Recast"]["ReleaseObservation"].update(DroppedFrames=1))
    negative("parent-observation-missing", lambda b: b["Parent"]["ReleaseObservation"].update(WindowComplete=False))
    negative("parent-wrong-native-rank", lambda b: b["Parent"]["Plan"].update(NativeRegisteredValue=1))
    negative("unconfirmed-release", lambda b: b["Release"].update(Confirmed=False))
    negative("owner-not-released", lambda b: b["Release"]["Owner"].update(OwnerPresent=True))
    negative("wrong-retained-epoch", lambda b: b["Release"]["Owner"].update(OwnerEpoch=0))
    negative("runtime-error", lambda b: b["Lines"].append("[2026-10-20T00:00:00+00:00] injected actual-style exception blocker"))

    def late_recast(candidate):
        shift = baseline["ConservativeNaturalDeadlineAt"] - baseline["Recast"]["Request"]["At"] + frequency
        data = candidate["Recast"]
        for item in data["Inputs"]:
            item["At"] += shift
        for frame in data["Frames"]:
            frame["At"] += shift
        data["ReleaseObservation"]["EndedAt"] += shift
    negative("natural-cooldown-wait-is-not-early-reset", late_recast)
    accepted = []
    later_completion = copy.deepcopy(bundle)
    alter_log(later_completion, "publication sent", lambda log: log.update(SendCompletedAt=baseline["NativeClear"]["At"] + 1))
    audit_execution(later_completion, parent, child, frequency)
    accepted.append("native-receipt-before-successful-send-completion")

    # Prove an earlier active reset can retain its exact identity in a later
    # merged publication without borrowing a later source's null deadline.
    coalesced = copy.deepcopy(bundle)
    additional = copy.deepcopy(baseline["CommittedReset"]["Value"])
    additional["Revision"] += 1
    additional["StopwatchAt"] += 1
    extra = additional["Diagnostic"]
    extra["PublicationRevision"] = additional["Revision"]
    extra["PreviousEndsAt"] = None
    extra["Source"].update(ParentSkillId=parent + 1, Correlation=str(uuid.uuid4()), SourceInstanceId=str(uuid.uuid4()))
    additional_line = f"[{baseline['CommittedReset']['Utc']}] skill cooldown reset committed: " + json.dumps(
        additional, default=lambda value: float(value) if isinstance(value, Decimal) else str(value))
    publication_index = next(index for index, line in enumerate(coalesced["Lines"])
                             if "skill cooldown publication sent:" in line and f'"Skill":{baseline["Recast"]["Skill"]}' in line)
    coalesced["Lines"].insert(publication_index, additional_line)
    alter_log(coalesced, "publication sent", lambda log: (log.update(Revision=additional["Revision"]), log["ResetDiagnostics"].append(extra)))
    audit_execution(coalesced, parent, child, frequency)
    accepted.append("exact-source-retained-in-multi-source-coalesced-publication")
    missing_coalesced = copy.deepcopy(coalesced)
    missing_coalesced["Lines"].remove(additional_line)
    try:
        audit_execution(missing_coalesced, parent, child, frequency)
    except (AssertionError, Unproven):
        rejected.append("coalesced-source-without-actual-commit")
    else:
        raise AssertionError("A coalesced source without an actual commit was accepted")
    return rejected, accepted


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ("input", "recast", "parent-review", "catalog", "inventory", "output"):
        parser.add_argument("--" + name, required=True, type=Path)
    parser.add_argument("--initial", type=Path, help="Original reset-target input; otherwise infer its unique prior input")
    parser.add_argument("--run", required=True)
    parser.add_argument("--log-date", default="20261020")
    parser.add_argument("--parent", required=True, type=int)
    parser.add_argument("--child", required=True, type=int)
    parser.add_argument("--negative-checks", action="store_true")
    args = parser.parse_args()
    require(re.fullmatch(r"[A-Za-z0-9-]+", args.run) and re.fullmatch(r"[0-9]{8}", args.log_date), "Invalid run identity")
    base = workspace(ROOT / "work/logs" / args.log_date / ("skill-release-" + args.run))
    output = workspace(args.output)
    require(output.is_relative_to((ROOT / "work/tmp").resolve()) and not output.exists(), "Use a new immutable output within work/tmp")
    for name in ("input", "recast"):
        require(workspace(getattr(args, name)).parent == base, "Input must belong to the original exact run")
    wrapper, setup = read(base / "wrapper-batch.json"), read(base / "setup.json")
    require(wrapper["Run"] == args.run, "Wrapper belongs to another run")
    require(len(setup["Members"]) == 1, "One actual retained member required")
    actor = setup["Members"][0]["Id"]
    bundle = {"Wrapper": wrapper, "Setup": setup, "Parent": native_input(read(args.input)),
              "Recast": native_input(read(args.recast)), "ParentReview": read(args.parent_review),
              "Catalog": read(args.catalog), "Whole": read(base / "frames.json")}
    for key, prefix in (("Source", "sources"), ("Admission", "admission"), ("Release", "release")):
        bundle[key] = read(base / f"{prefix}-{actor}.json")
    input_paths = [path for path in base.glob("*.json") if (path.name.startswith("input-") or path.name.startswith("ordered-input-"))
                   and "matrix" not in path.name and "plan" not in path.name]
    documents = [(path, native_input(read(path))) for path in input_paths]
    bundle["AllInputs"] = [item for _, data in documents for item in data["Inputs"]]
    if args.initial is None:
        initial = [path for path, data in documents if data["Plan"]["Skill"] == bundle["Recast"]["Plan"]["Skill"]
                   and request_of(data)["At"] < request_of(bundle["Parent"])["At"]]
        require(len(initial) == 1, "Use --initial for an ambiguous prior actual input")
        args.initial = initial[0]
    require(workspace(args.initial).parent == base and len({workspace(args.input), workspace(args.initial), workspace(args.recast)}) == 3,
            "Initial, linked parent and recast must be distinct original inputs")
    bundle["Initial"] = native_input(read(args.initial))
    catalog = bundle["Catalog"]
    helper = ROOT / "scripts/dev/export_linked_self_command_acceptance_catalog.ps1"
    require(catalog["ParentReviewSha256"].lower() == sha(args.parent_review)
            and catalog["HelperSha256"].lower() == sha(helper), "Pinned current Catalog helper/parent review changed")
    core = workspace(Path(catalog["CorePath"]))
    require(sha(core) == catalog["CoreSha256"].lower(), "Original pinned Catalog Core changed")
    originals = [path for path in base.iterdir() if path.is_file()] + [workspace(path) for path in
                 (args.parent_review, args.catalog, args.inventory, args.input, args.initial, args.recast, helper)]
    # Bind every dependency referenced by the passed parent, including its
    # independent timing/Catalog source; don't rewrite an existing review.
    originals += [workspace(ROOT / p) for p in bundle["ParentReview"]["Records"][0]["Evidence"]]
    inventory = read(args.inventory)
    origin = inventory.get("LinkedContextSource", {})
    originals += [workspace(ROOT / origin[name]) for name in ("InputInventory", "CatalogEvidence") if name in origin]
    originals += [Path(__file__).resolve(), ROOT / "scripts/dev/review_native_skill_release.py",
                  ROOT / "scripts/dev/review_dedicated_skill_release.py", ROOT / "scripts/dev/skill_release_acceptance.py"]
    for path_key, hash_key in (("BuildProof", "BuildProofSha256"), ("SourceManifest", "SourceManifestSha256")):
        original = workspace(ROOT / wrapper[path_key])
        require(sha(original) == wrapper[hash_key].lower(), "Original wrapper build/source identity differs")
        originals.append(original)
    build = read(ROOT / wrapper["BuildProof"])
    require(build["Core"].lower() == wrapper["Core"].lower() and build["Dll"].lower() == wrapper["Harness"].lower()
            and build["BuildExitCode"] == 0 and build["SourcesFrozen"] is True and build["ProductArtifactsFrozen"] is True,
            "Original run did not use the exact frozen successful tool/product build")
    tool_paths = [path for path in dict.fromkeys(originals) if path.is_relative_to((ROOT / "scripts").resolve())]
    frozen_tools, frozen_manifest, tool_metadata = freeze_tools(tool_paths)
    executed_hashes = {path: sha(path) for path in frozen_tools}
    originals = [frozen_tools.get(path, path) for path in originals] + [frozen_manifest]
    hashes = {path.relative_to(ROOT).as_posix(): sha(path) for path in dict.fromkeys(originals)}
    logs = []
    for entry in wrapper["Appends"]:
        path = workspace(base / entry["File"])
        require(path.parent == base and sha(path).upper() == entry["Sha256"].upper()
                and path.stat().st_size == entry["End"] - entry["Start"], "Original Map append bytes/hash differ")
        logs += path.read_text(encoding="utf-8-sig").splitlines()
    bundle["Lines"] = logs
    frequency = ctypes.c_longlong()
    require(ctypes.windll.kernel32.QueryPerformanceFrequency(ctypes.byref(frequency)), "QPC frequency query failed")
    frequency = frequency.value
    context = qualify_context(inventory, setup, bundle["Source"], wrapper, catalog, args.parent, args.child)
    negatives, positives = [], []
    try:
        result = audit_execution(bundle, args.parent, args.child, frequency)
        if args.negative_checks:
            negatives, positives = negative_checks(bundle, args.parent, args.child, frequency)
        status, records = "proven", None
    except Unproven as error:
        result, status, records = {"Reason": str(error), "Boundary": "Candidate not proven; no acceptance mark or synthetic input."}, "unproven", []
    require(all(sha(ROOT / path) == digest for path, digest in hashes.items()), "Original evidence changed during read-only review")
    require(all(sha(path) == digest for path, digest in executed_hashes.items()), "Actual executing audit source changed during review")
    if status == "proven":
        facts = {name: True for name in ("LegalSource", "Accepted", "ActionOrQualifiedActionlessEffect", "FullObservation",
                 "NoUnexpectedFailureOrCancellation", "ActualConfirmedRelease", "ParentPositiveNativeRegistration",
                 "CurrentTriggerGraphQualified", "SourceActiveAtInvocation", "ExactTriggeredSkillResult", "NoDirectChildRequest",
                 "ExactCommittedCooldownReset", "ActualNativeCooldownClear", "EarlyNativeRecast")}
        facts["PositiveNativeRegistration"] = False
        records = [{"ClassMask": bundle["Source"]["Profile"]["ClassMask"], "Branch": wrapper["Branch"],
                    "SkillId": args.child, "Status": "已通过", "Counted": True, "Batch": "skill-release-" + args.run,
                    "VerifiedAt": f"{args.log_date[:4]}-{args.log_date[4:6]}-{args.log_date[6:]}", "InputKind": "source-triggered-skill",
                    "EffectStatus": f"真实父{args.parent}触发self-command，准确重置{result['Recast']['Skill']}并在旧CD到期前重新接纳/动作；完整效果另验",
                    "Issue": "仅当前准确父/子根的真实命令结果；其它父、概率率、别名重复窗及完整效果另验。无伪造子直接输入或正登记。",
                    "TriggerSource": {"ParentSkillId": args.parent, "ChildSkillId": args.child,
                        "ParentRootEffectIds": catalog["Parent"]["EffectIds"], "ChildRootEffectIds": catalog["Child"]["EffectIds"],
                        "SourceKind": "current-explicit-linked-self-command", "RawLink": catalog["Parent"]["RawFields"][52]},
                    "Facts": facts, "Evidence": list(hashes) + [output.relative_to(ROOT).as_posix()]}]
    with output.open("x", encoding="utf-8") as stream:
        json.dump({"Status": status, "Audit": result, "LegalLinkedContext": context, "QpcFrequency": frequency,
                   "ReviewTools": tool_metadata,
                   "OriginalHashes": hashes, "NegativeInMemoryVariantsRejected": negatives,
                   "PositiveInMemoryBoundaryVariants": positives, "Records": records},
                  stream, ensure_ascii=False, indent=2, default=lambda value: float(value) if isinstance(value, Decimal) else str(value))
        stream.write("\n")
    print(json.dumps({"Status": status, "Review": output.relative_to(ROOT).as_posix(), "Child": args.child,
                      "Records": len(records)}, ensure_ascii=False))
    return 0 if status == "proven" else 2


if __name__ == "__main__":
    sys.exit(main())
