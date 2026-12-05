"""Read-only strict review of one real explicit linked orbit and its natural end.

Requires a standard remaining-input parent, its independent ordinary review,
current public Catalog, actual source/retired diagnostics and native HP closure.
Missing actual lifecycle/result evidence emits Records=[]; no native is run.
"""
import argparse
from collections import Counter, defaultdict
import copy
import ctypes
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
from review_linked_self_command_skill_release import frame_pairs, inspect_input, native_input
from skill_release_tiers import linked_qualification


class Unproven(Exception):
    pass


def require(value, message):
    if not value:
        raise AssertionError(message)


def workspace(path):
    result = Path(path).resolve()
    require(result.is_relative_to(ROOT), 'Evidence must stay inside workspace')
    return result


def near(a, b, tolerance=.000002):
    return math.isfinite(float(a)) and math.isfinite(float(b)) and abs(float(a)-float(b)) <= tolerance


def token(value):
    result = uuid.UUID(value)
    require(result.int != 0, 'An empty incarnation is not actual identity')
    return result.hex


NUMBER = r'-?[0-9]+(?:\.[0-9]+)?'
SOURCE = re.compile(r'\[([^]]+)\] local linked orbit source: skill=(\d+), cast=(\d+), parentSkill=(\d+), parentCast=(\d+), owner=0x([0-9A-Fa-f]{8})/([0-9A-Fa-f]{32}), born=('+NUMBER+r'), expires=('+NUMBER+r'), qpc=(\d+), frequency=(\d+)')
RETIRED = re.compile(r'\[([^]]+)\] local linked orbit retired: skill=(\d+), cast=(\d+), owner=0x([0-9A-Fa-f]{8})/([0-9A-Fa-f]{32}), born=('+NUMBER+r'), expires=('+NUMBER+r'), at=('+NUMBER+r'), reason=([a-z-]+), qpc=(\d+), frequency=(\d+)')
LAUNCH = re.compile(r'\[([^]]+)\] local linked orbit launched: skill=(\d+), cast=(\d+), orbs=(\d+), turns=(\d+), period=('+NUMBER+r'), lifetime=('+NUMBER+r'), center=\(('+NUMBER+r'),('+NUMBER+r')\), candidate=continuous-orbit-v1')
CUT = re.compile(r'\[([^]]+)\] local linked orbit cut committed: skill=(\d+), cast=(\d+), orb=(\d+), lap=(\d+), target=0x([0-9A-Fa-f]{8})/([0-9A-Fa-f]{32}), contact=('+NUMBER+r')')
EMITTER = re.compile(r'\[([^]]+)\] fixed effect emitter born: actor=0x([0-9A-Fa-f]{8}), incarnation=([0-9A-Fa-f]{32}), template=(\d+), level=(\d+), owner=0x([0-9A-Fa-f]{8})/([0-9A-Fa-f]{32}), source=(\d+), instance=([0-9A-Fa-f]{32}), until=('+NUMBER+r')')


def parsed(lines, pattern):
    return [(match, line) for line in lines if (match := pattern.fullmatch(line))]


