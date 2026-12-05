"""Current resource-queue control evidence; no native, PG or business writes.

A registered actionless control is resolved to its actual S37227 tail. The
temporary tail qualification is never a learned-key or source-policy grant.
Saved intake repeats the complete file audit in an isolated frozen process.
"""
import argparse
from collections import Counter
import copy
import ctypes
import datetime as dt
import hashlib
import json
import math
from pathlib import Path
import re
import struct
import subprocess
import sys

KIND = 'typed-resource-queue-control'
CATALOG_KIND = 'current-book-resource-queue-control'
TOOL_NAMES = ('skill_release_book_queue_control.py', 'review_book_queue_control_skill_release.py',
              'skill_release_tiers.py', 'review_native_skill_release.py',
              'review_dedicated_skill_release.py', 'export_book_queue_control_acceptance_catalog.ps1')
FACTS = ('LegalSource', 'PositiveNativeRegistration', 'Accepted', 'ActionOrQualifiedActionlessEffect',
         'FullObservation', 'NoUnexpectedFailureOrCancellation', 'ActualConfirmedRelease',
         'CurrentResourceQueueControlFamily', 'ActualControllerPositiveRegistration',
         'ActualQueueTailTemporaryQualification', 'NoPersistentTailRegistrationAdded',
         'NaturalGeneratorInputsFullyObserved', 'ExactSingleTailConsumed', 'WholeLocalFrameBijection')
ROOT = Path(__file__).resolve().parents[2]


def require(value, reason):
    if not value:
        raise ValueError('Resource queue control: ' + reason)


def read(path):
    def unique(items):
        value = {}
        for key, item in items:
            require(key not in value, 'duplicate JSON member: ' + key)
            value[key] = item
        return value
    return json.loads(Path(path).read_text(encoding='utf-8-sig'), object_pairs_hook=unique)


