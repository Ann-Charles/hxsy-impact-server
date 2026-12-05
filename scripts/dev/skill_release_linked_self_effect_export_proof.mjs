/** Authenticate the linked self-effect source layer without gameplay replay. */
import { createHash } from 'node:crypto';
import { readFile } from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { isDeepStrictEqual as same } from 'node:util';

const OUTER = 'current-source-policy-overlay-with-linked-self-effect';
const KIND = 'typed-linked-self-effect';
const DECLARATION = 'current-linked-self-effect-source-policy';
const VERSION = 'actual-explicit-linked-self-effect-v1';
const QUALIFIED = 'qualified-current-linked-self-effect-source';
const FIELD = 'LinkedSelfEffectQualificationPolicy';
const FACTS = ['LegalSource', 'ParentLegalExecutionQualification', 'Accepted',
  'ActionOrQualifiedActionlessEffect', 'FullObservation', 'NoUnexpectedFailureOrCancellation',
  'ActualConfirmedRelease', 'CurrentLinkedSelfEffectFamilyQualified', 'ExactTriggeredSelfEffect',
  'ActualConditionSourcesQualified', 'ExactRequiredOwnedEffectConsumption',
  'NoPersistentChildRegistrationAdded', 'NoDirectChildRequest', 'WholeLocalFrameBijection'];
const TOOLS = ['skill_release_linked_self_effect.py', 'review_linked_self_effect_skill_release.py',
  'export_linked_self_effect_acceptance_catalog.ps1', 'skill_release_book_queue_control.py',
  'review_book_queue_control_skill_release.py', 'skill_release_tiers.py',
  'review_native_skill_release.py', 'review_dedicated_skill_release.py',
  'export_book_queue_control_acceptance_catalog.ps1'];
const hash = bytes => createHash('sha256').update(bytes).digest('hex');
const keyOf = row => `${row.ClassMask}:${row.Branch}:${row.SkillId}`;
const check = (value, reason) => { if (!value) throw new Error(`Linked self-effect export proof: ${reason}`); };
const sorted = values => [...values].sort();
const without = (value, names) => Object.fromEntries(Object.entries(value).filter(([key]) => !names.includes(key)));
const binding = item => ({ Path: item.Path, Sha256: item.Sha256 });

function exactKeys(value, names, label) {
  check(value && typeof value === 'object' && !Array.isArray(value)
    && same(Object.keys(value).sort(), [...names].sort()), `${label} fields`);
}

function unique(rows, key, label) {
  check(Array.isArray(rows), `${label} is not an array`);
  const values = new Map(rows.map(row => [key(row), row]));
  check(values.size === rows.length, `duplicate ${label}`);
  return values;
}

function checkedBinding(item, label) {
  exactKeys(item, ['Path', 'Sha256'], label);
  check(typeof item.Path === 'string' && item.Path.length > 0
    && !item.Path.includes('\\') && !item.Path.includes(':') && !item.Path.startsWith('/')
    && item.Path.split('/').every(part => part !== '' && part !== '.' && part !== '..')
    && typeof item.Sha256 === 'string' && /^[0-9a-f]{64}$/.test(item.Sha256), `${label} binding`);
  return item;
}

async function savedRecords(ledger, proof, workspaceFile) {
  check(Number.isSafeInteger(proof.Ledger?.RecordCount) && proof.Ledger.RecordCount >= 0, 'proof record count');
  if (Array.isArray(ledger.Records)) {
    check(ledger.RecordCount === undefined || ledger.RecordCount === ledger.Records.length, 'inline record count');
    check(proof.Ledger.RecordCount === ledger.Records.length, 'proof inline count');
    return ledger.Records;
  }
  check(ledger.SchemaVersion === 2 && Array.isArray(ledger.RecordFiles), 'saved ledger representation');
  const records = [], names = new Set();
  for (const entry of ledger.RecordFiles) {
    check(typeof entry.Path === 'string' && /^combat-skill-release-acceptance\.records\/[^/]+\.json$/.test(entry.Path), 'record shard path');
    const filePath = path.posix.join(path.posix.dirname(proof.Ledger.Path), entry.Path);
    check(!names.has(filePath), 'duplicate record shard'); names.add(filePath);
    const file = await workspaceFile(checkedBinding({ Path: filePath, Sha256: entry.Sha256 }, 'record shard'));
    check(Array.isArray(file.value?.Records) && file.value.Records.length === entry.Count
      && file.bytes.length === entry.Bytes, 'record shard count/bytes');
    records.push(...file.value.Records);
  }
  check(records.length === ledger.RecordCount && records.length === proof.Ledger.RecordCount, 'saved record count');
  return records;
}

