"""Immutable current-Catalog tier source qualification; no gameplay or persistence.

The union is an acceptance inventory. A native invocation always selects exactly
one interval from its saved actual Profile, never the union or a level60 proxy.
"""
from __future__ import annotations

import copy
import hashlib
import json
import re
from collections import Counter
from pathlib import Path

TIER_FIELDS = {"TierContextSchemaVersion", "TierContextSource", "TierRanges",
               "TierRegistrationContexts", "TierLinkedContexts"}
MAX_RANGES, MAX_CONTEXTS, MAX_DEFINITIONS = 4096, 8192, 8192
HEX = re.compile(r"[0-9a-f]{64}")


def sha(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def _read(path):
    def members(items):
        result = {}
        for key, value in items:
            if key in result:
                raise ValueError(f"Duplicate tier evidence member: {key}")
            result[key] = value
        return result
    return json.loads(Path(path).read_text(encoding="utf-8-sig"), object_pairs_hook=members)


def _require(test, message):
    if not test:
        raise ValueError(message)


def workspace_path(root, value):
    _require(isinstance(value, str) and value and not Path(value).is_absolute(),
             "Tier evidence needs a workspace-relative path")
    path = (root / value).resolve()
    _require(path.is_relative_to(root.resolve()) and path.relative_to(root.resolve()).as_posix() == value,
             "Tier evidence path is not canonical or escapes workspace")
    return path


def _bound_file(root, source, path_name, hash_name):
    path = workspace_path(root, source.get(path_name))
    digest = source.get(hash_name)
    _require(isinstance(digest, str) and HEX.fullmatch(digest) and sha(path) == digest,
             f"Tier bound evidence changed: {path_name}")
    return path, _read(path)


def _ids(values, label, maximum=0xFFFF):
    _require(isinstance(values, list) and all(type(v) is int and 0 < v <= maximum for v in values)
             and len(values) == len(set(values)), f"Invalid unique original IDs: {label}")
    return values


def _raw_roots(raw):
    if raw == "":
        return []
    _require(isinstance(raw, str) and all(re.fullmatch(r"[0-9]+", v) for v in raw.split(';')),
             "Invalid original tier root vector")
    return _ids(list(map(int, raw.split(';'))), 'effect roots', 0xFFFFFFFF)


def _index(rows, field, maximum, label):
    _require(isinstance(rows, list) and len(rows) <= maximum, f"Unbounded {label}")
    result = {}
    for item in rows:
        _require(isinstance(item, dict) and field in item and item[field] not in result,
                 f"Repeated or absent {label} identity")
        result[item[field]] = item
    return result


def _validate_export(export, proof, baseline):
    _require(export.get('SchemaVersion') == 1 and export.get('ReadOnly') is True
             and export.get('Kind') == 'weapon-expert-level-range-input-source-nominations'
             and proof.get('SchemaVersion') == 1 and proof.get('Completed') is True
             and proof.get('ReadOnly') is True, 'Unsupported read-only tier export/proof')
    for field in ('GameSha256', 'PackageIndexSha256'):
        _require(export.get(field) == proof.get(field) == baseline[field], 'Tier resource identity differs')
    _require(export.get('CoreSha256') == proof.get('CoreSha256') and HEX.fullmatch(export['CoreSha256']),
             'Tier static Core identity differs')
    _require(export.get('SourceInfo') == proof.get('SourceInfo'), 'Tier proof source metadata differs')
    source_info = _index(export['SourceInfo'], 'Name', 64, 'tier source metadata')
    for original in baseline['Sources']:
        current = source_info.get(original['Name'], {})
        _require(all(current.get(k) == original[k] for k in ('Name','Version','ColumnCount','Sha256','ResourceHash')),
                 'Tier source metadata differs from original inventory')
    original_sha = baseline.get('LinkedContextSource', {}).get('InputInventorySha256')
    _require(export.get('Inventory', {}).get('Sha256') == original_sha,
             'Tier export is not bound to the original inventory behind this linked derivative')
    masks = {row['ClassMask']: row['Name'] for row in baseline['Classes']}
    _require(len(masks) == len(baseline['Classes']) == 21, 'Tier inventory needs all current21 professions')
    terminal = export.get('TerminalExpertLevel')
    _require(type(terminal) is int and 1 <= terminal <= 254, 'Invalid explicit terminal expert level')
    definitions = _index(export.get('ExpertDefinitions'), 'DefinitionId', MAX_DEFINITIONS, 'expert definition')
    spells = _index(export.get('SpellDefinitions'), 'SkillId', MAX_DEFINITIONS, 'spell definition')
    effects = _index(export.get('EffectDefinitions'), 'EffectId', MAX_DEFINITIONS, 'effect definition')
    for collection, source_name, width, id_field in ((definitions,'C_WeaponExpert.ini',18,'DefinitionId'),
            (spells,'C_Spell.ini',87,'SkillId'),(effects,'C_Enchant.ini',63,'EffectId')):
        source = source_info[source_name]
        for identity, item in collection.items():
            fields = item.get('RawFields')
            _require(type(identity) is int and identity > 0 and item.get('ClientKey') == str(identity)
                     and type(item.get('SourceRow')) is int and item['SourceRow'] >= 0
                     and isinstance(fields,list) and len(fields) == width and all(isinstance(v,str) for v in fields)
                     and fields[0] == str(identity) and item.get('SourceSha256') == source['Sha256']
                     and item.get('ResourceHash') == source['ResourceHash']
                     and isinstance(item.get('RawFingerprintSha256'),str) and HEX.fullmatch(item['RawFingerprintSha256']),
                     f'Tier original definition/source mismatch: {id_field}/{identity}')
    ranges = _index(export.get('LevelRanges'), 'RangeId', MAX_RANGES, 'tier ranges')
    by_branch = {}
    for item in ranges.values():
        mask, side, low, high = (item.get(k) for k in ('OwnerClassMask','Branch','FromLevel','ToLevel'))
        _require(type(mask) is int and mask in masks and type(side) is int and side in (0,1)
                 and item.get('Profession') == masks[mask] and type(low) is int and type(high) is int
                 and 1 <= low <= high <= terminal and item['RangeId'] == f'{mask}:{side}:{low}-{high}'
                 and item.get('Qualified') is True and item.get('BothEndpointsProjected') is True
                 and item.get('ProbeOnly') is True and item.get('CommonAllocationEmpty') is True
                 and item.get('ProbeOppositeBranchLevel') == 1 and item.get('Diagnostic') is None
                 and item.get('ProbeCharacterLevel') == export.get('CharacterLevelProbe'), 'Invalid qualified tier interval')
        _ids(item.get('GrantedSkills'), 'tier grants')
        effective = _ids(item.get('EffectiveRegistrationCandidates'), 'effective registrations')
        swaps = item.get('Swaps')
        _require(isinstance(swaps,list), 'Tier swaps need an explicit array')
        seen_from = set()
        for pair in swaps:
            _require(set(pair) == {'From','To'} and type(pair['From']) is int and type(pair['To']) is int
                     and 0 < pair['From'] <= 0xFFFF and 0 < pair['To'] <= 0xFFFF and pair['From'] != pair['To']
                     and pair['From'] not in seen_from and pair['From'] not in effective
                     and pair['To'] in item['GrantedSkills'], 'Invalid tier replacement')
            seen_from.add(pair['From'])
        expected_definitions = {v['DefinitionId'] for v in definitions.values() if v['ClassMask'] == mask and v['Branch'] == side}
        roots = _index(item.get('DefinitionRoots'), 'DefinitionId', MAX_DEFINITIONS, 'tier root selection')
        _require(set(roots) == expected_definitions and roots, 'Tier interval omitted a Route definition')
        for identity, selected in roots.items():
            for level in (low,high):
                expected = []
                for lane in definitions[identity]['Lanes']:
                    tier = next((v for v in lane['Tiers'] if level <= v['UpperLevel']), None)
                    if tier:
                        expected.extend(tier['EffectIds'])
                _require(selected['EffectIds'] == list(dict.fromkeys(expected)), 'Tier roots differ from full lane endpoints')
        by_branch.setdefault((mask,side),[]).append(item)
    _require(set(by_branch) == {(mask,side) for mask in masks for side in (0,1)}, 'Tier evidence omitted a profession/branch')
    for selected in by_branch.values():
        expected_low = 1
        for item in sorted(selected,key=lambda v:v['FromLevel']):
            _require(item['FromLevel'] == expected_low, 'Tier ranges overlap or have a gap')
            expected_low = item['ToLevel']+1
        _require(expected_low == terminal+1, 'Tier ranges omit terminal expert level')
    registrations = _index(export.get('RegistrationContexts'), 'Key', MAX_CONTEXTS, 'tier registration contexts')
    linked = _index(export.get('LinkedContexts'), 'Key', MAX_CONTEXTS, 'tier linked contexts')
    for context in registrations.values():
        mask,side,sid = (context.get(k) for k in ('OwnerClassMask','Branch','SkillId'))
        _require(context.get('Key') == f'{mask}:{side}:{sid}' and sid in spells
                 and mask in masks and side in (0,1) and context.get('Profession') == masks[mask]
                 and context.get('RegistrationNominationOnly') is True and context.get('DirectInputAcceptance') is False
                 and context.get('NativeRegisteredValue') is None and context.get('Sources'), 'Invalid tier registration nomination')
        for origin in context['Sources']:
            interval = ranges.get(origin.get('RangeId'))
            _require(interval and interval['OwnerClassMask'] == mask and interval['Branch'] == side
                     and origin.get('FromLevel') == interval['FromLevel'] and origin.get('ToLevel') == interval['ToLevel']
                     and sid in interval['EffectiveRegistrationCandidates'] and origin.get('RequiresActualNativeRegistration') is True,
                     'Tier registration origin differs from exact owner/branch/range')
            kind = origin.get('SourceKind')
            if kind == 'current-level-ability-candidate':
                _require(origin.get('ProbeCharacterLevel') == export['CharacterLevelProbe'], 'Tier ability probe level differs')
                continue
            _require(kind in ('weapon-expert-grant','weapon-expert-replacement'), 'Unknown tier registration origin')
            paths = origin.get('EffectPath')
            selected = next((v['EffectIds'] for v in interval['DefinitionRoots'] if v['DefinitionId'] == origin.get('DefinitionId')),None)
            _require(origin.get('RootEffectIds') == selected and isinstance(paths,list) and paths
                     and paths[0] in selected and paths[-1] == origin.get('TerminalEffectId'), 'Invalid tier grant root path')
            for parent,child in zip(paths,paths[1:]):
                _require(any(v['Kind'] == 1082 and len(v['Parameters']) == 6 and 100 <= v['Parameters'][0] <= 32767
                             and v['Parameters'][1] == child and v['Parameters'][2] == -2 and v['Parameters'][3:] == [0,0,0]
                             for v in effects[parent]['Macros']), 'Unqualified permanent-child tier origin')
            markers = [v for v in effects[paths[-1]]['Macros'] if v['Kind'] == origin.get('MacroKind') and v['SourceSlot'] == origin.get('SourceSlot')]
            _require(len(markers) == 1 and markers[0]['Parameters'] == origin.get('RawParameters'), 'Tier grant macro differs from original')
            p = markers[0]['Parameters']
            _require(len(p) == 6 and all(type(v) in (int,float) and int(v) == v for v in p), 'Invalid original grant parameters')
            if kind == 'weapon-expert-replacement':
                _require(origin['MacroKind'] == 2304 and any(p[i] in origin['ReplacedFrom'] and p[i+1] == sid for i in (0,2,4)),
                         'Tier replacement does not originate from exact2304 pair')
            else:
                _require(origin['MacroKind'] == 2301 and sid in p[:3] and p[3] in (0,1) and p[4:] == [0,0],
                         'Tier grant does not originate from exact2301 parameters')
    for context in linked.values():
        mask,side,sid = (context.get(k) for k in ('OwnerClassMask','Branch','ChildSkillId'))
        _require(context.get('Key') == f'{mask}:{side}:{sid}' and mask in masks and side in (0,1) and sid in spells
                 and context.get('DirectInput') is False and context.get('Accepted') is False and context.get('Sources'),
                 'Invalid tier child nomination')
        for origin in context['Sources']:
            interval = ranges.get(origin.get('RangeId'))
            path = origin.get('SkillPath')
            _require(interval and interval['OwnerClassMask'] == mask and interval['Branch'] == side
                     and (origin.get('FromLevel'),origin.get('ToLevel')) == (interval['FromLevel'],interval['ToLevel'])
                     and isinstance(path,list) and 2 <= len(path) <= 12 and len(path) == len(set(path))
                     and path[0] == origin.get('SeedSkillId') and path[-2:] == [origin.get('ParentSkillId'),sid]
                     and path[0] in interval['EffectiveRegistrationCandidates'], 'Tier child seed/path/range differs')
            for parent,child in zip(path,path[1:]):
                raw = spells[parent]['RawFields'][52]
                match = re.fullmatch(r'([0-9]+)\$([0-9]+)\$([01])',raw)
                _require(match and int(match[1]) == child and 0 < int(match[2]) <= 0xFFFF, 'Tier child path lacks original link')
            _require(origin.get('RawLink') == spells[path[-2]]['RawFields'][52]
                     and origin.get('ChildSkillId') == sid and origin.get('MaximumTriggers') == int(match[2])
                     and origin.get('Control') == int(match[3])
                     and origin.get('ParentRootEffectIds') == _raw_roots(spells[path[-2]]['RawFields'][62])
                     and origin.get('ChildRootEffectIds') == _raw_roots(spells[sid]['RawFields'][62]),
                     'Tier child original link/root vectors differ')
    return {'Export':export,'Proof':proof,'Ranges':ranges,'Registrations':registrations,'Linked':linked,'Spells':spells}


def tier_data(inventory, root):
    if not TIER_FIELDS.intersection(inventory):
        return None
    _require(TIER_FIELDS <= inventory.keys() and type(inventory.get('TierContextSchemaVersion')) is int
             and inventory['TierContextSchemaVersion'] == 1,
             'Incomplete or unsupported tier inventory schema')
    source = inventory['TierContextSource']
    _, baseline = _bound_file(root,source,'InputInventory','InputInventorySha256')
    export_path, export = _bound_file(root,source,'CatalogEvidence','CatalogEvidenceSha256')
    _, proof = _bound_file(root,source,'CatalogProof','CatalogProofSha256')
    _require({k:v for k,v in inventory.items() if k not in TIER_FIELDS} == baseline,
             'Tier derivative changed original Classes/Sources/old Linked fields or metadata')
    _require(proof.get('OutputSha256') == sha(export_path), 'Tier Catalog proof does not identify the exact frozen export')
    for field in ('CoreSha256','GameSha256','PackageIndexSha256'):
        _require(source.get(field) == export.get(field), 'Tier source identity differs from frozen static export')
    _require(inventory['TierRanges'] == export.get('LevelRanges')
             and inventory['TierRegistrationContexts'] == export.get('RegistrationContexts')
             and inventory['TierLinkedContexts'] == export.get('LinkedContexts'), 'Tier derivative changed frozen nomination arrays')
    result = _validate_export(export,proof,baseline)
    result['Source'] = source
    return result


def make_derivative(baseline, input_path, evidence_path, proof_path, root):
    _require(not TIER_FIELDS.intersection(baseline), 'Do not re-augment an existing tier derivative')
    export, proof = _read(evidence_path), _read(proof_path)
    _require(proof.get('OutputSha256') == sha(evidence_path), 'Catalog proof identifies a different tier export')
    _validate_export(export,proof,baseline)
    def relative(path):
        return Path(path).resolve().relative_to(root.resolve()).as_posix()
    output = copy.deepcopy(baseline)
    output.update(TierContextSchemaVersion=1,
        TierContextSource={'InputInventory':relative(input_path),'InputInventorySha256':sha(input_path),
            'CatalogEvidence':relative(evidence_path),'CatalogEvidenceSha256':sha(evidence_path),
            'CatalogProof':relative(proof_path),'CatalogProofSha256':sha(proof_path),
            'CoreSha256':export['CoreSha256'],'GameSha256':export['GameSha256'],
            'PackageIndexSha256':export['PackageIndexSha256'],
            'Boundary':'Immutable static current21/42 selected-Route interval nominations; actual saved Profile selects one range. No native registration, account/rank change, typed trigger qualification or passed mark. Static Core is not the native runtime build pin.'},
        TierRanges=copy.deepcopy(export['LevelRanges']),
        TierRegistrationContexts=copy.deepcopy(export['RegistrationContexts']),
        TierLinkedContexts=copy.deepcopy(export['LinkedContexts']))
    tier_data(output,root)
    return output


def native_qualification(inventory, source, skill, root, *, conditional=False):
    """Exact saved selected branch/level authority for one actual invocation."""
    _require(type(skill) is int and 0 < skill <= 0xFFFF and type(conditional) is bool,
             'Native qualification needs a typed skill and conditional-source flag')
    data = tier_data(inventory,root)
    _require(data is not None, 'Native ordinary review requires an immutable tier inventory; fixed60 projection is not authority')
    profile = source.get('Profile',{})
    mask = profile.get('ClassMask')
    expert = profile.get('WeaponExpert',{})
    side = expert.get('SelectedBranch')
    branches = expert.get('Weapons',{}).get(str(mask))
    _require(type(mask) is int and type(side) is int and side in (0,1)
             and isinstance(branches,list) and len(branches) == 2, 'Saved actual selected expert branch is unavailable')
    level = branches[side].get('Level')
    _require(type(level) is int and type(profile.get('Level')) is int
             and profile['Level'] == data['Export']['CharacterLevelProbe'],
             'Actual character/expert level is absent or differs from this explicit character-level source probe')
    matches = [v for v in data['Ranges'].values() if v['OwnerClassMask'] == mask and v['Branch'] == side
               and v['FromLevel'] <= level <= v['ToLevel']]
    _require(len(matches) == 1, 'Actual selected expert level does not identify one qualified interval')
    selected = matches[0]
    definition = next((s for p in inventory['Classes'] if p['ClassMask'] == mask
                       for s in p['Skills'] if s['SkillId'] == skill),None)
    _require(not definition or definition.get('IncludedBy') != 'common-effective-registration',
             'Dedicated native route cannot become an ordinary tier input')
    _require(not definition or not definition.get('ControllerChoices'),
             'Controller selection cannot become an ordinary tier input')
    relevant = skill in selected['EffectiveRegistrationCandidates']
    _require(relevant or conditional, 'Skill is not registered by the actual selected expert interval')
    _require(skill not in {v['From'] for v in selected['Swaps']}, 'Original key is replaced at actual selected expert level')
    granted = source.get('GrantedSkills')
    swaps = source.get('SwappedSkills')
    _require(isinstance(granted,list) and isinstance(swaps,dict), 'Saved actual grant/replacement source view is unavailable')
    route_ranges = [v for v in data['Ranges'].values() if v['OwnerClassMask'] == mask and v['Branch'] == side]
    possible_grants = {v for item in route_ranges for v in item['GrantedSkills']}
    possible_from = {v['From'] for item in route_ranges for v in item['Swaps']}
    expected_swaps = {v['From']:v['To'] for v in selected['Swaps']}
    actual_swaps = {int(k):v for k,v in swaps.items()}
    _require(set(granted).intersection(possible_grants) == set(selected['GrantedSkills'])
             and {k:v for k,v in actual_swaps.items() if k in possible_from} == expected_swaps,
             'Saved actual grants/replacements contradict its selected expert level; no cross-tier union')
    return {'SchemaVersion':1,'Source':copy.deepcopy(data['Source']),'ClassMask':mask,'Branch':side,
        'ActualCharacterLevel':profile['Level'],'ActualExpertLevel':level,'SkillId':skill,
        'RangeId':selected['RangeId'],'FromLevel':selected['FromLevel'],'ToLevel':selected['ToLevel'],
        'SourceKind':'conditional-owned-grant' if conditional and not relevant else 'actual-selected-expert-interval',
        'ConditionalGrantStillRequiresIndependentProof':bool(conditional),'SelectedRange':copy.deepcopy(selected),
        'Boundary':'Saved actual Profile and exact source grant/swap consistency only; native positive rank/input/End/effect and conditional source still independently required.'}


def linked_qualification(inventory, source, parent, child, root, *, seed=None):
    """Select current-level parent/link nominations; typed execution remains separate.

    A caller with a recursive/temporary parent must explicitly prove its seed
    and intermediary route. This helper never invents a child's native rank.
    """
    _require(type(parent) is int and type(child) is int and 0 < parent <= 0xFFFF and 0 < child <= 0xFFFF
             and parent != child and (seed is None or type(seed) is int and 0 < seed <= 0xFFFF),
             'Linked qualification needs separate typed parent/child/seed skill IDs')
    data = tier_data(inventory,root)
    _require(data is not None, 'Tier-linked qualification requires immutable tier sources')
    profile = source.get('Profile',{})
    mask = profile.get('ClassMask')
    side = profile.get('WeaponExpert',{}).get('SelectedBranch')
    context = data['Linked'].get(f'{mask}:{side}:{child}')
    _require(context is not None, 'No tier-linked nomination for this owner/branch/child')
    candidates = [v for v in context['Sources'] if v['ParentSkillId'] == parent
                  and (seed is None or v['SeedSkillId'] == seed)]
    matches = []
    registration = None
    for route in candidates:
        if seed is None and route['SeedSkillId'] != parent:
            continue
        try:
            qualified = native_qualification(inventory,source,route['SeedSkillId'],root)
        except ValueError:
            continue
        if qualified['RangeId'] == route['RangeId']:
            matches.append(route)
            registration = qualified
    _require(matches and registration is not None, 'No exact linked parent/seed route at actual selected expert level')
    return {'SchemaVersion':1,'Source':copy.deepcopy(data['Source']),'Key':context['Key'],
            'ActualRegistration':registration,'Routes':copy.deepcopy(matches),
            'Boundary':'Actual-level legal source nomination only; full typed graph, exact parent input and child result/End independently required. No child registration inferred.'}


def normalized_linked(data):
    """Candidate naming compatibility only; no full typed/runtime qualification."""
    families = {'linked-ground-field-candidate':'current-explicit-linked-ground-field',
        'linked-orbit-candidate':'current-explicit-linked-orbit','linked-self-command-candidate':'current-explicit-linked-self-command',
        'linked-target-anchor-candidate':'current-explicit-linked-target-anchor'}
    result = {}
    for key, item in data['Linked'].items():
        context = {k:copy.deepcopy(v) for k,v in item.items() if k not in ('Sources','Accepted','Profession')}
        context['SkillId'] = context['ChildSkillId']
        context['Sources'] = []
        for source in item['Sources']:
            route = copy.deepcopy(source)
            family = families.get(route['FamilyCandidate'],'unresolved-linked-family')
            if route['FamilyCandidate'] == 'linked-projectile-candidate':
                parent = data['Spells'][route['ParentSkillId']]
                family = ('current-explicit-linked-impact-projectile' if parent['RawFields'][28] == '2'
                          else 'current-explicit-linked-directional-projectile')
            route.update(FamilyCandidate=family,SeedInputKind='branch-registration',SeedControllerParentSkillIds=[],
                         ShapeFormulaKey=data['Export']['ShapeFormulaKey'])
            context['Sources'].append(route)
        result[key] = context
    return result


def qualify_existing_rows(inventory, rows, summary, records, root):
    data = tier_data(inventory,root)
    if data is None:
        return rows,summary,[],[]
    own = {(p['ClassMask'],s['SkillId']):s for p in inventory['Classes'] for s in p['Skills']}
    changes, appenditions, result = [],[],copy.deepcopy(rows)
    existing = {v['Key'] for v in rows}
    def nomination(row_key):
        registration = data['Registrations'].get(row_key)
        if registration:
            definition = own.get((registration['OwnerClassMask'],registration['SkillId']))
            if (definition and definition.get('IncludedBy') != 'common-effective-registration'
                    and not definition.get('ControllerChoices') and definition.get('TargetMode') is not None):
                return 'direct',registration
        if row_key in data['Linked']:
            return 'linked',data['Linked'][row_key]
        return None,None
    for row in result:
        if row['Counted'] or row['Status'] == '已通过':
            continue
        kind, context = nomination(row['Key'])
        if context is None:
            continue
        before = copy.deepcopy(row)
        levels = sorted({(v['FromLevel'],v['ToLevel']) for v in context['Sources']})
        level_text = '、'.join(f'{a}–{b}' for a,b in levels)
        row.update(Counted=True,Status='待验')
        if kind == 'linked':
            parents = sorted({v['ParentSkillId'] for v in context['Sources']})
            row.update(InputKind='条件触发子技',Issue=f'专精等级{level_text}的合法父来源'+','.join(map(str,parents))+'；须实际档位、完整typed触发合同及准确子结果独审，不能直接输入子技')
        else:
            row.update(InputKind='按合法专精档位施放',Issue=f'专精等级{level_text}合法登记候选；须按本次Profile所选支实际Level核正登记、目标/资源/冷却与完整结束，不跨档施放')
        provenance = {'Kind':'tier-registration' if kind == 'direct' else 'tier-linked',
                      'Contexts':[copy.deepcopy(context)]}
        changes.append({'Key':row['Key'],'Before':before,'After':copy.deepcopy(row),'Provenance':provenance})
    for row_key in sorted(set(data['Registrations'])|set(data['Linked']),key=lambda v:tuple(map(int,v.split(':')))):
        kind,context = nomination(row_key)
        if row_key not in existing and context:
            appenditions.append({'Key':row_key,'Kind':'TierRegistrationContext' if kind == 'direct' else 'TierLinkedContext',
                'Context':copy.deepcopy(context),'Boundary':'Separate explicit append migration required; not inserted into Skills or counted here.'})
    by_key = {v['Key']:v for v in result}
    _require(len(by_key) == len(rows), 'Tier qualification duplicated or removed a key')
    for old in rows:
        _require(not old['Counted'] or by_key[old['Key']] == old, 'Tier qualification changed an already counted/passed row')
    updated = []
    for previous in summary:
        selected = [v for v in result if v['ClassMask'] == previous['ClassMask']]
        counted = [v for v in selected if v['Counted']]
        counts = Counter(v['Status'] for v in counted)
        updated.append({**previous,'InputContexts':len(counted),'Passed':counts['已通过'],'Failed':counts['失败'],
            'Pending':counts['待验']+counts['待复验'],'Special':sum(v['Status'] == '专项验证' for v in selected),
            'Unresolved':sum(v['Status'] == '来源待核' for v in selected)})
    return result,updated,changes,appenditions