def qualify_catalog(bundle, parent, child):
    c, source, wrapper, setup = (bundle[k] for k in ('Catalog','Source','Wrapper','Setup'))
    require(c.get('StaticOnly') is False and c.get('CurrentPublicOrbitQualified') is True
            and c.get('CompleteParentGraphsQualified') is True and c.get('CompleteChildGraphsQualified') is True,
            'No actual current public orbit/complete parent+child graph qualification')
    require(c['CoreSha256'].lower() == wrapper['Core'].lower() and c['OriginalCoreVerifiedBeforeAfter'] is True
            and c['OriginalExecutedCoreSha256'].lower() == wrapper['Core'].lower(), 'Actual native and Catalog Core differ')
    require(all(c[k] == setup[k] for k in ('GameSha256','PackageIndexSha256')), 'Current resource identity differs')
    p, ch = c['Parent'], c['Child']
    require(p['Skill'] == parent and ch['Skill'] == child and parent != child, 'Separate parent/child differ')
    actual = [x for x in source['Skills'] if x['SkillId'] == parent]
    require(len(actual) == 1 and p['RawFields'] == actual[0]['Source']['RawFields'], 'Exact current parent source differs')
    sources = {x['Name']:x for x in c['SourceInfo']}
    for spell in (p,ch):
        f = spell['RawFields']
        require(len(f) == 87 and f[0] == str(spell['Skill']) and spell['Kind'] == int(f[28])
                and int(spell['Flags']) == int(f[30]), 'Complete current 87-column spell differs')
        require(spell['EffectIds'] == [int(x) for x in f[62].split(';') if x], 'Effect IDs were substituted with skill IDs')
        require(spell['SpellSha256'] == sources['C_Spell.ini']['Sha256'] == actual[0]['Source']['SourceSha256']
                and spell['FormulaSha256'] == sources['C_SpellFormula.ini']['Sha256'], 'Spell/formula source identity differs')
    match = re.fullmatch(r'([0-9]+)\$([0-9]+)\$0',p['RawFields'][52])
    require(match and int(match[1]) == child and 0 < int(match[2]) <= 65535, 'Exact current raw link differs')
    require(bundle['Parent']['Plan']['LinkedRaw'] == p['RawFields'][52]
            and child in bundle['Parent']['Plan']['LinkedChildren'], 'Real parent plan lacks this explicit child')
    require(ch['Kind'] == 2 and ch['TargetMode'] == 4 and ch['AreaShapeMode'] == 11 and ch['AnimationSelector'] == 0
            and ch['Damage']['Attribute'] in range(7) and ch['AdditionalRootEffects'] is None and ch['RawFields'][52] == '',
            'This reviewer only handles the complete explicit damage-orbit family')
    nodes = {x['Effect']:x for x in c['Effects']}
    require(len(nodes) == len(c['Effects']) and p['EffectIds'] and ch['EffectIds'], 'Duplicate or absent full root graph')
    seen, visiting = set(), set()
    def visit(effect):
        require(effect in nodes and effect not in visiting, 'Missing/cyclic current graph')
        if effect in seen: return
        visiting.add(effect); node = nodes[effect]
        require(node['Gaps'] == [] and len(node['RawFields']) == 63 and node['RawFields'][0] == str(effect)
                and node['SourceSha256'] == sources['C_Enchant.ini']['Sha256'], 'Incomplete current 63-column graph node')
        for value in node['ChildEffects']: visit(value)
        visiting.remove(effect); seen.add(effect)
    for root in p['EffectIds']+ch['EffectIds']: visit(root)
    require(seen == set(nodes), 'Catalog graph contains an unrelated/unreachable source')
    orbit = c['Orbit']; raw = ch['RawFields']
    require(orbit['Layers'] == int(raw[41]) and orbit['SamplesPerLayer'] == int(raw[49])
            and orbit['Turns'] == int(raw[50]) and orbit['OrbCount'] == orbit['Layers']*orbit['SamplesPerLayer']
            and raw[47] in ('','0') and raw[51] == '', 'Current orbit controls differ')
    require(near(orbit['OrbRadius'],float(ch['AreaShapeExtent'])/2)
            and near(orbit['FirstRadius'],float(ch['AreaShapeExtent'])/2+float(raw[48] or 0))
            and near(orbit['RadiusPitch'],float(ch['AreaShapeExtent'])+float(raw[46] or 0))
            and near(orbit['VisualSpeed'],float(raw[16])) and near(orbit['MaximumRange'],ch['MaximumRange'])
            and 0 < orbit['LifetimeSeconds'] <= 3276.7 and near(orbit['PeriodSeconds'],orbit['LifetimeSeconds']/orbit['Turns']),
            'Public orbit layout/lifetime pattern differs')
    require(0 < orbit['OrbCount'] <= 128 and 0 < orbit['Turns'] <= 64 and orbit['OrbCount']*orbit['Turns'] <= 4096
            and all(orbit[k] > 0 for k in ('FirstRadius','RadiusPitch','OrbRadius','VisualSpeed','MaximumRange')),
            'Orbit pattern is outside the public bounded domain')
    timing = bundle['Parent']['ReleaseObservation']['Context']['Timing']
    require(p['FormulaKey'] == ch['FormulaKey'] == timing['Registered'] and c['ParentTiming'] == timing
            and c['ParentMotion']['SourceSha256'] == timing['MotionSha256'], 'Actual inherited parent formula/Motion differs')
    return orbit


