/** Authenticate saved ordinary automatic-preparation records; no gameplay replay. */
import { createHash } from 'node:crypto';
import { readFile } from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { isDeepStrictEqual as same } from 'node:util';

const KIND = 'typed-ordinary-auto-preparation-release';
const FACTS = ['LegalSource', 'PositiveNativeRegistration', 'Accepted',
  'ActionOrQualifiedActionlessEffect', 'FullObservation', 'NoUnexpectedFailureOrCancellation',
  'ActualConfirmedRelease', 'CurrentOrdinaryAutomaticPreparationFamilyQualified',
  'ActualPreparingPacketAndContext', 'PreparationAndExecutionSeparated',
  'NativeEffectivePreparationObserved', 'AutomaticReleaseCauseUnderPinnedImplementation',
  'NoSecondaryReleaseOrInterrupt', 'SameActualCastAndCompleteEnd', 'WholeLocalFrameBijection'];
const TOOLS = ['skill_release_ordinary_auto_preparation.py',
  'review_ordinary_auto_preparation_skill_release.py', 'skill_release_ordinary_auto_preparation_catalog.py',
  'export_ordinary_auto_preparation_acceptance_catalog.ps1', 'skill_release_book_queue_control.py',
  'skill_release_tiers.py', 'review_native_skill_release.py', 'review_dedicated_skill_release.py'];
const hash = value => createHash('sha256').update(value).digest('hex');
const keyOf = row => `${row.ClassMask}:${row.Branch}:${row.SkillId}`;
const sorted = rows => [...rows].sort();
const check = (value, reason) => { if (!value) throw new Error(`Automatic-preparation export proof: ${reason}`); };
const without = (value, names) => Object.fromEntries(Object.entries(value).filter(([key]) => !names.includes(key)));

function exactKeys(value, names, label) {
  check(value && typeof value === 'object' && !Array.isArray(value)
    && same(Object.keys(value).sort(), [...names].sort()), `${label} fields`);
}

function checkedBinding(value) {
  exactKeys(value, ['Path', 'Sha256'], 'physical binding');
  check(typeof value.Path === 'string' && !value.Path.includes('\\') && !value.Path.includes(':')
    && !value.Path.startsWith('/') && value.Path.split('/').every(part => part && part !== '.' && part !== '..')
    && typeof value.Sha256 === 'string' && /^[0-9a-f]{64}$/.test(value.Sha256), 'path/hash binding');
  return value;
}

function unique(rows, key, label) {
  check(Array.isArray(rows), `${label} array`);
  const result = new Map(rows.map(row => [key(row), row]));
  check(result.size === rows.length, `duplicate ${label}`);
  return result;
}

async function savedRecords(ledger, proof, read) {
  check(Number.isSafeInteger(proof.Ledger?.RecordCount) && proof.Ledger.RecordCount >= 0, 'proof record count');
  if (Array.isArray(ledger.Records)) {
    check((ledger.RecordCount === undefined || ledger.RecordCount === ledger.Records.length)
      && proof.Ledger.RecordCount === ledger.Records.length, 'inline record count');
    return ledger.Records;
  }
  check(ledger.SchemaVersion === 2 && Array.isArray(ledger.RecordFiles), 'saved ledger representation');
  const rows = [], names = new Set();
  for (const item of ledger.RecordFiles) {
    check(typeof item.Path === 'string' && /^combat-skill-release-acceptance\.records\/[^/]+\.json$/.test(item.Path), 'record shard path');
    const name = path.posix.join(path.posix.dirname(proof.Ledger.Path), item.Path);
    check(!names.has(name), 'duplicate record shard'); names.add(name);
    const file = await read({ Path: name, Sha256: item.Sha256 });
    check(Array.isArray(file.value?.Records) && file.value.Records.length === item.Count
      && file.bytes.length === item.Bytes, 'record shard count/bytes');
    rows.push(...file.value.Records);
  }
  check(rows.length === ledger.RecordCount && rows.length === proof.Ledger.RecordCount, 'saved record count');
  return rows;
}

