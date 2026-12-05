"""Explicit per-review actual character-level sources; no game or persistence.

The immutable v1 inventory and tail/Road/selector interpreters keep their old
meaning. New reviews select an independently bound current Catalog at the exact
saved character level and replay the complete frozen native reviewer.
"""
from __future__ import annotations

import argparse
import copy
import hashlib
import json
import re
import subprocess
import sys
from collections import Counter
from decimal import Decimal
from pathlib import Path

SCHEMA = 1
CATALOG_KIND = 'actual-character-level-registration-source'
POLICY_KIND = 'current-actual-level-registration-policy'
POLICY_VERSION = 'actual-character-level-v1'
STAGE_KIND = 'actual-character-level-source-overlay'
ORDINARY_KIND = 'typed-actual-level-native-release'
DEDICATED_KIND = 'typed-actual-level-dedicated-release'
REVIEW_KINDS = {ORDINARY_KIND, DEDICATED_KIND}
TOOL_NAMES = ('skill_release_actual_levels.py', 'review_actual_level_native_skill_release.py',
              'review_actual_level_dedicated_skill_release.py', 'skill_release_tiers.py',
              'skill_release_source_policy.py', 'export_weapon_expert_input_contexts.ps1')


def require(value, message):
    if not value:
        raise ValueError('Actual-level qualification: ' + message)


def read(path):
    def pairs(items):
        result = {}
        for key, value in items:
            require(key not in result, 'duplicate JSON member ' + key)
            result[key] = value
        return result
    return json.loads(Path(path).read_text(encoding='utf-8-sig'), object_pairs_hook=pairs)


