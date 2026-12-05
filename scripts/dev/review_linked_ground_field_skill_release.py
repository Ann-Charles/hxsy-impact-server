"""Read-only actual linked shape14 field lifecycle and native-result acceptance.

Only real complete originals can emit a passed record. Missing expiry/lifetime,
native child result or source identity emits Records=[] with exit 2.
"""
import argparse
from collections import Counter, defaultdict
import copy
import ctypes
from decimal import Decimal as D
import hashlib
import json
import math
from pathlib import Path
import re
import struct
import sys
import uuid

sys.dont_write_bytecode = True
from review_dedicated_skill_release import ROOT, native_rank, read, sha, stamp, u16, u32
from review_linked_self_command_skill_release import inspect_input, frame_pairs, native_input, request_of
from skill_release_tiers import linked_qualification


class Unproven(Exception):
    def __init__(self,message,partial=None):
        super().__init__(message)
        self.partial=partial


def require(value, message):
    if not value:
        raise AssertionError(message)


def dec(value):
    result = D(str(value))
    require(result.is_finite(), "Nonfinite actual field timing/geometry")
    return result


def identity(value):
    require(isinstance(value, str), "Missing source/target incarnation")
    parsed = uuid.UUID(value)
    require(parsed.int != 0, "Empty incarnation is not actual proof")
    return parsed


def near(a, b, tolerance="0.000002"):
    return abs(dec(a) - dec(b)) <= D(tolerance)


def qualify_cut_outcome(hit):
    """A committed miss is a real zero-damage period, never a positive hit."""
    require(hit['Outcome'] in ('Miss','Hit','Critical') and type(hit['Damage']) is int
            and hit['Damage'] >= 0 and hit['BeforeHp']-hit['AfterHp']==hit['Damage'],
            'Committed outcome/damage/actual HP differs')
    require((hit['Outcome']=='Miss' and hit['Damage']==0) or (hit['Outcome']!='Miss' and hit['Damage']>0),
            'Miss and positive damage are inconsistent')


def qualify_result_outcome(hit, raw):
    """Current TargetedSkillEventPackets flags, with optional positive back-hit."""
    qualify_cut_outcome(hit)
    require(len(raw)==26 and struct.unpack_from('<i',raw,12)[0]==hit['Damage'],
            'Native value differs from committed outcome')
    flags=u32(raw,16)
    valid=flags==8 if hit['Outcome']=='Miss' else (
        bool(flags&1) and not flags&(8|512) and bool(flags&256)==(hit['Outcome']=='Critical'))
    require(valid,'Native outcome flags differ from committed Miss/Hit/Critical')


def parse_logs(lines):
    result = []
    for line in lines:
        match = re.fullmatch(r"\[([^]]+)\] linked ground field lifecycle: (.+)", line)
        if match:
            value = json.loads(match[2], parse_float=D)
            require(isinstance(value, dict), "Invalid lifecycle diagnostic JSON")
            result.append({"Utc": match[1], "Value": value, "Line": line})
    return result


def qualify_target_placement(pairs, target, before, after, born, trigger, child):
    """Bind one applied placement to the committed field center, never a path guess.

    The public scheduler creates the field at its actual parent victim's
    committed position. Other moving-target trajectories remain unqualified.
    """
    moves = [(f, raw) for f, raw in pairs if f['Opcode'] == 44113 and u32(raw, 2) == target]
    require(len(moves) == 1 and target == trigger['Target'],
            'Relocated field target needs one exact parent-victim placement')
    frame, raw = moves[0]
    require(len(raw) == 34 and u16(raw, 10) in (101, 105, 110) and u16(raw, 12) == 0,
            'Only the complete current authoritative placement family is qualified')
    point = {'X':u16(raw, 6)/16, 'Y':u16(raw, 8)/16}
    require(point == after['Position'] == born['Position'] and before['Position'] != point,
            'Placement, final native target and committed victim-centered field differ')
    first = next((f for f, r in pairs if f['Opcode'] == 8941 and u16(r, 2) == child and u32(r, 4) == target), None)
    require(first is not None and trigger['Action']['At'] <= frame['At'] <= trigger['ActualEndAt'],
            'Placement publication must belong to this exact complete action window')
    return {'Target':target, 'Before':before['Position'], 'After':point, 'NativePlacement':frame,
            'BornCenter':born['Position'], 'FirstChildResult':first,
            'NoOtherObservedTargetMovement':True,
            'Boundary':'Public scheduler anchors this field at the committed parent victim position; exact born center, native final placement and no second movement agree. Native placement may be delivered after the first child result; original order is preserved. No interpolated or continuous moving-target trajectory is inferred.'}


