"""Strict raw replay of a temporary paired-marker choice, never a learned grant.

The common input/End decoder is shared with resource queue acceptance. Family
and resource causality remain independent; no Book queue facts are borrowed.
"""
from collections import Counter
import copy
import datetime as dt
import hashlib
import json
from pathlib import Path
import re
import struct
import subprocess
import sys

# -I intentionally omits the script directory. The cold worker resolves only
# this exact directory; checked_tools later authenticates every member before
# any evidence replay or verdict. No workspace dependency fallback is used.
sys.path.insert(0, str(Path(__file__).resolve().parent))
import skill_release_book_queue_control as common
from skill_release_tiers import native_qualification, tier_data

KIND = 'typed-paired-marker-resource-choice'
CATALOG_KIND = 'current-lance-paired-marker-choice'
ROOT = Path(__file__).resolve().parents[2]
TOOL_NAMES = ('skill_release_lance_paired_marker_release.py',
    'review_lance_paired_marker_skill_release.py', 'skill_release_lance_paired_marker_catalog.py',
    'export_lance_paired_marker_acceptance_catalog.ps1', 'skill_release_book_queue_control.py',
    'review_book_queue_control_skill_release.py', 'skill_release_tiers.py',
    'review_native_skill_release.py', 'review_dedicated_skill_release.py',
    'export_book_queue_control_acceptance_catalog.ps1')
FACTS = ('LegalSource', 'ParentPositiveNativeRegistration', 'Accepted',
    'ActionOrQualifiedActionlessEffect', 'FullObservation',
    'NoUnexpectedFailureOrCancellation', 'ActualConfirmedRelease',
    'CurrentPairedMarkerFamilyQualified', 'ActualControllerPositiveRegistration',
    'ActualUniqueOwnedMarkerCombinationAtDispatch', 'NoPersistentChildRegistrationAdded',
    'NaturalProducerInputsFullyObserved', 'ExactOwnedMarkerConsumption', 'WholeLocalFrameBijection')

read, digest, path_at = common.read, common.digest, common.path_at
binding, bound, write_new, stamp = common.binding, common.bound, common.write_new, common.stamp
u16, u32 = common.u16, common.u32

def require(value, reason):
    if not value:
        raise ValueError('Paired-marker choice: '+reason)

def tool_tag(rows):
    require(len(rows)==len(TOOL_NAMES) and {v['OriginalSource'] for v in rows}
        == {'scripts/dev/'+name for name in TOOL_NAMES}, 'complete unique review tool closure required')
    return hashlib.sha256('\n'.join(v['OriginalSource']+':'+v['Sha256']
        for v in sorted(rows,key=lambda v:v['OriginalSource'])).encode()).hexdigest()

def freeze(root):
    source=Path(__file__).resolve().parent
    rows=[{'OriginalSource':'scripts/dev/'+name,'Sha256':digest(source/name)} for name in TOOL_NAMES]
    tag=tool_tag(rows); folder=root/'work/tmp/lance-paired-marker-review-tools'/tag
    folder.mkdir(parents=True,exist_ok=True)
    for row in rows:
        name=Path(row['OriginalSource']).name; target=folder/name
        if not target.exists():
            with target.open('xb') as stream: stream.write((source/name).read_bytes())
        require(digest(target)==row['Sha256'], 'frozen dependency changed')
        row['FrozenSource']=target.relative_to(root).as_posix()
    return {'ToolsetSha256':tag,'Sources':rows}

def checked_tools(root,tools):
    tag=tool_tag(tools['Sources'])
    require(tag==tools['ToolsetSha256'],'toolset tag differs')
    folder=root/'work/tmp/lance-paired-marker-review-tools'/tag
    for row in tools['Sources']:
        p=bound(root,{'Path':row['FrozenSource'],'Sha256':row['Sha256']})
        require(p.parent==folder and p.name==Path(row['OriginalSource']).name,'frozen tool path differs')
    return folder

def decode_marker(raw,opcode=None):
    """Current full BuffPackets layout; TTL is finite deciseconds, not stacks."""
    from review_native_skill_release import native_buff_source
    value=native_buff_source(raw,opcode)
    if u16(raw)==17501:
        ticks=struct.unpack_from('<i',raw,10)[0]
        require(ticks>0 and u16(raw,15)>0 and value['SourceKey']>0 and value['Group']==0,
            'finite owned marker with positive stack/source and group0 required')
        value.update(Stacks=u16(raw,15),DurationMilliseconds=ticks*100)
    return value