function summaries(rows, template) {
  return template.map(summary => {
    const counted = rows.filter(row => row.ClassMask === summary.ClassMask && row.Counted === true);
    return { ...summary, InputContexts: counted.length,
      Passed: counted.filter(row => row.Status === '已通过').length,
      Failed: counted.filter(row => row.Status === '失败').length,
      Pending: counted.filter(row => ['待验', '待复验'].includes(row.Status)).length };
  });
}

function previousKind(next) {
  return next.ResonanceOrderedNoteSourcePolicy ? 'current-source-policy-overlay-with-resonance-ordered-notes'
    : next.PairedMarkerChoiceSourcePolicy ? 'current-source-policy-overlay-with-paired-marker-choice'
    : next.SelectorPreparationSourcePolicy ? 'current-source-policy-overlay-with-selector-preparation'
      : next.RoadSourcePolicy ? 'current-source-policy-overlay-with-road' : 'current-source-policy-overlay';
}

function priorLayer(next, proof, qualifications, skills) {
  const prior = proof.PriorSourceStage;
  check(prior?.SchemaVersion === 1 && prior.Kind === previousKind(next), 'exact preceding source layer');
  for (const [name, value] of Object.entries(prior)) {
    if (!['Kind', 'Changes', 'PriorSourceStage'].includes(name)) check(same(proof[name], value), `old source stage changed: ${name}`);
  }
  const changes = unique(prior.Changes, row => row.Key, 'prior source changes');
  const current = unique(next.CurrentQualification, row => row.Key, 'current qualifications');
  check(same(sorted([...current.values()].filter(row => row.Status === QUALIFIED).map(row => row.Key)),
    sorted(qualifications.keys())), 'orphan current linked self-effect qualifications');
  const restored = [];
  for (const [key, change] of changes) {
    if (!qualifications.has(key)) {
      check(same(change.After, skills.get(key)), 'unrelated prior source row changed');
      continue;
    }
    check(same(change.Before, skills.get(key)) && change.Before.Status === '已通过' && change.Before.Counted === true
      && change.After?.Status === '待复验' && change.After.Counted === true
      && same(without(change.Before, ['Status', 'EffectStatus', 'Issue']), without(change.After, ['Status', 'EffectStatus', 'Issue']))
      && typeof change.After.EffectStatus === 'string' && change.After.EffectStatus.length > 0
      && typeof change.After.Issue === 'string' && change.After.Issue.length > 0,
    'exact prior withdrawal/restoration');
    check(change.CurrentQualification?.Key === key && change.CurrentQualification.Status !== QUALIFIED
      && same(change.CurrentQualification, qualifications.get(key).PriorQualification), 'prior qualification snapshot missing');
    restored.push(key);
  }
  for (const key of qualifications.keys()) {
    check(same(qualifications.get(key), current.get(key)), 'final current qualification differs from declaration');
    const previous = qualifications.get(key).PriorQualification;
    check(previous === null || previous?.Key === key && previous.Status !== QUALIFIED, 'invalid prior qualification snapshot');
  }
  const expectedChanges = prior.Changes.filter(row => !qualifications.has(row.Key));
  check(same(proof.Changes, expectedChanges) && same(next.SourcePolicyChanges, expectedChanges), 'unrelated source changes altered');
  check(same(summaries(next.Skills, next.Summary), next.Summary)
    && same(proof.CurrentSummary, next.Summary), 'final counted summary');
  const priorSkills = next.Skills.map(row => qualifications.has(row.Key) && changes.has(row.Key) ? changes.get(row.Key).After : row);
  const priorQualifications = next.CurrentQualification.flatMap(row => {
    if (!qualifications.has(row.Key)) return [row];
    const previous = qualifications.get(row.Key).PriorQualification;
    return previous === null ? [] : [previous];
  });
  const priorSummary = summaries(priorSkills, next.Summary);
  const priorView = { ...next, Skills: priorSkills, CurrentQualification: priorQualifications,
    Summary: priorSummary, SourcePolicyChanges: prior.Changes };
  delete priorView[FIELD];
  // These physical bindings authenticate final saved originals. PriorView is
  // only an in-memory layer projection and is never represented as that file.
  const priorProof = { ...prior, Ledger: proof.Ledger, CurrentView: proof.CurrentView,
    HistoricalSummary: proof.HistoricalSummary, CurrentSummary: priorSummary };
  return { PriorView: priorView, PriorProof: priorProof, PriorSummary: priorSummary, RestoredKeys: restored };
}

