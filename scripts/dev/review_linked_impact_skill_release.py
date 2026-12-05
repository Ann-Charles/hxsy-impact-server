"""Independently review a current explicit linked impact projectile, read only."""
import argparse
import copy
import ctypes
import json
import math
import re
import struct
import sys
from pathlib import Path

sys.dont_write_bytecode = True
from review_dedicated_skill_release import ROOT, native_rank, read, sha, stamp, u16, u32


def audit(data, whole, catalog, parent_review, wrapper, setup, source, admission, released, lines, parent, child, frequency):
    assert wrapper['ExitCode'] == 0 and len(setup['Members']) == 1
    actor = setup['Members'][0]['Id']
    assert source['Profile']['WeaponExpert']['SelectedBranch'] == wrapper['Branch']
    assert catalog['CoreSha256'].upper() == wrapper['Core'].upper()
    for name in ('GameSha256', 'PackageIndexSha256'):
        assert catalog[name] == setup[name]
    assert catalog['CurrentPublicImpactQualified'] and catalog['CompleteChildGraphsQualified']
    p, c = catalog['Parent'], catalog['Child']
    assert p['Skill'] == parent and c['Skill'] == child
    link = p['RawFields'][52].split('$')
    assert len(link) == 3 and int(link[0]) == child and int(link[1]) > 0 and link[2] == '0'
    assert p['Kind'] == c['Kind'] == 2 and p['TargetMode'] == c['TargetMode'] == 4
    assert p['AreaShapeMode'] == 0 and p['AnimationSelector'] > 0
    assert c['AreaShapeMode'] == 1 and c['AnimationSelector'] == 0
    assert p['SpellSha256'] == c['SpellSha256'] and len(p['SpellSha256']) == 64
    assert p['FormulaSha256'] == c['FormulaSha256'] and len(p['FormulaSha256']) == 64
    assert p['SpellGroup'] > 0 and p['SpellGroup'] == c['SpellGroup']
    allowed = (1 << 37) | 32
    assert int(p['Flags']) & ~allowed == int(c['Flags']) & ~allowed == 0
    assert p['WeaponMask'] > 0 and c['WeaponMask'] in (0, p['WeaponMask'])
    assert c['RawFields'][3] == '-1' and c['RawFields'][31] in ('', '0') and c['RawFields'][14]
    assert all(c['RawFields'][column - 1] in ('', '0') for column in (3, 35, 36, 37, 42, 44, 45, 46, 47, 48, 49, 50, 51, 52, 53, 80, 81, 82, 83))
    assert c['AdditionalRootEffects'] is None and c['RootEffects']['CandidateProbabilityPercent'] == 100
    assert 0 < c['RootEffects']['CandidateDurationTenths'] <= 32767
    assert c['EffectIds'] and len(set(c['EffectIds'])) == len(c['EffectIds'])
    assert {e['Effect'] for e in catalog['Effects']} == set(c['EffectIds'])
    assert all(e['Gaps'] == [] and e['SourceSha256'] for e in catalog['Effects'])
    speed, distance, width = float(catalog['Pattern']['Speed']), c['MaximumRange'], c['AreaShapeExtent']
    assert all(math.isfinite(n) and n > 0 for n in (speed, distance, width))
    assert speed == float(c['RawFields'][16])
    cuts, effect_keys = catalog['HitOffsetsSeconds'], catalog['EffectKeys']
    assert cuts and len(cuts) == len(effect_keys) and effect_keys[-1] and not any(effect_keys[:-1])
    assert all(0 <= n <= catalog['ParentAnimationSeconds'] for n in cuts) and cuts == sorted(cuts)
    assert data['Error'] is None and data['Plan']['Skill'] == parent
    assert data['Plan']['LinkedRaw'] == p['RawFields'][52] and child in data['Plan']['LinkedChildren']
    requests = [item for item in data['Inputs'] if item['Phase'].endswith('/actual-input')]
    assert len(requests) == 1
    request = requests[0]
    raw_request = bytes.fromhex(request['Hex'])
    assert len(raw_request) == 10 and u16(raw_request, 0) == 59811 and u16(raw_request, 2) == parent
    target = u32(raw_request, 4)
    assert target and target != actor
    assert not any(len(bytes.fromhex(item['Hex'])) == 10 and u16(bytes.fromhex(item['Hex']), 0) in (41097, 59811)
                   and u16(bytes.fromhex(item['Hex']), 2) == child for item in data['Inputs'])
    rank, registration = native_rank(whole, parent, request['Utc'])
    child_rank, _ = native_rank(whole, child, request['Utc'])
    observation = data['ReleaseObservation']
    timing = observation['Context']['Timing']
    assert rank > 0 and timing['Registered'] == data['Plan']['NativeRegisteredValue'] == rank
    assert p['FormulaKey'] == c['FormulaKey'] == rank
    assert timing == catalog['ParentTiming'] == parent_review['Audit']['Timing']
    assert timing['Skill'] == parent and timing['Action'] == p['AnimationSelector']
    assert timing['MotionSha256'] == catalog['ParentMotion']['SourceSha256'] and timing['KfmSha256']
    assert timing['PreparationMilliseconds'] == 0 and not timing['Actionless']
    assert observation['WindowComplete'] and not observation['TimedOut'] and observation['DroppedFrames'] == 0
    assert observation['EndedAt'] == parent_review['Audit']['ActualEndAt']
    assert request == parent_review['Audit']['Request']
    pr = parent_review['Records']
    assert len(pr) == 1 and pr[0]['SkillId'] == parent and pr[0]['ClassMask'] == source['Profile']['ClassMask']
    assert pr[0]['Branch'] == wrapper['Branch'] and pr[0]['Status'] == '已通过'
    assert all(pr[0]['Facts'][key] for key in ('LegalSource', 'PositiveNativeRegistration', 'Accepted', 'FullObservation', 'ActualConfirmedRelease'))
    frames = [(frame, bytes.fromhex(frame['Hex'])) for frame in data['Frames'] if request['At'] <= frame['At'] <= observation['EndedAt']]
    assert all(u16(raw, 0) == frame['Opcode'] for frame, raw in frames)
    assert not any(frame['Opcode'] in (1978, 63186) for frame, raw in frames)
    accepted = [f for f, raw in frames if f['Opcode'] == 40994 and u16(raw, 2) == parent and len(raw) == 14 and raw[12] != 0]
    actions = [(f, raw) for f, raw in frames if f['Opcode'] == 16863 and u16(raw, 10) == parent]
    assert len(accepted) == len(actions) == 1
    action, raw_action = actions[0]
    assert parent_review['Audit']['Actions'] == [action] and u32(raw_action, 6) == target
    assert u32(raw_action, 28) == timing['Action']
    parent_cast = u32(raw_action, 2)
    assert parent_cast and observation['EndedAt'] >= action['At'] + (timing['EndMilliseconds'] + 1500) * frequency / 1000
    parents, children = [], []
    for frame, raw in frames:
        if frame['Opcode'] != 8941:
            continue
        assert len(raw) == 26 and u32(raw, 4) == target and u32(raw, 8) == actor
        skill, value, flags = u16(raw, 2), struct.unpack_from('<i', raw, 12)[0], u32(raw, 16)
        assert skill in (parent, child) and value > 0 and not flags & (0x8 | 0x200)
        (parents if skill == parent else children).append({'Frame': frame, 'Value': value, 'Flags': flags})
    assert parents and children
    projectiles = [(f, raw) for f, raw in frames if f['Opcode'] == 47988 and u16(raw, 6) == child]
    # This strict finite family currently audits one target/one real projectile.
    # Multi-target evidence requires its own complete per-cast recipient audit.
    assert len(projectiles) == 1
    born, raw_born = projectiles[0]
    assert len(raw_born) == 45 and u32(raw_born, 8) == actor
    assert u32(raw_born, 40) == 0xffffffff and raw_born[44] == 0
    assert all(u32(raw_born, off) == 0 for off in (20, 24, 36))
    start = struct.unpack_from('<ff', raw_born, 12)
    end = struct.unpack_from('<ff', raw_born, 28)
    assert all(math.isfinite(n) for n in start + end)
    assert abs(math.dist(start, end) - distance) < .001
    child_cast = u32(raw_born, 2)
    assert child_cast and child_cast != parent_cast and born['At'] >= parents[-1]['Frame']['At']
    assert born['At'] <= children[0]['Frame']['At']
    launches, impacts = [], []
    for line in lines:
        launch = re.fullmatch(r'\[([^]]+)\] local linked impact projectile launched: skill=(\d+), parentCast=(\d+), cast=(\d+), target=0x([0-9A-Fa-f]+), speed=([\d.]+), range=([\d.]+), width=([\d.]+), candidate=committed-parent-effect-hit', line)
        if launch and int(launch[2]) == child and stamp(request['Utc']) <= stamp(launch[1]) <= stamp(observation['EndedUtc']):
            assert int(launch[3]) == parent_cast and int(launch[4]) == child_cast and int(launch[5], 16) == target
            assert tuple(float(launch[i]) for i in (6, 7, 8)) == (speed, distance, width)
            launches.append({'Utc': launch[1], 'Line': line})
        impact = re.fullmatch(r'\[([^]]+)\] local linked projectile impacts: skill=(\d+), cast=(\d+), victims=(\d+), distance=([\d.]+)', line)
        if impact and int(impact[2]) == child and stamp(request['Utc']) <= stamp(impact[1]) <= stamp(observation['EndedUtc']):
            assert int(impact[3]) == child_cast and int(impact[4]) == len(children) == 1
            assert 0 <= float(impact[5]) <= distance
            impacts.append({'Utc': impact[1], 'Line': line})
    assert len(launches) == len(impacts) == 1
    assert stamp(launches[0]['Utc']) <= stamp(impacts[0]['Utc']) <= stamp(observation['EndedUtc'])
    assert observation['EndedAt'] >= born['At'] + (distance / speed + 1.5) * frequency
    assert observation['EndedAt'] >= children[-1]['Frame']['At'] + 1.5 * frequency
    hp = [(f, struct.unpack_from('<i', raw, 8)[0]) for f, raw in frames if f['Opcode'] == 53742 and len(raw) == 12 and u32(raw, 2) == target and u16(raw, 6) == 0]
    assert hp and sum(value for _, value in hp) == -sum(r['Value'] for r in parents + children)
    assert released['Confirmed'] and released['Retained'] and not released['Owner']['OwnerPresent'] and released['Owner']['LeaseUntilUtcMs'] == 0
    assert released['Owner']['OwnerEpoch'] == admission['After']['OwnerEpoch'] == admission['Before']['OwnerEpoch'] + 1
    assert not any(re.search(r'faulted|exception|degraded|unresolved|reject|refus|aborted|consumer-unavailable|unqualified', line, re.I) for line in lines)
    return {'ParentRequest': request, 'ParentRegistration': registration, 'ChildObservedNativeRank': child_rank,
            'ParentCast': parent_cast, 'ChildCast': child_cast, 'ParentAction': action, 'ChildProjectile': born,
            'ParentTiming': timing, 'ExactMapLaunch': launches[0], 'ExactMapImpact': impacts[0],
            'ExactChildResults': children, 'ChildPositiveCount': len(children), 'ChildPositiveSum': sum(r['Value'] for r in children),
            'SharedHpDelta': sum(value for _, value in hp), 'HpFrames': [f for f, _ in hp],
            'ObservationEndAt': observation['EndedAt'], 'FlightBoundMilliseconds': distance / speed * 1000,
            'ProjectileTailMilliseconds': (observation['EndedAt'] - born['At']) * 1000 / frequency,
            'LastResultTailMilliseconds': (observation['EndedAt'] - children[-1]['Frame']['At']) * 1000 / frequency,
            'Release': released, 'RawLinkMaximumTargetCenters': int(link[1]),
            'Boundary': 'One exact parent/target and single finite impact projectile. S8941 has no cast; association binds unique native child projectile to exact Map parent/child cast and committed impact. Current complete shape and graph qualifiers are independent static evidence. Local flight bound plus tail is observed; no explicit field-retired marker, target buff natural retirement, full geometry, official formula or GUI acceptance is claimed.'}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for name in ('run', 'input', 'parent-review', 'catalog', 'inventory', 'output'):
        parser.add_argument('--' + name, required=True, type=str if name == 'run' else Path)
    parser.add_argument('--parent', type=int, required=True)
    parser.add_argument('--child', type=int, required=True)
    parser.add_argument('--negative-checks', action='store_true')
    args = parser.parse_args()
    assert re.fullmatch(r'[A-Za-z0-9-]+', args.run) and not args.output.exists()
    base = ROOT / 'work/logs/20261020' / ('skill-release-' + args.run)
    wrapper, setup, catalog, review = read(base / 'wrapper-batch.json'), read(base / 'setup.json'), read(args.catalog), read(args.parent_review)
    actor = setup['Members'][0]['Id']
    source, admission, released = (read(base / f'{kind}-{actor}.json') for kind in ('sources', 'admission', 'release'))
    data = read(args.input)
    data = data.get('NativeInput', data)
    whole, inventory = read(base / 'frames.json'), read(args.inventory)
    assert catalog['ParentReviewSha256'].lower() == sha(args.parent_review)
    for name in ('GameSha256', 'PackageIndexSha256'):
        assert inventory[name] == setup[name]
    contexts = [c for c in inventory.get('LinkedContexts', []) if c['OwnerClassMask'] == source['Profile']['ClassMask'] and c['Branch'] == wrapper['Branch'] and c['ChildSkillId'] == args.child]
    assert len(contexts) == 1, 'The legal branch child must be explicitly included in the current inventory'
    originals = [path for path in base.iterdir() if path.is_file()] + [args.parent_review, args.catalog, args.input, args.inventory]
    hashes = {path.resolve().relative_to(ROOT).as_posix(): sha(path) for path in originals}
    logs = []
    for entry in wrapper['Appends']:
        path = base / entry['File']
        assert sha(path).upper() == entry['Sha256'].upper() and path.stat().st_size == entry['End'] - entry['Start']
        logs += path.read_text(encoding='utf-8-sig').splitlines()
    frequency = ctypes.c_longlong()
    assert ctypes.windll.kernel32.QueryPerformanceFrequency(ctypes.byref(frequency))
    frequency = frequency.value
    def check(d, c, lines):
        return audit(d, whole, c, review, wrapper, setup, source, admission, released, lines, args.parent, args.child, frequency)
    result = check(data, catalog, logs)
    negatives = []
    if args.negative_checks:
        def negative(label, mutate):
            d, c, lines = copy.deepcopy(data), copy.deepcopy(catalog), list(logs)
            mutate(d, c, lines)
            try:
                check(d, c, lines)
            except (AssertionError, ValueError, StopIteration, struct.error):
                negatives.append(label)
                return
            raise AssertionError('Negative variant accepted: ' + label)
        def alter_frame(d, opcode, offset, value, width=4):
            f = next(f for f in d['Frames'] if f['Opcode'] == opcode and (opcode != 8941 or u16(bytes.fromhex(f['Hex']), 2) == args.child))
            raw = bytearray.fromhex(f['Hex'])
            struct.pack_into('<I' if width == 4 else '<H', raw, offset, value)
            f['Hex'] = raw.hex()
        negative('missing-complete-shape-qualification', lambda d,c,l: c.update(CurrentPublicImpactQualified=False))
        negative('missing-complete-child-graph', lambda d,c,l: c.update(CompleteChildGraphsQualified=False))
        negative('wrong-raw-parent-link', lambda d,c,l: c['Parent']['RawFields'].__setitem__(52, f'{args.child + 1}$3$0'))
        negative('wrong-child-result-source', lambda d,c,l: alter_frame(d, 8941, 8, actor + 1))
        negative('wrong-child-result-target', lambda d,c,l: alter_frame(d, 8941, 4, 1))
        negative('wrong-projectile-source', lambda d,c,l: alter_frame(d, 47988, 8, actor + 1))
        negative('wrong-projectile-cast', lambda d,c,l: alter_frame(d, 47988, 2, result['ChildCast'] + 1))
        negative('wrong-projectile-skill', lambda d,c,l: alter_frame(d, 47988, 6, args.child + 1, 2))
        negative('missing-launch', lambda d,c,l: l.__setitem__(slice(None), [s for s in l if 'local linked impact projectile launched:' not in s]))
        negative('missing-impact', lambda d,c,l: l.__setitem__(slice(None), [s for s in l if 'local linked projectile impacts:' not in s]))
        negative('direct-child-input', lambda d,c,l: d['Inputs'].append({'Phase':'negative/direct-child-input','Hex':struct.pack('<HHIH',59811,args.child,1,0).hex(),'At':0,'Utc':result['ParentRequest']['Utc']}))
        negative('short-full-window', lambda d,c,l: d['ReleaseObservation'].update(EndedAt=result['ChildProjectile']['At'] + int((c['Child']['MaximumRange']/c['Pattern']['Speed']+1.5)*frequency)-1))
        def slow_projectile(d, c, lines):
            c['Pattern']['Speed'] = 1
            c['Child']['RawFields'][16] = '1'
            for i, line in enumerate(lines):
                if 'local linked impact projectile launched:' in line:
                    lines[i] = re.sub(r', speed=[\d.]+, range=', ', speed=1, range=', line)
        negative('short-full-flight-bound-independent-of-parent-window', slow_projectile)
        def late_child_result(d, c, lines):
            frame = next(f for f in d['Frames'] if f['Opcode'] == 8941 and u16(bytes.fromhex(f['Hex']), 2) == args.child)
            frame['At'] = d['ReleaseObservation']['EndedAt'] - int(1.5 * frequency) + 1
        negative('short-last-result-tail-independent-of-parent-window', late_child_result)
        negative('broken-HP-closure', lambda d,c,l: alter_frame(d, 53742, 8, 0))
    assert all(sha(ROOT / p) == h for p, h in hashes.items())
    parent, child = catalog['Parent'], catalog['Child']
    evidence = list(hashes) + [Path(__file__).relative_to(ROOT).as_posix(), args.output.resolve().relative_to(ROOT).as_posix()]
    facts = {name: True for name in ('LegalSource','Accepted','ActionOrQualifiedActionlessEffect','FullObservation','NoUnexpectedFailureOrCancellation','ActualConfirmedRelease','ParentPositiveNativeRegistration','CurrentTriggerGraphQualified','SourceActiveAtInvocation','ExactTriggeredSkillResult','NoDirectChildRequest')}
    facts['PositiveNativeRegistration'] = False
    record = {'ClassMask':source['Profile']['ClassMask'],'Branch':wrapper['Branch'],'SkillId':args.child,'Status':'已通过','Counted':True,'Batch':'skill-release-'+args.run,'VerifiedAt':'2026-10-20','InputKind':'source-triggered-skill',
              'EffectStatus':f"真实父{args.parent}触发有限投射，本体{result['ChildPositiveCount']}次正结果/合计{result['ChildPositiveSum']}；完整飞行及末结果尾窗通过，Buff寿命/几何/公式另验",
              'Issue':'自动关联子技按真实父来源独审，无伪造子登记或直接子输入；不由父通过推定子通过。',
              'TriggerSource':{'ParentSkillId':args.parent,'ChildSkillId':args.child,'ParentRootEffectIds':parent['EffectIds'],'ChildRootEffectIds':child['EffectIds'],'SourceKind':'current-explicit-linked-impact-projectile','RawLink':parent['RawFields'][52]},'Facts':facts,'Evidence':evidence}
    with args.output.open('x', encoding='utf-8') as stream:
        json.dump({'Audit':result,'OriginalHashes':hashes,'NegativeInMemoryVariantsRejected':negatives,'Records':[record]},stream,ensure_ascii=False,indent=2)
        stream.write('\n')
    print(json.dumps({'Review':args.output.as_posix(),'Child':args.child,'Count':result['ChildPositiveCount'],'Value':result['ChildPositiveSum'],'NegativeChecks':len(negatives)},ensure_ascii=False))


if __name__ == '__main__':
    main()
