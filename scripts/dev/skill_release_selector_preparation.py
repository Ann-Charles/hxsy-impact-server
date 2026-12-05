"""Independent selector8 preparation audit, frozen replay and source nominations.

No game/PG/native input. Early fallback is a condition audit (Records=[]).
Full execution is an independent variant candidate; intake additionally requires
an explicit all-family source policy. Existing direct/ordinary gates are unused.
"""
import argparse
from collections import Counter
import copy
import datetime as dt
import hashlib
import importlib.util
import json
import math
from pathlib import Path
import re
import struct
import subprocess
import sys
import uuid

KIND = 'typed-selector8-resource-release'
CATALOG_KIND = 'current-selector8-preparation-family'
SOURCE_KIND = 'current-selector8-resource-variant'
POLICY_KIND = 'current-selector8-variant-source-policy'
MODES = {'selector8-early-key-up', 'selector8-full-key-up'}
TOOLS = ('skill_release_selector_preparation.py', 'skill_release_tiers.py',
         'review_dedicated_skill_release.py', 'export_selector_preparation_acceptance_catalog.ps1')
FACTS = ('LegalSource', 'Accepted', 'ActionOrQualifiedActionlessEffect', 'FullObservation',
         'NoUnexpectedFailureOrCancellation', 'ActualConfirmedRelease',
         'ParentPositiveNativeRegistration', 'CurrentSelector8Family', 'ActualFullResourceBefore',
         'ExactPreparationAndReleaseCause', 'ExactExpectedExecution', 'WholeLocalFrameBijection')


def require(value, reason):
    if not value:
        raise ValueError('Selector preparation: ' + reason)


def read(path):
    def unique(items):
        result = {}
        for key, value in items:
            require(key not in result, 'duplicate JSON member: ' + key)
            result[key] = value
        return result
    return json.loads(Path(path).read_text(encoding='utf-8-sig'), object_pairs_hook=unique)