async function frozenTools(tools, catalog, read) {
  const sources = unique(tools?.Sources, row => row.OriginalSource, 'frozen tool');
  check(same(sorted(sources.keys()), TOOLS.map(name => `scripts/dev/${name}`).sort()), 'complete frozen tool closure');
  const tag = hash([...sources.values()].sort((a, b) => a.OriginalSource < b.OriginalSource ? -1 : a.OriginalSource > b.OriginalSource ? 1 : 0)
    .map(row => `${row.OriginalSource}:${row.Sha256}`).join('\n'));
  check(tag === tools.ToolsetSha256, 'frozen toolset tag');
  for (const item of sources.values()) {
    check(item.FrozenSource === `work/tmp/ordinary-auto-preparation-review-tools/${tag}/${path.posix.basename(item.OriginalSource)}`,
      'frozen tool path');
    await read({ Path: item.FrozenSource, Sha256: item.Sha256 });
  }
  check(catalog.HelperSha256 === sources.get('scripts/dev/export_ordinary_auto_preparation_acceptance_catalog.ps1').Sha256,
    'actual Catalog exporter differs from frozen tool');
}

async function recordMetadata(row, viewRow, next, read) {
  check(row.Status === '已通过' && row.Counted === true && row.InputKind === 'ordinary-auto-preparation'
    && row.ReviewKind === KIND, 'counted typed passed record');
  const review = (await read(row.Review)).value;
  check(review.SchemaVersion === 1 && review.Kind === KIND && review.ReviewKind === KIND
    && review.Records?.length === 1 && same(without(row, ['Review', 'EvidenceHashes']), review.Records[0]),
    'saved/original independent review identity');
  check(same(Object.keys(row.Facts ?? {}).sort(), [...FACTS].sort())
    && FACTS.every(name => row.Facts[name] === true), 'exact independently reviewed facts');
  const contract = review.OrdinaryAutoPreparationContract;
  exactKeys(contract, ['Inventory', 'Catalog', 'Skill', 'LogDate', 'ReviewTools'], 'formal contract');
  check(same(contract.Inventory, { Path: next.InventorySource, Sha256: next.InventorySha256 })
    && contract.Skill === row.SkillId && contract.LogDate === row.VerifiedAt, 'review contract identity');
  const inventory = (await read(contract.Inventory)).value;
  const catalog = (await read(contract.Catalog)).value;
  check(catalog.SchemaVersion === 1 && catalog.Kind === 'current-ordinary-auto-preparation-release'
    && catalog.ReadOnly === true && catalog.StaticOnly === false
    && catalog.GameSha256 === next.GameSha256 && catalog.PackageIndexSha256 === next.PackageIndexSha256
    && catalog.CompleteGraphsQualified === true && same(catalog.GraphReasons, []), 'actual same-client current Catalog');
  await frozenTools(contract.ReviewTools, catalog, read);
  check(review.OriginalHashes && typeof review.OriginalHashes === 'object' && !Array.isArray(review.OriginalHashes), 'original evidence closure');
  check(Array.isArray(row.Evidence) && new Set(row.Evidence).size === row.Evidence.length
    && same(sorted(row.Evidence), sorted([...Object.keys(review.OriginalHashes), row.Review.Path]))
    && Array.isArray(row.EvidenceHashes) && same(row.EvidenceHashes.map(item => item.Path), row.Evidence), 'saved evidence closure/order');
  for (const item of row.EvidenceHashes) {
    check(item.Sha256 === (item.Path === row.Review.Path ? row.Review.Sha256 : review.OriginalHashes[item.Path]), 'evidence original hash');
    await read(item);
  }
  const original = async item => {
    checkedBinding(item);
    check(review.OriginalHashes[item.Path] === item.Sha256, 'binding absent from original closure');
    return read(item);
  };
  await original(contract.Inventory); await original(contract.Catalog);
  exactKeys(catalog.Bindings, ['Input', 'Wrapper', 'Setup', 'Sources', 'Whole', 'Admission', 'Release'], 'actual run bindings');
  const docs = {};
  for (const [name, item] of Object.entries(catalog.Bindings)) docs[name] = (await original(item)).value;
  for (const name of ['FrozenCore', 'FrozenMap', 'FleetEvidence']) await original(catalog.Execution[name]);
  check(catalog.CoreSha256 === catalog.Execution.FrozenCore.Sha256
    && catalog.CoreSha256 === catalog.Execution.ExecutedCoreBeforeSha256
    && catalog.CoreSha256 === catalog.Execution.ExecutedCoreAfterSha256
    && docs.Wrapper.Core?.toLowerCase() === catalog.CoreSha256, 'actual/frozen Core identity');
  const profile = docs.Sources.Profile, actor = docs.Setup.Members?.[0]?.Id;
  check(docs.Wrapper.ExitCode === 0 && docs.Setup.Persistent === true && docs.Setup.Retained === true
    && docs.Setup.Members?.length === 1 && Number.isSafeInteger(actor) && actor > 0
    && profile.ClassMask === row.ClassMask && profile.WeaponExpert.SelectedBranch === row.Branch
    && docs.Wrapper.Branch === row.Branch, 'actual retained profile/branch');
  for (const name of ['GameSha256', 'PackageIndexSha256']) {
    check(docs.Setup[name] === inventory[name] && inventory[name] === catalog[name], 'client/resource identity');
  }
  const input = docs.Input.NativeInput ?? docs.Input, plan = input.Plan, observation = input.ReleaseObservation;
  const audit = review.Audit, actual = audit?.ActualExecution, capability = row.OrdinaryAutoPreparation;
  check(audit.Character === actor && audit.Branch === row.Branch && actual.Skill === row.SkillId
    && actual.RankSource === row.SkillId && Number.isSafeInteger(actual.Rank) && actual.Rank > 0
    && plan.Skill === row.SkillId && plan.NativeRegisteredValue === actual.Rank
    && plan.InputKind === 'ordinary-preparation' && input.Error === null
    && input.Inputs?.length === 1 && same(input.Inputs[0], actual.Request)
    && input.PreparationKeyUpInput === null && input.ExplicitHoldRequested === false
    && input.DirectReleaseRequested === false && input.TemporaryExecutionQualification === null
    && input.SelectorPreparation === null && input.DirectReleaseQualification === null,
    'one actual positive ordinary input, no temporary/selector/key-up/direct mode');
  exactKeys(capability, ['SourceQualification', 'RawWarningBase', 'WarningBaseTenths',
    'CurrentPublicCandidateTenths', 'NativeEffectiveTenths', 'WarningAction', 'ExecutionAction', 'AutomaticCause', 'Boundary'], 'capability');
  check(same(capability.SourceQualification, audit.SourceQualification)
    && capability.SourceQualification.SourceKind === 'actual-selected-expert-interval'
    && capability.SourceQualification.SkillId === row.SkillId
    && capability.SourceQualification.ClassMask === row.ClassMask && capability.SourceQualification.Branch === row.Branch,
    'exact actual legal permanent source');
  const execution = catalog.Executions?.[0], preparing = execution?.OrdinaryPreparation;
  check(catalog.Executions?.length === 1 && execution.Label === 'Execution'
    && execution.Definition.Skill === row.SkillId && execution.PlayerDefinition.SkillId === row.SkillId
    && execution.Definition.RawFields?.length === 87
    && same(execution.PlayerDefinition.Source.RawFields, execution.Definition.RawFields)
    && execution.Definition.RawFields[36] === capability.RawWarningBase
    && preparing.RawWarningBase === capability.RawWarningBase
    && preparing.WarningBaseTenths === capability.WarningBaseTenths
    && preparing.PublicCandidateTenths === capability.CurrentPublicCandidateTenths
    && preparing.ActualNativeTenths === capability.NativeEffectiveTenths
    && actual.NativeEffectivePreparationTenths === capability.NativeEffectiveTenths
    && capability.NativeEffectiveTenths === capability.CurrentPublicCandidateTenths
    && capability.WarningAction === preparing.WarningAction
    && capability.ExecutionAction === actual.Timing.Action, 'separate raw/candidate/native preparation and execution source');
  const raw = Buffer.from(actual.Accepted.Hex, 'hex');
  check(actual.Accepted.Opcode === 40994 && raw.length === 14 && raw.readUInt16LE(0) === 40994
    && raw.readUInt16LE(2) === row.SkillId && raw.readUInt32LE(4) === capability.NativeEffectiveTenths
    && raw.readUInt32LE(8) === actual.Geometry.PreparationContextActor && raw.readUInt32LE(8) > 0
    && raw[12] === 1 && raw[13] === 1 && same(observation.Accepted, actual.Accepted), 'actual preparing publication');
  check(Number.isSafeInteger(review.QpcFrequency) && review.QpcFrequency > 0
    && Number.isSafeInteger(capability.NativeEffectiveTenths) && capability.NativeEffectiveTenths > 0
    && capability.NativeEffectiveTenths <= 32767
    && actual.FullPreparationGateAt === actual.Accepted.At + Math.ceil(capability.NativeEffectiveTenths * review.QpcFrequency / 10)
    && actual.ExecutionAction.At >= actual.FullPreparationGateAt
    && same(observation.AllActions, [actual.ExecutionAction]) && same(observation.Action, actual.ExecutionAction)
    && observation.WindowComplete === true && observation.TimedOut === false && observation.DroppedFrames === 0
    && observation.RequiredEndAt === actual.RequiredEndAt && observation.EndedAt === actual.EndedAt
    && actual.EndedAt >= actual.RequiredEndAt && actual.WholeLocalFrameBijection.Count > 0,
    'full native preparation, unique later action and complete End metadata');
  const actionGeometry = actual.ActionGeometry;
  check(actionGeometry.ExpectedContextActor === actual.Geometry.PreparationContextActor
    && actionGeometry.ReservedAndSkipCooldownFlagsZero === true
    && Array.isArray(actionGeometry.TargetActors), 'exact automatic action geometry metadata');
  if (actionGeometry.PacketKind === 'S42606-directional') {
    check(execution.Definition.AreaShapeMode === 1 && same(actionGeometry.TargetActors, [0])
      && actionGeometry.Policy === 'current-area1-single-directional-endpoint-no-target-actor', 'directional endpoint metadata');
  } else {
    check(['S16863-scalar', 'S42606-chain'].includes(actionGeometry.PacketKind)
      && actionGeometry.TargetActors.every(value => Number.isSafeInteger(value) && value > 0)
      && new Set(actionGeometry.TargetActors).size === actionGeometry.TargetActors.length
      && actionGeometry.TargetActors.includes(actionGeometry.ExpectedContextActor), 'actual action target array/context metadata');
    if (actionGeometry.PacketKind === 'S16863-scalar') {
      check(same(actionGeometry.TargetActors, [actionGeometry.ExpectedContextActor])
        && actionGeometry.Policy === 'exact-current-preparing-context-target', 'scalar exact target metadata');
    }
  }
  const cause = capability.AutomaticCause;
  check(same(cause, audit.SourceDerivedAutomaticCause) && cause.SchemaVersion === 1
    && cause.Kind === 'pinned-current-ordinary-automatic-preparation-source'
    && cause.CoreSha256 === catalog.CoreSha256 && cause.Inference === true && cause.ObservedDedicatedReasonLog === false
    && cause.Cause === 'unique-current-ordinary-elapsed-timer-without-secondary-release'
    && cause.DurationPolicy === 'current-public-raw-warning-base-candidate-no-buff-or-speed-scaling-in-this-path',
    'explicit inferred automatic cause under actual frozen implementation');
  await original(cause.Product); await original(cause.SourceManifest);
  exactKeys(cause.Sources, ['map', 'timer', 'charge', 'packets', 'actionCodec', 'timing', 'policy'], 'automatic source closure');
  for (const item of Object.values(cause.Sources)) await original({ Path: item.Path, Sha256: item.Sha256 });
  check(same(audit.Release, docs.Release) && docs.Release.Confirmed === true && docs.Release.Retained === true
    && docs.Release.Owner.OwnerPresent === false && docs.Release.Owner.LeaseUntilUtcMs === 0
    && docs.Admission.Before.OwnerPresent === false && docs.Admission.After.OwnerPresent === true
    && docs.Release.Owner.OwnerEpoch === docs.Admission.After.OwnerEpoch
    && docs.Admission.After.OwnerEpoch === docs.Admission.Before.OwnerEpoch + 1, 'actual retained Confirmed epoch');
  check(viewRow?.Key === keyOf(row) && viewRow.ClassMask === row.ClassMask && viewRow.BranchValue === row.Branch
    && viewRow.SkillId === row.SkillId && viewRow.Branch === (row.Branch === 0 ? '左' : '右')
    && viewRow.InputKind === '准备后施放' && viewRow.EvidenceBatch === row.Batch
    && ['Status', 'Counted', 'EffectStatus', 'Issue', 'VerifiedAt'].every(name => same(viewRow[name], row[name])), 'final view/original record identity');
  return { Key: keyOf(row), NativeReview: row.Review, Catalog: contract.Catalog,
    SourceSnapshot: catalog.Bindings.Sources, AutomaticCauseInferred: true };
}