async function frozenTools(tools, declaration, catalog, read) {
  const sources = unique(tools?.Sources, row => row.OriginalSource, 'frozen review tools');
  check(same(sorted(sources.keys()), TOOLS.map(name => `scripts/dev/${name}`).sort()), 'complete frozen capability closure');
  const ordered = [...sources.values()].sort((a, b) => a.OriginalSource < b.OriginalSource ? -1 : a.OriginalSource > b.OriginalSource ? 1 : 0);
  const tag = hash(ordered.map(row => `${row.OriginalSource}:${row.Sha256}`).join('\n'));
  check(tools.ToolsetSha256 === tag, 'frozen toolset tag');
  for (const source of sources.values()) {
    const filename = path.posix.basename(source.OriginalSource);
    check(source.FrozenSource === `work/tmp/linked-self-effect-review-tools/${tag}/${filename}`, 'frozen capability path');
    await read({ Path: source.FrozenSource, Sha256: source.Sha256 });
  }
  check(sources.get('scripts/dev/skill_release_linked_self_effect.py').Sha256 === declaration.Implementation.Sha256
    && sources.get('scripts/dev/export_linked_self_effect_acceptance_catalog.ps1').Sha256
      === catalog.Execution.CatalogExporter.Sha256, 'frozen interpreter/exporter identity');
}

