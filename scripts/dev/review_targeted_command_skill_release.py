"""Read-only audit of a current pure targeted owned-pet command.

An actual public Map commit is the effect. No actor action0, damage, Buff or
universal three-pet requirement is invented. Absent actual commit/identity/window
proof emits unproven/Records=[]; invalid or contradictory originals fail closed.
"""
import argparse
from collections import Counter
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
from review_native_skill_release import native_buff_source, action_identity
from skill_release_tiers import native_qualification


class Unproven(Exception):
    pass


def require(test, message):
    if not test:
        raise AssertionError(message)


def workspace(path):
    path = Path(path).resolve()
    require(path.is_relative_to(ROOT), 'Evidence escapes workspace')
    return path


def native_input(document):
    value = document.get('NativeInput', document)
    require(isinstance(value, dict) and isinstance(value.get('Inputs'), list), 'Missing original input')
    return value


def request_of(data):
    values = [r for r in data['Inputs'] if r['Phase'].endswith('/actual-input')]
    require(len(values) == 1, 'One exact actual input per step required')
    return values[0]


def guid(value):
    result = uuid.UUID(value)
    require(result.int != 0, 'Empty source or pet incarnation')
    return str(result)


# All families are selected by current typed Catalog, not a sample skill ID.
EMPTY_COLLECTIONS = ('Conditions', 'ActorConditions', 'Start', 'End', 'Forms', 'Rides',
                     'Shields', 'DeathProtections', 'HealthFloors', 'DamageTransfers',
                     'LinearBlocks', 'SkillBlocks', 'PetModifiers', 'SpellHits', 'Controls',
                     'AttributeOverrides', 'GeneratedStart', 'BasicAttributes', 'Movement',
                     'SpellGroups', 'PeriodicHealth', 'PeriodicCommands')
PROBE_MESSAGES = {36124, 34024, 17501, 28356, 4038, 53742, 45144, 40994, 1978}
COMMIT = re.compile(r'\[([^]]+)\] targeted command committed: actor=(\d+), skill=(\d+), cast=(\d+), target=0x([0-9A-F]{8}), pets=(0x[0-9A-F]{8}(?:,0x[0-9A-F]{8})*)')
BIRTH = re.compile(r'\[([^]]+)\] owned summon born: actor=0x([0-9A-F]{8}), incarnation=([0-9a-f]{32}), template=(\d+), owner=0x([0-9A-F]{8})/([0-9a-f]{32}), source=(\d+), slot=(\d+), invocation=([0-9a-f]{32}), independent=(True|False), sourceInstance=([0-9a-f]{32})?, until=([0-9.]+)')


def parse_logs(lines):
    commits, births = [], []
    for line in lines:
        if m := COMMIT.fullmatch(line):
            commits.append({'Utc': m[1], 'Actor': int(m[2]), 'Skill': int(m[3]), 'Cast': int(m[4]),
                            'Target': int(m[5], 16), 'Pets': [int(v, 16) for v in m[6].split(',')], 'Line': line})
        elif m := BIRTH.fullmatch(line):
            births.append({'Utc': m[1], 'Actor': int(m[2], 16), 'Incarnation': guid(m[3]), 'Template': int(m[4]),
                           'Owner': int(m[5], 16), 'OwnerIncarnation': guid(m[6]), 'SourceEffect': int(m[7]),
                           'SourceSlot': int(m[8]), 'Invocation': guid(m[9]), 'IndependentLifetime': m[10] == 'True',
                           'SourceInstance': guid(m[11]) if m[11] else None, 'Until': str(Decimal(m[12])), 'Line': line})
    return commits, births


def cooldown_publications(lines):
    values = []
    for line in lines:
        if m := re.fullmatch(r'\[([^]]+)\] skill cooldown publication sent: (.+)', line):
            values.append({'Utc':m[1], 'Value':json.loads(m[2]), 'Line':line})
    return values


def typed_slot(value):
    # Exact frozen SharedSceneOwnedSummons.OwnedSummonSlot local policy.
    require(type(value) is int and 0 <= value <= 65535, 'Invalid typed controller slot')
    return 0 if value == 9 else value


def passive_effect_projection(bundle, sources):
    """Current public saved-Profile projection, distinct from a whole asset frame.

    Original definitions stay raw-source faithful. The effective roots must
    still match actual Map birth/commit and native root bytes independently.
    """
    c, saved = bundle['Catalog'], bundle['Source']['Profile']
    projection = c.get('ProducerPassiveProjection')
    if projection is None:
        # Legacy static/pure helper fixtures retain their direct-root contract;
        # the formal CLI below always requires the current projection export.
        return {name:list(c[name]['EffectIds']) for name in ('Producer','Command')}
    require(projection['QualifiedFromSavedProfile'] is True
            and projection['Scope'] == 'saved-level-road-weapon-expert-passives' and projection['Profile'] == saved,
            'Passive mapping is not this exact saved source Profile')
    definitions = {d['Effect']:d for d in projection['SourceDefinitions']}
    require(len(definitions) == len(projection['SourceDefinitions']), 'Duplicate passive source definitions')
    for effect,d in definitions.items():
        require(len(d['RawFields']) == 63 and d['RawFields'][0] == str(effect)
                and d['SourceSha256'] == sources['C_Enchant.ini']['Sha256'], 'Passive definition current source differs')
    mask, side = saved['ClassMask'], saved['WeaponExpert']['SelectedBranch']
    nodes = {n['Position']:n for n in projection['SelectedRoadNodes']}
    require(len(nodes) == len(projection['SelectedRoadNodes']) and set(nodes) == set(saved['AdventureRoadNodes']), 'Saved selected Road node set differs')
    for position,n in nodes.items():
        row = n['Row'];f = row['RawFields'];key = (mask.bit_length()-1)*9+1+position//9
        require(len(f) == 11 and row['ClientId'] == key and f[0] == str(key)
                and row['SourceSha256'] == sources['C_AdventureRoad.ini']['Sha256']
                and n['DefinitionIds'] == [int(v) for v in f[2+position%9].split(';') if v]
                and all(v in definitions for v in n['DefinitionIds']), 'Exact selected current Road row/roots differ')
    actual = []
    for update in projection['Contributions']:
        instance = update['Source']['Instance']
        road = re.fullmatch(r'adventure-road/(\d+)/(\d+)',instance)
        expert = re.fullmatch(r'weapon-expert/(\d+)/(\d+)/(\d+)',instance)
        require((road and int(road[1]) == mask and int(road[2]) in nodes)
                or (expert and int(expert[1]) == mask and int(expert[2]) == side), 'Passive source does not belong to saved Road/expert')
        for row in update['Contributions']:
            require(row['Source'] == update['Source'] and row['ActorId'] == bundle['Setup']['Members'][0]['Id'],
                    'Contribution crossed its exact source/owner')
            match = re.fullmatch(r'skill.effect-replacement\.([1-9][0-9]*)',row['Definition']['Id'])
            if not match: continue
            require(row['EffectId'] in definitions and row['MacroKind'] == 2210 and row['ExpiresAt'] is None,
                    'Replacement lacks a complete current persistent passive source')
            if road:
                require(row['EffectId'] in nodes[int(road[2])]['DefinitionIds'] and row['EvaluationOrder'] == int(road[2]),
                        'Road replacement root/order outside this saved selected node')
            d = definitions[row['EffectId']]
            macros = [m for m in d['Macros'] if m['SourceSlot'] == row['SourceSlot'] and m['Kind'] == 2210]
            require(len(macros) == 1 and len(macros[0]['Parameters']) == 6, 'Missing exact original2210 source slot')
            pairs = list(zip(macros[0]['Parameters'][::2],macros[0]['Parameters'][1::2]))
            require((int(match[1]),row['Value']) in pairs and row['Value'] == int(row['Value']) and 0 < row['Value'] <= 0xffffffff,
                    'Replacement group/effect does not match current raw2210')
            actual.append(row)
    simple = [{'Source':r['Source'],'SourceKindName':'Passive','SourceSlot':r['SourceSlot'],'Attribute':r['Definition']['Id'],
               'Value':r['Value'],'RuleMerge':'Latest','EffectId':r['EffectId'],'MacroKind':r['MacroKind'],'EvaluationOrder':r['EvaluationOrder']} for r in actual]
    require(simple == projection['ReplacementContributions'], 'Typed replacement contribution/export identity differs')
    totals = {row['Definition']['Id']:row for row in projection['ResolvedTotals']}
    require(len(totals) == len(projection['ResolvedTotals']) and set(totals) == {r['Definition']['Id'] for r in actual}, 'Missing/extra resolved passive replacement totals')
    mappings = {}
    for attribute,total in totals.items():
        group = int(attribute.rsplit('.',1)[1]);expected = [r for r in actual if r['Definition']['Id'] == attribute]
        require(total['Sources'] == expected and total['Value'] in [r['Value'] for r in expected]
                and all(r['Rule']['Merge'] == total['Rule']['Merge'] for r in expected), 'Resolved Latest result is outside its exact source set')
        mappings[group] = int(total['Value'])
    require(projection['EffectReplacements'] == [{'Group':k,'Effect':v} for k,v in sorted(mappings.items())], 'Factory mapping differs from complete source totals')
    result = {}
    for name,group_field in (('Producer','SharedCooldownKey'),('Command','CommandSharedCooldownKey')):
        d = c[name];group = int(d['RawFields'][74] or 0)
        require(d['SharedCooldownKey'] == projection[group_field] == group, 'Map replacement group differs from current original75')
        ids = [mappings[group]] if group in mappings else list(d['EffectIds'])
        require(c['Effective'+name+'EffectIds'] == ids, 'Effective roots do not follow the current shared group replacement')
        result[name] = ids
    return result


