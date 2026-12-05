import fs from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { createRequire } from 'node:module';
import crypto from 'node:crypto';
import { verifyPairedMarkerSourceView } from './skill_release_paired_marker_export_proof.mjs';
import { verifyResonanceOrderedNoteSourceView } from './skill_release_resonance_ordered_note_export_proof.mjs';
import { verifyLinkedSelfEffectSourceView } from './skill_release_linked_self_effect_export_proof.mjs';
import { verifyAutoPreparationSourceRecords } from './skill_release_auto_preparation_export_proof.mjs';

// Run with the bundled Node runtime, from work/artifacts/skill-release-acceptance.
// The first authoring operation must be preceded by the skill's one-time marker.
const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '../..');
const inputPath = path.resolve(root, process.argv[2] ?? 'work/exports/skill-release-acceptance/current-view.json');
const workDir = path.join(root, 'work/artifacts/skill-release-acceptance');
const outputDir = path.join(root, 'work/outputs/01a14ae8-936b-7f71-8176-3718af8d53ed');
const outputPath = path.join(outputDir, '职业技能释放验收.xlsx');
// IMPORT and EDIT_EXISTING edit the verified saved workbook instead of rebuilding it.
const mode = (process.env.HXSY_ACCEPTANCE_MODE ?? 'CREATE').toUpperCase();
if (!['CREATE', 'IMPORT', 'EDIT_EXISTING', 'EXTEND_SOURCES', 'REQUALIFY_SOURCES', 'CURRENT_SOURCE_POLICY', 'SELECTOR_SOURCE_POLICY', 'ACTUAL_LEVEL_SOURCE_POLICY', 'SURVEY_COLUMNS'].includes(mode)) throw new Error(`Unsupported acceptance mode: ${mode}`);
const surveyOnly = mode === 'SURVEY_COLUMNS';
if (surveyOnly && process.env.HXSY_ACCEPTANCE_WATCH === '1') throw new Error('Survey observations use explicit immutable snapshots, not the acceptance watch loop');
const editExisting = mode !== 'CREATE';
const extendSources = mode === 'EXTEND_SOURCES';
const requalifySources = mode === 'REQUALIFY_SOURCES';
const migrateCurrentPolicy = mode === 'CURRENT_SOURCE_POLICY';
const migrateSelectorPolicy = mode === 'SELECTOR_SOURCE_POLICY';
const migrateActualLevelPolicy = mode === 'ACTUAL_LEVEL_SOURCE_POLICY';
async function requireFreshCreateTarget() {
  if (editExisting) return;
  try { await fs.access(outputPath); }
  catch (error) { if (error.code === 'ENOENT') return; throw error; }
  throw new Error('CREATE requires a new absent output target; import the existing saved workbook through its explicit mode');
}
await requireFreshCreateTarget();
const importPath = path.resolve(root, process.env.HXSY_ACCEPTANCE_IMPORT_XLSX ?? outputPath);
const proofPath = path.resolve(root, process.env.HXSY_ACCEPTANCE_IMPORT_PROOF ?? path.join(workDir, 'export-proof.json'));
const snapshotPath = path.join(workDir, 'export-view.json');
const baselinePath = path.resolve(root, process.env.HXSY_ACCEPTANCE_BASELINE_VIEW ?? snapshotPath);
const require = createRequire(path.join(workDir, 'runtime-loader.cjs'));
const { FileBlob, Workbook, SpreadsheetFile } = await import(pathToFileURL(require.resolve('@oai/artifact-tool')).href);
let inputBytes = await fs.readFile(inputPath);
let view = JSON.parse(inputBytes.toString('utf8').replace(/^\uFEFF/, ''));
const statuses = ['已通过', '失败', '待验', '待复验', '专项验证', '来源待核', '被替换', '选择入口', '不适用'];
const inputStatuses = new Set(['已通过', '失败', '待验', '待复验']);
const sha256 = bytes => crypto.createHash('sha256').update(bytes).digest('hex');
const executedExporterSha256 = sha256(await fs.readFile(fileURLToPath(import.meta.url)));
const parseJson = bytes => JSON.parse(bytes.toString('utf8').replace(/^\uFEFF/, ''));
const independent = (profession, data = view) => {
  const rows = data.Skills.filter(row => row.Profession === profession);
  const counted = rows.filter(row => row.Counted);
  return {
    InputContexts: counted.length,
    Passed: counted.filter(row => row.Status === '已通过').length,
    Failed: counted.filter(row => row.Status === '失败').length,
    Pending: counted.filter(row => row.Status === '待验' || row.Status === '待复验').length,
    Special: rows.filter(row => row.Status === '专项验证').length,
    Unresolved: rows.filter(row => row.Status === '来源待核').length,
  };
};
function validateView(data) {
  if (!Array.isArray(data.Summary) || data.Summary.length !== 21 || !Array.isArray(data.Skills) || !Array.isArray(data.Sources)) {
    throw new Error('Expected 21 professions and the Skills/Sources arrays.');
  }
  const professions = new Set(data.Summary.map(row => row.Profession));
  if (professions.size !== 21) throw new Error('Profession summary keys are not unique.');
  const keys = new Set();
  for (const row of data.Skills) {
    if (!professions.has(row.Profession) || !row.Key || keys.has(row.Key)) throw new Error(`Invalid or duplicate skill context key: ${row.Key}`);
    keys.add(row.Key);
    if (!statuses.includes(row.Status) || typeof row.Counted !== 'boolean') throw new Error(`Invalid status/count scope: ${row.Key}`);
    if (row.Counted && !inputStatuses.has(row.Status)) throw new Error(`Special or unresolved context entered the direct-input denominator: ${row.Key}`);
    if (/[A-Za-z]:[\\/]|^\\\\|^\//.test(String(row.EvidenceBatch ?? ''))) throw new Error(`Evidence must use a batch label: ${row.Key}`);
  }
  for (const row of data.Summary) {
    const expected = independent(row.Profession, data);
    for (const key of Object.keys(expected)) {
      if (Number(row[key]) !== expected[key]) throw new Error(`Input summary differs from detail: ${row.Profession}/${key}`);
    }
  }
}
validateView(view);
if (!editExisting && ('SelectorPreparationSourcePolicy' in view || 'SelectorPreparationQualifications' in view || 'ActualLevelSourcePolicy' in view || 'ActualLevelQualifications' in view || 'PairedMarkerChoiceSourcePolicy' in view || 'ResonanceOrderedNoteSourcePolicy' in view || 'LinkedSelfEffectQualificationPolicy' in view)) throw new Error('CREATE cannot bypass an explicit saved source migration');
const sourceIdentity = data => ({
  GameSha256: data.GameSha256, PackageIndexSha256: data.PackageIndexSha256,
  InventorySource: data.InventorySource, InventorySha256: data.InventorySha256,
  Summary: data.Summary.map(row => [row.Profession, row.ClassMask, row.TotalSkillRows]),
  Skills: data.Skills.map(row => [row.Key, row.Profession, row.ClassMask, row.Branch, row.BranchValue, row.SkillId, row.Name]),
  Sources: data.Sources,
});
function requireSameSources(next, previous) {
  validateView(next);
  if (JSON.stringify(sourceIdentity(next)) !== JSON.stringify(sourceIdentity(previous))) throw new Error('Refresh source identities or context keys changed');
}
async function verifyInventory(data) {
  if (typeof data.InventorySource !== 'string' || !data.InventorySource || path.isAbsolute(data.InventorySource)) throw new Error('Expected a workspace-relative inventory source');
  const inventoryPath = path.resolve(root, data.InventorySource);
  const relative = path.relative(root, inventoryPath);
  if (relative === '..' || relative.startsWith(`..${path.sep}`) || path.isAbsolute(relative)) throw new Error('Inventory source leaves workspace');
  const bytes = await fs.readFile(inventoryPath);
  if (sha256(bytes) !== String(data.InventorySha256).toLowerCase()) throw new Error('Inventory source hash changed');
  const inventory = parseJson(bytes);
  if (inventory.GameSha256 !== data.GameSha256 || inventory.PackageIndexSha256 !== data.PackageIndexSha256) throw new Error('Inventory client/resource identity differs');
  return inventory;
}

async function verifySourceExtension(next, previous) {
  validateView(next);
  if (process.env.HXSY_ACCEPTANCE_WATCH === '1') throw new Error('Source extension is a separate saved migration, never a WATCH refresh');
  const proof = process.env.HXSY_ACCEPTANCE_EXTENSION_PROOF;
  if (!proof) throw new Error('An explicit fresh source-extension proof path is required');
  try { await fs.access(path.resolve(root, proof)); throw new Error('Preserve the previous source-extension proof'); }
  catch (error) { if (error.code !== 'ENOENT') throw error; }
  const oldInventory = await verifyInventory(previous);
  const newInventory = await verifyInventory(next);
  if (JSON.stringify(oldInventory.Classes) !== JSON.stringify(newInventory.Classes)) throw new Error('Source extension must preserve all original class definitions');
  for (const field of ['GameSha256', 'PackageIndexSha256', 'Sources']) {
    if (JSON.stringify(next[field]) !== JSON.stringify(previous[field])) throw new Error(`Source extension changed existing ${field}`);
  }
  if (JSON.stringify(next.Summary.map(r => [r.Profession,r.ClassMask,r.TotalSkillRows])) !== JSON.stringify(previous.Summary.map(r => [r.Profession,r.ClassMask,r.TotalSkillRows]))) throw new Error('Source extension changed original summary identities or raw source counts');
  if (next.Skills.length <= previous.Skills.length) throw new Error('Source extension must append legal contexts');
  for (let i = 0; i < previous.Skills.length; i++) {
    if (JSON.stringify(next.Skills[i]) !== JSON.stringify(previous.Skills[i])) throw new Error(`Source extension modified or reordered old context: ${previous.Skills[i].Key}`);
  }
  const legal = new Map((newInventory.LinkedContexts ?? []).map(row => [row.Key, row]));
  const additions = next.Skills.slice(previous.Skills.length);
  for (const row of additions) {
    const origin = legal.get(row.Key);
    if (!origin || origin.OwnerClassMask !== row.ClassMask || origin.Branch !== row.BranchValue || origin.ChildSkillId !== row.SkillId || origin.DirectInput !== false || !origin.Sources?.length) throw new Error(`New context lacks its exact legal branch provenance: ${row.Key}`);
    if (row.Status === '已通过' || row.EvidenceBatch || row.VerifiedAt) throw new Error('Source extension cannot invent passed evidence');
  }
  return { ProofPath: path.resolve(root, proof), BeforeContexts: previous.Skills.length, AfterContexts: next.Skills.length,
    AddedKeys: additions.map(row => row.Key), PreviousInventorySha256: previous.InventorySha256,
    CurrentInventorySha256: next.InventorySha256, OriginalContextsAndSourcesUnchanged: true };
}

async function verifySourceQualification(next, previous) {
  validateView(next);
  if (process.env.HXSY_ACCEPTANCE_WATCH === '1') throw new Error('Source qualification is a separate explicit migration');
  const input = process.env.HXSY_ACCEPTANCE_QUALIFICATION_INPUT;
  const output = process.env.HXSY_ACCEPTANCE_QUALIFICATION_PROOF;
  if (!input || !output) throw new Error('Source qualification requires its exact input proof and a fresh saved migration proof');
  const underWorkspace = value => {
    const full = path.resolve(root, value);
    const relative = path.relative(root, full);
    if (relative === '..' || relative.startsWith(`..${path.sep}`) || path.isAbsolute(relative)) throw new Error('Qualification proof leaves workspace');
    return full;
  };
  const outputPath = underWorkspace(output);
  const outputRelative = path.relative(path.join(root, 'work'), outputPath);
  if (outputRelative === '..' || outputRelative.startsWith(`..${path.sep}`) || path.isAbsolute(outputRelative)) throw new Error('Qualification saved proof must remain under work');
  try { await fs.access(outputPath); throw new Error('Preserve prior qualification migration proof'); }
  catch (error) { if (error.code !== 'ENOENT') throw error; }
  const inputPath = underWorkspace(input);
  const qualificationBytes = await fs.readFile(inputPath);
  const proof = parseJson(qualificationBytes);
  if (proof.SchemaVersion !== 1 || proof.Kind !== 'tier-existing-key-qualification') throw new Error('Unqualified qualification proof schema');
  for (const [entry, expected] of [[proof.BaselineView, previousProof.ViewSha256], [proof.PreviousInventory, previous.InventorySha256], [proof.CurrentInventory, next.InventorySha256], [proof.CurrentView, sha256(inputBytes)]]) {
    if (!entry || sha256(await fs.readFile(underWorkspace(entry.Path))) !== String(entry.Sha256).toLowerCase() || String(entry.Sha256).toLowerCase() !== String(expected).toLowerCase()) throw new Error('Qualification proof does not bind its exact view/inventory inputs');
  }
  const oldInventory = await verifyInventory(previous);
  const newInventory = await verifyInventory(next);
  const tierFields = ['TierContextSchemaVersion', 'TierContextSource', 'TierRanges', 'TierRegistrationContexts', 'TierLinkedContexts'];
  const original = { ...newInventory };
  for (const key of tierFields) delete original[key];
  if (JSON.stringify(original) !== JSON.stringify(oldInventory) || newInventory.TierContextSchemaVersion !== 1) throw new Error('Tier derivation changed original classes, sources or linked definitions');
  if (JSON.stringify(next.TierContextSource) !== JSON.stringify(newInventory.TierContextSource)) throw new Error('View tier source differs from inventory');
  for (const field of ['GameSha256', 'PackageIndexSha256', 'Sources']) {
    if (JSON.stringify(next[field]) !== JSON.stringify(previous[field])) throw new Error(`Qualification changed original ${field}`);
  }
  const oldIdentity = sourceIdentity(previous), newIdentity = sourceIdentity(next);
  for (const key of ['InventorySource', 'InventorySha256']) { delete oldIdentity[key]; delete newIdentity[key]; }
  if (JSON.stringify(oldIdentity) !== JSON.stringify(newIdentity) || next.Skills.length !== previous.Skills.length) throw new Error('Qualification changed or appended original identities');
  const changes = next.QualificationChanges;
  if (!Array.isArray(changes) || changes.length === 0 || JSON.stringify(changes) !== JSON.stringify(proof.Changes)) throw new Error('Exact declared qualification changes are required');
  const changed = new Map(changes.map(row => [row.Key, row]));
  if (changed.size !== changes.length) throw new Error('Duplicate qualification change');
  const qualified = [];
  for (let index = 0; index < previous.Skills.length; index++) {
    const before = previous.Skills[index], after = next.Skills[index], change = changed.get(before.Key);
    if (!change) {
      if (JSON.stringify(before) !== JSON.stringify(after)) throw new Error(`Undeclared qualification change: ${before.Key}`);
      continue;
    }
    if (before.Counted || before.Status === '已通过' || JSON.stringify(change.Before) !== JSON.stringify(before) || JSON.stringify(change.After) !== JSON.stringify(after)) throw new Error(`Qualification changed prior counted/passed evidence: ${before.Key}`);
    if (!after.Counted || after.Status !== '待验' || after.EvidenceBatch || after.VerifiedAt || after.Status === '已通过') throw new Error(`Qualification fabricated acceptance: ${before.Key}`);
    const kind = change.Provenance?.Kind;
    const entries = kind === 'tier-registration' ? newInventory.TierRegistrationContexts : kind === 'tier-linked' ? newInventory.TierLinkedContexts : null;
    if (!Array.isArray(entries)) throw new Error(`Qualification family is unknown: ${before.Key}`);
    const sourceContexts = entries.filter(item => Number(item.OwnerClassMask) === Number(after.ClassMask) && Number(item.Branch) === Number(after.BranchValue) && Number(kind === 'tier-linked' ? item.ChildSkillId : item.SkillId) === Number(after.SkillId));
    if (sourceContexts.length === 0 || JSON.stringify(sourceContexts) !== JSON.stringify(change.Provenance.Contexts)) throw new Error(`Qualification lacks exact tier provenance: ${before.Key}`);
    for (const item of sourceContexts) {
      if (!Array.isArray(item.Sources) || item.Sources.length === 0) throw new Error(`Qualification has no ranged origin: ${before.Key}`);
      for (const origin of item.Sources) {
        const range = newInventory.TierRanges.find(value => value.RangeId === origin.RangeId);
        if (!Number.isInteger(origin.FromLevel) || !Number.isInteger(origin.ToLevel) || origin.FromLevel < 1 || origin.ToLevel < origin.FromLevel || origin.ToLevel > 99 || !range || !range.Qualified || range.OwnerClassMask !== item.OwnerClassMask || range.Branch !== item.Branch || range.FromLevel !== origin.FromLevel || range.ToLevel !== origin.ToLevel) throw new Error(`Qualification has invalid level range: ${before.Key}`);
      }
    }
    qualified.push(before.Key);
  }
  if (qualified.length !== changes.length || next.Summary.reduce((n, row) => n + row.Passed, 0) !== previous.Summary.reduce((n, row) => n + row.Passed, 0)) throw new Error('Qualification pass count or key coverage changed');
  return { ProofPath: outputPath, QualificationInputProof: inputPath, QualificationInputSha256: sha256(qualificationBytes),
    QualifiedKeys: qualified, PreviousInventorySha256: previous.InventorySha256, CurrentInventorySha256: next.InventorySha256,
    OriginalContextCount: previous.Skills.length, PreservedPassedCount: previous.Summary.reduce((n, row) => n + row.Passed, 0), NoAddedPassedCount: 0 };
}

async function verifyActualLevelSourceView(next, previous, proof, ledgerInput, workspaceFile) {
  const declaration = next.ActualLevelSourcePolicy ?? null;
  if (!declaration) {
    if (ledgerInput.value.CurrentActualLevelSourcePolicy || proof.ActualLevelSourcePolicy || proof.ActualLevelStage) throw new Error('Configured actual-level source layer cannot be omitted from its saved proof');
    return null;
  }
  const same = (a,b) => JSON.stringify(a) === JSON.stringify(b);
  const {value: policy} = await workspaceFile(declaration);
  const stage = proof.ActualLevelStage;
  if (policy?.SchemaVersion !== 1 || policy.Kind !== 'current-actual-level-registration-policy' || policy.PolicyVersion !== 'actual-character-level-v1'
      || !same(policy.LegacyInventory,{Path:next.InventorySource,Sha256:next.InventorySha256})
      || !same(policy.TailPolicy,{Path:next.SourcePolicy.Path,Sha256:next.SourcePolicy.Sha256})
      || !same(ledgerInput.value.CurrentActualLevelSourcePolicy,declaration) || !same(proof.ActualLevelSourcePolicy,declaration)
      || stage?.SchemaVersion !== 1 || stage.Kind !== 'actual-character-level-source-overlay' || !same(stage.Policy,declaration)
      || !same(stage.Qualifications,next.ActualLevelQualifications)) throw new Error('Actual-level source policy, ledger, qualification stage and saved view differ');
  for (const field of ['LegacyInventory','TailPolicy','BaselineView','ImmutablePoint','QualifierImplementation']) await workspaceFile(policy[field]);
  const loadRecords = async manifest => {
    if (manifest.SchemaVersion !== 2 || !Array.isArray(manifest.RecordFiles)) throw new Error('Actual-level source layer requires the explicit retained shard manifest');
    const records = [];
    for (const entry of manifest.RecordFiles) {
      const file = await workspaceFile({Path:`docs/modules/${entry.Path}`,Sha256:entry.Sha256});
      if (file.bytes.length !== entry.Bytes || !Array.isArray(file.value.Records) || file.value.Records.length !== entry.Count) throw new Error('Bound history shard count or bytes differ');
      records.push(...file.value.Records);
    }
    if (records.length !== manifest.RecordCount) throw new Error('Bound history record total differs');
    return records;
  };
  const records = await loadRecords(ledgerInput.value);
  const prefix = policy.HistoricalPrefix;
  const baselinePoint=(await workspaceFile(policy.ImmutablePoint)).value;
  const baselineRecords=await loadRecords((await workspaceFile(baselinePoint.Ledger)).value);
  // Compare hash-bound frozen records directly. JS number serialization must
  // not impersonate Python's canonical fingerprint (for example 0.0 vs 0).
  if (!Number.isInteger(prefix?.RecordCount) || prefix.RecordCount!==baselinePoint.HistoricalRecords || prefix.RecordCount!==baselineRecords.length
      || prefix.RecordCount>records.length || !/^[0-9a-f]{64}$/.test(prefix.RecordsSha256)
      || !same(records.slice(0,prefix.RecordCount),baselineRecords)) throw new Error('Actual-level source policy historical prefix differs');
  if (!Array.isArray(policy.ApprovedToolsets) || policy.ApprovedToolsets.length === 0) throw new Error('Actual-level source layer has no approved frozen tools');
  for (const tools of policy.ApprovedToolsets) {
    if (!Array.isArray(tools.Sources) || tools.Sources.length === 0 || new Set(tools.Sources.map(v=>v.OriginalSource)).size !== tools.Sources.length) throw new Error('Actual-level frozen dependency closure is empty or repeated');
    const tag = sha256(tools.Sources.slice().sort((a,b)=>a.OriginalSource < b.OriginalSource ? -1 : a.OriginalSource > b.OriginalSource ? 1 : 0).map(v=>`${v.OriginalSource}:${v.Sha256}`).join('\n'));
    if (tag !== tools.ToolsetSha256) throw new Error('Actual-level frozen toolset hash differs');
    for (const source of tools.Sources) await workspaceFile({Path:source.FrozenSource,Sha256:source.Sha256});
    if (!tools.Sources.some(v=>same(policy.QualifierImplementation,{Path:v.FrozenSource,Sha256:v.Sha256}))) throw new Error('Actual-level interpreter is absent from its frozen dependency closure');
  }
  if (!Array.isArray(policy.ApprovedCatalogs) || policy.ApprovedCatalogs.length === 0) throw new Error('Actual-level policy has no approved level catalogs');
  const catalogs = new Map();
  for (const binding of policy.ApprovedCatalogs) {
    const {value: catalog} = await workspaceFile(binding);
    if (catalog?.SchemaVersion !== 1 || catalog.Kind !== 'actual-character-level-registration-source' || !Number.isInteger(catalog.CharacterLevelProbe) || catalog.CharacterLevelProbe <= 0
        || !same(catalog.LegacyInventory,policy.LegacyInventory) || !same(catalog.TailPolicy,policy.TailPolicy)) throw new Error('Actual-level catalog identity differs from its approved source policy');
    const exportInput = await workspaceFile(catalog.CatalogExport), exportProof = await workspaceFile(catalog.CatalogProof);
    const product = await workspaceFile(catalog.RuntimeBuildProof);
    await workspaceFile(catalog.RuntimeSourceManifest); await workspaceFile(catalog.FrozenCore);
    const data=exportInput.value, verification=exportProof.value;
    if (data.ReadOnly !== true || verification.ReadOnly !== true || verification.Completed !== true
        || String(verification.OutputSha256).toLowerCase() !== catalog.CatalogExport.Sha256 || data.CharacterLevelProbe !== catalog.CharacterLevelProbe
        || data.GameSha256 !== next.GameSha256 || data.PackageIndexSha256 !== next.PackageIndexSha256
        || String(data.CoreSha256).toLowerCase() !== catalog.FrozenCore.Sha256
        || String(product.value.Core).toLowerCase() !== catalog.FrozenCore.Sha256
        || String(product.value.SourceManifestSha256).toLowerCase() !== catalog.RuntimeSourceManifest.Sha256
        || String(verification.CoreSha256).toLowerCase() !== String(data.CoreSha256).toLowerCase() || !Array.isArray(data.LevelRanges) || !data.LevelRanges.length) throw new Error('Actual-level export, proof and original runtime Core differ');
    catalogs.set(JSON.stringify(binding),{catalog,data});
  }
  if (!Array.isArray(stage.Qualifications) || !Array.isArray(stage.ExcludedLegacyKeys)) throw new Error('Actual-level stage needs explicit qualifications and legacy scope');
  const qualifications=new Map(stage.Qualifications.map(v=>[v.Key,v]));
  if (qualifications.size !== stage.Qualifications.length || new Set(stage.ExcludedLegacyKeys).size !== stage.ExcludedLegacyKeys.length
      || !same([...qualifications.keys()].sort(),stage.ExcludedLegacyKeys.slice().sort())) throw new Error('Actual-level legacy scope differs from its exact qualified keys');
  const latest=new Map(records.map(row=>[`${row.ClassMask}:${row.Branch}:${row.SkillId}`,row]));
  const kinds=new Set(['typed-actual-level-native-release','typed-actual-level-dedicated-release']);
  const qualifiedRecords=[...latest].filter(([,row])=>kinds.has(row.ReviewKind)&&row.Status==='已通过');
  if (!same(qualifiedRecords.map(([key])=>key).sort(),[...qualifications.keys()].sort())) throw new Error('Actual-level qualifications omit or invent a latest formal review');
  const skills=new Map(next.Skills.map(row=>[row.Key,row]));
  for (const [key,record] of qualifiedRecords) {
    const detail=qualifications.get(key), selectedCatalog=catalogs.get(JSON.stringify(detail.Catalog)), row=skills.get(key);
    if (!selectedCatalog || row?.Status!=='已通过' || row.Counted!==true || record.Counted!==true || detail.ReviewBatch!==record.Batch
        || row.EvidenceBatch!==record.Batch || !['ordinary','dedicated'].includes(detail.RouteKind)
        || (detail.RouteKind==='dedicated') !== (record.ReviewKind==='typed-actual-level-dedicated-release')) throw new Error('Actual-level formal key, reviewed route or revision batch differs');
    const source=(await workspaceFile(detail.SourceSnapshot)).value;
    const review=(await workspaceFile(detail.Review)).value;
    const original=review.Records?.find(v=>v.ClassMask===record.ClassMask&&v.Branch===record.Branch&&v.SkillId===record.SkillId&&v.Batch===record.Batch);
    if(!same(review.ActualLevelSourceContract?.SourceSnapshot,detail.SourceSnapshot) || !same(review.ActualLevelSourceContract?.Catalog,detail.Catalog)) throw new Error('Actual-level row source differs from its single frozen raw review contract');
    const profile=source.Profile, expert=profile?.WeaponExpert, level=expert?.Weapons?.[String(record.ClassMask)]?.[record.Branch]?.Level;
    const ranges=selectedCatalog.data.LevelRanges.filter(v=>v.OwnerClassMask===record.ClassMask&&v.Branch===record.Branch&&v.FromLevel<=level&&level<=v.ToLevel);
    if (!original || original.Status!=='已通过' || original.Counted!==true || original.ReviewKind!==record.ReviewKind
        || profile.ClassMask!==record.ClassMask || expert.SelectedBranch!==record.Branch
        || profile.Level!==detail.ActualCharacterLevel || profile.Level!==selectedCatalog.catalog.CharacterLevelProbe
        || level!==detail.ActualExpertLevel || ranges.length!==1 || ranges[0].RangeId!==detail.RangeId || ranges[0].Qualified!==true
        || typeof detail.NativeBatch!=='string' || record.Batch!==detail.NativeBatch+'-actual-level'+profile.Level+'-'+detail.Catalog.Sha256.slice(0,12)) throw new Error('Actual-level row does not match its original positive review and exact real source profile');
    for(const fact of ['LegalSource','PositiveNativeRegistration','Accepted','ActionOrQualifiedActionlessEffect','FullObservation','NoUnexpectedFailureOrCancellation','ActualConfirmedRelease']) if(original.Facts?.[fact]!==true || record.Facts?.[fact]!==true) throw new Error('Actual-level pass lacks an unchanged native acceptance fact');
  }
  if (migrateActualLevelPolicy) {
    const point=(await workspaceFile(policy.ImmutablePoint)).value;
    const historical=(await workspaceFile(point.Ledger)).value;
    if (point.Kind!=='immutable-per-item-acceptance-point' || !same(point.View,policy.BaselineView) || point.View.Sha256!==previousProof.ViewSha256
        || point.Workbook.Sha256!==previousProof.Sha256 || point.HistoricalRecords!==prefix.RecordCount
        || !same(historical.RecordFiles,ledgerInput.value.RecordFiles) || historical.RecordCount!==ledgerInput.value.RecordCount
        || !same(previous.Skills,next.Skills) || !same(previous.Summary,next.Summary) || qualifications.size!==0) throw new Error('Actual-level source-only migration changed existing results or history');
    await workspaceFile(point.Workbook); await workspaceFile(point.View);
    for(const field of ['SourcePolicy','RoadSourcePolicy','SelectorPreparationSourcePolicy','LinkedContextSource','LinkedContexts','TierContextSource','QualificationChanges']) if(!same(previous[field],next[field])) throw new Error('Actual-level migration changed an established source layer');
  }
  return {Policy:declaration,QualifiedKeys:[...qualifications.keys()],ApprovedCharacterLevels:[...new Set([...catalogs.values()].map(v=>v.catalog.CharacterLevelProbe))]};
}

async function verifyCurrentPolicyView(next, previous) {
  for (const field of ['ResonanceOrderedNoteSourcePolicy', 'LinkedSelfEffectQualificationPolicy']) {
    const before = previous[field] ?? null, after = next[field] ?? null;
    if (after && !next.SourcePolicy) throw new Error('A typed source composition requires its exact existing tail policy');
    const header = value => Object.fromEntries(Object.entries(value).filter(([key]) => !['Qualifications', 'PriorScope'].includes(key)));
    if (before && (!after || JSON.stringify(header(before)) !== JSON.stringify(header(after)))) throw new Error('An established typed source interpreter cannot be silently replaced or removed');
  }
  const beforePaired = previous.PairedMarkerChoiceSourcePolicy ?? null;
  const afterPaired = next.PairedMarkerChoiceSourcePolicy ?? null;
  if (afterPaired && !next.SourcePolicy) throw new Error('A paired-marker source layer requires its exact existing tail policy');
  if (beforePaired) {
    const header = value => Object.fromEntries(Object.entries(value).filter(([key]) => key !== 'Qualifications'));
    if (!afterPaired || JSON.stringify(header(beforePaired)) !== JSON.stringify(header(afterPaired))) throw new Error('An established paired-marker source interpreter or policy cannot be silently changed or removed');
  }
  const beforeActual = previous.ActualLevelSourcePolicy ?? null, afterActual = next.ActualLevelSourcePolicy ?? null;
  if (migrateActualLevelPolicy) {
    if (beforeActual || !afterActual || !previous.SourcePolicy || process.env.HXSY_ACCEPTANCE_WATCH === '1') throw new Error('Actual-level source migration only adds one explicit layer to the saved policies');
  } else if (JSON.stringify(beforeActual) !== JSON.stringify(afterActual)) throw new Error('An established actual-level source layer cannot be silently added, replaced or removed');
  if (!afterActual && 'ActualLevelQualifications' in next) throw new Error('Orphan actual-level qualifications');
  if (previous.RoadSourcePolicy && !next.RoadSourcePolicy) throw new Error('An established Road source policy cannot be silently removed');
  if (previous.RoadSourcePolicy && JSON.stringify(previous.RoadSourcePolicy) !== JSON.stringify(next.RoadSourcePolicy)) throw new Error('An established Road source policy requires an explicit version migration');
  const changed = JSON.stringify(next.SourcePolicy ?? null) !== JSON.stringify(previous.SourcePolicy ?? null);
  const previousSelector = previous.SelectorPreparationSourcePolicy ?? null;
  const nextSelector = next.SelectorPreparationSourcePolicy ?? null;
  const selectorChanged = JSON.stringify(previousSelector) !== JSON.stringify(nextSelector);
  if (nextSelector && !next.SourcePolicy) throw new Error('Selector source layer requires its unchanged exact tail policy');
  if (!nextSelector && 'SelectorPreparationQualifications' in next) throw new Error('Orphan selector qualifications cannot bypass the explicit source layer');
  if (migrateSelectorPolicy) {
    if (previousSelector || !nextSelector || !previous.SourcePolicy || changed || process.env.HXSY_ACCEPTANCE_WATCH === '1') throw new Error('Selector source migration only adds one explicit layer over the exact saved tail/Road policies');
  } else if (selectorChanged) throw new Error('Selector source policy cannot be silently added, replaced or removed');
  if (!next.SourcePolicy) {
    if (previous.SourcePolicy || migrateCurrentPolicy) throw new Error('Current source policy cannot be silently removed');
    return null;
  }
  if (process.env.HXSY_ACCEPTANCE_WATCH === '1') throw new Error('Policy-bound workbook saves require a single operation with its exact qualification proof');
  if (changed && !migrateCurrentPolicy) throw new Error('A changed current-source policy requires its explicit saved migration');
  if (migrateCurrentPolicy && (!changed || previous.SourcePolicy)) throw new Error('This initial policy migration cannot replace an existing policy');
  const workspaceFile = async entry => {
    if (!entry || typeof entry.Path !== 'string' || path.isAbsolute(entry.Path)) throw new Error('Exact relative policy file binding required');
    const full = path.resolve(root, entry.Path), relative = path.relative(root, full);
    if (relative === '..' || relative.startsWith(`..${path.sep}`) || path.isAbsolute(relative)) throw new Error('Policy evidence leaves workspace');
    const bytes = await fs.readFile(full);
    if (sha256(bytes) !== String(entry.Sha256).toLowerCase()) throw new Error('Current policy evidence hash changed');
    return { full, bytes, value: entry.Path.endsWith('.json') ? parseJson(bytes) : null };
  };
  const policy = await workspaceFile(next.SourcePolicy);
  if (policy.value.SchemaVersion !== 1 || policy.value.Kind !== 'current-qualification-source-policy') throw new Error('Unsupported current policy');
  for (const key of ['LegacyInventory', 'CurrentExport', 'CurrentExportProof', 'RuntimeBuildProof', 'RuntimeSourceManifest', 'PolicyImplementation', 'QualifierImplementation', 'BaselineView']) await workspaceFile(policy.value[key]);
  const proofInput = process.env.HXSY_ACCEPTANCE_CURRENT_POLICY_PROOF;
  if (!proofInput) throw new Error('Every policy-bound workbook save requires its exact current qualification proof');
  if (previousSelector && !migrateSelectorPolicy) {
    const previousInput=previousProof.CurrentSourcePolicy?.QualificationInputProof;
    if (typeof previousInput !== 'string' || !previousInput) throw new Error('Configured selector source layer lacks its previously saved proof identity');
    const currentReal=(await fs.realpath(path.resolve(root,proofInput))).toLowerCase();
    const previousReal=(await fs.realpath(path.resolve(root,previousInput))).toLowerCase();
    if (currentReal === previousReal) throw new Error('Every selector policy save requires a new qualification proof path; prior proof cannot be reused');
  }
  const proofBytes = await fs.readFile(path.resolve(root, proofInput));
  let proof = parseJson(proofBytes);
  const expectedPriorProofKind = nextSelector ? 'current-source-policy-overlay-with-selector-preparation' : next.RoadSourcePolicy ? 'current-source-policy-overlay-with-road' : 'current-source-policy-overlay';
  const expectedProofKind = next.LinkedSelfEffectQualificationPolicy ? 'current-source-policy-overlay-with-linked-self-effect'
    : next.ResonanceOrderedNoteSourcePolicy ? 'current-source-policy-overlay-with-resonance-ordered-notes'
    : afterPaired ? 'current-source-policy-overlay-with-paired-marker-choice' : expectedPriorProofKind;
  if (proof.SchemaVersion !== 1 || proof.Kind !== expectedProofKind || JSON.stringify(proof.SourcePolicy) !== JSON.stringify(next.SourcePolicy)
      || proof.CurrentView?.Sha256 !== sha256(inputBytes) || JSON.stringify(proof.CurrentSummary) !== JSON.stringify(next.Summary)
      || JSON.stringify(proof.Changes) !== JSON.stringify(next.SourcePolicyChanges)) throw new Error('Current qualification proof does not bind this exact view/policy');
  await workspaceFile(proof.CurrentView);
  const ledgerInput = await workspaceFile(proof.Ledger);
  const autoPreparationRecords = await verifyAutoPreparationSourceRecords({ next, proof, ledgerInput, workspaceFile });
  const linkedSelfEffectSourcePolicy = await verifyLinkedSelfEffectSourceView({ next, proof, ledgerInput, workspaceFile });
  if (linkedSelfEffectSourcePolicy) { next = linkedSelfEffectSourcePolicy.PriorView; proof = linkedSelfEffectSourcePolicy.PriorProof; }
  const resonanceSourcePolicy = await verifyResonanceOrderedNoteSourceView({ next, proof, ledgerInput, workspaceFile });
  if (resonanceSourcePolicy) { next = resonanceSourcePolicy.PriorView; proof = resonanceSourcePolicy.PriorProof; }
  const pairedSourcePolicy = await verifyPairedMarkerSourceView({ next, proof, ledgerInput, workspaceFile });
  const priorProof = pairedSourcePolicy?.PriorProof ?? proof;
  if (priorProof.Kind !== expectedPriorProofKind) throw new Error('The paired-marker composition must preserve the exact preceding source layer');
  if (Boolean(ledgerInput.value?.CurrentSelectorPreparationPolicy) !== Boolean(nextSelector)) throw new Error('Configured ledger selector source layer and final view must have identical presence');
  let selectorSourcePolicy = null;
  if (nextSelector) {
    const declared = await workspaceFile(nextSelector), selector = declared.value, stage = priorProof.SelectorStage;
    if (selector?.SchemaVersion !== 1 || selector.Kind !== 'current-selector8-variant-source-policy' || selector.PolicyVersion !== 'canonical-selector8-key1-v1'
        || JSON.stringify(selector.Inventory) !== JSON.stringify({ Path: next.InventorySource, Sha256: next.InventorySha256 })
        || JSON.stringify(ledgerInput.value?.CurrentSelectorPreparationPolicy) !== JSON.stringify(nextSelector)
        || JSON.stringify(proof.SelectorPreparationSourcePolicy) !== JSON.stringify(nextSelector)
        || stage?.Kind !== 'selector8-variant-source-overlay' || JSON.stringify(stage.Policy) !== JSON.stringify(nextSelector)
        || JSON.stringify(stage.Qualifications) !== JSON.stringify(next.SelectorPreparationQualifications)
        || JSON.stringify(stage.CurrentSummary) !== JSON.stringify(pairedSourcePolicy?.PriorSummary ?? next.Summary)
        || priorProof.PriorSourceStage?.Kind !== (next.RoadSourcePolicy ? 'current-source-policy-overlay-with-road' : 'current-source-policy-overlay')
        || JSON.stringify(priorProof.PriorSourceStage?.SourcePolicy) !== JSON.stringify(next.SourcePolicy)) throw new Error('Selector source layer does not bind this exact final view, configured ledger and prior policy stages');
    const family = (await workspaceFile(selector.FamilyCatalog)).value;
    const replay = (await workspaceFile(selector.CanonicalFamilyReplay)).value;
    await workspaceFile(selector.Inventory);
    const implementation = await workspaceFile(selector.Implementation);
    if (family?.SchemaVersion !== 1 || family.Kind !== 'current-selector8-preparation-family' || family.ReadOnly !== true || family.StaticOnly !== true
        || family.GameSha256 !== next.GameSha256 || family.PackageIndexSha256 !== next.PackageIndexSha256
        || family.Data?.Diagnostics?.length !== 0 || JSON.stringify(family.Data.Contexts) !== JSON.stringify(selector.Contexts)
        || replay?.Kind !== 'canonical-selector-family-frozen-replay' || replay.Equal !== true
        || JSON.stringify(replay.OriginalCatalog) !== JSON.stringify(selector.FamilyCatalog)) throw new Error('Selector layer requires complete canonical family nominations and their exact frozen replay');
    await workspaceFile(replay.ReplayedCatalog);
    await workspaceFile(replay.FrozenExporter);
    const tools = selector.ReviewTools;
    const toolNames = ['export_selector_preparation_acceptance_catalog.ps1', 'review_dedicated_skill_release.py', 'skill_release_selector_preparation.py', 'skill_release_tiers.py'];
    if (!Array.isArray(tools?.Sources) || tools.Sources.length !== toolNames.length
        || JSON.stringify(tools.Sources.map(v => path.basename(v.OriginalSource)).sort()) !== JSON.stringify(toolNames)) throw new Error('Incomplete selector frozen dependency closure');
    const computedTag = sha256(tools.Sources.slice().sort((a,b) => a.OriginalSource < b.OriginalSource ? -1 : a.OriginalSource > b.OriginalSource ? 1 : 0).map(v => `${v.OriginalSource}:${v.Sha256}`).join('\n'));
    if (computedTag !== tools.ToolsetSha256) throw new Error('Selector frozen capability hash differs');
    for (const entry of tools.Sources) {
      await workspaceFile({ Path: entry.FrozenSource, Sha256: entry.Sha256 });
      if (entry.FrozenSource !== `work/tmp/selector-preparation-review-tools/${computedTag}/${path.basename(entry.OriginalSource)}`) throw new Error('Selector dependency leaves its exact frozen package');
    }
    const interpreter = tools.Sources.find(v => path.basename(v.OriginalSource) === 'skill_release_selector_preparation.py');
    const exporter = tools.Sources.find(v => path.basename(v.OriginalSource) === 'export_selector_preparation_acceptance_catalog.ps1');
    if (JSON.stringify(selector.Implementation) !== JSON.stringify({ Path: interpreter.FrozenSource, Sha256: interpreter.Sha256 })
        || family.HelperSha256 !== exporter.Sha256 || JSON.stringify(replay.FrozenExporter) !== JSON.stringify({ Path: exporter.FrozenSource, Sha256: exporter.Sha256 })) throw new Error('Selector source interpreter/exporter binding differs');
    const tier = (await workspaceFile(family.Bindings.ExpertContextSource)).value;
    const tierProof = (await workspaceFile(family.Bindings.ExpertContextProof)).value;
    if (tierProof.OutputSha256.toLowerCase() !== family.Bindings.ExpertContextSource.Sha256 || !Array.isArray(tier.LevelRanges) || tier.LevelRanges.length === 0) throw new Error('Selector tier source/proof differs');
    const families = new Map(family.Data.Families.map(v => [v.Normal.Skill, v]));
    if (families.size !== family.Data.Families.length || families.size === 0) throw new Error('Selector families must be complete and unique');
    for (const item of family.Data.Families) {
      const normal = item.Normal, variant = item.Variant;
      const variables = normal.RawFields.slice(79,83).map((text,key) => [key,text]).filter(v => v[1]);
      if (normal.RawFields.length !== 87 || variant.RawFields.length !== 87 || normal.RawFields[31] !== '8'
          || variables.length !== 1 || variables[0][0] !== 1 || variables[0][1].replace(/;$/, '') !== String(variant.Skill)
          || normal.Skill === variant.Skill || normal.WeaponMask !== variant.WeaponMask || normal.FormulaKey !== variant.FormulaKey
          || normal.TargetMode !== variant.TargetMode || item.ProbeOnly !== true) throw new Error('Selector family is not the complete current source-specific key1 family');
    }
    const groups = new Map();
    for (const context of selector.Contexts) {
      const item = families.get(context.ParentSkillId);
      const range = tier.LevelRanges.find(v => v.RangeId === context.RangeId);
      if (!item || context.SourceKind !== 'current-selector8-resource-variant' || context.NominationOnly !== true
          || !Number.isInteger(context.OwnerClassMask) || ![0,1].includes(context.Branch)
          || context.Key !== `${context.OwnerClassMask}:${context.Branch}:${context.VariantSkillId}`
          || item.Normal.WeaponMask !== context.OwnerClassMask || item.Variant.Skill !== context.VariantSkillId
          || !range || range.Qualified !== true || range.OwnerClassMask !== context.OwnerClassMask || range.Branch !== context.Branch
          || range.FromLevel !== context.FromLevel || range.ToLevel !== context.ToLevel
          || !range.EffectiveRegistrationCandidates.includes(context.ParentSkillId)) throw new Error('Selector context has no exact legal current master branch interval');
      if (!groups.has(context.Key)) groups.set(context.Key, []);
      groups.get(context.Key).push(context);
    }
    const keys = [...groups.keys()].sort();
    if (keys.length === 0 || JSON.stringify(keys) !== JSON.stringify(selector.ExistingKeys)) throw new Error('Selector migration must include the exact complete-family existing keys');
    const qualified = new Map(stage.Qualifications.map(v => [v.Key,v]));
    if (qualified.size !== keys.length || qualified.size !== stage.Qualifications.length) throw new Error('Selector final source qualifications are incomplete');
    const skills = new Map(next.Skills.map(v => [v.Key,v]));
    for (const key of keys) {
      const detail = qualified.get(key), row = skills.get(key);
      if (!row || !detail || detail.SourceKind !== 'current-selector8-resource-variant' || JSON.stringify(detail.Contexts) !== JSON.stringify(groups.get(key))
          || row.Counted !== true || row.InputKind !== 'selector8满资源派生变体') throw new Error('Selector final key does not match its declared source qualification');
    }
    const changes = new Map(stage.Changes.map(v => [v.Key,v]));
    if (changes.size !== stage.Changes.length || [...changes.keys()].some(key => !groups.has(key))) throw new Error('Selector changes contain duplicate or unrelated keys');
    for (const [key,change] of changes) if (JSON.stringify(change.After) !== JSON.stringify(skills.get(key))
        || JSON.stringify(change.CurrentQualification) !== JSON.stringify(qualified.get(key))) throw new Error('Selector stage After contradicts final Skills/qualification');
    selectorSourcePolicy = { Policy: nextSelector, QualifiedKeys: keys, FrozenToolset: computedTag };
    if (migrateSelectorPolicy) {
      requireSameSources(next, previous);
      if (JSON.stringify(next.SourcePolicy) !== JSON.stringify(previous.SourcePolicy) || JSON.stringify(next.RoadSourcePolicy) !== JSON.stringify(previous.RoadSourcePolicy)
          || ['LinkedContextSource','LinkedContexts','TierContextSource','QualificationChanges'].some(k => JSON.stringify(next[k]) !== JSON.stringify(previous[k]))
          || selector.BaselineView.Sha256 !== previousProof.ViewSha256) throw new Error('Selector migration changed an old source layer or its exact saved baseline');
      const pointInput = process.env.HXSY_ACCEPTANCE_SELECTOR_BASELINE_POINT;
      if (!pointInput) throw new Error('Selector migration requires the exact retained pre-migration immutable point');
      const pointBytes = await fs.readFile(path.resolve(root,pointInput)), point = parseJson(pointBytes);
      if (point.Kind !== 'immutable-per-item-acceptance-point' || JSON.stringify(point.View) !== JSON.stringify(selector.BaselineView)
          || point.Workbook.Sha256 !== previousProof.Sha256) throw new Error('Selector migration immutable point differs from the saved workbook/view');
      const historical = (await workspaceFile(point.Ledger)).value;
      await workspaceFile(point.View); await workspaceFile(point.Workbook);
      const recordFields = historical.SchemaVersion === 2 ? ['SchemaVersion','RecordCount','RecordFileMaxBytes','RecordFiles'] : ['SchemaVersion','Records'];
      if (recordFields.some(k => JSON.stringify(historical[k]) !== JSON.stringify(ledgerInput.value[k]))) throw new Error('Source-only selector migration changed the existing historical record manifest');
      const beforeRows = new Map(selector.BeforeRows.map(v => [v.Key,v]));
      if (beforeRows.size !== keys.length || changes.size !== keys.length || previous.Skills.length !== next.Skills.length) throw new Error('Selector migration needs every existing nomination key exactly once');
      for (let i=0;i<previous.Skills.length;i++) {
        const before = previous.Skills[i], after = next.Skills[i];
        if (before.Key !== after.Key) throw new Error('Selector migration reordered a context key');
        if (!groups.has(before.Key)) {
          if (JSON.stringify(before) !== JSON.stringify(after)) throw new Error(`Selector migration changed an unmentioned row: ${before.Key}`);
          continue;
        }
        const change=changes.get(before.Key);
        if (JSON.stringify(beforeRows.get(before.Key)) !== JSON.stringify(before) || JSON.stringify(change.Before) !== JSON.stringify(before)
            || before.Counted !== false || before.Status === '已通过' || after.Counted !== true || after.Status !== '待验'
            || after.EffectStatus !== '待验' || after.EvidenceBatch || after.VerifiedAt) throw new Error('Selector source nomination must begin pending without a native result');
      }
      const sum=(data,key) => data.Summary.reduce((n,r) => n+r[key],0);
      if (sum(next,'InputContexts') !== sum(previous,'InputContexts')+keys.length || sum(next,'Passed') !== sum(previous,'Passed')
          || sum(next,'Failed') !== sum(previous,'Failed') || sum(next,'Pending') !== sum(previous,'Pending')+keys.length) throw new Error('Selector source migration fabricated or lost progress');
      const savedOutput=process.env.HXSY_ACCEPTANCE_SELECTOR_POLICY_SAVED_PROOF;
      if (!savedOutput) throw new Error('A fresh saved selector-source migration proof is required');
      const destination=path.resolve(root,savedOutput), relative=path.relative(path.join(root,'work'),destination);
      if (relative === '..' || relative.startsWith(`..${path.sep}`) || path.isAbsolute(relative)) throw new Error('Saved selector migration proof must stay under work');
      try { await fs.access(destination); throw new Error('Preserve prior selector source migration proof'); }
      catch(error) { if(error.code !== 'ENOENT') throw error; }
      selectorSourcePolicy.Migration={ProofPath:destination, BaselinePoint:{Path:pointInput,Sha256:sha256(pointBytes)},
        ChangedKeys:keys, AddedPassedCount:0, PreservedHistoricalRecords:point.HistoricalRecords,
        PreservedPassedCount:sum(previous,'Passed')};
    }
  }
  let roadSourcePolicy = null;
  if (next.RoadSourcePolicy) {
    if (migrateCurrentPolicy) throw new Error('Road qualification requires the existing saved tail policy');
    const roadInput = await workspaceFile(next.RoadSourcePolicy), road = roadInput.value;
    const tailBinding = { Path: next.SourcePolicy.Path, Sha256: next.SourcePolicy.Sha256 };
    const roadBinding = { Path: next.RoadSourcePolicy.Path, Sha256: next.RoadSourcePolicy.Sha256 };
    if (road?.SchemaVersion !== 1 || road.Kind !== 'current-saved-road-registration-policy' || road.PolicyVersion !== 'saved-road-registration-v1'
        || JSON.stringify(road.TailPolicy) !== JSON.stringify(tailBinding)
        || JSON.stringify(next.RoadSourcePolicy.TailPolicy) !== JSON.stringify(tailBinding)
        || JSON.stringify(next.RoadSourcePolicy.QualifierImplementation) !== JSON.stringify(road.QualifierImplementation)
        || JSON.stringify(ledgerInput.value?.CurrentRoadSourcePolicy) !== JSON.stringify(roadBinding)
        || JSON.stringify(proof.RoadSourcePolicy) !== JSON.stringify(next.RoadSourcePolicy)
        || proof.RoadStage?.Kind !== 'independent-road-current-source-overlay'
        || JSON.stringify(proof.RoadStage.RoadSourcePolicy) !== JSON.stringify(next.RoadSourcePolicy)
        || JSON.stringify(proof.RoadStage.HistoricalPrefix) !== JSON.stringify(road.HistoricalPrefix)
        || JSON.stringify(proof.RoadStage.Changes) !== JSON.stringify(next.RoadSourcePolicyChanges)
        || JSON.stringify(proof.TailStage?.SourcePolicy) !== JSON.stringify(next.SourcePolicy)) throw new Error('Road qualification is not bound to this exact retained ledger, source policy and final view');
    for (const key of ['LegacyInventory', 'TailPolicy', 'QualifierImplementation']) await workspaceFile(road[key]);
    if (!Array.isArray(road.ApprovedToolsets) || road.ApprovedToolsets.length === 0) throw new Error('Road qualification lacks its explicit frozen capability');
    for (const tools of road.ApprovedToolsets) for (const source of tools.Sources) await workspaceFile({ Path: source.FrozenSource, Sha256: source.Sha256 });
    const skills = new Map(next.Skills.map(row => [row.Key, row]));
    const changes = proof.RoadStage.Changes;
    if (!Array.isArray(changes) || new Set(changes.map(row => row.Key)).size !== changes.length) throw new Error('Road changes require unique exact context keys');
    for (const change of changes) {
      if (JSON.stringify(change.After) !== JSON.stringify(skills.get(change.Key))
          || change.Before.Counted !== true || change.After.Counted !== true
          || change.Before.Status !== '待复验' || change.After.Status !== '已通过'
          || change.CurrentQualification?.Status !== 'qualified-current-road-source') throw new Error('Road qualification cannot invent or hide a release result');
    }
    roadSourcePolicy = { Policy: next.RoadSourcePolicy, QualifiedKeys: changes.map(row => row.Key) };
  }
  const actualLevelSourcePolicy = await verifyActualLevelSourceView(next, previous, proof, ledgerInput, workspaceFile);
  if (!migrateCurrentPolicy) return { Policy: next.SourcePolicy, QualificationInputProof: proofInput, QualificationInputSha256: sha256(proofBytes), ...(roadSourcePolicy ? { RoadSourcePolicy: roadSourcePolicy } : {}), ...(selectorSourcePolicy ? { SelectorSourcePolicy: selectorSourcePolicy } : {}), ...(actualLevelSourcePolicy ? { ActualLevelSourcePolicy: actualLevelSourcePolicy } : {}), ...(pairedSourcePolicy ? { PairedMarkerChoiceSourcePolicy: pairedSourcePolicy.Report } : {}), ...(resonanceSourcePolicy ? { ResonanceOrderedNoteSourcePolicy: resonanceSourcePolicy.Report } : {}), ...(linkedSelfEffectSourcePolicy ? { LinkedSelfEffectQualificationPolicy: linkedSelfEffectSourcePolicy.Report } : {}), ...(autoPreparationRecords ? { OrdinaryAutoPreparationRecords: autoPreparationRecords } : {}) };
  if (process.env.HXSY_ACCEPTANCE_WATCH === '1') throw new Error('Policy migration must be an explicit saved operation');
  requireSameSources(next, previous);
  if (policy.value.BaselineView.Sha256 !== previousProof.ViewSha256 || JSON.stringify(proof.HistoricalSummary) !== JSON.stringify(previous.Summary)) throw new Error('Policy migration baseline is not the exact saved historical view');
  const changes = new Map(proof.Changes.map(row => [row.Key, row]));
  if (changes.size !== proof.Changes.length || changes.size === 0) throw new Error('Exact unique policy changes required');
  const invalidated = [];
  for (let i = 0; i < previous.Skills.length; i++) {
    const before = previous.Skills[i], after = next.Skills[i], change = changes.get(before.Key);
    if (!change) {
      if (JSON.stringify(before) !== JSON.stringify(after)) throw new Error(`Undeclared current-policy change: ${before.Key}`);
      continue;
    }
    if (JSON.stringify(change.Before) !== JSON.stringify(before) || JSON.stringify(change.After) !== JSON.stringify(after)
        || before.Counted !== after.Counted || ['EvidenceBatch', 'VerifiedAt', 'InputKind'].some(key => before[key] !== after[key])) throw new Error('Current policy cannot alter native history or counting scope');
    if (before.Status === '已通过') {
      if (after.Status !== '待复验' || change.CurrentQualification?.Status !== 'requires-source-requalification') throw new Error('Policy migration can only withdraw an unsupported current qualification');
      invalidated.push(before.Key);
    } else if (before.Status !== after.Status || before.EffectStatus !== after.EffectStatus) throw new Error('Policy migration cannot fabricate an attempted pass or failure');
  }
  if (next.Summary.reduce((n, row) => n + row.InputContexts, 0) !== previous.Summary.reduce((n, row) => n + row.InputContexts, 0)
      || next.Summary.reduce((n, row) => n + row.Passed, 0) !== previous.Summary.reduce((n, row) => n + row.Passed, 0) - invalidated.length) throw new Error('Policy migration changed the denominator or fabricated progress');
  const output = process.env.HXSY_ACCEPTANCE_SOURCE_POLICY_SAVED_PROOF;
  if (!output) throw new Error('A fresh saved current-policy migration proof is required');
  const outputPath = path.resolve(root, output), relative = path.relative(path.join(root, 'work'), outputPath);
  if (relative === '..' || relative.startsWith(`..${path.sep}`) || path.isAbsolute(relative)) throw new Error('Saved policy migration proof must stay under work');
  try { await fs.access(outputPath); throw new Error('Preserve prior current-policy migration proof'); }
  catch (error) { if (error.code !== 'ENOENT') throw error; }
  return { ProofPath: outputPath, Policy: next.SourcePolicy, QualificationInputProof: proofInput,
    QualificationInputSha256: sha256(proofBytes), InvalidatedCurrentPassedKeys: invalidated,
    ChangedKeys: [...changes.keys()], HistoricalNativeRecordsRetained: true, CountedScopeUnchanged: true };
}

let previousProof = null;
let baseline = null;
let importedFrom = null;
let changedRows = 0;
let refittedRows = 0;
let sourceExtension = null;
let sourceQualification = null;
let currentSourcePolicy = null;
let surveyColumns = null;
let surveyRows = null;
let surveyProofInputHash = null;
let surveyLedgerHash = null;
let workbook;
if (editExisting) {
  previousProof = parseJson(await fs.readFile(proofPath));
  const original = await fs.readFile(importPath);
  if (sha256(original) !== String(previousProof.Sha256).toLowerCase()) throw new Error('Saved workbook differs from its export proof');
  let baselineBytes;
  try { baselineBytes = await fs.readFile(baselinePath); }
  catch (error) {
    if (error.code !== 'ENOENT') throw error;
    if (sha256(inputBytes) !== String(previousProof.ViewSha256).toLowerCase()) {
      throw new Error('Legacy import needs HXSY_ACCEPTANCE_BASELINE_VIEW matching the saved proof, or start the import/watch before changing current-view');
    }
    baselineBytes = inputBytes;
  }
  if (sha256(baselineBytes) !== String(previousProof.ViewSha256).toLowerCase()) throw new Error('Saved baseline view differs from export proof');
  baseline = parseJson(baselineBytes);
  validateView(baseline);
  if (extendSources) sourceExtension = await verifySourceExtension(view, baseline);
  else if (requalifySources) sourceQualification = await verifySourceQualification(view, baseline);
  else requireSameSources(view, baseline);
  if (surveyOnly) {
    if (sha256(inputBytes) !== previousProof.ViewSha256 || JSON.stringify(view) !== JSON.stringify(baseline)) throw new Error('Survey-only authoring cannot alter any acceptance view data');
    if (!previousProof.CurrentSourcePolicy) throw new Error('Survey-only authoring needs the existing saved qualification binding');
    currentSourcePolicy = previousProof.CurrentSourcePolicy;
    surveyProofInputHash = sha256(await fs.readFile(proofPath));
    surveyLedgerHash = sha256(await fs.readFile(path.join(root, 'docs/modules/combat-skill-release-acceptance.json')));
  } else currentSourcePolicy = await verifyCurrentPolicyView(view, baseline);
  await verifyInventory(view);
  if (process.env.HXSY_ACCEPTANCE_PREFLIGHT_ONLY === '1') {
    console.log(JSON.stringify({ PreflightOnly: true, Mode: mode,
      QualifiedCount: sourceQualification?.QualifiedKeys.length ?? 0,
      SelectorQualifiedCount: currentSourcePolicy?.SelectorSourcePolicy?.QualifiedKeys.length ?? 0,
      PreservedPassedCount: baseline.Summary.reduce((sum, row) => sum + row.Passed, 0),
      WorkbookBytesUnchanged: true }));
    process.exit(0);
  }
  importedFrom = { Path: importPath, Sha256: sha256(original), ViewSha256: sha256(baselineBytes) };
  workbook = await SpreadsheetFile.importXlsx(await FileBlob.load(importPath));
} else {
  workbook = Workbook.create();
}
const progress = editExisting ? workbook.worksheets.getItem('职业进度') : workbook.worksheets.add('职业进度');
const skillSheet = editExisting ? workbook.worksheets.getItem('技能验收') : workbook.worksheets.add('技能验收');
const sources = editExisting ? workbook.worksheets.getItem('联动来源') : workbook.worksheets.add('联动来源');
const font = 'Microsoft YaHei';
const palette = { ink: '#243447', muted: '#58677B', header: '#243A53', pale: '#F3F6FA', rule: '#D9E1EA' };
const skillFirst = 6;
const skillLast = skillFirst + view.Skills.length - 1;
const sourceLast = Math.max(6, 5 + view.Sources.length);
const formulaEnd = 5 + Math.max(5000, Math.ceil(view.Skills.length / 1000) * 1000 + 500);
if (extendSources && formulaEnd !== previousProof.FormulaBoundLastRow) throw new Error('This source migration must remain inside the original formula capacity');
const sr = col => `'技能验收'!$${col}$6:$${col}$${formulaEnd}`;
const count = (profCell, status = null, counted = false) => {
  const parts = [sr('A'), profCell];
  if (status) parts.push(sr('F'), `"${status}"`);
  if (counted) parts.push(sr('K'), '"是"');
  return `COUNTIFS(${parts.join(',')})`;
};
function base(sheet, lastCol, lastRow, title, subtitle) {
  sheet.showGridLines = false;
  const populated = sheet.getRange(`A1:${lastCol}${lastRow}`);
  populated.format.font = { name: font, size: 11, color: palette.ink };
  populated.format.verticalAlignment = 'center';
  populated.format.rowHeight = 23;
  sheet.getRange('A2').values = [[title]];
  sheet.getRange('A2').format.font = { name: font, size: 15, bold: true, color: palette.header };
  sheet.getRange(`A2:${lastCol}2`).format.borders = { bottom: { style: 'thin', color: palette.rule } };
  sheet.getRange('A3').values = [[subtitle]];
  sheet.getRange(`A3:${lastCol}3`).format.font = { name: font, size: 11, color: palette.muted };
  sheet.getRange(`A3:${lastCol}3`).format.rowHeight = 26;
}
function header(sheet, range) {
  sheet.getRange(range).format = {
    fill: palette.header,
    font: { name: font, size: 11, color: '#FFFFFF', bold: true },
    horizontalAlignment: 'center', verticalAlignment: 'center', rowHeight: 29,
    borders: { insideVertical: { style: 'thin', color: '#FFFFFF' } },
  };
}
function columns(sheet, widths, lastRow) {
  for (const [col, width] of Object.entries(widths)) sheet.getRange(`${col}1:${col}${lastRow}`).format.columnWidth = width;
}
function table(sheet, range, name) {
  const result = sheet.tables.add(range, true, name);
  result.style = 'TableStyleMedium2';
  result.showFilterButton = true;
  return result;
}
function timestamp(value) {
  if (!value) return null;
  const parsed = new Date(value);
  if (!Number.isFinite(parsed.valueOf())) throw new Error(`Invalid verification date: ${value}`);
  // Spreadsheet timestamps are local calendar values in Asia/Shanghai.
  return new Date(parsed.valueOf() + 8 * 60 * 60 * 1000);
}
function skillValues(row) {
  return [row.Profession, String(row.Branch ?? ''), String(row.SkillId), row.Name ?? '', row.InputKind ?? '',
    row.Status, row.EffectStatus ?? '', row.Issue ?? '', row.EvidenceBatch ?? '', timestamp(row.VerifiedAt), row.Counted ? '是' : '否', row.Key];
}
function sourceValues(row) {
  return [row.Profession, String(row.SkillId), row.Name ?? '', Number(row.Kind), row.Classification ?? '',
    Array.isArray(row.ParentIds) ? row.ParentIds.join(', ') : String(row.ParentIds ?? ''), row.Issue ?? ''];
}
function verifyCells(actual, expected, label) {
  if (actual.length !== expected.length) throw new Error(`Saved range height differs: ${label}`);
  for (let r = 0; r < expected.length; r++) {
    if (actual[r].length !== expected[r].length) throw new Error(`Saved range width differs: ${label}/${r}`);
    for (let c = 0; c < expected[r].length; c++) {
      const value = actual[r][c];
      const wanted = expected[r][c];
      const date = wanted instanceof Date;
      const matching = date ? value instanceof Date ? value.valueOf() === wanted.valueOf()
        : typeof value === 'number' && Math.abs(value - (wanted.valueOf() / 86400000 + 25569)) < 1e-8
        : String(value ?? '') === String(wanted ?? '');
      if (!matching) throw new Error(`Saved workbook differs from verified baseline: ${label}/${r}/${c}`);
    }
  }
}
const summaryFormulas = data => data.Summary.map((row, index) => {
  const cell = `$A${index + 6}`;
  return [`=${count(cell, null, true)}`, `=${count(cell, '已通过', true)}`, `=${count(cell, '失败', true)}`,
    `=${count(cell, '待验', true)}+${count(cell, '待复验', true)}`, `=${count(cell, '专项验证')}`, `=${count(cell, '来源待核')}`];
});
function verifyFormulas(actual, expected, label) {
  const normalize = matrix => matrix.map(row => row.map(value => String(value ?? '').replace(/^=/, '').replace(/_xlfn\./g, '')));
  verifyCells(normalize(actual), normalize(expected), label);
}
function updateDetailRows(next, previous) {
  const changedRows = [];
  for (let i = 0; i < next.Skills.length; i++) {
    if (JSON.stringify(skillValues(next.Skills[i])) === JSON.stringify(skillValues(previous.Skills[i]))) continue;
    changedRows.push({ row: i + skillFirst, values: skillValues(next.Skills[i]) });
  }
  if (changedRows.length === 0) return 0;
  const first = changedRows.length === 1 ? changedRows[0].row : skillFirst;
  const last = changedRows.length === 1 ? first : skillFirst + next.Skills.length - 1;
  // Every imported value was checked against the immutable baseline above.
  // One complete matrix retains unchanged values and avoids repeated engine
  // recalculation for large reviewed batches. All dates use skillValues.
  skillSheet.getRange(`A${first}:L${last}`).values = changedRows.length === 1
    ? [changedRows[0].values] : next.Skills.map(skillValues);
  const finalColumn = previousProof?.SurveyColumns ? 'R' : 'L';
  skillSheet.getRange(`A${first}:${finalColumn}${last}`).format.autofitRows();
  return changedRows.length;
}

if (editExisting) {
  const expectedNames = ['职业进度', '技能验收', '联动来源'];
  for (let index = 0; index < expectedNames.length; index++) {
    if (workbook.worksheets.getItemAt(index).name !== expectedNames[index]) throw new Error('Saved sheet order or names changed');
  }
  let fourth = null;
  try { fourth = workbook.worksheets.getItemAt(3); } catch { /* No fourth worksheet is expected. */ }
  if (fourth?.name) throw new Error('Expected exactly the original three worksheets');
  const before = await workbook.inspect({ kind: 'workbook,sheet,table', maxChars: 6000, tableMaxRows: 2, tableMaxCols: 4 });
  await fs.writeFile(path.join(workDir, 'import-baseline-inspection.ndjson'), before.ndjson);
  verifyCells(progress.getRange('A6:B26').values, baseline.Summary.map(row => [row.Profession, Number(row.TotalSkillRows)]), 'progress identities');
  verifyCells(skillSheet.getRange(`A6:L${5 + baseline.Skills.length}`).values, baseline.Skills.map(skillValues), 'skill identities and baseline values');
  verifyCells(sources.getRange(`A6:G${sourceLast}`).values, baseline.Sources.map(sourceValues), 'source identities');
  verifyFormulas(progress.getRange('C6:H26').formulas, summaryFormulas(baseline), 'progress formulas');
  verifyFormulas(progress.getRange('B28:H28').formulas,
    [['=SUM(B6:B26)', '=SUM(C6:C26)', '=SUM(D6:D26)', '=SUM(E6:E26)', '=SUM(F6:F26)', '=SUM(G6:G26)', '=SUM(H6:H26)']], 'total formulas');
  for (const [sheet, name] of [[skillSheet, 'SkillAcceptance'], [sources, 'SkillSources']]) {
    const tables = sheet.tables.items;
    if (tables.length !== 1 || tables[0].name !== name) throw new Error(`Saved native table changed: ${name}`);
  }
  if (previousProof.SourceIdentitySha256 && previousProof.SourceIdentitySha256 !== sha256(JSON.stringify(sourceIdentity(baseline)))) throw new Error('Saved source identity proof changed');
  if (extendSources) {
    const first = 6 + baseline.Skills.length;
    const added = view.Skills.slice(baseline.Skills.length);
    const range = skillSheet.getRange(`A${first}:L${skillLast}`);
    range.values = added.map(skillValues);
    range.format.font = { name: font, size: 11, color: palette.ink };
    range.format.verticalAlignment = 'center';
    skillSheet.getRange(`C${first}:C${skillLast}`).setNumberFormat('@');
    skillSheet.getRange(`J${first}:J${skillLast}`).setNumberFormat('yyyy-mm-dd hh:mm');
    skillSheet.getRange(`F${first}:F${skillLast}`).dataValidation = { rule: { type: 'list', values: statuses } };
    skillSheet.getRange(`K${first}:K${skillLast}`).dataValidation = { rule: { type: 'list', values: ['是', '否'] } };
    for (const span of [`E${first}:E${skillLast}`, `G${first}:I${skillLast}`, `L${first}:L${skillLast}`]) skillSheet.getRange(span).format.wrapText = true;
    skillSheet.getRange(`F${first}:G${skillLast}`).format.horizontalAlignment = 'center';
    skillSheet.getRange(`K${first}:K${skillLast}`).format.horizontalAlignment = 'center';
    const statusRange = skillSheet.getRange(`F${first}:F${skillLast}`);
    for (const [status, fill, color] of [
      ['已通过', '#E5F2E8', '#1F633A'], ['失败', '#FBE7E5', '#A12622'],
      ['待验', '#FFF3D6', '#7D5800'], ['待复验', '#FFF3D6', '#7D5800'],
      ['专项验证', '#E9EFF8', '#325C91'], ['来源待核', '#F0EAF8', '#68428C'],
      ['被替换', '#EDF0F3', '#576575'], ['选择入口', '#EDF0F3', '#576575'], ['不适用', '#EDF0F3', '#576575'],
    ]) statusRange.conditionalFormats.addCustom(`$F${first}="${status}"`, { fill, font: { color } });
    skillSheet.tables.getItem('SkillAcceptance').resize(`A5:L${skillLast}`);
    range.format.autofitRows();
    changedRows = added.length;
  } else changedRows = updateDetailRows(view, baseline);
  // Refit only the current batch's accepted rows after a prior value-only import.
  if (process.env.HXSY_ACCEPTANCE_REFIT_CURRENT === '1') {
    for (let i = 0; i < view.Skills.length; i++) {
      const row = view.Skills[i];
      if (row.Profession === view.CurrentProfession && row.Status === '已通过') {
        skillSheet.getRange(`A${i + skillFirst}:L${i + skillFirst}`).format.autofitRows();
        refittedRows++;
      }
    }
  }
  const subtitle = `当前职业：${view.CurrentProfession ?? '待选择'}。逐个职业完成木桩释放验收。`;
  if (progress.getRange('A3').values[0][0] !== subtitle) progress.getRange('A3').values = [[subtitle]];
} else {

base(progress, 'H', 31, '职业技能释放验收', `当前职业：${view.CurrentProfession ?? '待选择'}。逐个职业完成木桩释放验收。`);
progress.tabColor = palette.header;
progress.getRange('A5:H5').values = [['职业', '资料技能数', '已纳入验收项', '已通过', '失败', '待验／复验', '专项验证', '来源待核']];
progress.getRange('A6:B26').values = view.Summary.map(row => [row.Profession, Number(row.TotalSkillRows)]);
progress.getRange('C6:H26').formulas = view.Summary.map((row, index) => {
  const cell = `$A${index + 6}`;
  return [
    `=${count(cell, null, true)}`,
    `=${count(cell, '已通过', true)}`,
    `=${count(cell, '失败', true)}`,
    `=${count(cell, '待验', true)}+${count(cell, '待复验', true)}`,
    `=${count(cell, '专项验证')}`,
    `=${count(cell, '来源待核')}`,
  ];
});
progress.getRange('A28').values = [['合计']];
progress.getRange('B28:H28').formulas = [['=SUM(B6:B26)', '=SUM(C6:C26)', '=SUM(D6:D26)', '=SUM(E6:E26)', '=SUM(F6:F26)', '=SUM(G6:G26)', '=SUM(H6:H26)']];
progress.getRange('B6:H28').setNumberFormat('#,##0');
progress.getRange('B6:H28').format.horizontalAlignment = 'right';
progress.getRange('A28:H28').format = { fill: palette.pale, font: { name: font, size: 11, bold: true, color: palette.ink }, rowHeight: 26,
  borders: { top: { style: 'thin', color: palette.rule } } };
progress.getRange('A30').values = [['输入与条件触发分别核验；实际效果见明细。未纳入的专项、选择入口及来源待核继续另列。']];
progress.getRange('A30:H30').format.font = { name: font, size: 11, color: palette.muted };
columns(progress, { A: 16, B: 16, C: 17, D: 14, E: 12, F: 17, G: 16, H: 16 }, 31);
header(progress, 'A5:H5');

base(skillSheet, 'L', Math.max(8, skillLast), '技能验收明细', '按职业、分支和状态筛选；每一行保留独立验收上下文。');
skillSheet.tabColor = '#527498';
skillSheet.getRange('A5:L5').values = [['职业', '分支', '技能 ID', '技能名称', '输入类型', '释放验收', '效果验收', '问题或待补项', '证据批次', '核验日期', '计入释放验收', '验收键']];
if (view.Skills.length) {
  skillSheet.getRange(`A6:L${skillLast}`).values = view.Skills.map(row => [
    row.Profession, String(row.Branch ?? ''), String(row.SkillId), row.Name ?? '', row.InputKind ?? '',
    row.Status, row.EffectStatus ?? '', row.Issue ?? '', row.EvidenceBatch ?? '', timestamp(row.VerifiedAt), row.Counted ? '是' : '否', row.Key,
  ]);
  skillSheet.getRange(`C6:C${skillLast}`).setNumberFormat('@');
  skillSheet.getRange(`J6:J${skillLast}`).setNumberFormat('yyyy-mm-dd hh:mm');
  skillSheet.getRange(`F6:F${skillLast}`).dataValidation = { rule: { type: 'list', values: statuses } };
  skillSheet.getRange(`K6:K${skillLast}`).dataValidation = { rule: { type: 'list', values: ['是', '否'] } };
  skillSheet.getRange(`E6:E${skillLast}`).format.wrapText = true;
  skillSheet.getRange(`G6:I${skillLast}`).format.wrapText = true;
  skillSheet.getRange(`L6:L${skillLast}`).format.wrapText = true;
  skillSheet.getRange(`F6:G${skillLast}`).format.horizontalAlignment = 'center';
  skillSheet.getRange(`K6:K${skillLast}`).format.horizontalAlignment = 'center';
  const statusRange = skillSheet.getRange(`F6:F${skillLast}`);
  for (const [status, fill, color] of [
    ['已通过', '#E5F2E8', '#1F633A'], ['失败', '#FBE7E5', '#A12622'],
    ['待验', '#FFF3D6', '#7D5800'], ['待复验', '#FFF3D6', '#7D5800'],
    ['专项验证', '#E9EFF8', '#325C91'], ['来源待核', '#F0EAF8', '#68428C'],
    ['被替换', '#EDF0F3', '#576575'], ['选择入口', '#EDF0F3', '#576575'], ['不适用', '#EDF0F3', '#576575'],
  ]) statusRange.conditionalFormats.addCustom(`$F6="${status}"`, { fill, font: { color } });
}
columns(skillSheet, { A: 13, B: 13, C: 12, D: 28, E: 29, F: 15, G: 40, H: 78, I: 28, J: 22, K: 19, L: 48 }, Math.max(8, skillLast));
table(skillSheet, `A5:L${Math.max(6, skillLast)}`, 'SkillAcceptance');
header(skillSheet, 'A5:L5');
if (view.Skills.length) skillSheet.getRange(`A6:L${skillLast}`).format.autofitRows();
skillSheet.freezePanes.freezeRows(5);
skillSheet.freezePanes.freezeColumns(4);

base(sources, 'G', Math.max(8, sourceLast), '联动来源', '联动、被动及未知来源随对应技能核对，不作为普通手动技能失败。');
sources.getRange('A5:G5').values = [['职业', '技能 ID', '名称', '原类型', '来源分类', '父技能 ID', '问题或待补项']];
if (view.Sources.length) {
  sources.getRange(`A6:G${sourceLast}`).values = view.Sources.map(row => [
    row.Profession, String(row.SkillId), row.Name ?? '', Number(row.Kind), row.Classification ?? '',
    Array.isArray(row.ParentIds) ? row.ParentIds.join(', ') : String(row.ParentIds ?? ''), row.Issue ?? '',
  ]);
  sources.getRange(`B6:B${sourceLast}`).setNumberFormat('@');
  sources.getRange(`E6:G${sourceLast}`).format.wrapText = true;
}
columns(sources, { A: 13, B: 12, C: 32, D: 12, E: 38, F: 29, G: 87 }, Math.max(8, sourceLast));
table(sources, `A5:G${sourceLast}`, 'SkillSources');
header(sources, 'A5:G5');
if (view.Sources.length) sources.getRange(`A6:G${sourceLast}`).format.autofitRows();
sources.freezePanes.freezeRows(5);
sources.freezePanes.freezeColumns(3);
}

await fs.mkdir(workDir, { recursive: true });
await fs.mkdir(outputDir, { recursive: true });
if (surveyOnly) {
  const descriptorPath = process.env.HXSY_ACCEPTANCE_SURVEY_DESCRIPTOR;
  const descriptorSha256 = process.env.HXSY_ACCEPTANCE_SURVEY_DESCRIPTOR_SHA256;
  const reportPath = process.env.HXSY_ACCEPTANCE_SURVEY_REPORT;
  if (!descriptorPath || !descriptorSha256 || !reportPath || !path.resolve(root, reportPath).startsWith(path.join(root, 'work/tmp') + path.sep)) throw new Error('Survey needs an exact descriptor/hash and a new report under work/tmp');
  const modulePath = path.join(root, 'scripts/dev/skill_release_survey_columns.mjs');
  const module = await import(pathToFileURL(modulePath).href);
  const derived = await module.verifyAndDeriveSurvey({ root, descriptorPath, descriptorSha256,
    expectedWorkbookSha256: previousProof.Sha256, expectedViewSha256: previousProof.ViewSha256,
    expectedLedgerSha256: surveyLedgerHash, originalWorkbookPath: path.relative(root, importPath).replaceAll('\\', '/'),
    baselineView: baseline, previousProof });
  surveyColumns = { ...module.applySurveyColumns({ workbook, baselineView: baseline, derived }),
    Module: { Path: 'scripts/dev/skill_release_survey_columns.mjs', Sha256: sha256(await fs.readFile(modulePath)) },
    Baseline: derived.Baseline };
  surveyRows = derived.Rows;
  const report = Buffer.from(JSON.stringify(derived, null, 2) + '\n');
  await fs.writeFile(path.resolve(root, reportPath), report, { flag: 'wx' });
  surveyColumns.Derived = { Path: reportPath.replaceAll('\\', '/'), Sha256: sha256(report) };
} else if (previousProof?.SurveyColumns) {
  if (view.Skills.length !== baseline.Skills.length) throw new Error('A source extension needs an explicit survey refresh');
  surveyColumns = previousProof.SurveyColumns;
}
workbook.recalculate();
if (surveyRows) {
  const kinds = ['沿用已通过', '已施放，待审核', '失败', '未执行：', '未巡检', '已发送，释放未证'];
  const actual = progress.getRange('I6:N26').values;
  for (let index = 0; index < view.Summary.length; index++) {
    const keys = new Set(view.Skills.filter(row => row.Profession === view.Summary[index].Profession).map(row => row.Key));
    const rows = surveyRows.filter(row => keys.has(row.Key));
    const expected = kinds.map(kind => rows.filter(row => kind === '未执行：' ? row.Result.startsWith(kind) : row.Result === kind).length);
    if (JSON.stringify(actual[index]) !== JSON.stringify(expected)) throw new Error(`Survey summary differs from independently derived rows: ${view.Summary[index].Profession}/${JSON.stringify(actual[index])}/${JSON.stringify(expected)}`);
  }
}
const actualSummary = progress.getRange('C6:H26').values;
for (let index = 0; index < view.Summary.length; index++) {
  const expected = independent(view.Summary[index].Profession);
  const values = [expected.InputContexts, expected.Passed, expected.Failed, expected.Pending, expected.Special, expected.Unresolved];
  if (JSON.stringify(actualSummary[index]) !== JSON.stringify(values)) throw new Error(`Calculated summary differs: ${view.Summary[index].Profession}/${JSON.stringify(actualSummary[index])}/${JSON.stringify(values)}`);
}

// Verify a real status edit updates the same summary, then restore it before export.
const candidate = view.Skills.findIndex(row => row.Counted && ['待验', '待复验'].includes(row.Status));
const mutation = { Executed: false, Restored: false,
  ...(editExisting ? { Reason: 'Narrow imported edit; the original formula mutation check is retained as prior evidence only.', PriorCheck: previousProof.MutationCheck } : {}) };
if (!editExisting && candidate >= 0) {
  const detail = view.Skills[candidate];
  const summaryIndex = view.Summary.findIndex(row => row.Profession === detail.Profession);
  const statusCell = skillSheet.getRange(`F${candidate + skillFirst}`);
  const countCell = skillSheet.getRange(`K${candidate + skillFirst}`);
  const headline = progress.getRange(`C${summaryIndex + 6}:H${summaryIndex + 6}`);
  const before = headline.values[0];
  statusCell.values = [['已通过']];
  workbook.recalculate();
  const changed = headline.values[0];
  if (changed[1] !== before[1] + 1 || changed[3] !== before[3] - 1 || changed[0] !== before[0]) throw new Error('Status edit did not recalculate passed/pending counts.');
  countCell.values = [['否']];
  workbook.recalculate();
  const excluded = headline.values[0];
  if (excluded[0] !== before[0] - 1 || excluded[1] !== before[1]) throw new Error('Scope edit did not remove the record from the denominator.');
  statusCell.values = [[detail.Status]];
  countCell.values = [['是']];
  workbook.recalculate();
  const restored = headline.values[0];
  if (JSON.stringify(restored) !== JSON.stringify(before)) throw new Error('Temporary edits were not restored.');
  Object.assign(mutation, { Executed: true, Restored: true, Profession: detail.Profession, SkillId: detail.SkillId, Before: before, Changed: changed, Excluded: excluded, After: restored });
}
const inspection = await workbook.inspect({ kind: 'table', range: '职业进度!A5:H28', include: 'values,formulas', tableMaxRows: 24, tableMaxCols: 8, maxChars: 13000 });
await fs.writeFile(path.join(workDir, 'summary-inspection.ndjson'), inspection.ndjson);
const errors = await workbook.inspect({ kind: 'match', searchTerm: '#REF!|#DIV/0!|#VALUE!|#NAME\\?|#N/A|#NUM!|#NULL!|#SPILL!|#CALC!', options: { useRegex: true, maxResults: 100 }, summary: 'formula error scan', maxChars: 5000 });
await fs.writeFile(path.join(workDir, 'formula-errors.ndjson'), errors.ndjson);
const summaryCells = progress.getRange('B6:H28').values.flat();
if (summaryCells.some(value => typeof value === 'string' && /^#(?:REF!|DIV\/0!|VALUE!|NAME\?|N\/A|NUM!|NULL!|SPILL!|CALC!)/.test(value))) {
  throw new Error('Unexpected formula error found; inspect the error report.');
}
const previews = [];
const renderPreviews = process.env.HXSY_ACCEPTANCE_RENDER !== '0';
const currentProfessionIndex = view.Skills.findIndex(row => row.Profession === view.CurrentProfession && Number(row.SkillId) === 51901);
const currentFirstIndex = currentProfessionIndex >= 0 ? currentProfessionIndex : view.Skills.findIndex(row => row.Profession === view.CurrentProfession);
if (currentFirstIndex < 0) throw new Error('Current profession has no detail rows to preview.');
const currentFirstRow = currentFirstIndex + skillFirst;
const currentPreviewLastRow = Math.min(skillLast, currentFirstRow + 23);
const commonFirstIndex = view.Skills.findIndex(row => row.Profession === view.CurrentProfession && Number(row.SkillId) === 62005);
const commonFirstRow = commonFirstIndex + skillFirst;
const conditionalFirstIndex = view.Skills.findIndex(row => row.Profession === view.CurrentProfession && row.InputKind === '条件触发子技');
const conditionalFirstRow = conditionalFirstIndex + skillFirst;
for (const [sheetName, range, file] of [
  ['职业进度', 'A1:H31', 'progress.png'],
  ['技能验收', `A1:H${Math.min(skillLast, 16)}`, 'skills.png'],
  ['联动来源', `A1:G${Math.min(sourceLast, 14)}`, 'sources.png'],
  ['技能验收', `A${currentFirstRow}:H${currentPreviewLastRow}`, 'current-profession.png'],
  ...(commonFirstIndex < 0 ? [] : [['技能验收', `A${commonFirstRow}:H${Math.min(skillLast, commonFirstRow + 7)}`, 'current-specials.png']]),
  ...(conditionalFirstIndex < 0 ? [] : [['技能验收', `A${conditionalFirstRow}:H${Math.min(skillLast, conditionalFirstRow + 11)}`, 'current-conditionals.png']]),
].filter(() => renderPreviews && !surveyOnly)) {
  const blob = await workbook.render({ sheetName, range, scale: 1.4, format: 'png' });
  const filePath = path.join(workDir, file);
  await fs.writeFile(filePath, new Uint8Array(await blob.arrayBuffer()));
  previews.push({ Sheet: sheetName, Range: range, File: filePath });
}
if (surveyOnly && renderPreviews) {
  const specs = [['职业进度', 'A3:N28', 'survey-progress.png']];
  const examples = new Map();
  for (let index = 0; index < surveyRows.length; index++) {
    const category = surveyRows[index].Result.startsWith('未执行：') ? '未执行' : surveyRows[index].Result;
    if (!examples.has(category)) examples.set(category, index + skillFirst);
  }
  let index = 0;
  for (const row of examples.values()) specs.push(['技能验收', `L${row}:R${row}`, `survey-result-${++index}.png`]);
  for (const [sheetName, range, file] of specs) {
    const blob = await workbook.render({ sheetName, range, scale: 1, format: 'png' });
    const filePath = path.join(workDir, file);
    await fs.writeFile(filePath, new Uint8Array(await blob.arrayBuffer()));
    previews.push({ Sheet: sheetName, Range: range, File: filePath });
  }
}
const output = await SpreadsheetFile.exportXlsx(workbook);
if (surveyOnly) {
  if (sha256(await fs.readFile(importPath)) !== importedFrom.Sha256 || sha256(await fs.readFile(proofPath)) !== surveyProofInputHash
    || sha256(await fs.readFile(path.join(root, 'docs/modules/combat-skill-release-acceptance.json'))) !== surveyLedgerHash) throw new Error('Concurrent original workbook/proof/ledger mutation; refusing overwrite');
}
await output.save(outputPath);
const bytes = await fs.readFile(outputPath);
const result = {
  Output: outputPath, Sha256: crypto.createHash('sha256').update(bytes).digest('hex'),
  ExporterSha256: executedExporterSha256,
  ViewSha256: crypto.createHash('sha256').update(inputBytes).digest('hex'), GeneratedAt: view.GeneratedAt,
  Mode: mode, ImportedFrom: importedFrom, ChangedRows: editExisting ? changedRows : view.Skills.length, RefittedCurrentRows: refittedRows,
  BatchDetailUpdate: editExisting && !extendSources && changedRows > 1
    ? { LogicalChangedRows: changedRows, WrittenRange: `A${skillFirst}:L${skillFirst + view.Skills.length - 1}`,
      AutoFitRange: `A${skillFirst}:${previousProof?.SurveyColumns ? 'R' : 'L'}${skillFirst + view.Skills.length - 1}` }
    : null,
  SourceIdentitySha256: sha256(JSON.stringify(sourceIdentity(view))),
  Professions: view.Summary.length, SkillContexts: view.Skills.length, SourceRows: view.Sources.length,
  FormulaBoundLastRow: formulaEnd, MutationCheck: mutation, Previews: previews,
  ...(sourceExtension ? { SourceExtension: sourceExtension } : {}),
  ...(sourceQualification ? { SourceQualification: sourceQualification } : {}),
  ...(currentSourcePolicy ? { CurrentSourcePolicy: currentSourcePolicy } : {}),
  ...(surveyColumns ? { SurveyColumns: surveyColumns } : {}),
  Verification: `${editExisting ? 'Imported the exact proof-bound workbook and baseline view; verified all context/source identities and existing progress formulas; updated detail values and the current-profession subtitle. Multiple detail changes use one complete verified value matrix and one complete skill-row autofit, including retained survey columns; single changes fit only their row. The prior formula mutation check was not rerun.' : 'Calculated summary matches independent detail counts; input status and denominator changes recalculated and were restored.'} Independent calculated summary and formula inspection completed. ${renderPreviews ? 'All-sheet render completed.' : 'Intermediate data refresh; final visual review remains required.'} Native Excel UI behavior and saved-file feature preservation require independent verification.`,
};
await fs.writeFile(snapshotPath, inputBytes);
await fs.writeFile(path.join(workDir, 'export-proof.json'), JSON.stringify(result, null, 2));
if (migrateCurrentPolicy) {
  await fs.writeFile(currentSourcePolicy.ProofPath, JSON.stringify({ ...currentSourcePolicy,
    OriginalWorkbookSha256: importedFrom.Sha256, OriginalViewSha256: importedFrom.ViewSha256,
    WorkbookSha256: result.Sha256, ViewSha256: result.ViewSha256,
    Boundary: 'Explicit current-source qualification migration. Original native records, context keys, counted scope and saved formulas retained; unsupported historical qualifications become pending, with no new native failure or pass.' }, null, 2), { flag: 'wx' });
}
if (currentSourcePolicy?.SelectorSourcePolicy?.Migration) {
  const selector=currentSourcePolicy.SelectorSourcePolicy;
  await fs.writeFile(selector.Migration.ProofPath, JSON.stringify({
    SchemaVersion:1, Kind:'saved-selector8-existing-key-source-migration', Policy:selector.Policy,
    FrozenToolset:selector.FrozenToolset, ...selector.Migration,
    QualificationInputProof:currentSourcePolicy.QualificationInputProof,
    QualificationInputSha256:currentSourcePolicy.QualificationInputSha256,
    OriginalWorkbookSha256:importedFrom.Sha256, OriginalViewSha256:importedFrom.ViewSha256,
    WorkbookSha256:result.Sha256, ViewSha256:result.ViewSha256,
    Boundary:'Only existing complete-family variant sources become counted/pending. Existing source identities, native records, passed rows and formulas remain preserved; no skill passes through source nomination.'
  },null,2), {flag:'wx'});
}
if (sourceExtension) {
  await fs.writeFile(sourceExtension.ProofPath, JSON.stringify({ ...sourceExtension,
    OriginalWorkbookSha256: importedFrom.Sha256, OriginalViewSha256: importedFrom.ViewSha256,
    WorkbookSha256: result.Sha256, ViewSha256: result.ViewSha256,
    AddedCount: sourceExtension.AddedKeys.length, AddedPassedCount: 0,
    Boundary: 'Explicit append-only legal-source migration. All prior skill/source rows, raw summary identities, original native tables and formulas retained; only the skill table and adjacent formatting/validation were extended. No skill accepted by this migration.' }, null, 2), { flag: 'wx' });
}
if (sourceQualification) {
  await fs.writeFile(sourceQualification.ProofPath, JSON.stringify({ ...sourceQualification,
    OriginalWorkbookSha256: importedFrom.Sha256, OriginalViewSha256: importedFrom.ViewSha256,
    WorkbookSha256: result.Sha256, ViewSha256: result.ViewSha256,
    QualifiedCount: sourceQualification.QualifiedKeys.length,
    Boundary: 'Explicit existing-key source qualification. Original keys/order, sources, counted and passed evidence, native tables/formulas/styles retained; only declared previously uncounted rows gain proven tier source and remain pending. No skill accepted.' }, null, 2), { flag: 'wx' });
}
console.log(JSON.stringify(result));
// Keep the same authored workbook alive for serial per-item acceptance updates.
// Only changed detail rows are edited; source identities and formulas stay fixed.
// Final delivery still runs the normal full visual/export verification.
if (process.env.HXSY_ACCEPTANCE_WATCH === '1') {
  const { createInterface } = await import('node:readline');
  const reader = createInterface({ input: process.stdin, terminal: false });
  console.log(JSON.stringify({ Ready: true, Mode: 'serial-item-refresh' }));
  for await (const line of reader) {
    const command = JSON.parse(line);
    if (command.mode === 'exit') break;
    if (command.mode !== 'refresh') throw new Error('Unsupported refresh command');
    const nextBytes = await fs.readFile(inputPath);
    const next = JSON.parse(nextBytes.toString('utf8').replace(/^\uFEFF/, ''));
    requireSameSources(next, view);
    if (editExisting) await verifyInventory(next);
    const changedRows = updateDetailRows(next, view);
    inputBytes = nextBytes; view = next;
    progress.getRange('A3').values = [[`当前职业：${view.CurrentProfession}。逐个职业完成木桩释放验收。`]];
    workbook.recalculate();
    const refreshedSummary = progress.getRange('C6:H26').values;
    for (let i = 0; i < view.Summary.length; i++) {
      const expected = independent(view.Summary[i].Profession);
      const values = [expected.InputContexts, expected.Passed, expected.Failed, expected.Pending, expected.Special, expected.Unresolved];
      if (JSON.stringify(refreshedSummary[i]) !== JSON.stringify(values)) throw new Error('Refreshed calculated summary differs');
    }
    const updated = await SpreadsheetFile.exportXlsx(workbook);
    await updated.save(outputPath);
    const refreshedBytes = await fs.readFile(outputPath);
    const refreshedProof = { ...result, Sha256: crypto.createHash('sha256').update(refreshedBytes).digest('hex'),
      ViewSha256: crypto.createHash('sha256').update(inputBytes).digest('hex'), GeneratedAt: view.GeneratedAt, ChangedRows: changedRows, Previews: [],
      LastRefresh: { Label: command.label ?? '', ChangedRows: changedRows },
      Verification: 'Serial value edits to changed detail rows and the current-profession subtitle in the same workbook; static source identities unchanged and recalculated summary matches independent current detail counts. Prior formula check retained as prior evidence only. Final visual and saved-file feature verification remain required.' };
    await fs.writeFile(snapshotPath, inputBytes);
    await fs.writeFile(path.join(workDir, 'export-proof.json'), JSON.stringify(refreshedProof, null, 2));
    console.log(JSON.stringify({ Refreshed: command.label, ChangedRows: changedRows, Sha256: refreshedProof.Sha256 }));
  }
  reader.close();
}
