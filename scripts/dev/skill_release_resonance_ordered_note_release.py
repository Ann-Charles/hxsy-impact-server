"""Strict raw replay of current ordered-note temporary choices.

Only ordinary input/End and immutable run loading are shared. S51698 FIFO,
source entitlement and consumption are this family's independent contract.
No native, database, service or permanent-registration operation is performed.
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

sys.path.insert(0, str(Path(__file__).resolve().parent))
import skill_release_book_queue_control as common
from skill_release_tiers import native_qualification, tier_data

KIND = 'typed-resonance-ordered-note-choice'
CATALOG_KIND = 'current-resonance-ordered-note-choice'
ROOT = Path(__file__).resolve().parents[2]
TOOL_NAMES = ('skill_release_resonance_ordered_note_release.py',
    'review_resonance_ordered_note_skill_release.py', 'skill_release_resonance_ordered_note_catalog.py',
    'export_resonance_ordered_note_acceptance_catalog.ps1', 'skill_release_book_queue_control.py',
    'review_book_queue_control_skill_release.py', 'skill_release_tiers.py',
    'review_native_skill_release.py', 'review_dedicated_skill_release.py',
    'export_book_queue_control_acceptance_catalog.ps1')
FACTS = ('LegalSource', 'ParentPositiveNativeRegistration', 'Accepted',
    'ActionOrQualifiedActionlessEffect', 'FullObservation', 'NoUnexpectedFailureOrCancellation',
    'ActualConfirmedRelease', 'CurrentOrderedNoteFamilyQualified', 'ActualControllerPositiveRegistration',
    'ActualUniqueOrderedNotesAtDispatch', 'NoPersistentChildRegistrationAdded',
    'NaturalProducerInputsFullyObserved', 'ExactOrderedNoteConsumption', 'WholeLocalFrameBijection')
read, digest, path_at = common.read, common.digest, common.path_at
binding, bound, write_new, stamp = common.binding, common.bound, common.write_new, common.stamp
u16, u32 = common.u16, common.u32


def require(value, reason):
    if not value:
        raise ValueError('Ordered-note choice: ' + reason)


def tool_tag(rows):
    require(len(rows) == len(TOOL_NAMES) and {v['OriginalSource'] for v in rows}
        == {'scripts/dev/' + n for n in TOOL_NAMES}, 'complete unique tool closure required')
    return hashlib.sha256('\n'.join(v['OriginalSource'] + ':' + v['Sha256']
        for v in sorted(rows, key=lambda v: v['OriginalSource'])).encode()).hexdigest()


def freeze(root):
    source = Path(__file__).resolve().parent
    rows = [{'OriginalSource': 'scripts/dev/' + n, 'Sha256': digest(source/n)} for n in TOOL_NAMES]
    tag = tool_tag(rows); folder = root/'work/tmp/resonance-ordered-note-review-tools'/tag
    folder.mkdir(parents=True, exist_ok=True)
    for row in rows:
        target = folder/Path(row['OriginalSource']).name
        if not target.exists():
            with target.open('xb') as stream: stream.write((source/target.name).read_bytes())
        require(digest(target) == row['Sha256'], 'frozen dependency changed')
        row['FrozenSource'] = target.relative_to(root).as_posix()
    return {'ToolsetSha256': tag, 'Sources': rows}


def checked_tools(root, tools):
    tag = tool_tag(tools['Sources'])
    require(tag == tools['ToolsetSha256'], 'toolset tag differs')
    folder = root/'work/tmp/resonance-ordered-note-review-tools'/tag
    for row in tools['Sources']:
        p = bound(root, {'Path': row['FrozenSource'], 'Sha256': row['Sha256']})
        require(p.parent == folder and p.name == Path(row['OriginalSource']).name, 'tool path differs')
    return folder


def decode_notes(raw):
    require(isinstance(raw, bytes) and len(raw) >= 4 and u16(raw) == 51698, 'complete S51698 required')
    count = u16(raw, 2)
    require(count <= 3 and len(raw) == 4 + 2*count, 'invalid S51698 count/truncation/trailing bytes')
    notes = [u16(raw, 4 + 2*n) for n in range(count)]
    require(all(1 <= n <= 3 for n in notes), 'unknown ordered note')
    return notes


def append_notes(before, incoming):
    require(isinstance(before, list) and len(before) <= 3 and isinstance(incoming, list)
        and 1 <= len(incoming) <= 3 and all(type(v) is int and 1 <= v <= 3 for v in before + incoming),
        'complete ordered raw FIFO vectors required')
    return (before + incoming)[-3:]


def controller_qualification(inventory, source, controller, choices, root):
    """Current tier and actual profile; never a synthetic learned child."""
    data = tier_data(inventory, root)
    require(data is not None, 'immutable current tier source required')
    profile = source.get('Profile', {}); mask = profile.get('ClassMask')
    expert = profile.get('WeaponExpert', {}); branch = expert.get('SelectedBranch')
    branches = expert.get('Weapons', {}).get(str(mask))
    require(mask == 32768 and type(branch) is int and branch in (0, 1)
        and isinstance(branches, list) and len(branches) == 2, 'actual controller owner/branch missing')
    level = branches[branch].get('Level')
    require(type(level) is int and type(profile.get('Level')) is int
        and profile['Level'] == data['Export']['CharacterLevelProbe'], 'actual level differs from source probe')
    candidates = [v for v in data['Ranges'].values() if v['OwnerClassMask'] == mask
        and v['Branch'] == branch and v['FromLevel'] <= level <= v['ToLevel']]
    require(len(candidates) == 1, 'actual selected level has no exact controller interval')
    selected = candidates[0]
    definition = next((v for p in inventory['Classes'] if p['ClassMask'] == mask
        for v in p['Skills'] if v['SkillId'] == controller), None)
    require(definition is not None and definition.get('Selector') == 28
        and definition.get('Classification') == 'choice-controller-not-direct-input'
        and isinstance(choices, list) and choices and definition.get('ControllerChoices') == choices
        and controller in selected['EffectiveRegistrationCandidates']
        and controller not in {v['From'] for v in selected['Swaps']}, 'current controller is not legal at actual selected interval')
    related = [v for v in data['Ranges'].values() if v['OwnerClassMask'] == mask and v['Branch'] == branch]
    possible_grants = {s for v in related for s in v['GrantedSkills']}
    possible_from = {s['From'] for v in related for s in v['Swaps']}
    grants, swaps = source.get('GrantedSkills'), source.get('SwappedSkills')
    require(isinstance(grants, list) and isinstance(swaps, dict), 'actual grant/replacement snapshot missing')
    require(set(grants).intersection(possible_grants) == set(selected['GrantedSkills'])
        and {int(k): v for k, v in swaps.items() if int(k) in possible_from}
            == {v['From']: v['To'] for v in selected['Swaps']}, 'actual grants/replacements contradict selected interval')
    return {'SchemaVersion': 1, 'SourceKind': 'actual-selected-ordered-note-controller',
        'Source': copy.deepcopy(data['Source']), 'ClassMask': mask, 'Branch': branch, 'SkillId': controller,
        'ActualCharacterLevel': profile['Level'], 'ActualExpertLevel': level, 'RangeId': selected['RangeId'],
        'FromLevel': selected['FromLevel'], 'ToLevel': selected['ToLevel'], 'Choices': list(choices),
        'SelectedRange': copy.deepcopy(selected),
        'Boundary': 'Controller source only. Actual wire rank, zero permanent child, exact ordered resources and release are separately proved.'}


def utc_at(request, at, frequency):
    return stamp(request['Utc']) + dt.timedelta(seconds=(at-request['At'])/frequency)


def note_originals(data, whole, actor, request, frequency):
    rows = data['NoteFrames']
    require(rows and data['DroppedNoteFrames'] == 0, 'complete own note originals required')
    require([v['Sequence'] for v in rows] == list(range(1, len(rows)+1))
        and [v['At'] for v in rows] == sorted(v['At'] for v in rows), 'note sequence/QPC moved backwards or omitted frames')
    for row in rows:
        require(row['Opcode'] == 51698 and type(row['At']) is int and type(row['UtcMs']) is int,
            'note frame metadata differs')
        decode_notes(bytes.fromhex(row['Hex']))
        require(abs(utc_at(request, row['At'], frequency).timestamp()*1000-row['UtcMs']) <= 100,
            'note QPC/UTC drift exceeds100ms')
    ended = data['After']['CapturedTimestamp']
    selected = [v for v in whole if v['Character'] == actor and v['Id'] == 51698
        and stamp(v['Utc']) <= utc_at(request, ended, frequency)]
    require([v['Hex'].upper() for v in selected] == [v['Hex'].upper() for v in rows],
        'whole/local S51698 is not a complete original-order bijection')
    require(all(abs(stamp(a['Utc']).timestamp()*1000-b['UtcMs']) <= 100 for a, b in zip(selected, rows)),
        'whole/local note receive clocks differ')
    return rows, {'Count': len(rows), 'Policy': 'complete-self-wire-original-order-S51698'}


def state_binding(state, rows, actor, request, frequency):
    require(isinstance(state, dict) and type(state.get('CapturedTimestamp')) is int
        and type(state.get('CapturedUtcMs')) is int and state.get('Owner') == actor,
        'actual owner-bound note snapshot required')
    require(abs(utc_at(request, state['CapturedTimestamp'], frequency).timestamp()*1000-state['CapturedUtcMs']) <= 100,
        'note snapshot capture clocks differ')
    available = [v for v in rows if v['At'] <= state['CapturedTimestamp']]
    require(available and state['LatestFrame'] == available[-1]
        and state['Notes'] == decode_notes(bytes.fromhex(available[-1]['Hex'])), 'snapshot used a stale or fabricated resource')
    return state


def stable_notes(before, after, rows):
    require(before['Owner'] == after['Owner'] and before['CapturedTimestamp'] <= after['CapturedTimestamp']
        and before['LatestFrame']['Sequence'] <= after['LatestFrame']['Sequence']
        and before['Notes'] == after['Notes'], 'ordered resource changed during a source interval')
    require(all(decode_notes(bytes.fromhex(v['Hex'])) == before['Notes'] for v in rows
        if before['LatestFrame']['Sequence'] < v['Sequence'] <= after['LatestFrame']['Sequence']),
        'intervening resource transition was hidden by final state')


def exact_transition(before, after, rows, audit, expected, frequency):
    frames = [v for v in rows if before['LatestFrame']['Sequence'] < v['Sequence'] <= after['LatestFrame']['Sequence']]
    require(frames and after['Notes'] == expected
        and all(decode_notes(bytes.fromhex(v['Hex'])) == expected for v in frames),
        'unexplained intermediate/final ordered resource transition')
    require(before['CapturedTimestamp'] <= audit['Request']['At']
        and after['CapturedTimestamp'] >= audit['EndedAt']
        and all(audit['Request']['At'] <= v['At'] <= audit['EndedAt'] for v in frames),
        'resource publication outside the precise serialized input/complete End window')
    # Current ZoneSceneRuntime.RefreshAsync sends the committed S51698 before
    # draining the Started journal that emits S40994. Acceptance/action are
    # independently proved; imposing a later resource packet would reject the
    # current public publication order rather than establish stronger causality.
    # Repeated identical revision publications remain originals; they do not
    # imply another consumption or an independently visible intermediate state.
    return {'Before': before, 'After': after, 'Frames': frames, 'ExpectedNotes': expected,
        'EffectiveTransitions': int(before['Notes'] != expected),
        'Boundary': 'Serialized accepted input and complete own wire only; S51698 has no actor, cast, source GUID or revision.'}


def render(root, catalog_path, inventory_path, choice, date, frequency, output_path, tools):
    from review_dedicated_skill_release import native_rank
    from skill_release_resonance_ordered_note_catalog import qualify_family, qualify_choice
    require(type(frequency) is int and frequency > 0 and re.fullmatch(r'\d{4}-\d{2}-\d{2}', date), 'actual QPC/date required')
    catalog, docs, base, inventory, paths = common.collect(root, catalog_path, inventory_path,
        catalog_kind=CATALOG_KIND, binary_directory='resonance-ordered-note-catalog-binaries')
    data, wrapper, setup, source, whole = (docs[k] for k in ('Input', 'Wrapper', 'Setup', 'Sources', 'Whole'))
    require(base.relative_to(root).parts[:3] == ('work', 'logs', date.replace('-', ''))
        and base.name.startswith('skill-release-') and wrapper['ExitCode'] == 0
        and setup['Persistent'] is True and setup['Retained'] is True and len(setup['Members']) == 1,
        'one completed real retained run with exact date required')
    actor = setup['Members'][0]['Id']; profile = source['Profile']; branch = profile['WeaponExpert']['SelectedBranch']
    keys = {'Level', 'ClassMask', 'AdventureRoadNodes', 'WeaponExpert'}
    require(set(profile) == keys and {k: data['Profile'].get(k) for k in keys} == profile
        and profile['ClassMask'] == 32768 and branch == wrapper['Branch'] == data['Branch']
        and data['Character'] == actor and data['RequestedChoice'] == choice
        and data['Kind'] == 'remaining-resonance-ordered-note-choice' and data['Reason'] is None
        and data['Status'] == 'ordered-choice-observed-pending-independent-review', 'exact current owner/profile/choice differs')
    require(all(setup[k] == inventory[k] == catalog[k] for k in ('GameSha256', 'PackageIndexSha256')), 'resource identity differs')
    static = read(path_at(root, inventory['TierContextSource']['CatalogEvidence']))
    infos = {v['Name']: v for v in catalog['SourceInfo']}; originals = {v['Name']: v for v in static['SourceInfo']}
    require(all(infos[n] == originals[n] for n in ('C_Spell.ini', 'C_SpellFormula.ini', 'C_Enchant.ini')),
        'current canonical provenance differs from source inventory')
    family = qualify_family(catalog); controller = data['Controller']; cid = controller['Skill']
    control = next((v for v in family['Controllers'] if v['Controller'] == cid), None)
    require(control is not None, 'controller lacks full current family')
    selected = qualify_choice(family, cid, choice)
    casts = {v['Skill']: v for v in catalog['CastDefinitions']}; rows = {v['ClientId']: v for v in catalog['FamilyRows']}
    require(data['ChoiceDefinition']['SkillId'] == choice and data['CastDefinition'] == casts[choice]['Definition']
        and data['ChoiceDefinition']['Source']['RawFields'] == rows[choice]['RawFields']
        and controller['Choices'] == control['Choices']
        and controller['Definition'] == next(v for v in source['Skills'] if v['SkillId'] == cid)
        and controller['Definition'] == catalog['ControllerDefinition']
        and controller['Definition']['Source']['RawFields'] == rows[cid]['RawFields']
        and controller['Variables'] == rows[cid]['Variables'], 'actual current source definitions differ')
    qualification = controller_qualification(inventory, source, cid, control['Choices'], root)
    execution = data['ExecutionInput']; request = execution['Inputs'][0]; own = [v for v in whole if v['Character'] == actor]
    rank, registration = native_rank(own, cid, request['Utc'])
    require(rank > 0 and rank == controller['ActualRegisteredRank'] and registration['Id'] == 61419,
        'actual positive controller registration missing')
    local_registration = [v for v in controller['NativeRegistrationFrames'] if v['At'] <= request['At']
        and v['Opcode'] == 61419 and common.positive_registration(bytes.fromhex(v['Hex']), cid, rank)]
    require(local_registration, 'positive controller was not observed on this connection')
    local_registration = max(local_registration, key=lambda v: v['At'])
    require(any(v['Id'] == 61419 and v['Hex'].upper() == local_registration['Hex'].upper()
        and abs((stamp(v['Utc'])-utc_at(request, local_registration['At'], frequency)).total_seconds()) <= .1 for v in own),
        'controller rank has no exact whole-wire original')
    actual_controls = []
    for candidate in family['Controllers']:
        if choice not in candidate['Choices'] or native_rank(own, candidate['Controller'], request['Utc'])[0] <= 0: continue
        try: controller_qualification(inventory, source, candidate['Controller'], candidate['Choices'], root)
        except ValueError: continue
        actual_controls.append(candidate['Controller'])
    require(actual_controls == [cid], 'not one legally registered current-branch controller')
    require(native_rank(own, choice, request['Utc'])[0] == 0 and data['Plan'] == execution['Plan']
        and data['Plan']['Skill'] == choice and data['Plan']['NativeRegisteredValue'] == 0
        and data['Plan']['ChoiceControllerFamily'] == 'resonance-ordered-notes', 'temporary choice has a permanent rank or wrong plan')
    for frame in own:
        if frame['Id'] != 61419: continue
        raw = bytes.fromhex(frame['Hex'])
        require(len(raw) >= 4 and len(raw) == 4 + 4*u16(raw, 2), 'registration layout differs')
        require(all(u16(raw, n+2) == 0 for n in range(4, len(raw), 4) if u16(raw, n) == choice),
            'choice was permanently registered in this run')
    require(catalog.get('CompleteGraphsQualified') is True and catalog.get('GraphReasons') == [],
        'complete current effect/conditional/generated graph is unqualified')
    effects = {v['Effect']: v for v in catalog['Effects']}
    require(len(effects) == len(catalog['Effects']) and all(v['Qualified'] is True and v['GraphQualified'] is True
        and v['Gaps'] == [] and v['GraphReasons'] == [] and v['ProjectionReasons'] == [] for v in effects.values()),
        'effect graph incomplete')
    for effect, node in effects.items():
        raw = node['RawFields']; program = node['CurrentProgram']
        require(len(raw) == 63 and raw[0] == str(effect) and program['Definition']['RawFields'] == raw
            and program['Definition']['SourceSha256'] == node['SourceSha256'], 'program original/source identity differs')
        matching = [v for v in node['Rows'] if v['ClientKey'] == str(effect) and v['RawFields'] == raw
            and infos[v['SourceTable']]['Sha256'] == node['SourceSha256']]
        require(len(matching) == 1, 'effect has no exact unique source63 original')
    require(not any(v.get('ResonanceSequences') for v in effects.values()),
        'real generated-note terminal needs a separate exact causal contract; ordinary1999 is not itself a note terminal')
    items = {v['Label']: v for v in catalog['Executions']}
    require(len(items) == len(catalog['Executions']) == len(data['Preparations'])+1
        and set(items) == {'Execution'} | {'Preparation'+str(n) for n in range(len(data['Preparations']))}, 'input Catalog closure differs')
    note_rows, note_bijection = note_originals(data, whole, actor, request, frequency)
    initial = state_binding(data['InitialNotes'], note_rows, actor, request, frequency)
    previous = initial; preparations = []
    require(len(data['Preparations']) == 3, 'exact three natural ordered note producers required')
    for n, item in enumerate(data['Preparations']):
        definition = item['GeneratorDefinition']; gid = definition['SkillId']; native = item['NativeInput']
        cast = casts.get(gid)
        require(cast and cast['Qualified'] is True and cast['Definition']['Selector'] == 10
            and cast['Definition']['TriggeredSequenceOnly'] is False and len(cast['Definition']['Notes']) == 1
            and definition['Kind'] in (2, 18) and definition['ClassMask'] == 32768
            and definition['Source']['RawFields'] == rows[gid]['RawFields']
            and definition['Source']['RawFields'][35] in ('', '0')
            and item['GeneratorCastDefinition'] == cast['Definition'] and item['GeneratorVariables'] == rows[gid]['Variables']
            and cast['Definition']['Notes'] == [selected['Notes'][n]], 'producer is not the exact current natural ordered slot')
        grank, gregistration = native_rank(own, gid, native['Inputs'][0]['Utc'])
        require(grank > 0 and native['Plan']['NativeRegisteredValue'] == grank and native['Plan']['Recovery'] is False,
            'natural producer has no actual positive registration')
        gqualification = native_qualification(inventory, source, gid, root)
        audited = common.audit_input(native, definition, items['Preparation'+str(n)], whole, actor, grank, gid,
            wrapper, frequency, date, effects)
        before = state_binding(item['Before'], note_rows, actor, request, frequency)
        after = state_binding(item['After'], note_rows, actor, request, frequency)
        stable_notes(previous, before, note_rows)
        transition = exact_transition(before, after, note_rows, audited, append_notes(before['Notes'], cast['Definition']['Notes']), frequency)
        preparations.append({'Skill': gid, 'Registration': gregistration, 'SourceQualification': gqualification,
            'Input': audited, 'Transition': transition})
        previous = after
    entitlement = data['ExecutionQualification']
    require(entitlement['Controller'] == cid and entitlement['ActualRank'] == rank and entitlement['Choice'] == choice
        and entitlement['Branch'] == branch and entitlement['Profile'] == data['Profile']
        and entitlement['NoPersistentRegistrationAdded'] is True, 'temporary owner/source differs')
    before = state_binding(entitlement['BeforeDispatch'], note_rows, actor, request, frequency)
    stable_notes(previous, before, note_rows)
    require(before['Notes'] == selected['Notes'], 'dispatch notes do not equal original ordered triple')
    temporary = execution['TemporaryExecutionQualification']
    require(temporary['BookQueue'] is None and temporary['PairedMarkers'] is None
        and temporary['ResonanceOrderedNotes'] == entitlement and temporary['Kind'] == 'resonance-ordered-notes'
        and temporary['Controller'] == cid and temporary['ActualRank'] == rank and temporary['ExecutionSkill'] == choice
        and temporary['NoPersistentRegistrationAdded'] is True, 'mixed or wrong temporary family')
    checks = execution['TemporaryQualificationChecks']
    require([v['Stage'] for v in checks] == ['prepare', 'after-waits', 'before-send']
        and [v['At'] for v in checks] == sorted(v['At'] for v in checks)
        and len({v['At'] for v in checks}) == 3 and checks[-1]['At'] <= request['At']
        and all(checks[n]['ResonanceOrderedNotes']['CapturedTimestamp'] > checks[n-1]['At'] for n in (1, 2)),
        'three fresh qualification stages missing')
    for check in checks:
        require(check['Kind'] == 'resonance-ordered-notes' and check['Controller'] == cid
            and check['ControllerRegistered'] == rank and check['ExecutionSkill'] == choice and check['ChildRegistered'] == 0
            and check['BookQueue'] is None and check['PairedMarkers'] is None, 'stage source/family differs')
        state = state_binding(check['ResonanceOrderedNotes'], note_rows, actor, request, frequency)
        require(state['CapturedTimestamp'] <= check['At'] and check['At']-state['CapturedTimestamp'] <= frequency/10
            and abs(utc_at(request, check['At'], frequency).timestamp()*1000-check['UtcMs']) <= 100
            and native_rank(own, cid, utc_at(request, check['At'], frequency).isoformat())[0] == rank
            and native_rank(own, choice, utc_at(request, check['At'], frequency).isoformat())[0] == 0,
            'stale qualification or changed native rank')
        stable_notes(before, state, note_rows)
    latest = [v for v in note_rows if v['At'] < request['At']]
    require(latest and decode_notes(bytes.fromhex(latest[-1]['Hex'])) == before['Notes']
        and all(decode_notes(bytes.fromhex(v['Hex'])) == before['Notes'] for v in latest
            if v['Sequence'] > before['LatestFrame']['Sequence']), 'latest dispatch stream differs')
    audited = common.audit_input(execution, data['ChoiceDefinition'], items['Execution'], whole, actor, rank, cid,
        wrapper, frequency, date, effects)
    after = state_binding(data['After'], note_rows, actor, request, frequency)
    consumption = exact_transition(before, after, note_rows, audited, [], frequency)
    require(consumption['EffectiveTransitions'] == 1, 'empty or duplicate state is not one real resource consumption')
    require(native_rank(own, cid, utc_at(request, after['CapturedTimestamp'], frequency).isoformat())[0] == rank,
        'controller rank changed before the complete post-input observation')
    audits = [v['Input'] for v in preparations] + [audited]
    require(all(audits[n-1]['EndedAt'] <= audits[n]['Request']['At'] for n in range(1, len(audits))),
        'natural preparation and actual choice inputs overlapped')
    actual_starts = [v['Hex'].upper() for v in own if v['Id'] == 40994
        and utc_at(request, initial['CapturedTimestamp'], frequency) <= stamp(v['Utc'])
        <= utc_at(request, audited['EndedAt'], frequency)]
    require(actual_starts == [v['Accepted']['Hex'].upper() for v in audits],
        'an unrelated or interleaved accepted cast obscures ordered resource causality')
    release, admission = docs['Release'], docs['Admission']
    require(release['Confirmed'] is True and release['Retained'] is True and release['Owner']['OwnerPresent'] is False
        and release['Owner']['LeaseUntilUtcMs'] == 0 and admission['Before']['OwnerPresent'] is False
        and admission['After']['OwnerPresent'] is True
        and release['Owner']['OwnerEpoch'] == admission['After']['OwnerEpoch'] == admission['Before']['OwnerEpoch']+1,
        'normal actual-epoch retained Confirmed missing')
    lines = []
    for entry in wrapper['Appends']:
        if entry['File'].endswith('.log'): lines.extend((base/entry['File']).read_text(encoding='utf-8-sig').splitlines())
    require(not any(re.search(r'faulted|exception|degraded|unresolved|reject|refus|aborted|consumer-unavailable|unqualified', v, re.I)
        for v in lines), 'actual whole Map append contains unresolved failures')
    folder = checked_tools(root, tools)
    require(catalog['HelperSha256'] == digest(folder/'export_resonance_ordered_note_acceptance_catalog.ps1'), 'Catalog helper differs')
    for entry in tools['Sources']: paths.add(bound(root, {'Path': entry['FrozenSource'], 'Sha256': entry['Sha256']}))
    hashes = {p.relative_to(root).as_posix(): digest(p) for p in sorted(paths)}
    facts = {name: True for name in FACTS}; facts['PositiveNativeRegistration'] = False
    record = {'ClassMask': 32768, 'Branch': branch, 'SkillId': choice, 'Status': '已通过', 'Counted': True,
        'Batch': base.name, 'VerifiedAt': date, 'InputKind': 'resonance-ordered-note-choice', 'ReviewKind': KIND,
        'ResonanceOrderedNoteChoice': {'Controller': cid, 'ActualControllerRank': rank, 'Choice': choice,
            'PermanentChildRank': 0, 'ControllerQualification': qualification, 'TemporaryOnly': True, 'OrderedNotes': selected['Notes']},
        'EffectStatus': '真实有序三音'+','.join(map(str, selected['Notes']))+'；三次自然准备、选择接纳/完整End与精确消费通过。',
        'Issue': '子技能永久登记0；临时资格来自当前分支真实正登记控制器。关联子技能、完整数值/全部效果寿命、官服算法与图形界面另验。',
        'Facts': facts, 'Evidence': list(hashes) + [output_path.resolve().relative_to(root).as_posix()]}
    audit = {'Character': actor, 'Branch': branch, 'Family': family, 'SelectedChoice': selected,
        'ControllerRegistration': registration, 'ControllerRegistrationLocal': local_registration,
        'ControllerQualification': qualification, 'InitialNotes': initial, 'NaturalPreparations': preparations,
        'BeforeDispatch': before, 'QualificationChecks': checks, 'ActualExecution': audited, 'Consumption': consumption,
        'After': after, 'NoteFrameBijection': note_bijection, 'Release': release,
        'Boundary': 'Exact current temporary source and serialized own-wire consumption; no S51698 actor/cast/revision invented. FIFO/phase remains local candidate.'}
    return {'SchemaVersion': 1, 'Kind': KIND, 'ReviewKind': KIND, 'QpcFrequency': frequency,
        'ResonanceChoiceContract': {'Inventory': binding(root, inventory_path), 'Catalog': binding(root, catalog_path),
            'Choice': choice, 'LogDate': date, 'ReviewTools': tools}, 'OriginalHashes': hashes, 'Audit': audit, 'Records': [record]}


def inspect_review(root, review_path, review, row, inventory):
    require(review.get('SchemaVersion') == 1 and review.get('Kind') == review.get('ReviewKind') == row.get('ReviewKind') == KIND,
        'explicit ordered-note capability required')
    require(len(review['Records']) == 1 and {k: v for k, v in row.items() if k not in ('Review', 'EvidenceHashes')} == review['Records'][0],
        'stored record differs from independent original')
    contract = review['ResonanceChoiceContract']; folder = checked_tools(root, contract['ReviewTools'])
    require(read(bound(root, contract['Inventory'])) == inventory, 'different current inventory')
    require(set(row['Evidence']) == set(review['OriginalHashes']) | {review_path.relative_to(root).as_posix()}, 'incomplete evidence closure')
    for value, expected in review['OriginalHashes'].items(): require(digest(path_at(root, value)) == expected, 'original changed: ' + value)
    return folder


def validate_record(row, known, saved, root):
    root = Path(root).resolve(); inventory = getattr(known, 'inventory', None)
    require(inventory is not None, 'current inventory required')
    if saved: review_path = bound(root, row['Review']); review = read(review_path)
    else:
        pending = getattr(known, 'pending_review', None)
        require(pending is not None, 'formal pending review required; facts cannot self-certify')
        review_path, review = pending; review_path = Path(review_path).resolve()
        require(read(review_path) == review, 'pending review changed')
    folder = inspect_review(root, review_path, review, row, inventory); expected = digest(review_path)
    run = subprocess.run([sys.executable, '-I', '-B', str(folder/Path(__file__).name), '--worker', str(root), str(review_path), expected],
        cwd=root, capture_output=True, text=True, encoding='utf-8', timeout=90)
    require(run.returncode == 0, 'frozen raw replay rejected: ' + run.stderr[-2500:])
    require(json.loads(run.stdout) == {'Kind': KIND, 'RawReplay': True, 'SkillId': row['SkillId']}, 'raw replay result differs')
    require(digest(review_path) == expected, 'formal changed during replay')


def capture_source_scope(view, ledger):
    latest = {f"{r['ClassMask']}:{r['Branch']}:{r['SkillId']}": r for r in ledger['Records']}
    selected = {k: r for k, r in latest.items() if r.get('ReviewKind') == KIND}
    require(all(r['Status'] == '已通过' and r['Counted'] is True for r in selected.values()),
        'source overlay only accepts independently passed ordered choices')
    originals = {r['Key']: copy.deepcopy(r) for r in view['Skills'] if r['Key'] in selected}
    require(set(originals) == set(selected) and all(r['Status'] == '已通过' for r in originals.values()),
        'reviewed ordered choice missing from original current view')
    return originals


def apply_source_overlay(view, ledger, inventory_path, tail_path, root, originals):
    """A third, finite temporary capability over the exact prior source stages.

    The prior scope is retained so the export verifier can peel this layer off
    before invoking the unchanged paired/selector/road interpreters.
    """
    from skill_release_source_policy import load_policy, _actual_source
    from skill_release_resonance_ordered_note_catalog import qualify_family
    policy, current, _ = load_policy(tail_path, inventory_path, ledger, root)
    inventory = read(inventory_path)
    export = read(bound(root, policy['CurrentExport']))
    current_infos = {v['Name']: v for v in export['SourceInfo']}
    latest = {f"{r['ClassMask']}:{r['Branch']}:{r['SkillId']}": r for r in ledger['Records']}
    require(originals, 'empty source overlay must not create a declaration')
    prior = {name: copy.deepcopy(view[name]) for name in ('Summary', 'CurrentQualification', 'SourcePolicyChanges')}
    prior['Rows'] = [copy.deepcopy(r) for r in view['Skills'] if r['Key'] in originals]
    require(len(prior['Rows']) == len(originals), 'incomplete prior ordered-key scope')
    details = []
    for key, original in originals.items():
        row = latest[key]
        require(row.get('ReviewKind') == KIND and row['Status'] == '已通过' and row['Counted'] is True,
            'ordered source scope includes another capability')
        review_path = bound(root, row['Review']); review = read(review_path)
        contract = review['ResonanceChoiceContract']
        require(read(bound(root, contract['Inventory'])) == inventory, 'overlay inventory differs')
        inspect_review(root, review_path, review, row, inventory)
        catalog = read(bound(root, contract['Catalog'])); family = qualify_family(catalog)
        infos = {v['Name']: v for v in catalog['SourceInfo']}
        require(all(infos[n] == current_infos[n] for n in ('C_Spell.ini', 'C_SpellFormula.ini', 'C_Enchant.ini')),
            'ordered source differs from actual current policy raw tables')
        source, source_binding = _actual_source(row, root)
        cid = row['ResonanceOrderedNoteChoice']['Controller']
        controls = [v for v in family['Controllers'] if v['Controller'] == cid and row['SkillId'] in v['Choices']]
        require(len(controls) == 1, 'current controller no longer qualifies exact choice')
        qualification = controller_qualification(inventory, source, cid, controls[0]['Choices'], root)
        require(qualification == row['ResonanceOrderedNoteChoice']['ControllerQualification'], 'saved controller qualification differs')
        level = qualification['ActualExpertLevel']
        ranges = [v for v in current['Ranges'].values() if v['OwnerClassMask'] == row['ClassMask']
            and v['Branch'] == row['Branch'] and v['FromLevel'] <= level <= v['ToLevel']]
        require(len(ranges) == 1 and ranges[0]['DefinitionRoots'] == qualification['SelectedRange']['DefinitionRoots']
            and cid in ranges[0]['EffectiveRegistrationCandidates'] and cid not in {v['From'] for v in ranges[0]['Swaps']},
            'actual current controller interval changed')
        details.append({'Key': key, 'Status': 'qualified-current-ordered-note-source',
            'ActualCharacterLevel': qualification['ActualCharacterLevel'], 'ActualExpertLevel': level,
            'RangeId': ranges[0]['RangeId'], 'SourceSnapshot': source_binding, 'NativeReview': row['Review'],
            'Catalog': contract['Catalog'], 'Controller': cid, 'ChildPermanentRegistration': 0,
            'Boundary': 'Only the exact raw-replayed ordered-note capability; no ordinary or persistent registration grant.'})
    view['Skills'] = [copy.deepcopy(originals.get(v['Key'], v)) for v in view['Skills']]
    entries = {v['Key']: v for v in view.get('CurrentQualification', [])}
    for entry in details: entries[entry['Key']] = entry
    order = {v['Key']: n for n, v in enumerate(view['Skills'])}
    view['CurrentQualification'] = sorted(entries.values(), key=lambda v: order[v['Key']])
    view['SourcePolicyChanges'] = [v for v in view.get('SourcePolicyChanges', []) if v['Key'] not in originals]
    for summary in view['Summary']:
        rows = [r for r in view['Skills'] if r['ClassMask'] == summary['ClassMask']]
        counted = [r for r in rows if r['Counted']]; values = Counter(r['Status'] for r in counted)
        summary.update(InputContexts=len(counted), Passed=values['已通过'], Failed=values['失败'],
            Pending=values['待验']+values['待复验'])
    implementation = Path(__file__).resolve(); tag = digest(implementation)
    frozen = root/'work/tmp/resonance-ordered-note-source-qualifiers'/tag/implementation.name
    frozen.parent.mkdir(parents=True, exist_ok=True)
    if not frozen.exists():
        with frozen.open('xb') as stream: stream.write(implementation.read_bytes())
    require(digest(frozen) == tag, 'source qualifier changed during freezing')
    declaration = {'SchemaVersion': 1, 'Kind': 'current-resonance-ordered-note-choice-source-policy',
        'PolicyVersion': 'actual-controller-ordered-notes-v1', 'Implementation': binding(root, frozen),
        'TailPolicy': binding(root, tail_path), 'Qualifications': details, 'PriorScope': prior,
        'Boundary': 'Versioned ordered-note temporary-source composition. Prior paired/selector/road/actual-level declarations and proofs are preserved exactly.'}
    view['ResonanceOrderedNoteSourcePolicy'] = declaration
    return declaration


def worker(root, review_path, expected):
    root, review_path = Path(root).resolve(), Path(review_path).resolve()
    require(digest(review_path) == expected, 'formal changed before replay')
    review = read(review_path); contract = review['ResonanceChoiceContract']
    folder = checked_tools(root, contract['ReviewTools'])
    require(Path(__file__).resolve().parent == folder, 'worker must execute frozen module')
    sys.path.insert(0, str(folder))
    import review_dedicated_skill_release as dedicated
    dedicated.ROOT = root
    inventory_path, catalog_path = bound(root, contract['Inventory']), bound(root, contract['Catalog'])
    inspect_review(root, review_path, review, review['Records'][0], read(inventory_path))
    actual = render(root, catalog_path, inventory_path, contract['Choice'], contract['LogDate'], review['QpcFrequency'], review_path, contract['ReviewTools'])
    require(actual == review and digest(review_path) == expected, 'formal differs from complete frozen raw replay')
    print(json.dumps({'Kind': KIND, 'RawReplay': True, 'SkillId': contract['Choice']}))


if __name__ == '__main__':
    require(len(sys.argv) == 5 and sys.argv[1] == '--worker', 'isolated worker only')
    worker(sys.argv[2], sys.argv[3], sys.argv[4])
