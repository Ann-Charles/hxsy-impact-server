"""Explicit selector8 direct-normal ordinary review and frozen raw replay.

The input flag selects the normal master; it never supplies a learned rank,
resource value, hidden variant registration or a completed charging result.
"""
import copy
import datetime as dt
import hashlib
import json
import math
from pathlib import Path
import re
import struct
import subprocess
import sys
import uuid

KIND = 'typed-direct-normal-release'
CATALOG_KIND = 'current-selector8-direct-normal-family'
TOOLS = ('review_dedicated_skill_release.py','skill_release_tiers.py','review_native_skill_release.py',
         'skill_release_direct_normal.py','export_direct_normal_acceptance_catalog.ps1')


def require(value, reason):
    if not value:
        raise ValueError('Direct normal: '+reason)


def read(path):
    return json.loads(Path(path).read_text(encoding='utf-8-sig'))


def digest(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def binding(root,path):
    root,path = Path(root).resolve(),Path(path).resolve()
    require(path.is_relative_to(root),'original leaves workspace')
    return {'Path':path.relative_to(root).as_posix(),'Sha256':digest(path)}


def bound(root,value):
    root = Path(root).resolve()
    require(isinstance(value,dict) and set(value) == {'Path','Sha256'},'exact path/hash required')
    path=(root/value['Path']).resolve()
    require(not Path(value['Path']).is_absolute() and path.is_relative_to(root)
            and path.relative_to(root).as_posix()==value['Path'] and digest(path)==value['Sha256'], 'original hash/path changed')
    return path


def _tag(rows):
    require(len(rows)==len(TOOLS) and len({v['OriginalSource'] for v in rows})==len(rows)
            and {Path(v['OriginalSource']).name for v in rows}==set(TOOLS),'frozen dependency closure incomplete')
    return hashlib.sha256('\n'.join(v['OriginalSource']+':'+v['Sha256'] for v in
        sorted(rows,key=lambda v:v['OriginalSource'])).encode()).hexdigest()


def freeze(root):
    rows=[{'OriginalSource':'scripts/dev/'+name,'Sha256':digest(root/'scripts/dev'/name)} for name in TOOLS]
    tag=_tag(rows);folder=root/'work/tmp/direct-normal-review-tools'/tag;folder.mkdir(parents=True,exist_ok=True)
    for row in rows:
        path=folder/Path(row['OriginalSource']).name
        if not path.exists():
            with path.open('xb') as stream:stream.write((root/row['OriginalSource']).read_bytes())
        require(digest(path)==row['Sha256'],'frozen dependency changed')
        row['FrozenSource']=path.relative_to(root).as_posix()
    return {'ToolsetSha256':tag,'Sources':rows}


def checked_tools(root,tools):
    tag=_tag(tools['Sources']);require(tag==tools['ToolsetSha256'],'toolset identifier differs')
    folder=root/'work/tmp/direct-normal-review-tools'/tag
    for row in tools['Sources']:
        path=bound(root,{'Path':row['FrozenSource'],'Sha256':row['Sha256']})
        require(path.parent==folder and path.name==Path(row['OriginalSource']).name,'frozen tool path differs')
    return folder


def inspect_catalog(root,catalog,inventory,source,base,input_path,wrapper):
    require(catalog.get('SchemaVersion')==1 and catalog.get('Kind')==CATALOG_KIND
            and catalog.get('ReadOnly') is True and catalog.get('StaticOnly') is False,'actual read-only family Catalog required')
    documents={k:read(bound(root,v)) for k,v in catalog['Bindings'].items()}
    require(documents['Inventory']==inventory and documents['Sources']==source,'another immutable inventory/source snapshot')
    require(bound(root,catalog['Bindings']['Input'])==Path(input_path).resolve()
            and bound(root,catalog['Bindings']['Wrapper'])==base/'wrapper-batch.json'
            and documents['Wrapper']==wrapper and wrapper.get('DirectReleaseRequested') is True,
            'Catalog source invocation/run/direct opt-in differs')
    for name in ('Sources','Input','Whole','Admission','Release'):
        require(bound(root,catalog['Bindings'][name]).parent==base,'different original run document: '+name)
    for field in ('GameSha256','PackageIndexSha256'):
        require(catalog[field]==inventory[field],'current client identity differs')
    execution=catalog['Execution'];core=bound(root,execution['FrozenCore'])
    require(core.is_relative_to(root/'work/tmp/direct-normal-catalog-binaries')
            and digest(core)==wrapper['Core'].lower()==execution['BeforeCoreSha256']==execution['AfterCoreSha256'],
            'actual executed immutable Core differs')
    build_path=bound(root,execution['BuildProof']);build=read(build_path)
    require(build_path.relative_to(root).as_posix()==wrapper['BuildProof']
            and digest(build_path)==wrapper['BuildProofSha256'].lower()
            and build['BuildExitCode']==0 and build['Core'].lower()==wrapper['Core'].lower()
            and build['Dll'].lower()==wrapper['Harness'].lower() and build['SourcesFrozen'] is True
            and build['ProductArtifactsFrozen'] is True,'native build/source pin differs')
    product_path=bound(root,execution['ProductBuildProof']);product=read(product_path)
    require(product_path.relative_to(root).as_posix()==build['ProductBuildProof']
            and digest(product_path)==build['ProductBuildProofSha256'].lower()
            and product['Core'].lower()==wrapper['Core'].lower() and product['SourcesFrozen'] is True,'actual product pin differs')
    sources=bound(root,execution['ProductSourceManifest'])
    require(sources.relative_to(root).as_posix()==product['SourceManifest']
            and digest(sources)==product['SourceManifestSha256'].lower(),'public source manifest differs')
    maps=[v for v in read(bound(root,execution['FleetEvidence']))['services'] if v['role']=='map']
    require(len(maps)==1 and maps[0]['instanceId']==wrapper['MapInstance'],'actual Map instance differs')


def gate(definition,original,whole,request,accepted,raw_accepted,actions,timing,frequency,catalog,actor,
         concurrent_audit=None):
    from review_dedicated_skill_release import native_rank,stamp,u16,u32
    from review_native_skill_release import action_identity
    packet=bytes.fromhex(request['Hex']);skill=original['Plan']['Skill'];observation=original['ReleaseObservation']
    require(len(packet)==10 and u16(packet,2)==skill and u16(packet,8)==1,'exact direct bit0 input required')
    require(original.get('Error') is None and original.get('DirectReleaseRequested') is True
            and not original.get('ExplicitHoldRequested') and original['Plan']['InputKind']=='ordinary'
            and observation['WindowComplete'] is True and observation['TimedOut'] is False
            and observation['DroppedFrames']==0,'direct input is not an error-free complete ordinary window')
    require(not any(u16(bytes.fromhex(v['Hex']),0) in (44639,52904) for v in original['Inputs']),
            'a held key-up/keeping stop cannot prove direct normal')
    require(catalog.get('SchemaVersion')==1 and catalog.get('Kind')==CATALOG_KIND
            and catalog.get('StaticOnly') is False,'actual current direct family Catalog required')
    normal,variant,variables=catalog['Normal'],catalog['Variant'],catalog['Variables']
    raw=normal['RawFields'];vraw=variant['RawFields']
    require(len(raw)==len(vraw)==87 and raw[0]==str(skill) and definition['Source']['RawFields']==raw
            and normal['Skill']==skill and int(raw[31] or 0)==8,'actual source-specific selector8 master differs')
    parsed={}
    for key,text in enumerate(raw[79:83]):
        if not text:continue
        tokens=text.split(';')
        if tokens[-1]=='':tokens.pop()
        if tokens:parsed[key]=[int(v or 0) for v in tokens]
    require(set(parsed)=={1} and len(parsed[1])==1 and 0<parsed[1][0]<=65535
            and variant['Skill']==parsed[1][0] and vraw[0]==str(variant['Skill'])
            and variables['Selector']==8 and variables['Values']==[{'Key':1,'Values':parsed[1]}],
            'complete original selector8 variable family differs')
    require(normal['Kind'] in (2,18) and variant['Kind']==normal['Kind']
            and variant['WeaponMask']==normal['WeaponMask'] and variant['TargetMode']==normal['TargetMode']
            and normal['SpellSha256']==variant['SpellSha256']==variables['SourceSha256']
            and normal['FormulaKey']==variant['FormulaKey'],'master/variant lineage or inherited formula differs')
    mode={7:4,8:5}.get(int(raw[32] or 0),int(raw[32] or 0))
    require(mode==normal['TargetMode']==original['Plan']['TargetMode']
            and u16(packet,0)==(41097 if mode<=3 else 59811)
            and (u32(packet,4)==0 if mode<=3 else u32(packet,4)!=0),'direct request geometry differs')
    rank,registration=native_rank([v for v in whole if v['Character']==actor],skill,request['Utc'])
    require(rank>0 and rank==catalog['ActualNativeRank']==timing['Registered']==observation['Context']['ActualRank'],
            'actual positive master registration/rank differs')
    require(raw_accepted==struct.pack('<HHIIBB',40994,skill,0,0,1,0)
            and observation['Accepted']==accepted,'direct normal requires exact14B InstantStart/prep0/context0/1,0')
    require(timing['PreparationMilliseconds']==0 and not timing['Actionless'],'normal preparation must be0 with an actual action')
    frames=[v for v in original['Frames'] if request['At']<=v['At']<=observation['EndedAt']]
    starts=[v for v in frames if v['Opcode']==40994 and u16(bytes.fromhex(v['Hex']),2)==skill]
    require(starts==[accepted],'exactly one master start required in full window')
    opposite=variant['Skill']
    require(not any(v['Opcode']==40994 and u16(bytes.fromhex(v['Hex']),2)==opposite
                    or action_identity(bytes.fromhex(v['Hex'])) is not None
                       and action_identity(bytes.fromhex(v['Hex']))[1]==opposite
                    or v['Opcode']==8941 and len(bytes.fromhex(v['Hex']))==26
                       and u16(bytes.fromhex(v['Hex']),2)==opposite and u32(bytes.fromhex(v['Hex']),8)==actor
                    for v in frames), 'direct normal window contains its held-variant admission/action/result')
    casts={action_identity(b)[0] for f,b in actions if action_identity(b) is not None}
    if not casts and concurrent_audit is not None:casts={concurrent_audit['Cast']}
    require(len(casts)==1 and actions,'one actual normal master cast/action required')
    expected=catalog['DerivedTiming']
    for key in ('Skill','Registered','Actionless','PreparationMilliseconds','LastHitMilliseconds','EndMilliseconds',
                'CastGateMilliseconds','Model','Action','MotionSha256','KfmSha256'):
        require(timing[key]==expected[key],'current sourced normal timing differs: '+key)
    motion=catalog['Motion'];keys=motion['Keys'];ends=[v for v in keys if v['Name']=='end']
    require(motion['DeclaredKeyCount']==len(keys) and len(ends)==1
            and all(math.isfinite(v['TimeSeconds']) and v['TimeSeconds']>=0 for v in keys)
            and timing['EndMilliseconds']==math.ceil(struct.unpack('<f',struct.pack('<f',ends[0]['TimeSeconds']))[0]*1000),
            'complete source Motion end differs')
    required=max(request['At']+catalog['ObserveMilliseconds']*frequency/1000,
        accepted['At']+(timing['CastGateMilliseconds']+1500)*frequency/1000,
        max(v['At'] for v,b in actions)+(max(timing['EndMilliseconds'],timing['LastHitMilliseconds'])+1500)*frequency/1000)
    require(observation['EndedAt']>=required,'normal source Motion/last-action End+tail incomplete')
    before=[]
    for index,frame in enumerate(whole):
        if frame['Character']!=actor or frame['Id']!=8034 or stamp(frame['Utc'])>stamp(request['Utc']):continue
        data=bytes.fromhex(frame['Hex'])
        require(len(data)==10 and u16(data,0)==8034,'malformed current class-resource frame')
        if u32(data,2)!=catalog['ResourceClassMask']:continue
        value=u32(data,6);require(0<=value<=1000,'actual class-resource value outside current family bound')
        before.append((index,frame,value))
    require(before,'actual own S8034 pre-value was not observed; no assumed0/full value')
    index,frame,value=before[-1]
    saved=original.get('DirectReleaseQualification',{})
    require(saved.get('Control')==1 and saved.get('RequestedMaster')==skill and saved.get('VariantSource')==opposite
            and saved.get('ActualNativeRank')==rank and saved.get('Selector')==8
            and saved.get('SourcePreparationMilliseconds')==catalog['SourcePreparationMilliseconds']
            and saved.get('PreparationBaseRaw')==raw[36], 'saved direct metadata differs from current source')
    return {'Policy':'source-selector8-immediate-master-v1','Request':request,'Accepted':accepted,'Master':skill,
        'VariantSourceOnly':opposite,'RegisteredRank':rank,'NativeRegistration':registration,'Cast':next(iter(casts)),
        'ActualClassResourceBefore':{'WholeFrameIndex':index,'Frame':frame,'Value':value},
        'SourcePreparationMilliseconds':catalog['SourcePreparationMilliseconds'],'NormalPreparationMilliseconds':0,
        'RequiredEndAt':required,'ActualEndAt':observation['EndedAt'],'Model':timing['Model'],
        'Boundary':'Explicit normal master release only. Resource pre-value is verbatim0..1000, never a forced-full prerequisite. Variant registration/execution, held/burst, resource consumption/formula and graphical model playback remain separate. Model is this harness context bound to current Motion/KFM, not an independent Appearance/GUI acceptance.'}


def make_formal(review,catalog_path,inventory_path,output,root,tools=None):
    root,output=Path(root).resolve(),Path(output).resolve();tools=tools or freeze(root);checked_tools(root,tools)
    c=read(catalog_path);row=review['Records'][0]
    require(row.get('ReviewKind')==KIND and row.get('DirectNormalAudit'),'direct typed row absent')
    originals=[v for v in row['Evidence'] if v!=output.relative_to(root).as_posix()]
    originals += [binding(root,catalog_path)['Path'],binding(root,inventory_path)['Path']]
    for section in ('Bindings','Execution'):
        originals += [v['Path'] for v in c[section].values() if isinstance(v,dict) and set(v)=={'Path','Sha256'}]
    originals += [v['FrozenSource'] for v in tools['Sources']];originals=list(dict.fromkeys(originals))
    hashes={v:digest(root/v) for v in originals}
    helper=next(v for v in tools['Sources'] if Path(v['OriginalSource']).name=='export_direct_normal_acceptance_catalog.ps1')
    require(c['HelperSha256']==helper['Sha256'],'executed canonical reader differs from frozen helper')
    row['Evidence']=originals+[output.relative_to(root).as_posix()]
    review.update(Status='proven',OriginalHashes=hashes,DirectNormalContract={'SchemaVersion':1,'Kind':KIND,
        'Catalog':binding(root,catalog_path),'Inventory':binding(root,inventory_path),'ReviewTools':tools})
    return review


def validate_record(row,known,saved,root):
    # Intake approvals are outside the executed/frozen audit dependency set.
    # Adding an approved tag must not change the very toolset being approved.
    from skill_release_direct_normal_versions import ACCEPTED_TOOLSETS
    root=Path(root).resolve()
    if saved:path=bound(root,row['Review']);formal=read(path)
    else:path,formal=known.pending_review;path=Path(path).resolve()
    comparable={k:v for k,v in row.items() if k not in ('Review','EvidenceHashes')}
    require(formal.get('Status')=='proven' and formal.get('Records')==[comparable]
            and row.get('Status')=='已通过' and row.get('Counted') is True and row.get('InputKind')=='ordinary'
            and row.get('RegistrationQualification') and row.get('DirectNormalAudit'),'exact single typed direct ordinary record required')
    contract=formal['DirectNormalContract'];require(contract['SchemaVersion']==1 and contract['Kind']==KIND,'unknown direct contract')
    require(contract['ReviewTools']['ToolsetSha256'] in ACCEPTED_TOOLSETS,'direct capability toolset not yet accepted')
    folder=checked_tools(root,contract['ReviewTools']);hashes=formal['OriginalHashes']
    for name,sha in hashes.items():bound(root,{'Path':name,'Sha256':sha})
    require(set(row['Evidence'])==set(hashes)|{path.relative_to(root).as_posix()}
            and len(set(row['Evidence']))==len(row['Evidence']),'original/formal evidence closure differs')
    require(read(bound(root,contract['Inventory']))==known.inventory,'direct formal used another immutable inventory')
    for label in ('Catalog','Inventory'):
        require(hashes.get(contract[label]['Path'])==contract[label]['Sha256'],'unbound '+label)
    for fact in ('ActualDirectNormalMaster','ExactNormalInstantStart','CurrentSelector8Family','ActualResourcePreValueObserved'):
        require(row['Facts'].get(fact) is True,'direct fact missing: '+fact)
    result=subprocess.run([sys.executable,'-I','-B',str(folder/'skill_release_direct_normal.py'),'--worker',str(root),str(path),digest(path)],
        cwd=root,capture_output=True,text=True,encoding='utf-8',timeout=120)
    require(result.returncode==0,'frozen direct/source replay rejected: '+result.stderr[-2000:])
    require(json.loads(result.stdout)=={'Kind':KIND,'RawReplay':True,'SkillId':row['SkillId']},'isolated replay result differs')


def replay_date_arguments(formal):
    binding=formal.get('Audit',{}).get('LogDateBinding')
    if binding is None:
        return []  # Preserve the original20261020 replay contract exactly.
    require(isinstance(binding,dict) and set(binding)=={'LogDate','TimeZone','ActualInputUtc','ReceiptRequestSentUtc'}
            and binding['TimeZone']=='UTC+08:00', 'explicit replay date binding shape/timezone differs')
    value=binding['LogDate']
    require(isinstance(value,str) and re.fullmatch(r'[0-9]{4}-[0-9]{2}-[0-9]{2}',value), 'explicit replay needs canonical date')
    date=dt.date.fromisoformat(value)
    require(formal['Records'][0]['VerifiedAt']==date.isoformat(), 'explicit replay date differs from record')
    # The ordinary reviewer rechecks both original UTC timestamps, the exact
    # dated input path and the complete formal result; no date is inferred.
    return ['--log-date',date.isoformat()]


def worker(root,review_path,expected_sha):
    root,review_path=Path(root).resolve(),Path(review_path).resolve();require(digest(review_path)==expected_sha,'formal changed')
    formal=read(review_path);contract=formal['DirectNormalContract'];folder=checked_tools(root,contract['ReviewTools'])
    sys.path.insert(0,str(folder))
    import review_dedicated_skill_release as dedicated
    dedicated.ROOT=root
    import review_native_skill_release as ordinary
    ordinary.ROOT=root
    cpath=bound(root,contract['Catalog']);catalog=read(cpath);wrapper=read(bound(root,catalog['Bindings']['Wrapper']))
    tmp=root/'work/tmp/direct-normal-catalog-replays';tmp.mkdir(parents=True,exist_ok=True);out=tmp/(uuid.uuid4().hex+'.json')
    result=subprocess.run(['pwsh','-NoLogo','-NoProfile','-ExecutionPolicy','Bypass','-File',str(folder/'export_direct_normal_acceptance_catalog.ps1'),
        '-WorkspaceRoot',str(root),'-RunDirectory',str(bound(root,catalog['Bindings']['Wrapper']).parent),
        '-FleetEvidence',str(bound(root,catalog['Execution']['FleetEvidence'])),
        '-NativeInput',str(bound(root,catalog['Bindings']['Input'])),'-Inventory',str(bound(root,contract['Inventory'])),'-Output',str(out)],
        cwd=root,capture_output=True,text=True,encoding='utf-8',timeout=90)
    require(result.returncode==0,'frozen canonical family read failed: '+result.stderr[-2000:])
    require(read(out)==catalog,'Catalog differs from canonical same-Core family/Motion read')
    proof={'SchemaVersion':1,'Kind':'canonical-direct-normal-frozen-replay','OriginalCatalog':binding(root,cpath),
           'ReplayedCatalog':binding(root,out),'FrozenExporter':binding(root,folder/'export_direct_normal_acceptance_catalog.ps1'),'Equal':True}
    with out.with_suffix('.proof.json').open('x',encoding='utf-8') as stream:json.dump(proof,stream,ensure_ascii=False,indent=2);stream.write('\n')
    row=formal['Records'][0];argv=['--run',wrapper['Run'],'--skill',str(row['SkillId']),'--inventory',str(bound(root,contract['Inventory'])),
        '--direct-normal-catalog',str(cpath),'--output',str(review_path)]
    argv+=replay_date_arguments(formal)
    if 'NativeInput' in read(bound(root,catalog['Bindings']['Input'])):argv.append('--ordered')
    actual=ordinary.main(argv,replay_only=True,direct_tools=contract['ReviewTools'])
    require(actual==formal,'formal differs from complete frozen direct ordinary replay')
    require(digest(review_path)==expected_sha,'formal changed during replay')
    print(json.dumps({'Kind':KIND,'RawReplay':True,'SkillId':row['SkillId']}))


if __name__=='__main__':
    require(len(sys.argv)==5 and sys.argv[1]=='--worker','isolated replay entry only')
    worker(sys.argv[2],sys.argv[3],sys.argv[4])