/** Metadata only. This neither adds a source-policy layer nor runs a reviewer. */
export async function verifyAutoPreparationSourceRecords({ next, proof, ledgerInput, workspaceFile }) {
  const cache = new Map(), hashes = new Map();
  const read = item => {
    checkedBinding(item);
    check(!hashes.has(item.Path) || hashes.get(item.Path) === item.Sha256, 'conflicting physical file hashes');
    hashes.set(item.Path, item.Sha256);
    const key = `${item.Path}:${item.Sha256}`;
    if (!cache.has(key)) cache.set(key, workspaceFile(item));
    return cache.get(key);
  };
  const records = await savedRecords(ledgerInput.value, proof, read);
  const latest = new Map(records.map(row => [keyOf(row), row]));
  for (const row of latest.values()) {
    if (row.InputKind === 'ordinary-auto-preparation' || row.OrdinaryAutoPreparation !== undefined) {
      check(row.ReviewKind === KIND, 'automatic capability cannot use another reviewer');
    }
  }
  const typed = [...latest.values()].filter(row => row.ReviewKind === KIND);
  if (!typed.length) return null;
  const skills = unique(next.Skills, row => row.Key, 'current view skill');
  const reviewed = [];
  for (const row of typed) reviewed.push(await recordMetadata(row, skills.get(keyOf(row)), next, read));
  const modulePath = fileURLToPath(import.meta.url), root = path.resolve(path.dirname(modulePath), '../..');
  return { Count: reviewed.length, Records: reviewed,
    Verifier: { Path: path.relative(root, modulePath).split(path.sep).join('/'), Sha256: hash(await readFile(modulePath)) },
    LatestTypedRecordScopeExact: true, OriginalSingleReviewsAndEvidenceExact: true,
    ExistingSourcePolicyUnmodified: true, NoGameplayReplay: true,
    Boundary: 'Authenticate saved typed review metadata only. Normal permanent source policy remains authoritative; no official formula or warning GUI verdict.' };
}