def marker_state(whole,actor,effects,when):
    """Replay current native instances up to a clock, including exact removals."""
    active={}; at=stamp(when) if isinstance(when,str) else when
    previous=None
    for frame in whole:
        if frame['Character']!=actor: continue
        clock=stamp(frame['Utc'])
        require(previous is None or clock>=previous,'whole stream clock order differs')
        previous=clock
        if clock>at: continue
        raw=bytes.fromhex(frame['Hex']); opcode=frame['Id']
        require(u16(raw)==opcode,'raw whole opcode differs')
        if opcode in (17501,28356) and u32(raw,2)==actor and u32(raw,6) in effects:
            value=decode_marker(raw,opcode); key=(value['Effect'],value['SourceKey'],value['Group'])
            if opcode==17501:
                active[key]={**value,'Frame':frame,
                    'ExpiresUtc':(clock+dt.timedelta(milliseconds=value['DurationMilliseconds'])).isoformat()}
            else: active.pop(key,None)
        elif opcode==34024 and len(raw)>=6 and u32(raw,2)==actor:
            active.clear()
    result=[v for v in active.values() if stamp(v['ExpiresUtc'])>at]
    require(len({v['Effect'] for v in result})==len(result),'multiple active sources for one formal marker')
    return sorted(result,key=lambda v:(v['Effect'],v['SourceKey']))

def counts(state,markers):
    pair=(markers['FirstEffect'],markers['SecondEffect'])
    require(pair[0]!=pair[1] and all(v['Effect'] in pair for v in state),'different resource pair')
    values=tuple(sum(v['Stacks'] for v in state if v['Effect']==effect) for effect in pair)
    require(sum(values)<=markers['Capacity'],'combined formal marker capacity exceeded')
    require(len({v['SourceKey'] for v in state})<=1,'formal markers combine different owned sources')
    return values

def controller_qualification(inventory,source,controller,choices,root):
    """A controller source, explicitly outside the ordinary-input contract.

    Reuse canonical tier_data without changing its ordinary gate or passing a
    synthetic learned child/Profile. This family owns its separate qualification.
    """
    data=tier_data(inventory,root)
    require(data is not None,'current immutable tier source required')
    profile=source.get('Profile',{}); mask=profile.get('ClassMask')
    expert=profile.get('WeaponExpert',{}); branch=expert.get('SelectedBranch')
    branches=expert.get('Weapons',{}).get(str(mask))
    require(mask==16384 and type(branch) is int and branch in (0,1)
        and isinstance(branches,list) and len(branches)==2,'actual paired controller owner/branch missing')
    level=branches[branch].get('Level')
    require(type(level) is int and type(profile.get('Level')) is int
        and profile['Level']==data['Export']['CharacterLevelProbe'],'actual level differs from current source probe')
    candidates=[v for v in data['Ranges'].values() if v['OwnerClassMask']==mask
        and v['Branch']==branch and v['FromLevel']<=level<=v['ToLevel']]
    require(len(candidates)==1,'actual selected level has no exact controller interval')
    selected=candidates[0]
    definition=next((v for p in inventory['Classes'] if p['ClassMask']==mask
        for v in p['Skills'] if v['SkillId']==controller),None)
    require(definition is not None and definition.get('Selector')==28
        and definition.get('Classification')=='choice-controller-not-direct-input'
        and isinstance(choices,list) and choices and definition.get('ControllerChoices')==choices
        and controller in selected['EffectiveRegistrationCandidates']
        and controller not in {v['From'] for v in selected['Swaps']},
        'exact current controller is not registered at this selected interval')
    related=[v for v in data['Ranges'].values() if v['OwnerClassMask']==mask and v['Branch']==branch]
    possible_grants={s for v in related for s in v['GrantedSkills']}
    possible_from={s['From'] for v in related for s in v['Swaps']}
    grants,swaps=source.get('GrantedSkills'),source.get('SwappedSkills')
    require(isinstance(grants,list) and isinstance(swaps,dict),'actual grant/replacement snapshot unavailable')
    require(set(grants).intersection(possible_grants)==set(selected['GrantedSkills'])
        and {int(k):v for k,v in swaps.items() if int(k) in possible_from}
            =={v['From']:v['To'] for v in selected['Swaps']},
        'actual selected grants/replacements contradict current controller source')
    return {'SchemaVersion':1,'SourceKind':'actual-selected-paired-marker-controller',
        'Source':copy.deepcopy(data['Source']),'ClassMask':mask,'Branch':branch,'SkillId':controller,
        'ActualCharacterLevel':profile['Level'],'ActualExpertLevel':level,'RangeId':selected['RangeId'],
        'FromLevel':selected['FromLevel'],'ToLevel':selected['ToLevel'],'Choices':list(choices),
        'SelectedRange':copy.deepcopy(selected),
        'Boundary':'Controller source only. Positive controller wire rank, temporary unlearned child, exact owned resources and full native release remain independent requirements.'}

