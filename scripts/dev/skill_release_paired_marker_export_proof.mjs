/** Verify saved paired-marker export metadata without gameplay replay or writes. */
import { createHash } from 'node:crypto';
import { readFile } from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { isDeepStrictEqual as same } from 'node:util';

const OUTER = 'current-source-policy-overlay-with-paired-marker-choice';
const KIND = 'typed-paired-marker-resource-choice';
const DECLARATION = 'current-paired-marker-choice-source-policy';
const VERSION = 'actual-controller-paired-markers-v1';
const FACTS = ['LegalSource', 'ParentPositiveNativeRegistration', 'Accepted',
  'ActionOrQualifiedActionlessEffect', 'FullObservation', 'NoUnexpectedFailureOrCancellation',
  'ActualConfirmedRelease', 'CurrentPairedMarkerFamilyQualified', 'ActualControllerPositiveRegistration',
  'ActualUniqueOwnedMarkerCombinationAtDispatch', 'NoPersistentChildRegistrationAdded',
  'NaturalProducerInputsFullyObserved', 'ExactOwnedMarkerConsumption', 'WholeLocalFrameBijection'];
const TOOLS = ['skill_release_lance_paired_marker_release.py',
  'review_lance_paired_marker_skill_release.py', 'skill_release_lance_paired_marker_catalog.py',
  'export_lance_paired_marker_acceptance_catalog.ps1', 'skill_release_book_queue_control.py',
  'review_book_queue_control_skill_release.py', 'skill_release_tiers.py',
  'review_native_skill_release.py', 'review_dedicated_skill_release.py',
  'export_book_queue_control_acceptance_catalog.ps1'];
const hash = bytes => createHash('sha256').update(bytes).digest('hex');
const keyOf = row => `${row.ClassMask}:${row.Branch}:${row.SkillId}`;
const check = (value, reason) => { if (!value) throw new Error(`Paired export proof: ${reason}`); };
const keysOf = rows => rows.map(row => row.Key);
const sorted = values => [...values].sort();
const binding = item => ({ Path: item.Path, Sha256: item.Sha256 });
const without = (value, names) => Object.fromEntries(Object.entries(value).filter(([k]) => !names.includes(k)));

function unique(rows, key, label) {
  check(Array.isArray(rows), `${label} is not an array`);
  const mapped = new Map(rows.map(row => [key(row), row]));
  check(mapped.size === rows.length, `duplicate ${label}`);
  return mapped;
}

async function savedRecords(ledger, proof, workspaceFile) {
  if (Array.isArray(ledger.Records)) {
    check(ledger.RecordCount === undefined || ledger.RecordCount === ledger.Records.length, 'inline record count');
    check(proof.Ledger.RecordCount === ledger.Records.length, 'proof inline record count');
    return ledger.Records;
  }
  check(ledger.SchemaVersion === 2 && Array.isArray(ledger.RecordFiles), 'unsupported saved ledger metadata');
  const rows = [], seen = new Set();
  for (const entry of ledger.RecordFiles) {
    check(typeof entry.Path === 'string' && /^combat-skill-release-acceptance\.records\/[^/]+\.json$/.test(entry.Path), 'record shard path');
    const name = path.posix.join(path.posix.dirname(proof.Ledger.Path), entry.Path);
    check(!seen.has(name), 'duplicate record shard'); seen.add(name);
    const file = await workspaceFile({ Path: name, Sha256: entry.Sha256 });
    check(Array.isArray(file.value?.Records) && file.value.Records.length === entry.Count
      && file.bytes.length === entry.Bytes, 'record shard count/byte length');
    rows.push(...file.value.Records);
  }
  check(rows.length === ledger.RecordCount && rows.length === proof.Ledger.RecordCount, 'saved record count');
  return rows;
}

function registration(hex, controller, child) {
  check(typeof hex === 'string' && /^(?:[0-9a-fA-F]{2})+$/.test(hex), 'registration hex');
  const bytes = Buffer.from(hex, 'hex');
  check(bytes.length >= 4 && bytes.readUInt16LE(0) === 61419
    && bytes.length === 4 + bytes.readUInt16LE(2) * 4, 'registration shape');
  const rows = new Map();
  for (let n = 4; n < bytes.length; n += 4) {
    const skill = bytes.readUInt16LE(n), rank = bytes.readUInt16LE(n + 2);
    check(!rows.has(skill), 'duplicate wire registration'); rows.set(skill, rank);
  }
  check((rows.get(controller) ?? 0) > 0 && (rows.get(child) ?? 0) === 0, 'controller/child wire rank');
  return rows.get(controller);
}

