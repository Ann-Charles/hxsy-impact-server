"""Closed, source-bound linked-self Buff evidence; never a learned child grant.

The first capability admits deterministic self children, stack predicates and
explicit removals. Unknown event/periodic/world commands remain diagnostics.
An observed Buff proves its instance, not the attribute formula behind it.
"""
from collections import Counter
import copy
import datetime as dt
from decimal import Decimal
import hashlib
import json
from pathlib import Path
import re
import struct
import subprocess
import sys

sys.path.insert(0,str(Path(__file__).resolve().parent))
import skill_release_book_queue_control as common
from skill_release_tiers import native_qualification, linked_qualification

KIND='typed-linked-self-effect'
CATALOG_KIND='current-explicit-linked-self-effect'
ROOT=Path(__file__).resolve().parents[2]
TOOL_NAMES=('skill_release_linked_self_effect.py','review_linked_self_effect_skill_release.py',
    'export_linked_self_effect_acceptance_catalog.ps1','skill_release_book_queue_control.py',
    'review_book_queue_control_skill_release.py','skill_release_tiers.py',
    'review_native_skill_release.py','review_dedicated_skill_release.py',
    'export_book_queue_control_acceptance_catalog.ps1')
FACTS=('LegalSource','ParentLegalExecutionQualification','Accepted',
    'ActionOrQualifiedActionlessEffect','FullObservation','NoUnexpectedFailureOrCancellation',
    'ActualConfirmedRelease','CurrentLinkedSelfEffectFamilyQualified','ExactTriggeredSelfEffect',
    'ActualConditionSourcesQualified','ExactRequiredOwnedEffectConsumption',
    'NoPersistentChildRegistrationAdded','NoDirectChildRequest','WholeLocalFrameBijection')
read,digest,path_at=common.read,common.digest,common.path_at
binding,bound,write_new,stamp=common.binding,common.bound,common.write_new,common.stamp
u16,u32=common.u16,common.u32


def require(value,reason):
    if not value: raise ValueError('Linked-self effect: '+reason)


def tool_tag(rows):
    require(len(rows)==len(TOOL_NAMES) and {v['OriginalSource'] for v in rows}
        =={'scripts/dev/'+n for n in TOOL_NAMES},'complete unique tool closure required')
    return hashlib.sha256('\n'.join(v['OriginalSource']+':'+v['Sha256']
        for v in sorted(rows,key=lambda v:v['OriginalSource'])).encode()).hexdigest()


def freeze(root):
    source=Path(__file__).resolve().parent
    rows=[{'OriginalSource':'scripts/dev/'+n,'Sha256':digest(source/n)} for n in TOOL_NAMES]
    tag=tool_tag(rows); folder=root/'work/tmp/linked-self-effect-review-tools'/tag
    folder.mkdir(parents=True,exist_ok=True)
    for row in rows:
        name=Path(row['OriginalSource']).name; target=folder/name
        if not target.exists():
            with target.open('xb') as stream: stream.write((source/name).read_bytes())
        require(digest(target)==row['Sha256'],'frozen dependency changed')
        row['FrozenSource']=target.relative_to(root).as_posix()
    return {'ToolsetSha256':tag,'Sources':rows}


def checked_tools(root,tools):
    tag=tool_tag(tools['Sources']); require(tag==tools['ToolsetSha256'],'tool tag differs')
    folder=root/'work/tmp/linked-self-effect-review-tools'/tag
    for row in tools['Sources']:
        p=bound(root,{'Path':row['FrozenSource'],'Sha256':row['Sha256']})
        require(p.parent==folder and p.name==Path(row['OriginalSource']).name,'frozen tool location differs')
    return folder


def native_input(document):
    return document.get('ExecutionInput',document.get('NativeInput',document))


def values(program,name):
    rows=program[name]
    require(isinstance(rows,list),'compiled collection missing/'+name)
    require(all(isinstance(v,dict) and set(v)=={'RuntimeType','Value'} for v in rows),'compiled type identity missing/'+name)
    return [v['Value'] for v in rows]


def numeric(macro):
    raw=macro['RawParameters']; command=macro['Command']
    require(len(raw)==6 and command is not None and command['Kind']==macro['Kind'],'complete numeric macro required')
    p=[Decimal(v or '0') for v in raw]
    require(all(v.is_finite() and v==v.to_integral_value() for v in p)
        and command['Parameters']==[int(v) for v in p],'raw/compiled integral macro differs')
    return [int(v) for v in p]


