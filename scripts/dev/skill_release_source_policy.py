"""Versioned current-source overlay; historical native reviews stay immutable.

The initial policy supports the current bounded whole-Route lane-tail change.
Old1..89 projections are reused only after exact raw/static identity checks.
This module is not a native reviewer and cannot manufacture a passed record.
"""
import copy
from collections import Counter
import hashlib
import json
from pathlib import Path

from skill_release_tiers import tier_data

VERSION = 'bounded-route-lane-tail-v1'
KIND = 'current-qualification-source-policy'


def require(value, message):
    if not value:
        raise ValueError('Current source policy: ' + message)


def read(path):
    return json.loads(Path(path).read_text(encoding='utf-8-sig'))


def digest(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def canonical(value):
    return json.dumps(value, ensure_ascii=False, sort_keys=True, separators=(',', ':'))


def fingerprint(value):
    return hashlib.sha256(canonical(value).encode('utf-8')).hexdigest()


def bound(root, value):
    require(isinstance(value, dict) and set(value) == {'Path', 'Sha256'}, 'exact file binding required')
    path = (root / value['Path']).resolve()
    require(not Path(value['Path']).is_absolute() and path.is_relative_to(root)
            and path.relative_to(root).as_posix() == value['Path']
            and digest(path) == value['Sha256'], 'bound path/hash changed')
    return path


def binding(root, path):
    path = Path(path).resolve()
    require(path.is_relative_to(root), 'input leaves workspace')
    return {'Path': path.relative_to(root).as_posix(), 'Sha256': digest(path)}


def qualifier_binding(root):
    executed = Path(__file__).resolve()
    code_hash = digest(executed)
    frozen = root / 'work/tmp/source-policy-qualifiers' / code_hash / executed.name
    frozen.parent.mkdir(parents=True, exist_ok=True)
    if not frozen.exists():
        with frozen.open('xb') as stream:
            stream.write(executed.read_bytes())
    require(digest(executed) == digest(frozen) == code_hash, 'qualifier changed while freezing')
    return binding(root, frozen)


def _roots(definition, level):
    maximum = max(tier['UpperLevel'] for lane in definition['Lanes'] for tier in lane['Tiers'])
    require(1 <= level <= maximum, 'level outside bounded whole Route; no unbounded terminal fallback')
    roots = []
    for lane in definition['Lanes']:
        tiers = lane['Tiers']
        require(tiers and [v['UpperLevel'] for v in tiers] == sorted({v['UpperLevel'] for v in tiers}),
                'empty or unordered lane')
        selected = next((v for v in tiers if level <= v['UpperLevel']), tiers[-1])
        roots.extend(selected['EffectIds'])
    return list(dict.fromkeys(roots))


def _current_data(old, current, proof):
    """Verify new data separately; never pass tail-retaining data to the oldv1 validator."""
    reference = old['Export']
    require(current.get('SchemaVersion') == proof.get('SchemaVersion') == 1
            and current.get('ReadOnly') is True and proof.get('ReadOnly') is True
            and proof.get('Completed') is True and current.get('Kind') == reference['Kind'],
            'complete actual current static export required')
    for name in ('GameSha256', 'PackageIndexSha256', 'SourceInfo', 'CharacterLevelProbe',
                 'ShapeFormulaKey', 'TerminalExpertLevel', 'ExpertDefinitions', 'EffectDefinitions'):
        require(current.get(name) == reference[name], 'policy cannot change canonical raw/static identity: ' + name)
    require({v['SkillId']:v for v in current['SpellDefinitions']} == {v['SkillId']:v for v in reference['SpellDefinitions']},
            'canonical spell definitions changed')
    require(proof['SourceInfo'] == current['SourceInfo'] and proof['CoreSha256'] == current['CoreSha256']
            and all(proof[k] == current[k] for k in ('GameSha256', 'PackageIndexSha256')),
            'current source proof identity differs')
    definitions = {v['DefinitionId']: v for v in current['ExpertDefinitions']}
    old_ranges = old['Export']['LevelRanges']
    ranges, references = {}, {}
    for item in current['LevelRanges']:
        identity = item['RangeId']
        require(identity not in ranges and item['Qualified'] is True and item['BothEndpointsProjected'] is True
                and item['ProbeOnly'] is True and item['CommonAllocationEmpty'] is True
                and item['ProbeOppositeBranchLevel'] == 1 and item['Diagnostic'] is None
                and item['ProbeCharacterLevel'] == current['CharacterLevelProbe']
                and identity == f"{item['OwnerClassMask']}:{item['Branch']}:{item['FromLevel']}-{item['ToLevel']}",
                'unqualified or duplicate current interval')
        owned = [v for v in definitions.values() if v['ClassMask'] == item['OwnerClassMask'] and v['Branch'] == item['Branch']]
        expected = [{'DefinitionId': v['DefinitionId'], 'EffectIds': _roots(v, item['FromLevel'])} for v in owned]
        require(owned and item['DefinitionRoots'] == expected
                and all(_roots(v, item['ToLevel']) == entry['EffectIds'] for v, entry in zip(owned, expected)),
                'current interval differs from explicit bounded lane-tail policy')
        matching = [v for v in old_ranges if v['OwnerClassMask'] == item['OwnerClassMask'] and v['Branch'] == item['Branch']
                    and v['DefinitionRoots'] == expected]
        require(matching, 'new root combination needs a separately reviewed source contract')
        signature = lambda v: {k: v[k] for k in ('GrantedSkills', 'Swaps', 'EffectiveRegistrationCandidates')}
        require(all(signature(v) == signature(matching[0]) for v in matching)
                and signature(item) == signature(matching[0]), 'changed root grant/swap/registration mapping')
        ranges[identity], references[identity] = item, matching[0]
    require(len(ranges) == len(old_ranges), 'this policy preserves the explicit interval identities')
    require(set(ranges) == {v['RangeId'] for v in old_ranges}, 'interval coverage or identity changed')
    # Current grants/links must be the exact already-validated raw source graph
    # for each selected root vector, with only its interval identity rebound.
    collections = {}
    for name in ('RegistrationContexts', 'LinkedContexts'):
        expected = {}
        for interval, original in references.items():
            target = ranges[interval]
            for context in reference[name]:
                origins = [v for v in context['Sources'] if v['RangeId'] == original['RangeId']]
                if not origins:
                    continue
                entry = expected.setdefault(context['Key'], {**copy.deepcopy(context), 'Sources': []})
                for origin in origins:
                    entry['Sources'].append({**copy.deepcopy(origin), 'RangeId': interval,
                                             'FromLevel': target['FromLevel'], 'ToLevel': target['ToLevel']})
        supplied = {v['Key']: v for v in current[name]}
        require(len(supplied) == len(current[name]) and supplied.keys() == expected.keys(), 'current context key closure differs')
        for key, value in expected.items():
            normalized = lambda v: {**v, 'Sources': sorted(v['Sources'], key=canonical)}
            require(normalized(supplied[key]) == normalized(value), 'current source path differs: ' + key)
        collections[name] = supplied
    return {'Ranges': ranges, **collections}


def load_policy(path, inventory_path, ledger, root):
    policy = read(path)
    require(policy.get('SchemaVersion') == 1 and policy.get('Kind') == KIND
            and policy.get('PolicyVersion') == VERSION and policy.get('TemplateOnly') is not True,
            'unsupported or unbound policy declaration')
    require(bound(root, policy['LegacyInventory']) == inventory_path.resolve(), 'historical inventory changed')
    require(digest(bound(root, policy['QualifierImplementation'])) == digest(Path(__file__)),
            'this policy is bound to another qualifier implementation; create an explicit new policy version binding')
    old = tier_data(read(inventory_path), root)
    export_path, proof_path = (bound(root, policy[k]) for k in ('CurrentExport', 'CurrentExportProof'))
    current, proof = read(export_path), read(proof_path)
    require(proof['OutputSha256'] == digest(export_path), 'actual current export/proof hash differs')
    product = read(bound(root, policy['RuntimeBuildProof']))
    sources_path = bound(root, policy['RuntimeSourceManifest'])
    sources = read(sources_path)
    implementation = bound(root, policy['PolicyImplementation'])
    require(policy['PolicyImplementation']['Path'].startswith('work/tmp/'), 'freeze the policy implementation under work/tmp')
    source_map = {v['Path'].replace('\\', '/'): v['Hash'].lower() for v in sources}
    require(source_map.get(policy['PolicySourcePath']) == digest(implementation)
            and product['SourceManifestSha256'].lower() == digest(sources_path)
            and product['Core'].lower() == current['CoreSha256'].lower() and product['SourcesFrozen'] is True
            and product.get('CompilerExitCode', product.get('BuildExitCode', product.get('ExitCode'))) == 0,
            'policy implementation is not bound to this actual product/source export')
    bound(root, policy['BaselineView'])
    prefix = policy['HistoricalPrefix']
    require(type(prefix['RecordCount']) is int and 0 <= prefix['RecordCount'] <= len(ledger['Records'])
            and fingerprint(ledger['Records'][:prefix['RecordCount']]) == prefix['RecordsSha256'],
            'immutable historical record prefix changed')
    return policy, _current_data(old, current, proof), old


def prepare_policy(args, root, load_ledger):
    """Called only after the real new export exists; no placeholder pins accepted."""
    ledger = load_ledger(args.ledger)
    document = {'SchemaVersion': 1, 'Kind': KIND, 'PolicyVersion': VERSION,
        **{key: binding(root, value) for key, value in {
            'LegacyInventory': args.inventory, 'CurrentExport': args.current_export,
            'CurrentExportProof': args.current_export_proof, 'RuntimeBuildProof': args.product_proof,
            'RuntimeSourceManifest': args.product_sources, 'PolicyImplementation': args.policy_implementation,
            'BaselineView': args.baseline_view}.items()},
        'PolicySourcePath': 'src/server/Shared/Impact.Gameplay.Core/Domain/WeaponExpert.cs',
        'QualifierImplementation': qualifier_binding(root),
        'HistoricalPrefix': {'RecordCount': len(ledger['Records']), 'RecordsSha256': fingerprint(ledger['Records'])},
        'Boundary': 'Explicit local bounded Route lane-tail policy. Historical formal inventory and native facts stay unchanged. Current source eligibility is separate from a new native pass.'}
    output = args.output.resolve()
    require(output.is_relative_to(root / 'work/tmp') and not output.exists(), 'use a new policy file under work/tmp')
    # Validate without writing a temporary/fictitious current source file.
    output.parent.mkdir(parents=True, exist_ok=True)
    with output.open('x', encoding='utf-8') as stream:
        json.dump(document, stream, ensure_ascii=False, indent=2); stream.write('\n')
    load_policy(output, args.inventory, ledger, root)
    print(json.dumps({'Policy': binding(root, output), 'HistoricalRecords': len(ledger['Records'])}))


def _actual_source(record, root):
    hashes = {v['Path']: v['Sha256'] for v in record['EvidenceHashes']}
    candidates = []
    for name in record['Evidence']:
        if '/sources-' not in name or not name.endswith('.json'):
            continue
        path = bound(root, {'Path': name, 'Sha256': hashes[name]})
        source = read(path); profile = source.get('Profile', {})
        if profile.get('ClassMask') == record['ClassMask'] and profile.get('WeaponExpert', {}).get('SelectedBranch') == record['Branch']:
            candidates.append((source, {'Path': name, 'Sha256': hashes[name]}))
    require(len(candidates) == 1, 'one exact saved source is required for a passed key')
    return candidates[0]


def apply_policy(view, ledger, path, inventory_path, root):
    policy, data, old = load_policy(path, inventory_path, ledger, root)
    latest = {f"{r['ClassMask']}:{r['Branch']}:{r['SkillId']}": r for r in ledger['Records']}
    historical = copy.deepcopy(view['Summary'])
    details, changes, checked = [], [], []
    current_ranges = list(data['Ranges'].values())
    for row in view['Skills']:
        if not row['Counted']:
            continue  # Dedicated/unresolved sources are never promoted here.
        key = row['Key']; before = copy.deepcopy(row)
        contexts = [data[name][key] for name in ('RegistrationContexts', 'LinkedContexts') if key in data[name]]
        detail = {'Key': key, 'PolicyVersion': VERSION, 'Status': 'pending-current-source' if contexts else 'no-current-tier-source',
                  'NominationRangeIds': sorted({v['RangeId'] for c in contexts for v in c['Sources']})}
        if row['Status'] == '已通过':
            record = latest[key]; source, original = _actual_source(record, root)
            profile = source['Profile']; expert = profile['WeaponExpert']; level = expert['Weapons'][str(record['ClassMask'])][record['Branch']]['Level']
            selected = [v for v in current_ranges if v['OwnerClassMask'] == record['ClassMask'] and v['Branch'] == record['Branch']
                        and v['FromLevel'] <= level <= v['ToLevel']]
            require(len(selected) == 1 and profile['Level'] == old['Export']['CharacterLevelProbe'], 'actual saved level has no exact current interval')
            selected = selected[0]
            related = [v for v in current_ranges if v['OwnerClassMask'] == record['ClassMask'] and v['Branch'] == record['Branch']]
            possible_grants = {v for interval in related for v in interval['GrantedSkills']}
            possible_from = {v['From'] for interval in related for v in interval['Swaps']}
            actual_swaps = {int(k): v for k, v in source['SwappedSkills'].items()}
            profile_matches = (set(source['GrantedSkills']).intersection(possible_grants) == set(selected['GrantedSkills'])
                and {k:v for k,v in actual_swaps.items() if k in possible_from} == {v['From']:v['To'] for v in selected['Swaps']})
            previous = [v for v in old['Ranges'].values() if v['OwnerClassMask'] == record['ClassMask'] and v['Branch'] == record['Branch']
                        and v['FromLevel'] <= level <= v['ToLevel']]
            same_tier = len(previous) == 1 and previous[0]['DefinitionRoots'] == selected['DefinitionRoots']
            legal = record['SkillId'] in selected['EffectiveRegistrationCandidates']
            trigger = record.get('TriggerSource')
            if trigger:
                context = data['LinkedContexts'].get(key, {})
                legal = any(v['RangeId'] == selected['RangeId'] and all(v.get(k) == trigger.get(k) for k in
                    ('SeedSkillId','ParentSkillId','ChildSkillId','SkillPath','RawLink','ParentRootEffectIds','ChildRootEffectIds') if k in trigger)
                    for v in context.get('Sources', [])) or same_tier
                # Already validated historical Road/event/temporary-parent
                # families remain reusable only with identical selected roots
                # and unchanged canonical raw definitions at the actual level.
            elif record.get('InputKind') == 'conditional-granted-input':
                previous = [v for v in old['Ranges'].values() if v['OwnerClassMask'] == record['ClassMask'] and v['Branch'] == record['Branch']
                            and v['FromLevel'] <= level <= v['ToLevel']]
                legal = len(previous) == 1 and previous[0]['DefinitionRoots'] == selected['DefinitionRoots']
            detail.update(Status='qualified-current-source' if legal and profile_matches else 'requires-source-requalification',
                ActualExpertLevel=level, ActualCharacterLevel=profile['Level'], RangeId=selected['RangeId'],
                ProfileMatchesCurrentTier=profile_matches, NativeReview=record['Review'], SourceSnapshot=original, EvidenceBatch=record['Batch'])
            checked.append(key)
            if not (legal and profile_matches):
                row.update(Status='待复验', EffectStatus='旧版本真实释放已通过；现行来源资格待复核',
                    Issue='旧审核与原生原件保留；当前来源策略下该实际档位不再满足原输入资格，未记作实际施法失败。')
        elif not contexts and (key in old['Registrations'] or key in old['Linked']):
            row['Issue'] = '旧来源提名保留；现行策略暂无本分支合法登记/关联来源，继续待核且保留原Key与分母。'
        if row != before:
            changes.append({'Key': key, 'Before': before, 'After': copy.deepcopy(row), 'CurrentQualification': detail})
        details.append(detail)
    for summary in view['Summary']:
        rows = [r for r in view['Skills'] if r['ClassMask'] == summary['ClassMask']]
        counted = [r for r in rows if r['Counted']]; counts = Counter(r['Status'] for r in counted)
        summary.update(InputContexts=len(counted), Passed=counts['已通过'], Failed=counts['失败'], Pending=counts['待验']+counts['待复验'])
    executed = Path(__file__).resolve()
    implementation_hash = digest(executed)
    frozen = root / 'work/tmp/source-policy-qualifiers' / implementation_hash / executed.name
    frozen.parent.mkdir(parents=True, exist_ok=True)
    if not frozen.exists():
        with frozen.open('xb') as stream:
            stream.write(executed.read_bytes())
    require(digest(executed) == digest(frozen) == implementation_hash, 'qualifier implementation changed during the overlay')
    view.update(SourcePolicy={**binding(root, path), 'SchemaVersion': 1, 'Kind': KIND, 'PolicyVersion': VERSION,
                             'QualifierImplementation': binding(root, frozen)},
                HistoricalSummary=historical, CurrentQualification=details, SourcePolicyChanges=changes)
    return {'SchemaVersion': 1, 'Kind': 'current-source-policy-overlay', 'SourcePolicy': view['SourcePolicy'],
            'LegacyInventory': policy['LegacyInventory'], 'CurrentExport': policy['CurrentExport'],
            'CurrentExportProof': policy['CurrentExportProof'], 'HistoricalPrefix': policy['HistoricalPrefix'],
            'CheckedPassedKeys': checked, 'Changes': changes,
            'Boundary': 'Every build dynamically checks each latest passed record at its actual saved branch/level. No historical review, counted flag, key, batch or date is rewritten; not a native failure or new pass. Initial old-inventory formal support is limited to unchanged1..89 tiers; new90 reviews require a separately versioned formal/v2 inventory contract.'}