def snapshot_binding(snapshot,whole,actor,markers,request,frequency):
    require(isinstance(snapshot,dict) and type(snapshot['CapturedTimestamp']) is int
        and type(snapshot['CapturedUtcMs']) is int,'actual native marker snapshot required')
    clock=stamp(request['Utc'])+dt.timedelta(seconds=(snapshot['CapturedTimestamp']-request['At'])/frequency)
    require(abs(clock.timestamp()*1000-snapshot['CapturedUtcMs'])<=100,'snapshot QPC/UTC clock differs')
    effects={markers['FirstEffect'],markers['SecondEffect']}
    observed=marker_state(whole,actor,effects,clock)
    require(snapshot['Owner']==actor and snapshot['FirstEffect']==markers['FirstEffect']
        and snapshot['SecondEffect']==markers['SecondEffect'] and snapshot['Capacity']==markers['Capacity'],
        'snapshot formal owner/pair/capacity differs')
    recorded=snapshot['Markers']
    require(len(recorded)==len(observed),'snapshot omits or fabricates an active formal marker')
    for value in recorded:
        rows=[v for v in observed if v['Effect']==value['Effect'] and v['SourceKey']==value['SourceKey']]
        require(len(rows)==1 and rows[0]['Stacks']==value['Stacks']
            and rows[0]['Group']==value['Group']==0 and value['Actor']==actor
            and value['Hex'].upper()==rows[0]['Frame']['Hex'].upper()
            and value['RemainingTenths']*100==rows[0]['DurationMilliseconds']
            and value['ExpiresUtcMs']==value['ObservedUtcMs']+value['RemainingTenths']*100
            and abs(stamp(rows[0]['ExpiresUtc']).timestamp()*1000-value['ExpiresUtcMs'])<=100,
            'snapshot source/stack/TTL differs from complete raw publication')
        observed_clock=stamp(request['Utc'])+dt.timedelta(seconds=(value['ObservedTimestamp']-request['At'])/frequency)
        require(abs((stamp(rows[0]['Frame']['Utc'])-observed_clock).total_seconds())<=.1
            and abs(observed_clock.timestamp()*1000-value['ObservedUtcMs'])<=100,
            'marker original receive clock differs from whole frame')
    values=counts(observed,markers)
    require(values==(snapshot['First'],snapshot['Second']) and snapshot['SourceKey']==(observed[0]['SourceKey'] if observed else 0),
        'snapshot combined count/source differs')
    return observed

def exact_consumption(whole,actor,before,request,accepted,ended,frequency):
    """Each dispatched instance must retire once; later regrant is separate."""
    def utc(at): return stamp(request['Utc'])+dt.timedelta(seconds=(at-request['At'])/frequency)
    removals=[]; regrants=[]
    for marker in before:
        matching=[]; adds=[]
        for frame in whole:
            if frame['Character']!=actor or not stamp(request['Utc'])-dt.timedelta(milliseconds=1)<=stamp(frame['Utc'])<=utc(ended): continue
            raw=bytes.fromhex(frame['Hex'])
            if frame['Id'] not in (17501,28356) or u32(raw,2)!=actor or u32(raw,6)!=marker['Effect']: continue
            value=decode_marker(raw,frame['Id'])
            if frame['Id']==28356 and value['SourceKey']==marker['SourceKey'] and value['Group']==marker['Group']:
                matching.append(frame)
            elif frame['Id']==17501: adds.append(frame)
        require(len(matching)==1,'not exactly one actual removal of the dispatched owned marker')
        require(stamp(matching[0]['Utc'])<stamp(marker['ExpiresUtc'])-dt.timedelta(milliseconds=100),
            'marker removal could be natural expiry; consumption is unproven')
        require(all(stamp(v['Utc'])>=stamp(matching[0]['Utc']) for v in adds),
            'marker was modified before its exact consumption')
        removals.append(matching[0]); regrants.extend(adds)
    require(before,'empty resource combination cannot prove release consumption')
    return {'Removals':removals,'SeparateLaterAdds':regrants,
        'Boundary':'Exact dispatched source consumption only; any later grant is retained separately.'}