def qualify_graph(catalog):
    """Reconstruct admitted raw commands; reject every unowned program phase."""
    child=catalog['Child']; raw=child['RawFields']
    require(len(raw)==87 and raw[0]==str(child['Skill']) and child['Kind'] in (2,18)
        and child['TargetMode']==1 and child['AreaShapeMode']==0 and raw[31] in ('','0')
        and raw[52]=='' and child['AdditionalRootEffects'] is None
        and child['Damage']['Attribute'] in range(8)
        and all(child['Damage'][n]==0 for n in ('AttackOffset','Damage','AttrPlus','AttrPlusRate'))
        and child['EffectIds'] and child['EffectIds']==[int(v) for v in raw[62].split(';')],
        'complete effect-only linked self shape differs')
    parent=catalog['Parent']['Definition']; link=parent['RawFields'][52].split('$')
    require(link==[str(child['Skill']),'1','0'] and child['Skill']!=parent['Skill']
        and child['FormulaKey']==parent['FormulaKey']>0,'exact parent link/inherited formula differs')
    effects={v['Effect']:v for v in catalog['Effects']}
    require(len(effects)==len(catalog['Effects']) and len(effects)<=256,'unique bounded complete graph required')
    compiled={}; visiting=set()
    def visit(effect,depth=0):
        require(effect in effects and depth<=32 and effect not in visiting,'missing/cyclic/deep effect graph')
        if effect in compiled: return
        visiting.add(effect); row=effects[effect]; d=row['Definition']; f=d['RawFields']; program=row['Program']
        require(row['GraphQualified'] is True and len(f)==63 and f[0]==str(effect)
            and d['EffectId']==effect and d['ClientKey']==str(effect)
            and d['Kind']==int(f[7] or 0) and d['Flags']==int(f[8] or 0)
            and d['PeriodTenths']==0 and d['CandidatePeriodTenths']==-1
            and d['ConflictGroup']==int(f[38] or 0) and d['MaximumStack']==1
            and d['MultipleSources'] is False and not d['EventMacroSlots'] and d['EventKind']==0
            and d['EventProbability']==0 and not values(program,'Gaps'),
            'complete nonperiodic single-stack source required/'+str(effect))
        # Public compiler qualification is necessary, but not permission to
        # silently drop a program property added later. Unknown properties fail.
        scalar={'DirectGaps','MacroDiagnostics','PreventRepeat','AttributeDamageRateLimit','AttributeAgainstTargetRateLimit','PassiveSourceLifecycle'}
        active={'Conditions','Once','Start','BasicAttributes'}
        for name,value in program.items():
            if name in scalar: continue
            if name in active: continue
            require(value is None or value==[],'unsupported compiled phase/'+name+'/'+str(effect))
        require(program['DirectGaps'] in (None,[]) and not program['PreventRepeat'],
            'direct gap/repeat policy requires its own owner')
        expected_macros=[]
        for slot in range(4):
            off=9+slot*7; kind=int(f[off] or 0)
            if kind:
                expected_macros.append((slot+1,kind,f[off+1:off+7]))
        require([(v['SourceSlot'],v['Kind'],v['RawParameters']) for v in d['Macros']]==expected_macros,
            'full original four macro slots differ')
        conditions=[]; once=[]; attributes=[]
        for m in d['Macros']:
            p=numeric(m); k=m['Kind']; slot=m['SourceSlot']
            if k in (3103,3104,3107):
                require(p[0]!=0 and all(v==0 for v in p[3:]) and 0<=p[1]<=32767 and 0<=p[2]<=32767,
                    'condition reference/bounds/control differs')
                lo,hi=p[1] or 1,p[2] or 1
                require(lo<=hi,'condition bounds inverted')
                conditions.append({'EffectId':abs(p[0]),'MinimumStack':lo,'MaximumStack':hi,
                    'RequirePresent':k!=3104,'SubjectCaster':k==3107 or p[0]<0,'ByType':False,'SubjectOwner':False})
            elif k in (7011,1082):
                if k==7011:
                    children=[v for v in p[:5] if v]
                    require(len(children)==1 and children[0]>0,'multi-choice/random child not owned by this capability')
                    duration=p[5]; chance=100; swap=False; zero=False; random=True
                else:
                    require(100<=p[0]<=32767 and p[1]>0 and p[3]!=2 and p[4] in (0,1) and p[5]==0,
                        'child probability/delayed/level controls unqualified')
                    children=[p[1]]; duration=p[2]; chance=p[0]; swap=p[3]!=0; zero=p[4]==1; random=False
                require(0<duration<=32767,'finite deterministic child lifetime required')
                once.append({'Type':'CandidateEffectChildCommand','Slot':slot,'ChildIds':children,
                    'DurationTenths':duration,'Probability':chance,'RandomChoice':random,
                    'SwapParticipants':swap,'ForceZeroLevel':zero,'AtCaster':False,'SaveSelfEffect':None})
                for target in children: visit(target,depth+1)
            elif k==1823:
                refs=[v for v in p if v]; require(refs,'empty removal vector')
                for at_caster in dict.fromkeys(v<0 for v in refs):
                    once.append({'Type':'CandidateEffectRemoveCommand','Slot':slot,
                        'EffectIds':[abs(v) for v in refs if (v<0)==at_caster],'AtCaster':at_caster})
            else:
                attributes.append(m)
        actual_once=program['Once']; require(len(actual_once)==len(once),'compiled ordered once count differs')
        for actual,expected in zip(actual_once,once):
            require(actual['RuntimeType']==expected['Type'],'compiled command kind differs')
            v=actual['Value']; fields={k:x for k,x in expected.items() if k!='Type'}
            require(all(v.get(k)==x for k,x in fields.items()) and v['SourceSlot']==fields['Slot'],
                'raw/compiled command controls differ')
        require(values(program,'Conditions')==conditions,'raw/compiled stack conditions differ')
        passive=program.get('PassiveSourceLifecycle')
        if passive is not None:
            # The common compiler also emits a *separate passive-source*
            # projection for ordinary1823 slots. Active spell application uses
            # the complete outer program, whose removal commands were checked
            # above. Authenticate that projection rather than dropping it or
            # executing its admission cleanup twice.
            require(d['Kind']==1,'unexpected passive projection source kind')
            selected=[m for m in d['Macros'] if m['Kind']==1823]
            require(selected and all(m['Kind'] not in (2302,7002) for m in d['Macros']),
                'unsupported passive projection slots')
            expected_definition=copy.deepcopy(d)
            expected_definition.update(Macros=selected,OrdinaryMacros=selected,EventMacros=[])
            require(passive['Definition']==expected_definition and passive['Once']==[
                {'SourceSlot':c['Slot']} for c in once if c['Type']=='CandidateEffectRemoveCommand'],
                'passive projection differs from exact source-owned removal slots')
            for name,value in passive.items():
                if name in ('Definition','Once'): continue
                require(value is None or value==[] or value=={} or value is False,
                    'unsupported passive projection phase/'+name)
        # Attribute leaves are compiled by the existing current Catalog. Their
        # exact raw macros must be retained. No numerical attribute assertion.
        require(values(program,'BasicAttributes')==attributes and not values(program,'Start'),
            'unowned attribute/element projection; exact BasicAttributes leaves required')
        compiled[effect]={'Definition':d,'Conditions':conditions,'Once':once,'Attributes':attributes}
        visiting.remove(effect)
    for effect in child['EffectIds']: visit(effect)
    return compiled