def qualify_catalog(bundle, parent, child):
    c, setup, wrapper, source = (bundle[k] for k in ("Catalog", "Setup", "Wrapper", "Source"))
    require(c.get('StaticOnly') is False and c["CurrentPublicGroundFieldQualified"] is True and c["CompleteChildGraphsQualified"] is True,
            "Missing current public field/complete child graph qualification")
    require(c["CoreSha256"].lower() == wrapper["Core"].lower(), "Actual original native/Catalog Core differs")
    require(c.get('OriginalCoreVerifiedBeforeAfter') is True and c.get('OriginalExecutedCoreSha256','').lower()==wrapper['Core'].lower(),
            'Actual executing Core was not verified before/after immutable snapshot')
    require(all(c[k] == setup[k] for k in ("GameSha256", "PackageIndexSha256")), "Current resource identity differs")
    p, ch = c["Parent"], c["Child"]
    require(p["Skill"] == parent and ch["Skill"] == child and parent != child, "Separate actual parent/child differs")
    actual = [s for s in source["Skills"] if s["SkillId"] == parent]
    require(len(actual) == 1 and p["RawFields"] == actual[0]["Source"]["RawFields"], "Original current parent changed")
    for definition in (p, ch):
        f = definition["RawFields"]
        require(len(f) == 87 and f[0] == str(definition["Skill"]) and definition["Kind"] == int(f[28])
                and int(definition["Flags"]) == int(f[30]), "Incomplete/inconsistent current spell row")
        require(definition["EffectIds"] == [int(v) for v in f[62].split(';') if v], "Root IDs substituted with skill IDs")
        require(definition["SpellSha256"] == p["SpellSha256"] and definition["FormulaSha256"] == p["FormulaSha256"],
                "Current spell/formula identities differ")
    link = re.fullmatch(r"([0-9]+)\$([0-9]+)\$0", p["RawFields"][52])
    require(link and int(link[1]) == child and 0 < int(link[2]) <= 65535, "Exact current explicit link differs")
    require(bundle["Parent"]["Plan"]["LinkedRaw"] == p["RawFields"][52]
            and child in bundle["Parent"]["Plan"]["LinkedChildren"], "Actual parent input plan lacks exact child")
    require(ch["Kind"] in (2, 18) and ch["TargetMode"] in (4, 5)
            and ch["TargetMode"] == int(ch["RawFields"][32]) and ch["AreaShapeMode"] == 14
            and ch["AnimationSelector"] == 0 and ch["RawFields"][3] in ("", "-1")
            and ch["Damage"]["Attribute"] in range(7) and ch["AdditionalRootEffects"] is None
            and ch["RawFields"][52] == "", "Other linked execution family requires its own review")
    period_raw, lifetime_raw = int(ch["RawFields"][47]), int(ch["RawFields"][48])
    field = c["GroundField"]
    require(0 < period_raw <= lifetime_raw <= 32767 and near(field["PeriodSeconds"], period_raw/10)
            and near(field["LifetimeSeconds"], lifetime_raw/10) and dec(ch["AreaShapeExtent"]) > 0,
            "Public current field period/lifetime/radius mapping differs")
    visual_raw = ch["RawFields"][46].split('$')
    require(1 <= len(visual_raw) <= 2 and int(visual_raw[0]) > 0
            and (len(visual_raw) == 1 or int(visual_raw[1]) > 0), "Current field visual source differs")
    visual = field["Visual"]
    require(visual["Playable"] is True and visual["Id"] == int(visual_raw[0])
            and visual["Key"] == field["Effect"] and visual["References"], "Resolved current field resource unavailable")
    sources = {s["Name"]: s for s in c["SourceInfo"]}
    require(sources["C_Spell.ini"]["Sha256"] == p["SpellSha256"] == actual[0]["Source"]["SourceSha256"]
            and sources["C_SpellFormula.ini"]["Sha256"] == p["FormulaSha256"], "Canonical source identity differs")
    require(all(r["SourceSha256"] == sources["effect.ini"]["Sha256"] for r in visual["References"]), "Visual reference source identity differs")
    nodes = {n["Effect"]: n for n in c["Effects"]}
    require(len(nodes) == len(c["Effects"]) and ch["EffectIds"], "Duplicate/absent complete graph nodes")
    visiting, visited = set(), set()
    def visit(effect):
        require(effect not in visiting and effect in nodes, "Cycle or omitted complete child graph")
        if effect in visited:
            return
        visiting.add(effect)
        n = nodes[effect]
        require(n["Gaps"] == [] and len(n["RawFields"]) == 63 and n["RawFields"][0] == str(effect)
                and n["SourceSha256"] == sources["C_Enchant.ini"]["Sha256"], "Incomplete current effect graph node")
        for ref in n["ChildEffects"]:
            visit(ref)
        visiting.remove(effect)
        visited.add(effect)
    for effect in ch["EffectIds"]:
        visit(effect)
    require(visited == set(nodes), "Export contains unrelated rather than complete reachable graph nodes")
    root = ch["RootEffects"]
    require(root is not None and root["ProbabilityByte"] == int(ch["RawFields"][63] or 0)
            and root["DurationBits"] == int(ch["RawFields"][64] or 0)
            and 0 < root["CandidateProbabilityPercent"] <= 100 and root["CandidateDurationTenths"] > 0,
            "Current child root duration/probability differs from field lifetime")
    timing = bundle["Parent"]["ReleaseObservation"]["Context"]["Timing"]
    motion = c["ParentMotion"]
    require(p["FormulaKey"] == ch["FormulaKey"] == timing["Registered"], "Child did not inherit this actual registered parent formula")
    require(c["ParentTiming"] == timing and motion["ActionId"] == timing["Action"]
            and motion["SourceSha256"] == timing["MotionSha256"]
            and len(motion["Keys"]) == motion["DeclaredKeyCount"] and any(c["EffectKeys"])
            and len(c["EffectKeys"]) == len(c["HitOffsetsSeconds"]), "Complete actual parent Motion/expanded hit keys differ")
    ends = [k for k in motion["Keys"] if k["Name"] == "end"]
    require(len(ends) == 1 and near(c["ParentAnimationSeconds"], ends[0]["TimeSeconds"])
            and abs(dec(c["ParentAnimationSeconds"])*1000-timing["EndMilliseconds"]) <= 1,
            "Parent full actual Motion End differs")
    return int(link[2])


