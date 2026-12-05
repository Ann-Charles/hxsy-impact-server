"""PROPOSAL: explicit saved-Road source contract, separate from immutable tier v1.

No native, PG, Catalog invocation or acceptance mutation. The caller must obtain
the current public Catalog projection from the exact retained run separately.
This module intentionally does not infer a skill source from its numeric ID.
"""
from __future__ import annotations

import copy
import hashlib
import json
import re
import struct
import subprocess
import sys
import datetime as dt
import uuid
from collections import Counter
from decimal import Decimal
from pathlib import Path

SCHEMA = 1
KIND = 'saved-road-grant-registration-v1'
REVIEW_KIND = 'typed-road-native-release'
CATALOG_KIND = 'current-saved-road-registration-source'
POLICY_KIND = 'current-saved-road-registration-policy'
POLICY_VERSION = 'saved-road-registration-v1'
TOOL_NAMES = ('review_dedicated_skill_release.py','review_native_skill_release.py',
              'skill_release_tiers.py','skill_release_road_sources.py','export_road_registration_catalog.ps1')


def require(test, message):
    if not test:
        raise ValueError('Road qualification: ' + message)


def read(path):
    def pairs(items):
        value = {}
        for key, item in items:
            require(key not in value, 'duplicate JSON member ' + key)
            value[key] = item
        return value
    return json.loads(Path(path).read_text(encoding='utf-8-sig'), object_pairs_hook=pairs)