def decode_buff(frame):
    from review_native_skill_release import native_buff_source
    raw=bytes.fromhex(frame['Hex']); opcode=frame.get('Opcode',frame.get('Id'))
    require(opcode in (17501,28356) and u16(raw)==opcode,'exact Buff opcode required')
    value=native_buff_source(raw,opcode)
    require(value['SourceKey']>0 and value['Group']==0,'positive native source/group0 required')
    if opcode==17501:
        require(len(raw)==34,'ordinary full34 Buff required')
        ttl=struct.unpack_from('<i',raw,10)[0]
        require(ttl==-2 or ttl>0,'invalid Buff TTL')
        value.update(Stacks=u16(raw,15),Level=u16(raw,21),Period=u16(raw,23),TtlTenths=ttl)
    return value


def state_before(whole,actor,when):
    active={}; previous=None
    for f in whole:
        if f['Character']!=actor: continue
        clock=stamp(f['Utc']); require(previous is None or clock>=previous,'whole actor clocks moved backwards'); previous=clock
        if clock>=when: continue
        raw=bytes.fromhex(f['Hex']); require(u16(raw)==f['Id'],'whole opcode differs')
        if f['Id'] in (17501,28356) and u32(raw,2)==actor:
            value=decode_buff(f); key=(value['Effect'],value['SourceKey'],value['Group'])
            if f['Id']==28356: active.pop(key,None)
            else: active[key]={**value,'Frame':f,'ExpiresUtc':None if value['TtlTenths']==-2 else
                (clock+dt.timedelta(milliseconds=value['TtlTenths']*100)).isoformat()}
        elif f['Id']==34024 and len(raw)>=6 and u32(raw,2)==actor: active.clear()
    return {k:v for k,v in active.items() if v['ExpiresUtc'] is None or stamp(v['ExpiresUtc'])>when}