async function frozenTools(tools, declaration, catalog, workspaceFile) {
  const sources = unique(tools?.Sources, row => row.OriginalSource, 'frozen tools');
  check(same(sorted(sources.keys()), TOOLS.map(name => `scripts/dev/${name}`).sort()), 'incomplete frozen capability');
  const tag = hash([...sources.values()].sort((a, b) => a.OriginalSource.localeCompare(b.OriginalSource, 'en'))
    .map(row => `${row.OriginalSource}:${row.Sha256}`).join('\n'));
  check(tag === tools.ToolsetSha256, 'frozen toolset tag');
  for (const row of sources.values()) {
    const name = path.posix.basename(row.OriginalSource);
    check(row.FrozenSource === `work/tmp/lance-paired-marker-review-tools/${tag}/${name}`, 'frozen dependency path');
    await workspaceFile({ Path: row.FrozenSource, Sha256: row.Sha256 });
  }
  const interpreter = sources.get('scripts/dev/skill_release_lance_paired_marker_release.py');
  const exporter = sources.get('scripts/dev/export_lance_paired_marker_acceptance_catalog.ps1');
  check(interpreter.Sha256 === declaration.Implementation.Sha256
    && catalog.HelperSha256 === exporter.Sha256, 'frozen qualifier/exporter identity');
}

