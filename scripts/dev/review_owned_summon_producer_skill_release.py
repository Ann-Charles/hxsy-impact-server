"""Read-only composite audit: ordinary release plus this invocation's owned births.

The ordinary review remains immutable. The complete current selection/producer
Catalog identifies the family; no skill, actor, template or capacity whitelist
is used. This entry claims new births and their source, not autonomous attacks,
the subsequent pet command, permanent lifetime or graphical acceptance.
"""
import argparse
from collections import Counter
import copy
import ctypes
import json
from pathlib import Path
import re
import subprocess
import sys

sys.dont_write_bytecode = True
from review_targeted_command_skill_release import (
    ROOT, Unproven, action_identity, freeze_tools, native_input, native_rank,
    parse_logs, qualify_catalog, read, replay, request_of, require, sha, spawn,
    stamp, u16, workspace, whole_probe_bijection,
)
from skill_release_tiers import native_qualification


def audit_birth(bundle, family, frequency, base_review):
    """Pure in-memory audit; callers separately bind/replay immutable originals."""
    require(type(frequency) is int and frequency > 0, 'Missing actual QPC domain')
    source, setup, wrapper = (bundle[k] for k in ('Source', 'Setup', 'Wrapper'))
    admission, released = (bundle[k] for k in ('Admission', 'Release'))
    data, birth, observer, selection = (bundle[k] for k in ('ProducerInput', 'Birth', 'Observer', 'Selection'))
    actor = setup['Members'][0]['Id']; skill = data['Plan']['Skill']
    request = request_of(data); observation = data['ReleaseObservation']
    end, ended = observation['EndedAt'], stamp(observation['EndedUtc'])
    audit = base_review['Audit']; records = base_review['Records']
    require(len(records) == 1 and records[0]['SkillId'] == skill
            and records[0]['ClassMask'] == source['Profile']['ClassMask']
            and records[0]['Branch'] == wrapper['Branch'] == source['Profile']['WeaponExpert']['SelectedBranch']
            and records[0]['Batch'] == 'skill-release-'+wrapper['Run']
            and records[0]['Status'] == '已通过' and records[0]['Counted'] is True
            and records[0]['InputKind'] == data['Plan']['InputKind'] == 'ordinary'
            and all(records[0]['Facts'].get(k) is True for k in (
                'LegalSource','PositiveNativeRegistration','Accepted','ActionOrQualifiedActionlessEffect',
                'FullObservation','NoUnexpectedFailureOrCancellation','ActualConfirmedRelease')),
            'One independently accepted ordinary producer release required')
    require(audit['Request'] == request and audit['Timing'] == observation['Context']['Timing']
            and audit['ActualEndAt'] == end and audit['Release'] == released
            and audit['Actions'] and audit['Timing']['Actionless'] is False
            and audit['Timing']['EndMilliseconds'] >= audit['Timing']['LastHitMilliseconds'] >= 0,
            'Real ordinary action/End proof must remain separate from births')
    require(wrapper['ExitCode'] == 0 and setup['Persistent'] is True and setup['Retained'] is True
            and len(setup['Members']) == 1 and data['Error'] is None
            and observation['WindowComplete'] is True and observation['TimedOut'] is False
            and observation['DroppedFrames'] == 0, 'One actually completed retained release window required')
    raw_request = bytes.fromhex(request['Hex'])
    require(len(raw_request) == 10 and u16(raw_request,0) == 41097 and u16(raw_request,2) == skill
            and raw_request[4:] == bytes(6), 'Exact current self-producer native request differs')
    receipt = data['Receipt']
    require(receipt['Character'] == actor and receipt['Skill'] == skill
            and receipt['Accepted'] is True and receipt['Rejected'] is False
            and receipt['Failures'] == receipt['Cancellations'] == 0
            and receipt['RequestHex'] == request['Hex'] and receipt['RequestSentTimestamp'] == request['At']
            and receipt['RequestSentUtc'] == request['Utc'] and not receipt['ObservationInterrupted'],
            'Exact producer input/admission/window differs')
    require(released['Confirmed'] is True and released['Retained'] is True
            and released['Owner']['OwnerPresent'] is False and released['Owner']['LeaseUntilUtcMs'] == 0
            and admission['Before']['OwnerPresent'] is False and admission['Before']['LeaseUntilUtcMs'] == 0
            and released['Owner']['OwnerEpoch'] == admission['After']['OwnerEpoch'] == admission['Before']['OwnerEpoch']+1
            and released['Owner']['AssetVersion'] >= admission['After']['AssetVersion'],
            'Exact normal owner epoch/version Confirmed release required')
    rank, registration = native_rank(bundle['Whole'],skill,request['Utc'])
    require(rank > 0 and rank == data['Plan']['NativeRegisteredValue'] == observation['Context']['ActualRank']
            == bundle['Catalog']['Producer']['FormulaKey'] and audit['Registration'] == registration,
            'Actual producer positive registration/definition differs')
    timing=observation['Context']['Timing']
    require(timing['Skill'] == skill and timing['Registered'] == rank
            and observation['Context']['RankSource'] == skill
            and timing['PreparationMilliseconds'] == 0 and timing['Actionless'] is False
            and timing['Action'] == bundle['Catalog']['Producer']['AnimationSelector'] > 0
            and all(isinstance(timing[k],str) and re.fullmatch(r'[0-9a-fA-F]{64}',timing[k])
                    for k in ('MotionSha256','KfmSha256')), 'Actual current motion source/timing differs')
    focused=[(f,bytes.fromhex(f['Hex'])) for f in data['Frames'] if request['At'] <= f['At'] <= end]
    require(focused and [f['At'] for f,_ in focused] == sorted(f['At'] for f,_ in focused)
            and all(f['Opcode'] == u16(raw,0) for f,raw in focused)
            and not any(f['Opcode'] in (1978,63186) for f,_ in focused), 'Actual focused ordinary stream differs')
    starts=[(f,raw) for f,raw in focused if f['Opcode'] == 40994 and u16(raw,2) == skill]
    require(len(starts) == 1 and len(starts[0][1]) == 14 and starts[0][1][4:] == bytes(8)+b'\x01\x00'
            and starts[0][0] == audit['Accepted'] == observation['Accepted'], 'Exact real successful producer admission missing')
    accepted=starts[0][0]
    actions=[(f,raw) for f,raw in focused if f['Opcode'] in (16863,42606)
             and action_identity(raw)[1] == skill]
    require(actions and [f for f,_ in actions] == audit['Actions']
            and len({action_identity(raw)[0] for _,raw in actions}) == 1
            and all(f['At'] >= accepted['At'] and (f['Opcode'] == 42606 or int.from_bytes(raw[28:32],'little') == timing['Action'])
                    for f,raw in actions), 'Exact real producer action/cast/animation differs')
    required=max(request['At']+wrapper['ObserveMilliseconds']*frequency/1000,
                 max(f['At'] for f,_ in actions)+(max(timing['EndMilliseconds'],timing['LastHitMilliseconds'])+1500)*frequency/1000)
    require(audit['CalculatedRequiredEndAt'] == required and end >= required
            and end <= receipt['ObservationEndTimestamp'], 'Complete actual motion End/tail missing')
    require(birth == observer['BirthFence'] and birth['Established'] is True and birth['Reason'] is None
            and birth['Character'] == observer['Character'] == actor and birth['SkillId'] == skill
            and birth['OriginalRequest'] == request and birth['DroppedFrames'] == 0
            and birth['ZoneGeneration'] == observer['ZoneGeneration'] == 1,
            'Exact new birth fence/single actual zone generation required')
    for owner in (birth['Owner'],birth['AdmittedOwner'],observer['AdmittedOwner'],observer['LastVerifiedOwner']):
        require(owner['OwnerPresent'] is True and owner['OwnerEpoch'] == admission['After']['OwnerEpoch']
                and admission['After']['AssetVersion'] <= owner['AssetVersion'] <= released['Owner']['AssetVersion'],
                'Birth/selection owner epoch or version changed')
    choices = birth['CurrentSelections']; capacity = family['Family']['Capacity']
    require(type(capacity) is int and capacity > 0 and len(choices) == capacity
            and len({v['Effect'] for v in choices}) == capacity
            and all(v['Effect'] in family['Templates'] and v['Source'] > 0 and v['Stack'] > 0 for v in choices),
            'Actual distinct current choice/source set differs')
    require(selection == observer['Selection'] and selection['Character'] == actor
            and selection['Family'] == family['Family']
            and all(selection[k] == setup[k] for k in ('GameSha256','PackageIndexSha256'))
            and sorted((v['Effect'],v['Source']) for v in selection['After'])
                == sorted((v['Effect'],v['Source']) for v in choices),
            'Independent current native selection artifact differs')
    templates = sorted(family['Templates'][v['Effect']] for v in choices)
    values = birth['Births']; pets = {v['Actor']:v for v in values}
    require(len(set(templates)) == capacity == len(pets) == len(values)
            and sorted(birth['ExpectedTemplates']) == sorted(v['Template'] for v in values) == templates,
            'Exact selected-template/newborn bijection missing')
    whole = bundle['Whole']
    require(all(f['Character'] == actor and u16(bytes.fromhex(f['Hex']),0) == f['Id'] for f in whole),
            'Whole original actor/opcode differs')
    actual=Counter((f['Id'],f['Hex'].upper()) for f in whole)
    require(all(actual[k] >= n for k,n in Counter((f['Opcode'],f['Hex'].upper()) for f,_ in focused).items()),
            'Focused producer frames missing from whole original')
    probe = whole_probe_bijection(whole,observer,actor)
    hp, live, buffs = replay(probe,actor,request['At'],end)
    for choice in choices:
        key = (actor,choice['Effect'],choice['Source'],0)
        require(key in buffs and buffs[key]['Stack'] > 0, 'Selected exact source removed before producer End')
        b = buffs[key]
        require(b['RemainingTenths'] < 0 or (ended-stamp(b['Frame']['Utc'])).total_seconds() < b['RemainingTenths']/10,
                'Actual selection source expired before complete producer window')
    own = [f for f in whole if stamp(request['Utc']) <= stamp(f['Utc']) <= ended]
    require(not any(f['Id'] in (1978,63186) for f in own), 'Failure/cancellation in producer whole window')
    action_frames = [f for f in own if (identity := action_identity(bytes.fromhex(f['Hex']))) is not None and identity[1] == skill]
    require(action_frames and Counter(f['Hex'].upper() for f in action_frames)
            == Counter(f['Hex'].upper() for f in audit['Actions']), 'Ordinary actual actions missing from whole source')
    requests = [request_of(native_input(d)) for d in bundle['AllInputs']]
    require(sum(u16(bytes.fromhex(r['Hex']),2) == skill for r in requests) == 1
            and not any(request['At'] < r['At'] <= end for r in requests), 'Duplicate/concurrent native input makes producer binding ambiguous')
    _, map_births = parse_logs(bundle['Lines'])
    exact_map = [v for v in map_births if v['Owner'] == actor and stamp(request['Utc']) <= stamp(v['Utc']) <= ended]
    require(len(exact_map) == capacity and {v['Actor'] for v in exact_map} == set(pets),
            'Whole actual Map births differ from exact new native births')
    native_new = [f for f in probe if request['At'] <= f['At'] <= end and f['Opcode'] == 36124
                  and spawn(bytes.fromhex(f['Hex']))['Owner'] == actor]
    require(len(native_new) == capacity and {spawn(bytes.fromhex(f['Hex']))['Actor'] for f in native_new} == set(pets),
            'Whole actual native owned births differ from this producer fence')
    produced = family['Produced']; covered = Counter(); evidence = []
    require(len(produced) == capacity, 'Complete current typed producer count differs from selection capacity')
    for pet,b in pets.items():
        f = b['Frame']
        require(pet not in birth['PreviousActorIds'] and b['Owner'] == actor
                and b['ZoneGeneration'] == birth['ZoneGeneration'] and b['Hp'] > 0 and b['MaximumHp'] >= b['Hp']
                and request['At'] <= f['At'] <= end and f in probe and live.get(pet,{}).get('Frame') == f
                and hp.get(pet,0) > 0, 'Stale/reborn/removed/dead/foreign pet cannot prove this invocation')
        require(spawn(bytes.fromhex(f['Hex'])) == {k:b[k] for k in ('Actor','Template','Owner','Hp','MaximumHp')},
                'Birth summary does not match real native packet')
        maps = [m for m in exact_map if m['Actor'] == pet]
        require(len(maps) == 1, 'Missing/ambiguous exact actual Map birth')
        m = maps[0]
        matches = [p for p in produced if p['Root'] == m['SourceEffect'] and p['SourceSlot'] == m['SourceSlot']]
        if not matches:
            raise Unproven('Actual owned birth source is outside the complete current effective producer roots')
        require(len(matches) == 1 and m['Owner'] == actor and m['Template'] == b['Template']
                and m['IndependentLifetime'] == matches[0]['IndependentLifetime']
                and ((m['SourceInstance'] is None) == m['IndependentLifetime']),
                'Actual Map owner/template/root/typed lifetime differs')
        covered[(m['SourceEffect'],m['SourceSlot'])] += 1
        evidence.append({'NativeBirth':b,'MapBirth':m,'OwnedType':matches[0]['OwnedType'],'EndHp':hp[pet]})
    require(covered == Counter((p['Root'],p['SourceSlot']) for p in produced), 'Actual typed producer slots not covered exactly once')
    require(len({v['MapBirth']['OwnerIncarnation'] for v in evidence}) == 1
            and len({v['MapBirth']['Incarnation'] for v in evidence}) == capacity
            and len({v['MapBirth']['Invocation'] for v in evidence}) == capacity,
            'Actual source/pet incarnation or birth invocation identity conflict')
    by_root = {}
    for v in evidence:
        m = v['MapBirth']; by_root.setdefault(m['SourceEffect'],set()).add(m['SourceInstance'])
    require(all(len(v) == 1 for v in by_root.values()), 'One actual source root has different source instances')
    duration_bits = bundle['Catalog']['Producer']['RootEffects']['DurationBits']
    require(type(duration_bits) is int and 0 <= duration_bits <= 0xFFFFFFFF,
            'Current producer root duration bits unavailable')
    duration = duration_bits if duration_bits < 0x80000000 else duration_bits-0x100000000
    root_sources = []
    before = {(v['Actor'],v['Effect'],v['SourceKey']) for v in observation['Context']['BuffSourcesBefore']}
    for root,instances in by_root.items():
        independent = [v['MapBirth']['IndependentLifetime'] for v in evidence if v['MapBirth']['SourceEffect'] == root]
        require(all(v == independent[0] for v in independent), 'One current root has inconsistent lifetime ownership')
        if not independent[0]:
            active = [(key,value) for key,value in buffs.items() if key[0] == actor and key[1] == root and key[3] == 0]
            require(len(active) == 1,'Actual dependent summon root needs one exact live native self-source')
            key,value = active[0]
            require(key[:3] not in before and request['At'] <= value['Frame']['At'] <= end and value['Stack'] > 0,
                    'Summon self-source was not newly installed in this actual input')
            require(value['RemainingTenths'] == duration if duration < 0 else value['RemainingTenths'] > 0,
                    'Actual root permanent/finite native duration differs from current source')
            root_sources.append({'EffectId':root,'MapSourceInstance':next(iter(instances)),
                                 'NativeSourceKey':key[2],**value})
    current_hp = {v['Actor']:v['Hp'] for v in birth['CurrentHp']}
    require(len(current_hp) == len(birth['CurrentHp']) == capacity and current_hp == {p:hp[p] for p in pets},
            'Birth fence current HP differs from whole native replay at producer End')
    return {'ProducerSkillId':skill,'ActualRank':rank,'Request':request,'Family':family['Family'],
            'Selections':choices,'SelectedTemplates':templates,'Births':evidence,
            'RootDurationBits':duration_bits,'RootDurationTenths':duration,'NewNativeRootSources':root_sources,
            'SourceIncarnation':evidence[0]['MapBirth']['OwnerIncarnation'],
            'SourceOwnerEpoch':admission['After']['OwnerEpoch'],'CalculatedProducerEndAt':audit['CalculatedRequiredEndAt'],
            'ActualProducerEndAt':end,'ActualProducerEndedUtc':observation['EndedUtc'],
            'WholeObserverFrames':len(probe),'NewBirthCount':capacity,
            'Boundary':'Real ordinary action/complete End and this invocation new owned births/source only. Root -2 is permanent metadata, not a finite Buff lifetime proof. No autonomous attack, next command, full summon lifetime, official formula or GUI acceptance claimed.'}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--run',required=True)
    parser.add_argument('--log-date',default='20261020')
    for name in ('base-review','input','catalog','inventory','output'):
        parser.add_argument('--'+name,required=True,type=Path)
    args = parser.parse_args()
    require(re.fullmatch(r'[A-Za-z0-9-]+',args.run) and re.fullmatch(r'\d{8}',args.log_date), 'Invalid exact run identity')
    base = workspace(ROOT/'work/logs'/args.log_date/('skill-release-'+args.run)); output=workspace(args.output)
    require(output.is_relative_to(ROOT/'work/tmp') and not output.exists(), 'Use a new immutable work/tmp output')
    input_path=workspace(args.input); base_path=workspace(args.base_review); catalog_path=workspace(args.catalog)
    inventory_path=workspace(args.inventory)
    require(input_path.parent == base, 'Input belongs to another native run')
    document=read(input_path); data=native_input(document); skill=data['Plan']['Skill']
    wrapper,setup=read(base/'wrapper-batch.json'),read(base/'setup.json')
    require(wrapper['Run'] == args.run and len(setup['Members']) == 1,'Actual run identity differs')
    actor=setup['Members'][0]['Id']; inventory=read(inventory_path); original=read(base_path)
    bundle={'Wrapper':wrapper,'Setup':setup,'ProducerInput':data,'Catalog':read(catalog_path),
            'Whole':read(base/'frames.json')}
    for key,prefix in (('Source','sources'),('Admission','admission'),('Release','release'),
                       ('Observer','scythe-summon-observation'),('Selection','scythe-selection')):
        bundle[key]=read(base/f'{prefix}-{actor}.json')
    bundle['Birth']=read(base/f'scythe-summon-birth-{actor}-{skill}.json')
    bundle['AllInputs']=[read(p) for p in base.glob('*.json') if p.name.startswith(('input-','ordered-input-'))
                         and 'matrix' not in p.name and 'plan' not in p.name]
    require(all(inventory[k] == setup[k] for k in ('GameSha256','PackageIndexSha256')),'Current inventory resource differs')
    qualification=native_qualification(inventory,bundle['Source'],skill,ROOT)
    require(original['Records'][0]['RegistrationQualification'] == qualification,'Base actual selected-interval qualification differs')
    helper=ROOT/'scripts/dev/export_targeted_command_acceptance_catalog.ps1'; catalog=bundle['Catalog']
    require(catalog['ProducerInputSha256'].lower() == sha(input_path) and catalog['HelperSha256'].lower() == sha(helper),
            'Actual producer Catalog input/helper pin differs')
    require(len([p for p in base.glob('*.json') if sha(p) == catalog['InputSha256'].lower()]) == 1,
            'Current complete family Catalog command input original is missing or ambiguous')
    core=workspace(catalog['CorePath'])
    require(core.is_relative_to(ROOT/'work/tmp/targeted-command-catalog-binaries')
            and core.parent.name == wrapper['Core'].lower() and sha(core) == wrapper['Core'].lower()
            and catalog['ExecutedCoreBeforeSha256'] == catalog['ExecutedCoreAfterSha256'] == sha(core),
            'Immutable executed native Core pin differs')
    family=qualify_catalog(bundle,catalog['Command']['Skill'])
    ordinary=ROOT/'scripts/dev/review_native_skill_release.py'
    replay_path=output.with_name(output.stem+'-ordinary-replay.json')
    require(not replay_path.exists(),'Use a fresh immutable ordinary replay output')
    replay_command=[sys.executable,'-B',str(ordinary),'--run',args.run,'--skill',str(skill),
                    '--inventory',str(inventory_path),'--output',str(replay_path)]
    if 'NativeInput' in document: replay_command.append('--ordered')
    replay_result=subprocess.run(replay_command,cwd=ROOT,capture_output=True,text=True,encoding='utf-8')
    require(replay_result.returncode == 0,'Independent ordinary release replay rejected: '+replay_result.stderr[-1500:])
    replayed=read(replay_path); expected=copy.deepcopy(original)
    for r in expected['Records']:
        r['Evidence']=[replay_path.relative_to(ROOT).as_posix() if p == base_path.relative_to(ROOT).as_posix() else p for p in r['Evidence']]
    require(replayed == expected,'Ordinary base review cannot be reproduced exactly from retained originals')
    bundle['Lines']=[]
    for entry in wrapper['Appends']:
        p=workspace(base/entry['File'])
        require(p.parent == base and sha(p) == entry['Sha256'].lower() and p.stat().st_size == entry['End']-entry['Start'],
                'Original complete Map append changed')
        bundle['Lines']+=p.read_text(encoding='utf-8-sig').splitlines()
    originals=[p for p in base.iterdir() if p.is_file()]+[base_path,catalog_path,inventory_path,core,replay_path]
    fleet=workspace(catalog['FleetEvidence']['Path'])
    require(sha(fleet) == catalog['FleetEvidence']['Sha256'].lower(),'Original fleet changed')
    maps=[v for v in read(fleet)['services'] if v['role'] == 'map']
    require(len(maps) == 1 and maps[0]['instanceId'] == wrapper['MapInstance'],'Exact actual Map instance differs')
    originals.append(fleet)
    for key,h in (('BuildProof','BuildProofSha256'),('SourceManifest','SourceManifestSha256')):
        p=workspace(ROOT/wrapper[key]);require(sha(p) == wrapper[h].lower(),'Actual build/source identity changed');originals.append(p)
    build=read(ROOT/wrapper['BuildProof'])
    require(build['BuildExitCode'] == 0 and build['Core'].lower() == wrapper['Core'].lower()
            and build['Dll'].lower() == wrapper['Harness'].lower() and build['SourcesFrozen'] is True
            and build['ProductArtifactsFrozen'] is True,'Actual native harness/product proof differs')
    product_path=workspace(ROOT/build['ProductBuildProof'])
    require(sha(product_path) == build['ProductBuildProofSha256'].lower(),'Actual product build proof changed')
    product=read(product_path);product_manifest=workspace(ROOT/product['SourceManifest'])
    require(product['Core'].lower() == wrapper['Core'].lower() and product['SourcesFrozen'] is True
            and sha(product_manifest) == product['SourceManifestSha256'].lower(),'Actual product source pin differs')
    originals += [product_path,product_manifest]
    artifacts=workspace(ROOT/product['ArtifactManifest'])
    require(sha(artifacts) == product['ArtifactManifestSha256'].lower(),'Actual product artifact manifest changed')
    consumer=catalog['ProducerPassiveProjection']['ConsumerBinary'];consumer_path=workspace(consumer['Path'])
    map_hashes={r['Hash'].lower() for r in read(artifacts) if Path(r['Path']).name == 'Impact.Map.dll'}
    require(consumer_path.is_relative_to(ROOT/'work/tmp/targeted-command-catalog-binaries')
            and consumer_path.name == 'Impact.Map.dll' and consumer_path.parent.name == consumer['Sha256']
            and map_hashes == {sha(consumer_path)}
            and sha(consumer_path) == consumer['BeforeSha256'] == consumer['AfterSha256'] == consumer['Sha256'],
            'Frozen actual Map passive-root consumer differs from native product')
    originals += [artifacts,consumer_path]
    for section in ('TierContextSource','LinkedContextSource'):
        for name in ('InputInventory','CatalogEvidence','CatalogProof'):
            if name in inventory.get(section,{}): originals.append(workspace(ROOT/inventory[section][name]))
    tools=[Path(__file__),ordinary,helper,ROOT/'scripts/dev/review_targeted_command_skill_release.py',
           ROOT/'scripts/dev/review_dedicated_skill_release.py',ROOT/'scripts/dev/skill_release_tiers.py']
    mapping,manifest,metadata=freeze_tools(tools)
    originals+=list(mapping.values())+[manifest]
    hashes={p.relative_to(ROOT).as_posix():sha(p) for p in dict.fromkeys(originals)}
    executing={p:sha(p) for p in tools}
    frequency=ctypes.c_longlong();require(ctypes.windll.kernel32.QueryPerformanceFrequency(ctypes.byref(frequency)), 'Actual QPC unavailable')
    try:
        result=audit_birth(bundle,family,frequency.value,original);status='proven'
    except Unproven as error:
        result={'Reason':str(error)};status='unproven'
    require(all(sha(ROOT/p) == h for p,h in hashes.items()) and all(sha(p) == h for p,h in executing.items()),
            'Executed audit or original evidence changed during review')
    records=[]
    if status == 'proven':
        record=copy.deepcopy(original['Records'][0])
        record['ReviewKind']='typed-owned-summon-producer'
        record['EffectStatus']=f"真实动作{original['Audit']['Timing']['Action']}及完整End；本次{result['NewBirthCount']}只新生召唤物模板/主人/来源闭合。"
        record['Issue']='永久召唤根按原值保留；自主攻击、后续目标命令、完整召唤寿命及图形表现另验。'
        record['Facts'].update({k:True for k in ('CurrentOwnedSummonProducerQualified','ActualNewOwnedBirths',
                                                 'ExactSelectedTemplateSources','WholeOwnedBirthStreamBijection')})
        record['Evidence']=list(dict.fromkeys(record['Evidence']+list(hashes)+[output.relative_to(ROOT).as_posix()]))
        records=[record]
    contract={'SchemaVersion':1,'Kind':'typed-owned-summon-producer','ConsumerClosureVersion':1,**{
        key:{'Path':workspace(path).relative_to(ROOT).as_posix(),'Sha256':sha(workspace(path))}
        for key,path in {'BaseReview':base_path,'Input':input_path,'Catalog':catalog_path,'Inventory':inventory_path,
                         'Birth':base/f'scythe-summon-birth-{actor}-{skill}.json',
                         'Observer':base/f'scythe-summon-observation-{actor}.json','OrdinaryReplay':replay_path,
                         'Sources':base/f'sources-{actor}.json','Admission':base/f'admission-{actor}.json',
                         'Release':base/f'release-{actor}.json','Selection':base/f'scythe-selection-{actor}.json',
                         'Wrapper':base/'wrapper-batch.json','Whole':base/'frames.json'}.items()}}
    with output.open('x',encoding='utf-8') as stream:
        json.dump({'Status':status,'QpcFrequency':frequency.value,'OwnedSummonProducerContract':contract,
                   'BaseReleaseAudit':original['Audit'],'Audit':result,'ReviewTools':metadata,
                   'OriginalHashes':hashes,'Records':records},stream,ensure_ascii=False,indent=2);stream.write('\n')
    print(json.dumps({'Status':status,'Review':output.relative_to(ROOT).as_posix(),'Records':len(records)},ensure_ascii=False))
    return 0 if records else 2


if __name__ == '__main__':
    sys.exit(main())
