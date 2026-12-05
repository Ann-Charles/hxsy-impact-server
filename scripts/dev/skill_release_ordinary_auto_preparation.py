"""Strict current ordinary automatic-preparation evidence and frozen replay.

The original ordinary/held/selector reviewers keep their own gates. This finite
capability proves one positive registered ordinary preparing input, its unique
source-derived automatic timer, actual execution and complete native End.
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

sys.path.insert(0, str(Path(__file__).resolve().parent))
import skill_release_book_queue_control as common
from skill_release_tiers import native_qualification

ROOT = Path(__file__).resolve().parents[2]
KIND = 'typed-ordinary-auto-preparation-release'
CATALOG_KIND = 'current-ordinary-auto-preparation-release'
TOOL_NAMES = ('skill_release_ordinary_auto_preparation.py',
    'review_ordinary_auto_preparation_skill_release.py', 'skill_release_ordinary_auto_preparation_catalog.py',
    'export_ordinary_auto_preparation_acceptance_catalog.ps1', 'skill_release_book_queue_control.py',
    'skill_release_tiers.py', 'review_native_skill_release.py', 'review_dedicated_skill_release.py')
FACTS = ('LegalSource', 'PositiveNativeRegistration', 'Accepted', 'ActionOrQualifiedActionlessEffect',
    'FullObservation', 'NoUnexpectedFailureOrCancellation', 'ActualConfirmedRelease',
    'CurrentOrdinaryAutomaticPreparationFamilyQualified', 'ActualPreparingPacketAndContext',
    'PreparationAndExecutionSeparated', 'NativeEffectivePreparationObserved',
    'AutomaticReleaseCauseUnderPinnedImplementation', 'NoSecondaryReleaseOrInterrupt',
    'SameActualCastAndCompleteEnd', 'WholeLocalFrameBijection')
read, digest, path_at = common.read, common.digest, common.path_at
binding, bound, write_new, stamp = common.binding, common.bound, common.write_new, common.stamp
u16, u32 = common.u16, common.u32


def require(value, reason):
    if not value:
        raise ValueError('Ordinary automatic preparation: ' + reason)


def tool_tag(rows):
    require(len(rows) == len(TOOL_NAMES) and {v['OriginalSource'] for v in rows}
        == {'scripts/dev/' + n for n in TOOL_NAMES}, 'complete unique tool closure required')
    return hashlib.sha256('\n'.join(v['OriginalSource'] + ':' + v['Sha256']
        for v in sorted(rows, key=lambda v: v['OriginalSource'])).encode()).hexdigest()


def freeze(root):
    source = Path(__file__).resolve().parent
    rows = [{'OriginalSource': 'scripts/dev/' + n, 'Sha256': digest(source/n)} for n in TOOL_NAMES]
    tag = tool_tag(rows); folder = root/'work/tmp/ordinary-auto-preparation-review-tools'/tag
    folder.mkdir(parents=True, exist_ok=True)
    for row in rows:
        target = folder/Path(row['OriginalSource']).name
        if not target.exists():
            with target.open('xb') as stream: stream.write((source/target.name).read_bytes())
        require(digest(target) == row['Sha256'], 'frozen tool changed')
        row['FrozenSource'] = target.relative_to(root).as_posix()
    return {'ToolsetSha256': tag, 'Sources': rows}


def checked_tools(root, tools):
    tag = tool_tag(tools['Sources']); require(tag == tools['ToolsetSha256'], 'toolset tag differs')
    folder = root/'work/tmp/ordinary-auto-preparation-review-tools'/tag
    for row in tools['Sources']:
        p = bound(root, {'Path': row['FrozenSource'], 'Sha256': row['Sha256']})
        require(p.parent == folder and p.name == Path(row['OriginalSource']).name, 'tool path differs')
    return folder


def native_input(document):
    value = document.get('NativeInput', document)
    require(isinstance(value, dict) and isinstance(value.get('Inputs'), list), 'complete original native input required')
    return value


def automatic_preparation_packet(raw, skill, expected_context):
    require(isinstance(raw, bytes) and len(raw) == 14 and u16(raw) == 40994
        and u16(raw, 2) == skill and u32(raw, 8) == expected_context and expected_context > 0
        and raw[12:] == b'\x01\x01', 'exact accepted preparing S40994/context/play-source-action required')
    effective = u32(raw, 4)
    require(0 < effective <= 32767, 'positive bounded native effective preparation required')
    return effective


def automatic_full_gate(accepted_at, effective_tenths, frequency):
    require(all(type(v) is int and v > 0 for v in (accepted_at, effective_tenths, frequency))
        and effective_tenths <= 32767, 'exact native QPC preparation inputs required')
    return accepted_at + (effective_tenths*frequency + 9)//10


def automatic_action_geometry(raw, spell, geometry):
    """Bind the complete current action to this exact preparing context."""
    identity = common.action_identity(raw)  # finite vectors and all reserved/tail flags
    expected = geometry['PreparationContextActor']
    require(identity is not None and expected > 0, 'current complete action/context required')
    if u16(raw) == 16863:
        require(u32(raw, 6) == expected and u32(raw, 24) == 0 and u16(raw, 32) == 0
            and raw[-3:] == b'\0\0\0', 'ordinary scalar action target/reserved/endpoint/skip-cooldown differs')
        return {'PacketKind': 'S16863-scalar', 'ExpectedContextActor': expected, 'TargetActors': [u32(raw, 6)],
            'CooldownTenths': u32(raw, 12), 'ReservedAndSkipCooldownFlagsZero': True,
            'Policy': 'exact-current-preparing-context-target'}
    require(u16(raw) == 42606, 'unqualified automatic action opcode')
    count = u16(raw, 6); targets = [u32(raw, 8+4*n) for n in range(count)]
    offset = 8+4*count
    if spell['AreaShapeMode'] == 1:
        require(count == 1 and targets == [0] and identity[2] == 0xffffffff,
            'automatic directional area1 endpoint action layout differs')
        policy = 'current-area1-single-directional-endpoint-no-target-actor'
    else:
        require(all(v > 0 for v in targets) and len(set(targets)) == len(targets) and expected in targets,
            'automatic chain target array omits exact preparing context or contains zero/duplicates')
        policy = 'complete-current-chain-target-array-contains-exact-preparing-context'
    return {'PacketKind': 'S42606-directional' if spell['AreaShapeMode'] == 1 else 'S42606-chain',
        'ExpectedContextActor': expected, 'TargetActors': targets, 'CooldownTenths': u32(raw, offset+2),
        'ReservedAndSkipCooldownFlagsZero': True, 'Policy': policy}


def timer_source_contract(root, wrapper, paths):
    """Bind the source-derived cause to the actual frozen product, not live code.

    These narrow current-path signatures are a reviewed implementation contract,
    not a claim that arbitrary C# is mechanically verified or official behavior.
    Unknown changed control flow is a diagnostic requiring another capability.
    """
    build = read(path_at(root, wrapper['BuildProof']))
    product_path = path_at(root, build['ProductBuildProof']); product = read(product_path)
    source_path = path_at(root, product['SourceManifest'])
    require(digest(source_path) == product['SourceManifestSha256'].lower()
        and product['Core'].lower() == wrapper['Core'].lower() and product['SourcesFrozen'] is True,
        'timer source is not the exact original successful product')
    manifest = read(source_path); require(isinstance(manifest, list), 'complete physical frozen source manifest required')
    required = {
        'map': 'src/server/Services/Impact.Map/Runtime/MapRuntime.TargetSkills.cs',
        'timer': 'src/server/Shared/Impact.Gameplay.Core/Domain/SharedScenePlayerTargetSkill.cs',
        'charge': 'src/server/Shared/Impact.Gameplay.Core/Domain/SharedScenePlayerSkillCharge.cs',
        'packets': 'src/server/Shared/Impact.Gameplay.Core/Protocol/TargetedSkillEventPackets.cs',
        'actionCodec': 'src/server/Shared/Impact.Gameplay.Core/Protocol/SkillCastPackets.cs',
        'timing': 'src/server/Shared/Impact.Gameplay.Core/Persistence/ClientData/ClientPlayerSkillTimingCatalog.cs',
        'policy': 'src/server/Shared/Impact.Gameplay.Core/Domain/PlayerSkillPreparationPolicy.cs'}
    sources, text = {}, {}
    for label, name in required.items():
        matches = [v for v in manifest if v['OriginalSource'] == name]
        require(len(matches) == 1, 'missing/ambiguous frozen timer source: ' + name)
        entry = matches[0]; p = path_at(root, entry['Path'])
        require(digest(p) == entry['Hash'].lower(), 'frozen timer source bytes changed: ' + name)
        sources[label] = {'OriginalSource': name, **binding(root, p)}; paths.add(p)
        text[label] = p.read_text(encoding='utf-8-sig')
    norm = lambda s: re.sub(r'\s+', '', s)
    mp, tm, ch, pk = (norm(text[k]) for k in ('map', 'timer', 'charge', 'packets'))
    require(mp.count('if(definition.HasOrdinaryPreparation)') == 1, 'ordinary preparation source branch changed')
    body = mp.split('if(definition.HasOrdinaryPreparation)', 1)[1].split('CurrentPlayerSkillChainPolicy?', 1)[0]
    require('if(skillProfile.Preparationisnotnull)' in body
        and 'targetSkills.Timing.TryCreatePreparation(characterAppearance,learning.Definition!,outvarpreparation,outreason)' in body
        and 'Preparation=preparation,HitOffsets=skillProfile.HitOffsets.Select(t=>t+TimeSpan.FromMilliseconds(preparation.Tenths*100L)).ToArray()' in body,
        'current unique ordinary preparation owner/offset source changed')
    require('if((definition.DefinitionFlags&0x400000000UL)!=0)' in mp
        and 'PlayerSkillExecutionAdapter.TryAttachCharge(' in mp
        and 'pending.Plan.Profile.Chargeisnull' in ch, 'held/secondary-release separation changed')
    require('if(!pending.ActionStarted)' in tm
        and 'if(elapsed<pending.Plan.StartedAt+TimeSpan.FromMilliseconds(pending.Plan.Profile.Preparation!.Tenths*100L))continue;' in tm
        and 'pending.ActionStarted=true;PinPlayerSkillChain(pending,actors[pending.Plan.TargetActorId]);' in tm
        and 'RecordPlayerSkillEvent(pending.Plan,SceneOrdinaryCombatEventKind.Started,-1,0,null)' in tm,
        'current automatic elapsed-timer/full-preparation execution path changed')
    require('SceneOrdinaryCombatEventKind.Preparingwhenplan.Profile.Preparationis{}preparation=>' in pk
        and 'SkillCastPackets.Preparation(preparation.SkillId,checked((uint)preparation.Tenths),plan.TargetActorId,playPreparationAction:true)' in pk
        and 'if(plan.Profile.Preparationisnull&&plan.KeepingCycle==0&&!plan.TriggeredAction)' in pk,
        'preparing warning and actual execution publication roles changed')
    codec = norm(text['actionCodec'])
    require('.U16(skillId).U32(cooldownTenths).U32(BitConverter.SingleToUInt32Bits(sourcePosition.X))' in codec
        and '.U32(castId).U32(targetActorId).U16(skillId)' in codec
        and 'returnwriter.Byte(0).Byte(0).Byte(skipCooldown?(byte)1:(byte)0).Build();' in codec
        and 'foreach(vartargetintargets)writer.U32(target.ActorId);' in codec
        and 'returnwriter.U16(0).U32(plan.Profile.Definition.AnimationSelector).Byte(0).Build();' in codec,
        'current action target/vector/reserved/skip-cooldown codec changed')
    timing = norm(text['timing'])
    preparing = timing.split('publicboolTryCreatePreparation(', 1)[1].split('publicboolTryCreateQualified(', 1)[0]
    require('CurrentSpellWarningBaseTime.TryReadTenths(source.RawFields[36],outvartenths)' in preparing
        and 'preparation=new(master.SkillId,tenths);' in preparing
        and not any(token in preparing for token in ('SpellModifier(', '.Modifiers.', 'ReadPlayerAttributes(', 'CooldownEffectValue')),
        'current raw-base-only preparation candidate changed or added modifiers without this capability')
    paths.update((product_path, source_path))
    return {'SchemaVersion': 1, 'Kind': 'pinned-current-ordinary-automatic-preparation-source',
        'CoreSha256': wrapper['Core'].lower(), 'Product': binding(root, product_path), 'SourceManifest': binding(root, source_path),
        'Sources': sources, 'Cause': 'unique-current-ordinary-elapsed-timer-without-secondary-release',
        'DurationPolicy': 'current-public-raw-warning-base-candidate-no-buff-or-speed-scaling-in-this-path',
        'WarningPresentation': 'S40994 play-source-action reads original3 locally; not another native cast/action',
        'Inference': True, 'ObservedDedicatedReasonLog': False,
        'Boundary': 'Source-derived automatic cause under this exact current implementation plus complete actual input/wire gates. No invented Map reason log or official timing formula.'}


def audit_automatic_input(original, definition, execution, whole, actor, rank, wrapper, frequency, date):
    from review_native_skill_release import current_request_geometry
    plan = original['Plan']; inputs = original['Inputs']
    require(original.get('Error') is None and plan['InputKind'] == 'ordinary-preparation'
        and plan['Requested'] is True and plan['InputSupported'] is True and plan['NativeRegisteredValue'] == rank,
        'one error-free supported positive ordinary automatic preparation required')
    require(len(inputs) == 1 and inputs[0]['Phase'].endswith('/actual-input'), 'key-up, retry or second release input is not automatic')
    request = inputs[0]; raw_request = bytes.fromhex(request['Hex']); skill = definition['SkillId']
    require(len(raw_request) == 10 and u16(raw_request, 2) == skill and u16(raw_request, 8) == 0,
        'actual registered control0 request differs')
    require(original.get('TemporaryExecutionQualification') is None and original.get('SelectorPreparation') is None
        and original.get('DirectReleaseQualification') is None and original.get('PreparationKeyUpInput') is None
        and original.get('ExplicitHoldRequested') is False and original.get('DirectReleaseRequested') is False,
        'temporary, selector8, direct or held qualification cannot become automatic')
    geometry = current_request_geometry(definition, plan, request, actor)
    receipt, observation = original['Receipt'], original['ReleaseObservation']; context = observation['Context']
    require(receipt['Character'] == actor and receipt['Skill'] == receipt['RequestedSkillId'] == receipt['ExpectedExecutionSkillId'] == skill
        and receipt['RequestHex'] == request['Hex'] and receipt['RequestOpcode'] == u16(raw_request)
        and receipt['RequestSentTimestamp'] == request['At'] and receipt['RequestSentUtc'] == request['Utc'], 'request/receipt identity or clock differs')
    require(stamp(request['Utc']).astimezone(dt.timezone(dt.timedelta(hours=8))).date().isoformat() == date,
        'input date differs from exact UTC+8 original directory')
    require(receipt['Accepted'] is True and receipt['Rejected'] is False and receipt['Failures'] == receipt['Cancellations'] == 0
        and receipt['ObservationInterrupted'] is False and receipt['Attempts'] == 1 and not receipt['FailureFrames']
        and not receipt['StopFrames'] and not receipt.get('PriorMisses'), 'rejected/cancelled/interrupted/retried input')
    require(observation['WindowComplete'] is True and observation['TimedOut'] is False and observation['DroppedFrames'] == 0
        and observation['RequestAt'] == request['At'] and context['ActualRank'] == rank and context['RankSource'] == skill
        and context['KeepingInput'] is False and context['ExpectedKeepingStopReason'] is None
        and context.get('ConcurrentMovement') is None, 'complete same ordinary positive source window missing')
    spell = execution['Definition']; timing = context['Timing']; preparation = execution['OrdinaryPreparation']
    require(execution['PlayerDefinition'] == definition and spell['Skill'] == skill and len(spell['RawFields']) == 87
        and spell['RawFields'] == definition['Source']['RawFields'] and definition['Kind'] == plan['SourceKind']
        and all(timing.get(k) == v for k, v in execution['Timing']['Derived'].items())
        and timing['Skill'] == skill and timing['Registered'] == rank and timing['Actionless'] is False
        and context['ExecutionTargetMode'] == spell['TargetMode']
        and context['ExecutionIsSelfEffectCast'] == spell['IsSelfEffectCast'], 'same-Core complete source/timing differs')
    require(plan['PreparationWarningBaseRaw'] == preparation['RawWarningBase'] == spell['RawFields'][36]
        and plan['PreparationTenths'] == preparation['WarningBaseTenths']
        and timing['PreparationMilliseconds'] == preparation['PublicCandidateTenths']*100 > 0,
        'raw base/public candidate timing projection differs')
    require(timing['SourceObservationMilliseconds'] == timing['PreparationMilliseconds']
        + max(timing['LastHitMilliseconds'], timing['EndMilliseconds'], timing['CastGateMilliseconds']) + 1500
        and timing['SourceObservationMilliseconds'] < context['WindowBudgetMilliseconds'] <= 180000,
        'source timing/full window budget differs')
    frames = [(v, bytes.fromhex(v['Hex'])) for v in original['Frames'] if request['At'] <= v['At'] <= observation['EndedAt']]
    require(frames and all(len(raw) >= 2 and u16(raw) == f['Opcode'] for f, raw in frames)
        and not any(f['Opcode'] in (1978, 63186) for f, raw in frames), 'invalid raw frames or actual failure/interruption')
    starts = [(f, raw) for f, raw in frames if f['Opcode'] == 40994]
    require(len(starts) == 1 and starts[0][0] == observation['Accepted'], 'another admission obscures unique automatic source')
    accepted, raw_accepted = starts[0]
    effective = automatic_preparation_packet(raw_accepted, skill, geometry['PreparationContextActor'])
    require(original['ExpectedPreparationContextActor'] == geometry['PreparationContextActor']
        and preparation['ActualNativeTenths'] == effective
        and effective == preparation['PublicCandidateTenths'],
        'actual effective preparation differs from this pinned public candidate; modifiers need a separate qualified mapping')
    if original.get('NativePreparationTenths') is not None:
        require(original['NativePreparationTenths'] == effective, 'optional native preparation metadata differs')
    if original.get('AcceptedPreparationFrame') is not None:
        require(original['AcceptedPreparationFrame'] == accepted, 'optional preparing frame metadata differs')
    full_at = automatic_full_gate(accepted['At'], effective, frequency)
    actions = [(f, raw, common.action_identity(raw)) for f, raw in frames if f['Opcode'] in (16863, 42606)]
    require(len(actions) == 1 and actions[0][2][1] == skill and actions[0][2][0] > 0
        and actions[0][0]['At'] >= full_at, 'no unique full-preparation execution action; warning presentation is not release')
    action, raw_action, identity = actions[0]
    action_geometry = automatic_action_geometry(raw_action, spell, geometry)
    if action['Opcode'] == 42606 and spell['AreaShapeMode'] == 1:
        require(u16(raw_action, 6) == 1 and u32(raw_action, 8) == 0 and identity[2] == 0xffffffff,
            'automatic directional action layout differs')
    else:
        require(identity[2] == timing['Action'] == spell['AnimationSelector'] == int(spell['RawFields'][3]),
            'warning/default selector cannot replace actual current execution action')
    require(observation['AllActions'] == [action] and observation['Action'] == action,
        'collector action identity differs from independently decoded native action')
    motion = execution['Timing']['Motion']; ends = [v for v in motion['Keys'] if v['Name'] == 'end']
    require(timing['MotionSha256'] and timing['KfmSha256'] and len(ends) == 1
        and motion['DeclaredKeyCount'] == len(motion['Keys'])
        and all(math.isfinite(v['TimeSeconds']) and v['TimeSeconds'] >= 0 for v in motion['Keys'])
        and timing['EndMilliseconds'] == math.ceil(struct.unpack('<f', struct.pack('<f', ends[0]['TimeSeconds']))[0]*1000)
        and timing['EndMilliseconds'] >= timing['LastHitMilliseconds'] >= 0,
        'full current execution Motion End differs')
    add = lambda at, ms: at + math.ceil(ms*frequency/1000)
    required = max(add(request['At'], max(wrapper['ObserveMilliseconds'], plan['PreparationTenths']*100+1500)),
        add(accepted['At'], effective*100 + timing['CastGateMilliseconds'] + 1500),
        add(action['At'], max(timing['LastHitMilliseconds'], timing['EndMilliseconds']) + 1500))
    require(observation['RequiredEndAt'] == required and observation['EndedAt'] >= required
        and receipt['ObservationEndTimestamp'] >= observation['EndedAt']
        and receipt['ObservationMilliseconds'] == int((receipt['ObservationEndTimestamp']-request['At'])*1000/frequency),
        'automatic release full preparation/action/End/tail not completely observed')
    wire = common.frame_bijection(original, whole, actor, request, observation['EndedAt'], frequency)
    results = [f for f, raw in frames if f['Opcode'] == 8941 and len(raw) >= 4 and u16(raw, 2) == skill]
    return {'Skill': skill, 'Rank': rank, 'RankSource': skill, 'Request': request, 'Accepted': accepted,
        'NativeEffectivePreparationTenths': effective, 'FullPreparationGateAt': full_at,
        'WarningActionSource': preparation['WarningAction'], 'ExecutionAction': action, 'Cast': identity[0],
        'Timing': timing, 'RequiredEndAt': required, 'EndedAt': observation['EndedAt'], 'Geometry': geometry,
        'ActionGeometry': action_geometry,
        'ObservedResults': results, 'WholeLocalFrameBijection': wire,
        'Boundary': 'Warning action is static client source only. Actual automatic execution requires this later raw action; exact healing amounts/all Buff lifetimes/GUI remain separate.'}


def render(root, catalog_path, inventory_path, skill, date, frequency, output_path, tools):
    from review_dedicated_skill_release import native_rank
    from skill_release_ordinary_auto_preparation_catalog import qualify_family, qualify_selected
    require(type(frequency) is int and frequency > 0 and re.fullmatch(r'\d{4}-\d{2}-\d{2}', date), 'actual QPC and explicit date required')
    catalog, docs, base, inventory, paths = common.collect(root, catalog_path, inventory_path,
        catalog_kind=CATALOG_KIND, binary_directory='ordinary-auto-preparation-catalog-binaries')
    wrapper, setup, source, whole = (docs[k] for k in ('Wrapper', 'Setup', 'Sources', 'Whole'))
    original = native_input(docs['Input'])
    require(base.relative_to(root).parts[:3] == ('work', 'logs', date.replace('-', ''))
        and base.name.startswith('skill-release-') and wrapper['ExitCode'] == 0
        and setup['Persistent'] is True and setup['Retained'] is True and len(setup['Members']) == 1,
        'one completed retained actual run required')
    actor = setup['Members'][0]['Id']; profile = source['Profile']; branch = profile['WeaponExpert']['SelectedBranch']
    require(branch == wrapper['Branch'] and original['Plan']['Skill'] == skill,
        'actual selected branch/input differs')
    require(all(setup[k] == inventory[k] == catalog[k] for k in ('GameSha256', 'PackageIndexSha256')), 'current resource identity differs')
    family = qualify_family(catalog); selected = qualify_selected(catalog, skill)
    source_rows = [v for v in source['Skills'] if v['SkillId'] == skill]
    require(len(source_rows) == 1, 'actual positive current player source missing/ambiguous')
    definition = source_rows[0]
    require(definition['Source']['RawFields'] == selected['RawFields'], 'actual complete raw source differs from family')
    static = read(path_at(root, inventory['TierContextSource']['CatalogEvidence']))
    infos = {v['Name']: v for v in catalog['SourceInfo']}; originals = {v['Name']: v for v in static['SourceInfo']}
    require(all(infos[n] == originals[n] for n in ('C_Spell.ini', 'C_SpellFormula.ini', 'C_Enchant.ini')), 'canonical provenance differs')
    own = [v for v in whole if v['Character'] == actor]; request = original['Inputs'][0]
    rank, registration = native_rank(own, skill, request['Utc'])
    require(rank > 0 and rank == original['Plan']['NativeRegisteredValue'], 'actual positive native registration missing')
    source_qualification = native_qualification(inventory, source, skill, root)
    require(len(catalog['Executions']) == 1 and catalog['Executions'][0]['Label'] == 'Execution', 'one complete current execution Catalog required')
    execution = catalog['Executions'][0]
    require(execution['PlayerDefinition'] == definition and execution['Definition']['RawFields'] == selected['RawFields'],
        'same-Core exact positive registered definition differs')
    require(catalog.get('CompleteGraphsQualified') is True and catalog.get('GraphReasons') == [], 'current full effect graph is incomplete')
    effect_ids = set()
    for effect in catalog['Effects']:
        require(effect['Effect'] not in effect_ids and effect['Gaps'] == [] and effect['GraphQualified'] is True
            and effect['GraphReasons'] == [] and effect['ProjectionReasons'] == [], 'effect graph has duplicates or gaps')
        effect_ids.add(effect['Effect'])
        raw = effect['RawFields']
        require(len(raw) == 63 and raw[0] == str(effect['Effect'])
            and effect['CurrentProgram']['Definition']['RawFields'] == raw
            and effect['CurrentProgram']['Definition']['SourceSha256'] == effect['SourceSha256'], 'effect original/current program differs')
    source_contract = timer_source_contract(root, wrapper, paths)
    actual = audit_automatic_input(original, definition, execution, own, actor, rank, wrapper, frequency, date)
    require(native_rank(own, skill, (stamp(request['Utc']) + dt.timedelta(seconds=(actual['EndedAt']-request['At'])/frequency)).isoformat())[0] == rank,
        'positive registration changed before complete release observation')
    admission, release = docs['Admission'], docs['Release']
    require(release['Confirmed'] is True and release['Retained'] is True and release['Owner']['OwnerPresent'] is False
        and release['Owner']['LeaseUntilUtcMs'] == 0 and admission['Before']['OwnerPresent'] is False
        and admission['After']['OwnerPresent'] is True
        and release['Owner']['OwnerEpoch'] == admission['After']['OwnerEpoch'] == admission['Before']['OwnerEpoch']+1,
        'normal actual-epoch retained Confirmed missing')
    lines = []
    for entry in wrapper['Appends']:
        if entry['File'].endswith('.log'): lines.extend((base/entry['File']).read_text(encoding='utf-8-sig').splitlines())
    require(not any(re.search(r'faulted|exception|degraded|unresolved|reject|refus|aborted|consumer-unavailable|unqualified', v, re.I)
        for v in lines), 'same actual Map append contains unresolved failure')
    folder = checked_tools(root, tools)
    require(catalog['HelperSha256'] == digest(folder/'export_ordinary_auto_preparation_acceptance_catalog.ps1'), 'Catalog exporter differs from frozen tool')
    for entry in tools['Sources']: paths.add(bound(root, {'Path': entry['FrozenSource'], 'Sha256': entry['Sha256']}))
    hashes = {p.relative_to(root).as_posix(): digest(p) for p in sorted(paths)}
    preparation = execution['OrdinaryPreparation']
    capability = {'SourceQualification': source_qualification, 'RawWarningBase': preparation['RawWarningBase'],
        'WarningBaseTenths': preparation['WarningBaseTenths'], 'CurrentPublicCandidateTenths': preparation['PublicCandidateTenths'],
        'NativeEffectiveTenths': actual['NativeEffectivePreparationTenths'], 'WarningAction': preparation['WarningAction'],
        'ExecutionAction': actual['Timing']['Action'], 'AutomaticCause': source_contract,
        'Boundary': 'Raw warning base, current local candidate and actual effective wire duration are distinct evidence. Equality is proved only for this run; official Buff/cast-speed timing formula and warning GUI are not asserted.'}
    record = {'ClassMask': profile['ClassMask'], 'Branch': branch, 'SkillId': skill, 'Status': '已通过', 'Counted': True,
        'Batch': base.name, 'VerifiedAt': date, 'InputKind': 'ordinary-auto-preparation', 'ReviewKind': KIND,
        'OrdinaryAutoPreparation': capability, 'Facts': {name: True for name in FACTS},
        'EffectStatus': f"真实自动准备{actual['NativeEffectivePreparationTenths']}t后执行；正登记、准确动作与完整End通过。",
        'Issue': '自动原因按本次冻结实现唯一timer分支、无二次释放和真实满门动作封闭；未伪造专用reason日志。完整治疗数值、全部Buff寿命、官服准备公式与GUI另验。',
        'Evidence': list(hashes) + [output_path.resolve().relative_to(root).as_posix()]}
    return {'SchemaVersion': 1, 'Kind': KIND, 'ReviewKind': KIND, 'QpcFrequency': frequency,
        'OrdinaryAutoPreparationContract': {'Inventory': binding(root, inventory_path), 'Catalog': binding(root, catalog_path),
            'Skill': skill, 'LogDate': date, 'ReviewTools': tools}, 'OriginalHashes': hashes,
        'Audit': {'Character': actor, 'Branch': branch, 'Family': family, 'Selected': selected, 'Registration': registration,
            'SourceQualification': source_qualification, 'SourceDerivedAutomaticCause': source_contract,
            'ActualExecution': actual, 'Release': release, 'Boundary': capability['Boundary']}, 'Records': [record]}


def inspect_review(root, review_path, review, row, inventory):
    require(review.get('SchemaVersion') == 1 and review.get('Kind') == review.get('ReviewKind') == row.get('ReviewKind') == KIND,
        'explicit automatic-preparation capability required')
    require(len(review['Records']) == 1 and {k: v for k, v in row.items() if k not in ('Review', 'EvidenceHashes')} == review['Records'][0],
        'stored record differs from exact independent original')
    contract = review['OrdinaryAutoPreparationContract']; folder = checked_tools(root, contract['ReviewTools'])
    require(read(bound(root, contract['Inventory'])) == inventory, 'different source inventory')
    require(set(row['Evidence']) == set(review['OriginalHashes']) | {review_path.relative_to(root).as_posix()}, 'incomplete original closure')
    for value, expected in review['OriginalHashes'].items(): require(digest(path_at(root, value)) == expected, 'original changed: ' + value)
    return folder


def validate_record(row, known, saved, root):
    root = Path(root).resolve(); inventory = getattr(known, 'inventory', None)
    require(inventory is not None, 'current source inventory required')
    if saved: review_path = bound(root, row['Review']); review = read(review_path)
    else:
        pending = getattr(known, 'pending_review', None)
        require(pending is not None, 'formal pending review required; facts cannot self-certify')
        review_path, review = pending; review_path = Path(review_path).resolve()
        require(read(review_path) == review, 'pending review changed')
    folder = inspect_review(root, review_path, review, row, inventory); expected = digest(review_path)
    result = subprocess.run([sys.executable, '-I', '-B', str(folder/Path(__file__).name), '--worker', str(root), str(review_path), expected],
        cwd=root, capture_output=True, text=True, encoding='utf-8', timeout=90)
    require(result.returncode == 0, 'isolated frozen raw replay rejected: ' + result.stderr[-2500:])
    require(json.loads(result.stdout) == {'Kind': KIND, 'RawReplay': True, 'SkillId': row['SkillId']}, 'raw replay output differs')
    require(digest(review_path) == expected, 'review changed during replay')


def worker(root, review_path, expected):
    root, review_path = Path(root).resolve(), Path(review_path).resolve()
    require(digest(review_path) == expected, 'review changed before replay')
    review = read(review_path); contract = review['OrdinaryAutoPreparationContract']
    folder = checked_tools(root, contract['ReviewTools'])
    require(Path(__file__).resolve().parent == folder, 'worker must use frozen module')
    sys.path.insert(0, str(folder))
    import review_dedicated_skill_release as dedicated
    dedicated.ROOT = root
    inventory_path, catalog_path = bound(root, contract['Inventory']), bound(root, contract['Catalog'])
    inspect_review(root, review_path, review, review['Records'][0], read(inventory_path))
    actual = render(root, catalog_path, inventory_path, contract['Skill'], contract['LogDate'], review['QpcFrequency'], review_path, contract['ReviewTools'])
    require(actual == review and digest(review_path) == expected, 'review differs from complete frozen raw replay')
    print(json.dumps({'Kind': KIND, 'RawReplay': True, 'SkillId': contract['Skill']}))


if __name__ == '__main__':
    require(len(sys.argv) == 5 and sys.argv[1] == '--worker', 'isolated worker only')
    worker(sys.argv[2], sys.argv[3], sys.argv[4])