async function assertReviewMetadata({ next, declaration, qualification: q, row, viewRow, read, current }) {
  check(row && keyOf(row) === q.Key && row.Status === '已通过' && row.Counted === true
    && row.ReviewKind === KIND && row.InputKind === 'source-triggered-skill', 'counted typed independent pass');
  check(same(row.Review, q.NativeReview), 'saved original review binding');
  const review = (await read(q.NativeReview)).value;
  check(review.SchemaVersion === 1 && review.Kind === KIND && review.ReviewKind === KIND
    && Number.isSafeInteger(review.QpcFrequency) && review.QpcFrequency > 0
    && Array.isArray(review.Records) && review.Records.length === 1
    && same(without(row, ['Review', 'EvidenceHashes']), review.Records[0]), 'exact original single review');
  const capability = row.LinkedSelfEffect, authority = q.ParentQualification;
  check(capability && capability.ParentSkillId === q.ParentSkill && capability.ChildSkillId === row.SkillId
    && capability.PermanentChildRank === 0 && same(capability.ParentQualification, authority)
    && same(authority?.ParentReview, q.ParentReview), 'exact child/parent capability');
  check(same(Object.keys(row.Facts ?? {}).sort(), [...FACTS, 'PositiveNativeRegistration', 'ParentPositiveNativeRegistration'].sort())
    && FACTS.every(name => row.Facts[name] === true) && row.Facts.PositiveNativeRegistration === false
    && typeof authority.PositiveNativeRegistration === 'boolean'
    && row.Facts.ParentPositiveNativeRegistration === authority.PositiveNativeRegistration, 'exact independently reviewed facts');
  const inventoryBinding = { Path: next.InventorySource, Sha256: next.InventorySha256 };
  const contract = review.LinkedSelfEffectContract;
  exactKeys(contract, ['Inventory', 'Catalog', 'Child', 'LogDate', 'ReviewTools'], 'formal contract');
  check(same(contract.Inventory, inventoryBinding) && same(contract.Catalog, q.Catalog)
    && contract.Child === row.SkillId && contract.LogDate === row.VerifiedAt, 'formal contract bindings');
  const inventory = (await read(contract.Inventory)).value;
  const catalog = (await read(q.Catalog)).value;
  const source = (await read(q.SourceSnapshot)).value;
  check(catalog.SchemaVersion === 1 && catalog.Kind === 'current-explicit-linked-self-effect'
    && catalog.ReadOnly === true && catalog.StaticOnly === false && catalog.GameSha256 === next.GameSha256
    && catalog.PackageIndexSha256 === next.PackageIndexSha256 && same(catalog.Bindings?.Sources, q.SourceSnapshot)
    && same(catalog.Profile, source.Profile) && same(catalog.Execution?.ParentReview, q.ParentReview), 'exact executed source/catalog');
  check(review.OriginalHashes && typeof review.OriginalHashes === 'object' && !Array.isArray(review.OriginalHashes), 'original evidence hashes');
  check(Array.isArray(row.Evidence) && new Set(row.Evidence).size === row.Evidence.length
    && same(sorted(row.Evidence), sorted([...Object.keys(review.OriginalHashes), q.NativeReview.Path]))
    && Array.isArray(row.EvidenceHashes) && same(row.EvidenceHashes.map(item => item.Path), row.Evidence), 'exact evidence closure/order');
  for (const item of row.EvidenceHashes) {
    checkedBinding(item, 'saved evidence');
    check(item.Sha256 === (item.Path === q.NativeReview.Path ? q.NativeReview.Sha256 : review.OriginalHashes[item.Path]), 'saved/original evidence hash');
    await read(item);
  }
  exactKeys(catalog.Bindings, ['Input', 'Wrapper', 'Setup', 'Sources', 'Whole', 'Admission', 'Release'], 'catalog input bindings');
  exactKeys(catalog.Execution, ['FrozenCore', 'FrozenMap', 'FleetEvidence', 'CatalogHarness', 'CatalogExporter',
    'ParentReview', 'EquipmentBefore', 'EquipmentAfter', 'ExecutedCoreBeforeSha256', 'ExecutedCoreAfterSha256'], 'catalog execution');
  for (const item of [q.SourceSnapshot, q.Catalog, q.ParentReview, catalog.Request,
    ...Object.values(catalog.Bindings), ...['FrozenCore', 'FrozenMap', 'FleetEvidence', 'CatalogHarness', 'CatalogExporter',
      'ParentReview', 'EquipmentBefore', 'EquipmentAfter'].map(name => catalog.Execution[name])]) {
    checkedBinding(item, 'catalog evidence');
    check(review.OriginalHashes[item.Path] === item.Sha256, 'catalog/source/authority binding absent from original closure');
    await read(item);
  }
  check(catalog.Execution.FrozenCore.Sha256 === catalog.CoreSha256
    && catalog.Execution.ExecutedCoreBeforeSha256 === catalog.CoreSha256
    && catalog.Execution.ExecutedCoreAfterSha256 === catalog.CoreSha256, 'executed/frozen Core identity');
  await frozenTools(contract.ReviewTools, declaration, catalog, read);
  const infos = unique(catalog.SourceInfo, info => info.Name, 'catalog source tables');
  const currentInfos = unique(current.SourceInfo, info => info.Name, 'current source tables');
  for (const name of ['C_Spell.ini', 'C_SpellFormula.ini', 'C_Enchant.ini']) {
    check(infos.has(name) && same(infos.get(name), currentInfos.get(name)), `current raw table changed: ${name}`);
  }
  const docs = {};
  for (const [name, item] of Object.entries(catalog.Bindings)) docs[name] = (await read(item)).value;
  const input = docs.Input.ExecutionInput ?? docs.Input.NativeInput ?? docs.Input;
  const profile = source.Profile, actor = docs.Setup.Members?.[0]?.Id;
  const learned = unique(source.Learned, item => item.Key, 'actual source learned');
  check(docs.Wrapper.ExitCode === 0 && docs.Setup.Persistent === true && docs.Setup.Retained === true
    && docs.Setup.Members?.length === 1 && Number.isSafeInteger(actor) && actor > 0
    && profile.ClassMask === row.ClassMask && profile.WeaponExpert?.SelectedBranch === row.Branch
    && docs.Wrapper.Branch === row.Branch && (learned.get(row.SkillId)?.Value ?? 0) === 0,
  'actual owner/branch/unlearned child');
  for (const name of ['GameSha256', 'PackageIndexSha256']) {
    check(docs.Setup[name] === inventory[name] && inventory[name] === catalog[name], 'actual client/resource identity');
  }
  check(docs.Wrapper.Core?.toLowerCase() === catalog.CoreSha256
    && docs.Wrapper.Harness?.toLowerCase() === catalog.Execution.CatalogHarness.Sha256, 'original actual Core/harness');
  const requestDocument = (await read(catalog.Request)).value;
  check(same(requestDocument.Bindings, catalog.Bindings) && same(requestDocument.Execution, catalog.Execution)
    && same(requestDocument.Profile, profile) && requestDocument.ChildSkill === row.SkillId
    && requestDocument.ParentSkill === q.ParentSkill && requestDocument.CoreSha256 === catalog.CoreSha256, 'pure Catalog request identity');
  const parent = catalog.Parent?.Definition, child = catalog.Child;
  check(parent?.Skill === q.ParentSkill && child?.Skill === row.SkillId
    && parent.RawFields?.length === 87 && child.RawFields?.length === 87
    && parent.RawFields[52] === `${row.SkillId}$1$0` && child.RawFields[52] === ''
    && (child.Kind === 2 || child.Kind === 18), 'exact current linked source');
  exactKeys(row.TriggerSource, ['ParentSkillId', 'ChildSkillId', 'ParentRootEffectIds', 'ChildRootEffectIds', 'SourceKind', 'RawLink'], 'trigger source');
  check(row.TriggerSource.ParentSkillId === q.ParentSkill && row.TriggerSource.ChildSkillId === row.SkillId
    && same(row.TriggerSource.ParentRootEffectIds, parent.EffectIds)
    && same(row.TriggerSource.ChildRootEffectIds, child.EffectIds)
    && row.TriggerSource.SourceKind === catalog.Kind && row.TriggerSource.RawLink === parent.RawFields[52], 'exact triggered source roots/nomination');
  check(child.TargetMode === 1 && child.AreaShapeMode === 0 && child.AdditionalRootEffects === null
    && child.FormulaKey === parent.FormulaKey && child.FormulaKey === authority.ActualRank
    && ['AttackOffset', 'Damage', 'AttrPlus', 'AttrPlusRate'].every(name => child.Damage?.[name] === 0), 'exact effect-only self source');
  const audit = review.Audit, actual = audit?.ActualExecution;
  check(audit?.Character === actor && audit.Branch === row.Branch && same(audit.ParentAuthority, authority)
    && same(audit.LinkedQualification, capability.LinkedQualification)
    && actual?.Skill === q.ParentSkill && actual.Rank === authority.ActualRank && actual.RankSource === authority.RankSource
    && Number.isSafeInteger(actual.Rank) && actual.Rank > 0 && requestDocument.Rank === actual.Rank,
  'actual parent authority/execution');
  const observation = input.ReleaseObservation;
  check(input.Error === null && input.Plan?.Skill === q.ParentSkill && Array.isArray(input.Inputs) && input.Inputs.length === 1
    && same(input.Inputs[0], actual.Request) && observation?.WindowComplete === true && observation.TimedOut === false
    && observation.DroppedFrames === 0 && observation.EndedAt === actual.EndedAt
    && observation.Context?.ActualRank === actual.Rank && observation.Context.RankSource === actual.RankSource,
  'one complete original actual parent window');
  check(actual.WholeLocalFrameBijection?.Count > 0
    && actual.WholeLocalFrameBijection.Policy === 'same-owner-strict-original-order-input-window'
    && Number.isFinite(actual.WholeLocalFrameBijection.MaximumClockErrorMilliseconds)
    && actual.WholeLocalFrameBijection.MaximumClockErrorMilliseconds >= 0, 'original complete local/whole metadata');
  const parentReview = (await read(q.ParentReview)).value;
  check(parentReview.Records?.length === 1, 'one independent original parent review');
  const parentRecord = parentReview.Records[0];
  check(parentRecord.ClassMask === row.ClassMask && parentRecord.Branch === row.Branch && parentRecord.SkillId === q.ParentSkill
    && parentRecord.Status === '已通过' && parentRecord.Counted === true
    && ['Accepted', 'FullObservation', 'NoUnexpectedFailureOrCancellation', 'ActualConfirmedRelease']
      .every(name => parentRecord.Facts?.[name] === true), 'independent parent acceptance');
  check(parentRecord.Facts.PositiveNativeRegistration === authority.PositiveNativeRegistration
    && Number.isSafeInteger(authority.ActualRank) && authority.ActualRank > 0, 'parent registration facts retain actual meaning');
  if (authority.PositiveNativeRegistration) {
    check(authority.Kind === 'independently-accepted-positive-parent' && authority.PermanentParentRank === authority.ActualRank
      && authority.RankSource === q.ParentSkill && (learned.get(q.ParentSkill)?.Value ?? 0) === authority.ActualRank
      && input.Plan.NativeRegisteredValue === authority.ActualRank
      && same(authority.Qualification, parentRecord.RegistrationQualification)
      && same(parentReview.Audit?.Request, actual.Request) && parentReview.Audit.ActualEndAt === actual.EndedAt
      && same(parentReview.Audit.Accepted, actual.Accepted) && same(parentReview.Audit.Actions, actual.Actions), 'positive parent exact independent window/source');
    const sourceQualification = authority.Qualification;
    const range = unique(current.LevelRanges, item => item.RangeId, 'current ranges').get(sourceQualification?.RangeId);
    const level = profile.WeaponExpert.Weapons?.[String(row.ClassMask)]?.[row.Branch]?.Level;
    check(sourceQualification?.SchemaVersion === 1 && sourceQualification.ClassMask === row.ClassMask
      && sourceQualification.Branch === row.Branch && sourceQualification.SkillId === q.ParentSkill
      && sourceQualification.ActualCharacterLevel === profile.Level && sourceQualification.ActualExpertLevel === level
      && range?.Qualified === true && range.OwnerClassMask === row.ClassMask && range.Branch === row.Branch
      && range.FromLevel <= level && level <= range.ToLevel
      && range.EffectiveRegistrationCandidates.includes(q.ParentSkill) && !range.Swaps.some(item => item.From === q.ParentSkill)
      && same(range.DefinitionRoots, sourceQualification.SelectedRange?.DefinitionRoots), 'current actual positive-parent interval');
  } else {
    check(authority.Kind === 'independently-accepted-temporary-parent' && authority.PermanentParentRank === 0
      && (learned.get(q.ParentSkill)?.Value ?? 0) === 0 && input.Plan.NativeRegisteredValue === 0
      && parentReview.SchemaVersion === 1 && parentReview.Kind === 'typed-resonance-ordered-note-choice'
      && parentReview.ReviewKind === 'typed-resonance-ordered-note-choice'
      && same(authority.Contract, parentReview.ResonanceChoiceContract)
      && same(authority.Qualification, parentReview.Audit?.ControllerQualification)
      && same(parentReview.Audit?.ActualExecution, actual), 'exact independently accepted temporary parent');
    const parentCatalog = (await read(authority.Contract.Catalog)).value;
    check(same(authority.Contract.Inventory, inventoryBinding) && same(parentCatalog.Bindings?.Input, catalog.Bindings.Input)
      && authority.Contract.Choice === q.ParentSkill && authority.Contract.LogDate === row.VerifiedAt
      && parentRecord.ResonanceOrderedNoteChoice?.Controller === authority.RankSource
      && parentRecord.ResonanceOrderedNoteChoice.ActualControllerRank === authority.ActualRank
      && parentRecord.ResonanceOrderedNoteChoice.PermanentChildRank === 0, 'typed parent original resource contract');
  }
  const link = capability.LinkedQualification;
  check(link?.SchemaVersion === 1 && link.Key === q.Key && Array.isArray(link.Routes) && link.Routes.length > 0
    && link.Routes.every(route => route.ParentSkillId === q.ParentSkill && route.ChildSkillId === row.SkillId
      && route.RawLink === `${row.SkillId}$1$0` && route.MaximumTriggers === 1 && route.Control === 0), 'exact linked nomination metadata');
  check(Array.isArray(audit.NoDirectChildRequest) && audit.NoDirectChildRequest.length > 0,
    'whole-run no-direct-child request originals');
  let originalParentRequest = false;
  const inputPaths = new Set();
  for (const original of audit.NoDirectChildRequest) {
    exactKeys(original, ['Original', 'Requests'], 'whole-run request original');
    checkedBinding(original.Original, 'whole-run request input');
    check(!inputPaths.has(original.Original.Path) && Array.isArray(original.Requests)
      && review.OriginalHashes[original.Original.Path] === original.Original.Sha256,
    'exact whole-run request original binding');
    inputPaths.add(original.Original.Path);
    await read(original.Original);
    for (const item of original.Requests) {
      check(typeof item.Hex === 'string' && /^[0-9a-fA-F]{20}$/.test(item.Hex), 'whole-run request encoding');
      const raw = Buffer.from(item.Hex, 'hex');
      check([59811, 41097].includes(raw.readUInt16LE(0)) && raw.readUInt16LE(2) !== row.SkillId,
        'whole-run direct child request');
      if (same(item, actual.Request)) originalParentRequest = true;
    }
  }
  check(originalParentRequest, 'actual parent absent from whole-run request metadata');
  const expected = audit.Simulation?.Leaves, publications = audit.ExpectedEffectPublications;
  check(Array.isArray(expected) && expected.length > 0 && Array.isArray(publications) && publications.length === expected.length
    && same(sorted(capability.ExpectedEffects), sorted(expected.map(item => item.Effect)))
    && new Set(expected.map(item => item.Effect)).size === expected.length
    && Number.isSafeInteger(capability.NativeSourceKey) && capability.NativeSourceKey > 0, 'unique expected actual self effects');
  const effectRows = unique(catalog.Effects, item => item.Effect, 'current effect graph');
  const parentEffects = new Set(), pendingEffects = [...parent.EffectIds];
  while (pendingEffects.length) {
    const effect = pendingEffects.pop(), definition = effectRows.get(effect);
    check(definition && Array.isArray(definition.Program?.Once), 'complete parent effect closure');
    if (parentEffects.has(effect)) continue;
    parentEffects.add(effect);
    for (const command of definition.Program.Once) {
      if (['CandidateEffectChildCommand', 'CandidateEffectConditionalChildrenCommand'].includes(command.RuntimeType)) {
        check(Array.isArray(command.Value?.ChildIds), 'parent child effect metadata');
        pendingEffects.push(...command.Value.ChildIds);
      } else if (command.RuntimeType === 'CandidateEffectTargetChildCommand') {
        check(Number.isSafeInteger(command.Value?.ChildId), 'parent target-child effect metadata');
        pendingEffects.push(command.Value.ChildId);
      } else if (command.RuntimeType !== 'CandidateEffectRemoveCommand') {
        check(command.Value && !['EffectId', 'ChildId', 'ChildIds'].some(name => name in command.Value),
          'unqualified parent secondary producer');
      }
    }
  }
  check(expected.every(item => !parentEffects.has(item.Effect)), 'ambiguous parent/child effect source');
  check(Array.isArray(audit.ParentSourcePublications) && audit.ParentSourcePublications.length > 0
    && typeof actual.Request.Hex === 'string' && /^[0-9a-fA-F]{20}$/.test(actual.Request.Hex),
  'actual parent source incarnation publications');
  const requestTarget = Buffer.from(actual.Request.Hex, 'hex').readUInt32LE(4);
  for (const item of audit.ParentSourcePublications) {
    exactKeys(item, ['Frame', 'Native'], 'parent source publication');
    check(item.Frame?.Opcode === 17501 && item.Native?.Actor === requestTarget
      && parentEffects.has(item.Native.Effect) && item.Native.SourceKey === capability.NativeSourceKey,
    'actual parent target/effect source incarnation');
  }
  for (let index = 0; index < expected.length; index++) {
    const item = publications[index], leaf = expected[index];
    check(same(item.Expected, leaf) && item.Frame?.Opcode === 17501 && item.Native?.Actor === actor
      && item.Native.Effect === leaf.Effect && item.Native.SourceKey === capability.NativeSourceKey
      && item.Native.Stacks === leaf.Stacks && item.Native.Level === leaf.Level && item.Native.Period === leaf.Period
      && item.Native.TtlTenths > 0 && item.Native.TtlTenths <= leaf.DurationTenths, 'exact original self-effect publication metadata');
  }
  check(Array.isArray(audit.RequiredConsumption) && Array.isArray(audit.Simulation.Operations)
    && audit.RequiredConsumption.length >= audit.Simulation.Operations.length, 'required owned consumption metadata');
  const consumed = new Set();
  for (const item of audit.RequiredConsumption) {
    const identity = `${item.Prior?.Actor}:${item.Prior?.Effect}:${item.Prior?.SourceKey}`;
    check(!consumed.has(identity) && item.Frame?.Opcode === 28356 && item.Native?.Actor === actor
      && item.Native.Effect === item.Prior?.Effect && item.Native.SourceKey === item.Prior.SourceKey
      && item.Native.SourceKey === capability.NativeSourceKey
      && audit.Simulation.Operations.some(operation => operation.Kind === 'remove-all' && operation.Effect === item.Native.Effect),
    'exact independent owned source removal');
    consumed.add(identity);
  }
  for (const name of ['EquipmentBefore', 'EquipmentAfter']) {
    const item = catalog.Execution[name], equipment = (await read(item)).value;
    check(equipment.Passed === true && equipment.ReadOnly === true && equipment.Retained === true
      && equipment.NativeSessionOpened === false && equipment.ArchiveConfirmed === true
      && equipment.Identity?.Id === actor && equipment.Identity.ClassId === row.ClassMask
      && same(audit.Equipment?.[name === 'EquipmentBefore' ? 'Before' : 'After'], item), 'actual retained equipment source metadata');
  }
  check(same(audit.Release, docs.Release) && docs.Release.Confirmed === true && docs.Release.Retained === true
    && docs.Release.Owner?.OwnerPresent === false && docs.Release.Owner.LeaseUntilUtcMs === 0
    && docs.Admission.Before?.OwnerPresent === false && docs.Admission.After?.OwnerPresent === true
    && docs.Release.Owner.OwnerEpoch === docs.Admission.After.OwnerEpoch
    && docs.Admission.After.OwnerEpoch === docs.Admission.Before.OwnerEpoch + 1, 'exact retained Confirmed epoch');
  check(viewRow?.Key === q.Key && viewRow.ClassMask === row.ClassMask && viewRow.BranchValue === row.Branch
    && viewRow.SkillId === row.SkillId && viewRow.Branch === (row.Branch === 0 ? '左' : '右')
    && viewRow.Profession === next.Summary.find(summary => summary.ClassMask === row.ClassMask)?.Profession
    && ['Status', 'Counted', 'EffectStatus', 'Issue', 'VerifiedAt'].every(name => same(viewRow[name], row[name]))
    && viewRow.EvidenceBatch === row.Batch, 'final view differs from independently reviewed row');
}