def qualify_catalog(bundle, skill):
    c, source, setup, wrapper = (bundle[k] for k in ('Catalog', 'Source', 'Setup', 'Wrapper'))
    require(c['SchemaVersion'] == 1 and c['Kind'] == 'current-complete-targeted-pet-command'
            and c['StaticOnly'] is False and c['CurrentPublicTargetCommandsQualified'] is True,
            'Current complete public target-command qualification absent')
    require(c['CoreSha256'].lower() == wrapper['Core'].lower()
            and all(c[k] == setup[k] for k in ('GameSha256', 'PackageIndexSha256')), 'Actual original Catalog identity differs')
    sources = {v['Name']: v for v in c['SourceInfo']}
    for label in ('Command', 'Producer'):
        d = c[label]
        original = [v for v in source['Skills'] if v['SkillId'] == d['Skill']]
        f = d['RawFields']
        require(len(original) == 1 and f == original[0]['Source']['RawFields'] and len(f) == 87 and f[0] == str(d['Skill'])
                and d['Kind'] == int(f[28]) and int(d['Flags']) == int(f[30])
                and d['EffectIds'] == [int(v) for v in f[62].split(';') if v], 'Incomplete/substituted original spell')
        require(d['SpellSha256'] == sources['C_Spell.ini']['Sha256'] == original[0]['Source']['SourceSha256']
                and d['FormulaSha256'] == sources['C_SpellFormula.ini']['Sha256'], 'Canonical spell/formula source differs')
    d = c['Command']
    require(d['Skill'] == skill and d['Kind'] == 2 and d['IsActionlessTargetCommand'] is True
            and d['AnimationSelector'] == d['AreaShapeMode'] == 0 and d['TargetMode'] == 4 and d['RawFields'][3] == ''
            and all(d['Damage'][k] == 0 for k in ('AttackOffset', 'Damage'))
            and d['AdditionalRootEffects'] is None and d['RootEffects'] is not None
            and d['RootEffects']['ProbabilityByte'] == 100 and d['RootEffects']['DurationBits'] == 0
            and d['RawFields'][52] == '', 'Other action/damage/root/linked family needs separate audit')
    require(d['CooldownTenths'] > 0, 'Zero-cooldown command needs its explicit native clear qualification')
    require(d['RootEffects']['ProbabilityByte'] == int(d['RawFields'][63])
            and d['RootEffects']['DurationBits'] == int(d['RawFields'][64] or 0), 'Original root struct differs')
    effective = passive_effect_projection(bundle,sources)
    commands = []
    def roots(label, mapped=False):
        values = c.get('Effective'+label+'Roots',c[label+'Roots']) if mapped else c[label+'Roots']
        ids = effective[label] if mapped else c[label]['EffectIds']
        require([r['Effect'] for r in values] == ids and values, 'Missing/reordered current roots')
        for r in values:
            require(r['Gaps'] == [] and len(r['RawFields']) == 63 and r['RawFields'][0] == str(r['Effect'])
                    and r['SourceSha256'] == sources['C_Enchant.ini']['Sha256'], 'Incomplete current root source')
        return values
    roots('Command');roots('Producer')
    for r in roots('Command',True):
        require(r['PeriodTenths'] == 0 and r['HasEvent'] is False and set(r['Counts']) == set(EMPTY_COLLECTIONS)
                and all(v == 0 for v in r['Counts'].values()) and r['Once'], 'Other graph capability hidden in command')
        macros = {m['SourceSlot']: m for m in r['Macros']}
        require(len(macros) == len(r['Macros']), 'Duplicate current macro slot')
        for command in r['Once']:
            require(command['Type'] == 'CandidateEffectPetAttackCommand', 'Non-pet command in complete graph')
            m = macros.get(command['SourceSlot'])
            require(m is not None and m['Kind'] == 1072 and len(m['Parameters']) == 6
                    and all(v == 0 for v in m['Parameters'][1:]) and m['Parameters'][0] in range(1, 10),
                    'Typed command lacks complete raw Effect1072 source')
            typed_slot(command['BirthType'])
            commands.append({'SourceSlot': command['SourceSlot'], 'BirthType': command['BirthType']})
        require(set(macros) == {v['SourceSlot'] for v in r['Once']}, 'Unhandled current command macro')
    require(commands == c['Commands'] and commands, 'Exported complete public commands differ')
    family = c['Family']
    require(family['ClassMask'] == source['Profile']['ClassMask'] and 0 < family['Capacity'] <= 10
            and len(set(family['Effects'])) == len(family['Effects']) >= family['Capacity'], 'Current selection family unavailable')
    produced = []
    for r in roots('Producer',True):
        for cmd in r['Once']:
            if cmd['Type'] == 'CandidateEffectSummonCommand':
                require(cmd['IsOwned'] is True and cmd['Count'] == 1 and cmd['TemplateGroup'] == family['TemplateGroup']
                        and cmd['RequiredDistinctSelections'] == family['Capacity'], 'Actual producer is another summon family')
                produced.append({'Root': r['Effect'], **cmd})
    require(len(produced) == family['Capacity'] and all(any(typed_slot(p['OwnedType']) == typed_slot(cmd['BirthType'])
            for p in produced) for cmd in commands), 'No current producer for every requested typed controller')
    selected = {v['Effect']: v for v in c['Selections']}
    require(set(selected) == set(family['Effects']) and len(selected) == len(c['Selections']), 'Current choice source closure incomplete')
    templates = {}
    for effect, item in selected.items():
        require(item['Kind'] == 1 and len(item['RawFields']) == 63 and item['RawFields'][0] == str(effect)
                and item['SourceSha256'] == sources['C_Enchant.ini']['Sha256'] and item['Macros'], 'Current selection source differs')
        found = set()
        for m in item['Macros']:
            p = m['Parameters']
            require(m['Kind'] == 7016 and len(p) == 6 and all(v == 0 for v in p[3:]), 'Another selection macro')
            if p[0] <= family['TemplateGroup'] <= p[1]:
                require(not isinstance(p[2], bool) and isinstance(p[2], (int,float))
                        and 0 < p[2] <= 65535 and p[2] == int(p[2]), 'Invalid current replacement template')
                found.add(int(p[2]))
        require(len(found) == 1, 'Ambiguous current template replacement')
        templates[effect] = next(iter(found))
    return {'Commands': commands, 'Produced': produced, 'Templates': templates, 'Family': family}