def digest(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def binding(root, path):
    root, path = Path(root).resolve(), Path(path).resolve()
    require(path.is_relative_to(root), 'evidence leaves workspace')
    return {'Path': path.relative_to(root).as_posix(), 'Sha256': digest(path)}


def bound(root, value):
    require(isinstance(value, dict) and set(value) == {'Path', 'Sha256'}, 'exact original binding required')
    root = Path(root).resolve()
    path = (root / value['Path']).resolve()
    require(not Path(value['Path']).is_absolute() and path.is_relative_to(root)
            and path.relative_to(root).as_posix() == value['Path']
            and re.fullmatch('[0-9a-f]{64}', str(value['Sha256']))
            and digest(path) == value['Sha256'], 'original path/hash differs')
    return path


def ids(value, label, maximum=0xFFFFFFFF):
    require(isinstance(value, list) and all(type(v) is int and 0 < v <= maximum for v in value)
            and len(set(value)) == len(value), 'invalid unique ' + label)
    return value


def same_nodes(left,right):
    return isinstance(left,list) and isinstance(right,list) and len(set(left)) == len(left) \
        and len(set(right)) == len(right) and set(left) == set(right)


def instant(value):
    return dt.datetime.fromisoformat(value.replace('Z','+00:00')).astimezone(dt.timezone.utc)


def macros(row):
    """Read original numeric slots, preserving event ownership and raw controls."""
    raw = row['RawFields']
    require(len(raw) == 63 and all(isinstance(v, str) for v in raw)
            and raw[0] == str(row['EffectId']), 'incomplete original effect row')
    event_slots = {int(v) for v in raw[41].split(';') if v}
    result = []
    for slot in range(1, 5):
        at = 9 + (slot - 1) * 7
        kind = int(raw[at] or 0)
        if not kind:
            continue
        try:
            values = [Decimal(v or '0') for v in raw[at+1:at+7]]
        except Exception:
            continue  # Nonnumeric unrelated commands are never invented edges.
        if not all(v.is_finite() and v == v.to_integral_value() for v in values):
            continue
        result.append((slot, kind, list(map(int, values)), slot in event_slots))
    return result


def permanent_grants(roots, definitions):
    """Only deterministic permanent1082 children, ordinary2301 and2304."""
    grants, swaps, routes = set(), {}, []
    def visit(effect, path):
        require(effect in definitions and effect not in path and len(path) < 32, 'missing/cyclic permanent source')
        path = path + [effect]
        for slot, kind, p, event in macros(definitions[effect]):
            if event:
                continue
            if kind == 1082 and 100 <= p[0] <= 32767 and p[2] == -2 and p[3:] == [0,0,0]:
                require(0 < p[1] <= 0xFFFFFFFF, 'permanent child ID invalid')
                visit(p[1], path)
            elif kind == 2301:
                require(any(p[:3]) and all(0 <= v <= 65535 for v in p[:3])
                        and p[3] in (0,1) and p[4:] == [0,0], 'unqualified2301 controls')
                produced = [v for v in p[:3] if v]
                grants.update(produced)
                routes.append({'RootEffectId': path[0], 'EffectPath': path, 'TerminalEffectId': effect,
                    'SourceSlot': slot, 'MacroKind': kind, 'RawParameters': p, 'GrantedSkills': produced, 'Swaps': []})
            elif kind == 2304:
                require(any(p), 'empty2304')
                produced, pairs = [], []
                for at in (0,2,4):
                    a,b = p[at:at+2]
                    if a == b == 0:
                        continue
                    require(0 < a <= 65535 and 0 < b <= 65535 and a != b
                            and swaps.get(a,b) == b, 'invalid/conflicting2304 pair')
                    swaps[a] = b; grants.add(b); produced.append(b); pairs.append({'From':a,'To':b})
                routes.append({'RootEffectId': path[0], 'EffectPath': path, 'TerminalEffectId': effect,
                    'SourceSlot': slot, 'MacroKind': kind, 'RawParameters': p, 'GrantedSkills': produced, 'Swaps': pairs})
    for root in roots:
        visit(root, [])
    return grants, swaps, routes


def qualify(inventory, source, skill, catalog_path, root):
    """A new explicit Road contract; never a fallback in native_qualification."""
    root, catalog_path = Path(root).resolve(), Path(catalog_path).resolve()
    c = read(catalog_path)
    require(c.get('SchemaVersion') == SCHEMA and c.get('Kind') == CATALOG_KIND
            and c.get('ReadOnly') is True and c.get('StaticOnly') is False,
            'actual run-backed Road Catalog is required; planning probes cannot qualify')
    docs, paths = {}, {}
    for name in ('Inventory','Sources','Input','Whole','Wrapper','Admission','Release'):
        paths[name] = bound(root, c['Bindings'][name]); docs[name] = read(paths[name])
    require(docs['Inventory'] == inventory and docs['Sources'] == source, 'immutable inventory/source differs')
    for field in ('GameSha256','PackageIndexSha256'):
        require(c[field] == inventory[field], 'current resource identity differs')
    profile = source['Profile']; mask = profile['ClassMask']; expert = profile['WeaponExpert']; side = expert['SelectedBranch']
    require(type(mask) is int and mask in {v['ClassMask'] for v in inventory['Classes']}
            and type(side) is int and side in (0,1), 'actual profession/selected branch absent')
    level = expert['Weapons'][str(mask)][side]['Level']
    require(type(profile['Level']) is int and type(level) is int and 0 < level < 255, 'actual levels absent')
    wrapper = docs['Wrapper']; release = docs['Release']; base = paths['Wrapper'].parent
    require(wrapper['ExitCode'] == 0 and wrapper['Branch'] == side
            and all(paths[k].parent == base for k in ('Sources','Input','Whole','Admission','Release')),
            'different native run/owner/branch')
    execution = c['Execution']
    frozen_core = bound(root,execution['FrozenCore'])
    require(frozen_core.is_relative_to(root/'work/tmp') and frozen_core.name == 'Impact.Gameplay.Core.dll'
            and execution['BeforeCoreSha256'] == execution['AfterCoreSha256']
                == digest(frozen_core) == wrapper['Core'].lower(), 'actual executed immutable Core differs')
    build_path = bound(root,execution['BuildProof']); build = read(build_path)
    require(build_path.relative_to(root).as_posix() == wrapper['BuildProof']
            and digest(build_path) == wrapper['BuildProofSha256'].lower()
            and build['BuildExitCode'] == 0 and build['SourcesFrozen'] is True
            and build['ProductArtifactsFrozen'] is True and build['Core'].lower() == wrapper['Core'].lower()
            and build['Dll'].lower() == wrapper['Harness'].lower(), 'actual native build pin differs')
    product_path = bound(root,execution['ProductBuildProof']); product = read(product_path)
    require(product_path.relative_to(root).as_posix() == build['ProductBuildProof']
            and digest(product_path) == build['ProductBuildProofSha256'].lower()
            and product['SourcesFrozen'] is True and product['Core'].lower() == wrapper['Core'].lower(),
            'actual public projection product pin differs')
    manifest = bound(root,execution['ProductSourceManifest'])
    require(manifest.relative_to(root).as_posix() == product['SourceManifest']
            and digest(manifest) == product['SourceManifestSha256'].lower(), 'public projection source closure differs')
    fleet = read(bound(root,execution['FleetEvidence']))
    maps = [v for v in fleet['services'] if v['role'] == 'map']
    require(len(maps) == 1 and maps[0]['instanceId'] == wrapper['MapInstance'], 'original native Map instance differs')
    data = docs['Input'].get('NativeInput',docs['Input']); actor = data['Receipt']['Character']
    require(data['Plan']['Skill'] == skill and data['Plan']['InputKind'] == 'ordinary'
            and release['Confirmed'] is True and release['Retained'] is True
            and release['Owner']['OwnerPresent'] is False and release['Owner']['LeaseUntilUtcMs'] == 0,
            'actual direct input and normal retained release required')
    request = [v for v in data['Inputs'] if v['Phase'].endswith('/actual-input')]
    require(len(request) == 1, 'one exact actual direct input required')
    packet = bytes.fromhex(request[0]['Hex'])
    require(len(packet) == 10 and struct.unpack_from('<HH',packet) in ((59811,skill),(41097,skill)), 'input skill differs')
    from review_dedicated_skill_release import native_rank
    whole = [v for v in docs['Whole'] if v['Character'] == actor]
    rank, frame = native_rank(whole,skill,request[0]['Utc'])
    require(rank > 0 and rank == data['ReleaseObservation']['Context']['ActualRank'], 'positive native registration differs')
    original = next((v for p in inventory['Classes'] if p['ClassMask'] == mask
                     for v in p['Skills'] if v['SkillId'] == skill), None)
    require(original and original.get('IncludedBy') != 'common-effective-registration'
            and not original.get('ControllerChoices'), 'dedicated/controller is not a Road ordinary input')
    info = {v['Name']:v for v in c['SourceInfo']}
    baseline = {v['Name']:v for v in inventory['Sources']}
    for name in ('C_AdventureRoad.ini','C_Enchant.ini','C_Spell.ini'):
        require(name in baseline and all(info[name][f] == baseline[name][f]
            for f in ('Name','Version','ColumnCount','Sha256','ResourceHash')), 'original static source identity differs')
    road = c['Road']; selected = profile['AdventureRoadNodes']
    require(road['SelectedNodes'] == selected and road['ClassMask'] == mask
            and road['ValidateSelectionSucceeded'] is True and road['RequireLearnableSucceeded'] is True,
            'public saved-Road projection differs')
    require(isinstance(selected,list) and len(selected) == len(set(selected)) and 40 in selected
            and all(type(v) is int and 0 <= v <= 80 for v in selected), 'invalid Road node set')
    cap = road['PointLevelCap']
    require(type(cap) is int and cap >= 3 and len(selected) <= min(profile['Level'],cap)//3+1,
            'saved Road exceeds public point budget')
    reached = {40}
    while True:
        adjacent = {v for v in selected if any(abs(v//9-a//9)+abs(v%9-a%9) == 1 for a in reached)}
        if adjacent <= reached:
            break
        reached |= adjacent
    require(reached == set(selected), 'disconnected actual Road selection')
    nodes = {v['Position']:v for v in road['Nodes']}
    require(len(nodes) == len(road['Nodes']) and set(nodes) == set(selected), 'selected Road nodes omitted/added')
    root_nodes = {}
    for position,node in nodes.items():
        raw = node['RawFields']; expected_key = (mask.bit_length()-1)*9+1+position//9
        require(len(raw) == 11 and int(raw[0]) == expected_key
                and node['SourceSha256'] == info['C_AdventureRoad.ini']['Sha256'], 'original Road row/position differs')
        roots = [int(v) for v in raw[2+position%9].split(';') if v]
        require(roots == node['RootEffectIds'], 'Road root vector substituted')
        for effect in roots:
            root_nodes.setdefault(effect,[]).append(position)
    definitions = {v['EffectId']:v for v in c['EffectDefinitions']}
    require(len(definitions) == len(c['EffectDefinitions']) <= 4096 and all(
        v['SourceSha256'] == info['C_Enchant.ini']['Sha256'] for v in definitions.values()), 'effect origin differs')
    pending = set(road['PendingCenterRootEffectIds'])
    require(pending <= set(root_nodes) and all(root_nodes[v] == [40] for v in pending), 'only failed center roots may remain pending')
    grants, swaps, routes = permanent_grants([v for v in root_nodes if v not in pending], definitions)
    require(grants == set(ids(road['GrantedSkills'],'Road grants',65535))
            and swaps == {int(k):v for k,v in road['SwappedSkills'].items()}, 'raw permanent route differs from public Road projection')
    effective = c['Expert']
    require(set(effective['GrantedSkills']) == set(source['GrantedSkills'])
            and effective['SwappedSkills'] == source['SwappedSkills'], 'expert-only saved view was confused with Road grant union')
    combined = {int(k):v for k,v in effective['SwappedSkills'].items()}
    for a,b in swaps.items():
        require(combined.get(a,b) == b, 'Road/expert replacement conflict')
        combined[a] = b
    require(skill in grants and skill not in combined, 'skill is not an active Road grant or is itself replaced')
    for old,new in swaps.items():
        if new == skill:
            removed,_ = native_rank(whole,old,request[0]['Utc'])
            require(removed == 0, 'Road replaced key remains natively registered')
    routes = [{**v, 'NodePositions':root_nodes[v['RootEffectId']]} for v in routes if skill in v['GrantedSkills']]
    require(routes, 'no exact active ordinary2301/2304 Road source')
    # A retained unchanged Road can legitimately have an empty NativeWire.
    # Post-Confirmed held state is mandatory in either case; do not force a
    # duplicate learn or infer persistence from the proposed Profile alone.
    persisted_path = bound(root,c['Bindings']['RoadPersisted']); persisted = read(persisted_path)
    require(persisted_path.parent == base and persisted['Matched'] is True and persisted['Retained'] is True
            and same_nodes(persisted['Expected'],selected) and same_nodes(persisted['Actual'],selected), 'Road held state after Confirmed is absent')
    native_path = bound(root,c['Bindings']['RoadNative']); native = read(native_path)
    require(native_path.parent == base and same_nodes(native['Before'],source['OriginalRoad'])
            and same_nodes(native['Expected'],selected) and same_nodes(native['Actual'],selected), 'native/retained Road selection differs')
    if not same_nodes(source['OriginalRoad'],selected):
        journal_path = bound(root,c['Bindings']['RoadJournal']); journal = read(journal_path)
        require(journal_path.parent == base and same_nodes(journal['Before'],source['OriginalRoad'])
                and same_nodes(journal['Expected'],selected) and journal['Reset'] is False,
                'actual append journal owner/selection differs')
        require(native.get('NativeWire'), 'native Road learn/state evidence absent')
        current = list(source['OriginalRoad'])
        for wire in native['NativeWire']:
            response = bytes.fromhex(wire['ResponseHex']); command = bytes.fromhex(wire['RequestHex'])
            require(struct.unpack_from('<H',command)[0] == 56332 and len(command) == 4+4*struct.unpack_from('<H',command,2)[0],
                    'v1 supports append/retained Road; reset needs a separate explicit contract')
            requested_count = struct.unpack_from('<H',command,2)[0]
            requested = list(struct.unpack_from('<'+'I'*requested_count,command,4))
            require(requested_count > 0 and len(set(requested)) == requested_count
                    and not set(requested).intersection(current), 'append request is duplicate/partial replay')
            count = struct.unpack_from('<H',response,6)[0]
            actual = list(struct.unpack_from('<'+'I'*count,response,8))
            require(struct.unpack_from('<HI',response) == (52112,1) and len(response) == 8+4*count
                    and len(set(actual)) == count and set(actual) == set(current)|set(requested),
                    'native Road selection packet differs')
            numeric = ('RequestSentTimestamp','ResponseTimestamp','RequestHex','ResponseHex')
            matches = [v for v in journal['Events'] if v.get('Phase') == 'response-read'
                       and all(v.get('Exchange',{}).get(k) == wire[k] for k in numeric)
                       and all(instant(v['Exchange'][k]) == instant(wire[k]) for k in ('RequestSentUtc','ResponseUtc'))]
            attempts = [v for v in journal['Events'] if v.get('Phase') == 'request-attempt'
                        and v.get('RequestHex') == wire['RequestHex'] and v.get('At') == wire['RequestSentTimestamp']]
            sent = [v for v in journal['Events'] if v.get('Phase') == 'request-send-completed'
                    and v.get('RequestHex') == wire['RequestHex'] and v.get('OriginalRequestAt') == wire['RequestSentTimestamp']]
            require(len(matches) == len(attempts) == len(sent) == 1
                    and attempts[0]['At'] <= sent[0]['At'] <= wire['ResponseTimestamp']
                    and wire['ResponseTimestamp'] <= request[0]['At'], 'Road append journal is incomplete or after invocation')
            require(any(v['Id'] == 52112 and v['Hex'] == wire['ResponseHex']
                        and instant(wire['RequestSentUtc']) <= instant(v['Utc']) <= instant(wire['ResponseUtc'])
                        for v in whole), 'journal Road response is absent from complete native stream')
            current = actual
        require(set(current) == set(selected), 'append transcript does not end at exact saved Road')
    else:
        require(native.get('NativeWire') == [] and native.get('Steps') == [],
                'unchanged entry unexpectedly contains another learning/reset operation')
    return {'SchemaVersion':SCHEMA,'Kind':KIND,'ClassMask':mask,'Branch':side,'SkillId':skill,
        'ActualCharacterLevel':profile['Level'],'ActualExpertLevel':level,'SelectedRoadNodes':copy.deepcopy(selected),
        'Routes':routes,'RegisteredRank':rank,'NativeRegistration':frame,'Catalog':binding(root,catalog_path),
        'Inventory':copy.deepcopy(c['Bindings']['Inventory']),'Sources':copy.deepcopy(c['Bindings']['Sources']),
        'Boundary':'Actual saved Road and exact permanent grant path only; ordinary full release and optional summon/command effects remain separate. No static source nomination is a pass.'}


def _tool_tag(rows):
    names = [v['OriginalSource'] for v in rows]
    require(len(set(names)) == len(names) == len(TOOL_NAMES)
            and {Path(v).name for v in names} == set(TOOL_NAMES), 'complete unique Road review tools required')
    return hashlib.sha256('\n'.join(v['OriginalSource']+':'+v['Sha256'] for v in
        sorted(rows,key=lambda v:v['OriginalSource'])).encode()).hexdigest()


def freeze_tools(root):
    root = Path(root).resolve()
    rows = [{'OriginalSource':'scripts/dev/'+name,'Sha256':digest(root/'scripts/dev'/name)} for name in TOOL_NAMES]
    tag = _tool_tag(rows); folder = root/'work/tmp/road-release-review-tools'/tag
    folder.mkdir(parents=True,exist_ok=True)
    for row in rows:
        original = root/row['OriginalSource']; target = folder/original.name
        if not target.exists():
            with target.open('xb') as stream:
                stream.write(original.read_bytes())
        require(digest(target) == row['Sha256'] == digest(original), 'tool changed while freezing')
        row['FrozenSource'] = target.relative_to(root).as_posix()
    return {'ToolsetSha256':tag,'Sources':rows}


def checked_tools(root, tools):
    root = Path(root).resolve(); rows = tools['Sources']; tag = _tool_tag(rows)
    require(tools['ToolsetSha256'] == tag, 'Road toolset identifier differs')
    folder = root/'work/tmp/road-release-review-tools'/tag
    for row in rows:
        path = bound(root,{'Path':row['FrozenSource'],'Sha256':row['Sha256']})
        require(path.parent == folder and path.name == Path(row['OriginalSource']).name, 'Road frozen dependency path differs')
    return folder


def make_formal(review, catalog_path, inventory_path, output, root, tools=None):
    """Shared by the real ordinary CLI and its non-writing frozen raw replay."""
    root, output = Path(root).resolve(),Path(output).resolve()
    tools = tools if tools is not None else freeze_tools(root)
    checked_tools(root,tools)
    catalog = read(catalog_path); row = review['Records'][0]
    require(row.get('ReviewKind') == REVIEW_KIND and row.get('RoadRegistrationQualification'), 'Road review row absent')
    originals = list(row['Evidence'])
    originals += [binding(root,catalog_path)['Path'],binding(root,inventory_path)['Path']]
    for section in ('Bindings','Execution'):
        originals += [v['Path'] for v in catalog[section].values() if isinstance(v,dict) and set(v) == {'Path','Sha256'}]
    originals += [v['FrozenSource'] for v in tools['Sources']]
    originals = list(dict.fromkeys(v for v in originals if v != output.relative_to(root).as_posix()))
    hashes = {v:digest(root/v) for v in originals}
    exporter = next(v for v in tools['Sources'] if Path(v['OriginalSource']).name == 'export_road_registration_catalog.ps1')
    require(catalog['HelperSha256'].lower() == exporter['Sha256'], 'executed Road Catalog helper differs from frozen reviewed tools')
    row['Evidence'] = originals+[output.relative_to(root).as_posix()]
    review.update(Status='proven',OriginalHashes=hashes,RoadSourceContract={
        'SchemaVersion':SCHEMA,'Kind':REVIEW_KIND,'Catalog':binding(root,catalog_path),
        'Inventory':binding(root,inventory_path),'ReviewTools':tools,
        'Boundary':'Independent ordinary release plus exact actual saved Road entitlement; effects and graph families remain separately reviewable.'})
    return review


def _policy(root, policy_path, inventory):
    policy = read(policy_path)
    require(policy.get('SchemaVersion') == SCHEMA and policy.get('Kind') == POLICY_KIND
            and policy.get('PolicyVersion') == POLICY_VERSION, 'explicit independent Road source policy required')
    require(read(bound(root,policy['LegacyInventory'])) == inventory, 'Road policy used another immutable inventory')
    require(digest(bound(root,policy['QualifierImplementation'])) == digest(__file__), 'new Road policy is bound to another interpreter')
    require(isinstance(policy.get('ApprovedToolsets'),list) and policy['ApprovedToolsets'], 'no Road capability version has been approved')
    for tools in policy['ApprovedToolsets']:
        checked_tools(root,tools)
    return policy


def validate_record(row, known, saved, root):
    """Only this new ReviewKind enters this gate; old ordinary contracts stay intact."""
    root = Path(root).resolve(); configured = getattr(known,'road_source_policy',None)
    require(configured is not None, 'ledger has no explicit independent Road source policy')
    policy_path = bound(root,configured); policy = _policy(root,policy_path,known.inventory)
    if saved:
        path = bound(root,row['Review']); review = read(path)
    else:
        path, review = known.pending_review
        path = Path(path).resolve()
    comparable = {k:v for k,v in row.items() if k not in ('Review','EvidenceHashes')}
    require(review.get('Status') == 'proven' and review.get('Records') == [comparable]
            and row.get('InputKind') == 'ordinary' and row.get('Counted') is True
            and row.get('Status') == '已通过' and 'RegistrationQualification' not in row,
            'exact new Road ordinary formal row required')
    contract = review['RoadSourceContract']
    require(contract['SchemaVersion'] == SCHEMA and contract['Kind'] == REVIEW_KIND
            and contract['ReviewTools'] in policy['ApprovedToolsets'], 'unapproved Road formal capability version')
    folder = checked_tools(root,contract['ReviewTools'])
    hashes = review['OriginalHashes']; require(isinstance(hashes,dict) and hashes, 'complete original closure absent')
    for name,value in hashes.items():
        bound(root,{'Path':name,'Sha256':value})
    require(set(row['Evidence']) == set(hashes)|{path.relative_to(root).as_posix()}
            and len(set(row['Evidence'])) == len(row['Evidence']), 'formal original closure differs')
    require(read(bound(root,contract['Inventory'])) == known.inventory, 'Road formal inventory is not exactly current legacy inventory')
    for label in ('Catalog','Inventory'):
        require(hashes.get(contract[label]['Path']) == contract[label]['Sha256'], 'unbound '+label)
    command = [sys.executable,'-I','-B',str(folder/'skill_release_road_sources.py'),
               '--worker',str(root),str(path),digest(path)]
    result = subprocess.run(command,cwd=root,capture_output=True,text=True,encoding='utf-8',timeout=120)
    require(result.returncode == 0, 'frozen ordinary/Road raw replay rejected: '+result.stderr[-1800:])
    require(json.loads(result.stdout) == {'Kind':REVIEW_KIND,'RawReplay':True,'SkillId':row['SkillId']}, 'isolated Road replay result differs')


def prepare_policy(root, inventory_path, tail_policy_path, ledger, output):
    root = Path(root).resolve(); output = Path(output).resolve()
    require(output.is_relative_to(root/'work/tmp') and not output.exists(), 'use a new independent Road policy under work/tmp')
    tail = read(tail_policy_path)
    require(tail['Kind'] == 'current-qualification-source-policy'
            and tail['PolicyVersion'] == 'bounded-route-lane-tail-v1', 'exact existing tail policy required')
    tools = freeze_tools(root)
    implementation = next(v for v in tools['Sources'] if Path(v['OriginalSource']).name == Path(__file__).name)
    document = {'SchemaVersion':SCHEMA,'Kind':POLICY_KIND,'PolicyVersion':POLICY_VERSION,
        'LegacyInventory':binding(root,inventory_path),'TailPolicy':binding(root,tail_policy_path),
        'QualifierImplementation':{'Path':implementation['FrozenSource'],'Sha256':implementation['Sha256']},
        'ApprovedToolsets':[tools],
        'HistoricalPrefix':{'RecordCount':len(ledger['Records']),
            'RecordsSha256':hashlib.sha256(json.dumps(ledger['Records'],ensure_ascii=False,sort_keys=True,separators=(',',':')).encode()).hexdigest()},
        'Boundary':'Old immutable formal inventory and tail policy remain unchanged; each new Road record needs actual saved nodes, positive native registration and independent frozen ordinary raw replay.'}
    with output.open('x',encoding='utf-8') as stream:
        json.dump(document,stream,ensure_ascii=False,indent=2); stream.write('\n')
    _policy(root,output,read(inventory_path))
    return binding(root,output)


def apply_policy(view, ledger, path, inventory_path, root):
    """Resolve verified Road records after the unchanged tail stage has run."""
    root = Path(root).resolve(); policy = _policy(root,path,read(inventory_path))
    prefix = policy['HistoricalPrefix']; count = prefix['RecordCount']
    actual = hashlib.sha256(json.dumps(ledger['Records'][:count],ensure_ascii=False,sort_keys=True,separators=(',',':')).encode()).hexdigest()
    require(count <= len(ledger['Records']) and actual == prefix['RecordsSha256'], 'historical record prefix changed')
    require(ledger.get('CurrentSourcePolicy') == policy['TailPolicy']
            and {k:view['SourcePolicy'][k] for k in ('Path','Sha256')} == policy['TailPolicy'],
            'independent Road policy is bound to another unchanged tail stage')
    tail_summary = copy.deepcopy(view['Summary']); changes = []
    latest = {f"{v['ClassMask']}:{v['Branch']}:{v['SkillId']}":v for v in ledger['Records']}
    entries = {v['Key']:v for v in view['CurrentQualification']}
    for row in view['Skills']:
        record = latest.get(row['Key'])
        if not record or record.get('ReviewKind') != REVIEW_KIND or record['Status'] != '已通过':
            continue
        require(record['Counted'] is True, 'Road passed record is not counted')
        # validate_ledger ran the complete exact raw replay immediately before
        # this projection. Re-select from that immutable actual source here.
        proof = read(bound(root,record['Review'])); contract = proof['RoadSourceContract']
        c = read(bound(root,contract['Catalog'])); source = read(bound(root,c['Bindings']['Sources']))
        qualification = qualify(read(inventory_path),source,record['SkillId'],bound(root,contract['Catalog']),root)
        require(qualification == record['RoadRegistrationQualification'], 'current actual Road source differs')
        before = copy.deepcopy(row); old_entry = copy.deepcopy(entries.get(row['Key']))
        row.update(Status='已通过',EffectStatus=record['EffectStatus'],Issue=record.get('Issue',''))
        merged = {'Key':row['Key'],'PolicyVersion':POLICY_VERSION,'Status':'qualified-current-road-source',
            'ActualCharacterLevel':qualification['ActualCharacterLevel'],'ActualExpertLevel':qualification['ActualExpertLevel'],
            'SelectedRoadNodes':qualification['SelectedRoadNodes'],'SourceQualification':qualification,
            'TierOnlyQualification':old_entry,'EvidenceBatch':record['Batch'],'NativeReview':record['Review']}
        entries[row['Key']] = merged
        changes.append({'Key':row['Key'],'Before':before,'After':copy.deepcopy(row),'CurrentQualification':merged})
    view['CurrentQualification'] = [entries[v['Key']] for v in view['CurrentQualification']]
    for summary in view['Summary']:
        rows = [v for v in view['Skills'] if v['ClassMask'] == summary['ClassMask'] and v['Counted']]
        counts = Counter(v['Status'] for v in rows)
        summary.update(InputContexts=len(rows),Passed=counts['已通过'],Failed=counts['失败'],Pending=counts['待验']+counts['待复验'])
    view['RoadSourcePolicy'] = {**binding(root,path),'SchemaVersion':SCHEMA,'Kind':POLICY_KIND,'PolicyVersion':POLICY_VERSION,
        'TailPolicy':policy['TailPolicy'],'QualifierImplementation':policy['QualifierImplementation']}
    view['RoadSourcePolicyChanges'] = changes
    # Main changes must describe the FINAL view. Preserve the tier-only
    # judgment in the explicit RoadStage, not as a contradictory final After.
    road_keys = {v['Key'] for v in changes}
    view['SourcePolicyChanges'] = [v for v in view['SourcePolicyChanges'] if v['Key'] not in road_keys]
    return {'SchemaVersion':SCHEMA,'Kind':'independent-road-current-source-overlay','RoadSourcePolicy':view['RoadSourcePolicy'],
        'LegacyInventory':policy['LegacyInventory'],'HistoricalPrefix':policy['HistoricalPrefix'],
        'TailStage':{'Policy':policy['TailPolicy'],'Summary':tail_summary},'Changes':changes,
        'Boundary':'Explicit ordered tail then Road composition; existing counted keys persist. Only independently replayed actual Road records can restore Road eligibility, never a nomination.'}


def worker(root, review_path, expected_sha):
    root, review_path = Path(root).resolve(),Path(review_path).resolve()
    require(digest(review_path) == expected_sha, 'formal changed before replay')
    review = read(review_path); tools = review['RoadSourceContract']['ReviewTools']; folder = checked_tools(root,tools)
    sys.path.insert(0,str(folder))
    import review_dedicated_skill_release as dedicated
    dedicated.ROOT = root
    import review_native_skill_release as ordinary
    ordinary.ROOT = root
    row = review['Records'][0]; cpath = bound(root,review['RoadSourceContract']['Catalog'])
    catalog = read(cpath); wrapper = read(bound(root,catalog['Bindings']['Wrapper']))
    input_path = bound(root,catalog['Bindings']['Input']); data = read(input_path)
    # Source JSON is evidence to compare, never a self-authenticating current
    # definition. Re-run the frozen reader against the canonical DB and the
    # exact retained same-byte native Core. Preserve this new independent
    # read-only replay artifact; never overwrite the original Catalog/review.
    replay_folder = root/'work/tmp/road-release-catalog-replays'
    replay_folder.mkdir(parents=True,exist_ok=True)
    replay_path = replay_folder/(uuid.uuid4().hex+'.json')
    replay = subprocess.run(['pwsh','-NoLogo','-NoProfile','-ExecutionPolicy','Bypass','-File',
        str(folder/'export_road_registration_catalog.ps1'),'-WorkspaceRoot',str(root),
        '-RunDirectory',str(bound(root,catalog['Bindings']['Wrapper']).parent),
        '-FleetEvidence',str(bound(root,catalog['Execution']['FleetEvidence'])),
        '-NativeInput',str(input_path),'-Inventory',str(bound(root,review['RoadSourceContract']['Inventory'])),
        '-Output',str(replay_path)],cwd=root,capture_output=True,text=True,encoding='utf-8',timeout=90)
    require(replay.returncode == 0, 'canonical same-Core Road source replay failed: '+replay.stderr[-1800:])
    require(read(replay_path) == catalog, 'Road Catalog differs from frozen same-Core canonical source replay')
    readback_proof = {'SchemaVersion':1,'Kind':'canonical-road-catalog-frozen-replay',
        'OriginalCatalog':binding(root,cpath),'ReplayedCatalog':binding(root,replay_path),
        'FrozenExporter':binding(root,folder/'export_road_registration_catalog.ps1'),
        'Core':catalog['Execution']['FrozenCore'],'Equal':True}
    with replay_path.with_suffix('.proof.json').open('x',encoding='utf-8') as stream:
        json.dump(readback_proof,stream,ensure_ascii=False,indent=2); stream.write('\n')
    argv = ['--run',wrapper['Run'],'--skill',str(row['SkillId']),'--inventory',str(bound(root,review['RoadSourceContract']['Inventory'])),
            '--road-catalog',str(cpath),'--output',str(review_path)]
    if 'NativeInput' in data:
        argv.append('--ordered')
    actual = ordinary.main(argv,replay_only=True,road_tools=tools)
    require(actual == review, 'formal differs from complete non-writing frozen ordinary/Road replay')
    require(digest(review_path) == expected_sha, 'formal changed during replay')
    print(json.dumps({'Kind':REVIEW_KIND,'RawReplay':True,'SkillId':row['SkillId']}))


if __name__ == '__main__':
    require(len(sys.argv) == 5 and sys.argv[1] == '--worker', 'isolated worker entry only')
    worker(sys.argv[2],sys.argv[3],sys.argv[4])