def digest(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def binding(root, path):
    root, path = Path(root).resolve(), Path(path).resolve()
    require(path.is_relative_to(root), 'original leaves workspace')
    return {'Path': path.relative_to(root).as_posix(), 'Sha256': digest(path)}


def bound(root, value):
    root = Path(root).resolve()
    require(isinstance(value, dict) and set(value) == {'Path', 'Sha256'}, 'exact original path/hash required')
    path = (root / value['Path']).resolve()
    require(not Path(value['Path']).is_absolute() and path.is_relative_to(root)
            and path.relative_to(root).as_posix() == value['Path']
            and re.fullmatch('[0-9a-f]{64}', value['Sha256']) and digest(path) == value['Sha256'],
            'original path/hash changed: ' + str(value.get('Path')))
    return path


def write_new(path, value):
    with Path(path).open('x', encoding='utf-8') as stream:
        json.dump(value, stream, ensure_ascii=False, indent=2)
        stream.write('\n')


def tag(rows):
    require(len(rows) == len(TOOLS) and {Path(v['OriginalSource']).name for v in rows} == set(TOOLS)
            and len({v['OriginalSource'] for v in rows}) == len(rows), 'incomplete frozen dependencies')
    return hashlib.sha256('\n'.join(v['OriginalSource'] + ':' + v['Sha256']
        for v in sorted(rows, key=lambda v: v['OriginalSource'])).encode()).hexdigest()


def freeze(root):
    source_dir=Path(__file__).resolve().parent
    rows = [{'OriginalSource': 'scripts/dev/'+name, 'Sha256': digest(source_dir/name)} for name in TOOLS]
    identifier = tag(rows)
    folder = root / 'work/tmp/selector-preparation-review-tools' / identifier
    folder.mkdir(parents=True, exist_ok=True)
    for row in rows:
        path = folder / Path(row['OriginalSource']).name
        if not path.exists():
            with path.open('xb') as stream:
                stream.write((source_dir / Path(row['OriginalSource']).name).read_bytes())
        require(digest(path) == row['Sha256'], 'frozen tool changed')
        row['FrozenSource'] = path.relative_to(root).as_posix()
    return {'ToolsetSha256': identifier, 'Sources': rows}


def checked_tools(root, tools):
    identifier = tag(tools['Sources'])
    require(identifier == tools['ToolsetSha256'], 'toolset tag differs')
    folder = root / 'work/tmp/selector-preparation-review-tools' / identifier
    for row in tools['Sources']:
        path = bound(root, {'Path': row['FrozenSource'], 'Sha256': row['Sha256']})
        require(path.parent == folder and path.name == Path(row['OriginalSource']).name, 'frozen dependency path differs')
    return folder


def stamp(value):
    return dt.datetime.fromisoformat(value.replace('Z', '+00:00'))


def u16(raw, at):
    return struct.unpack_from('<H', raw, at)[0]


def u32(raw, at):
    return struct.unpack_from('<I', raw, at)[0]


def action(raw):
    if u16(raw, 0) == 16863:
        require(len(raw) >= 39, 'incomplete S16863')
        count = u16(raw,32); second = 34 + count*4
        require(count <= 64 and second+2 <= len(raw) and u16(raw,second) == count
                and len(raw) == 39+count*8 and raw[-3:] == b'\0\0\0'
                and all(math.isfinite(struct.unpack_from('<f',raw,pos)[0]) for pos in
                        [16,20]+list(range(34,second,4))+list(range(second+2,len(raw)-3,4))),
                'incomplete or nonfinite native action endpoint vectors/terminal flags')
        return u32(raw, 2), u16(raw, 10), u32(raw, 28)
    if u16(raw, 0) == 42606:
        require(len(raw) >= 35, 'incomplete S42606')
        count = u16(raw,6); offset = 8+4*count
        require(1 <= count <= 129 and offset+8 <= len(raw), 'S42606 target vector exceeds original')
        xcount=u16(raw,offset+6); xpos=offset+8; ypos=xpos+4*xcount
        require(xcount == count and ypos+2 <= len(raw), 'S42606 X vector differs')
        ycount=u16(raw,ypos); tail=ypos+2+4*ycount
        require(ycount == count and tail+7 == len(raw) and u16(raw,tail) == 0 and raw[-1] == 0
                and all(math.isfinite(struct.unpack_from('<f',raw,pos)[0]) for pos in
                        list(range(xpos,ypos,4))+list(range(ypos+2,tail,4))), 'S42606 finite XY or terminal layout differs')
        return u32(raw,2),u16(raw,offset),u32(raw,tail+2)
    return None


def inspect_catalog(root, catalog, inventory):
    require(catalog.get('SchemaVersion') == 1 and catalog.get('Kind') == CATALOG_KIND
            and catalog.get('ReadOnly') is True and catalog.get('StaticOnly') is False, 'actual source Catalog required')
    docs = {name: read(bound(root, value)) for name, value in catalog['Bindings'].items()}
    require(docs['Inventory'] == inventory, 'another immutable inventory')
    base = bound(root, catalog['Bindings']['Input']).parent
    require(all(bound(root, catalog['Bindings'][name]).parent == base
                for name in ('Sources', 'Whole', 'Wrapper', 'Setup', 'Admission', 'Release')), 'cross-run source documents')
    wrapper, source, original = docs['Wrapper'], docs['Sources'], docs['Input']
    meta = original['SelectorPreparation']
    require(wrapper['ExitCode'] == 0 and wrapper.get('PreparationMode') == meta['Mode'] in MODES
            and not wrapper.get('DirectReleaseRequested') and len(docs['Setup']['Members']) == 1,
            'actual single preparation run required')
    for field in ('GameSha256', 'PackageIndexSha256'):
        require(catalog[field] == inventory[field] == docs['Setup'][field], 'resource identity differs')
    actor = docs['Setup']['Members'][0]['Id']
    require(original['Receipt']['Character'] == actor and source['Profile']['WeaponExpert']['SelectedBranch'] == wrapper['Branch'],
            'actual owner/branch differs')
    execution = catalog['Execution']
    core = bound(root, execution['FrozenCore'])
    require(core.is_relative_to(root / 'work/tmp/selector-preparation-catalog-binaries')
            and digest(core) == wrapper['Core'].lower() == execution['BeforeCoreSha256'] == execution['AfterCoreSha256'], 'executed Core differs')
    build_path = bound(root, execution['BuildProof']); build = read(build_path)
    product_path = bound(root, execution['ProductBuildProof']); product = read(product_path)
    require(build_path.relative_to(root).as_posix() == wrapper['BuildProof']
            and digest(build_path) == wrapper['BuildProofSha256'].lower()
            and build.get('BuildExitCode', build.get('ExitCode')) == 0
            and build['SourcesFrozen'] is True and build['ProductArtifactsFrozen'] is True
            and build['Dll'].lower() == wrapper['Harness'].lower() and build['Core'].lower() == wrapper['Core'].lower(),
            'actual harness/source/artifact pin differs')
    require(product_path.relative_to(root).as_posix() == build['ProductBuildProof']
            and digest(product_path) == build['ProductBuildProofSha256'].lower()
            and product['Core'].lower() == wrapper['Core'].lower() and product['SourcesFrozen'] is True,
            'actual product pin differs')
    manifest = bound(root, execution['ProductSourceManifest'])
    require(manifest.relative_to(root).as_posix() == product['SourceManifest']
            and digest(manifest) == product['SourceManifestSha256'].lower(), 'product manifest differs')
    artifacts = bound(root, execution['ProductArtifactManifest'])
    consumer = bound(root, execution['FrozenMap'])
    require(artifacts.relative_to(root).as_posix() == product['ArtifactManifest']
            and digest(artifacts) == product['ArtifactManifestSha256'].lower()
            and consumer.is_relative_to(root / 'work/tmp/selector-preparation-catalog-binaries')
            and any(Path(v['Path']).name == 'Impact.Map.dll' and v['Hash'].lower() == digest(consumer)
                    for v in read(artifacts)), 'executed Map consumer is not bound to actual product artifacts')
    maps = [v for v in read(bound(root, execution['FleetEvidence']))['services'] if v['role'] == 'map']
    require(len(maps) == 1 and maps[0]['instanceId'] == wrapper['MapInstance'], 'actual Map instance differs')
    return docs, base, actor


def whole_local_bijection(original, whole, actor, main, start_at, end_at, frequency):
    """Strict bounded receiver-clock comparison; no match-by-payload widening.

    QPC/UTC use the same input anchor. One millisecond covers callback order at
    the exact boundary; every matching pair must be within100ms. Ambiguity or
    a missing/extra original is unproven, never repaired by a synthesized frame.
    """
    ids = {8034, 40994, 16863, 42606, 8941, 63186, 1978, 17501, 28356, 28336}
    local = [f for f in original['Frames'] if start_at <= f['At'] <= end_at and f['Opcode'] in ids]
    require(local and all(u16(bytes.fromhex(f['Hex']), 0) == f['Opcode'] for f in local), 'local raw opcode differs')
    anchor = stamp(main['Utc'])
    def utc(at):
        return anchor + dt.timedelta(seconds=(at-main['At'])/frequency)
    selected = [f for f in whole if f['Character'] == actor and f['Id'] in ids
                and utc(start_at)-dt.timedelta(milliseconds=1) <= stamp(f['Utc']) <= utc(end_at)]
    require(Counter(f['Hex'].upper() for f in local) == Counter(f['Hex'].upper() for f in selected),
            'whole/local relevant frame multisets differ')
    require([f['Hex'].upper() for f in local] == [f['Hex'].upper() for f in selected], 'whole/local relevant stream order differs')
    pairs = []
    for left, right in zip(local, selected):
        error = abs((stamp(right['Utc'])-utc(left['At'])).total_seconds()*1000)
        require(error <= 100, 'whole/local receiver QPC/UTC drift exceeds100ms')
        pairs.append({'At': left['At'], 'Utc': right['Utc'], 'Opcode': left['Opcode'], 'Hex': left['Hex'], 'ClockErrorMilliseconds': error})
    return {'Policy': 'same-owner-input-anchor-strict-window-v1', 'StartAt': start_at,
            'EndAt': end_at, 'Count': len(pairs), 'Pairs': pairs}


RESOURCE_EVIDENCE_VERSION = 'source-bound-net-drop-positive-increments-v1'
# Capability version support is by the executed public algorithm's complete
# consumer source bytes, never a skill ID, post-resource value or sample owner.
SUPPORTED_RESOURCE_CONSUMERS = {'src/server/Services/Impact.Map/Runtime/MapRuntime.Gameplay.cs': '46b7901987643ebb56130a025b3689c3cbebdd1ac9545b67f724fe1f73b1c067', 'src/server/Services/Impact.Map/Runtime/MapRuntime.TargetSkills.cs': '9205661584cfab906ef705b05fd4f78824bc4c264b5fdd0964f42da86b466ff5', 'src/server/Shared/Impact.Client.Protocol/Codecs/BuffPackets.cs': '779bba4ae682a80aafcfef45fb6d546c7691122c012e9ba8fea67d5dba0c41d8', 'src/server/Shared/Impact.Gameplay.Core/Domain/BuffDisplayLifecycle.cs': 'a6a70c67b7edff7b76d0f99fcef2527c7fe30450760d4ba1893f750179d5d436', 'src/server/Shared/Impact.Gameplay.Core/Domain/CandidateCombatEffectRuntime.Activity.cs': '5e5fd56dae8ea716cda439b9dffdd6cffcab8b468a4d4a2caf0c1d0939aa6a5d', 'src/server/Shared/Impact.Gameplay.Core/Domain/PlayerExtendedCombatMacros.cs': '5ad63fb942ac4600d8bf6c3816d68ac9936d080bc189d2b9271de82fc895b635', 'src/server/Shared/Impact.Gameplay.Core/Domain/SharedSceneCombatBuffs.cs': 'bb9756aed08bd8a6fc6fa66f154701b37969b0b2fdbd107409ebe559ea0c67fd', 'src/server/Shared/Impact.Gameplay.Core/Domain/SharedSceneNonAttackEffects.cs': '45d70df01da7bf3bc57280ec891fdc9bc256955029d6112b87ea5392392882ad', 'src/server/Shared/Impact.Gameplay.Core/Domain/SharedSceneNonAttackTrace.cs': 'c467545828db7229da0aa848e1713f23a64b4051c5d9ecfb6ea185a7da244567', 'src/server/Shared/Impact.Gameplay.Core/Domain/SharedScenePlayerHolySword.cs': 'cb2d179cf0647161e73e6cb4c8d9ef20a1b6dd0f325805e119a1b29a5bc0a24c', 'src/server/Shared/Impact.Gameplay.Core/Domain/SharedScenePlayerTargetSkill.cs': '723bba35a7c310217fc6fd9cf31800c307c4c488672c6437d4b385053f4702e1', 'src/server/Shared/Impact.Gameplay.Core/Domain/SharedSceneWorldEffects.cs': '33eeb1faf4ab7324cadf6f37f27f5fca490898c19a26bc9af924ca9f67f35da1', 'src/server/Shared/Impact.Gameplay.Core/Persistence/ClientData/ClientEffectProfessionHandlers.cs': 'fc44550c0e96de6892d18a4bf0dd0076d4a10b1a98fa4b70a1749fbf479eaf9a', 'src/server/Shared/Impact.Gameplay.Core/Persistence/ClientData/ClientSpellVariableCatalog.cs': 'fc3e07e61f11034b85375e4a4e8b69c9cbd2f377a06249701e7d7f99781edd4e', 'src/server/Shared/Impact.Gameplay.Core/Protocol/PlayerDeathPackets.cs': '69aaf67e0e56d1e12a2e1e1976b3e2549236742ae767e3c886bd9698213bda78', 'src/server/Shared/Impact.Gameplay.Core/Scenes/Presentation/ZoneSceneRuntime.cs': '6be70313f511ca4db1a32e7e006e890368dc50555be8e527c31c2743a275f03b'}
SUPPORTED_RESOURCE_BINARIES = {
    ('615a51a7e3693fe21c9ce69c77e4a8c382e33d46392025e0b1bbddf09296838b',
     '9a0a6b2861dd132fe7cac38cebb18d0ae7327e28d1c13d3170987d608ab4eeb2'):
        'public-holy-resource-clock-and-commit-profile-v1',
    # Same complete product source set except the separately reviewed finite
    # fixed-emitter admission and orbit diagnostics. Resource consumers and
    # scene clock are byte-identical; retain the exact whole-package gate.
    ('ebf08ce3bfcd5a6359de8f0a13cada9d9131918259c19b5916f48734ea055516',
     '65a039e9773187643b390145584590936d09012a49d627fae9ac053abc1eaa67'):
        'public-holy-resource-clock-and-commit-profile-v2',
}


def scene_ticks(value):
    match = re.fullmatch(r'(?:(\d+)\.)?(\d{2}):(\d{2}):(\d{2})(?:\.(\d{1,7}))?', value or '')
    require(match is not None, 'exact nonnegative scene TimeSpan required')
    days,hours,minutes,seconds,fraction = match.groups()
    require(int(hours)<24 and int(minutes)<60 and int(seconds)<60, 'invalid scene TimeSpan')
    return (((int(days or 0)*24+int(hours))*60+int(minutes))*60+int(seconds))*10000000 + int((fraction or '').ljust(7,'0'))


def source_consumer_contract(root, catalog):
    evidence = catalog['Data'].get('ResourceEvidence', {})
    require(evidence.get('SchemaVersion') == 1
            and evidence.get('Kind') == 'current-source-bound-holy-resource-evidence'
            and not evidence.get('Diagnostics'), 'complete new resource source Catalog required')
    pair=(catalog['Execution']['FrozenCore']['Sha256'],catalog['Execution']['FrozenMap']['Sha256'])
    require(pair in SUPPORTED_RESOURCE_BINARIES, 'unsupported whole Core/Map resource binary profile')
    rows = catalog['Execution'].get('SourceConsumerBindings', [])
    require(len(rows) == len(SUPPORTED_RESOURCE_CONSUMERS)
            and {v['OriginalSource']:v['Sha256'] for v in rows} == SUPPORTED_RESOURCE_CONSUMERS,
            'unsupported/unbound public resource consumer capability')
    manifest = read(bound(root,catalog['Execution']['ProductSourceManifest']))
    actual = {v['Path']:v['Hash'].lower() for v in manifest}
    for row in rows:
        require(actual.get(row['OriginalSource']) == row['Sha256'], 'resource consumer is not executed product source')
        frozen = bound(root,row['FrozenSource'])
        require(row['FrozenSource']['Sha256']==row['Sha256'] and frozen.is_relative_to(root/'work/tmp')
                and frozen.parent.name==row['Sha256'] and frozen.name==Path(row['OriginalSource']).name
                and row['ProductSourceManifest']==catalog['Execution']['ProductSourceManifest'], 'immutable consumer source outside contract')
    return evidence


def resource_accounting(root, source, original, catalog, actor, main, actions, after, earliest_full_at, frequency):
    evidence = source_consumer_contract(root,catalog)
    require(after and 0 < after[0][1] < 1000, 'first nonzero net resource decrease required')
    first, value = after[0]
    require(earliest_full_at <= first['At'] <= actions[0][0]['At'] + frequency/4,
            'first net resource is before full preparation or later than the unchanged250ms action boundary')
    # A separate full cast/death/reset could make the same small value. All
    # original local actions are preserved, and only this cast may execute.
    active = [f for f in original['Frames'] if main['At'] <= f['At'] <= original['ReleaseObservation']['EndedAt']]
    require(not any(f['Opcode'] == 22629 and u32(bytes.fromhex(f['Hex']),2)==actor for f in active), 'owner death can reset resource')
    whole=read(bound(root,catalog['Bindings']['Whole']))
    require(not any(f['Id']==22629 and f['Character']==actor and u32(bytes.fromhex(f['Hex']),2)==actor for f in whole),
            'whole raw contains an owner death counterexample; source-bound accounting requires a death-free retained run')
    all_actions = [f for f in original['Frames'] if main['At'] <= f['At'] <= original['ReleaseObservation']['EndedAt'] and action(bytes.fromhex(f['Hex']))]
    require(all_actions == [v[0] for v in actions] and len(actions)==1,
            'resource accounting needs one unique original full cast/action')
    require(len(catalog['Execution'].get('MapAppendBindings',[])) == len(WRAPPER['Appends']), 'complete Map appends not source-bound')
    trace=[]; lines=[]
    for pair,entry in zip(catalog['Execution']['MapAppendBindings'],WRAPPER['Appends']):
        path=bound(root,pair['Binding'])
        require(path.name==entry['File'] and path.parent==(root/catalog['Bindings']['Input']['Path']).parent
                and pair['Start']==entry['Start'] and pair['End']==entry['End']
                and pair['SourcePath']==entry['Path'] and path.stat().st_size==entry['End']-entry['Start']
                and digest(path)==entry['Sha256'].lower(), 'actual complete Map append boundaries differ')
        for number,line in enumerate(path.read_text(encoding='utf-8-sig').splitlines(),1):
            found=re.search(r'(nonattack event trace|deferred event end trace): (\{.*\})$',line)
            if found:
                payload=json.loads(found.group(2));trace.append((found.group(1),payload,path.relative_to(root).as_posix(),number))
            lines.append(line)
    programs={v['StateKey']:v for v in evidence['Programs']}
    require(len(programs)==len(evidence['Programs']), 'duplicate resource program namespace')
    # This bounded family catalogue covers all current raw3027 rows, including
    # unpublished short lifetimes. No unknown/negative controls may simulate a
    # second reset. Static positive candidates remain candidates, not executions.
    mutation_rows=evidence['ResourceMutationCatalog']
    require(mutation_rows and all(not v.get('Diagnostics') for v in mutation_rows), 'incomplete global3027 family closure')
    for row in mutation_rows:
        for macro in row['Macros']:
            require(macro['Kind']==3027 and len(macro['Parameters'])>=1, 'unknown resource mutation family')
            p=[int(v or 0) for v in macro['Parameters']]
            require(p[0]>=0 and all(v==0 for v in p[1:]), 'unqualified/negative global3027 mutation')
    captures=[v for _,v,_,_ in trace if v.get('Status')=='captured' and v.get('Owner',{}).get('ActorId')==actor and v.get('Trigger')==10]
    require(captures and len({v['TraceId'] for v in captures})==len(captures)
            and len({v['At'] for v in captures})==1, 'one Started scene-clock capture group required')
    owner=captures[0]['Owner']; consumed_at=scene_ticks(captures[0]['At'])
    permanent=evidence['SavedProfileProjection']['Events']
    require(evidence['SavedProfileProjection']['Profile']==source['Profile'], 'another saved passive profile')
    for cap in captures:
        require(cap['Owner']==owner==cap['Caster'] and cap['InstanceId'] is None and cap['CapturedSource'] is None
                and any(v['EffectId']==cap['Effect'] and v['Trigger']==10 and v['Probability']==cap['Probability'] for v in permanent),
                'capture is not current same-owner saved-profile permanent event')
    require([v['Trace'] for v in evidence['ActualNonAttackCaptures']]==captures, 'source exporter/complete Map captures differ')
    charges=[]; candidates=[]; seen=set()
    ends=[(v,path,line) for typ,v,path,line in trace if typ=='deferred event end trace' and v.get('Owner')==owner]
    for cap in captures:
        eventkey=(-cap['Effect']) & 0xffffffff
        require(eventkey in programs and not programs[eventkey]['Gaps'], 'captured current event half unavailable')
        event=programs[eventkey]
        commits=[v for _,v,_,_ in trace if v.get('TraceId')==cap['TraceId'] and v.get('Status')=='committed']
        require(len(commits)==1, 'exact permanent event commit missing/duplicated')
        commit=commits[0]
        require(commit['Owner']==owner==commit['Caster'] and commit['Effect']==cap['Effect']
                and commit['ProposalAccepted'] is True and commit['MutationsCommitted'] is True
                and not commit['DeferredChildDiagnostics'], 'permanent source commit is not accepted/complete')
        for phase in commit.get('DeferredEndPhases') or []:
            projection=phase['Instance']
            require(phase['Owner']==owner and projection['Caster']==owner and projection['Effect']==cap['Effect']
                    and projection['Stack']==1 and projection['SourceKey']>0
                    and scene_ticks(projection['AppliedAt'])>=consumed_at, 'projection owner/source/time differs')
            require(any(t['Owner']==owner and t['Kind']=='Added' and (t['After'] or t['Before'])==projection
                        for t in commit['Mutations']), 'projection is not a newly committed actual instance')
            for command in phase['EndCommands']:
                child=programs.get(command['Child'])
                if not child or not child['HolyChargeCommands']:continue
                require(command['Command']=='CandidateEffectTargetChildCommand'
                        and any(c['Command']==command['Command'] and c['SourceSlot']==command['SourceSlot']
                            and c['Child']==command['Child'] and c['DurationTenths']==command['DurationTenths'] for c in event['End']),
                        'actual deferred child differs from canonical event End')
                require(not child['Gaps'] and not child['End'] and not child['PeriodicCommands'] and not child['SpellHits']
                        and child['Once'] and all(c['Command']=='CandidateEffectHolySwordChargeCommand' and c['Delta']>0 for c in child['Once'])
                        and len(child['Once'])==len(child['HolyChargeCommands']), 'positive Once-only child resource shape required')
                matches=[(v,path,line) for v,path,line in ends if v['Projection']==projection]
                require(len(matches)==1, 'exact projection End commit missing/ambiguous')
                ended,path,line=matches[0]
                require(ended['Schema']==1 and ended['Status']=='end-committed'
                        and ended['ProposalAccepted'] is True and ended['MutationsCommitted'] is True
                        and not ended['DeferredChildDiagnostics'] and not ended['ExecutedSpells']
                        and scene_ticks(ended['At'])>=scene_ticks(projection['ExpiresAt'])
                        and any(t['Kind']=='Expired' and t['Owner']==owner and t['Before']==projection and t['After'] is None for t in ended['Mutations']),
                        'projection End is not a real natural expired commit')
                adds=[t for t in ended['Mutations'] if t['Owner']==owner and t['Kind']=='Added'
                        and (t['After'] or t['Before'])['Effect']==command['Child']]
                require(len(adds)==1, 'one actual Added positive child required')
                instance=adds[0]['After'] or adds[0]['Before']
                require(instance['Caster']==owner and instance['Stack']==1 and instance['Level']==1
                        and instance['SourceKey']==projection['SourceKey']
                        and scene_ticks(instance['AppliedAt'])==scene_ticks(ended['At'])
                        and scene_ticks(instance['ExpiresAt'])-scene_ticks(instance['AppliedAt'])==command['DurationTenths']*1000000
                        and command['DurationTenths']>0, 'positive child exact owner/lifetime/source differs')
                token=(ended['ProposalTraceId'],instance['InstanceId'])
                require(token not in seen, 'duplicate positive application accounting');seen.add(token)
                delta=sum(c['Delta'] for c in child['Once'])
                native=[]
                for frame in original['Frames']:
                    r=bytes.fromhex(frame['Hex'])
                    if frame['Opcode']==17501 and len(r)==34 and u32(r,2)==actor and u32(r,6)==instance['Effect'] and u32(r,25)==instance['SourceKey']:
                        native.append(frame)
                require(len(native)==1 and first['At']<=native[0]['At']<=original['ReleaseObservation']['EndedAt'],
                        'one exact actual own finite child publication inside business window after first resource required')
                intervening=[f for f,n in after if first['At']<f['At']<=native[0]['At']]
                require(not intervening, 'resource changed before the positive child snapshot witness')
                r=bytes.fromhex(native[0]['Hex']);remaining=u32(r,10)
                require(0<remaining<0x7fffffff and u16(r,15)==instance['Stack'], 'finite positive child clock witness required')
                upper=scene_ticks(instance['ExpiresAt'])-(remaining-1)*1000000
                require(scene_ticks(instance['AppliedAt'])<upper<=consumed_at+5000000,
                        'child scene clock cannot exclude natural recovery before first resource snapshot')
                # Wire removal is a lifecycle identity check, not evidence that
                # every intermediate source state was individually published.
                removals=[f for f in original['Frames'] if f['Opcode']==28356 and len(bytes.fromhex(f['Hex']))==23
                    and u32(bytes.fromhex(f['Hex']),2)==actor and u32(bytes.fromhex(f['Hex']),6)==instance['Effect']
                    and u32(bytes.fromhex(f['Hex']),15)==instance['SourceKey']
                    and native[0]['At']<f['At']<=original['ReleaseObservation']['EndedAt']]
                require(len(removals)==1, 'exact own child removal missing/ambiguous')
                publication='source=Combat, message=17501, actor='+str(actor)+', effect='+str(instance['Effect'])+', nativeSource='+str(instance['SourceKey'])+', remainingTenths='+str(remaining)+', stack='+str(instance['Stack'])
                require(sum(publication in v for v in lines)==1, 'child clock wire lacks exact common Combat publication provenance')
                charges.append({'TraceId':cap['TraceId'],'Projection':projection,'CommitTraceId':ended['ProposalTraceId'],
                    'Child':instance,'Delta':delta,'NativeAdd':native[0],'NativeRemove':removals[0],
                    'SnapshotUpperExclusiveTicks':upper,'MapSource':path,'MapLine':line})
    require(charges and sum(v['Delta'] for v in charges)==value, 'first post resource differs from exact committed positive budget')
    base=evidence['HolySwordChargeStep']
    require(type(base) is int and 1<=base<=1000 and evidence['Parameter534']['ClientId']==534
            and base==math.floor(5*evidence['Parameter534']['NumericValue']+.5)
            and value<base, 'first net resource does not exclude the minimum nonnegative natural increment')
    # Both bounds are deliberate: source-clock witness excludes the scheduled
    # natural tick; monotonic signed-family accounting independently excludes
    # any other positive source (including large conditional initialization).
    return {'Kind':RESOURCE_EVIDENCE_VERSION,'NativeResetObserved':False,'NativeBefore':1000,'NativeFirstPost':value,
        'BinaryProfile':{'Name':SUPPORTED_RESOURCE_BINARIES[(catalog['Execution']['FrozenCore']['Sha256'],catalog['Execution']['FrozenMap']['Sha256'])],
            'Core':catalog['Execution']['FrozenCore'],'Map':catalog['Execution']['FrozenMap']},
        'ObservedNativeNetDecrease':1000-value,'SourceBoundConsumedAmount':1000,
        'ConsumedSceneTicks':consumed_at,'ConsumedSceneAnchor':captures[0]['At'],
        'ConsumeAnchorBasis':'executed public Consume→Started→QueueSkillCastEffects captured in unchanged Scene.Elapsed; not a native consumption log',
        'NaturalPeriodTicks':5000000,'MinimumNaturalTick':base,'ExactPositiveBudget':sum(v['Delta'] for v in charges),
        'ActualPositiveApplications':charges,'AllCurrent3027Nonnegative':True,
        'FirstSnapshotUpperExclusiveTicks':min(v['SnapshotUpperExclusiveTicks'] for v in charges),
        'SnapshotOrderBoundary':'first native resource snapshot <= later finite Combat-buff snapshot under serialized Refresh; same snapshot is not asserted',
        'NativeFirstPostFrame':first,'SavedProfileProjection':evidence['SavedProfileProjection'],
        'UnobservedPositiveSourceBoundary':'Potential positive source definitions are not counted as executions. With one consume and only nonnegative later mutations, the exact positive budget and first post value exclude additional effective positive mutations in this interval. No whole-window absence claim.',
        'Boundary':'Source-bound consumption accounting under the pinned local public resource policy; intermediate native0 was not observed, not fabricated. Later observed increments and complete official formulas are outside this release proof.'}


def audit_input(inventory, source, original, whole, catalog, actor):
    from review_dedicated_skill_release import native_rank
    from skill_release_tiers import native_qualification
    # ROOT is set by render/isolated worker, never inferred from frozen location.
    meta = original['SelectorPreparation']; data = catalog['Data']; normal, variant = data['Normal'], data['Variant']
    require(meta['SchemaVersion'] == 1 and meta['Mode'] in MODES and original.get('Error') is None,
            'error-free explicit preparation input required')
    early = meta['Mode'] == 'selector8-early-key-up'
    master, child = normal['Skill'], variant['Skill']; expected = master if early else child
    require(original['Plan']['Skill'] == master == meta['RequestedMaster'] and child == meta['Variant']
            and meta['ExpectedExecution'] == expected and original['Plan']['InputKind'] == meta['Mode'], 'requested/expected identities differ')
    raw, vraw = normal['RawFields'], variant['RawFields']
    definition = next(v for v in source['Skills'] if v['SkillId'] == master)
    require(len(raw) == len(vraw) == 87 and definition['Source']['RawFields'] == raw and int(raw[31]) == 8,
            'actual master original/source layout differs')
    fields = {}
    for key, value in enumerate(raw[79:83]):
        if value:
            tokens = value.split(';')
            if tokens[-1] == '': tokens.pop()
            fields[key] = [int(v or 0) for v in tokens]
    require(fields == {1: [child]} and data['Variables']['Selector'] == 8
            and data['Variables']['Values'] == [{'Key': 1, 'Values': [child]}]
            and normal['Kind'] in (2, 18) and variant['Kind'] == normal['Kind']
            and normal['WeaponMask'] == variant['WeaponMask'] == source['Profile']['ClassMask']
            and normal['TargetMode'] == variant['TargetMode'] == original['Plan']['TargetMode']
            and normal['FormulaKey'] == variant['FormulaKey'] and master != child
            and normal['SpellSha256'] == variant['SpellSha256'] == data['Variables']['SourceSha256'], 'complete current selector8 lineage differs')
    inputs = original['Inputs']; mains = [v for v in inputs if v['Phase'].endswith('/actual-input')]
    keys = [v for v in inputs if v['Phase'].endswith('/actual-key-up')]
    require(len(inputs) == 2 and len(mains) == len(keys) == 1, 'exact master request and one key-up required')
    main, keyup = mains[0], keys[0]; packet = bytes.fromhex(main['Hex'])
    receipt = original['Receipt']
    require(receipt['RequestHex'] == main['Hex'] and receipt['RequestOpcode'] == u16(packet,0)
            and receipt['RequestSentTimestamp'] == main['At'] and receipt['RequestSentUtc'] == main['Utc']
            and receipt['RequestedSkillId'] == master and receipt['ExpectedExecutionSkillId'] == expected,
            'original request/receipt execution clocks or identities differ')
    require(len(packet) == 10 and u16(packet, 2) == master and u16(packet, 8) == 0
            and bytes.fromhex(keyup['Hex']) == struct.pack('<H', 44639), 'control0 master and exact2B key-up required')
    centered = normal['TargetMode'] <= 3
    require(u16(packet, 0) == (41097 if centered else 59811)
            and (u32(packet, 4) == 0 if centered else u32(packet, 4) != 0), 'source request geometry differs')
    context_actor = actor if centered else u32(packet, 4)
    rank, registration = native_rank([v for v in whole if v['Character'] == actor], master, main['Utc'])
    require(rank > 0 and rank == data['ActualParentNativeRank'] == meta['ActualParentNativeRank'], 'actual positive parent rank differs')
    parent_qualification = native_qualification(inventory, source, master, ROOT)
    require(original.get('DirectReleaseRequested') is not True, 'explicit direct input cannot prove early fallback')
    observation = original['ReleaseObservation']; context = observation['Context']; timing = context['Timing']
    require(observation['WindowComplete'] is True and observation['TimedOut'] is False and observation['DroppedFrames'] == 0
            and context['ActualRank'] == rank and context.get('ConcurrentMovement') is None
            and observation['RequestAt'] == main['At'] and context['RankSource'] == master
            and context['ExecutionTargetMode'] == (normal if early else variant)['TargetMode']
            and context['ExecutionIsSelfEffectCast'] == (normal if early else variant)['IsSelfEffectCast'],
            'complete expected execution observer required')
    frequency = meta['QpcFrequency']; require(type(frequency) is int and frequency > 0, 'actual QPC frequency required')
    prep_ms = data['SourcePreparationMilliseconds']
    require(0 < prep_ms <= 30000 and meta['MasterPreparationMilliseconds'] == prep_ms
            and timing['PreparationMilliseconds'] == prep_ms, 'current master preparation differs')
    require(timing['SourceObservationMilliseconds'] == max(timing['LastHitMilliseconds'], timing['EndMilliseconds'],
                timing['CastGateMilliseconds']) + prep_ms + 1500
            and timing['SourceObservationMilliseconds'] <= context['WindowBudgetMilliseconds'] == 60000,
            'source observation or real budget differs')
    frames = [v for v in original['Frames'] if main['At'] <= v['At'] <= observation['EndedAt']]
    require(not any(v['Opcode'] in (1978, 63186) for v in frames), 'native rejection/cancellation in full window')
    starts = [v for v in frames if v['Opcode'] == 40994 and u16(bytes.fromhex(v['Hex']), 2) in (master, child)]
    require(len(starts) == (2 if early else 1), 'unexpected family admission count')
    preparing = starts[0]
    require(bytes.fromhex(preparing['Hex']) == struct.pack('<HHIIBB', 40994, master, prep_ms//100, context_actor, 1, 1)
            and preparing == meta['RequestedMasterAdmission'] == observation['Accepted'], 'exact master preparing admission differs')
    full_at = preparing['At'] + prep_ms*frequency/1000
    earliest_full_at = main['At'] + prep_ms*frequency/1000
    require(keyup == meta['KeyUp'] and keyup['At'] > preparing['At'], 'real key-up ordering differs')
    if early:
        require(keyup['At'] < full_at and starts[1]['At'] >= keyup['At']
                and bytes.fromhex(starts[1]['Hex']) == struct.pack('<HHIIBB', 40994, master, 0, 0, 1, 0)
                and starts[1] == meta['MasterFallbackAdmission'], 'early exact post-keyup master fallback missing')
        release_anchor = starts[1]['At']
    else:
        require(keyup['At'] >= full_at and meta.get('MasterFallbackAdmission') is None, 'full key-up before source gate or fake fallback')
        # Receive time is later than dispatch. A valid automatic variant action
        # can precede the receive+prep conservative key-up boundary; do not
        # confuse that client clock with the Map scheduler's deadline.
        release_anchor = earliest_full_at
    actions = []
    results = []
    for frame in frames:
        rawframe = bytes.fromhex(frame['Hex']); parsed = action(rawframe)
        if parsed and parsed[1] in (master, child):
            require(parsed[1] == expected and frame['At'] >= release_anchor, 'wrong family execution or action before release gate')
            executed=normal if early else variant
            if frame['Opcode'] == 42606 and executed['AreaShapeMode'] == 1:
                require(u16(rawframe,6) == 1 and u32(rawframe,8) == 0 and parsed[2] == 0xFFFFFFFF,
                        'current directional source requires one target0 and the native default-action sentinel')
            else:
                if frame['Opcode'] == 42606:
                    targets=[u32(rawframe,8+4*i) for i in range(u16(rawframe,6))]
                    require(executed['AreaShapeMode'] == 9 and all(targets) and len(set(targets)) == len(targets),
                            'source does not qualify the complete current chain-target action')
                require(parsed[2] == executed['AnimationSelector'], 'actual expected animation differs')
            actions.append((frame, parsed))
        if frame['Opcode'] == 8941 and len(rawframe) == 26 and u32(rawframe, 8) == actor and u16(rawframe, 2) in (master, child):
            require(u16(rawframe, 2) == expected, 'opposite family result present')
            value, flags = struct.unpack_from('<iI', rawframe, 12)
            require(value >= 0 and (value == 0 if flags & 8 else True), 'native Miss has nonzero damage')
            results.append({'Skill': expected, 'Source': actor, 'Target': u32(rawframe, 4), 'Value': value,
                            'Flags': flags, 'Ms': (frame['At']-main['At'])*1000/frequency})
    require(actions and len({v[1][0] for v in actions}) == 1, 'one actual expected action/cast required')
    require(observation['AllActions'] == [v[0] for v in actions] and observation['Action'] == actions[0][0],
            'original observer action stream differs from full raw expected family')
    selected_timing = data['NormalTiming' if early else 'VariantTiming']
    expected_timing = {**selected_timing['Derived'], 'PreparationMilliseconds': prep_ms}
    require(all(timing[key] == value for key, value in expected_timing.items()), 'complete expected execution timing differs')
    motion = selected_timing['Motion']; ends = [v for v in motion['Keys'] if v['Name'] == 'end']
    require(motion['DeclaredKeyCount'] == len(motion['Keys']) and len(ends) == 1
            and all(math.isfinite(v['TimeSeconds']) and v['TimeSeconds'] >= 0 for v in motion['Keys'])
            and timing['EndMilliseconds'] == math.ceil(struct.unpack('<f', struct.pack('<f', ends[0]['TimeSeconds']))[0]*1000), 'complete source Motion End differs')
    required = max(main['At'] + WRAPPER['ObserveMilliseconds']*frequency/1000,
        preparing['At']+(prep_ms+timing['CastGateMilliseconds']+1500)*frequency/1000,
        max(v[0]['At'] for v in actions)+(max(timing['LastHitMilliseconds'], timing['EndMilliseconds'])+1500)*frequency/1000)
    require(observation['RequiredEndAt'] == required and observation['EndedAt'] >= required
            and receipt['ObservationEndTimestamp'] >= observation['EndedAt']
            and receipt['ObservationMilliseconds'] == int((receipt['ObservationEndTimestamp']-main['At'])*1000/frequency)
            and receipt['ObservationInterrupted'] is False, 'full End/tail incomplete or receipt window differs')
    resource = []
    for frame in original['Frames']:
        rawframe = bytes.fromhex(frame['Hex'])
        if frame['Opcode'] == 8034:
            require(len(rawframe) == 10, 'malformed native class-resource frame')
            if u32(rawframe, 2) == data['ResourceClassMask']:
                value = u32(rawframe, 6); require(value <= 1000, 'native resource outside0..1000')
                resource.append((frame, value))
    before = [v for v in resource if v[0]['At'] < main['At']]
    require(before and before[-1][1] == data['ResourceFullValue'] == meta['ResourceFullValue'] == 1000
            and meta['ResourceBefore']['At'] == before[-1][0]['At'] and meta['ResourceBefore']['Hex'] == before[-1][0]['Hex'], 'latest actual own full prerequisite absent')
    after = [v for v in resource if main['At'] <= v[0]['At'] <= observation['EndedAt']]
    # The harness reads Current after the release observer has returned, then
    # snapshots Frames and the receipt clock. That metadata is the complete
    # captured tail; it is not the business window's last resource observation.
    require(all(frame['At']<=receipt['ObservationEndTimestamp'] for frame in original['Frames']),
            'original captured frame exceeds its receipt capture clock')
    latest,last_value=resource[-1]
    require(meta['ResourceClassMask'] == data['ResourceClassMask']
            and meta['ResourceAfter']=={'Opcode':8034,'At':latest['At'],'Slots':[],
                'FirstValue':last_value,'SecondValue':0,'TimerSeconds':None,'Hex':latest['Hex']},
            'resource observer summary differs from complete bound native tail')
    window_last,window_value=(after or before)[-1]
    metadata_tail={'Policy':'complete-capture-summary-separated-from-business-window-v1',
        'SummaryFrame':latest,'SummaryValue':last_value,'SummaryOutsideBusinessWindow':latest['At']>observation['EndedAt'],
        'BusinessWindowLastFrame':window_last,'BusinessWindowLastValue':window_value,
        'BusinessWindowEndAt':observation['EndedAt'],'ReceiptCaptureEndAt':receipt['ObservationEndTimestamp'],
        'ExtraTailResourceFrames':[frame for frame,_ in resource if observation['EndedAt']<frame['At']],
        'Boundary':'Exact raw decoded metadata only; extra captured tail cannot prove consumption, reset, expected action, End or an in-window early condition.'}
    resource_proof={'Kind':'early-no-consumption-observed-v1','NativeResetObserved':False}
    if early:
        require(all(v == 1000 for _, v in after), 'early resource reset/change remains unqualified')
    else:
        zeros = [f for f, value in after if value == 0 and f['At'] >= earliest_full_at]
        if zeros and zeros[0]['At'] <= actions[0][0]['At'] + frequency/4:
            resource_proof={'Kind':'native-zero-observed-v1','NativeResetObserved':True,'NativeResetFrame':zeros[0]}
        else:
            resource_proof=resource_accounting(ROOT,source,original,catalog,actor,main,actions,after,earliest_full_at,frequency)
    # Competing explicit resource mutations are not silently attributed to the
    # selected release. All raw macro slots, including event slots, are read.
    require(all(not graph['Gaps'] for graph in data['Effects']), 'observed/root source graph has unresolved commands')
    for graph in data['Effects']:
        decoded = []
        for macro in graph['Macros']:
            if macro['Kind'] != 3027: continue
            parameters = [int(v or 0) for v in macro['Parameters']]
            require(parameters and all(v == 0 for v in parameters[1:]), 'unqualified3027 controls')
            decoded.append({'SourceSlot':macro['SourceSlot'],'Delta':parameters[0]})
        require(decoded == graph['HolyChargeCommands'] and all(v['Delta'] >= 0 for v in decoded),
                'competing resource subtraction can imitate reset; retain consumption attribution unproven')
    bijection = whole_local_bijection(original, whole, actor, main, before[-1][0]['At'], observation['EndedAt'], frequency)
    receipt = original['Receipt']
    require(receipt['Skill'] == expected and not receipt['Rejected'] and receipt['Failures'] == receipt['Cancellations'] == 0,
            'unaltered expected parser receipt rejected/cancelled')
    require(receipt['Accepted'] is early, 'full variant must not invent an independent accepted Start')
    actual_results = [v for v in receipt['ResultFrames'] if v['Skill'] in (master, child)]
    require(len(actual_results) == len(results), 'raw/receipt family result count differs')
    for saved, actual in zip(actual_results, results):
        require(all(saved[k] == actual[k] for k in ('Skill','Source','Target','Value','Flags'))
                and abs(saved['Ms']-actual['Ms']) <= .001, 'raw/receipt family result differs')
    if not (normal if early else variant)['IsSelfEffectCast']:
        geometry = original['HostileGeometryBeforeInput']
        hostiles = {v['Actor'] for v in geometry['Targets'] if v['Actor'] != actor and v['Hp'] > 0}
        require(hostiles and (centered or context_actor in hostiles), 'actual living hostile geometry required')
        require(results and all(v['Target'] in hostiles for v in results), 'exact hostile released result/Miss missing')
    return {'Mode': meta['Mode'], 'RequestedMaster': master, 'ExpectedExecution': expected, 'Variant': child,
        'ParentRegistrationQualification': parent_qualification, 'NativeParentRegistration': registration,
        'Request': main, 'Preparation': preparing, 'Fallback': starts[1] if early else None, 'KeyUp': keyup,
        'ReceiverConservativeFullGateAt': full_at, 'RequestEarliestFullGateAt': earliest_full_at,
        'ReleaseCause': ('actual-key-up-then-master-fallback' if early else
                         'automatic-full-preparation-before-later-key-up' if actions[0][0]['At'] < keyup['At'] else
                         'qualified-full-preparation; automatic-versus-key-up-scheduler-order-not-distinguished'),
        'ObservedActionBeforeKeyUp': actions[0][0]['At'] < keyup['At'],
        'ClockBoundary': 'Action is bounded by request+source preparation; full key-up by preparing-receive+source preparation. These receiver bounds do not claim the exact Map scheduler clock.',
        'ExpectedActions': [v[0] for v in actions], 'Cast': actions[0][1][0],
        'Results': results, 'PositiveCount': sum(v['Value'] > 0 and not v['Flags'] & (8|512) for v in results),
        'PositiveSum': sum(v['Value'] for v in results if v['Value'] > 0 and not v['Flags'] & (8|512)),
        'MissCount': sum(bool(v['Flags'] & 8) for v in results), 'ActualResourceBefore': before[-1][0],
        'ObservedResourceAfter': [f for f,_ in after], 'WholeLocalFrameBijection': bijection,
        'Timing': expected_timing, 'CalculatedRequiredEndAt': required, 'ActualEndAt': observation['EndedAt'],
        'ResourceEvidence':resource_proof,'ResourceMetadataTail':metadata_tail,
        'ResourceBoundary': 'Native full/reset evidence or separately versioned source-bound consumption accounting. The latter does not fabricate an intermediate native0 or official formula; both modes retain the exact native frames.'}


ROOT = next(p for p in Path(__file__).resolve().parents if (p/'README.md').is_file() and (p/'src/server').is_dir())
WRAPPER = {}


def render(root, catalog_path, inventory_path, output, tools=None):
    global ROOT, WRAPPER
    ROOT = root
    inventory = read(inventory_path); catalog = read(catalog_path)
    docs, base, actor = inspect_catalog(root, catalog, inventory); WRAPPER = docs['Wrapper']
    audit = audit_input(inventory, docs['Sources'], docs['Input'], docs['Whole'], catalog, actor)
    release, admission = docs['Release'], docs['Admission']
    require(release['Confirmed'] is True and release['Retained'] is True
            and not release['Owner']['OwnerPresent'] and release['Owner']['LeaseUntilUtcMs'] == 0
            and release['Owner']['OwnerEpoch'] == admission['After']['OwnerEpoch'] == admission['Before']['OwnerEpoch']+1,
            'exact admitted retained Confirmed release required')
    evidence = [v['Path'] for v in catalog['Bindings'].values()]
    evidence += [v['Path'] for v in catalog['Execution'].values() if isinstance(v,dict) and set(v)=={'Path','Sha256'}]
    for entry in WRAPPER['Appends']:
        path = base/entry['File']; require(path.stat().st_size == entry['End']-entry['Start']
            and digest(path) == entry['Sha256'].lower(), 'complete Map append changed')
        text = path.read_text(encoding='utf-8-sig')
        require(not re.search(r'(?:refused:| fault:|Unhandled exception|Exception:|\bunqualified\b)', text, re.I), 'actual Map append contains a rejection/fault')
        evidence.append(path.relative_to(root).as_posix())
    tools = tools or freeze(root); checked_tools(root,tools)
    helper = next(v for v in tools['Sources'] if v['OriginalSource'].endswith('.ps1'))
    require(catalog['HelperSha256'] == helper['Sha256'], 'Catalog was not exported by the frozen helper')
    evidence += [v['FrozenSource'] for v in tools['Sources']] + [binding(root,catalog_path)['Path'], binding(root,inventory_path)['Path']]
    evidence += [v['FrozenSource']['Path'] for v in catalog['Execution'].get('SourceConsumerBindings',[])]
    evidence = list(dict.fromkeys(evidence)); originals = {v:digest(root/v) for v in evidence}
    relative = output.relative_to(root).as_posix()
    records = []
    if audit['Mode'] == 'selector8-full-key-up':
        records = [{'ClassMask':docs['Sources']['Profile']['ClassMask'], 'Branch':WRAPPER['Branch'],
            'SkillId':audit['Variant'], 'Status':'已通过', 'Counted':True, 'Batch':'skill-release-'+WRAPPER['Run'].removeprefix('skill-release-'),
            'VerifiedAt':stamp(audit['Request']['Utc']).date().isoformat(), 'InputKind':'selector8-resource-variant',
            'ReviewKind':KIND, 'ParentRegistrationQualification':audit['ParentRegistrationQualification'],
            'SelectorEntitlement':{'SourceKind':SOURCE_KIND,'ParentSkillId':audit['RequestedMaster'],
                'VariantSkillId':audit['Variant'],'ActualParentNativeRank':catalog['Data']['ActualParentNativeRank'],
                'FormulaKey':catalog['Data']['Normal']['FormulaKey']},
            'Facts':{**{k:True for k in FACTS},'PositiveNativeRegistration':False},
            'ResourceEvidenceKind':audit['ResourceEvidence']['Kind'],
            'EffectStatus':(('实际满资源准备后自动变体及reset0，松键晚于动作；' if audit['ObservedActionBeforeKeyUp'] else
                '实际满资源准备和变体/reset0；动作晚于松键，精确调度因果未区分；') if audit['ResourceEvidence']['NativeResetObserved'] else
                '实际满资源准备变体；源绑定消费后正增量闭合，首次原生资源'+str(audit['ResourceEvidence']['NativeFirstPost'])+'，中间0未观察；')
                +f"{audit['PositiveCount']}次正结果/{audit['PositiveSum']}；Miss{audit['MissCount']}；完整效果另验",
            'Issue':'通过独立资源变体来源；须先显式整类来源资格迁移，不伪装变体正登记或重复主技能通过。',
            'Evidence':evidence+[relative]}]
    audit['Release'] = release
    return {'SchemaVersion':1, 'ReviewKind':KIND, 'Status':'proven' if records else 'condition-proven',
        'Audit':audit, 'Records':records, 'SupplementalConditionAudit':not records,
        'SourceMigrationRequired':bool(records), 'OriginalHashes':originals,
        'SelectorPreparationContract':{'SchemaVersion':1,'Kind':KIND,'Catalog':binding(root,catalog_path),
            'Inventory':binding(root,inventory_path),'ReviewTools':tools},
        'Boundary':'Independent actual preparation/expected execution release; early is a condition only. Full variant record is not intake-ready until the explicit complete-family source policy is configured. No native/business/ledger/workbook action.'}


def worker(root, review_path, expected):
    root, review_path = Path(root).resolve(), Path(review_path).resolve()
    require(digest(review_path) == expected, 'formal changed')
    review = read(review_path); contract = review['SelectorPreparationContract']; folder = checked_tools(root,contract['ReviewTools'])
    sys.path.insert(0,str(folder))
    cpath = bound(root,contract['Catalog']); catalog = read(cpath)
    tmp = root/'work/tmp/selector-preparation-catalog-replays'; tmp.mkdir(exist_ok=True)
    out = tmp/(uuid.uuid4().hex+'.json')
    command = ['pwsh','-NoLogo','-NoProfile','-ExecutionPolicy','Bypass','-File',str(folder/'export_selector_preparation_acceptance_catalog.ps1'),
        '-WorkspaceRoot',str(root),'-FleetEvidence',str(bound(root,catalog['Execution']['FleetEvidence'])),
        '-Inventory',str(bound(root,contract['Inventory'])),'-RunDirectory',str(bound(root,catalog['Bindings']['Input']).parent),
        '-NativeInput',str(bound(root,catalog['Bindings']['Input'])),'-Output',str(out)]
    result = subprocess.run(command,cwd=root,capture_output=True,text=True,encoding='utf-8',timeout=120)
    require(result.returncode == 0, 'frozen canonical export failed: '+result.stderr[-1500:])
    require(read(out) == catalog, 'source Catalog differs from frozen same-Core canonical re-read')
    actual = render(root,cpath,bound(root,contract['Inventory']),review_path,tools=contract['ReviewTools'])
    require(actual == review, 'formal differs from independent complete raw replay')
    require(digest(review_path) == expected, 'formal changed during replay')
    write_new(out.with_suffix('.proof.json'),{'Kind':'canonical-selector-preparation-frozen-replay','OriginalCatalog':binding(root,cpath),'ReplayedCatalog':binding(root,out),'Equal':True})
    print(json.dumps({'Kind':KIND,'RawReplay':True,'ExpectedExecution':review['Audit']['ExpectedExecution']}))


def validate_record(row,known,saved,root):
    from skill_release_selector_preparation_versions import ACCEPTED_TOOLSETS
    root = Path(root).resolve()
    path = bound(root,row['Review']) if saved else Path(known.pending_review[0]).resolve()
    review = read(path); contract = review['SelectorPreparationContract']
    require(path.is_relative_to(root/'work/tmp') and review.get('ReviewKind') == KIND
            and contract.get('SchemaVersion') == 1 and contract.get('Kind') == KIND
            and review.get('Status') == 'proven' and review['Records'] == [{k:v for k,v in row.items() if k not in ('Review','EvidenceHashes')}], 'exact full formal row required')
    require(row.get('ReviewKind') == KIND and row.get('InputKind') == 'selector8-resource-variant'
            and row['Facts'].get('PositiveNativeRegistration') is False and all(row['Facts'].get(v) is True for v in FACTS), 'typed variant facts differ')
    require(contract['ReviewTools']['ToolsetSha256'] in ACCEPTED_TOOLSETS, 'unapproved selector preparation capability')
    require(read(bound(root,contract['Inventory'])) == known.inventory, 'formal immutable inventory differs')
    policy_binding = getattr(known,'selector_preparation_policy',None)
    require(policy_binding is not None, 'explicit complete-family source migration policy required before record')
    policy = read(bound(root,policy_binding))
    policy_implementation(root,policy).validate_policy(policy,root,known.inventory)
    qualification = row['ParentRegistrationQualification']; entitlement = row['SelectorEntitlement']
    require(any(c['OwnerClassMask'] == row['ClassMask'] and c['Branch'] == row['Branch']
        and c['VariantSkillId'] == row['SkillId'] and c['ParentSkillId'] == entitlement['ParentSkillId']
        and c['FromLevel'] <= qualification['ActualExpertLevel'] <= c['ToLevel'] for c in policy['Contexts']), 'actual parent interval has no declared selector variant source')
    for name,sha in review['OriginalHashes'].items():bound(root,{'Path':name,'Sha256':sha})
    require(set(row['Evidence']) == set(review['OriginalHashes'])|{path.relative_to(root).as_posix()}, 'formal evidence closure differs')
    folder = checked_tools(root,contract['ReviewTools'])
    result = subprocess.run([sys.executable,'-I','-B',str(folder/'skill_release_selector_preparation.py'),'worker',
        '--root',str(root),'--review',str(path),'--sha256',digest(path)],cwd=root,capture_output=True,text=True,encoding='utf-8',timeout=180)
    require(result.returncode == 0, 'isolated raw/source replay rejected: '+result.stderr[-1500:])
    require(json.loads(result.stdout) == {'Kind':KIND,'RawReplay':True,'ExpectedExecution':row['SkillId']}, 'worker result differs')


def validate_policy(policy,root,inventory):
    require(policy.get('SchemaVersion') == 1 and policy.get('Kind') == POLICY_KIND, 'unknown selector source policy')
    require(read(bound(root,policy['Inventory'])) == inventory, 'selector policy changed physical inventory')
    catalog = read(bound(root,policy['FamilyCatalog']))
    require(catalog['Kind'] == CATALOG_KIND and catalog['StaticOnly'] is True and catalog['ReadOnly'] is True, 'complete static family nominations required')
    require(policy['Contexts'] == catalog['Data']['Contexts'], 'family source contexts differ')
    require(not catalog['Data']['Diagnostics'], 'complete family nomination export has diagnostics')
    keys = {f"{p['ClassMask']}:{branch}:{s['SkillId']}" for p in inventory['Classes'] for branch in (0,1) for s in p['Skills']}
    require(all(c['Key'] in keys and c['NominationOnly'] is True and c['SourceKind'] == SOURCE_KIND for c in policy['Contexts']), 'source nominations invent keys or pass states')
    # Policy activation requires a separately canonical-replayed source proof;
    # the new source family is never trusted solely by JSON self-report.
    proof = read(bound(root,policy['CanonicalFamilyReplay']))
    require(proof.get('Equal') is True and proof.get('Kind') == 'canonical-selector-family-frozen-replay'
            and proof.get('OriginalCatalog') == policy['FamilyCatalog'], 'complete-family canonical replay proof required')
    tools = policy['ReviewTools']; checked_tools(root,tools)
    frozen = next(v for v in tools['Sources'] if v['OriginalSource'].endswith('.ps1'))
    require(catalog['HelperSha256'] == frozen['Sha256'], 'family exporter differs from frozen policy implementation')
    require(policy.get('PolicyVersion') == 'canonical-selector8-key1-v1'
            and policy['Implementation'] == next({'Path':v['FrozenSource'],'Sha256':v['Sha256']}
                for v in tools['Sources'] if v['OriginalSource'].endswith('skill_release_selector_preparation.py')),
            'policy interpretation is not bound to its immutable implementation')
    require(digest(Path(__file__)) == policy['Implementation']['Sha256'],
            'policy must execute its exact frozen interpretation')
    canonical_family_replay(root,bound(root,policy['FamilyCatalog']),tools,write_proof=False)


def policy_implementation(root,policy):
    """Load this declaration's immutable source interpreter, not mutable latest code."""
    source=bound(root,policy['Implementation'])
    folder=checked_tools(root,policy['ReviewTools'])
    require(source.parent == folder and source.name == 'skill_release_selector_preparation.py',
            'policy interpreter must belong to its complete frozen toolset')
    spec=importlib.util.spec_from_file_location('selector_policy_'+policy['Implementation']['Sha256'],source)
    module=importlib.util.module_from_spec(spec);spec.loader.exec_module(module)
    module.ROOT=root
    return module


def canonical_family_replay(root,catalog_path,tools,write_proof=True):
    folder = checked_tools(root,tools); catalog = read(catalog_path)
    require(catalog['StaticOnly'] is True and catalog['Kind'] == CATALOG_KIND, 'family source export required')
    destination = root/'work/tmp/selector-preparation-family-replays';destination.mkdir(exist_ok=True)
    output = destination/(uuid.uuid4().hex+'.json')
    command = ['pwsh','-NoLogo','-NoProfile','-ExecutionPolicy','Bypass','-File',
        str(folder/'export_selector_preparation_acceptance_catalog.ps1'),'-WorkspaceRoot',str(root),'-FamilyOnly',
        '-FleetEvidence',str(bound(root,catalog['Execution']['FleetEvidence'])),
        '-Inventory',str(bound(root,catalog['Bindings']['Inventory'])),
        '-ExpertContextSource',str(bound(root,catalog['Bindings']['ExpertContextSource'])),
        '-ExpertContextProof',str(bound(root,catalog['Bindings']['ExpertContextProof'])),'-Output',str(output)]
    result = subprocess.run(command,cwd=root,capture_output=True,text=True,encoding='utf-8',timeout=120)
    require(result.returncode == 0,'canonical family nomination re-export failed: '+result.stderr[-1500:])
    require(read(output) == catalog,'family nominations differ from frozen same-Core canonical re-read')
    proof = {'SchemaVersion':1,'Kind':'canonical-selector-family-frozen-replay','OriginalCatalog':binding(root,catalog_path),
             'ReplayedCatalog':binding(root,output),'FrozenExporter':binding(root,folder/'export_selector_preparation_acceptance_catalog.ps1'),'Equal':True}
    path = output.with_suffix('.proof.json')
    if write_proof:write_new(path,proof)
    return path,proof


def prepare_policy(root,catalog_path,inventory_path,baseline_path,output):
    inventory,catalog,baseline = read(inventory_path),read(catalog_path),read(baseline_path)
    require(read(bound(root,catalog['Bindings']['Inventory'])) == inventory,'family nomination physical inventory differs')
    require(not catalog['Data']['Diagnostics'],'unresolved family candidates must be resolved or explicitly kept outside activation')
    tools = freeze(root)
    proof_path,_ = canonical_family_replay(root,catalog_path,tools)
    by_key = {v['Key']:v for v in baseline['Skills']}
    contexts = catalog['Data']['Contexts']
    require(contexts and len(by_key) == len(baseline['Skills']),'unique existing context rows required')
    existing = sorted({v['Key'] for v in contexts})
    require(all(key in by_key and by_key[key]['Counted'] is False
                and by_key[key]['Status'] != '已通过' for key in existing),
            'initial selector source migration requires existing uncounted nonpassed variant keys')
    policy = {'SchemaVersion':1,'Kind':POLICY_KIND,'PolicyVersion':'canonical-selector8-key1-v1',
        'Inventory':binding(root,inventory_path),'FamilyCatalog':binding(root,catalog_path),
        'CanonicalFamilyReplay':binding(root,proof_path),'BaselineView':binding(root,baseline_path),
        'ReviewTools':tools,'Implementation':next({'Path':v['FrozenSource'],'Sha256':v['Sha256']}
            for v in tools['Sources'] if v['OriginalSource'].endswith('skill_release_selector_preparation.py')),
        'Contexts':contexts,'ExistingKeys':existing,'BeforeRows':[by_key[k] for k in existing],
        'Boundary':'All current complete selector8 master/variant families intersected with current legal branch intervals. Existing keys only; all new counted contexts start pending. No native skill acceptance and no change to physical inventory, old formal equality or historical records.'}
    write_new(output,policy)
    return policy


def apply_policy(view,ledger,path,inventory_path,root):
    """Candidate final overlay; old tail/Road interpretations are never edited."""
    policy = read(path);validate_policy(policy,root,read(inventory_path))
    configured = ledger.get('CurrentSelectorPreparationPolicy')
    require(configured == binding(root,path),'same explicitly configured selector source policy required')
    grouped = {}
    for context in policy['Contexts']:grouped.setdefault(context['Key'],[]).append(context)
    current = {f"{v['ClassMask']}:{v['Branch']}:{v['SkillId']}":v for v in ledger['Records']}
    changed=[];qualifications=[]
    for row in view['Skills']:
        if row['Key'] not in grouped:continue
        before=copy.deepcopy(row);record=current.get(row['Key'])
        row.update(Counted=True,InputKind='selector8满资源派生变体',Status='待验',EffectStatus='待验',
            Issue='完整selector8来源已提名；须实际主技能正登记、满资源准备、变体动作与完整End独审。',EvidenceBatch='',VerifiedAt='')
        if record is not None:
            require(record.get('ReviewKind') == KIND,'a selector key has an unrelated historical record; explicit review required')
            parent=record['ParentRegistrationQualification'];entitlement=record['SelectorEntitlement']
            require(any(c['ParentSkillId']==entitlement['ParentSkillId'] and c['FromLevel']<=parent['ActualExpertLevel']<=c['ToLevel']
                        for c in grouped[row['Key']]),'actual record has no current selector parent source interval')
            row.update(Status=record['Status'],EffectStatus=record['EffectStatus'],Issue=record.get('Issue',''),
                EvidenceBatch=record['Batch'],VerifiedAt=record['VerifiedAt'])
        detail={'Key':row['Key'],'SourceKind':SOURCE_KIND,'Contexts':grouped[row['Key']]}
        qualifications.append(detail)
        if row!=before:changed.append({'Key':row['Key'],'Before':before,'After':copy.deepcopy(row),'CurrentQualification':detail})
    require({r['Key'] for r in view['Skills']} >= set(grouped),'selector policy keys disappeared')
    # The last layer owns final changes for these keys, avoiding a stale tail
    # After=pending object alongside a legally restored current green row.
    previous=view.get('SourcePolicyChanges',[])
    old_before={v['Key']:v['Before'] for v in previous}
    for item in changed:
        if item['Key'] in old_before:item['Before']=old_before[item['Key']]
    view['SourcePolicyChanges']=[v for v in previous if v['Key'] not in grouped]+changed
    for summary in view['Summary']:
        rows=[v for v in view['Skills'] if v['ClassMask']==summary['ClassMask']]
        counted=[v for v in rows if v['Counted']]
        summary.update(InputContexts=len(counted),Passed=sum(v['Status']=='已通过' for v in counted),
            Failed=sum(v['Status']=='失败' for v in counted),Pending=sum(v['Status'] in ('待验','待复验') for v in counted),
            Special=sum(v['Status']=='专项验证' for v in rows),Unresolved=sum(v['Status']=='来源待核' for v in rows))
    view['SelectorPreparationSourcePolicy']=binding(root,path)
    view['SelectorPreparationQualifications']=qualifications
    return {'SchemaVersion':1,'Kind':'selector8-variant-source-overlay','Policy':binding(root,path),
        'Changes':changed,'Qualifications':qualifications,'CurrentSummary':copy.deepcopy(view['Summary'])}


def main():
    p = argparse.ArgumentParser(description=__doc__)
    sub = p.add_subparsers(dest='command',required=True)
    review = sub.add_parser('review');review.add_argument('--catalog',type=Path,required=True);review.add_argument('--inventory',type=Path,required=True);review.add_argument('--output',type=Path,required=True)
    replay = sub.add_parser('worker');replay.add_argument('--review',type=Path,required=True);replay.add_argument('--sha256',required=True)
    policy = sub.add_parser('prepare-policy');policy.add_argument('--catalog',type=Path,required=True);policy.add_argument('--inventory',type=Path,required=True);policy.add_argument('--baseline-view',type=Path,required=True);policy.add_argument('--output',type=Path,required=True)
    for child in (review,replay,policy):child.add_argument('--root',type=Path,default=ROOT)
    args = p.parse_args(); root = args.root.resolve()
    if args.command == 'worker':worker(root,args.review,args.sha256);return
    output = (root/args.output).resolve();require(output.is_relative_to(root/'work/tmp') and not output.exists(),'use new formal path')
    if args.command == 'prepare-policy':
        result=prepare_policy(root,(root/args.catalog).resolve(),(root/args.inventory).resolve(),(root/args.baseline_view).resolve(),output)
        print(json.dumps({'Policy':binding(root,output),'Contexts':len(result['Contexts']),'ExistingKeys':len(result['ExistingKeys']),'NominationOnly':True}));return
    result = render(root,(root/args.catalog).resolve(),(root/args.inventory).resolve(),output)
    write_new(output,result)
    print(json.dumps({'Review':binding(root,output),'Status':result['Status'],'Records':len(result['Records']),
        'ExpectedExecution':result['Audit']['ExpectedExecution'],'SourceMigrationRequired':result['SourceMigrationRequired']}))


if __name__ == '__main__':
    main()