def render(root,catalog_path,inventory_path,choice,date,frequency,output_path,tools):
    from review_dedicated_skill_release import native_rank
    from skill_release_lance_paired_marker_catalog import qualify_family,qualify_choice
    require(type(frequency) is int and frequency>0 and re.fullmatch(r'\d{4}-\d{2}-\d{2}',date),
        'actual QPC and explicit UTC+8 date required')
    catalog,docs,base,inventory,paths=common.collect(root,catalog_path,inventory_path,
        catalog_kind=CATALOG_KIND,binary_directory='lance-paired-marker-catalog-binaries')
    data,wrapper,setup,source,whole=(docs[k] for k in ('Input','Wrapper','Setup','Sources','Whole'))
    require(base.relative_to(root).parts[:3]==('work','logs',date.replace('-',''))
        and base.name.startswith('skill-release-'),'original date/path differs')
    require(wrapper['ExitCode']==0 and setup['Persistent'] is True and setup['Retained'] is True
        and len(setup['Members'])==1,'one terminal real retained run required')
    actor=setup['Members'][0]['Id']; profile=source['Profile']; branch=profile['WeaponExpert']['SelectedBranch']
    profile_keys={'Level','ClassMask','AdventureRoadNodes','WeaponExpert'}
    require(set(profile)==profile_keys and {k:data['Profile'].get(k) for k in profile_keys}==profile,
        'complete Profile differs from the existing four-field authoritative source projection')
    require(profile['ClassMask']==16384 and branch==wrapper['Branch']==data['Branch']
        and data['Character']==actor and data['RequestedChoice']==choice
        and data['Kind']=='remaining-lance-paired-marker-choice' and data['Reason'] is None
        and data['Status']=='paired-choice-observed-pending-independent-review'
        and data['DroppedMarkerFrames']==0,'different owner/profile/branch/choice or incomplete/error input')
    require(all(setup[k]==inventory[k]==catalog[k] for k in ('GameSha256','PackageIndexSha256')),
        'current client/resource identity differs')
    static=read(path_at(root,inventory['TierContextSource']['CatalogEvidence']))
    infos={v['Name']:v for v in catalog['SourceInfo']}; static_infos={v['Name']:v for v in static['SourceInfo']}
    require(all(infos[n]==static_infos[n] for n in ('C_Spell.ini','C_SpellFormula.ini','C_Enchant.ini')),
        'current canonical provenance differs from source inventory')
    family=qualify_family(catalog); controller=data['Controller']; cid=controller['Skill']
    control=next((v for v in family['Controllers'] if v['Controller']==cid),None)
    require(control is not None,'actual controller has no complete current family')
    selected=qualify_choice(family,cid,choice); markers=selected['Markers']
    casts={v['Skill']:v for v in catalog['CastDefinitions']}
    rows={v['ClientId']:v for v in catalog['FamilyRows']}
    require(data['ChoiceDefinition']['SkillId']==choice and data['CastDefinition']==casts[choice]['Definition']
        and data['ChoiceDefinition']['Source']['RawFields']==rows[choice]['RawFields']
        and controller['Choices']==control['Choices']
        and controller['Definition']==next(v for v in source['Skills'] if v['SkillId']==cid)
        and controller['Definition']['Source']['RawFields']==rows[cid]['RawFields']
        and controller['Variables']==rows[cid]['Variables'],'current actual controller/child raw definitions differ')
    qualification=controller_qualification(inventory,source,cid,control['Choices'],root)
    execution=data['ExecutionInput']; request=execution['Inputs'][0]
    own=[v for v in whole if v['Character']==actor]
    rank,registration=native_rank(own,cid,request['Utc'])
    require(rank>0 and rank==controller['ActualRegisteredRank'] and registration['Id']==61419,
        'actual positive current controller registration missing')
    local=[v for v in controller['NativeRegistrationFrames'] if v['At']<=request['At']
        and v['Opcode']==61419 and common.positive_registration(bytes.fromhex(v['Hex']),cid,rank)]
    require(local,'controller registration not observed by this connection')
    registration_local=max(local,key=lambda v:v['At'])
    require(any(v['Id']==61419 and v['Hex'].upper()==registration_local['Hex'].upper()
        and abs((stamp(v['Utc'])-stamp(request['Utc'])).total_seconds()
            -(registration_local['At']-request['At'])/frequency)<=.1 for v in own),
        'local controller rank frame lacks exact whole-stream original')
    actual_controls=[]
    for candidate in family['Controllers']:
        if choice not in candidate['Choices']: continue
        candidate_rank,_=native_rank(own,candidate['Controller'],request['Utc'])
        if candidate_rank<=0: continue
        try: controller_qualification(inventory,source,candidate['Controller'],candidate['Choices'],root)
        except ValueError: continue
        actual_controls.append(candidate['Controller'])
    require(actual_controls==[cid],'not one current-branch legally registered resource controller')
    child_rank,_=native_rank(own,choice,request['Utc'])
    require(child_rank==0 and execution['Plan']==data['Plan'] and data['Plan']['NativeRegisteredValue']==0
        and data['Plan']['Skill']==choice and data['Plan']['Requested'] is True
        and execution['Plan']['InputKind']=='ordinary','temporary child has a fabricated permanent rank/plan')
    for frame in own:
        if frame['Id']==61419:
            require(not common.positive_registration(bytes.fromhex(frame['Hex']),choice,1)
                and all(u16(bytes.fromhex(frame['Hex']),n+2)==0 for n in range(4,len(bytes.fromhex(frame['Hex'])),4)
                    if u16(bytes.fromhex(frame['Hex']),n)==choice),'child was permanently registered during this run')
    items={v['Label']:v for v in catalog['Executions']}
    require(len(items)==len(catalog['Executions'])==len(data['Preparations'])+1
        and set(items)=={'Execution'}|{'Preparation'+str(n) for n in range(len(data['Preparations']))},
        'all real inputs need exact one current source/timing Catalog')
    effects={v['Effect']:v for v in catalog['Effects']}
    require(len(effects)==len(catalog['Effects']),'duplicate current effect programs')
    def signature(state): return [(v['Effect'],v['SourceKey'],v['Stacks'],v['Frame']['Hex']) for v in state]
    initial=snapshot_binding(data['InitialMarkers'],whole,actor,markers,request,frequency)
    previous=initial; preparations=[]
    for n,item in enumerate(data['Preparations']):
        definition=item['GeneratorDefinition']; native=item['NativeInput']; gid=definition['SkillId']
        row=next((v for v in selected['Producers'] if v['Skill']==gid),None)
        require(row is not None and definition['ClassMask']==16384 and definition['Targeting']['TargetMode']==4
            and item['GeneratorVariables']==rows[gid]['Variables']
            and item['GeneratorCastDefinition']==casts[gid]['Definition']
            and native['Plan']['Recovery'] is False,'not a current ordinary natural paired producer')
        grank,gregistration=native_rank(own,gid,native['Inputs'][0]['Utc'])
        require(grank>0 and native['Plan']['NativeRegisteredValue']==grank,'natural producer has no actual positive registration')
        gqualification=native_qualification(inventory,source,gid,root)
        audited=common.audit_input(native,definition,items['Preparation'+str(n)],whole,actor,grank,gid,
            wrapper,frequency,date,effects)
        before=snapshot_binding(item['Before'],whole,actor,markers,request,frequency)
        after=snapshot_binding(item['After'],whole,actor,markers,request,frequency)
        require(signature(before)==signature(previous),'unaccounted marker change before natural preparation')
        before_counts=counts(before,markers); expected=list(before_counts)
        selected_index=0 if row['Markers']['FirstDurationTenths']>0 else 1; opposite=1-selected_index
        if sum(expected)>=markers['Capacity']:
            require(expected[opposite]>0,'natural input had no room or opposite layer to replace')
            expected[opposite]-=1
        expected[selected_index]+=1
        require(tuple(expected)==counts(after,markers),'natural producer did not produce the exact public capacity transition')
        gained=next(v for v in after if v['Effect']==(markers['FirstEffect'],markers['SecondEffect'])[selected_index])
        duration=row['Markers']['FirstDurationTenths'] if selected_index==0 else row['Markers']['SecondDurationTenths']
        require(stamp(gained['Frame']['Utc'])>=stamp(native['Inputs'][0]['Utc'])-dt.timedelta(milliseconds=1)
            and 0<gained['DurationMilliseconds']<=duration*100,'natural marker lacks exact finite post-input grant')
        preparations.append({'Skill':gid,'Registration':gregistration,'SourceQualification':gqualification,
            'Input':audited,'Before':before,'After':after,'ExpectedCounts':expected})
        previous=after
    entitlement=data['ExecutionQualification']
    require(entitlement['Controller']==cid and entitlement['ActualRank']==rank and entitlement['Choice']==choice
        and entitlement['Branch']==branch and entitlement['Profile']==data['Profile']
        and entitlement['NoPersistentRegistrationAdded'] is True,'temporary qualification owner/source differs')
    before=snapshot_binding(entitlement['BeforeDispatch'],whole,actor,markers,request,frequency)
    require(signature(before)==signature(previous) and counts(before,markers)==(selected['FirstRequired'],selected['SecondRequired']),
        'exact current dispatch marker combination is unproven')
    temporary=execution['TemporaryExecutionQualification']
    require(temporary['BookQueue'] is None and temporary['PairedMarkers']==entitlement
        and temporary['Kind']=='lance-paired-markers' and temporary['Controller']==cid
        and temporary['ActualRank']==rank and temporary['ExecutionSkill']==choice
        and temporary['NoPersistentRegistrationAdded'] is True,'mixed or wrong temporary capability')
    checks=execution['TemporaryQualificationChecks']
    require([v['Stage'] for v in checks]==['prepare','after-waits','before-send']
        and [v['At'] for v in checks]==sorted(v['At'] for v in checks)
        and len({v['At'] for v in checks})==3
        and all(checks[n]['PairedMarkers']['CapturedTimestamp']>checks[n-1]['At'] for n in (1,2))
        and checks[-1]['At']<=request['At'],'three exact dispatch qualification stages missing')
    for check in checks:
        require(check['Kind']=='lance-paired-markers' and check['Controller']==cid
            and check['ControllerRegistered']==rank and check['ExecutionSkill']==choice
            and check['ChildRegistered']==0 and check['BookQueue'] is None
            and check['PairedMarkers']['CapturedTimestamp']<=check['At']
            and check['At']-check['PairedMarkers']['CapturedTimestamp']<=frequency/10
            and abs((stamp(request['Utc']).timestamp()*1000+(check['At']-request['At'])*1000/frequency)-check['UtcMs'])<=100,
            'temporary qualification stage has wrong registration/family/clock')
        actual=snapshot_binding(check['PairedMarkers'],whole,actor,markers,request,frequency)
        stage_clock=stamp(request['Utc'])+dt.timedelta(seconds=(check['At']-request['At'])/frequency)
        stage_actual=marker_state(whole,actor,{markers['FirstEffect'],markers['SecondEffect']},stage_clock)
        require(signature(actual)==signature(before)
            and signature(stage_actual)==signature(before)
            and all(v['ExpiresUtcMs']>check['UtcMs'] for v in check['PairedMarkers']['Markers']),
            'temporary marker changed or expired while waiting/positioning')
    child_audit=common.audit_input(execution,data['ChoiceDefinition'],items['Execution'],whole,actor,rank,cid,
        wrapper,frequency,date,effects)
    actual_dispatch=marker_state(whole,actor,{markers['FirstEffect'],markers['SecondEffect']},stamp(request['Utc'])-dt.timedelta(milliseconds=1))
    require(signature(actual_dispatch)==signature(before),'latest whole-stream resource differs immediately before request')
    consumption=exact_consumption(whole,actor,before,request,child_audit['Accepted'],child_audit['EndedAt'],frequency)
    after=snapshot_binding(data['After'],whole,actor,markers,request,frequency)
    release,admission=docs['Release'],docs['Admission']
    require(release['Confirmed'] is True and release['Retained'] is True and release['Owner']['OwnerPresent'] is False
        and release['Owner']['LeaseUntilUtcMs']==0 and admission['Before']['OwnerPresent'] is False
        and admission['After']['OwnerPresent'] is True
        and release['Owner']['OwnerEpoch']==admission['After']['OwnerEpoch']==admission['Before']['OwnerEpoch']+1,
        'normal exact-epoch retained Confirmed owner release missing')
    lines=[]
    for entry in wrapper['Appends']:
        if entry['File'].endswith('.log'): lines.extend((base/entry['File']).read_text(encoding='utf-8-sig').splitlines())
    errors=[v for v in lines if re.search(r'faulted|exception|degraded|unresolved|reject|refus|aborted|consumer-unavailable|unqualified',v,re.I)]
    require(not errors,'whole actual Map append contains unresolved failure: '+str(errors[:3]))
    folder=checked_tools(root,tools)
    require(catalog['HelperSha256']==digest(folder/'export_lance_paired_marker_acceptance_catalog.ps1'),
        'actual Catalog helper differs from frozen dependency')
    for entry in tools['Sources']: paths.add(bound(root,{'Path':entry['FrozenSource'],'Sha256':entry['Sha256']}))
    hashes={p.relative_to(root).as_posix():digest(p) for p in sorted(paths)}
    record={'ClassMask':16384,'Branch':branch,'SkillId':choice,'Status':'已通过','Counted':True,
        'Batch':base.name,'VerifiedAt':date,'InputKind':'paired-marker-resource-choice','ReviewKind':KIND,
        'PairedMarkerChoice':{'Controller':cid,'ActualControllerRank':rank,'Choice':choice,'PermanentChildRank':0,
            'ControllerQualification':qualification,'TemporaryOnly':True,'FirstRequired':selected['FirstRequired'],
            'SecondRequired':selected['SecondRequired']},
        'EffectStatus':f"真实双印记{selected['FirstRequired']}+{selected['SecondRequired']}，自然准备{len(preparations)}次；选择子技实际接纳/完整End及精确源消费通过。",
        'Issue':'临时选择资格来自本分支真实正登记控制器；子技能永久登记0。完整伤害/恢复、全部Buff寿命、返印机制、官服算法与图形界面另验。',
        'Facts':{name:True for name in FACTS},'Evidence':list(hashes)+[output_path.resolve().relative_to(root).as_posix()]}
    audit={'Character':actor,'Branch':branch,'Family':family,'SelectedChoice':selected,
        'ControllerRegistration':registration,'ControllerRegistrationLocal':registration_local,
        'ControllerQualification':qualification,'InitialMarkers':initial,'NaturalPreparations':preparations,
        'BeforeDispatch':before,'QualificationChecks':checks,'ActualExecution':child_audit,
        'Consumption':consumption,'After':after,'Release':release,
        'Boundary':'Exact current temporary source and actual choice release only; existing local resource-phase policy remains local.'}
    return {'SchemaVersion':1,'Kind':KIND,'ReviewKind':KIND,'QpcFrequency':frequency,
        'PairedMarkerChoiceContract':{'Inventory':binding(root,inventory_path),'Catalog':binding(root,catalog_path),
            'Choice':choice,'LogDate':date,'ReviewTools':tools},'OriginalHashes':hashes,'Audit':audit,'Records':[record]}