class Reader:
    def __init__(self, raw):
        self.raw, self.at = raw, 0

    def take(self, size):
        require(0 <= size <= len(self.raw)-self.at, 'Truncated current native packet')
        result = self.raw[self.at:self.at+size]; self.at += size
        return result

    def num(self, size):
        return int.from_bytes(self.take(size), 'little')

    def string(self):
        return self.take(self.num(2))


def spawn(raw):
    r = Reader(raw); require(r.num(2) == 36124, 'Not a biology birth')
    actor, template = r.num(4), r.num(2)
    r.take(1+12+8+1+4); r.string(); r.take(2+12+8+12+2)
    mask = r.take(3)
    require(mask[0] & ~0xB3 == 0 and mask[1] & ~1 == 0 and mask[2] == 0, 'Unknown current biology birth optional fields')
    hp, maximum = (r.num(4) if mask[0] & 1 else None), (r.num(4) if mask[0] & 2 else None)
    for bit in (0x10, 0x20, 0x80):
        if mask[0] & bit: r.take(4)
    owner = r.num(4) if mask[1] & 1 else 0
    require(r.at == len(raw), 'Trailing biology birth fields')
    return {'Actor': actor, 'Template': template, 'Owner': owner, 'Hp': hp, 'MaximumHp': maximum}


def whole_probe_bijection(whole, observer, actor):
    require(observer['DroppedFrames'] == 0, 'Summon observer lost frames')
    expected = [f for f in whole if f['Character'] == actor and f['Id'] in PROBE_MESSAGES]
    actual = observer['Frames']
    require(len(expected) == len(actual) and len(actual) > 0, 'Whole/observer missing or additional family frames')
    require([f['Sequence'] for f in actual] == list(range(1, len(actual)+1)), 'Dropped/reordered/duplicate observer sequence')
    require([f['At'] for f in actual] == sorted(f['At'] for f in actual), 'Observer QPC order moved backwards')
    require([stamp(f['Utc']) for f in whole] == sorted(stamp(f['Utc']) for f in whole), 'Whole UTC order moved backwards')
    for w, f in zip(expected, actual):
        raw = bytes.fromhex(f['Hex'])
        require(f['Opcode'] == w['Id'] == u16(raw, 0) and f['Hex'].upper() == w['Hex'].upper(), 'Whole/observer order/bytes/multiplicity differ')
        # Same callback, two consecutive UTC reads; not server scheduling time.
        require(0 <= (stamp(w['Utc'])-stamp(f['Utc'])).total_seconds() <= .050, 'Whole/observer UTC pairing differs')
    return actual


def replay(frames, actor, start, end, watched=(), watched_start=None):
    """Actual native HP/identity and Buff-source view; no cached summary proof."""
    hp, births, buffs = {}, {}, {}
    for f in frames:
        if f['At'] > end: break
        raw, opcode = bytes.fromhex(f['Hex']), f['Opcode']
        if opcode == 4038:
            r = Reader(raw); r.take(2); owner = r.num(4)
            for _ in range(3): r.string()
            r.take(4+1+4+2); hp[owner] = r.num(4)
        elif opcode == 36124:
            value = spawn(raw); key = value['Actor']
            births[key] = {'Value': value, 'Frame': f}
            hp.pop(key, None)
            if value['Hp'] is not None: hp[key] = value['Hp']
        elif opcode == 34024:
            require(len(raw) == 6, 'Malformed biology removal')
            key = u32(raw, 2); births.pop(key, None); hp.pop(key, None)
            buffs = {k:v for k,v in buffs.items() if k[0] != key}
        elif opcode == 53742:
            require(len(raw) == 12, 'Malformed actual HP delta')
            if u16(raw, 6) == 0 and u32(raw, 2) in hp:
                key = u32(raw, 2); hp[key] = max(0, hp[key]+struct.unpack_from('<i', raw, 8)[0])
        elif opcode == 45144:
            count = u16(raw, 16)
            require(0 < count <= 32767 and len(raw) == 22+4*count, 'Malformed actual melee HP delta')
            key = u32(raw, 6)
            if u16(raw, 14) == 0 and key in hp:
                hp[key] = max(0, hp[key]+sum(struct.unpack_from('<i', raw, 18+4*i)[0] for i in range(count)))
        elif opcode in (17501, 28356):
            b = native_buff_source(raw, opcode); key = tuple(b[k] for k in ('Actor', 'Effect', 'SourceKey', 'Group'))
            if opcode == 17501:
                duration = struct.unpack_from('<i', raw, 10)[0]
                buffs[key] = {'Frame': f, 'Stack': u16(raw, 15), 'RemainingTenths': duration}
            else: buffs.pop(key, None)
        if f['At'] >= start:
            require(hp.get(actor, 0) > 0, 'Actual owner died or no positive native owner baseline')
        if watched_start is not None and f['At'] >= watched_start:
            require(all(hp.get(key, 0) > 0 for key in watched), 'Actual target/pet died, disappeared or has no positive native HP baseline')
    return hp, births, buffs