def digest(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def fingerprint(value):
    return hashlib.sha256(json.dumps(value, ensure_ascii=False, sort_keys=True,
                                     separators=(',', ':')).encode()).hexdigest()


def binding(root, path):
    root, path = Path(root).resolve(), Path(path).resolve()
    require(path.is_relative_to(root), 'file leaves workspace')
    return {'Path': path.relative_to(root).as_posix(), 'Sha256': digest(path)}


def bound(root, value):
    root = Path(root).resolve()
    require(isinstance(value, dict) and set(value) == {'Path', 'Sha256'}
            and isinstance(value['Path'], str) and isinstance(value['Sha256'], str)
            and re.fullmatch('[0-9a-f]{64}', value['Sha256']), 'exact lowercase file binding required')
    path = (root / value['Path']).resolve()
    require(not Path(value['Path']).is_absolute() and path.is_relative_to(root)
            and path.relative_to(root).as_posix() == value['Path']
            and digest(path) == value['Sha256'], 'bound path/hash changed')
    return path


def write_new(path, value, root):
    path, root = Path(path).resolve(), Path(root).resolve()
    require(path.is_relative_to(root / 'work/tmp') and not path.exists(), 'use a new file under work/tmp')
    with path.open('x', encoding='utf-8') as stream:
        json.dump(value, stream, ensure_ascii=False, indent=2)
        stream.write('\n')


def _level_metadata(value):
    """Comparison only. The bound actual export and qualification are never edited."""
    if isinstance(value, dict):
        return {key: _level_metadata(item) for key, item in value.items()
                if key not in ('ProbeCharacterLevel', 'CharacterLevelProbe')}
    if isinstance(value, list):
        return [_level_metadata(item) for item in value]
    return value


def catalog_data(root, path, inventory):
    from skill_release_tiers import tier_data
    from skill_release_source_policy import _current_data
    root = Path(root).resolve()
    contract = read(path)
    require(contract.get('SchemaVersion') == SCHEMA and contract.get('Kind') == CATALOG_KIND,
            'explicit actual-level Catalog contract required')
    require(read(bound(root, contract['LegacyInventory'])) == inventory, 'legacy inventory changed')
    old = tier_data(inventory, root)
    require(old is not None, 'immutable original tier inventory required')
    tail = read(bound(root, contract['TailPolicy']))
    require(tail.get('Kind') == 'current-qualification-source-policy'
            and tail.get('PolicyVersion') == 'bounded-route-lane-tail-v1'
            and tail['LegacyInventory'] == contract['LegacyInventory'], 'unchanged bounded tail policy required')
    parent = read(bound(root, tail['CurrentExport']))
    parent_proof = read(bound(root, tail['CurrentExportProof']))
    require(parent_proof['OutputSha256'] == tail['CurrentExport']['Sha256'], 'parent static proof changed')
    _current_data(old, parent, parent_proof)
    export = read(bound(root, contract['CatalogExport']))
    proof = read(bound(root, contract['CatalogProof']))
    require(export.get('SchemaVersion') == proof.get('SchemaVersion') == SCHEMA
            and export.get('ReadOnly') is True and proof.get('ReadOnly') is True
            and proof.get('Completed') is True and export.get('Kind') == parent['Kind']
            and proof.get('OutputSha256') == contract['CatalogExport']['Sha256'], 'complete exact static export/proof required')
    level = export.get('CharacterLevelProbe')
    require(type(level) is int and 1 <= level <= 255 and contract.get('CharacterLevelProbe') == level,
            'actual Catalog character-level probe differs')
    for name in ('GameSha256', 'PackageIndexSha256', 'SourceInfo', 'Inventory', 'ShapeFormulaKey',
                 'TerminalExpertLevel', 'ExpertDefinitions', 'SpellDefinitions', 'EffectDefinitions'):
        require(export.get(name) == parent.get(name), 'canonical raw/static identity changed: ' + name)
    require(proof['SourceInfo'] == export['SourceInfo'] and proof['CoreSha256'] == export['CoreSha256']
            and all(proof[name] == export[name] for name in ('GameSha256', 'PackageIndexSha256')),
            'actual static proof identity differs')
    # Version1 supports any exact character level whose public Catalog has the
    # same already-validated raw registration graph. A changed ability domain
    # needs a new capability; a level or profession is never a success exception.
    for name, identity in (('LevelRanges', 'RangeId'), ('RegistrationContexts', 'Key'), ('LinkedContexts', 'Key')):
        actual = {item[identity]: item for item in export[name]}
        previous = {item[identity]: item for item in parent[name]}
        require(len(actual) == len(export[name]) and actual.keys() == previous.keys()
                and all(_level_metadata(actual[key]) == _level_metadata(previous[key]) for key in actual),
                'actual-level public source graph needs a separately reviewed capability: ' + name)
    ranges = {item['RangeId']: item for item in export['LevelRanges']}
    require(all(item['ProbeCharacterLevel'] == level and item['Qualified'] is True
                and item['BothEndpointsProjected'] is True and item['Diagnostic'] is None for item in ranges.values())
            and not export['Diagnostics'], 'actual-level ranges are incomplete or unqualified')
    for context in export['RegistrationContexts']:
        for origin in context['Sources']:
            if origin['SourceKind'] == 'current-level-ability-candidate':
                require(origin['ProbeCharacterLevel'] == level, 'actual ability origin probe differs')
    product = read(bound(root, contract['RuntimeBuildProof']))
    source_path = bound(root, contract['RuntimeSourceManifest'])
    require(product.get('SourcesFrozen') is True and product['Core'].lower() == export['CoreSha256'].lower()
            and product['SourceManifestSha256'].lower() == digest(source_path)
            and product.get('BuildExitCode', product.get('CompilerExitCode', product.get('ExitCode'))) == 0,
            'static source is not bound to this successful frozen runtime Core')
    core = bound(root, contract['FrozenCore'])
    require(digest(core) == export['CoreSha256'].lower() and Path(export['CorePath']).resolve() == core,
            'exact exported current Core differs')
    require(proof['ToolSha256'].lower() == digest(Path(__file__).resolve().parent / 'export_weapon_expert_input_contexts.ps1'),
            'Catalog exporter implementation differs')
    return contract, export, ranges


def qualify(inventory, source, skill, catalog_path, root, *, dedicated=False):
    contract, export, ranges = catalog_data(root, catalog_path, inventory)
    profile = source.get('Profile', {})
    mask = profile.get('ClassMask'); expert = profile.get('WeaponExpert', {})
    side = expert.get('SelectedBranch'); branches = expert.get('Weapons', {}).get(str(mask))
    require(type(skill) is int and 0 < skill <= 65535 and type(mask) is int
            and type(side) is int and side in (0, 1) and isinstance(branches, list) and len(branches) == 2
            and type(profile.get('Level')) is int and profile['Level'] == export['CharacterLevelProbe'],
            'saved actual character level/selected branch has no exact Catalog')
    level = branches[side].get('Level')
    require(type(level) is int, 'saved selected expert level absent')
    matches = [item for item in ranges.values() if item['OwnerClassMask'] == mask and item['Branch'] == side
               and item['FromLevel'] <= level <= item['ToLevel']]
    require(len(matches) == 1, 'saved selected expert level has no unique bounded interval')
    selected = matches[0]
    definitions = [item for profession in inventory['Classes'] if profession['ClassMask'] == mask
                   for item in profession['Skills'] if item['SkillId'] == skill]
    require(len(definitions) == 1, 'original inventory skill ownership is absent or ambiguous')
    definition = definitions[0]
    require((definition.get('IncludedBy') == 'common-effective-registration') == dedicated,
            'ordinary and dedicated routes cannot substitute for one another')
    require(not definition.get('ControllerChoices') and (dedicated or definition.get('Selector') != 8),
            'controller/selector family needs its explicit existing typed contract')
    require(skill in selected['EffectiveRegistrationCandidates']
            and skill not in {item['From'] for item in selected['Swaps']},
            'skill is absent or replaced at this exact actual interval')
    related = [item for item in ranges.values() if item['OwnerClassMask'] == mask and item['Branch'] == side]
    possible_grants = {item for interval in related for item in interval['GrantedSkills']}
    possible_from = {item['From'] for interval in related for item in interval['Swaps']}
    grants, swaps = source.get('GrantedSkills'), source.get('SwappedSkills')
    require(isinstance(grants, list) and isinstance(swaps, dict)
            and set(grants).intersection(possible_grants) == set(selected['GrantedSkills'])
            and {int(key): value for key, value in swaps.items() if int(key) in possible_from}
                == {item['From']: item['To'] for item in selected['Swaps']},
            'actual saved grants/replacements contradict the selected Catalog interval')
    return {'SchemaVersion': SCHEMA, 'Kind': 'actual-level-registration-qualification',
        'Catalog': binding(root, catalog_path), 'ClassMask': mask, 'Branch': side, 'SkillId': skill,
        'ActualCharacterLevel': profile['Level'], 'ActualExpertLevel': level, 'RangeId': selected['RangeId'],
        'RouteKind': 'dedicated' if dedicated else 'ordinary', 'SelectedRange': copy.deepcopy(selected),
        'Boundary': 'Exact saved level/branch/grant/swap source only; positive native rank, real route input, complete End, cancellation and Confirmed gates remain independent.'}


def _tool_tag(rows):
    require(len(rows) == len(TOOL_NAMES) and {Path(item['OriginalSource']).name for item in rows} == set(TOOL_NAMES)
            and len({item['OriginalSource'] for item in rows}) == len(rows), 'complete unique actual-level toolset required')
    return hashlib.sha256('\n'.join(item['OriginalSource'] + ':' + item['Sha256']
        for item in sorted(rows, key=lambda item: item['OriginalSource'])).encode()).hexdigest()


def freeze_tools(root):
    root = Path(root).resolve()
    rows = [{'OriginalSource': 'scripts/dev/' + name, 'Sha256': digest(root / 'scripts/dev' / name)} for name in TOOL_NAMES]
    tag = _tool_tag(rows); folder = root / 'work/tmp/actual-level-release-review-tools' / tag
    folder.mkdir(parents=True, exist_ok=True)
    for item in rows:
        original = root / item['OriginalSource']; target = folder / original.name
        if not target.exists():
            with target.open('xb') as stream:
                stream.write(original.read_bytes())
        require(digest(target) == item['Sha256'] == digest(original), 'actual-level tool changed during freeze')
        item['FrozenSource'] = target.relative_to(root).as_posix()
    return {'ToolsetSha256': tag, 'Sources': rows}


def checked_tools(root, tools):
    root = Path(root).resolve(); tag = _tool_tag(tools['Sources'])
    require(tools['ToolsetSha256'] == tag, 'actual-level toolset identity differs')
    folder = root / 'work/tmp/actual-level-release-review-tools' / tag
    for item in tools['Sources']:
        path = bound(root, {'Path': item['FrozenSource'], 'Sha256': item['Sha256']})
        require(path.parent == folder and path.name == Path(item['OriginalSource']).name,
                'actual-level frozen dependency path differs')
    return folder


def effect_catalog_data(root, graph_path, proof_path, export):
    graph, proof = read(graph_path), read(proof_path)
    require(graph.get('SchemaVersion') == SCHEMA and graph.get('ReadOnly') is True and proof.get('ReadOnly') is True,
            'explicit read-only effect graph/proof required')
    for name in ('CoreSha256', 'GameSha256', 'PackageIndexSha256'):
        require(graph.get(name) == proof.get(name) == export[name], 'effect graph current identity differs: ' + name)
    require(proof['Output'] == binding(root, graph_path), 'effect graph proof identifies another output')
    helper = Path(proof['Helper']['Path'])
    helper = helper if helper.is_absolute() else Path(root) / helper
    require(digest(helper) == proof['Helper']['Sha256'], 'executed effect graph helper changed')
    sources = {item['Name']: item for item in export['SourceInfo']}
    require(graph['SpellSourceInfo'] == sources['C_Spell.ini'] and graph['EffectSourceInfo'] == sources['C_Enchant.ini'],
            'effect graph original static source metadata differs')
    spells = {item['SkillId']: item for item in export['SpellDefinitions']}
    require(graph.get('Spells') and graph.get('Effects'), 'complete effect graph definitions absent')
    for item in graph['Spells']:
        source = item['Source']; original = spells.get(item['Skill'])
        require(original and source['RawFields'] == original['RawFields'] and source['ClientKey'] == original['ClientKey']
                and source['SourceSha256'] == original['SourceSha256'] and source['ResourceHash'] == original['ResourceHash']
                and item['Root'] == original['RawFields'][62], 'effect graph spell is not the exact bound original')
    for item in graph['Effects']:
        fields = item['RawFields']
        require(len(fields) == 63 and fields[0] == str(item['Effect']) and not item['Gaps']
                and item['SourceSha256'] == sources['C_Enchant.ini']['Sha256'], 'effect graph raw effect/source is unqualified')
        slots = set()
        for macro in item['Macros']:
            slot = macro['Slot']; offset = 9 + (slot - 1) * 7
            require(type(slot) is int and 1 <= slot <= 4 and slot not in slots
                    and int(fields[offset] or '0') == macro['Kind'] and len(macro['Parameters']) == 6
                    and all(Decimal(str(value)) == Decimal(raw or '0')
                            for value, raw in zip(macro['Parameters'], fields[offset + 1:offset + 7])),
                    'effect graph macro differs from original raw slot')
            slots.add(slot)
        require(slots == {slot for slot in range(1, 5) if int(fields[9 + (slot - 1) * 7] or '0') != 0},
                'effect graph omitted original macro slots')
    originals = []
    for item in proof.get('OriginalBindings', []):
        original = Path(root) / item['Path']
        require(digest(original) == item['Sha256'], 'effect graph original source changed')
        originals.append(binding(root, original))
    return {'CatalogEvidence': binding(root, graph_path), 'CatalogEvidenceProof': binding(root, proof_path),
            'CatalogEvidenceHelper': binding(root, helper)}, originals


def make_formal(review, catalog_path, inventory_path, output, root, *, dedicated=False, tools=None,
                catalog_evidence=None, catalog_evidence_proof=None):
    root, output = Path(root).resolve(), Path(output).resolve()
    tools = tools if tools is not None else freeze_tools(root)
    checked_tools(root, tools)
    row = review['Records'][0]; qualification = row['ActualLevelRegistrationQualification']
    contract, export, _ = catalog_data(root, catalog_path, read(inventory_path))
    own_sources = [value for value in row['Evidence'] if re.fullmatch(r'sources-\d+\.json', Path(value).name)]
    require(len(own_sources) == 1, 'one original invocation source snapshot required before graph closure')
    source_binding = binding(root, root / own_sources[0])
    native_batch = row['Batch']
    require(native_batch.startswith('skill-release-') and '-actual-level' not in native_batch,
            'original native batch must not be an invented retry')
    row.update(ReviewKind=DEDICATED_KIND if dedicated else ORDINARY_KIND, NativeBatch=native_batch,
               OriginalRun=native_batch.removeprefix('skill-release-'),
               Batch=native_batch + '-actual-level' + str(qualification['ActualCharacterLevel']) + '-' + digest(catalog_path)[:12])
    row['Facts']['ActualSavedCharacterLevelQualified'] = True
    originals = list(row['Evidence']) + [binding(root, catalog_path)['Path'], binding(root, inventory_path)['Path']]
    graph_bindings = {}
    if catalog_evidence is not None:
        require(not dedicated and catalog_evidence_proof is not None, 'ordinary effect graph needs its explicit current proof')
        graph_bindings, graph_originals = effect_catalog_data(root, catalog_evidence, catalog_evidence_proof, export)
        originals += [item['Path'] for item in list(graph_bindings.values()) + graph_originals]
    else:
        require(catalog_evidence_proof is None, 'orphan effect graph proof')
    originals += [value['Path'] for value in contract.values() if isinstance(value, dict) and set(value) == {'Path', 'Sha256'}]
    tail = read(bound(root, contract['TailPolicy']))
    originals += [value['Path'] for value in tail.values() if isinstance(value, dict) and set(value) == {'Path', 'Sha256'}]
    originals += [item['FrozenSource'] for item in tools['Sources']]
    originals = list(dict.fromkeys(value for value in originals if value != output.relative_to(root).as_posix()))
    row['Evidence'] = originals + [output.relative_to(root).as_posix()]
    wrapper_path = next(root / value for value in originals if Path(value).name == 'wrapper-batch.json')
    wrapper = read(wrapper_path)
    require(wrapper['Run'] == row['OriginalRun'] and wrapper['Core'].lower() == export['CoreSha256'].lower()
            and wrapper['BuildProof'] == contract['RuntimeBuildProof']['Path']
            and wrapper['BuildProofSha256'].lower() == contract['RuntimeBuildProof']['Sha256'],
            'actual native wrapper is not bound to this exact current static Core/build')
    review.update(Status='proven', OriginalHashes={value: digest(root / value) for value in originals},
        ActualLevelSourceContract={'SchemaVersion': SCHEMA, 'Kind': row['ReviewKind'],
            'Catalog': binding(root, catalog_path), 'Inventory': binding(root, inventory_path), 'ReviewTools': tools,
            'SourceSnapshot': source_binding,
            'RouteKind': qualification['RouteKind'], 'NativeBatch': native_batch,
            'Boundary': 'A new review revision of existing native evidence, not a second native invocation. Full original route audit is independently replayed.'})
    review['ActualLevelSourceContract'].update(graph_bindings)
    return review


def policy_data(root, path, inventory):
    policy = read(path)
    require(policy.get('SchemaVersion') == SCHEMA and policy.get('Kind') == POLICY_KIND
            and policy.get('PolicyVersion') == POLICY_VERSION, 'explicit actual-level policy required')
    require(read(bound(root, policy['LegacyInventory'])) == inventory, 'policy immutable inventory differs')
    require(digest(bound(root, policy['QualifierImplementation'])) == digest(__file__),
            'policy bound to another actual-level interpreter')
    baseline = read(bound(root, policy['BaselineView'])); point = read(bound(root, policy['ImmutablePoint']))
    require(point['View'] == policy['BaselineView'] and point['Kind'] == 'immutable-per-item-acceptance-point'
            and baseline['InventorySha256'] == policy['LegacyInventory']['Sha256'], 'exact saved baseline/immutable point differs')
    for name in ('Ledger', 'View', 'Workbook', 'WorkbookProof', 'SavedCheck'):
        bound(root, point[name])
    from skill_release_acceptance import load_ledger
    original_ledger = load_ledger(bound(root, point['Ledger']))
    require(policy['HistoricalPrefix'] == {'RecordCount': len(original_ledger['Records']),
                'RecordsSha256': fingerprint(original_ledger['Records'])}
            and point['HistoricalRecords'] == len(original_ledger['Records'])
            and {key: value for key, value in baseline['SourcePolicy'].items() if key in ('Path', 'Sha256')}
                == policy['TailPolicy'], 'policy prefix is not the exact saved baseline ledger/tail')
    retained = {name: original_ledger.get(name) for name in
                ('CurrentSourcePolicy', 'CurrentRoadSourcePolicy', 'CurrentSelectorPreparationPolicy')}
    require(policy.get('RetainedPolicies') == retained, 'saved parent policy composition differs')
    require(baseline.get('ActualLevelSourcePolicy') is None, 'this initial layer cannot replace an existing actual-level policy')
    require(isinstance(policy.get('ApprovedCatalogs'), list) and policy['ApprovedCatalogs']
            and len({item['Sha256'] for item in policy['ApprovedCatalogs']}) == len(policy['ApprovedCatalogs']),
            'unique approved actual-level Catalogs required')
    for item in policy['ApprovedCatalogs']:
        catalog, _, _ = catalog_data(root, bound(root, item), inventory)
        require(catalog['TailPolicy'] == policy['TailPolicy'], 'approved Catalog belongs to another tail policy')
    require(isinstance(policy.get('ApprovedToolsets'), list) and policy['ApprovedToolsets'], 'approved raw replay capability absent')
    for tools in policy['ApprovedToolsets']:
        checked_tools(root, tools)
    return policy


def validate_record(row, known, saved, root):
    configured = getattr(known, 'actual_level_source_policy', None)
    require(configured is not None, 'ledger has no explicit actual-level source policy')
    policy = policy_data(root, bound(root, configured), known.inventory)
    if saved:
        intake_path = bound(root, row['Review']); intake = read(intake_path)
    else:
        intake_path, intake = known.pending_review
        intake_path = Path(intake_path).resolve()
    submitted = {key: value for key, value in row.items() if key not in ('Review', 'EvidenceHashes')}
    if 'RawReview' in row:
        path = bound(root, row['RawReview']); review = read(path)
        require(sum(item == submitted for item in intake.get('Records', [])) == 1
                and any({key: item.get(key) for key in ('Path', 'Sha256')} == row['RawReview']
                        for item in intake.get('IndividualReviews', [])),
                'aggregate must contain this exact row and its independent raw-review hash')
    else:
        path, review = intake_path, intake
    comparable = {key: value for key, value in submitted.items() if key != 'RawReview'}
    require(review.get('Status') == 'proven' and review.get('Records') == [comparable]
            and row.get('Status') == '已通过' and row.get('Counted') is True
            and row['Facts'].get('ActualSavedCharacterLevelQualified') is True
            and 'RegistrationQualification' not in row and 'RoadRegistrationQualification' not in row,
            'exact independently reviewed actual-level formal row required')
    contract = review['ActualLevelSourceContract']
    require(contract.get('SchemaVersion') == SCHEMA and contract.get('Kind') == row['ReviewKind']
            and contract['Catalog'] in policy['ApprovedCatalogs']
            and contract['ReviewTools'] in policy['ApprovedToolsets'], 'unapproved actual-level Catalog or raw capability')
    require(contract['Inventory'] == policy['LegacyInventory'], 'actual-level formal inventory differs')
    hashes = review['OriginalHashes']
    require(isinstance(hashes, dict) and hashes, 'complete actual-level original closure absent')
    for name, value in hashes.items():
        bound(root, {'Path': name, 'Sha256': value})
    require(set(row['Evidence']) == set(hashes) | {Path(path).resolve().relative_to(Path(root).resolve()).as_posix()}
            and len(row['Evidence']) == len(set(row['Evidence'])), 'actual-level evidence closure differs')
    folder = checked_tools(root, contract['ReviewTools'])
    result = subprocess.run([sys.executable, '-I', '-B', str(folder / 'skill_release_actual_levels.py'),
        'worker', '--root', str(Path(root).resolve()), '--review', str(path), '--sha256', digest(path)],
        cwd=root, capture_output=True, text=True, encoding='utf-8', timeout=120)
    require(result.returncode == 0, 'frozen complete actual-level native replay rejected: ' + result.stderr[-2000:])
    require(json.loads(result.stdout) == {'Kind': row['ReviewKind'], 'RawReplay': True, 'SkillId': row['SkillId']},
            'isolated actual-level replay response differs')


def worker(root, path, expected_sha):
    root, path = Path(root).resolve(), Path(path).resolve()
    require(digest(path) == expected_sha, 'review changed before replay')
    review = read(path); contract = review['ActualLevelSourceContract']; tools = contract['ReviewTools']
    folder = checked_tools(root, tools)
    sys.path.insert(0, str(folder))
    import review_actual_level_dedicated_skill_release as dedicated
    dedicated.ROOT = root
    row = review['Records'][0]
    argv = ['--run', row['OriginalRun'], '--skill', str(row['SkillId']),
            '--inventory', str(bound(root, contract['Inventory'])), '--actual-level-catalog',
            str(bound(root, contract['Catalog'])), '--output', str(path)]
    if contract.get('CatalogEvidence') is not None:
        argv += ['--catalog-evidence', str(bound(root, contract['CatalogEvidence'])),
                 '--catalog-evidence-proof', str(bound(root, contract['CatalogEvidenceProof']))]
    date = review['Audit'].get('LogDateBinding', {}).get('LogDate')
    if date:
        argv += ['--log-date', date.replace('-', '')]
    if row['ReviewKind'] == ORDINARY_KIND:
        import review_actual_level_native_skill_release as ordinary
        ordinary.ROOT = root
        original = next(read(root / name) for name in row['Evidence'] if re.fullmatch(r'(?:ordered-)?input-\d+-.*\.json', Path(name).name))
        if 'NativeInput' in original:
            argv.append('--ordered')
        actual = ordinary.main(argv, replay_only=True, actual_tools=tools)
    else:
        require(row['ReviewKind'] == DEDICATED_KIND, 'unknown actual-level route kind')
        actual = dedicated.main(argv, replay_only=True, actual_tools=tools)
    require(actual == review, 'formal review differs from complete frozen original native replay')
    require(digest(path) == expected_sha and all(digest(root / name) == value for name, value in review['OriginalHashes'].items()),
            'original/review changed during replay')
    print(json.dumps({'Kind': row['ReviewKind'], 'RawReplay': True, 'SkillId': row['SkillId']}))


def _summary(view):
    for summary in view['Summary']:
        rows = [item for item in view['Skills'] if item['ClassMask'] == summary['ClassMask']]
        counted = [item for item in rows if item['Counted']]; counts = Counter(item['Status'] for item in counted)
        summary.update(InputContexts=len(counted), Passed=counts['已通过'], Failed=counts['失败'],
            Pending=counts['待验'] + counts['待复验'], Special=sum(item['Status'] == '专项验证' for item in rows),
            Unresolved=sum(item['Status'] == '来源待核' for item in rows))


def apply_tail_with_actual_levels(view, ledger, tail_path, inventory_path, root):
    """Scope new explicit contracts out of v1; never feed it a fabricated level."""
    from skill_release_source_policy import apply_policy as legacy_apply
    configured = ledger.get('CurrentActualLevelSourcePolicy')
    require(configured is not None, 'explicit actual-level policy absent')
    policy_path = bound(root, configured); policy = policy_data(root, policy_path, read(inventory_path))
    require(policy['TailPolicy'] == ledger.get('CurrentSourcePolicy') == binding(root, tail_path), 'unchanged tail policy differs')
    require(all(ledger.get(name) == value for name, value in policy['RetainedPolicies'].items()),
            'existing tail/Road/selector composition changed')
    prefix = policy['HistoricalPrefix']; count = prefix['RecordCount']
    require(type(count) is int and 0 <= count <= len(ledger['Records'])
            and fingerprint(ledger['Records'][:count]) == prefix['RecordsSha256'], 'historical record prefix changed')
    latest = {f"{item['ClassMask']}:{item['Branch']}:{item['SkillId']}": item for item in ledger['Records']}
    actual = {key: item for key, item in latest.items() if item.get('ReviewKind') in REVIEW_KINDS}
    require(all(item['Status'] == '已通过' and item['Counted'] is True for item in actual.values()),
            'only independently passed actual-level rows can leave the legacy source scope')
    selector_scope = set()
    if ledger.get('CurrentSelectorPreparationPolicy') is not None:
        selector = read(bound(root, ledger['CurrentSelectorPreparationPolicy']))
        selector_scope = {item['Key'] for item in selector['Contexts']}
    road_scope = {f"{item['ClassMask']}:{item['Branch']}:{item['SkillId']}" for item in ledger['Records']
                  if item.get('ReviewKind') == 'typed-road-native-release'}
    require(not set(actual).intersection(selector_scope | road_scope),
            'actual-level scope overlaps an existing complete selector/Road capability')
    full_skills = copy.deepcopy(view['Skills']); full_summary = copy.deepcopy(view['Summary'])
    require(set(actual) <= {item['Key'] for item in full_skills}, 'actual-level key is absent from original view')
    legacy = copy.deepcopy(view)
    legacy['Skills'] = [item for item in legacy['Skills'] if item['Key'] not in actual]
    _summary(legacy)
    legacy_stage = legacy_apply(legacy, ledger, tail_path, inventory_path, root)
    remaining = {item['Key']: item for item in legacy['Skills']}
    view.update(legacy)
    view['Skills'] = [copy.deepcopy(item) if item['Key'] in actual else remaining[item['Key']] for item in full_skills]
    qualifications = []
    for key, row in actual.items():
        review_binding = row.get('RawReview', row['Review'])
        review_path = bound(root, review_binding); formal = read(review_path); contract = formal['ActualLevelSourceContract']
        require(contract['Catalog'] in policy['ApprovedCatalogs'] and contract['ReviewTools'] in policy['ApprovedToolsets'],
                'actual-level overlay used an unapproved contract')
        source_path = bound(root, contract['SourceSnapshot'])
        require(formal['OriginalHashes'].get(contract['SourceSnapshot']['Path']) == contract['SourceSnapshot']['Sha256'],
                'actual invocation source snapshot is outside the bound original closure')
        qualification = qualify(read(inventory_path), read(source_path), row['SkillId'], bound(root, contract['Catalog']), root,
                                dedicated=row['ReviewKind'] == DEDICATED_KIND)
        require(qualification == row['ActualLevelRegistrationQualification'], 'current actual-level qualification changed')
        qualifications.append({'Key': key, 'ActualCharacterLevel': qualification['ActualCharacterLevel'],
            'ActualExpertLevel': qualification['ActualExpertLevel'], 'RangeId': qualification['RangeId'],
            'Review': copy.deepcopy(review_binding), 'Catalog': copy.deepcopy(contract['Catalog']),
            'SourceSnapshot': binding(root, source_path), 'RouteKind': qualification['RouteKind'],
            'NativeBatch': row['NativeBatch'], 'ReviewBatch': row['Batch']})
    order = {item['Key']: index for index, item in enumerate(view['Skills'])}
    qualifications.sort(key=lambda item: order[item['Key']])
    for entry in qualifications:
        view['CurrentQualification'].append({'Key': entry['Key'], 'PolicyVersion': POLICY_VERSION,
            'Status': 'qualified-current-actual-level-source', **copy.deepcopy(entry)})
    view['HistoricalSummary'] = full_summary
    view['ActualLevelSourcePolicy'] = copy.deepcopy(configured)
    view['ActualLevelQualifications'] = qualifications
    _summary(view)
    stage = {'SchemaVersion': SCHEMA, 'Kind': STAGE_KIND, 'Policy': copy.deepcopy(configured),
        'Qualifications': copy.deepcopy(qualifications), 'ExcludedLegacyKeys': [item['Key'] for item in qualifications],
        'LegacyTailStage': copy.deepcopy(legacy_stage), 'Changes': [],
        'Boundary': 'Exact new ReviewKind latest keys are explicitly outside immutable legacy85 scope. Their complete raw reviews were validated before this source-only overlay; no level/data edit or pass manufacture.'}
    proof = copy.deepcopy(legacy_stage)
    proof.update(ActualLevelSourcePolicy=copy.deepcopy(configured), ActualLevelStage=stage,
                 CheckedPassedKeys=legacy_stage['CheckedPassedKeys'] + stage['ExcludedLegacyKeys'])
    return proof


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    sub = parser.add_subparsers(dest='command', required=True)
    catalog = sub.add_parser('prepare-catalog')
    for name in ('inventory', 'tail-policy', 'catalog-export', 'catalog-proof', 'runtime-build-proof', 'output'):
        catalog.add_argument('--' + name, type=Path, required=True)
    policy = sub.add_parser('prepare-policy')
    for name in ('inventory', 'tail-policy', 'baseline-view', 'immutable-point', 'ledger', 'output'):
        policy.add_argument('--' + name, type=Path, required=True)
    policy.add_argument('--catalog', type=Path, action='append', required=True)
    replay = sub.add_parser('worker')
    replay.add_argument('--review', type=Path, required=True); replay.add_argument('--sha256', required=True)
    for child in (catalog, policy, replay):
        child.add_argument('--root', type=Path, default=Path(__file__).resolve().parents[2])
    args = parser.parse_args(); root = args.root.resolve()
    if args.command == 'worker':
        worker(root, args.review, args.sha256); return
    if args.command == 'prepare-catalog':
        export = read(args.catalog_export); product = read(args.runtime_build_proof)
        contract = {'SchemaVersion': SCHEMA, 'Kind': CATALOG_KIND, 'CharacterLevelProbe': export['CharacterLevelProbe'],
            'LegacyInventory': binding(root, args.inventory), 'TailPolicy': binding(root, args.tail_policy),
            'CatalogExport': binding(root, args.catalog_export), 'CatalogProof': binding(root, args.catalog_proof),
            'RuntimeBuildProof': binding(root, args.runtime_build_proof),
            'RuntimeSourceManifest': binding(root, root / product['SourceManifest']),
            'FrozenCore': binding(root, export['CorePath']),
            'Boundary': 'Exact actual-level current Catalog in the unchanged raw registration graph domain. Static nomination only; complete native ordinary/dedicated review mandatory.'}
        write_new(args.output, contract, root)
        catalog_data(root, args.output, read(args.inventory))
        print(json.dumps({'Catalog': binding(root, args.output), 'CharacterLevelProbe': export['CharacterLevelProbe']})); return
    from skill_release_acceptance import load_ledger
    ledger = load_ledger(args.ledger); tools = freeze_tools(root)
    implementation = next(item for item in tools['Sources'] if Path(item['OriginalSource']).name == Path(__file__).name)
    document = {'SchemaVersion': SCHEMA, 'Kind': POLICY_KIND, 'PolicyVersion': POLICY_VERSION,
        'LegacyInventory': binding(root, args.inventory), 'TailPolicy': binding(root, args.tail_policy),
        'BaselineView': binding(root, args.baseline_view), 'ImmutablePoint': binding(root, args.immutable_point),
        'ApprovedCatalogs': [binding(root, path) for path in args.catalog], 'ApprovedToolsets': [tools],
        'QualifierImplementation': {'Path': implementation['FrozenSource'], 'Sha256': implementation['Sha256']},
        'HistoricalPrefix': {'RecordCount': len(ledger['Records']), 'RecordsSha256': fingerprint(ledger['Records'])},
        'RetainedPolicies': {name: ledger.get(name) for name in
            ('CurrentSourcePolicy', 'CurrentRoadSourcePolicy', 'CurrentSelectorPreparationPolicy')},
        'Boundary': 'Adds only explicit actual-level reviews over unchanged saved inventory/tail/Road/selector history. The initial policy-only save changes no skill result or counted scope.'}
    write_new(args.output, document, root)
    policy_data(root, args.output, read(args.inventory))
    print(json.dumps({'Policy': binding(root, args.output), 'HistoricalRecords': len(ledger['Records'])}))


if __name__ == '__main__':
    main()