/** Only authenticate bytes, exact record metadata and saved source composition. */
export async function verifyPairedMarkerSourceView({ next, proof, ledgerInput, workspaceFile }) {
  const declaration = next.PairedMarkerChoiceSourcePolicy ?? null;
  const records = await savedRecords(ledgerInput.value, proof, workspaceFile);
  const latest = new Map(records.map(row => [keyOf(row), row]));
  const typed = new Map([...latest].filter(([, row]) => row.ReviewKind === KIND));
  if (!declaration) {
    check(!proof.PairedMarkerChoiceStage && !proof.PairedMarkerChoiceSourcePolicy && proof.Kind !== OUTER
      && typed.size === 0 && !(next.CurrentQualification ?? []).some(row => row.Status === 'qualified-current-paired-marker-source')
      && !next.Skills.some(row => row.InputKind === '双印记资源条件选择' && row.Status === '已通过'), 'orphan paired source scope');
    return null;
  }
  check(next.SourcePolicy && proof.SchemaVersion === 1 && proof.Kind === OUTER, 'explicit paired outer kind/tail required');
  const prior = proof.PriorSourceStage;
  const priorKind = next.SelectorPreparationSourcePolicy ? 'current-source-policy-overlay-with-selector-preparation'
    : next.RoadSourcePolicy ? 'current-source-policy-overlay-with-road' : 'current-source-policy-overlay';
  check(prior?.SchemaVersion === 1 && prior.Kind === priorKind, 'exact prior source stage kind');
  for (const [name, value] of Object.entries(prior)) {
    if (!['Kind', 'Changes', 'PriorSourceStage'].includes(name)) check(same(proof[name], value), `old source stage changed: ${name}`);
  }
  check(declaration.SchemaVersion === 1 && declaration.Kind === DECLARATION && declaration.PolicyVersion === VERSION
    && same(declaration, proof.PairedMarkerChoiceStage) && same(declaration, proof.PairedMarkerChoiceSourcePolicy), 'three exact declarations');
  const tail = binding(next.SourcePolicy);
  check(same(declaration.TailPolicy, tail) && same(ledgerInput.value.CurrentSourcePolicy, tail), 'unchanged ledger/tail binding');
  check(declaration.Implementation?.Path === `work/tmp/paired-marker-source-qualifiers/${declaration.Implementation?.Sha256}/skill_release_lance_paired_marker_release.py`, 'frozen paired implementation path');
  await workspaceFile(declaration.Implementation);
  const policy = (await workspaceFile(tail)).value;
  const current = (await workspaceFile(policy.CurrentExport)).value;
  const inventoryBinding = { Path: next.InventorySource, Sha256: next.InventorySha256 };
  await workspaceFile(inventoryBinding);
  const qualifications = unique(declaration.Qualifications, row => row.Key, 'paired qualifications');
  check(qualifications.size > 0 && same(sorted(qualifications.keys()), sorted(typed.keys())), 'latest typed record scope differs');
  const skills = unique(next.Skills, row => row.Key, 'view keys');
  const currentQualifications = unique(next.CurrentQualification, row => row.Key, 'current qualifications');
  check(same(sorted([...currentQualifications.values()].filter(row => row.Status === 'qualified-current-paired-marker-source').map(row => row.Key)),
    sorted(qualifications.keys())), 'orphan current paired qualifications');
  const rangeMap = unique(current.LevelRanges, row => row.RangeId, 'current ranges');
  const currentInfos = unique(current.SourceInfo, row => row.Name, 'current source info');
  for (const [key, q] of qualifications) {
    const row = typed.get(key), viewRow = skills.get(key);
    check(row.Status === '已通过' && row.Counted === true && row.InputKind === 'paired-marker-resource-choice'
      && row.PairedMarkerChoice && keyOf(row) === key, 'typed record is not a counted independent pass');
    const originalFile = await workspaceFile(q.NativeReview), review = originalFile.value;
    check(same(row.Review, q.NativeReview) && review.SchemaVersion === 1 && review.Kind === KIND
      && review.ReviewKind === KIND && Array.isArray(review.Records) && review.Records.length === 1
      && same(without(row, ['EvidenceHashes', 'Review']), review.Records[0]), 'saved/original single review differs');
    check(FACTS.every(name => row.Facts?.[name] === true) && same(Object.keys(row.Facts).sort(), [...FACTS].sort()), 'exact independent facts');
    const contract = review.PairedMarkerChoiceContract, capability = row.PairedMarkerChoice;
    check(contract && same(contract.Inventory, inventoryBinding) && same(contract.Catalog, q.Catalog)
      && contract.Choice === row.SkillId && contract.LogDate === row.VerifiedAt, 'original review contract');
    const catalog = (await workspaceFile(q.Catalog)).value;
    const source = (await workspaceFile(q.SourceSnapshot)).value;
    check(catalog.SchemaVersion === 1 && catalog.Kind === 'current-lance-paired-marker-choice'
      && catalog.ReadOnly === true && catalog.StaticOnly === false && catalog.GameSha256 === next.GameSha256
      && catalog.PackageIndexSha256 === next.PackageIndexSha256 && same(catalog.Bindings?.Sources, q.SourceSnapshot), 'exact executed source/catalog');
    for (const item of Object.values(catalog.Bindings)) {
      check(review.OriginalHashes?.[item.Path] === item.Sha256, 'catalog binding missing from original review');
    }
    check(catalog.Execution?.FrozenCore?.Sha256 === catalog.CoreSha256
      && catalog.Execution.ExecutedCoreBeforeSha256 === catalog.CoreSha256
      && catalog.Execution.ExecutedCoreAfterSha256 === catalog.CoreSha256, 'executed/frozen Catalog Core identity');
    await workspaceFile(catalog.Execution.FrozenCore);
    await workspaceFile(catalog.Execution.FrozenMap);
    const infos = unique(catalog.SourceInfo, item => item.Name, 'catalog source info');
    for (const name of ['C_Spell.ini', 'C_SpellFormula.ini', 'C_Enchant.ini']) check(same(infos.get(name), currentInfos.get(name)) && infos.has(name), `current raw table differs: ${name}`);
    await frozenTools(contract.ReviewTools, declaration, catalog, workspaceFile);
    check(Array.isArray(row.Evidence) && new Set(row.Evidence).size === row.Evidence.length
      && same(sorted(row.Evidence), sorted([...Object.keys(review.OriginalHashes), q.NativeReview.Path])), 'review evidence closure');
    check(Array.isArray(row.EvidenceHashes) && same(row.EvidenceHashes.map(item => item.Path), row.Evidence), 'saved evidence hash order');
    for (const item of row.EvidenceHashes) {
      check(same(Object.keys(item).sort(), ['Path', 'Sha256'])
        && item.Sha256 === (item.Path === q.NativeReview.Path ? q.NativeReview.Sha256 : review.OriginalHashes[item.Path]), 'saved evidence hash differs');
      await workspaceFile(item);
    }
    const profile = source.Profile, learned = unique(source.Learned, item => item.Key, 'source learned');
    const expert = profile?.WeaponExpert, branches = expert?.Weapons?.[String(row.ClassMask)];
    const qualification = capability.ControllerQualification;
    const range = rangeMap.get(q.RangeId);
    const rank = learned.get(q.Controller)?.Value ?? 0;
    check(q.Status === 'qualified-current-paired-marker-source' && q.ChildPermanentRegistration === 0
      && same(q, currentQualifications.get(key)) && profile.ClassMask === row.ClassMask
      && expert.SelectedBranch === row.Branch && profile.Level === q.ActualCharacterLevel
      && branches?.[row.Branch]?.Level === q.ActualExpertLevel && rank > 0
      && (learned.get(row.SkillId)?.Value ?? 0) === 0, 'actual selected source/controller/child rank');
    check(capability.Controller === q.Controller && capability.Choice === row.SkillId
      && capability.ActualControllerRank === rank && capability.PermanentChildRank === 0 && capability.TemporaryOnly === true
      && qualification?.SchemaVersion === 1 && qualification.SourceKind === 'actual-selected-paired-marker-controller'
      && qualification.ClassMask === row.ClassMask && qualification.Branch === row.Branch
      && qualification.SkillId === q.Controller && qualification.ActualCharacterLevel === profile.Level
      && qualification.ActualExpertLevel === q.ActualExpertLevel && qualification.RangeId === q.RangeId, 'controller-only qualification');
    check(range?.Qualified === true && range.OwnerClassMask === row.ClassMask && range.Branch === row.Branch
      && range.FromLevel <= q.ActualExpertLevel && q.ActualExpertLevel <= range.ToLevel
      && range.EffectiveRegistrationCandidates.includes(q.Controller)
      && !range.Swaps.some(item => item.From === q.Controller)
      && same(range.DefinitionRoots, qualification.SelectedRange?.DefinitionRoots), 'current exact controller interval');
    const controllers = unique(catalog.Controllers, item => item.Controller, 'catalog controllers');
    const controller = controllers.get(q.Controller);
    check(controller?.Qualified === true && controller.Reason === null && controller.Choices.includes(row.SkillId)
      && same(controller.Choices, qualification.Choices), 'complete current controller choices');
    const audit = review.Audit;
    check(audit.Branch === row.Branch && same(audit.ControllerQualification, qualification)
      && audit.ControllerRegistration?.Character === audit.Character && audit.ControllerRegistration.Id === 61419
      && audit.ControllerRegistrationLocal?.Opcode === 61419
      && audit.ControllerRegistration.Hex === audit.ControllerRegistrationLocal.Hex
      && registration(audit.ControllerRegistration.Hex, q.Controller, row.SkillId) === rank, 'actual positive controller wire registration');
    check(audit.ActualExecution?.RankSource === q.Controller && audit.ActualExecution.Rank === rank
      && audit.ActualExecution.Skill === row.SkillId
      && audit.ActualExecution.WholeLocalFrameBijection?.Count > 0
      && audit.ActualExecution.WholeLocalFrameBijection.Policy === 'same-owner-strict-original-order-input-window'
      && Number.isFinite(audit.ActualExecution.WholeLocalFrameBijection.MaximumClockErrorMilliseconds)
      && audit.ActualExecution.WholeLocalFrameBijection.MaximumClockErrorMilliseconds >= 0
      && audit.Release?.Confirmed === true && audit.Release.Retained === true
      && audit.Release.Owner?.OwnerPresent === false && audit.Release.Owner.LeaseUntilUtcMs === 0, 'actual execution/release metadata');
    const input = (await workspaceFile(catalog.Bindings.Input)).value;
    const profileFields = ['Level', 'ClassMask', 'AdventureRoadNodes', 'WeaponExpert'];
    check(same(Object.keys(profile).sort(), [...profileFields].sort()), 'exact source Profile projection fields');
    const inputProfile = Object.fromEntries(profileFields.map(name => [name, input.Profile?.[name]]));
    check(input.Character === audit.Character && input.Branch === row.Branch && same(inputProfile, profile)
      && input.RequestedChoice === row.SkillId && input.Controller?.Skill === q.Controller
      && input.Controller.ActualRegisteredRank === rank && same(input.Controller.Choices, controller.Choices)
      && input.Plan?.NativeRegisteredValue === 0 && input.ExecutionInput?.Plan?.NativeRegisteredValue === 0
      && input.ExecutionQualification?.NoPersistentRegistrationAdded === true
      && same(input.ExecutionQualification.Profile, input.Profile)
      && input.ExecutionQualification.Controller === q.Controller && input.ExecutionQualification.ActualRank === rank
      && input.ExecutionQualification.Choice === row.SkillId && input.ExecutionQualification.Branch === row.Branch,
    'actual unlearned choice input');
    const checks = audit.QualificationChecks;
    check(Array.isArray(checks) && same(checks.map(item => item.Stage), ['prepare', 'after-waits', 'before-send'])
      && same(checks, input.ExecutionInput.TemporaryQualificationChecks)
      && checks.every(item => item.Kind === 'lance-paired-markers' && item.Controller === q.Controller
        && item.ControllerRegistered === rank && item.ExecutionSkill === row.SkillId
        && item.ChildRegistered === 0 && item.BookQueue === null), 'three source qualifications');
    check(viewRow?.ClassMask === row.ClassMask && viewRow.BranchValue === row.Branch && viewRow.SkillId === row.SkillId
      && viewRow.Key === key && viewRow.InputKind === '双印记资源条件选择'
      && viewRow.Branch === (row.Branch === 0 ? '左' : '右') && viewRow.Name === input.Plan.Name
      && viewRow.Profession === next.Summary.find(item => item.ClassMask === row.ClassMask)?.Profession
      && ['Status', 'Counted', 'EffectStatus', 'Issue', 'VerifiedAt'].every(name => same(viewRow[name], row[name]))
      && viewRow.EvidenceBatch === row.Batch, 'final view row differs from original typed release');
  }
  const changes = unique(prior.Changes, row => row.Key, 'prior source changes');
  const restored = [];
  for (const [key, change] of changes) {
    if (!qualifications.has(key)) {
      check(same(change.After, skills.get(key)), 'non-paired prior change differs from final row');
      continue;
    }
    check(same(change.Before, skills.get(key)) && change.Before.Status === '已通过'
      && change.Before.Counted === true && change.After?.Status === '待复验' && change.After.Counted === true
      && same(without(change.Before, ['Status', 'EffectStatus', 'Issue']), without(change.After, ['Status', 'EffectStatus', 'Issue']))
      && typeof change.After.EffectStatus === 'string' && change.After.EffectStatus.length > 0
      && typeof change.After.Issue === 'string' && change.After.Issue.length > 0, 'prior temporary-key withdrawal/restoration differs');
    restored.push(key);
  }
  const expectedChanges = prior.Changes.filter(row => !qualifications.has(row.Key));
  check(same(proof.Changes, expectedChanges) && same(next.SourcePolicyChanges, expectedChanges), 'unrelated source changes were altered');
  const summarize = rows => next.Summary.map(summary => {
    const counted = rows.filter(row => row.ClassMask === summary.ClassMask && row.Counted);
    return { ...summary, InputContexts: counted.length, Passed: counted.filter(row => row.Status === '已通过').length,
      Failed: counted.filter(row => row.Status === '失败').length,
      Pending: counted.filter(row => ['待验', '待复验'].includes(row.Status)).length };
  });
  check(same(summarize(next.Skills), next.Summary), 'final counted summary differs');
  const priorSummary = summarize(next.Skills.map(row => restored.includes(row.Key) ? changes.get(row.Key).After : row));
  if (prior.SelectorStage) check(same(prior.SelectorStage.CurrentSummary, priorSummary), 'pre-paired selector summary differs');
  const modulePath = fileURLToPath(import.meta.url), moduleRoot = path.resolve(path.dirname(modulePath), '../..');
  const verifier = { Path: path.relative(moduleRoot, modulePath).split(path.sep).join('/'), Sha256: hash(await readFile(modulePath)) };
  return { PriorProof: prior, PriorSummary: priorSummary,
    Report: { Policy: declaration, QualifiedKeys: [...qualifications.keys()], RestoredKeys: restored,
      NativeReviews: [...qualifications.values()].map(row => row.NativeReview), Verifier: verifier,
      LatestTypedRecordScopeExact: true, OriginalSingleReviewsAndEvidenceExact: true,
      ControllerPositiveAndChildUnlearned: true, ExistingSourceStagesExact: true,
      PriorSummaryRecomputed: true, NoGameplayReplay: true } };
}