def inspect_review(root,review_path,review,row,inventory):
    require(review.get('SchemaVersion')==1 and review.get('Kind')==review.get('ReviewKind')==row.get('ReviewKind')==KIND,
        'explicit paired-marker capability required')
    require(len(review['Records'])==1 and {k:v for k,v in row.items() if k not in ('Review','EvidenceHashes')}==review['Records'][0],
        'stored record differs from independently replayed original')
    contract=review['PairedMarkerChoiceContract']; folder=checked_tools(root,contract['ReviewTools'])
    require(read(bound(root,contract['Inventory']))==inventory,'different current inventory')
    require(set(row['Evidence'])==set(review['OriginalHashes'])|{review_path.relative_to(root).as_posix()},
        'incomplete original evidence closure')
    for value,expected in review['OriginalHashes'].items():
        require(digest(path_at(root,value))==expected,'original changed: '+value)
    return folder

def validate_record(row,known,saved,root):
    root=Path(root).resolve(); inventory=getattr(known,'inventory',None)
    require(inventory is not None,'current inventory required')
    if saved: review_path=bound(root,row['Review']); review=read(review_path)
    else:
        pending=getattr(known,'pending_review',None)
        require(pending is not None,'formal pending review required; facts cannot self-certify')
        review_path,review=pending; review_path=Path(review_path).resolve()
        require(read(review_path)==review,'pending review changed')
    folder=inspect_review(root,review_path,review,row,inventory); expected=digest(review_path)
    run=subprocess.run([sys.executable,'-I','-B',str(folder/Path(__file__).name),'--worker',str(root),str(review_path),expected],
        cwd=root,capture_output=True,text=True,encoding='utf-8',timeout=90)
    require(run.returncode==0,'isolated frozen raw replay rejected: '+run.stderr[-2500:])
    require(json.loads(run.stdout)=={'Kind':KIND,'RawReplay':True,'SkillId':row['SkillId']},'raw replay result differs')
    require(digest(review_path)==expected,'formal changed during raw replay')