def digest(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def path_at(root, value):
    require(isinstance(value, str) and value and not Path(value).is_absolute(), 'relative original path required')
    path = (root / value).resolve()
    require(path.is_relative_to(root) and path.relative_to(root).as_posix() == value, 'original leaves workspace')
    return path


def binding(root, path):
    path = Path(path).resolve()
    require(path.is_relative_to(root), 'binding leaves workspace')
    return {'Path': path.relative_to(root).as_posix(), 'Sha256': digest(path)}


def bound(root, value):
    require(isinstance(value, dict) and set(value) == {'Path', 'Sha256'}, 'exact path/SHA binding required')
    path = path_at(root, value['Path'])
    require(re.fullmatch('[0-9a-f]{64}', value['Sha256']) and digest(path) == value['Sha256'],
            'original hash changed: ' + value['Path'])
    return path


def write_new(path, value):
    with Path(path).open('x', encoding='utf-8') as stream:
        json.dump(value, stream, ensure_ascii=False, indent=2)
        stream.write('\n')


def tool_tag(rows):
    require(len(rows) == len(TOOL_NAMES) and {v['OriginalSource'] for v in rows}
            == {'scripts/dev/' + name for name in TOOL_NAMES}, 'complete unique tool closure required')
    return hashlib.sha256('\n'.join(v['OriginalSource'] + ':' + v['Sha256']
        for v in sorted(rows, key=lambda v: v['OriginalSource'])).encode()).hexdigest()


def freeze(root):
    source = Path(__file__).resolve().parent
    rows = [{'OriginalSource': 'scripts/dev/' + name, 'Sha256': digest(source/name)} for name in TOOL_NAMES]
    tag = tool_tag(rows)
    folder = root/'work/tmp/book-queue-control-review-tools'/tag
    folder.mkdir(parents=True, exist_ok=True)
    for row in rows:
        name = Path(row['OriginalSource']).name
        target = folder/name
        if not target.exists():
            with target.open('xb') as stream:
                stream.write((source/name).read_bytes())
        require(digest(target) == row['Sha256'], 'frozen dependency changed')
        row['FrozenSource'] = target.relative_to(root).as_posix()
    return {'ToolsetSha256': tag, 'Sources': rows}


def checked_tools(root, tools):
    tag = tool_tag(tools['Sources'])
    require(tag == tools['ToolsetSha256'], 'frozen tool tag differs')
    folder = root/'work/tmp/book-queue-control-review-tools'/tag
    for row in tools['Sources']:
        path = bound(root, {'Path': row['FrozenSource'], 'Sha256': row['Sha256']})
        require(path.parent == folder and path.name == Path(row['OriginalSource']).name, 'frozen tool location differs')
    return folder


def stamp(value):
    when = dt.datetime.fromisoformat(value.replace('Z', '+00:00'))
    require(when.tzinfo is not None and when.utcoffset() is not None, 'original timezone required')
    return when


def u16(raw, at=0):
    return struct.unpack_from('<H', raw, at)[0]


def u32(raw, at):
    return struct.unpack_from('<I', raw, at)[0]


def decode_queue(raw):
    require(len(raw) >= 8 and u16(raw) == 37227, 'complete S37227 required')
    count = u16(raw, 6)
    require(count <= 3 and len(raw) == 8 + count * 4, 'S37227 count/length differs')
    queue = [u32(raw, 8 + index * 4) for index in range(count)]
    require(all(0 < value <= 65535 for value in queue), 'invalid queue identity')
    return {'Energy': u32(raw, 2), 'Queue': queue}


def positive_registration(raw, skill, rank):
    if len(raw) < 4 or u16(raw) != 61419:
        return False
    require(len(raw) == 4+u16(raw,2)*4, 'complete current S61419 required')
    pairs = [(u16(raw,n),u16(raw,n+2)) for n in range(4,len(raw),4)]
    require(len({v[0] for v in pairs}) == len(pairs), 'duplicate native value-delta keys')
    return rank > 0 and (skill,rank) in pairs


def exact_tail(before, after):
    require(before is not None and after is not None and before['Queue']
            and type(before['Sequence']) is int and type(after['Sequence']) is int
            and after['Sequence'] > before['Sequence']
            and after['ObservedTimestamp'] > before['ObservedTimestamp']
            and after['Energy'] == before['Energy'] and after['Queue'] == before['Queue'][:-1],
            'not a newer exact one-tail removal with unchanged energy')


def qualify_family(rows, definition):
    """Reconstruct the complete current Catalog predicate; no skill-ID list."""
    require(isinstance(rows, list) and rows and len({v['ClientId'] for v in rows}) == len(rows),
            'complete unique current selector3 rows required')
    controls, generated = [], []
    for row in rows:
        raw = row['RawFields']; identity = row['ClientId']
        require(type(identity) is int and 0 < identity <= 65535 and row['ClientKey'] == str(identity)
                and len(raw) == 87 and all(isinstance(v, str) for v in raw) and raw[0] == str(identity)
                and raw[31] == '3' and raw[33] == '64', 'current complete selector3/mask64 original differs')
        if raw[28] == '2' and raw[32] == '1' and raw[62] == '' and raw[3] == '':
            controls.append(identity)
        if raw[28] == '2' and raw[32] in {'1', '3', '4'} and raw[62] and int(raw[30] or 0) & (1 << 37):
            require(all(not v for v in raw[79:83]), 'generated selector3 has unsupported variable controls')
            generated.append(row)
    require(len(controls) == 1 and generated, 'unique complete current controller/generated family unavailable')
    groups = {}
    for row in generated:
        group = int(row['RawFields'][74] or 0)
        require(0 < group <= 65535, 'invalid original75 logical family')
        groups.setdefault(group, []).append(row)
    families = []
    for group, aliases in sorted(groups.items()):
        require(all(v['RawFields'][1:] == aliases[0]['RawFields'][1:] for v in aliases),
                'logical-family aliases differ beyond original identity')
        ids = sorted(v['ClientId'] for v in aliases)
        roots = sorted({int(v) for row in aliases for v in row['RawFields'][62].split(';') if v})
        require(roots and all(0 < v <= 0xffffffff for v in roots), 'positive exact family roots required')
        families.append({'SkillGroup': group, 'CanonicalSkill': ids[0], 'Aliases': ids, 'EffectIds': roots})
    require(definition['ReleaseControls'] == controls and definition['GenerationFamilies'] == families
            and definition['GeneratedSkills'] == [v['CanonicalSkill'] for v in families]
            and definition['GenerationPolicy'] == 'local-equal-logical-family-single-draw'
            and definition.get('UnresolvedGenerationGroups') == [], 'current logical-family projection differs')
    return {'Controls': controls, 'Families': families, 'GeneratedSkills': definition['GeneratedSkills'],
            'Boundary': 'Current raw family and explicit local minimum-alias/equal-family policy; official odds unconfirmed.'}


def frame_bijection(original, whole, actor, request, ended, frequency):
    ids = {37227, 40994, 16863, 42606, 8941, 63186, 1978, 17501, 28356, 28336}
    local = [v for v in original['Frames'] if request['At'] <= v['At'] <= ended and v['Opcode'] in ids]
    require(local and all(u16(bytes.fromhex(v['Hex'])) == v['Opcode'] for v in local), 'local raw opcode differs')
    def utc(at):
        return stamp(request['Utc']) + dt.timedelta(seconds=(at-request['At'])/frequency)
    selected = [v for v in whole if v['Character'] == actor and v['Id'] in ids
                and utc(request['At'])-dt.timedelta(milliseconds=1) <= stamp(v['Utc']) <= utc(ended)]
    require([v['Hex'].upper() for v in local] == [v['Hex'].upper() for v in selected],
            'whole/local relevant original stream is not bijective')
    errors = [abs((stamp(right['Utc'])-utc(left['At'])).total_seconds()*1000)
              for left, right in zip(local, selected)]
    require(all(v <= 100 for v in errors), 'whole/local QPC to UTC drift exceeds100ms')
    return {'Count': len(local), 'MaximumClockErrorMilliseconds': max(errors),
            'Policy': 'same-owner-strict-original-order-input-window'}


def action_identity(raw):
    if u16(raw) == 16863:
        require(len(raw) >= 39, 'truncated S16863')
        count = u16(raw, 32); second = 34 + count*4
        require(count <= 64 and second+2 <= len(raw) and u16(raw, second) == count
                and len(raw) == 39+count*8 and raw[-3:] == b'\0\0\0'
                and all(math.isfinite(struct.unpack_from('<f', raw, n)[0]) for n in
                    [16, 20]+list(range(34, second, 4))+list(range(second+2, len(raw)-3, 4))),
                'complete finite S16863 vectors/flags required')
        return u32(raw, 2), u16(raw, 10), u32(raw, 28)
    if u16(raw) == 42606:
        require(len(raw) >= 35, 'truncated S42606')
        count = u16(raw, 6); offset = 8+4*count
        require(1 <= count <= 129 and offset+8 <= len(raw), 'S42606 target layout differs')
        xs = u16(raw, offset+6); xp = offset+8; yp = xp+4*xs
        require(xs == count and yp+2 <= len(raw), 'S42606 X layout differs')
        ys = u16(raw, yp); tail = yp+2+4*ys
        require(ys == count and tail+7 == len(raw) and u16(raw, tail) == 0 and raw[-1] == 0
                and all(math.isfinite(struct.unpack_from('<f', raw, n)[0]) for n in
                    list(range(xp, yp, 4))+list(range(yp+2, tail, 4))), 'S42606 complete finite XY/flags required')
        return u32(raw, 2), u16(raw, offset), u32(raw, tail+2)
    return None


def audit_input(original, definition, catalog_row, whole, actor, rank, rank_source, wrapper, frequency, date, effects):
    from review_native_skill_release import current_request_geometry, qualified_actionless_buff_sources
    require(original.get('Error') is None and original['Plan']['InputKind'] == 'ordinary'
            and original['Plan']['Requested'] is True and original['Plan']['InputSupported'] is True,
            'error-free supported actual ordinary child/generator required')
    inputs = original['Inputs']
    require(len(inputs) == 1 and inputs[0]['Phase'].endswith('/actual-input'), 'one real input, no hidden retries/keyups required')
    request = inputs[0]; raw = bytes.fromhex(request['Hex']); skill = definition['SkillId']
    require(original['Plan']['Skill'] == skill and len(raw) == 10 and u16(raw, 2) == skill and u16(raw, 8) == 0,
            'exact actual control0 execution request differs')
    geometry = current_request_geometry(definition, original['Plan'], request, actor)
    receipt = original['Receipt']; observation = original['ReleaseObservation']; context = observation['Context']
    require(receipt['Character'] == actor and receipt['Skill'] == skill and receipt['RequestedSkillId'] == skill
            and receipt['ExpectedExecutionSkillId'] == skill and receipt['RequestHex'] == request['Hex']
            and receipt['RequestOpcode'] == u16(raw) and receipt['RequestSentTimestamp'] == request['At']
            and receipt['RequestSentUtc'] == request['Utc'], 'original request/receipt identity or clocks differ')
    require(all(stamp(v).astimezone(dt.timezone(dt.timedelta(hours=8))).date().isoformat() == date
                for v in (request['Utc'], receipt['RequestSentUtc'])), 'actual input differs from explicit UTC+8 log date')
    require(receipt['Accepted'] is True and receipt['Rejected'] is False and receipt['Failures'] == receipt['Cancellations'] == 0
            and receipt['ObservationInterrupted'] is False and not receipt['FailureFrames'] and not receipt['StopFrames']
            and not receipt.get('PriorMisses') and receipt.get('Attempts') == 1, 'rejected, cancelled, failed, interrupted or retried input')
    require(observation['WindowComplete'] is True and observation['TimedOut'] is False and observation['DroppedFrames'] == 0
            and observation['RequestAt'] == request['At'] and context['ActualRank'] == rank
            and context['RankSource'] == rank_source and context.get('ConcurrentMovement') is None
            and context['KeepingInput'] is False and context['ExpectedKeepingStopReason'] is None,
            'complete exact ordinary source observation required')
    spell = catalog_row['Definition']; timing = context['Timing']; expected = catalog_row['Timing']['Derived']
    require(catalog_row['PlayerDefinition'] == definition and spell['Skill'] == skill
            and spell['RawFields'] == definition['Source']['RawFields']
            and len(spell['RawFields']) == 87 and all(timing.get(k) == v for k, v in expected.items())
            and timing['Skill'] == skill and timing['Registered'] == rank
            and timing['PreparationMilliseconds'] == 0 and context['ExecutionTargetMode'] == spell['TargetMode']
            and context['ExecutionIsSelfEffectCast'] == spell['IsSelfEffectCast'], 'same-Core exact-rank source/timing differs')
    require(timing['SourceObservationMilliseconds'] == max(timing['LastHitMilliseconds'], timing['EndMilliseconds'],
                timing['CastGateMilliseconds']) + 1500
            and timing['SourceObservationMilliseconds'] < context['WindowBudgetMilliseconds'] <= 180000,
            'complete current source window/budget differs')
    frames = [(v, bytes.fromhex(v['Hex'])) for v in original['Frames'] if request['At'] <= v['At'] <= observation['EndedAt']]
    require(all(u16(r) == v['Opcode'] for v, r in frames)
            and not any(v['Opcode'] in (1978, 63186) for v, r in frames), 'actual raw rejection/cancellation present')
    starts = [(v, r) for v, r in frames if v['Opcode'] == 40994]
    require(len(starts) == 1 and len(starts[0][1]) == 14 and u16(starts[0][1], 2) == skill
            and starts[0][1][12] == 1 and u32(starts[0][1], 4) == 0 and starts[0][1][13] == 0
            and starts[0][0] == observation['Accepted'], 'one exact accepted instant S40994 required')
    accepted = starts[0][0]
    actions = [(v, r, action_identity(r)) for v, r in frames if v['Opcode'] in (16863, 42606)]
    require(all(a[1] == skill and v['At'] >= accepted['At'] for v, r, a in actions)
            and len({a[0] for v, r, a in actions}) <= 1, 'wrong or pre-admission action/cast')
    required = request['At'] + wrapper['ObserveMilliseconds']*frequency/1000
    graph, qualified = [], []
    if timing['Actionless']:
        require(spell['IsActionlessSelfEffect'] is True and spell['RawFields'][3] in ('', '0', '-1'),
                'unqualified missing action cannot become actionless')
        allowed = set(spell['EffectIds'])
        for root in spell['EffectIds']:
            item = effects[root]; require(not item['Gaps'], 'unresolved current root graph')
            for macro in item['Macros']:
                p = macro['Parameters']
                if macro['Kind'] == 1084 and len(p) >= 3 and p[0] == 100 and p[1] > 0 and p[2] > 0:
                    require(not effects[int(p[1])]['Gaps'], 'unresolved deterministic current self child')
                    allowed.add(int(p[1])); graph.append({'Root': root, 'Macro': macro, 'Child': int(p[1])})
        before = {(v['Actor'], v['Effect'], v['SourceKey']) for v in context['BuffSourcesBefore']}
        qualified = qualified_actionless_buff_sources(frames, actor, allowed, before, max(accepted['At'], request['At']))
        require(qualified and all(v['Opcode'] == 16863 and a[2] == 0xffffffff for v, r, a in actions),
                'no exact newly installed current own root/self-child')
        required = max(required, accepted['At']+(timing['CastGateMilliseconds']+1500)*frequency/1000)
    else:
        require(actions and timing['MotionSha256'] and timing['KfmSha256']
                and int(spell['RawFields'][3]) == spell['AnimationSelector'] == timing['Action'], 'current action source missing')
        motion = catalog_row['Timing']['Motion']; ends = [v for v in motion['Keys'] if v['Name'] == 'end']
        require(len(ends) == 1 and motion['DeclaredKeyCount'] == len(motion['Keys'])
                and all(math.isfinite(v['TimeSeconds']) and v['TimeSeconds'] >= 0 for v in motion['Keys'])
                and timing['EndMilliseconds'] == math.ceil(struct.unpack('<f', struct.pack('<f', ends[0]['TimeSeconds']))[0]*1000)
                and timing['EndMilliseconds'] >= timing['LastHitMilliseconds'] >= 0, 'complete exact Motion End differs')
        for v, r, a in actions:
            if v['Opcode'] == 42606 and spell['AreaShapeMode'] == 1:
                require(u16(r, 6) == 1 and u32(r, 8) == 0 and a[2] == 0xffffffff, 'directional action shape differs')
            else:
                require(a[2] == timing['Action'], 'actual action differs from current Motion source')
        require(observation['AllActions'] == [v for v, r, a in actions] and observation['Action'] == actions[0][0],
                'raw action stream differs from original observer')
        required = max(required, max(v['At'] for v, r, a in actions)
                       +(max(timing['EndMilliseconds'], timing['LastHitMilliseconds'])+1500)*frequency/1000)
    require(observation['RequiredEndAt'] == required and observation['EndedAt'] >= required
            and receipt['ObservationEndTimestamp'] >= observation['EndedAt']
            and receipt['ObservationMilliseconds'] == int((receipt['ObservationEndTimestamp']-request['At'])*1000/frequency),
            'complete calculated End/tail not observed')
    whole_check = frame_bijection(original, whole, actor, request, observation['EndedAt'], frequency)
    return {'Skill': skill, 'RankSource': rank_source, 'Rank': rank, 'Request': request, 'Accepted': accepted,
            'Actions': [v for v, r, a in actions], 'Timing': timing, 'RequiredEndAt': required,
            'EndedAt': observation['EndedAt'], 'QualifiedSelfGraph': graph, 'QualifiedEffects': qualified,
            'WholeLocalFrameBijection': whole_check, 'Geometry': geometry}


def state_binding(state, whole, actor, request, frequency, *, latest_before=None):
    require(isinstance(state, dict) and type(state['Sequence']) is int and state['Sequence'] > 0
            and type(state['ObservedTimestamp']) is int, 'observed native queue state required')
    decoded = decode_queue(bytes.fromhex(state['Hex']))
    require(all(state[k] == value for k, value in decoded.items()), 'queue metadata differs from exact wire')
    def utc(at):
        return stamp(request['Utc']) + dt.timedelta(seconds=(at-request['At'])/frequency)
    candidates = [v for v in whole if v['Character'] == actor and v['Id'] == 37227
                  and v['Hex'].upper() == state['Hex'].upper()
                  and abs((stamp(v['Utc'])-utc(state['ObservedTimestamp'])).total_seconds()) <= .1]
    require(len(candidates) == 1, 'native queue state lacks one exact whole-stream clock-bound original')
    if latest_before is not None:
        prior = [v for v in whole if v['Character'] == actor and v['Id'] == 37227 and stamp(v['Utc']) <= latest_before]
        require(prior and candidates[0] == prior[-1], 'dispatch/preparation used a stale S37227 queue')
    return candidates[0]


def collect(root, catalog_path, inventory_path, *, catalog_kind=CATALOG_KIND,
            binary_directory='book-queue-control-catalog-binaries'):
    """Load the bounded immutable input closure; never scan live services."""
    paths = {catalog_path.resolve(), inventory_path.resolve()}; catalog = read(catalog_path)
    require(catalog.get('SchemaVersion') == 1 and catalog.get('Kind') == catalog_kind
            and catalog.get('ReadOnly') is True and catalog.get('StaticOnly') is False, 'same-Core actual Catalog required')
    docs = {}; bindings = catalog['Bindings']
    require(set(bindings) == {'Input','Wrapper','Setup','Sources','Whole','Admission','Release'}, 'complete run bindings required')
    for name, value in bindings.items():
        p = bound(root, value); paths.add(p); docs[name] = read(p)
    base = bound(root, bindings['Input']).parent
    require(all(bound(root, v).parent == base for v in bindings.values()), 'cross-run originals')
    wrapper = docs['Wrapper']; build = None
    for field, hash_field in (('BuildProof','BuildProofSha256'), ('SourceManifest','SourceManifestSha256')):
        p = path_at(root, wrapper[field]); require(digest(p) == wrapper[hash_field].lower(), 'native build/source hash differs')
        paths.add(p)
        if field == 'BuildProof':
            build = read(p)
    require(build['BuildExitCode'] == 0 and build['Core'].lower() == wrapper['Core'].lower()
            and build['Dll'].lower() == wrapper['Harness'].lower() and build['SourcesFrozen'] is True
            and build['ProductArtifactsFrozen'] is True and build['SourceManifest'] == wrapper['SourceManifest']
            and build['SourceManifestSha256'].lower() == wrapper['SourceManifestSha256'].lower(),
            'actual native harness/product build not qualified')
    product_path = path_at(root, build['ProductBuildProof']); paths.add(product_path)
    require(digest(product_path) == build['ProductBuildProofSha256'].lower(), 'actual product build hash differs')
    product = read(product_path)
    require(product['Core'].lower() == wrapper['Core'].lower() and product['SourcesFrozen'] is True,
            'actual product Core/source qualification differs')
    for document in (build, product):
        for field in ('SourceManifest', 'ArtifactManifest'):
            p = path_at(root, document[field]); paths.add(p)
            require(digest(p) == document[field+'Sha256'].lower(), 'actual immutable manifest differs')
    execution = catalog['Execution']
    for name in ('FrozenCore', 'FrozenMap', 'FleetEvidence'):
        p = bound(root, execution[name]); paths.add(p)
        if name != 'FleetEvidence':
            require(p.parent.parent == root/'work/tmp'/binary_directory
                    and p.parent.name == digest(p), 'immutable executed binary path differs')
    require(execution['FrozenCore']['Sha256'] == wrapper['Core'].lower()
            == execution['ExecutedCoreBeforeSha256'] == execution['ExecutedCoreAfterSha256'], 'Catalog executed Core differs')
    artifacts = read(path_at(root, product['ArtifactManifest']))
    require(any(Path(v['Path']).name == 'Impact.Map.dll' and v['Hash'].lower() == execution['FrozenMap']['Sha256'] for v in artifacts),
            'actual Map consumer differs from product artifacts')
    maps = [v for v in read(bound(root, execution['FleetEvidence']))['services'] if v['role'] == 'map']
    require(len(maps) == 1 and maps[0]['instanceId'] == wrapper['MapInstance'], 'actual Map instance differs')
    for entry in wrapper['Appends']:
        p = base/entry['File']; require(p.resolve().parent == base and digest(p) == entry['Sha256'].lower()
            and p.stat().st_size == entry['End']-entry['Start'], 'whole original Map append differs')
        paths.add(p)
    inventory = read(inventory_path)
    from skill_release_tiers import tier_data
    tier_data(inventory, root)
    source = inventory['TierContextSource']
    for name, hash_field in (('InputInventory','InputInventorySha256'), ('CatalogEvidence','CatalogEvidenceSha256'), ('CatalogProof','CatalogProofSha256')):
        p = path_at(root, source[name]); paths.add(p)
        require(digest(p) == source[hash_field], 'frozen inventory source differs')
    return catalog, docs, base, inventory, paths


def render(root, catalog_path, inventory_path, controller, date, frequency, output_path, tools):
    from review_dedicated_skill_release import native_rank
    from skill_release_tiers import native_qualification
    root = Path(root).resolve()
    require(type(frequency) is int and frequency > 0 and re.fullmatch(r'\d{4}-\d{2}-\d{2}', date), 'QPC/explicit UTC+8 date required')
    catalog, docs, base, inventory, paths = collect(root, catalog_path, inventory_path)
    data, wrapper, setup, source, whole = (docs[k] for k in ('Input','Wrapper','Setup','Sources','Whole'))
    require(base.relative_to(root).parts[:3] == ('work','logs',date.replace('-','')) and base.name.startswith('skill-release-'), 'original log date/path differs')
    require(wrapper['ExitCode'] == 0 and setup['Persistent'] is True and setup['Retained'] is True and len(setup['Members']) == 1,
            'one successful retained native run required')
    actor = setup['Members'][0]['Id']; branch = source['Profile']['WeaponExpert']['SelectedBranch']; mask = source['Profile']['ClassMask']
    require(mask == 64 and branch == wrapper['Branch'] == data['Branch'] and data['Character'] == actor
            and data['Profile'] == source['Profile'] and data['Kind'] == 'remaining-book-resource-queue-controller'
            and data['Reason'] is None, 'actual controller owner/profile/branch/error differs')
    require(all(setup[field] == inventory[field] == catalog[field] for field in ('GameSha256','PackageIndexSha256')),
            'current resource identity differs')
    infos = {v['Name']:v for v in catalog['SourceInfo']}
    require(len(infos) == len(catalog['SourceInfo']) and infos['C_Spell.ini']['Version'] == 'V.16'
            and infos['C_Spell.ini']['ColumnCount'] == 87 and infos['C_Enchant.ini']['ColumnCount'] == 63,
            'current complete87 spell/63 effect source identity required')
    tier_export = read(path_at(root,inventory['TierContextSource']['CatalogEvidence']))
    static_infos = {v['Name']:v for v in tier_export['SourceInfo']}
    require(all(infos[name] == static_infos[name] for name in ('C_Spell.ini','C_SpellFormula.ini','C_Enchant.ini')),
            'actual source Catalog differs from the immutable current resource inventory')
    for frame in whole:
        if frame['Character'] == actor:
            require(u16(bytes.fromhex(frame['Hex'])) == frame['Id'], 'whole native frame ID differs from raw opcode')
    family = qualify_family(catalog['Selector3Rows'], catalog['GenerationDefinition'])
    require(data['GenerationDefinition'] == catalog['GenerationDefinition'] and controller in family['Controls'], 'actual family/control differs')
    control = data['Controller']; plan = data['Plan']
    require(control['Skill'] == controller == plan['Skill'] and control['Definition'] == catalog['ControllerDefinition']
            and control['Definition'] == next(v for v in source['Skills'] if v['SkillId'] == controller)
            and plan['Requested'] is True and plan['InputSupported'] is False
            and plan['InputKind'] == 'current-resource-queue-controller' and plan['ResourceQueueControllerOnly'] is True
            and plan['ControllerChoices'] == family['GeneratedSkills'], 'complete controller native source/plan differs')
    raw_control = next(v['RawFields'] for v in catalog['Selector3Rows'] if v['ClientId'] == controller)
    require(control['Definition']['Source']['RawFields'] == raw_control, 'actual controller87 original differs')
    execution = data['ExecutionInput']; request = execution['Inputs'][0]
    rank, registration = native_rank([v for v in whole if v['Character'] == actor], controller, request['Utc'])
    require(rank > 0 and control['ActualRegisteredRank'] == plan['NativeRegisteredValue'] == rank and registration['Id'] == 61419,
            'actual controller positive S61419 rank missing')
    registration_candidates = [v for v in control['NativeRegistrationFrames'] if v['Opcode'] == 61419
        and positive_registration(bytes.fromhex(v['Hex']),controller,rank) and v['At'] <= request['At']]
    require(registration_candidates, 'positive controller raw registration not bound to this connection')
    positive_local = max(registration_candidates,key=lambda v:v['At'])
    positive_whole = [v for v in whole if v['Character'] == actor and v['Id'] == 61419
        and v['Hex'].upper() == positive_local['Hex'].upper()
        and abs((stamp(v['Utc'])-stamp(request['Utc'])).total_seconds()
                -(positive_local['At']-request['At'])/frequency) <= .1]
    # Native value deltas can repeat the same bytes during preparation. Pair
    # the initial snapshot with its own receive clock, while independently
    # replaying every later delta/removal up to dispatch for the final rank.
    require(len(positive_whole) == 1, 'initial positive controller local/whole receiver clock differs')
    qualification = native_qualification(inventory, source, controller, root)
    q = data['ExecutionQualification']; before = data['BeforeDispatch']; after = data['After']; definition = data['ExecutionDefinition']; tail = definition['SkillId']
    require(q['Controller'] == controller and q['ActualRank'] == rank and q['ActualQueueTail'] == tail
            and q['BeforeDispatch'] == before and q['NoPersistentRegistrationAdded'] is True
            and before['Queue'] and before['Queue'][-1] == tail and tail in family['GeneratedSkills'], 'exact actual tail temporary qualification differs')
    tail_rank, _ = native_rank([v for v in whole if v['Character'] == actor], tail, request['Utc'])
    require(tail_rank == 0 and execution['Plan']['NativeRegisteredValue'] == 0, 'generated tail must not be granted persistent registration')
    require(all(native_rank([v for v in whole if v['Character'] == actor], tail, v['Utc'])[0] == 0
                for v in whole if v['Character'] == actor and v['Id'] in (61419,49406,26144)), 'tail acquired a persistent native registration in this run')
    raw_tail = next(v['RawFields'] for v in catalog['Selector3Rows'] if v['ClientId'] == tail)
    require(definition['Source']['RawFields'] == raw_tail, 'actual executed tail87 differs')
    items = {v['Label']:v for v in catalog['Executions']}
    require(len(items) == len(catalog['Executions']) == len(data['Preparations'])+1
            and set(items) == {'Execution'} | {'Preparation'+str(i) for i in range(len(data['Preparations']))}, 'complete actual execution Catalog set differs')
    effects = {v['Effect']:v for v in catalog['Effects']}
    require(len(effects) == len(catalog['Effects']), 'duplicate current effect graph identities')
    initial_frame = state_binding(data['InitialState'], whole, actor, request, frequency)
    previous = data['InitialState']; preparations = []
    require(len(data['Preparations']) <= 12, 'natural preparation budget exceeded')
    for index, item in enumerate(data['Preparations']):
        generator = item['GeneratorDefinition']; native = item['NativeInput']; variables = item['GeneratorVariables']; gid = generator['SkillId']
        require(item['Before'] == previous and not previous['Queue'] and generator['ClassMask'] == mask
                and variables['DefinitionSelectorRaw'] == 2 and variables['WeaponClassMask'] == mask
                and variables['Variables'].keys() == {'0'} and len(variables['Variables']['0']) == 1
                and 0 < variables['Variables']['0'][0] <= 32767
                and items['Preparation'+str(index)]['Variables'] == variables
                and generator['Targeting']['TargetMode'] == 4 and native['Plan']['Recovery'] is False,
                'not a real current selector2 positive-gain ordinary generator')
        generator_request = native['Inputs'][0]
        grank, gregistration = native_rank([v for v in whole if v['Character'] == actor], gid, generator_request['Utc'])
        require(grank > 0 and native['Plan']['NativeRegisteredValue'] == grank, 'generator actual positive native registration missing')
        gqualification = native_qualification(inventory, source, gid, root)
        audited = audit_input(native, generator, items['Preparation'+str(index)], whole, actor, grank, gid, wrapper, frequency, date, effects)
        state_binding(item['Before'], whole, actor, generator_request, frequency, latest_before=stamp(generator_request['Utc']))
        state_binding(item['After'], whole, actor, generator_request, frequency)
        gain = variables['Variables']['0'][0]; total = previous['Energy'] + gain
        require(item['After']['Sequence'] > previous['Sequence'] and item['After']['ObservedTimestamp'] > generator_request['At']
                and item['After']['Energy'] == (0 if total >= 50 else total)
                and (len(item['After']['Queue']) == 1 and item['After']['Queue'][0] in family['GeneratedSkills'] if total >= 50 else not item['After']['Queue']),
                'actual natural selector2 publication contradicts pinned local single-draw policy')
        preparations.append({'Generator':gid,'Registration':gregistration,'RegistrationQualification':gqualification,
                             'Input':audited,'Before':item['Before'],'After':item['After'],'Gain':gain})
        previous = item['After']
    require(previous == before, 'unaccounted resource mutation between natural preparation and dispatch')
    before_frame = state_binding(before, whole, actor, request, frequency, latest_before=stamp(request['Utc']))
    after_frame = state_binding(after, whole, actor, request, frequency)
    require(before['ObservedTimestamp'] < request['At'] < after['ObservedTimestamp'] <= execution['Receipt']['ObservationEndTimestamp'],
            'queue consumption outside this actual input window')
    exact_tail(before, after)
    tail_audit = audit_input(execution, definition, items['Execution'], whole, actor, rank, controller, wrapper, frequency, date, effects)
    own_queue_frames = [v for v in execution['Frames'] if v['Opcode'] == 37227 and request['At'] <= v['At'] <= tail_audit['EndedAt']]
    require(len(own_queue_frames) == 1 and own_queue_frames[0]['Hex'].upper() == after['Hex'].upper(), 'not one exact observed post-input tail consumption publication')
    release, admission = docs['Release'], docs['Admission']
    require(release['Confirmed'] is True and release['Retained'] is True and release['Owner']['OwnerPresent'] is False
            and release['Owner']['LeaseUntilUtcMs'] == 0 and admission['Before']['OwnerPresent'] is False
            and admission['After']['OwnerPresent'] is True
            and release['Owner']['OwnerEpoch'] == admission['After']['OwnerEpoch'] == admission['Before']['OwnerEpoch']+1,
            'accurate retained normal Confirmed owner release missing')
    lines = []
    for entry in wrapper['Appends']:
        if entry['File'].endswith('.log'):
            lines.extend((base/entry['File']).read_text(encoding='utf-8-sig').splitlines())
    errors = [v for v in lines if re.search(r'faulted|exception|degraded|unresolved|reject|refus|aborted|consumer-unavailable|unqualified',v,re.I)]
    require(not errors, 'actual complete Map append contains unresolved failure: '+str(errors[:3]))
    deferred_ai = []
    for line in lines:
        match = re.fullmatch(r'\[([^]]+)\] owned summon skill deferred: actor=(\d+), template=(\d+), reason=(\S+)',line)
        if match:
            when = stamp(match[1])
            deferred_ai.append({'Utc':match[1],'Actor':int(match[2]),'Template':int(match[3]),'Reason':match[4],
                'BeforeActualTailInput':when < stamp(request['Utc']),'Line':line})
    ai_issue = ''
    for actor_id, template, reason in sorted({(v['Actor'],v['Template'],v['Reason']) for v in deferred_ai}):
        group = [v for v in deferred_ai if (v['Actor'],v['Template'],v['Reason']) == (actor_id,template,reason)]
        first, last = group[0], group[-1]
        position = '首次早于实际队尾输入，不能归为本次控制/实际队尾的接纳失败' if first['BeforeActualTailInput'] else '出现于实际队尾输入之后，独立效果归属待核'
        ai_issue += (f"；原Map实际记录召唤物actor{actor_id}/template{template}在{first['Utc']}至{last['Utc']}"
                     f"共{len(group)}次{reason}，{position}；该召唤物自主AI仍未验")
    folder = checked_tools(root, tools)
    require(catalog['HelperSha256'] == digest(folder/'export_book_queue_control_acceptance_catalog.ps1'), 'executed Catalog helper differs from frozen dependency')
    for row in tools['Sources']:
        paths.add(bound(root, {'Path':row['FrozenSource'],'Sha256':row['Sha256']}))
    hashes = {p.relative_to(root).as_posix():digest(p) for p in sorted(paths)}
    evidence = list(hashes) + [output_path.resolve().relative_to(root).as_posix()]
    record = {'ClassMask':mask,'Branch':branch,'SkillId':controller,'Status':'已通过','Counted':True,
        'Batch':base.name,'VerifiedAt':date,'InputKind':'resource-queue-control','ReviewKind':KIND,
        'RegistrationQualification':qualification,
        'EffectStatus':f'真实正登记控制键解析S37227队尾{tail}；自然准备{len(preparations)}次、队尾实际接纳/完整End及精确单尾消费。',
        'Issue':'控制键无直接动作/root，不直发控制键；实际队尾仅本次临时资格，不添加持久技能。完整伤害/恢复、所有生成成员、官方概率与图形表现另验。'+ai_issue,
        'ResourceQueueControl':{'Controller':controller,'ActualControllerRank':rank,'ActualTail':tail,
            'TemporaryQualificationOnly':True,'PersistentTailRegisteredRank':0,'GenerationPolicy':family['Boundary']},
        'Facts':{name:True for name in FACTS},'Evidence':evidence}
    audit = {'Character':actor,'Branch':branch,'Family':family,'ControllerRegistration':registration,
        'ControllerRegistrationLocal':positive_local,'ControllerInitialPositiveWholeFrame':positive_whole[0],
        'RegistrationQualification':qualification,
        'InitialState':data['InitialState'],'InitialNativeFrame':initial_frame,'Preparations':preparations,
        'BeforeDispatch':before,'BeforeNativeFrame':before_frame,'ActualExecution':tail_audit,
        'After':after,'AfterNativeFrame':after_frame,'Release':release,
        'SeparateOwnedSummonAiDeferrals':deferred_ai,
        'Boundary':'Current controller, natural inputs and exact actual tail release only; no GUI/official formula/all-family gameplay verdict.'}
    return {'SchemaVersion':1,'Kind':KIND,'ReviewKind':KIND,'QpcFrequency':frequency,
            'ResourceQueueControlContract':{'Inventory':binding(root,inventory_path),'Catalog':binding(root,catalog_path),
                'Controller':controller,'LogDate':date,'ReviewTools':tools},'OriginalHashes':hashes,'Audit':audit,'Records':[record]}


def inspect_review(root, review_path, review, row, inventory):
    require(review.get('SchemaVersion') == 1 and review.get('Kind') == review.get('ReviewKind') == row.get('ReviewKind') == KIND,
            'explicit queue capability version required')
    require(len(review['Records']) == 1 and {k:v for k,v in row.items() if k not in ('Review','EvidenceHashes')} == review['Records'][0],
            'stored row differs from exact independently reviewed record')
    contract = review['ResourceQueueControlContract']; folder = checked_tools(root,contract['ReviewTools'])
    require(read(bound(root,contract['Inventory'])) == inventory, 'another immutable inventory')
    hashes = review['OriginalHashes']
    require(set(row['Evidence']) == set(hashes) | {review_path.relative_to(root).as_posix()}, 'incomplete immutable evidence closure')
    for value, expected in hashes.items():
        require(digest(path_at(root,value)) == expected, 'original changed: '+value)
    return folder


def validate_record(row, known, saved, root):
    root = Path(root).resolve(); inventory = getattr(known,'inventory',None)
    require(inventory is not None, 'current immutable inventory required')
    if saved:
        review_path = bound(root,row['Review']); review = read(review_path)
    else:
        pending = getattr(known,'pending_review',None)
        require(pending is not None, 'independent pending review required; facts alone cannot pass')
        review_path, review = pending; review_path = Path(review_path).resolve()
        require(read(review_path) == review, 'pending review changed')
    folder = inspect_review(root,review_path,review,row,inventory); sha = digest(review_path)
    completed = subprocess.run([sys.executable,'-I','-B',str(folder/'skill_release_book_queue_control.py'),
        '--worker',str(root),str(review_path),sha],cwd=root,capture_output=True,text=True,encoding='utf-8',timeout=90)
    require(completed.returncode == 0, 'isolated frozen raw replay rejected: '+completed.stderr[-2500:])
    require(json.loads(completed.stdout) == {'Kind':KIND,'RawReplay':True,'SkillId':row['SkillId']}, 'independent replay result differs')
    require(digest(review_path) == sha, 'formal changed during independent replay')


def worker(root, review_path, sha):
    root, review_path = Path(root).resolve(), Path(review_path).resolve()
    require(digest(review_path) == sha, 'formal changed before independent replay')
    review = read(review_path); contract = review['ResourceQueueControlContract']
    folder = checked_tools(root,contract['ReviewTools'])
    require(Path(__file__).resolve().parent == folder, 'worker must execute the exact frozen module')
    sys.path.insert(0,str(folder))
    import review_dedicated_skill_release as dedicated
    dedicated.ROOT = root
    inventory_path = bound(root,contract['Inventory']); catalog_path = bound(root,contract['Catalog'])
    inspect_review(root,review_path,review,review['Records'][0],read(inventory_path))
    expected = render(root,catalog_path,inventory_path,contract['Controller'],contract['LogDate'],
                      review['QpcFrequency'],review_path,contract['ReviewTools'])
    require(expected == review, 'formal differs from complete frozen independent raw replay')
    require(digest(review_path) == sha, 'formal changed during raw replay')
    print(json.dumps({'Kind':KIND,'RawReplay':True,'SkillId':contract['Controller']}))


if __name__ == '__main__':
    require(len(sys.argv) == 5 and sys.argv[1] == '--worker', 'isolated worker only')
    worker(sys.argv[2],sys.argv[3],sys.argv[4])