def audit_execution(bundle, parent, child, frequency):
    wrapper, setup, source, admission, released = (bundle[k] for k in ("Wrapper", "Setup", "Source", "Admission", "Release"))
    require(wrapper["ExitCode"] == 0 and setup["Persistent"] and setup["Retained"] and len(setup["Members"]) == 1,
            "Need one actually completed retained native identity")
    actor = setup["Members"][0]["Id"]
    require(wrapper["Branch"] == setup["Branch"] == source["Profile"]["WeaponExpert"]["SelectedBranch"], "Selected actual branch differs")
    require(released["Confirmed"] and released["Retained"] and released["Owner"]["OwnerPresent"] is False
            and released["Owner"]["LeaseUntilUtcMs"] == 0 and admission["Before"]["OwnerPresent"] is False
            and admission["Before"]["LeaseUntilUtcMs"] == 0 and admission["After"]["OwnerPresent"] is True
            and released["Owner"]["OwnerEpoch"] == admission["After"]["OwnerEpoch"] == admission["Before"]["OwnerEpoch"]+1
            and released["Owner"]["AssetVersion"] >= admission["After"]["AssetVersion"], "Exact normal Confirmed owner release differs")
    require(bundle["ParentReview"]["Audit"]["Release"] == released, "Parent release belongs to another exact run")
    records = bundle["ParentReview"]["Records"]
    require(len(records) == 1 and records[0]["SkillId"] == parent and records[0]["ClassMask"] == source["Profile"]["ClassMask"]
            and records[0]["Branch"] == wrapper["Branch"] and records[0]["Status"] == "已通过", "Exact separately reviewed parent differs")
    maximum = qualify_catalog(bundle, parent, child)
    for item in bundle["AllInputs"]:
        raw = bytes.fromhex(item["Hex"])
        require(not (len(raw) >= 4 and u16(raw, 0) in (41097, 59811) and u16(raw, 2) == child), "Direct child input cannot prove an automatic field")
    lines, whole, data = bundle["Lines"], bundle["Whole"], bundle["Parent"]
    require(not any(re.search(r"faulted|exception|degraded|unresolved|reject|refus|aborted|consumer-unavailable|unqualified|linked target skipped", line, re.I)
                    for line in lines), "Actual runtime failure or unqualified recipient remains")
    require(whole and all(f["Character"] == actor and u16(bytes.fromhex(f["Hex"]), 0) == f["Id"] for f in whole), "Whole own-player original differs")
    trigger = inspect_input(data, whole, source, actor, parent, frequency, lines, bundle["ParentReview"],
                            allow_caster_centered=True)
    pairs = frame_pairs(data, whole, actor)
    start, end = trigger["Request"]["At"], trigger["ActualEndAt"]
    catalog, ch = bundle["Catalog"], bundle["Catalog"]["Child"]
    period, lifetime = dec(catalog["GroundField"]["PeriodSeconds"]), dec(catalog["GroundField"]["LifetimeSeconds"])
    events = [e for e in parse_logs(lines) if e["Value"].get("Source") == actor
              and e["Value"].get("ParentSkill") == parent and e["Value"].get("ParentCast") == trigger["Cast"]
              and e["Value"].get("ChildSkill") == child]
    if not events:
        raise Unproven("No exact actual linked ground-field lifecycle for this parent cast")
    groups = defaultdict(list)
    for e in events:
        v = e["Value"]
        require(v["Phase"] in ("created", "cut-committed", "retired") and type(v["FieldKey"]) is int
                and 0x70000000 < v["FieldKey"] <= 0xffffffff and v["SourceAlive"] is True,
                "Field phase/key or actual living source differs")
        identity(v["SourceIncarnation"])
        require(v["StopwatchFrequency"] == frequency and type(v["StopwatchAt"]) is int and start <= v["StopwatchAt"] <= end,
                "Lifecycle is outside actual parent observation/QPC domain")
        require(near(v["Period"], period) and near(v["Lifetime"], lifetime)
                and near(dec(v["ExpiresAt"])-dec(v["BornAt"]), lifetime), "Runtime field policy differs from current typed mapping")
        require(v["Position"] and all(math.isfinite(float(v["Position"][k])) for k in ("X", "Y")), "Missing finite committed center")
        groups[v["FieldKey"]].append(e)
    require(1 <= len(groups) <= maximum and len({identity(e["Value"]["SourceIncarnation"]) for e in events}) == 1,
            "Actual number of trigger centers or source incarnation differs")
    geometry_before, geometry_after = data["HostileGeometryBeforeInput"], data["HostileGeometryAfterObservation"]
    before = {t["Actor"]: t for t in geometry_before["Targets"]}
    after = {t["Actor"]: t for t in geometry_after["Targets"]}
    require(geometry_before["Owner"] == geometry_after["Owner"] == actor and geometry_before["At"] <= start
            and geometry_after["At"] >= end and before.keys() == after.keys(), "Exact current native geometry/HP endpoints unavailable")
    source_position = geometry_before["LastNativeOwnerPosition"]
    field_frames = [(f, raw) for f, raw in pairs if f["Opcode"] == 35255 and len(raw) >= 8 and u16(raw, 6) == child]
    missing_visual = len(field_frames) == 0
    require(missing_visual or len(field_frames) == len(groups), "Need one exact native S35255 per actual created field")
    allcuts, fields, root_frames = [], [], []
    placements = {}
    for key, sequence in sorted(groups.items()):
        require([e["Value"]["StopwatchAt"] for e in sequence] == sorted(e["Value"]["StopwatchAt"] for e in sequence), "Lifecycle order moved backwards")
        require(sequence[0]["Value"]["Phase"] == "created" and sum(e["Value"]["Phase"] == "created" for e in sequence) == 1,
                "Missing/duplicate exact field creation")
        if sequence[-1]["Value"]["Phase"] != "retired":
            raise Unproven("Field has no actual retired terminal in the full original window")
        require(sum(e["Value"]["Phase"] == "retired" for e in sequence) == 1, "Duplicate field retirement")
        born, retired = sequence[0]["Value"], sequence[-1]["Value"]
        require(born["Reason"] is None and retired["Reason"] == "expired" and born["Cuts"] is None and retired["Cuts"] is None,
                "Field retired for source/death/execution/scene causes rather than natural expiry")
        require(near(born["Elapsed"], born["BornAt"]) and near(born["NextAt"], born["BornAt"])
                and 0 <= dec(retired["Elapsed"])-dec(retired["ExpiresAt"]) < period,
                "Field birth/expiry ordering or full period retirement differs")
        require(trigger["Action"]["At"] <= born["StopwatchAt"] <= retired["StopwatchAt"]
                and end >= retired["StopwatchAt"] + 1500*frequency//1000, "Incomplete whole lifetime/retirement observation tail")
        cuts = [e["Value"] for e in sequence[1:-1]]
        require(cuts and all(c["Phase"] == "cut-committed" for c in cuts), "No actual successful periodic cuts")
        expected_next = dec(born["BornAt"])
        for c in cuts:
            require(c["Reason"] is None and near(c["BornAt"], born["BornAt"]) and near(c["ExpiresAt"], born["ExpiresAt"])
                    and c["Position"] == born["Position"] and near(c["NextAt"], expected_next), "Field identity or actual scheduler NextAt changed")
            elapsed = dec(c["Elapsed"])
            require(expected_next <= elapsed < dec(c["ExpiresAt"]) and elapsed-expected_next < period,
                    "Cut committed before its period or skipped a complete period")
            require(c["Cuts"] and len({t["Target"] for t in c["Cuts"]}) == len(c["Cuts"]), "Empty/duplicate target cut is not real damage proof")
            for hit in c["Cuts"]:
                target = hit["Target"]
                identity(hit["TargetIncarnation"])
                qualify_cut_outcome(hit)
                require(target in before and hit["ChildRootEffects"] == ch["EffectIds"]
                        and hit["AfterHp"] > 0, "Cut target/root/outcome/actual HP damage differs or target died early")
                position = before[target]['Position']
                if position != after[target]['Position']:
                    placement = qualify_target_placement(pairs, target, before[target], after[target], born, trigger, child)
                    require(placements.setdefault(target, placement) == placement, 'Target placement changed during the field')
                    position = placement['After']
                require(math.dist(
                    [float(born["Position"][k]) for k in ("X", "Y")], [float(position[k]) for k in ("X", "Y")]) <= float(ch["AreaShapeExtent"]),
                    "Actual stationary target is outside the conservative field radius")
                allcuts.append({"FieldKey":key,"Elapsed":c["Elapsed"],"CommittedAt":c["StopwatchAt"],**hit})
            expected_next = elapsed + period
        require(expected_next >= dec(born["ExpiresAt"]) and near(retired["NextAt"], expected_next), "Missing final eligible successful period before expiry")
        native = [(f, raw) for f, raw in field_frames if u32(raw, 2) == key]
        f=None
        if not missing_visual:
            require(len(native) == 1, "S35255 visual key differs from this actual field")
            f, raw = native[0]
            require(len(raw) == 45 and u32(raw, 8) == actor and raw[36:] == struct.pack('<IHHB',0xffffffff,0,0,0)
                    and near(struct.unpack_from('<f',raw,20)[0],0) and near(struct.unpack_from('<f',raw,32)[0],0), "Actual S35255 identity/layout differs")
            require(all(near(struct.unpack_from('<f',raw,12+4*i)[0],source_position[k],"0.0002") for i,k in enumerate(("X","Y")))
                    and all(near(struct.unpack_from('<f',raw,24+4*i)[0],born["Position"][k],"0.0002") for i,k in enumerate(("X","Y")))
                    and born["StopwatchAt"] <= f["At"] < retired["StopwatchAt"], "Actual native field source/center/timing differs")
        fields.append({"FieldKey":key,"Created":sequence[0],"Cuts":sequence[1:-1],"Retired":sequence[-1],"NativeField":f,
                       "PostRetirementMilliseconds":(end-retired["StopwatchAt"])*1000/frequency})
    allcuts.sort(key=lambda c:(c["CommittedAt"],c["Target"]))
    target_last, target_incarnations = {}, {}
    for cut in allcuts:
        target = cut['Target']
        token = identity(cut['TargetIncarnation'])
        require(target_incarnations.setdefault(target,token) == token,
                "A reused target actor ID changed incarnation during this field")
        require(before[target]['Hp'] >= cut['BeforeHp'] >= cut['AfterHp'] >= after[target]['Hp']
                and cut['BeforeHp'] <= target_last.get(target,before[target]['Hp']),
                "Committed cut HP is outside actual endpoints or moves backwards")
        target_last[target] = cut['AfterHp']
    results = [(f, raw) for f, raw in pairs if f["Opcode"] == 8941 and u16(raw, 2) == child]
    require(len(results) == len(allcuts), "Actual child damage result count differs from complete committed cuts")
    for cut, (f, raw) in zip(allcuts, results):
        qualify_result_outcome(cut,raw)
        require(len(raw) == 26 and u32(raw, 8) == actor and u32(raw, 4) == cut["Target"]
                and cut["CommittedAt"] <= f["At"] <= cut["CommittedAt"]+int(period*frequency), "Native child result does not bind exact committed cut")
        cut["NativeResult"] = f
        if cut['Outcome']=='Miss':
            continue
        matching = []
        for bf, br in pairs:
            if bf["Opcode"] == 17501 and len(br) in (34,38) and u32(br,2) == cut["Target"] and u32(br,6) in ch["EffectIds"] and u32(br,25) != 0:
                if cut["CommittedAt"] <= bf["At"] <= cut["CommittedAt"]+int(period*frequency):
                    matching.append(bf)
        require(matching, "Committed child root has no actual exact target/native-source Buff publication")
        root_frames += matching
    # Match both directions against the whole stream for this exact request
    # window. A focused observer cannot hide an extra field or child result.
    opcodes = {35255,8941}
    def related(op, raw):
        return op == 35255 and len(raw)>=8 and u16(raw,6)==child or op == 8941 and len(raw)>=4 and u16(raw,2)==child
    whole_related = Counter((f['Id'],f['Hex'].upper()) for f in whole if f['Id'] in opcodes
        and stamp(trigger['Request']['Utc']) <= stamp(f['Utc']) <= stamp(data['ReleaseObservation']['EndedUtc'])
        and related(f['Id'],bytes.fromhex(f['Hex'])))
    focused_related = Counter((f['Opcode'],f['Hex'].upper()) for f,raw in pairs if f['Opcode'] in opcodes and related(f['Opcode'],raw))
    require(whole_related == focused_related, "Whole/focused child result or field stream is not bidirectional")
    direct_sum, hp_sum, effect_sum = defaultdict(int), defaultdict(int), defaultdict(int)
    for f, raw in pairs:
        if f['Opcode']==8941 and len(raw)==26 and u32(raw,4) in before:
            require(u32(raw,8)==actor and u16(raw,2) in (parent,child), "Another spell/source obscures exact field HP attribution")
            value, flags = struct.unpack_from('<iI',raw,12)
            if value > 0 and not flags&(8|512): direct_sum[u32(raw,4)] += value
        elif f['Opcode']==53742 and len(raw)==12 and u16(raw,6)==0 and u32(raw,2) in before:
            hp_sum[u32(raw,2)] += struct.unpack_from('<i',raw,8)[0]
        elif f['Opcode']==45144 and len(raw)>=22 and u32(raw,6) in before and u16(raw,14)==0:
            require(u32(raw,2)==actor and len(raw)==22+4*u16(raw,16), "Unbound effect HP attribution")
            effect_sum[u32(raw,6)] += sum(struct.unpack_from('<i',raw,18+4*i)[0] for i in range(u16(raw,16)))
    for target in before:
        require(before[target]['Hp'] > after[target]['Hp'] > 0 and hp_sum[target] == -direct_sum[target]
                and after[target]['Hp']-before[target]['Hp'] == hp_sum[target]+effect_sum[target],
                "Actual native HP and spell/effect channels do not close independently")
    child_rank, child_reg = native_rank(whole,child,trigger['Request']['Utc'])
    positive=[c for c in allcuts if c['Damage']>0 and c['Outcome']!='Miss']
    if not positive:
        raise Unproven('A fully observed all-miss field does not yet prove a positive child result')
    result = {'Parent':trigger,'Fields':fields,'CommittedCuts':allcuts,'ChildCutCount':len(allcuts),'ChildMissCount':sum(c['Outcome']=='Miss' for c in allcuts),'ChildPositiveCount':len(positive),
            'ChildPositiveSum':sum(c['Damage'] for c in allcuts),'WholeChildStreamBijection':True,
            'NativeChildRootFrames':list({f['At']:f for f in root_frames}.values()),
            'DirectOwnSpellDamageByTarget':dict(direct_sum),'NativeHpDeltaByTarget':dict(hp_sum),'EffectHpDeltaByTarget':dict(effect_sum),
            'ObservedChildNativeRank':child_rank,'ObservedChildRegistrationFrame':child_reg,'Release':released,
            'Boundary':'Complete real finite stationary field creation, successful shared periods, living-source natural expiry and native visual/results/HP. Current local radius/timing, one real source/geometry only; root Buff full duration/stack/attributes, other targets/maximum centers, official formulas and GUI remain separate.'}
    if placements:
        result['TargetPlacementAudit'] = list(placements.values())
    if missing_visual:
        raise Unproven('Actual complete lifecycle/results/HP observed, but S35255 is absent from both focused/whole native capture; Map send log is not a raw frame. Child remains unaccepted.',result)
    return result


def workspace(path):
    path = Path(path).resolve()
    require(path.is_relative_to(ROOT), "Evidence must stay inside workspace")
    return path


def freeze_tools(paths):
    sources = {workspace(p):workspace(p).read_bytes() for p in paths}
    identity_text = '\n'.join(p.relative_to(ROOT).as_posix()+':'+hashlib.sha256(b).hexdigest() for p,b in sorted(sources.items()))
    folder = ROOT/'work/tmp/linked-ground-field-review-tools'/hashlib.sha256(identity_text.encode()).hexdigest()
    folder.mkdir(parents=True,exist_ok=True)
    require(len({p.name for p in sources})==len(sources),"Frozen dependency names collide")
    mapping, rows = {}, []
    for p,b in sorted(sources.items()):
        target=folder/p.name
        if target.exists(): require(target.read_bytes()==b,"Frozen dependency changed")
        else:
            with target.open('xb') as stream: stream.write(b)
        mapping[p]=target
        rows.append({'OriginalSource':p.relative_to(ROOT).as_posix(),'FrozenSource':target.relative_to(ROOT).as_posix(),'Sha256':hashlib.sha256(b).hexdigest()})
    manifest=folder/'manifest.json';metadata={'Scope':'Exact executed read-only tool and public Catalog/runtime/codec source provenance; mutable originals are metadata only','Sources':rows}
    if manifest.exists(): require(read(manifest)==metadata,"Frozen manifest changed")
    else:
        with manifest.open('x',encoding='utf-8') as stream: json.dump(metadata,stream,ensure_ascii=False,indent=2);stream.write('\n')
    return mapping,manifest,metadata


def negative_checks(bundle,parent,child,frequency):
    baseline=audit_execution(bundle,parent,child,frequency)
    rejected=[]
    def negative(name,change):
        b=copy.deepcopy(bundle);change(b)
        try: audit_execution(b,parent,child,frequency)
        except (AssertionError,Unproven,ValueError,KeyError,TypeError,struct.error):rejected.append(name);return
        raise AssertionError('Negative variant accepted: '+name)
    def alter(b,phase,change):
        for i,line in enumerate(b['Lines']):
            match=re.fullmatch(r'(\[[^]]+\] linked ground field lifecycle: )(.+)',line)
            if match:
                v=json.loads(match[2])
                if v.get('Phase')==phase and v.get('ParentSkill')==parent and v.get('ChildSkill')==child:
                    change(v);b['Lines'][i]=match[1]+json.dumps(v,separators=(',',':'));return
        raise AssertionError('Negative variant lacks original phase')
    def alter_positive(b,change):
        for i,line in enumerate(b['Lines']):
            match=re.fullmatch(r'(\[[^]]+\] linked ground field lifecycle: )(.+)',line)
            if match:
                v=json.loads(match[2])
                if v.get('Phase')=='cut-committed' and v.get('ParentSkill')==parent and v.get('ChildSkill')==child and v.get('Cuts') and v['Cuts'][0]['Damage']>0:
                    change(v);b['Lines'][i]=match[1]+json.dumps(v,separators=(',',':'));return
        raise AssertionError('Negative variant lacks an original positive cut')
    negative('missing-public-field-qualification',lambda b:b['Catalog'].update(CurrentPublicGroundFieldQualified=False))
    negative('unsupported-field-target-mode',lambda b:b['Catalog']['Child'].update(TargetMode=6))
    negative('field-target-mode-must-match-original',lambda b:b['Catalog']['Child'].update(TargetMode=5 if b['Catalog']['Child']['TargetMode']==4 else 4))
    negative('static-only-catalog-is-not-native',lambda b:b['Catalog'].update(StaticOnly=True))
    parent_request = bytes.fromhex(request_of(bundle['Parent'])['Hex'])
    if u16(parent_request, 0) == 41097:
        def change_request(b, offset, value):
            raw = bytearray.fromhex(request_of(b['Parent'])['Hex'])
            raw[offset:offset+len(value)] = value
            request_of(b['Parent'])['Hex'] = raw.hex()
        negative('caster-centered-parent-nonzero-request-target',
                 lambda b:change_request(b, 4, struct.pack('<I', 1)))
        negative('caster-centered-parent-targeted-request-substitution',
                 lambda b:change_request(b, 0, struct.pack('<H', 59811)))
        negative('caster-centered-parent-nonzero-reserved-tail',
                 lambda b:change_request(b, 8, struct.pack('<H', 1)))
        negative('caster-centered-parent-plan-mode-mismatch',
                 lambda b:b['Parent']['Plan'].update(TargetMode=4))
    negative('unverified-original-core',lambda b:b['Catalog'].update(OriginalCoreVerifiedBeforeAfter=False))
    negative('missing-complete-root-graph',lambda b:b['Catalog'].update(CompleteChildGraphsQualified=False))
    negative('wrong-child-root-array',lambda b:b['Catalog']['Child']['EffectIds'].__setitem__(0,parent))
    negative('wrong-current-period',lambda b:b['Catalog']['GroundField'].update(PeriodSeconds=999))
    negative('wrong-current-lifetime',lambda b:b['Catalog']['GroundField'].update(LifetimeSeconds=999))
    negative('missing-current-visual-resource',lambda b:b['Catalog']['GroundField']['Visual'].update(Playable=False))
    negative('wrong-actual-parent-motion',lambda b:b['Catalog']['ParentMotion'].update(ActionId=1))
    negative('runtime-source-dead',lambda b:alter(b,'retired',lambda v:v.update(SourceAlive=False)))
    negative('premature-source-retirement',lambda b:alter(b,'retired',lambda v:v.update(Reason='source-retiring')))
    negative('wrong-source-incarnation',lambda b:alter(b,'cut-committed',lambda v:v.update(SourceIncarnation=str(uuid.uuid4()))))
    negative('wrong-parent-cast',lambda b:alter(b,'created',lambda v:v.update(ParentCast=v['ParentCast']+1)))
    negative('duplicate-created-phase',lambda b:alter(b,'cut-committed',lambda v:v.update(Phase='created')))
    negative('wrong-field-key',lambda b:alter(b,'cut-committed',lambda v:v.update(FieldKey=v['FieldKey']+1)))
    negative('wrong-qpc-frequency',lambda b:alter(b,'cut-committed',lambda v:v.update(StopwatchFrequency=1)))
    negative('early-natural-retirement',lambda b:alter(b,'retired',lambda v:v.update(Elapsed=v['ExpiresAt']-.01)))
    negative('wrong-periodic-next-at',lambda b:alter(b,'cut-committed',lambda v:v.update(NextAt=v['NextAt']+1)))
    negative('wrong-cut-root',lambda b:alter(b,'cut-committed',lambda v:v['Cuts'][0].update(ChildRootEffects=[parent])))
    negative('wrong-cut-hp',lambda b:alter(b,'cut-committed',lambda v:v['Cuts'][0].update(AfterHp=v['Cuts'][0]['AfterHp']+1)))
    negative('positive-damage-cannot-become-miss',lambda b:alter_positive(b,lambda v:v['Cuts'][0].update(Outcome='Miss')))
    positive_hit=next(c for c in baseline['CommittedCuts'] if c['Damage']>0)
    require(positive_hit['Outcome']!='Miss','Positive negative-case setup differs')
    # Outcome-only mutations are genuine changes even if the first real
    # period happened to be a legal random miss.
    negative('early-target-death',lambda b:alter(b,'cut-committed',lambda v:v['Cuts'][0].update(AfterHp=0)))
    negative('missing-expired-terminal',lambda b:b['Lines'].__setitem__(slice(None),[l for l in b['Lines'] if not ('linked ground field lifecycle:' in l and '"Phase":"retired"' in l)]))
    negative('missing-native-field',lambda b:b['Parent']['Frames'].__setitem__(slice(None),[f for f in b['Parent']['Frames'] if f['Opcode']!=35255]))
    negative('missing-native-child-result',lambda b:b['Parent']['Frames'].__setitem__(slice(None),[f for f in b['Parent']['Frames'] if not(f['Opcode']==8941 and u16(bytes.fromhex(f['Hex']),2)==child)]))
    def change_frame(b,opcode,offset,value,fmt='<I',actor=None):
        f=next(f for f in b['Parent']['Frames'] if f['Opcode']==opcode and (opcode!=8941 or u16(bytes.fromhex(f['Hex']),2)==child)
            and (actor is None or u32(bytes.fromhex(f['Hex']),2)==actor))
        original=f['Hex'].upper()
        raw=bytearray.fromhex(f['Hex']);struct.pack_into(fmt,raw,offset,value);f['Hex']=raw.hex().upper()
        whole=next(x for x in b['Whole'] if x['Id']==opcode and x['Hex'].upper()==original)
        whole['Hex']=f['Hex']
    negative('wrong-native-field-key',lambda b:change_frame(b,35255,2,1))
    negative('wrong-native-field-source',lambda b:change_frame(b,35255,8,1))
    negative('wrong-native-field-center',lambda b:change_frame(b,35255,24,99999.0,'<f'))
    negative('wrong-native-child-source',lambda b:change_frame(b,8941,8,1))
    negative('wrong-native-child-damage',lambda b:change_frame(b,8941,12,1))
    if baseline.get('TargetPlacementAudit'):
        target = baseline['TargetPlacementAudit'][0]['Target']
        negative('wrong-target-placement-coordinate',lambda b:change_frame(b,44113,6,1,'<H',actor=target))
        negative('unsupported-target-placement-mode',lambda b:change_frame(b,44113,10,7,'<H',actor=target))
        negative('missing-exact-target-placement',lambda b:b['Parent']['Frames'].__setitem__(slice(None),[f for f in b['Parent']['Frames'] if not(f['Opcode']==44113 and u32(bytes.fromhex(f['Hex']),2)==target)]))
        negative('second-target-movement-is-unqualified',lambda b:b['Parent']['Frames'].append(copy.deepcopy(next(f for f in b['Parent']['Frames'] if f['Opcode']==44113 and u32(bytes.fromhex(f['Hex']),2)==target))))
    if baseline['Parent']['Action']['Opcode'] == 42606:
        negative('wrong-directional-target-count',lambda b:change_frame(b,42606,6,2,'<H'))
        negative('wrong-directional-skill',lambda b:change_frame(b,42606,12,child,'<H'))
        negative('directional-nonfinite-endpoint',lambda b:change_frame(b,42606,20,float('nan'),'<f'))
        negative('directional-incomplete-terminal',lambda b:change_frame(b,42606,36,1,'<B'))
    negative('whole-extra-child-result',lambda b:b['Whole'].append(copy.deepcopy(next(f for f in b['Whole'] if f['Id']==8941 and u16(bytes.fromhex(f['Hex']),2)==child))))
    negative('direct-child-input',lambda b:b['AllInputs'].append({'Hex':struct.pack('<HHIH',59811,child,1,0).hex()}))
    def short_tail(b):
        ended=max(v['Retired']['Value']['StopwatchAt'] for v in baseline['Fields'])+int(1.5*frequency)-1
        b['Parent']['ReleaseObservation']['EndedAt']=ended
        b['ParentReview']['Audit']['ActualEndAt']=ended
    negative('short-exact-retirement-tail-after-complete-parent',short_tail)
    negative('unconfirmed-role',lambda b:b['Release'].update(Confirmed=False))
    negative('owner-present',lambda b:b['Release']['Owner'].update(OwnerPresent=True))
    negative('runtime-exception',lambda b:b['Lines'].append('actual-style exception blocker'))
    return rejected


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    for name in ('input','parent-review','catalog','inventory','output'):parser.add_argument('--'+name,required=True,type=Path)
    parser.add_argument('--run',required=True);parser.add_argument('--log-date',default='20261020')
    parser.add_argument('--parent',required=True,type=int);parser.add_argument('--child',required=True,type=int)
    parser.add_argument('--negative-checks',action='store_true')
    args=parser.parse_args()
    require(re.fullmatch(r'[A-Za-z0-9-]+',args.run) and re.fullmatch(r'\d{8}',args.log_date),'Invalid exact run identity')
    base=workspace(ROOT/'work/logs'/args.log_date/('skill-release-'+args.run));output=workspace(args.output)
    require(output.is_relative_to(ROOT/'work/tmp') and not output.exists(),'Use a new immutable output under work/tmp')
    require(workspace(args.input).parent==base,'Input belongs to another native run')
    wrapper,setup=read(base/'wrapper-batch.json'),read(base/'setup.json')
    require(wrapper['Run']==args.run and len(setup['Members'])==1,'Run identity differs')
    actor=setup['Members'][0]['Id']
    bundle={'Wrapper':wrapper,'Setup':setup,'Parent':native_input(read(args.input)), 'ParentReview':read(args.parent_review),
            'Catalog':read(args.catalog),'Whole':read(base/'frames.json')}
    for key,prefix in (('Source','sources'),('Admission','admission'),('Release','release')):bundle[key]=read(base/f'{prefix}-{actor}.json')
    docs=[native_input(read(p)) for p in base.glob('*.json') if p.name.startswith(('input-','ordered-input-')) and 'matrix' not in p.name and 'plan' not in p.name]
    bundle['AllInputs']=[i for d in docs for i in d['Inputs']]
    inventory=read(args.inventory)
    context=linked_qualification(inventory,bundle['Source'],args.parent,args.child,ROOT)
    require(any(r['ParentRootEffectIds']==bundle['Catalog']['Parent']['EffectIds'] and r['ChildRootEffectIds']==bundle['Catalog']['Child']['EffectIds']
        and r['RawLink']==bundle['Catalog']['Parent']['RawFields'][52] and r['Control']==0 for r in context['Routes']),'Actual-tier current linked route differs')
    helper=ROOT/'scripts/dev/export_linked_ground_field_acceptance_catalog.ps1'
    require(bundle['Catalog']['ParentReviewSha256'].lower()==sha(args.parent_review) and bundle['Catalog']['HelperSha256'].lower()==sha(helper),'Catalog helper/parent source changed')
    core=workspace(bundle['Catalog']['CorePath']);require(sha(core)==wrapper['Core'].lower(),'Original pinned Catalog Core changed')
    require(core.name=='Impact.Gameplay.Core.dll' and core.parent.name==wrapper['Core'].lower()
            and core.parent.parent==ROOT/'work/tmp/linked-ground-field-catalog-core','Catalog evidence Core is not content-addressed immutable bytes')
    executed_core=workspace(bundle['Catalog']['OriginalExecutedCorePath'])
    require(executed_core!=core and sha(executed_core)==wrapper['Core'].lower(),'Actual executing Core no longer matches its immutable evidence at review start')
    originals=[p for p in base.iterdir() if p.is_file()]+[workspace(p) for p in (args.parent_review,args.catalog,args.inventory)]+[core]
    originals += [workspace(ROOT/p) for p in bundle['ParentReview']['Records'][0]['Evidence']]
    for name in ('InputInventory','CatalogEvidence','CatalogProof'):
        if name in inventory.get('TierContextSource',{}):originals.append(workspace(ROOT/inventory['TierContextSource'][name]))
    for name in ('InputInventory','CatalogEvidence'):
        if name in inventory.get('LinkedContextSource',{}):originals.append(workspace(ROOT/inventory['LinkedContextSource'][name]))
    for k,h in (('BuildProof','BuildProofSha256'),('SourceManifest','SourceManifestSha256')):
        p=workspace(ROOT/wrapper[k]);require(sha(p)==wrapper[h].lower(),'Original build/source pin changed');originals.append(p)
    build=read(ROOT/wrapper['BuildProof'])
    require(build['BuildExitCode']==0 and build['Core'].lower()==wrapper['Core'].lower() and build['Dll'].lower()==wrapper['Harness'].lower()
            and build['SourcesFrozen'] is True and build['ProductArtifactsFrozen'] is True,'Actual original harness/product frozen pins differ')
    tools=[Path(__file__),helper,ROOT/'scripts/dev/review_native_skill_release.py',ROOT/'scripts/dev/review_dedicated_skill_release.py',
        ROOT/'scripts/dev/review_linked_self_command_skill_release.py',ROOT/'scripts/dev/skill_release_acceptance.py',ROOT/'scripts/dev/skill_release_tiers.py']
    tools += [ROOT/'src/server/Shared/Impact.Gameplay.Core'/p for p in ('Domain/SharedScenePlayerGroundFieldDiagnostics.cs','Domain/SharedScenePlayerLinkedSkills.cs',
        'Domain/SharedScenePlayerOrbitSkills.cs','Scenes/Skills/PlayerSkillExecutionAdapter.Linked.cs','Persistence/ClientData/ClientTargetedSkillCatalog.cs',
        'Persistence/ClientData/ClientEffectCommandFactory.Extended.cs','Protocol/GroundFieldPackets.cs','Protocol/TargetedSkillEventPackets.cs')]
    tools += [p for p in originals if not p.is_relative_to(ROOT/'work')]
    mapping,manifest,metadata=freeze_tools(list(dict.fromkeys(tools)));executing={p:sha(p) for p in mapping}
    originals=[mapping.get(p,p) for p in originals]+list(mapping.values())+[manifest]
    hashes={p.relative_to(ROOT).as_posix():sha(p) for p in dict.fromkeys(originals)}
    bundle['Lines']=[]
    for item in wrapper['Appends']:
        p=workspace(base/item['File']);require(p.parent==base and sha(p)==item['Sha256'].lower() and p.stat().st_size==item['End']-item['Start'],'Original Map append differs')
        bundle['Lines']+=p.read_text(encoding='utf-8-sig').splitlines()
    f=ctypes.c_longlong();require(ctypes.windll.kernel32.QueryPerformanceFrequency(ctypes.byref(f)),'Actual QPC frequency unavailable')
    negatives=[]
    try:
        result=audit_execution(bundle,args.parent,args.child,f.value)
        if args.negative_checks:negatives=negative_checks(bundle,args.parent,args.child,f.value)
        status='proven'
    except Unproven as error:result={'Reason':str(error),'PartialAudit':error.partial};status='unproven'
    require(all(sha(ROOT/p)==h for p,h in hashes.items()) and all(sha(p)==h for p,h in executing.items())
            and sha(executed_core)==wrapper['Core'].lower(),'Original or actual execution dependency changed')
    records=[]
    if status=='proven':
        facts={k:True for k in ('LegalSource','Accepted','ActionOrQualifiedActionlessEffect','FullObservation','NoUnexpectedFailureOrCancellation','ActualConfirmedRelease',
            'ParentPositiveNativeRegistration','CurrentTriggerGraphQualified','SourceActiveAtInvocation','ExactTriggeredSkillResult','NoDirectChildRequest',
            'CompleteGroundFieldLifetime','NaturalExpiredRetirement','ExactGroundFieldNativeVisual','WholeChildStreamBijection')}
        facts['PositiveNativeRegistration']=False
        records=[{'ClassMask':bundle['Source']['Profile']['ClassMask'],'Branch':wrapper['Branch'],'SkillId':args.child,'Status':'已通过','Counted':True,
            'Batch':'skill-release-'+args.run,'VerifiedAt':f'{args.log_date[:4]}-{args.log_date[4:6]}-{args.log_date[6:]}','InputKind':'source-triggered-skill',
            'EffectStatus':f"真实父{args.parent}触发地面场，{len(result['Fields'])}场完整周期/自然到期，子技{result['ChildPositiveCount']}次正结果/合计{result['ChildPositiveSum']}及HP闭合；完整Buff效果另验",
            'Issue':'按实际档位和真实父来源独审；没有子直接输入或伪造子正登记，未由父通过推定子通过。',
            'TriggerSource':{'ParentSkillId':args.parent,'ChildSkillId':args.child,'ParentRootEffectIds':bundle['Catalog']['Parent']['EffectIds'],
                'ChildRootEffectIds':bundle['Catalog']['Child']['EffectIds'],'SourceKind':'current-explicit-linked-ground-field','RawLink':bundle['Catalog']['Parent']['RawFields'][52],
                'SeedSkillId':args.parent,'SkillPath':[args.parent,args.child]},
            'Facts':facts,'Evidence':list(hashes)+[output.relative_to(ROOT).as_posix()]}]
    contract_paths={'ParentReview':args.parent_review,'Catalog':args.catalog,'Sources':base/f'sources-{actor}.json',
        'Inventory':args.inventory,'Input':args.input,'Admission':base/f'admission-{actor}.json',
        'Release':base/f'release-{actor}.json','Wrapper':base/'wrapper-batch.json'}
    contract={'SchemaVersion':1,'Kind':'typed-linked-ground-field-lifetime',**{name:{'Path':workspace(p).relative_to(ROOT).as_posix(),'Sha256':sha(workspace(p))} for name,p in contract_paths.items()}}
    with output.open('x',encoding='utf-8') as stream:
        json.dump({'Status':status,'QpcFrequency':f.value,'GroundFieldContract':contract,'Audit':result,'TierLinkedQualification':context,'ReviewTools':metadata,'OriginalHashes':hashes,
                   'NegativeInMemoryVariantsRejected':negatives,'Records':records},stream,ensure_ascii=False,indent=2,default=lambda v:float(v) if isinstance(v,D) else str(v));stream.write('\n')
    print(json.dumps({'Status':status,'Review':output.relative_to(ROOT).as_posix(),'Records':len(records),'NegativeRejected':len(negatives)}))
    return 0 if records else 2


if __name__=='__main__':
    sys.exit(main())