def audit_execution(bundle, parent, child, frequency):
    wrapper, setup, source, admission, release = (bundle[k] for k in ('Wrapper','Setup','Source','Admission','Release'))
    require(wrapper['ExitCode'] == 0 and setup['Persistent'] and setup['Retained'] and len(setup['Members']) == 1,
            'Need one completed retained native identity')
    actor = setup['Members'][0]['Id']
    require(wrapper['Branch'] == setup['Branch'] == source['Profile']['WeaponExpert']['SelectedBranch'], 'Actual selected branch differs')
    require(release['Confirmed'] and release['Retained'] and release['Owner']['OwnerPresent'] is False
            and release['Owner']['LeaseUntilUtcMs'] == 0 and admission['Before']['OwnerPresent'] is False
            and admission['Before']['LeaseUntilUtcMs'] == 0 and admission['After']['OwnerPresent'] is True
            and release['Owner']['OwnerEpoch'] == admission['After']['OwnerEpoch'] == admission['Before']['OwnerEpoch']+1
            and release['Owner']['AssetVersion'] >= admission['After']['AssetVersion'], 'Exact normal Confirmed release differs')
    review = bundle['ParentReview']; require(review['Audit']['Release'] == release, 'Parent review release differs')
    records = review['Records']
    require(len(records) == 1 and (records[0]['ClassMask'],records[0]['Branch'],records[0]['SkillId'])
            == (source['Profile']['ClassMask'],wrapper['Branch'],parent) and records[0]['Status'] == '已通过'
            and all(records[0]['Facts'].get(k) is True for k in ('LegalSource','PositiveNativeRegistration','Accepted','FullObservation','ActualConfirmedRelease')),
            'Separate exact positive parent review is absent')
    for item in bundle['AllInputs']:
        raw = bytes.fromhex(item['Hex'])
        require(not (len(raw) >= 4 and u16(raw,0) in (41097,59811) and u16(raw,2) == child), 'Direct child input is not linked proof')
    lines, whole, data = (bundle[k] for k in ('Lines','Whole','Parent'))
    require(not any(re.search(r'faulted|exception|degraded|unresolved|reject|refus|aborted|consumer-unavailable|unqualified|linked target skipped',x,re.I) for x in lines),
            'Actual runtime fault/refusal remains')
    require(whole and all(x['Character'] == actor and u16(bytes.fromhex(x['Hex']),0) == x['Id'] for x in whole), 'Whole native identity differs')
    trigger = inspect_input(data,whole,source,actor,parent,frequency,lines,review)
    pairs = frame_pairs(data,whole,actor); orbit = qualify_catalog(bundle,parent,child)
    start,end = trigger['Request']['At'],trigger['ActualEndAt']; began,ended = stamp(trigger['Request']['Utc']),stamp(data['ReleaseObservation']['EndedUtc'])
    in_window = lambda m: began <= stamp(m[1]) <= ended
    sources = [(m,line) for m,line in parsed(lines,SOURCE) if int(m[2]) == child and int(m[4]) == parent and int(m[5]) == trigger['Cast'] and in_window(m)]
    if not sources: raise Unproven('No exact actual orbit source diagnostic for this new parent cast')
    require(len(sources) == 1, 'This strict one-center observation has multiple parent-bound orbit sources')
    sm,source_line = sources[0]; cast=int(sm[3]); owner_inc=token(sm[7]); born=float(sm[8]); expires=float(sm[9]); source_qpc=int(sm[10])
    require(int(sm[6],16) == actor and cast > 0 and cast != trigger['Cast'] and int(sm[11]) == frequency
            and trigger['Action']['At'] <= source_qpc <= end and near(expires-born,orbit['LifetimeSeconds']), 'Exact parent/source/cast/clock/lifetime differs')
    matching = [(m,line) for m,line in parsed(lines,RETIRED) if int(m[2]) == child and int(m[3]) == cast]
    if not matching: raise Unproven('Orbit has no actual retired terminal; emitter retirement cannot substitute')
    require(len(matching) == 1, 'Duplicate orbit retirement')
    rm,retired_line=matching[0]; retired_qpc=int(rm[10]); retire_at=float(rm[8])
    require(int(rm[4],16) == actor and token(rm[5]) == owner_inc and near(rm[6],born) and near(rm[7],expires)
            and rm[9] == 'expired' and int(rm[11]) == frequency and source_qpc <= retired_qpc <= end
            and 0 <= retire_at-expires < orbit['PeriodSeconds'] and end-retired_qpc >= frequency*1500//1000,
            'Orbit did not naturally expire with the exact living source and complete post-retirement tail')
    launches=[(m,line) for m,line in parsed(lines,LAUNCH) if int(m[2]) == child and int(m[3]) == cast]
    require(len(launches) == 1,'Missing/duplicate exact orbit launch')
    lm,launch_line=launches[0]; center=(float(lm[8]),float(lm[9]))
    require(int(lm[4]) == orbit['OrbCount'] and int(lm[5]) == orbit['Turns']
            and near(lm[6],orbit['PeriodSeconds'],.00051) and near(lm[7],orbit['LifetimeSeconds'],.00051)
            and all(math.isfinite(v) for v in center) and began <= stamp(lm[1]) <= stamp(sm[1]) <= stamp(rm[1]) <= ended,
            'Original launch mapping/center or source/retirement ordering differs')
    all_sources=[m for m,line in parsed(lines,SOURCE) if int(m[2]) == child and in_window(m)]
    require(len(all_sources) == 1,'Another same-child parent source obscures castless S8941 attribution')
    native=[(f,raw) for f,raw in pairs if f['Opcode'] == 47988 and len(raw)>=8 and u16(raw,6) == child]
    if not native: raise Unproven('No actual native orbit projectile; a Map launch is not a delivered raw frame')
    require(len(native) == 1,'Need one exact native orbit projectile')
    projectile,raw=native[0]
    require(len(raw) == 45 and u32(raw,2) == cast and u32(raw,8) == actor
            and trigger['Action']['At'] <= projectile['At'] < retired_qpc and u32(raw,40) == 0xffffffff and raw[44] == 0,
            'Actual native child cast/source/window/layout differs')
    position=struct.unpack_from('<ff',raw,12); endpoint=struct.unpack_from('<ff',raw,28)
    require(all(math.isfinite(x) for x in position+endpoint) and all(near(a,b,.001) for a,b in zip(position,center))
            and near(math.dist(position,endpoint),orbit['MaximumRange'],.002), 'Actual native orbit center/endpoint differs')
    cuts=[];seen_contacts=set();target_tokens={}
    for m,line in parsed(lines,CUT):
        if int(m[2]) != child or not in_window(m): continue
        require(int(m[3]) == cast,'Another child cast obscures exact committed result attribution')
        orb,lap,target,inc,contact=int(m[4]),int(m[5]),int(m[6],16),token(m[7]),float(m[8])
        ident=(orb,lap,target,inc)
        require(ident not in seen_contacts and 0 <= orb < orbit['OrbCount'] and 0 <= lap < orbit['Turns']
                and lap*orbit['PeriodSeconds']-.000002 <= contact <= (lap+1)*orbit['PeriodSeconds']+.000002
                and 0 <= contact < orbit['LifetimeSeconds'] and stamp(sm[1]) <= stamp(m[1]) <= stamp(rm[1]),
                'Duplicate/out-of-range orb/lap/contact or non-live cut')
        require(target_tokens.setdefault(target,inc) == inc,'Target actor changed incarnation')
        seen_contacts.add(ident);cuts.append({'Orb':orb,'Lap':lap,'Target':target,'TargetIncarnation':inc,'ContactSeconds':contact,'Utc':m[1],'Line':line})
    if not cuts: raise Unproven('No exact orbit committed contact for this parent source')
    child_results=[(f,raw) for f,raw in pairs if f['Opcode'] == 8941 and len(raw)>=4 and u16(raw,2) == child]
    if not child_results: raise Unproven('No actual native child result; committed Map contacts alone are insufficient')
    require(len(child_results) == len(cuts),'Child results are not bijective with committed orbit cuts')
    positives=[]
    for cut,(f,raw) in zip(cuts,child_results):
        # Map retirement and client delivery are different observations. The
        # exact committed contact is before retirement; a queued publication
        # may arrive in the bounded observed tail, never after its full End.
        require(len(raw) == 26 and u32(raw,4) == cut['Target'] and u32(raw,8) == actor
                and projectile['At'] <= f['At'] <= min(end,retired_qpc+int(orbit['PeriodSeconds']*frequency))
                and end-f['At'] >= frequency*1500//1000,'Native child target/source or complete delivery tail differs')
        value,flags=struct.unpack_from('<iI',raw,12)
        require((flags == 8 and value == 0) or (value > 0 and flags&1 and not flags&(8|512)), 'Native child Miss/Hit/Critical outcome differs')
        cut.update(NativeResult=f,Damage=value,Flags=flags)
        if value > 0: positives.append(cut)
    if not positives: raise Unproven('Orbit contacts have no actual positive child result')
    before_geo,after_geo=data['HostileGeometryBeforeInput'],data['HostileGeometryAfterObservation']
    before={t['Actor']:t for t in before_geo['Targets']};after={t['Actor']:t for t in after_geo['Targets']}
    require(before_geo['Owner'] == after_geo['Owner'] == actor and before_geo['At'] <= start and after_geo['At'] >= end
            and before.keys() == after.keys() and set(target_tokens) <= set(before),'Actual target HP/geometry endpoints absent')
    emitters={}
    for m,line in parsed(lines,EMITTER):
        if int(m[6],16) == actor and token(m[7]) == owner_inc and in_window(m):
            require(int(m[8]) in bundle['Catalog']['Parent']['EffectIds'],'Unrelated fixed-emitter source')
            emitters[int(m[2],16)]={'Actor':int(m[2],16),'Incarnation':token(m[3]),'SourceEffect':int(m[8]),'SourceInstance':token(m[9]),'Line':line}
    direct,child_sum,hp,effect=defaultdict(int),defaultdict(int),defaultdict(int),defaultdict(int);effect_frames=[]
    for f,raw in pairs:
        if f['Opcode'] == 8941 and len(raw) == 26 and u32(raw,4) in before:
            require(u32(raw,8) == actor and u16(raw,2) in (parent,child),'Another direct source/spell obscures orbit HP attribution')
            value,flags=struct.unpack_from('<iI',raw,12)
            require((flags == 8 and value == 0) or (value > 0 and flags&1 and not flags&(8|512)),'Unqualified direct damage channel')
            direct[u32(raw,4)] += value
            if u16(raw,2) == child: child_sum[u32(raw,4)] += value
        elif f['Opcode'] == 53742 and len(raw) == 12 and u16(raw,6) == 0 and u32(raw,2) in before:
            hp[u32(raw,2)] += struct.unpack_from('<i',raw,8)[0]
        elif f['Opcode'] == 45144 and len(raw)>=22 and u32(raw,6) in before and u16(raw,14) == 0:
            require(u32(raw,2) in {actor,*emitters} and len(raw) == 22+4*u16(raw,16),'Unbound effect/fixed-emitter HP source')
            value=sum(struct.unpack_from('<i',raw,18+4*i)[0] for i in range(u16(raw,16)))
            effect[u32(raw,6)] += value;effect_frames.append({'Source':u32(raw,2),'Target':u32(raw,6),'Delta':value,'Frame':f})
    for target in before:
        require(before[target]['Hp'] >= after[target]['Hp'] > 0 and hp[target] == -direct[target]
                and after[target]['Hp']-before[target]['Hp'] == hp[target]+effect[target], 'Independent direct/effect/actual endpoint HP does not close')
    def related(op,raw):
        return op == 47988 and len(raw)>=8 and u16(raw,6) == child or op == 8941 and len(raw)>=4 and u16(raw,2) == child
    native_whole=Counter((f['Id'],f['Hex'].upper()) for f in whole if began <= stamp(f['Utc']) <= ended and related(f['Id'],bytes.fromhex(f['Hex'])))
    native_focused=Counter((f['Opcode'],f['Hex'].upper()) for f,raw in pairs if related(f['Opcode'],raw))
    require(native_whole == native_focused,'Whole/focused child stream is not bidirectional')
    return {'Parent':trigger,'ChildCast':cast,'SourceIncarnation':owner_inc,'ExactSourceLine':source_line,'ExactLaunchLine':launch_line,'ExactRetiredLine':retired_line,
        'OrbitNativeProjectile':projectile,'CommittedCuts':cuts,'ChildPositiveCount':len(positives),'ChildPositiveSum':sum(c['Damage'] for c in positives),
        'ParentAndChildDirectDamageByTarget':dict(direct),'ChildDamageByTarget':dict(child_sum),'NativeDirectHpDeltaByTarget':dict(hp),'SeparateEffectHpDeltaByTarget':dict(effect),
        'SeparateEffectHpFrames':effect_frames,'SeparateFixedEmitterSources':list(emitters.values()),'ActualHpBefore':{k:v['Hp'] for k,v in before.items()},'ActualHpAfter':{k:v['Hp'] for k,v in after.items()},
        'OrbitLifetimeSeconds':orbit['LifetimeSeconds'],'NaturalRetiredAt':retired_qpc,'PostRetirementMilliseconds':(end-retired_qpc)*1000/frequency,
        'ChildObservedNativeRank':native_rank(whole,child,trigger['Request']['Utc'])[0],'WholeChildStreamBijection':True,'Release':release,
        'Boundary':'One exact parent/child cast and complete natural orbit lifetime. Native castless child results bind the unique source and each real committed orb/lap/target-incarnation contact. Fixed-emitter/effect HP remains separate, never counted as orbit results. No direct child request, invented rank, full Buff/formula/geometry/GUI claim.'}


def freeze_tools(paths):
    sources={workspace(p):workspace(p).read_bytes() for p in paths}
    tag='\n'.join(p.relative_to(ROOT).as_posix()+':'+hashlib.sha256(v).hexdigest() for p,v in sorted(sources.items()))
    folder=ROOT/'work/tmp/linked-orbit-review-tools'/hashlib.sha256(tag.encode()).hexdigest();folder.mkdir(parents=True,exist_ok=True)
    require(len({p.name for p in sources}) == len(sources),'Frozen dependency names collide')
    mapping={};rows=[]
    for p,data in sorted(sources.items()):
        target=folder/p.name
        if target.exists():require(target.read_bytes() == data,'Frozen dependency changed')
        else:
            with target.open('xb') as stream:stream.write(data)
        mapping[p]=target;rows.append({'OriginalSource':p.relative_to(ROOT).as_posix(),'FrozenSource':target.relative_to(ROOT).as_posix(),'Sha256':hashlib.sha256(data).hexdigest()})
    manifest=folder/'manifest.json';metadata={'Scope':'Exact executed readonly orbit reviewer/exporter/dependencies and diagnostic source version; mutable originals are metadata only','Sources':rows}
    if manifest.exists():require(read(manifest) == metadata,'Frozen manifest differs')
    else:
        with manifest.open('x',encoding='utf-8') as stream:json.dump(metadata,stream,ensure_ascii=False,indent=2);stream.write('\n')
    return mapping,manifest,metadata


def negative_checks(bundle,parent,child,frequency):
    rejected=[]
    def check(name,mutate):
        clone=copy.deepcopy(bundle);mutate(clone)
        try:audit_execution(clone,parent,child,frequency)
        except (AssertionError,Unproven,KeyError,ValueError,TypeError,struct.error,StopIteration):rejected.append(name);return
        raise AssertionError('Negative variant accepted: '+name)
    check('missing-current-public-orbit',lambda b:b['Catalog'].update(CurrentPublicOrbitQualified=False))
    check('static-probe-is-not-native',lambda b:b['Catalog'].update(StaticOnly=True))
    check('missing-complete-graph',lambda b:b['Catalog'].update(CompleteChildGraphsQualified=False))
    check('missing-complete-parent-graph',lambda b:b['Catalog'].update(CompleteParentGraphsQualified=False))
    check('wrong-raw-parent-link',lambda b:b['Catalog']['Parent']['RawFields'].__setitem__(52,f'{child+1}$1$0'))
    check('wrong-orbit-lifetime',lambda b:b['Catalog']['Orbit'].update(LifetimeSeconds=999))
    check('missing-actual-source',lambda b:b.update(Lines=[x for x in b['Lines'] if 'local linked orbit source:' not in x]))
    check('missing-orbit-retirement',lambda b:b.update(Lines=[x for x in b['Lines'] if 'local linked orbit retired:' not in x]))
    check('emitter-retirement-is-not-orbit',lambda b:b.update(Lines=[x.replace('local linked orbit retired:','fixed effect emitter retired:') for x in b['Lines']]))
    check('premature-source-retirement',lambda b:b.update(Lines=[x.replace('reason=expired,','reason=source-cache-changed,') for x in b['Lines']]))
    check('missing-committed-orbit-cut',lambda b:b.update(Lines=[x for x in b['Lines'] if 'local linked orbit cut committed:' not in x]))
    check('direct-child-request',lambda b:b['AllInputs'].append({'Hex':struct.pack('<HHIH',59811,child,1,0).hex()}))
    check('unconfirmed-release',lambda b:b['Release'].update(Confirmed=False))
    check('owner-still-present',lambda b:b['Release']['Owner'].update(OwnerPresent=True))
    return rejected


def main():
    parser=argparse.ArgumentParser(description=__doc__)
    for name in ('input','parent-review','catalog','inventory','output'):parser.add_argument('--'+name,type=Path,required=True)
    parser.add_argument('--run',required=True);parser.add_argument('--log-date',default='20261021')
    parser.add_argument('--parent',type=int,required=True);parser.add_argument('--child',type=int,required=True)
    parser.add_argument('--negative-checks',action='store_true');args=parser.parse_args()
    require(re.fullmatch(r'[A-Za-z0-9-]+',args.run) and re.fullmatch(r'\d{8}',args.log_date),'Invalid original run identity')
    base=workspace(ROOT/'work/logs'/args.log_date/('skill-release-'+args.run));output=workspace(args.output)
    require(output.is_relative_to(ROOT/'work/tmp') and not output.exists(),'Use a fresh immutable output under work/tmp')
    require(workspace(args.input).parent == base,'Parent input belongs to another run')
    wrapper,setup=read(base/'wrapper-batch.json'),read(base/'setup.json')
    require(wrapper['Run'] == args.run and len(setup['Members']) == 1,'Actual run identity differs')
    actor=setup['Members'][0]['Id'];bundle={'Wrapper':wrapper,'Setup':setup,'Parent':native_input(read(args.input)),
        'ParentReview':read(args.parent_review),'Catalog':read(args.catalog),'Whole':read(base/'frames.json')}
    for key,prefix in (('Source','sources'),('Admission','admission'),('Release','release')):bundle[key]=read(base/f'{prefix}-{actor}.json')
    docs=[];receipt_requests=[]
    def captured_requests(value,depth=0):
        require(depth <= 32,'Original JSON request nesting exceeds bounded review')
        if isinstance(value,dict):
            if isinstance(value.get('RequestHex'),str) and value['RequestHex']:
                receipt_requests.append({'Hex':value['RequestHex'],'Phase':'whole-batch-original-request-receipt'})
            for item in value.values():captured_requests(item,depth+1)
        elif isinstance(value,list):
            for item in value:captured_requests(item,depth+1)
    for p in base.glob('*.json'):
        document=read(p)
        captured_requests(document)
        if isinstance(document,dict):
            document=document.get('NativeInput',document)
            if isinstance(document,dict) and isinstance(document.get('Inputs'),list):
                require(all(isinstance(x,dict) and isinstance(x.get('Hex'),str) for x in document['Inputs']),
                        'Unrecognized captured input list cannot be skipped')
                docs.append(document)
    bundle['AllInputs']=[x for d in docs for x in d['Inputs']]+receipt_requests
    inventory=read(args.inventory);context=linked_qualification(inventory,bundle['Source'],args.parent,args.child,ROOT)
    # Tier source exports retain their raw candidate label. The acceptance
    # projection normalizes that family to current-explicit-linked-orbit;
    # neither static label is an actual child verdict.
    require(any(r['FamilyCandidate'] == 'linked-orbit-candidate' and r['ParentRootEffectIds'] == bundle['Catalog']['Parent']['EffectIds']
            and r['ChildRootEffectIds'] == bundle['Catalog']['Child']['EffectIds'] and r['RawLink'] == bundle['Catalog']['Parent']['RawFields'][52]
            and r['Control'] == 0 for r in context['Routes']),'Actual-tier current orbit source route differs')
    helper=ROOT/'scripts/dev/export_linked_orbit_acceptance_catalog.ps1';catalog=bundle['Catalog']
    require(catalog['ParentReviewSha256'].lower() == sha(args.parent_review) and catalog['HelperSha256'].lower() == sha(helper),'Catalog exporter/parent review changed')
    core=workspace(catalog['CorePath']);require(sha(core) == wrapper['Core'].lower() and core.name == 'Impact.Gameplay.Core.dll'
        and core.parent.name == wrapper['Core'].lower() and core.parent.parent == ROOT/'work/tmp/linked-orbit-catalog-core','Frozen original Catalog Core differs')
    executed=workspace(catalog['OriginalExecutedCorePath']);require(executed != core and sha(executed) == wrapper['Core'].lower(),'Actual executing Core differs')
    originals=[p for p in base.iterdir() if p.is_file()]+[workspace(p) for p in (args.parent_review,args.catalog,args.inventory)]+[core]
    originals += [workspace(ROOT/p) for p in bundle['ParentReview']['Records'][0]['Evidence']]
    for section in ('TierContextSource','LinkedContextSource'):
        for field in ('InputInventory','CatalogEvidence','CatalogProof'):
            if field in inventory.get(section,{}):originals.append(workspace(ROOT/inventory[section][field]))
    for k,h in (('BuildProof','BuildProofSha256'),('SourceManifest','SourceManifestSha256')):
        p=workspace(ROOT/wrapper[k]);require(sha(p) == wrapper[h].lower(),'Original build/source manifest changed');originals.append(p)
    build=read(ROOT/wrapper['BuildProof'])
    require(build['BuildExitCode'] == 0 and build['Core'].lower() == wrapper['Core'].lower() and build['Dll'].lower() == wrapper['Harness'].lower()
            and build['SourcesFrozen'] is True and build['ProductArtifactsFrozen'] is True,'Original frozen harness/product proof differs')
    diagnostic=ROOT/'src/server/Shared/Impact.Gameplay.Core/Domain/SharedScenePlayerOrbitSkills.cs'
    product_proof=workspace(ROOT/build['ProductBuildProof'])
    require(sha(product_proof) == build['ProductBuildProofSha256'].lower(),'Original product build proof changed')
    product=read(product_proof);product_sources=workspace(ROOT/product['SourceManifest'])
    require(product.get('CompilerExitCode',product.get('BuildExitCode',product.get('ExitCode'))) == 0
            and product['SourcesFrozen'] is True and product['Core'].lower() == wrapper['Core'].lower()
            and sha(product_sources) == product['SourceManifestSha256'].lower(),'Actual product source/Core proof differs')
    source_rows=read(product_sources)
    require(isinstance(source_rows,list),'Product source manifest must be an explicit original source array')
    diagnostic_rows=[r for r in source_rows if Path(r['Path']).as_posix() == diagnostic.relative_to(ROOT).as_posix()]
    require(len(diagnostic_rows) == 1 and diagnostic_rows[0].get('Hash',diagnostic_rows[0].get('Sha256','')).lower() == sha(diagnostic),
            'Actual executing diagnostic source version differs from its exact frozen build source')
    originals += [product_proof,product_sources]
    tools=[Path(__file__),helper,diagnostic,ROOT/'scripts/dev/review_dedicated_skill_release.py',ROOT/'scripts/dev/review_native_skill_release.py',
        ROOT/'scripts/dev/review_linked_self_command_skill_release.py',ROOT/'scripts/dev/skill_release_tiers.py',ROOT/'scripts/dev/skill_release_acceptance.py']
    tools += [p for p in originals if not p.is_relative_to(ROOT/'work')]
    mapping,manifest,metadata=freeze_tools(list(dict.fromkeys(tools)));executing={p:sha(p) for p in mapping}
    originals=[mapping.get(p,p) for p in originals]+list(mapping.values())+[manifest]
    hashes={p.relative_to(ROOT).as_posix():sha(p) for p in dict.fromkeys(originals)};bundle['Lines']=[]
    for item in wrapper['Appends']:
        p=workspace(base/item['File']);require(p.parent == base and sha(p) == item['Sha256'].lower() and p.stat().st_size == item['End']-item['Start'],'Original whole Map append differs')
        bundle['Lines']+=p.read_text(encoding='utf-8-sig').splitlines()
    frequency=ctypes.c_longlong();require(ctypes.windll.kernel32.QueryPerformanceFrequency(ctypes.byref(frequency)),'Actual QPC frequency unavailable')
    rejected=[]
    try:
        result=audit_execution(bundle,args.parent,args.child,frequency.value)
        if args.negative_checks:rejected=negative_checks(bundle,args.parent,args.child,frequency.value)
        status='proven'
    except Unproven as error:result={'Reason':str(error)};status='unproven'
    require(all(sha(ROOT/p) == h for p,h in hashes.items()) and all(sha(p) == h for p,h in executing.items()) and sha(executed) == wrapper['Core'].lower(),
            'Original/effective execution dependency changed during review')
    records=[]
    if status == 'proven':
        roots=catalog['Parent']['EffectIds'];require(len(roots) == 1,'Legacy public orbit record requires its exact single parent root')
        require(args.child in catalog['Child']['EffectIds'],'The retained legacy orbit contract cannot represent a different terminal effect ID')
        facts={k:True for k in ('LegalSource','Accepted','ActionOrQualifiedActionlessEffect','FullObservation','NoUnexpectedFailureOrCancellation','ActualConfirmedRelease',
            'ParentPositiveNativeRegistration','CurrentTriggerGraphQualified','SourceActiveAtInvocation','ExactTriggeredSkillResult','NoDirectChildRequest',
            'CompleteOrbitLifetime','NaturalExpiredRetirement','WholeChildStreamBijection')};facts['PositiveNativeRegistration']=False
        records=[{'ClassMask':bundle['Source']['Profile']['ClassMask'],'Branch':wrapper['Branch'],'SkillId':args.child,'Status':'已通过','Counted':True,
            'Batch':'skill-release-'+args.run,'VerifiedAt':f'{args.log_date[:4]}-{args.log_date[4:6]}-{args.log_date[6:]}','InputKind':'source-triggered-skill',
            'EffectStatus':f"真实父{args.parent}触发轨道；完整自然到期，子技{result['ChildPositiveCount']}次正结果/合计{result['ChildPositiveSum']}及独立HP闭合；完整效果另验",
            'Issue':'准确本次父/子cast、来源及目标incarnation独审；固定发射器后续HP单列，不计作轨道子结果。',
            'TriggerSource':{'ParentSkillId':args.parent,'ChildSkillId':args.child,'RootEffectId':roots[0],'EffectPath':[roots[0],args.child],
                'SourceKind':'current-explicit-linked-orbit','RawLink':catalog['Parent']['RawFields'][52]},'Facts':facts,'Evidence':list(hashes)+[output.relative_to(ROOT).as_posix()]}]
    paths={'ParentReview':args.parent_review,'Catalog':args.catalog,'Sources':base/f'sources-{actor}.json','Inventory':args.inventory,'Input':args.input,
        'Admission':base/f'admission-{actor}.json','Release':base/f'release-{actor}.json','Wrapper':base/'wrapper-batch.json'}
    contract={'SchemaVersion':1,'Kind':'strict-linked-orbit-natural-lifetime',**{k:{'Path':workspace(p).relative_to(ROOT).as_posix(),'Sha256':sha(workspace(p))} for k,p in paths.items()}}
    with output.open('x',encoding='utf-8') as stream:
        json.dump({'Status':status,'QpcFrequency':frequency.value,'OrbitContract':contract,'Audit':result,'TierLinkedQualification':context,'ReviewTools':metadata,'OriginalHashes':hashes,
            'NegativeInMemoryVariantsRejected':rejected,'Records':records},stream,ensure_ascii=False,indent=2);stream.write('\n')
    print(json.dumps({'Status':status,'Review':output.relative_to(ROOT).as_posix(),'Records':len(records),'NegativeRejected':len(rejected)}))
    return 0 if records else 2


if __name__ == '__main__':
    sys.exit(main())