/** Metadata only: no native request, Python worker, build, or evidence replay. */
export async function verifyLinkedSelfEffectSourceView({ next, proof, ledgerInput, workspaceFile }) {
  const files = new Map(), fileHashes = new Map();
  const read = item => {
    checkedBinding(item, 'workspace file');
    check(!fileHashes.has(item.Path) || fileHashes.get(item.Path) === item.Sha256, 'same file has conflicting hash bindings');
    fileHashes.set(item.Path, item.Sha256);
    const key = `${item.Path}:${item.Sha256}`;
    if (!files.has(key)) files.set(key, workspaceFile(item));
    return files.get(key);
  };
  const records = await savedRecords(ledgerInput.value, proof, read);
  const latest = new Map(records.map(row => [keyOf(row), row]));
  const typed = new Map([...latest].filter(([, row]) => row.ReviewKind === KIND));
  const declaration = next[FIELD] ?? null;
  if (!declaration) {
    check(proof.Kind !== OUTER && !proof.LinkedSelfEffectStage && !proof[FIELD] && typed.size === 0
      && !(next.CurrentQualification ?? []).some(row => row.Status === QUALIFIED), 'orphan linked self-effect source scope');
    return null;
  }
  check(next.SourcePolicy && proof.SchemaVersion === 1 && proof.Kind === OUTER, 'explicit source outer/tail');
  exactKeys(declaration, ['SchemaVersion', 'Kind', 'PolicyVersion', 'Implementation', 'TailPolicy', 'Qualifications', 'Boundary'], 'declaration');
  check(declaration.SchemaVersion === 1 && declaration.Kind === DECLARATION && declaration.PolicyVersion === VERSION
    && same(declaration, proof.LinkedSelfEffectStage) && same(declaration, proof[FIELD])
    && typeof declaration.Boundary === 'string' && declaration.Boundary.length > 0, 'three exact linked declarations');
  const tail = binding(next.SourcePolicy);
  check(same(declaration.TailPolicy, tail) && same(ledgerInput.value.CurrentSourcePolicy, tail), 'unchanged configured tail');
  check(declaration.Implementation?.Path === `work/tmp/linked-self-effect-source-qualifiers/${declaration.Implementation?.Sha256}/skill_release_linked_self_effect.py`, 'frozen source implementation path');
  await read(declaration.Implementation);
  const policy = (await read(declaration.TailPolicy)).value;
  const current = (await read(policy.CurrentExport)).value;
  const qualifications = unique(declaration.Qualifications, row => row.Key, 'linked self-effect qualifications');
  check(qualifications.size > 0 && same(sorted(qualifications.keys()), sorted(typed.keys())), 'latest typed source scope');
  const skills = unique(next.Skills, row => row.Key, 'view skills');
  const projection = priorLayer(next, proof, qualifications, skills);
  for (const [key, qualification] of qualifications) {
    exactKeys(qualification, ['Key', 'Status', 'SourceSnapshot', 'NativeReview', 'Catalog', 'ParentReview',
      'ParentSkill', 'ChildPermanentRegistration', 'ParentQualification', 'PriorQualification', 'Boundary'], 'qualification');
    check(qualification.Status === QUALIFIED && qualification.ChildPermanentRegistration === 0, 'exact temporary child source');
    await assertReviewMetadata({ next, proof, declaration, qualification, row: typed.get(key),
      viewRow: skills.get(key), read, current });
  }
  const modulePath = fileURLToPath(import.meta.url), root = path.resolve(path.dirname(modulePath), '../..');
  const verifier = { Path: path.relative(root, modulePath).split(path.sep).join('/'), Sha256: hash(await readFile(modulePath)) };
  return { PriorView: projection.PriorView, PriorProof: projection.PriorProof, PriorSummary: projection.PriorSummary,
    Report: { Policy: declaration, QualifiedKeys: [...qualifications.keys()], RestoredKeys: projection.RestoredKeys,
      NativeReviews: [...qualifications.values()].map(row => row.NativeReview), Verifier: verifier,
      LatestTypedRecordScopeExact: true, OriginalSingleReviewsAndEvidenceExact: true,
      ExistingSourceStagesExact: true, PriorViewAndSummaryReconstructed: true,
      PriorViewIsInMemoryProjection: true, NoGameplayReplay: true } };
}