def passive_sources(catalog,source,graph):
    profile=source['Profile']; data=catalog['ConditionSources']
    require(data['Complete'] is True and catalog['Profile']==profile,'actual passive Profile differs')
    mask=profile['ClassMask']; require(mask>0 and mask&(mask-1)==0,'one actual profession required')
    rows={v['ClientId']:v for v in data['RoadRows']}; roots=set()
    first=(mask.bit_length()-1)*9+1
    for position in profile['AdventureRoadNodes']:
        row=rows.get(first+position//9)
        require(row is not None and row['SourceTable']=='C_AdventureRoad.ini' and len(row['RawFields'])==11,
            'selected saved Road node lacks exact current row')
        f=row['RawFields']; require(f[0]==str(row['ClientId']),'Road row original identity differs')
        roots.update(int(v) for v in f[position%9+2].split(';') if v)
    expert=profile['WeaponExpert']; side=expert['SelectedBranch']; branches=expert['Weapons'][str(mask)]
    require(side in (0,1) and len(branches)==2,'actual expert branch missing')
    level=branches[side]['Level']; allocated=branches[side]['Allocation']
    for row in data['ExpertRows']:
        f=row['RawFields']; require(len(f)==18 and f[0]==str(row['ClientId']),'Expert full raw row identity differs')
        if int(f[1] or 0)==mask and int(f[2])==side:
            for lane in f[5:8]:
                tiers=[(int(v.split('$')[1]),[int(x) for x in v.split('$')[0].split(':')]) for v in lane.split(';') if v]
                selected=next((ids for hi,ids in sorted(tiers) if level<=hi),[]); roots.update(selected)
        elif int(f[2])==-1 and str(row['ClientId']) in allocated and allocated[str(row['ClientId'])]>0:
            roots.add(int(f[8] or 0))
    projections=data['Road']['ActiveSources']+data['Expert']['Sources']
    require(all(v.get('Diagnostics') in (None,[]) for v in projections),'passive projection diagnostics')
    contributions=[(v['Source'],c) for v in projections for c in v['Contributions'] if c['EffectId']!=0]
    markers=data['PassiveMarkers']; require(len(markers)==len(contributions),'incomplete passive marker projection')
    relevant={c['EffectId'] for node in graph.values() for c in node['Conditions']}; result={}
    for marker,(owner,contribution) in zip(markers,contributions):
        effect=marker['EffectId']
        require(marker['Source']==owner and marker['Contribution']==contribution and owner['Kind']==3
            and marker['Stack']==1,'passive marker differs from full actual public projection')
        if effect in relevant:
            require(effect in roots,'condition passive marker lacks selected raw root ownership')
            result.setdefault(effect,[]).append(marker)
    return result


def simulate(graph,roots,passive,before,rank,root_duration):
    """All conditions use staged known state; wire order is handled separately."""
    state={effect:sum(v['Stacks'] for v in before.values() if v['Effect']==effect)
        for effect in {v['Effect'] for v in before.values()}}
    for effect in passive: state.setdefault(effect,1)
    operations=[]; conditions=[]; leaves=[]
    def apply(effect,duration,level,path):
        require(effect not in path and len(path)<32,'causal graph cycle/depth')
        node=graph[effect]; outcomes=[]
        for c in node['Conditions']:
            count=state.get(c['EffectId'],0)
            present=c['MinimumStack']<=count<=c['MaximumStack']; ok=present if c['RequirePresent'] else not present
            outcomes.append({'Condition':c,'ActualStacks':count,'Satisfied':ok,
                'PassiveSources':passive.get(c['EffectId'],[])})
        conditions.append({'Effect':effect,'Outcomes':outcomes})
        if not all(v['Satisfied'] for v in outcomes): return
        # Zero-duration carriers may publish only a removal at the same tick.
        # Record them without treating a missed transient icon as missing leaf.
        state[effect]=1
        if not node['Once']:
            require(duration>0,'observable leaf requires a known finite lifetime')
            leaves.append({'Effect':effect,'DurationTenths':duration,'Level':level,'Stacks':1,
                'Period':65535,'Path':path+[effect],'Attributes':node['Attributes']})
        for command in node['Once']:
            if command['Type']=='CandidateEffectChildCommand':
                apply(command['ChildIds'][0],command['DurationTenths'],0 if command['ForceZeroLevel'] else level,path+[effect])
            else:
                for removed in command['EffectIds']:
                    state.pop(removed,None); operations.append({'Kind':'remove-all','Effect':removed,'By':effect})
        if duration==0: state.pop(effect,None)
    for effect in roots: apply(effect,root_duration,rank,[])
    require(leaves and len({v['Effect'] for v in leaves})==len(leaves),'no unique deterministic triggered leaf')
    return {'Conditions':conditions,'Operations':operations,'Leaves':leaves}


def inspect_equipment(root,catalog,source,actor,paths,request,ended_utc):
    docs=[]
    for name in ('EquipmentBefore','EquipmentAfter'):
        p=bound(root,catalog['Execution'][name]); paths.add(p); d=read(p); docs.append(d)
        require(d['Passed'] is True and d['ReadOnly'] is True and d['Retained'] is True
            and d['NativeSessionOpened'] is False and d['Identity']['Id']==actor
            and d['Identity']['ClassId']==source['Profile']['ClassMask'] and d['ArchiveConfirmed'] is True,
            'real read-only retained equipment inspector identity/Confirmed differs')
    before,after=docs
    require(stamp(before['Snapshot']['Utc'])<stamp(request['Utc'])<stamp(ended_utc)<stamp(after['Snapshot']['Utc']),
        'equipment inspections do not bracket this actual release')
    def equipment(d):
        return sorted([v['InstanceId'],v['CharacterId'],v['ContainerId'],v['Slot'],v['TemplateId'],v['Quantity']]
            for v in d['Snapshot']['Inventory']['Items'] if v['ContainerId']==1)
    require(equipment(before)==equipment(after) and any(v[3]==5 for v in equipment(before)),
        'equipped identity/template/slot changed or actual main weapon absent')
    for d in docs:
        p=d['Snapshot']['Profile']; actual=source['Profile']
        require(all(p[k]==actual[k] for k in ('ClassMask','Level','AdventureRoadNodes'))
            and p['WeaponExpert']['Weapons']==actual['WeaponExpert']['Weapons'],
            'saved Road/levels/allocation changed around actual run')
    return {'Before':catalog['Execution']['EquipmentBefore'],'After':catalog['Execution']['EquipmentAfter'],
        'EquippedItems':equipment(before),'Meaning':'No equipment swap; condition markers are separately source-qualified passive/native state, never inferred from item/class.'}


def parent_authority(root,catalog,docs,inventory,paths,frequency,date):
    from review_dedicated_skill_release import native_rank
    source,whole,wrapper=docs['Sources'],docs['Whole'],docs['Wrapper']; actor=docs['Setup']['Members'][0]['Id']
    original=native_input(docs['Input']); request=original['Inputs'][0]; skill=original['Plan']['Skill']
    p=bound(root,catalog['Execution']['ParentReview']); paths.add(p); review=read(p)
    require(len(review['Records'])==1,'one original independently passed parent required')
    row=review['Records'][0]
    require(row['Status']=='已通过' and row['Counted'] is True and row['SkillId']==skill
        and row['ClassMask']==source['Profile']['ClassMask'] and row['Branch']==source['Profile']['WeaponExpert']['SelectedBranch'],
        'parent original review identity/verdict differs')
    for name in ('Accepted','FullObservation','NoUnexpectedFailureOrCancellation','ActualConfirmedRelease'):
        require(row['Facts'].get(name) is True,'parent lacks independently accepted '+name)
    for value in row['Evidence']:
        evidence=path_at(root,value); paths.add(evidence); require(evidence.is_file(),'parent original evidence missing')
    actual_rank,registration=native_rank([v for v in whole if v['Character']==actor],skill,request['Utc'])
    timing_rank=original['ReleaseObservation']['Context']['ActualRank']; rank_source=original['ReleaseObservation']['Context']['RankSource']
    definition=catalog['Parent']['PlayerDefinition']
    if row.get('ReviewKind')=='typed-resonance-ordered-note-choice':
        contract=review['ResonanceChoiceContract']; tools=contract['ReviewTools']
        source_rows=tools['Sources']; module=[v for v in source_rows if Path(v['OriginalSource']).name=='skill_release_resonance_ordered_note_release.py']
        require(len(module)==1 and read(bound(root,contract['Inventory']))==inventory,
            'typed parent frozen independent authority unavailable')
        for v in source_rows: paths.add(bound(root,{'Path':v['FrozenSource'],'Sha256':v['Sha256']}))
        worker=bound(root,{'Path':module[0]['FrozenSource'],'Sha256':module[0]['Sha256']})
        run=subprocess.run([sys.executable,'-I','-B',str(worker),'--worker',str(root),str(p),digest(p)],
            cwd=root,capture_output=True,text=True,encoding='utf-8',timeout=120)
        require(run.returncode==0,'typed parent frozen authority rejected: '+run.stderr[-1500:])
        parent_catalog=read(bound(root,contract['Catalog'])); paths.add(bound(root,contract['Catalog']))
        require(parent_catalog['Bindings']['Input']==catalog['Bindings']['Input'] and actual_rank==0
            and original['Plan']['NativeRegisteredValue']==0 and row['Facts']['PositiveNativeRegistration'] is False
            and review['Audit']['ActualExecution']['Request']==request,'typed parent exact embedded ExecutionInput differs')
        authority={'Kind':'independently-accepted-temporary-parent','ParentReview':binding(root,p),
            'Contract':copy.deepcopy(contract),'Qualification':copy.deepcopy(review['Audit']['ControllerQualification']),
            'PositiveNativeRegistration':False,'PermanentParentRank':0,'RankSource':rank_source,'ActualRank':timing_rank}
    else:
        require(actual_rank==timing_rank>0 and rank_source==skill and original['Plan']['NativeRegisteredValue']==actual_rank
            and row['Facts'].get('PositiveNativeRegistration') is True,'real positive ordinary parent registration differs')
        qualification=native_qualification(inventory,source,skill,root)
        require(row.get('RegistrationQualification')==qualification and review['Audit']['Request']==request
            and review['Audit']['ActualEndAt']==original['ReleaseObservation']['EndedAt'],
            'ordinary parent review is not this full actual window/source')
        authority={'Kind':'independently-accepted-positive-parent','ParentReview':binding(root,p),
            'Qualification':qualification,'PositiveNativeRegistration':True,'PermanentParentRank':actual_rank,
            'RankSource':skill,'ActualRank':actual_rank,'Registration':registration}
    effects={v['Effect']:{'Gaps':values(v['Program'],'Gaps'),'Macros':[
        {'Kind':m['Kind'],'Parameters':m['Command']['Parameters'] if m['Command'] else None}
        for m in v['Definition']['Macros']]} for v in catalog['Effects']}
    actual=common.audit_input(original,definition,catalog['Parent'],whole,actor,timing_rank,rank_source,
        wrapper,frequency,date,effects)
    if authority['PositiveNativeRegistration']:
        require(review['Audit']['Accepted']==actual['Accepted'] and review['Audit']['Actions']==actual['Actions'],
            'ordinary parent independent action/cast differs')
    else:
        require(review['Audit']['ActualExecution']==actual,'typed parent full original execution differs')
    return authority,actual


def render(root,catalog_path,inventory_path,child,date,frequency,output_path,tools):
    from review_dedicated_skill_release import native_rank
    require(type(frequency) is int and frequency>0,'actual QPC required')
    catalog,docs,base,inventory,paths=common.collect(root,catalog_path,inventory_path,
        catalog_kind=CATALOG_KIND,binary_directory='linked-self-effect-catalog-binaries')
    wrapper,setup,source,whole=(docs[k] for k in ('Wrapper','Setup','Sources','Whole'))
    require(wrapper['ExitCode']==0 and setup['Persistent'] is True and setup['Retained'] is True
        and len(setup['Members'])==1,'one terminal real retained run required')
    actor=setup['Members'][0]['Id']; profile=source['Profile']; branch=profile['WeaponExpert']['SelectedBranch']
    require(child==catalog['Child']['Skill'] and catalog['Profile']==profile and wrapper['Branch']==branch
        and all(setup[k]==inventory[k]==catalog[k] for k in ('GameSha256','PackageIndexSha256')),
        'actual child/Profile/branch/current identity differs')
    static=read(path_at(root,inventory['TierContextSource']['CatalogEvidence']))
    infos={v['Name']:v for v in catalog['SourceInfo']}; static_infos={v['Name']:v for v in static['SourceInfo']}
    require(all(infos[n]==static_infos[n] for n in ('C_Spell.ini','C_SpellFormula.ini','C_Enchant.ini')),
        'current canonical source identity differs')
    request_path=bound(root,catalog['Request']); paths.add(request_path); request_doc=read(request_path)
    require(request_doc['Bindings']==catalog['Bindings'] and request_doc['Execution']==catalog['Execution']
        and request_doc['Profile']==profile and request_doc['ChildSkill']==child
        and request_doc['CoreSha256']==catalog['CoreSha256']==wrapper['Core'].lower(),
        'pure Catalog request/raw run identity differs')
    for name in ('CatalogHarness','CatalogExporter'):
        p=bound(root,catalog['Execution'][name]); paths.add(p)
    require(catalog['Execution']['CatalogHarness']['Sha256']==wrapper['Harness'].lower(),
        'pure Catalog was exported by a different actual harness')
    folder=checked_tools(root,tools)
    require(catalog['Execution']['CatalogExporter']['Sha256']==digest(folder/'export_linked_self_effect_acceptance_catalog.ps1'),
        'pure Catalog exporter differs from frozen tools')
    graph=qualify_graph(catalog); passive=passive_sources(catalog,source,graph)
    authority,actual=parent_authority(root,catalog,docs,inventory,paths,frequency,date)
    original=native_input(docs['Input']); request=actual['Request']; ended=actual['EndedAt']
    require(catalog['Parent']['Definition']['Skill']==original['Plan']['Skill'] and request_doc['Rank']==actual['Rank'],
        'wrong actual inherited rank/parent')
    if authority['PositiveNativeRegistration']:
        link=linked_qualification(inventory,source,actual['Skill'],child,root)
    else:
        from skill_release_tiers import tier_data
        data=tier_data(inventory,root); key=f'{profile["ClassMask"]}:{branch}:{child}'
        context=data['Linked'].get(key); q=authority['Qualification']
        require(context is not None and q['ClassMask']==profile['ClassMask'] and q['Branch']==branch,
            'typed parent actual controller/linked nomination missing')
        routes=[v for v in context['Sources'] if v['ParentSkillId']==actual['Skill']
            and v['SeedSkillId']==authority['RankSource'] and v['RangeId']==q['RangeId']]
        require(routes,'typed parent exact actual interval link missing')
        link={'SchemaVersion':1,'Source':copy.deepcopy(data['Source']),'Key':key,
            'ActualRegistration':q,'Routes':copy.deepcopy(routes),'TemporaryParentReview':authority['ParentReview'],
            'Boundary':'Typed temporary parent authority plus exact current selected controller/parent/child nomination; no parent or child learned grant.'}
    input_originals=[]
    def requests(value):
        if isinstance(value,dict):
            if isinstance(value.get('Inputs'),list):
                for item in value['Inputs']:
                    if isinstance(item,dict) and isinstance(item.get('Hex'),str):
                        raw=bytes.fromhex(item['Hex'])
                        if len(raw)==10 and u16(raw) in (59811,41097): yield item
            for item in value.values(): yield from requests(item)
        elif isinstance(value,list):
            for item in value: yield from requests(item)
    candidates=sorted({p for pattern in ('input*.json','ordered-input*.json','*choice*.json','*control*.json') for p in base.glob(pattern)})
    for p in candidates:
        inputs=list(requests(read(p))); paths.add(p)
        require(all(u16(bytes.fromhex(v['Hex']),2)!=child for v in inputs),'actual run includes a direct child request')
        input_originals.append({'Original':binding(root,p),'Requests':inputs})
    require(any(request in v['Requests'] for v in input_originals),'parent request missing from whole-run original input scan')
    own=[v for v in whole if v['Character']==actor]
    child_rank,_=native_rank(own,child,request['Utc']); require(child_rank==0,'linked child was permanently registered')
    for f in own:
        if f['Id']==61419:
            raw=bytes.fromhex(f['Hex']); require(len(raw)==4+u16(raw,2)*4,'complete native registration vector required')
            require(all(u16(raw,n+2)==0 for n in range(4,len(raw),4) if u16(raw,n)==child),
                'positive persistent child registration appeared')
    before=state_before(whole,actor,stamp(request['Utc']))
    observed=original['ReleaseObservation']['Context']['BuffSourcesBefore']
    expected_keys={(v['Actor'],v['Effect'],v['SourceKey']) for v in before.values()}
    require({(v['Actor'],v['Effect'],v['SourceKey']) for v in observed if v['Actor']==actor}==expected_keys,
        'full known native pre-state differs from original observer')
    fields=catalog['Child']['RootEffects']
    require(fields and fields['CandidateProbabilityPercent']==100
        and fields['CandidateDurationTenths']==int(catalog['Child']['RawFields'][64] or 0),
        'guaranteed exact root probability/duration source required')
    # Leaf durations inherited directly from a spell need a captured duration
    # owner, not a guessed zero. Explicit7011/1082 edges carry their own time.
    root_duration=fields['CandidateDurationTenths']
    if any(not graph[r]['Once'] for r in catalog['Child']['EffectIds']):
        require(False,'direct root leaf duration modifiers need an actual source-owned capture')
    simulated=simulate(graph,catalog['Child']['EffectIds'],passive,before,actual['Rank'],root_duration)
    leaves=simulated['Leaves']; leaf_ids={v['Effect'] for v in leaves}
    # A second immediate parent root that can emit the same leaf makes raw
    # causal attribution ambiguous. Export retains both root closures.
    all_effects={v['Effect']:v for v in catalog['Effects']}
    def descendants(ids):
        seen=set(); pending=list(ids)
        while pending:
            e=pending.pop(); require(e in all_effects,'parent effect closure incomplete')
            if e in seen: continue
            seen.add(e)
            for command in all_effects[e]['Program']['Once']:
                value=command['Value']
                if command['RuntimeType'] in ('CandidateEffectChildCommand','CandidateEffectConditionalChildrenCommand'):
                    pending.extend(value['ChildIds'])
                elif command['RuntimeType']=='CandidateEffectTargetChildCommand': pending.append(value['ChildId'])
                elif command['RuntimeType'] not in ('CandidateEffectRemoveCommand',):
                    require(not any(k in value for k in ('EffectId','ChildId','ChildIds')),'unowned parent secondary effect producer')
        return seen
    parent_effect_ids=descendants(catalog['Parent']['Definition']['EffectIds'])
    require(not leaf_ids.intersection(parent_effect_ids),
        'parent graph provides another cause for expected linked leaf')
    local=[v for v in original['Frames'] if request['At']<=v['At']<=ended]
    adds=[]; removals=[]
    for f in local:
        raw=bytes.fromhex(f['Hex'])
        if f['Opcode'] in (17501,28356) and u32(raw,2)==actor:
            value=decode_buff(f)
            if f['Opcode']==17501 and value['Effect'] in leaf_ids: adds.append((f,value))
            if f['Opcode']==28356: removals.append((f,value))
    require(len(adds)==len(leaves) and {v['Effect'] for _,v in adds}==leaf_ids,'not one precise native addition per expected leaf')
    actions=actual['Actions']; require(actions and len({common.action_identity(bytes.fromhex(v['Hex']))[0] for v in actions})==1,
        'unique actual parent cast required for linked attribution')
    # No direct child request or auxiliary child actor action is substituted
    # for the parent. Common audit_input already rejects concurrent own casts.
    lower=min(v['At'] for v in actions); upper=max(v['At'] for v in actions)+actual['Timing']['LastHitMilliseconds']*frequency/1000+frequency*.5
    proof=[]
    for expected in leaves:
        f,value=next((f,v) for f,v in adds if v['Effect']==expected['Effect'])
        require(lower<=f['At']<=upper and value['Stacks']==expected['Stacks'] and value['Level']==expected['Level']
            and value['Period']==expected['Period'] and 0<value['TtlTenths']<=expected['DurationTenths'],
            'leaf release clock/stack/level/period/finite lifetime differs')
        require(not any(v['Effect']==expected['Effect'] for v in before.values()),
            'existing same leaf would need separate refresh ownership contract')
        proof.append({'Expected':expected,'Frame':f,'Native':value})
    require(len({v['Native']['SourceKey'] for v in proof})==1,'triggered leaves have inconsistent caster incarnation source')
    source_key=proof[0]['Native']['SourceKey']; parent_publications=[]
    parent_target=u32(bytes.fromhex(request['Hex']),4)
    for f in local:
        if f['Opcode']!=17501: continue
        raw=bytes.fromhex(f['Hex'])
        if u32(raw,6) not in parent_effect_ids or u32(raw,2)!=parent_target: continue
        value=decode_buff(f)
        if lower<=f['At']<=upper:
            require(value['SourceKey']==source_key,'actual parent/linked self effects have different caster source incarnations')
            parent_publications.append({'Frame':f,'Native':value})
    require(parent_publications,'no exact actual parent target root publication to bind caster source incarnation')
    consumed=[]
    for operation in simulated['Operations']:
        candidates=[v for v in before.values() if v['Effect']==operation['Effect']]
        require(candidates,'required consume target was absent in exact pre-state')
        for prior in candidates:
            matches=[(f,v) for f,v in removals if v['Effect']==prior['Effect'] and v['SourceKey']==prior['SourceKey']
                and lower<=f['At']<=upper]
            require(len(matches)==1 and prior['SourceKey']==source_key and (prior['ExpiresUtc'] is None
                or stamp(prior['ExpiresUtc'])>stamp(request['Utc'])+dt.timedelta(seconds=(upper-request['At'])/frequency)),
                'required exact source consume missing/duplicated/expired')
            consumed.append({'Prior':prior,'Frame':matches[0][0],'Native':matches[0][1]})
    equipment=inspect_equipment(root,catalog,source,actor,paths,request,original['ReleaseObservation']['EndedUtc'])
    release,admission=docs['Release'],docs['Admission']
    require(release['Confirmed'] is True and release['Retained'] is True and not release['Owner']['OwnerPresent']
        and release['Owner']['LeaseUntilUtcMs']==0 and not admission['Before']['OwnerPresent']
        and admission['After']['OwnerPresent'] and release['Owner']['OwnerEpoch']==admission['After']['OwnerEpoch']
        ==admission['Before']['OwnerEpoch']+1,'normal retained exact-epoch Confirmed release required')
    for entry in tools['Sources']: paths.add(bound(root,{'Path':entry['FrozenSource'],'Sha256':entry['Sha256']}))
    hashes={p.relative_to(root).as_posix():digest(p) for p in sorted(paths)}
    record={'ClassMask':profile['ClassMask'],'Branch':branch,'SkillId':child,'Status':'已通过','Counted':True,
        'Batch':base.name,'VerifiedAt':date,'InputKind':'source-triggered-skill','ReviewKind':KIND,
        'TriggerSource':{'ParentSkillId':actual['Skill'],'ChildSkillId':child,
            'ParentRootEffectIds':catalog['Parent']['Definition']['EffectIds'],'ChildRootEffectIds':catalog['Child']['EffectIds'],
            'SourceKind':CATALOG_KIND,'RawLink':catalog['Parent']['Definition']['RawFields'][52]},
        'LinkedSelfEffect':{'ParentSkillId':actual['Skill'],'ChildSkillId':child,'PermanentChildRank':0,
            'ParentQualification':authority,'LinkedQualification':link,'ExpectedEffects':sorted(leaf_ids),
            'NativeSourceKey':source_key},
        'EffectStatus':f'真实父技能{actual["Skill"]}完整释放；条件自身效果'+','.join(map(str,sorted(leaf_ids)))+'精确新增及必要源消费通过。',
        'Issue':'仅验条件来源、父触发与对应Buff实例；完整属性数值、全部生命周期、官服公式与图形界面另验。',
        'Facts':{**{name:True for name in FACTS},'PositiveNativeRegistration':False,
            'ParentPositiveNativeRegistration':authority['PositiveNativeRegistration']},
        'Evidence':list(hashes)+[output_path.resolve().relative_to(root).as_posix()]}
    review={'SchemaVersion':1,'Kind':KIND,'ReviewKind':KIND,'QpcFrequency':frequency,
        'LinkedSelfEffectContract':{'Inventory':binding(root,inventory_path),'Catalog':binding(root,catalog_path),
            'Child':child,'LogDate':date,'ReviewTools':tools},'OriginalHashes':hashes,
        'Audit':{'Character':actor,'Branch':branch,'ParentAuthority':authority,'ActualExecution':actual,
            'LinkedQualification':link,'ConditionSources':{str(k):v for k,v in passive.items()},'Before':list(before.values()),'Simulation':simulated,
            'ExpectedEffectPublications':proof,'ParentSourcePublications':parent_publications,
            'RequiredConsumption':consumed,'NoDirectChildRequest':input_originals,
            'Equipment':equipment,'Release':release,
            'Boundary':'Strict linked self instance/condition/consumption evidence only; no damage/attribute formula or permanent registration promotion.'},
        'Records':[record]}
    return review


def inspect_review(root,review_path,review,row,inventory):
    require(review.get('SchemaVersion')==1 and review.get('Kind')==review.get('ReviewKind')==row.get('ReviewKind')==KIND,
        'explicit linked-self-effect capability required')
    require(len(review['Records'])==1 and {k:v for k,v in row.items() if k not in ('Review','EvidenceHashes')}==review['Records'][0],
        'saved record differs from original independent review')
    contract=review['LinkedSelfEffectContract']; folder=checked_tools(root,contract['ReviewTools'])
    require(read(bound(root,contract['Inventory']))==inventory,'source inventory differs')
    require(set(row['Evidence'])==set(review['OriginalHashes'])|{review_path.relative_to(root).as_posix()},'incomplete exact evidence closure')
    for value,expected in review['OriginalHashes'].items(): require(digest(path_at(root,value))==expected,'original changed/'+value)
    require(all(row['Facts'].get(name) is True for name in FACTS)
        and row['Facts']['PositiveNativeRegistration'] is False,'mandatory linked self facts differ')
    return folder


def validate_record(row,known,saved,root):
    root=Path(root).resolve(); inventory=getattr(known,'inventory',None); require(inventory is not None,'inventory required')
    if saved: review_path=bound(root,row['Review']); review=read(review_path)
    else:
        pending=getattr(known,'pending_review',None); require(pending is not None,'formal independent review required')
        review_path,review=pending; review_path=Path(review_path).resolve(); require(read(review_path)==review,'pending review changed')
    folder=inspect_review(root,review_path,review,row,inventory); expected=digest(review_path)
    run=subprocess.run([sys.executable,'-I','-B',str(folder/Path(__file__).name),'--worker',str(root),str(review_path),expected],
        cwd=root,capture_output=True,text=True,encoding='utf-8',timeout=150)
    require(run.returncode==0,'frozen full raw replay rejected: '+run.stderr[-2500:])
    require(json.loads(run.stdout)=={'Kind':KIND,'RawReplay':True,'SkillId':row['SkillId']} and digest(review_path)==expected,
        'replay output/original changed')


def capture_source_scope(view,ledger):
    latest={f"{r['ClassMask']}:{r['Branch']}:{r['SkillId']}":r for r in ledger['Records']}
    selected={k:r for k,r in latest.items() if r.get('ReviewKind')==KIND}
    originals={r['Key']:copy.deepcopy(r) for r in view['Skills'] if r['Key'] in selected}
    require(set(originals)==set(selected) and all(r['Status']=='已通过' and r['Counted'] for r in selected.values())
        and all(r['Status']=='已通过' for r in originals.values()),'only original independently passed self effects enter source scope')
    return originals


def apply_source_overlay(view,ledger,inventory_path,tail_path,root,originals):
    from skill_release_source_policy import load_policy,_actual_source
    policy,current,_=load_policy(tail_path,inventory_path,ledger,root); inventory=read(inventory_path)
    export=read(bound(root,policy['CurrentExport'])); infos={v['Name']:v for v in export['SourceInfo']}
    latest={f"{r['ClassMask']}:{r['Branch']}:{r['SkillId']}":r for r in ledger['Records']}; details=[]
    previous_qualifications={v['Key']:copy.deepcopy(v) for v in view.get('CurrentQualification',[])}
    for key,original in originals.items():
        row=latest[key]; p=bound(root,row['Review']); review=read(p); inspect_review(root,p,review,row,inventory)
        contract=review['LinkedSelfEffectContract']; catalog=read(bound(root,contract['Catalog'])); qualify_graph(catalog)
        catalog_infos={v['Name']:v for v in catalog['SourceInfo']}
        require(all(catalog_infos[n]==infos[n] for n in ('C_Spell.ini','C_SpellFormula.ini','C_Enchant.ini')),
            'linked current canonical tables changed')
        source,source_binding=_actual_source(row,root); authority=row['LinkedSelfEffect']['ParentQualification']
        if authority['PositiveNativeRegistration']:
            require(native_qualification(inventory,source,row['LinkedSelfEffect']['ParentSkillId'],root)==authority['Qualification'],
                'actual current parent interval changed')
        require(source['Profile']==catalog['Profile'],'actual saved profile differs from Catalog')
        details.append({'Key':key,'Status':'qualified-current-linked-self-effect-source','SourceSnapshot':source_binding,
            'NativeReview':row['Review'],'Catalog':contract['Catalog'],'ParentReview':catalog['Execution']['ParentReview'],
            'ParentSkill':row['LinkedSelfEffect']['ParentSkillId'],'ChildPermanentRegistration':0,
            'ParentQualification':authority,'PriorQualification':previous_qualifications.get(key),
            'Boundary':'Only independently raw-replayed effect-only self graph; legacy nomination remains static and child permanent rank stays zero.'})
    require({v['Key'] for v in details}==set(originals),'source scope incomplete')
    view['Skills']=[copy.deepcopy(originals.get(v['Key'],v)) for v in view['Skills']]
    entries={v['Key']:v for v in view.get('CurrentQualification',[])}
    for entry in details: entries[entry['Key']]=entry
    order={v['Key']:n for n,v in enumerate(view['Skills'])}; view['CurrentQualification']=sorted(entries.values(),key=lambda v:order[v['Key']])
    view['SourcePolicyChanges']=[v for v in view.get('SourcePolicyChanges',[]) if v['Key'] not in originals]
    for summary in view['Summary']:
        counted=[r for r in view['Skills'] if r['ClassMask']==summary['ClassMask'] and r['Counted']]; c=Counter(r['Status'] for r in counted)
        summary.update(InputContexts=len(counted),Passed=c['已通过'],Failed=c['失败'],Pending=c['待验']+c['待复验'])
    implementation=Path(__file__).resolve(); tag=digest(implementation); frozen=root/'work/tmp/linked-self-effect-source-qualifiers'/tag/implementation.name
    frozen.parent.mkdir(parents=True,exist_ok=True)
    if not frozen.exists():
        with frozen.open('xb') as stream: stream.write(implementation.read_bytes())
    require(digest(frozen)==tag,'source qualifier changed while freezing')
    declaration={'SchemaVersion':1,'Kind':'current-linked-self-effect-source-policy','PolicyVersion':'actual-explicit-linked-self-effect-v1',
        'Implementation':binding(root,frozen),'TailPolicy':binding(root,tail_path),'Qualifications':details,
        'Boundary':'Versioned effect-only self source composition; all prior policy layers and historical originals remain unchanged.'}
    view['LinkedSelfEffectQualificationPolicy']=declaration
    return declaration


def worker(root,review_path,expected):
    root,review_path=Path(root).resolve(),Path(review_path).resolve(); require(digest(review_path)==expected,'formal changed before replay')
    review=read(review_path); contract=review['LinkedSelfEffectContract']; folder=checked_tools(root,contract['ReviewTools'])
    require(Path(__file__).resolve().parent==folder,'worker must execute frozen module')
    import review_dedicated_skill_release as dedicated
    dedicated.ROOT=root
    inventory_path=bound(root,contract['Inventory']); catalog_path=bound(root,contract['Catalog'])
    inspect_review(root,review_path,review,review['Records'][0],read(inventory_path))
    actual=render(root,catalog_path,inventory_path,contract['Child'],contract['LogDate'],review['QpcFrequency'],review_path,contract['ReviewTools'])
    require(actual==review and digest(review_path)==expected,'formal differs from complete frozen replay')
    print(json.dumps({'Kind':KIND,'RawReplay':True,'SkillId':contract['Child']}))


if __name__=='__main__':
    require(len(sys.argv)==5 and sys.argv[1]=='--worker','isolated worker only')
    worker(sys.argv[2],sys.argv[3],sys.argv[4])