def capture_source_scope(view,ledger):
    latest={f"{r['ClassMask']}:{r['Branch']}:{r['SkillId']}":r for r in ledger['Records']}
    selected={k:r for k,r in latest.items() if r.get('ReviewKind')==KIND}
    require(all(r['Status']=='已通过' and r['Counted'] is True for r in selected.values()),
        'only independently passed paired choices have this source overlay')
    originals={r['Key']:copy.deepcopy(r) for r in view['Skills'] if r['Key'] in selected}
    require(set(originals)==set(selected) and all(r['Status']=='已通过' for r in originals.values()),
        'reviewed paired choice is missing from the original current view')
    return originals

def apply_source_overlay(view,ledger,inventory_path,tail_path,root,originals):
    """Compose a strict temporary family after existing permanent-source scopes.

    The unchanged historical qualifier intentionally does not recognize these
    unlearned children. Only the new cold-replayed typed records enter this
    versioned scope, with their current actual controller checked again here.
    """
    from skill_release_source_policy import load_policy,_actual_source
    from skill_release_lance_paired_marker_catalog import qualify_family
    policy,current,_=load_policy(tail_path,inventory_path,ledger,root)
    inventory=read(inventory_path)
    export=read(bound(root,policy['CurrentExport']))
    current_infos={v['Name']:v for v in export['SourceInfo']}
    latest={f"{r['ClassMask']}:{r['Branch']}:{r['SkillId']}":r for r in ledger['Records']}
    details=[]
    for key,original in originals.items():
        row=latest[key]
        require(row.get('ReviewKind')==KIND and row['Status']=='已通过' and row['Counted'] is True,
            'paired source scope contains another record type')
        review_path=bound(root,row['Review']); review=read(review_path)
        contract=review['PairedMarkerChoiceContract']
        require(read(bound(root,contract['Inventory']))==inventory,'source overlay inventory differs')
        inspect_review(root,review_path,review,row,inventory)
        catalog=read(bound(root,contract['Catalog'])); family=qualify_family(catalog)
        infos={v['Name']:v for v in catalog['SourceInfo']}
        require(all(infos[n]==current_infos[n] for n in ('C_Spell.ini','C_SpellFormula.ini','C_Enchant.ini')),
            'temporary source raw tables differ from the actual current policy')
        source,source_binding=_actual_source(row,root)
        cid=row['PairedMarkerChoice']['Controller']
        controls=[v for v in family['Controllers'] if v['Controller']==cid and row['SkillId'] in v['Choices']]
        require(len(controls)==1,'current controller no longer qualifies this exact child')
        qualification=controller_qualification(inventory,source,cid,controls[0]['Choices'],root)
        require(qualification==row['PairedMarkerChoice']['ControllerQualification'],
            'saved exact controller source qualification differs')
        level=qualification['ActualExpertLevel']
        ranges=[v for v in current['Ranges'].values() if v['OwnerClassMask']==row['ClassMask']
            and v['Branch']==row['Branch'] and v['FromLevel']<=level<=v['ToLevel']]
        require(len(ranges)==1 and ranges[0]['DefinitionRoots']==qualification['SelectedRange']['DefinitionRoots']
            and cid in ranges[0]['EffectiveRegistrationCandidates']
            and cid not in {v['From'] for v in ranges[0]['Swaps']},
            'actual current interval no longer registers the real controller')
        details.append({'Key':key,'Status':'qualified-current-paired-marker-source',
            'ActualCharacterLevel':qualification['ActualCharacterLevel'],'ActualExpertLevel':level,
            'RangeId':ranges[0]['RangeId'],'SourceSnapshot':source_binding,'NativeReview':row['Review'],
            'Catalog':contract['Catalog'],'Controller':cid,'ChildPermanentRegistration':0,
            'Boundary':'Only this raw-replayed temporary resource family; no child learned grant or ordinary source promotion.'})
    require({v['Key'] for v in details}==set(originals),'incomplete temporary source scope')
    view['Skills']=[copy.deepcopy(originals.get(v['Key'],v)) for v in view['Skills']]
    entries={v['Key']:v for v in view.get('CurrentQualification',[])}
    for entry in details: entries[entry['Key']]=entry
    order={v['Key']:n for n,v in enumerate(view['Skills'])}
    view['CurrentQualification']=sorted(entries.values(),key=lambda v:order[v['Key']])
    view['SourcePolicyChanges']=[v for v in view.get('SourcePolicyChanges',[]) if v['Key'] not in originals]
    for summary in view['Summary']:
        rows=[r for r in view['Skills'] if r['ClassMask']==summary['ClassMask']]
        counted=[r for r in rows if r['Counted']]; values=Counter(r['Status'] for r in counted)
        summary.update(InputContexts=len(counted),Passed=values['已通过'],Failed=values['失败'],
            Pending=values['待验']+values['待复验'])
    implementation=Path(__file__).resolve(); tag=digest(implementation)
    frozen=root/'work/tmp/paired-marker-source-qualifiers'/tag/implementation.name
    frozen.parent.mkdir(parents=True,exist_ok=True)
    if not frozen.exists():
        with frozen.open('xb') as stream: stream.write(implementation.read_bytes())
    require(digest(frozen)==tag,'source qualifier changed during freezing')
    declaration={'SchemaVersion':1,'Kind':'current-paired-marker-choice-source-policy',
        'PolicyVersion':'actual-controller-paired-markers-v1','Implementation':binding(root,frozen),
        'TailPolicy':binding(root,tail_path),'Qualifications':details,
        'Boundary':'Versioned temporary-source composition. Existing permanent/actual-level/Road/selector source policy inputs and all historical records remain unchanged.'}
    view['PairedMarkerChoiceSourcePolicy']=declaration
    return declaration

def worker(root,review_path,expected):
    root,review_path=Path(root).resolve(),Path(review_path).resolve()
    require(digest(review_path)==expected,'formal changed before replay')
    review=read(review_path); contract=review['PairedMarkerChoiceContract']
    folder=checked_tools(root,contract['ReviewTools'])
    require(Path(__file__).resolve().parent==folder,'worker must execute frozen module')
    sys.path.insert(0,str(folder))
    import review_dedicated_skill_release as dedicated
    dedicated.ROOT=root
    inventory_path=bound(root,contract['Inventory']); catalog_path=bound(root,contract['Catalog'])
    inspect_review(root,review_path,review,review['Records'][0],read(inventory_path))
    actual=render(root,catalog_path,inventory_path,contract['Choice'],contract['LogDate'],review['QpcFrequency'],review_path,contract['ReviewTools'])
    require(actual==review,'formal differs from complete frozen raw replay')
    require(digest(review_path)==expected,'formal changed during replay')
    print(json.dumps({'Kind':KIND,'RawReplay':True,'SkillId':contract['Choice']}))

if __name__=='__main__':
    require(len(sys.argv)==5 and sys.argv[1]=='--worker','isolated worker only')
    worker(sys.argv[2],sys.argv[3],sys.argv[4])