def audit_execution(bundle, skill, frequency):
    require(type(frequency) is int and frequency > 0, 'Missing actual QPC domain')
    setup, wrapper, admission, released, source = (bundle[k] for k in ('Setup', 'Wrapper', 'Admission', 'Release', 'Source'))
    require(wrapper['ExitCode'] == 0 and setup['Persistent'] and setup['Retained'] and len(setup['Members']) == 1,
            'One actually terminated retained identity required')
    actor = setup['Members'][0]['Id']
    require(wrapper['Branch'] == setup['Branch'] == source['Profile']['WeaponExpert']['SelectedBranch'], 'Actual selected branch differs')
    require(released['Confirmed'] is True and released['Retained'] is True and released['Owner']['OwnerPresent'] is False
            and released['Owner']['LeaseUntilUtcMs'] == 0 and admission['Before']['OwnerPresent'] is False
            and admission['Before']['LeaseUntilUtcMs'] == 0 and admission['After']['OwnerPresent'] is True
            and released['Owner']['OwnerEpoch'] == admission['After']['OwnerEpoch'] == admission['Before']['OwnerEpoch']+1
            and released['Owner']['AssetVersion'] >= admission['After']['AssetVersion'], 'Normal exact Confirmed owner epoch/version missing')
    family = qualify_catalog(bundle, skill)
    data, producer, observer, candidate = (bundle[k] for k in ('Input', 'ProducerInput', 'Observer', 'Candidate'))
    request, produced_request = request_of(data), request_of(producer)
    require(produced_request['At'] < request['At'] and stamp(produced_request['Utc']) < stamp(request['Utc']), 'Producer must precede this command')
    require(data['Error'] is None and producer['Error'] is None and data['Plan']['Skill'] == skill
            and data['Plan']['InputKind'] == 'ordinary' and data['Plan']['TargetMode'] == 4 and data['Plan']['Selector'] == 0,
            'Wrong native request family/error')
    raw_request = bytes.fromhex(request['Hex'])
    require(len(raw_request) == 10 and u16(raw_request, 0) == 59811 and u16(raw_request, 2) == skill
            and raw_request[8:] == bytes(2), 'Exact native targeted request differs')
    target = u32(raw_request, 4)
    require(target not in (0, actor) and producer['Plan']['Skill'] == bundle['Catalog']['Producer']['Skill'], 'Wrong real target/producer')
    producer_skill = producer['Plan']['Skill']; producer_raw = bytes.fromhex(produced_request['Hex'])
    require(producer['Plan']['InputKind'] == 'ordinary' and len(producer_raw) == 10 and u16(producer_raw,0) == 41097
            and u16(producer_raw,2) == producer_skill and producer_raw[4:] == bytes(6), 'Actual producer self request differs')
    producer_rank, _ = native_rank(bundle['Whole'],producer_skill,produced_request['Utc'])
    require(producer_rank > 0 and producer_rank == producer['Plan']['NativeRegisteredValue']
            == bundle['Catalog']['Producer']['FormulaKey'], 'Actual producer positive rank/definition differs')
    producer_receipt = producer['Receipt']
    require(producer_receipt['Character'] == actor and producer_receipt['Skill'] == producer_skill
            and producer_receipt['Accepted'] is True and producer_receipt['Rejected'] is False
            and producer_receipt['Failures'] == producer_receipt['Cancellations'] == 0
            and producer_receipt['RequestHex'] == produced_request['Hex']
            and producer_receipt['RequestSentTimestamp'] == produced_request['At']
            and producer_receipt['RequestSentUtc'] == produced_request['Utc'], 'Real producer receipt differs')
    produced_starts = [f for f in bundle['Whole'] if stamp(produced_request['Utc']) <= stamp(f['Utc']) < stamp(request['Utc'])
                       and f['Id'] == 40994 and u16(bytes.fromhex(f['Hex']),2) == producer_skill]
    require(len(produced_starts) == 1 and bytes.fromhex(produced_starts[0]['Hex'])[4:] == bytes(8)+b'\x01\x00',
            'No unique actual successful producer S40994')
    receipt = data['Receipt']; observation = data['ReleaseObservation']; context = observation['Context']; timing = context['Timing']
    require(receipt['Character'] == actor and receipt['Skill'] == skill and receipt['RequestHex'] == request['Hex']
            and receipt['RequestSentTimestamp'] == request['At'] and receipt['RequestSentUtc'] == request['Utc']
            and receipt['Accepted'] is True and receipt['Rejected'] is False
            and receipt['Failures'] == receipt['Cancellations'] == 0 and not receipt['ObservationInterrupted'], 'Actual receipt request/error/window differs')
    rank, registration = native_rank(bundle['Whole'], skill, request['Utc'])
    require(rank > 0 and rank == data['Plan']['NativeRegisteredValue'] == context['ActualRank'] == timing['Registered']
            == bundle['Catalog']['Command']['FormulaKey'] and context['RankSource'] == skill, 'Actual positive command rank/definition differs')
    require(timing['Skill'] == skill and timing['Actionless'] is True and timing['Action'] == 0
            and timing['EndMilliseconds'] == timing['LastHitMilliseconds'] == 0 and context['ActionlessTargetCommand'] is True
            and context['ActionlessSelfEffect'] is False and context['KeepingInput'] is False
            and timing['CastGateMilliseconds'] == bundle['Catalog']['CastGateTenths']*100, 'Current qualified actionless command timing differs')
    # This strict entry currently covers ordinary instant commands. Other prep
    # families need their real native preparation/release proof, not a fallback.
    require(timing['PreparationMilliseconds'] == data['Plan']['PreparationTenths'] == 0
            and bundle['Catalog']['Command']['RawFields'][36] in ('', '0'), 'Preparing/held targeted command needs separate input proof')
    require(context['ExpectedRootEffects'] == bundle['Catalog']['Command']['EffectIds'] and observation['RequestAt'] == request['At']
            and observation['WindowComplete'] is True and observation['TimedOut'] is False and observation['DroppedFrames'] == 0
            and observation['Action'] is None and observation['AllActions'] == [] and observation['ActionlessRootEffects'] == [],
            'Incomplete window or fabricated action/Buff proof for a pure command')
    end = observation['EndedAt']; ended_utc = stamp(observation['EndedUtc'])
    require(request['At'] < end <= receipt['ObservationEndTimestamp'] and ended_utc > stamp(request['Utc']), 'Actual input end window differs')
    whole = bundle['Whole']
    require(whole and all(f['Character'] == actor and u16(bytes.fromhex(f['Hex']), 0) == f['Id'] for f in whole), 'Whole-stream owner or raw opcode differs')
    frames = [(f, bytes.fromhex(f['Hex'])) for f in data['Frames'] if request['At'] <= f['At'] <= end]
    require(frames and [f['At'] for f,_ in frames] == sorted(f['At'] for f,_ in frames)
            and all(f['Opcode'] == u16(raw, 0) for f,raw in frames), 'Focused native order/layout differs')
    actual = Counter((f['Id'], f['Hex'].upper()) for f in whole)
    require(all(actual[k] >= n for k,n in Counter((f['Opcode'], f['Hex'].upper()) for f,_ in frames).items()), 'Focused frame missing from whole original')
    require(not any(f['Opcode'] in (1978, 63186) for f,_ in frames), 'Actual failure/cancellation in command window')
    require(not any((identity := action_identity(raw)) is not None and identity[1] == skill for _,raw in frames), 'Pure command acquired an ordinary actor action')
    accepts = [(f,raw) for f,raw in frames if f['Opcode'] == 40994 and u16(raw, 2) == skill]
    require(len(accepts) == 1 and len(accepts[0][1]) == 14 and accepts[0][1][4:] == bytes(8)+b'\x01\x00', 'One real successful instant S40994 required')
    accepted = accepts[0][0]
    require(observation['Accepted'] == accepted, 'Original accepted frame differs')
    required_end = max(request['At']+(wrapper['ObserveMilliseconds']*frequency+999)//1000,
                       accepted['At']+((timing['CastGateMilliseconds']+1500)*frequency+999)//1000)
    require(end >= required_end and observation['RequiredEndAt'] == required_end, 'Full accepted cast-gate/tail observation missing')
    commits, map_births = parse_logs(bundle['Lines'])
    require(not any(re.search(r'faulted|exception|degraded|unresolved|reject|refus|aborted|consumer-unavailable|unqualified', l, re.I) for l in bundle['Lines']), 'Actual runtime error remains')
    exact = [c for c in commits if c['Actor'] == actor and c['Skill'] == skill]
    if not exact: raise Unproven('No exact actual targeted command committed diagnostic; admission alone is insufficient')
    require(len(exact) == 1, 'Multiple/unbound actual command commits')
    commit = exact[0]
    require(commit['Cast'] > 0 and commit['Target'] == target and commit['Pets'] == sorted(set(commit['Pets'])) and commit['Pets'], 'Exact committed cast/target/pet set differs')
    require(stamp(request['Utc']) <= stamp(commit['Utc']) <= ended_utc
            and (ended_utc-stamp(commit['Utc'])).total_seconds() >= 1.5, 'Commit outside original UTC window or missing full post-commit tail')
    in_window = [f for f in whole if stamp(request['Utc']) <= stamp(f['Utc']) <= ended_utc]
    require(not any(f['Id'] in (1978,63186) for f in in_window), 'Whole original has an omitted failure/cancellation')
    whole_starts = [f for f in in_window if f['Id'] == 40994 and u16(bytes.fromhex(f['Hex']),2) == skill]
    require(len(whole_starts) == 1 and whole_starts[0]['Hex'].upper() == accepted['Hex'].upper(), 'Whole command admission multiplicity differs')
    native_requests = [r for d in bundle['AllInputs'] for r in d['Inputs'] if r['Phase'].endswith('/actual-input')
                       and u16(bytes.fromhex(r['Hex']), 0) in (41097, 59811)]
    require(sum(u16(bytes.fromhex(r['Hex']), 2) == skill for r in native_requests) == 1
            and not any(request['At'] < r['At'] <= end for r in native_requests), 'Duplicate/concurrent native request makes commit binding ambiguous')
    probe = whole_probe_bijection(whole, observer, actor)
    require(observer['Character'] == candidate['Character'] == actor and candidate['SkillId'] == skill
            and candidate['ReleaseObservation'] == observation and candidate['CurrentLiveFence'] is True
            and candidate['ZoneGeneration'] == observer['ZoneGeneration'] == 1, 'Unknown/reconnected candidate owner/zone generation')
    birth = candidate['BirthFence']
    require(birth == bundle['Birth'] == observer['BirthFence'] and birth['Established'] is True and birth['Reason'] is None
            and birth['Character'] == actor and birth['SkillId'] == producer['Plan']['Skill'] and birth['OriginalRequest'] == produced_request
            and birth['ZoneGeneration'] == observer['ZoneGeneration'] and birth['DroppedFrames'] == 0, 'Exact new producer birth fence missing')
    for owner in (observer['AdmittedOwner'], observer['LastVerifiedOwner'], candidate['Owner'], birth['Owner'], birth['AdmittedOwner']):
        require(owner['OwnerPresent'] is True and owner['OwnerEpoch'] == admission['After']['OwnerEpoch']
                and admission['After']['AssetVersion'] <= owner['AssetVersion'] <= released['Owner']['AssetVersion'], 'Source owner epoch/version changed')
    choices = birth['CurrentSelections']
    require(len(choices) == family['Family']['Capacity'] and len({v['Effect'] for v in choices}) == len(choices)
            and all(v['Effect'] in family['Templates'] and v['Source'] > 0 and v['Stack'] > 0 for v in choices), 'Current actual selection/source set differs')
    selection = bundle['Selection']
    require(selection == observer['Selection'] and selection['Character'] == actor
            and selection['Family'] == family['Family']
            and all(selection[k] == setup[k] for k in ('GameSha256','PackageIndexSha256'))
            and sorted((v['Effect'],v['Source']) for v in selection['After']) == sorted((v['Effect'],v['Source']) for v in choices),
            'Independent actual selection source artifact differs')
    templates = sorted(family['Templates'][v['Effect']] for v in choices)
    require(len(set(templates)) == len(templates) and sorted(birth['ExpectedTemplates']) == templates
            and sorted(v['Template'] for v in birth['Births']) == templates, 'Actual selected template closure differs')
    hp, live, buffs = replay(probe, actor, produced_request['At'], end,
                             (*[b['Actor'] for b in birth['Births']],target), request['At'])
    _, before_command, before_buffs = replay(probe, actor, produced_request['At'], request['At'])
    for choice in choices:
        key = (actor, choice['Effect'], choice['Source'], 0)
        require(key in buffs and key in before_buffs and buffs[key]['Stack'] > 0, 'Selected exact source was removed/replaced')
        bf = buffs[key]
        require(bf['RemainingTenths'] < 0 or (ended_utc-stamp(bf['Frame']['Utc'])).total_seconds() < bf['RemainingTenths']/10,
                'Selected native source expired before complete window')
    require(hp.get(target, 0) > 0 and target in live and target in before_command
            and live[target]['Frame'] == before_command[target]['Frame'], 'Actual command target died/was replaced or lacks birth baseline')
    by_actor = {b['Actor']: b for b in birth['Births']}
    require(len(by_actor) == len(birth['Births']) and set(commit['Pets']).issubset(by_actor), 'Commit recipient not a real post-request owned birth')
    audits, owner_incarnations, candidates = [], set(), []
    for pet in sorted(by_actor):
        b = by_actor[pet]; f = b['Frame']
        require(pet not in birth['PreviousActorIds'] and b['Owner'] == actor and b['ZoneGeneration'] == observer['ZoneGeneration']
                and b['Hp'] > 0 and b['MaximumHp'] >= b['Hp'] and produced_request['At'] <= f['At'] < request['At']
                and f in probe and live.get(pet, {}).get('Frame') == f and before_command.get(pet, {}).get('Frame') == f
                and hp.get(pet, 0) > 0, 'Pet is stale/reborn/removed/dead/foreign rather than this actual producer')
        require(spawn(bytes.fromhex(f['Hex'])) == {k: b[k] for k in ('Actor','Template','Owner','Hp','MaximumHp')}, 'Birth summary differs from real wire')
        maps = [v for v in map_births if v['Actor'] == pet and stamp(produced_request['Utc']) <= stamp(v['Utc']) <= stamp(commit['Utc'])]
        if not maps: raise Unproven('Missing actual owned summon born source/incarnation for a committed recipient')
        require(len(maps) == 1, 'Ambiguous Map birth/incarnation for a command recipient')
        m = maps[0]
        matches = [p for p in family['Produced'] if p['Root'] == m['SourceEffect'] and p['SourceSlot'] == m['SourceSlot']]
        require(m['Template'] == b['Template'] and m['Owner'] == actor and len(matches) == 1
                and m['IndependentLifetime'] == matches[0]['IndependentLifetime']
                and ((m['SourceInstance'] is None) == m['IndependentLifetime']), 'Map birth source/root/typed lifetime differs')
        recipient = any(typed_slot(matches[0]['OwnedType']) == typed_slot(cmd['BirthType']) for cmd in family['Commands'])
        native_root = None
        if not m['IndependentLifetime']:
            current_roots = [value for key,value in buffs.items() if key[0] == actor and key[1] == m['SourceEffect']
                             and key[2] > 0 and key[3] == 0 and value['Stack'] > 0
                             and produced_request['At'] <= value['Frame']['At'] < request['At']]
            require(len(current_roots) == 1, 'No unique actual newly installed live source root for an owned candidate')
            native_root = current_roots[0]
            require(native_root['RemainingTenths'] < 0 or (ended_utc-stamp(native_root['Frame']['Utc'])).total_seconds() < native_root['RemainingTenths']/10,
                    'Owned candidate native source root expired inside the complete window')
        owner_incarnations.add(m['OwnerIncarnation'])
        candidate_audit = {'NativeBirth':b,'MapBirth':m,'EndHp':hp[pet],'OwnedType':matches[0]['OwnedType'],
                           'SourceRootNative':native_root,'ReceivesCommand':recipient}
        candidates.append(candidate_audit)
        if recipient: audits.append(candidate_audit)
    require(len(owner_incarnations) == 1 and len({a['MapBirth']['Incarnation'] for a in candidates}) == len(candidates), 'Source/pet incarnation identity conflict')
    require(commit['Pets'] == sorted(a['NativeBirth']['Actor'] for a in audits),
            'Committed recipient set omits/adds current qualified matching owned candidates')
    require(all(any(typed_slot(a['OwnedType']) == typed_slot(cmd['BirthType']) for a in audits) for cmd in family['Commands']), 'At least one live recipient for every typed command required')
    pubs = [p for p in cooldown_publications(bundle['Lines']) if p['Value']['Observer']['ActorId'] == actor
            and p['Value']['Skill'] == skill and request['At'] <= p['Value']['SendStartedAt'] <= end]
    cds = [f for f in in_window if f['Id'] == 3857 and len(bytes.fromhex(f['Hex'])) == 18
           and u32(bytes.fromhex(f['Hex']),14) == skill]
    require(len(cds) == 1, 'Need one precise actual native command cooldown entry')
    cd_raw = bytes.fromhex(cds[0]['Hex'])
    focused_cds = [(f,raw) for f,raw in frames if f['Opcode'] == 3857 and len(raw) == 18 and u32(raw,14) == skill]
    require(len(focused_cds) == 1 and focused_cds[0][1] == cd_raw and accepted['At'] <= focused_cds[0][0]['At'] <= end
            and all(u16(cd_raw,i) == 1 for i in (2,4,10,12)) and u32(cd_raw,6) > 0,
            'Current direct Started S3857 layout/count/order/positive cooldown differs')
    # TargetedSkillEventPackets.Started emits this actionless family's
    # InstantStart + cooldown directly. The revision/send diagnostic belongs
    # to repeat/reset/shift publications, not to every normal skill cooldown.
    # Do not demand or fabricate such a diagnostic for the direct path. Any
    # real diagnostic in this window must still agree rather than be ignored.
    require(len(pubs) <= 1, 'Ambiguous extra cooldown publication for this command')
    publication = pubs[0] if pubs else None
    if publication is not None:
        value = publication['Value']
        require(guid(value['Observer']['Token']) == next(iter(owner_incarnations))
                and value['Revision'] > 0 and value['StopwatchFrequency'] == frequency
                and request['At'] <= value['SendStartedAt'] <= value['SendCompletedAt'] <= end
                and value['ResetDiagnostics'] == [] and value['ResetDiagnosticsOmitted'] == 0
                and value['Hex'].upper() == cds[0]['Hex'].upper() and value['RemainingTenths'] == u32(cd_raw,6)
                and stamp(request['Utc']) <= stamp(publication['Utc']) <= ended_utc,
                'Actual extra cooldown diagnostic contradicts the exact native/source identity')
    return {'Request': request, 'Accepted': accepted, 'PositiveRegistration': registration, 'ActualRank': rank,
            'SourceOwnerEpoch': admission['After']['OwnerEpoch'], 'SourceIncarnation': next(iter(owner_incarnations)),
            'Target': target, 'Commit': commit, 'Pets': audits, 'CurrentOwnedCandidates':candidates,
            'NormalCooldown':{'Path':'current-actionless-Started-direct-S3857','RemainingTenths':u32(cd_raw,6),
                              'Publication':publication,'Native':cds[0],'Focused':focused_cds[0][0],
                              'Boundary':'Current Started direct emission; native normal cooldown is independent of global CastGate. No revision/send diagnostic is invented when this path does not emit one.'},
            'Timing': timing, 'CalculatedRequiredEndAt': required_end,
            'ActualEndAt': end, 'ActualEndedUtc': observation['EndedUtc'], 'WholeObserverFrames': len(probe),
            'ActorActions': [], 'CommandDamageClaimed': False, 'CommandBuffClaimed': False,
            'SourceAliveEvidence': 'Exact real producer/owner/pet birth identities, native positive HP and retained source view plus actual successful Map commit. Commit uses the frozen public PlayerCommandSummons/OwnedSummonSourceAlive and world preparation/apply gates; source-instance liveness at commit is an implementation inference, not a new wire field.',
            'IdentityBoundary': 'Commit has actor/cast/target/pet IDs but no incarnations. Actual born logs provide source/pet GUIDs; one admitted epoch, one zone generation, no rebirth/removal and one request/commit bind them through the pinned same-owner-incarnation/source-alive recipient gates. The direct normal S3857 has no owner GUID or revision. Exact target GUID and per-pet SourceInstance are not repeated in the command commit diagnostic.',
            'Boundary': 'Pure command selection/commit and full observation only. No fabricated action0/Buff/damage, pet autonomous skill success, whole summon lifetime, maximum pets, official formulas or graphical acceptance.'}


def freeze_tools(paths):
    sources = {workspace(p): workspace(p).read_bytes() for p in paths}
    tag = '\n'.join(p.relative_to(ROOT).as_posix()+':'+hashlib.sha256(b).hexdigest() for p,b in sorted(sources.items()))
    folder = ROOT/'work/tmp/targeted-command-review-tools'/hashlib.sha256(tag.encode()).hexdigest()
    folder.mkdir(parents=True, exist_ok=True)
    require(len({p.name for p in sources}) == len(sources), 'Frozen dependency name collision')
    mapping, rows = {}, []
    for p,b in sorted(sources.items()):
        target = folder/p.name
        if target.exists(): require(target.read_bytes() == b, 'Frozen source changed')
        else:
            with target.open('xb') as stream: stream.write(b)
        mapping[p] = target
        rows.append({'OriginalSource': p.relative_to(ROOT).as_posix(), 'FrozenSource': target.relative_to(ROOT).as_posix(), 'Sha256': hashlib.sha256(b).hexdigest()})
    metadata = {'Scope': 'Content-addressed exact executed review dependencies and public source/codec provenance; mutable originals are metadata only', 'Sources': rows}
    manifest = folder/'manifest.json'
    if manifest.exists(): require(read(manifest) == metadata, 'Frozen manifest changed')
    else:
        with manifest.open('x', encoding='utf-8') as stream: json.dump(metadata, stream, ensure_ascii=False, indent=2); stream.write('\n')
    return mapping, manifest, metadata


def make_record(bundle, skill, result, qualification, hashes, output, log_date):
    """Pure exact row projection, also used by an isolated saved-record gate."""
    facts = {k:True for k in ('LegalSource','Accepted','ActionOrQualifiedActionlessEffect','FullObservation',
                              'NoUnexpectedFailureOrCancellation','ActualConfirmedRelease','PositiveNativeRegistration',
                              'CurrentTargetCommandQualified','ActualTargetCommandCommitted','SourceActiveAtInvocation',
                              'ExactCurrentOwnedRecipients','WholeSummonStreamBijection')}
    return {'ClassMask':bundle['Source']['Profile']['ClassMask'],'Branch':bundle['Wrapper']['Branch'],'SkillId':skill,
            'Status':'已通过','Counted':True,'InputKind':'ordinary','ReviewKind':'typed-pure-target-command','Batch':'skill-release-'+bundle['Wrapper']['Run'],
            'VerifiedAt':f'{log_date[:4]}-{log_date[4:6]}-{log_date[6:]}',
            'EffectStatus':f"真实目标命令提交 cast{result['Commit']['Cast']}，准确目标/存活宠物{len(result['Pets'])}只及本次主人来源闭合；无伪造action0/Buff/伤害。",
            'Issue':'纯命令按当前完整1072 typed家族独审，原普通ReleaseUnproven保留；宠物自主技能和完整召唤寿命另验。',
            'Facts':facts,'RegistrationQualification':qualification,'Evidence':list(hashes)+[workspace(output).relative_to(ROOT).as_posix()]}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--run', required=True)
    parser.add_argument('--log-date', default='20261020')
    parser.add_argument('--skill', required=True, type=int)
    for field in ('input','producer-input','catalog','inventory','output'):
        parser.add_argument('--'+field, required=True, type=Path)
    args = parser.parse_args()
    require(re.fullmatch(r'[A-Za-z0-9-]+', args.run) and re.fullmatch(r'\d{8}', args.log_date), 'Invalid exact native run identity')
    base = workspace(ROOT/'work/logs'/args.log_date/('skill-release-'+args.run)); output = workspace(args.output)
    require(output.is_relative_to(ROOT/'work/tmp') and not output.exists(), 'Use a new immutable output under work/tmp')
    require(all(workspace(p).parent == base for p in (args.input,args.producer_input)), 'Inputs belong to another native run')
    wrapper, setup = read(base/'wrapper-batch.json'), read(base/'setup.json')
    require(wrapper['Run'] == args.run and len(setup['Members']) == 1, 'Run identity differs')
    actor = setup['Members'][0]['Id']
    bundle = {'Wrapper':wrapper,'Setup':setup,'Input':native_input(read(args.input)), 'ProducerInput':native_input(read(args.producer_input)),
              'Catalog':read(args.catalog),'Whole':read(base/'frames.json')}
    for key,prefix in (('Source','sources'),('Admission','admission'),('Release','release'),('Observer','scythe-summon-observation')):
        bundle[key] = read(base/f'{prefix}-{actor}.json')
    producer_skill = bundle['ProducerInput']['Plan']['Skill']
    bundle['Birth'] = read(base/f'scythe-summon-birth-{actor}-{producer_skill}.json')
    bundle['Candidate'] = read(base/f'scythe-command-candidate-{actor}-{args.skill}.json')
    bundle['Selection'] = read(base/f'scythe-selection-{actor}.json')
    bundle['AllInputs'] = [native_input(read(p)) for p in base.glob('*.json') if p.name.startswith(('input-','ordered-input-'))
                           and 'matrix' not in p.name and 'plan' not in p.name]
    inventory = read(args.inventory)
    require(all(inventory[k] == setup[k] for k in ('GameSha256','PackageIndexSha256')), 'Inventory resource identity differs')
    require(bundle['Catalog'].get('ProducerPassiveProjection',{}).get('QualifiedFromSavedProfile') is True,
            'Formal command review requires actual saved-Profile passive root projection')
    qualification = native_qualification(inventory,bundle['Source'],args.skill,ROOT)
    native_qualification(inventory,bundle['Source'],producer_skill,ROOT)
    helper = ROOT/'scripts/dev/export_targeted_command_acceptance_catalog.ps1'
    require(bundle['Catalog']['HelperSha256'].lower() == sha(helper)
            and bundle['Catalog']['InputSha256'].lower() == sha(args.input)
            and bundle['Catalog']['ProducerInputSha256'].lower() == sha(args.producer_input), 'Current Catalog helper/input pin differs')
    core = workspace(bundle['Catalog']['CorePath'])
    require(core.is_relative_to(ROOT/'work/tmp/targeted-command-catalog-binaries')
            and core.parent.name == wrapper['Core'].lower() and sha(core) == wrapper['Core'].lower()
            and bundle['Catalog']['ExecutedCoreBeforeSha256'] == bundle['Catalog']['ExecutedCoreAfterSha256'] == sha(core),
            'Immutable same-byte executed Catalog Core differs')
    originals = [p for p in base.iterdir() if p.is_file()]+[workspace(args.catalog),workspace(args.inventory),core]
    fleet = bundle['Catalog']['FleetEvidence'];fleet_path = workspace(fleet['Path'])
    require(sha(fleet_path) == fleet['Sha256'].lower(), 'Original Map fleet changed'); originals.append(fleet_path)
    maps = [entry for entry in read(fleet_path)['services'] if entry['role'] == 'map']
    require(len(maps) == 1 and maps[0]['instanceId'] == wrapper['MapInstance'], 'Original running Map instance differs')
    for k,h in (('BuildProof','BuildProofSha256'),('SourceManifest','SourceManifestSha256')):
        p = workspace(ROOT/wrapper[k]); require(sha(p) == wrapper[h].lower(), 'Actual build/source pin changed'); originals.append(p)
    build = read(ROOT/wrapper['BuildProof'])
    require(build['BuildExitCode'] == 0 and build['Core'].lower() == wrapper['Core'].lower()
            and build['Dll'].lower() == wrapper['Harness'].lower() and build['SourcesFrozen'] is True
            and build['ProductArtifactsFrozen'] is True, 'Exact original harness/product build pins differ')
    product_proof = workspace(ROOT/build['ProductBuildProof'])
    require(sha(product_proof) == build['ProductBuildProofSha256'].lower(), 'Actual product proof changed')
    product_build = read(product_proof)
    require(product_build['Core'].lower() == wrapper['Core'].lower() and product_build['SourcesFrozen'] is True,
            'Actual product source proof differs')
    product_manifest = workspace(ROOT/product_build['SourceManifest'])
    require(sha(product_manifest) == product_build['SourceManifestSha256'].lower(), 'Product source manifest changed')
    originals += [product_proof, product_manifest]
    product_artifacts = workspace(ROOT/product_build['ArtifactManifest'])
    require(sha(product_artifacts) == product_build['ArtifactManifestSha256'].lower(), 'Original product artifact manifest changed')
    consumer = bundle['Catalog']['ProducerPassiveProjection']['ConsumerBinary']; consumer_path = workspace(consumer['Path'])
    consumer_hashes = {row['Hash'].lower() for row in read(product_artifacts) if Path(row['Path']).name == 'Impact.Map.dll'}
    require(consumer_path.is_relative_to(ROOT/'work/tmp/targeted-command-catalog-binaries')
            and consumer_path.name == 'Impact.Map.dll' and consumer_path.parent.name == consumer['Sha256']
            and consumer_hashes == {sha(consumer_path)} and sha(consumer_path) == consumer['BeforeSha256'] == consumer['AfterSha256'] == consumer['Sha256'],
            'Frozen actual Map passive-root consumer differs from original product build')
    originals += [product_artifacts,consumer_path]
    pinned_sources = {row['Path']:row['Hash'].lower() for row in read(product_manifest)+read(ROOT/wrapper['SourceManifest'])}
    for section in ('TierContextSource','LinkedContextSource'):
        for key in ('InputInventory','CatalogEvidence','CatalogProof'):
            if key in inventory.get(section,{}): originals.append(workspace(ROOT/inventory[section][key]))
    tools = [Path(__file__),helper,ROOT/'scripts/dev/review_dedicated_skill_release.py',ROOT/'scripts/dev/review_native_skill_release.py',
             ROOT/'scripts/dev/skill_release_tiers.py']
    tools += [ROOT/'src/server/Shared/Impact.Gameplay.Core'/p for p in (
        'Domain/CandidateSkillTargetCommands.cs','Domain/CurrentTargetedSkillDefinition.cs','Domain/SharedScenePlayerTargetSkill.cs',
        'Domain/SharedSceneOwnedSummons.cs','Domain/SharedSceneWorldEffects.cs','Domain/CandidateCombatEffectRuntime.cs',
        'Domain/CandidateCombatEffectRuntime.OwnedSummonBirthSources.cs','Domain/CandidateCombatEffectProgram.cs',
        'Scenes/Skills/PlayerSkillExecutionAdapter.TargetCommands.cs','Persistence/ClientData/ClientEffectPetSupportHandlers.cs',
        'Persistence/ClientData/ClientTargetedSkillCatalog.cs',
        'Persistence/ClientData/ClientAdventureRoadCatalog.cs','Persistence/ClientData/ClientAdventureRoadEffectCatalog.cs',
        'Persistence/ClientData/ClientWeaponExpertEffectCatalog.cs','Domain/PlayerAttributeMacroFactory.cs',
        'Domain/PlayerPassiveAttributeChannels.cs','Domain/PlayerAttributeFactory.cs',
        'Persistence/ClientData/ClientSummonSelectionCatalog.cs','Persistence/ClientData/ClientPlayerSkillTimingCatalog.cs',
        'Protocol/SceneEntityPackets.cs','Protocol/MeleeAttributeResultPackets.cs','Protocol/ZoneCharacterPackets.cs',
        'Scenes/Presentation/ZoneSceneRuntime.SkillCooldowns.cs','Protocol/SkillCooldownPackets.cs')]
    tools += [ROOT/'src/server/Shared/Impact.Gameplay.Core/Protocol/TargetedSkillEventPackets.cs']
    tools += [ROOT/'src/server/Shared/Impact.Client.Protocol/Codecs/ActorStatePackets.cs',
              ROOT/'src/server/Services/Impact.Map/Runtime/MapRuntime.Gameplay.cs',
              ROOT/'src/server/Shared/Impact.Client.Protocol/Codecs/SummonFormRequests.cs',
              ROOT/'tests/Impact.Server.Tests/FiveServiceLiveProtocolTests.RemainingScytheSummons.cs',
              ROOT/'tests/Impact.Server.Tests/FiveServiceLiveProtocolTests.RemainingReleaseAcceptance.cs',
              ROOT/'tests/Impact.Server.Tests/FiveServiceLiveProtocolTests.RemainingInputs.cs',
              ROOT/'tests/Impact.Server.Tests/FiveServiceLiveProtocolTests.SixProfessionBatch.cs']
    for path in tools:
        if path.suffix == '.cs':
            require(pinned_sources.get(path.relative_to(ROOT).as_posix()) == sha(path), 'Current diagnostic/codec source is not the original executed build')
    tools += [p for p in originals if not p.is_relative_to(ROOT/'work')]
    mapping,manifest,metadata = freeze_tools(tools)
    executing = {p:sha(p) for p in mapping}
    originals = [mapping.get(p,p) for p in originals]+list(mapping.values())+[manifest]
    hashes = {p.relative_to(ROOT).as_posix():sha(p) for p in dict.fromkeys(originals)}
    bundle['Lines'] = []
    for entry in wrapper['Appends']:
        p = workspace(base/entry['File'])
        require(p.parent == base and sha(p) == entry['Sha256'].lower() and p.stat().st_size == entry['End']-entry['Start'], 'Original Map append changed')
        bundle['Lines'] += p.read_text(encoding='utf-8-sig').splitlines()
    frequency = ctypes.c_longlong()
    require(ctypes.windll.kernel32.QueryPerformanceFrequency(ctypes.byref(frequency)), 'Actual QPC frequency unavailable')
    try:
        result = audit_execution(bundle,args.skill,frequency.value); status = 'proven'
    except Unproven as error:
        result = {'Reason':str(error)};status = 'unproven'
    require(all(sha(ROOT/p) == h for p,h in hashes.items()) and all(sha(p) == h for p,h in executing.items()), 'Original/executed dependency changed during review')
    records = []
    if status == 'proven':
        records = [make_record(bundle,args.skill,result,qualification,hashes,output,args.log_date)]
    contract_paths = {'Input':args.input,'ProducerInput':args.producer_input,'Catalog':args.catalog,'Inventory':args.inventory,
                      'Wrapper':base/'wrapper-batch.json','Sources':base/f'sources-{actor}.json','Admission':base/f'admission-{actor}.json',
                      'Release':base/f'release-{actor}.json','Observer':base/f'scythe-summon-observation-{actor}.json'}
    contract = {'SchemaVersion':1,'Kind':'typed-pure-target-command', **{k:{'Path':workspace(p).relative_to(ROOT).as_posix(),'Sha256':sha(workspace(p))} for k,p in contract_paths.items()}}
    with output.open('x',encoding='utf-8') as stream:
        json.dump({'Status':status,'QpcFrequency':frequency.value,'TargetCommandContract':contract,'Audit':result,
                   'ReviewTools':metadata,'OriginalHashes':hashes,'Records':records},stream,ensure_ascii=False,indent=2);stream.write('\n')
    print(json.dumps({'Status':status,'Review':output.relative_to(ROOT).as_posix(),'Records':len(records)}))
    return 0 if records else 2


if __name__ == '__main__':
    sys.exit(main())
