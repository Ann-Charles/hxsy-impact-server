// Unapplied leaf module for the ONE existing workbook exporter. No CLI, import,
// export, ledger write, network, process, SQL, or game operation is performed.
import fs from 'node:fs/promises';
import path from 'node:path';
import crypto from 'node:crypto';

const HEADERS = ['检查时间', '本轮结果', '问题原因', '实际输入', '证据', '巡检批次'];
const verifiedSurveys = new WeakSet();
const sha = bytes => crypto.createHash('sha256').update(bytes).digest('hex');
const requireThat = (value, message) => { if (!value) throw new Error(message); };
const json = bytes => JSON.parse(bytes.toString('utf8').replace(/^\uFEFF/, ''));
const same = (a, b) => JSON.stringify(a) === JSON.stringify(b);
const normHash = hash => { requireThat(/^[a-fA-F0-9]{64}$/.test(hash ?? ''), 'Exact SHA256 required'); return hash.toLowerCase(); };
const keyFor = (mask, branch, skill) => `${mask}:${branch}:${skill}`;
const u16 = (raw, offset) => { requireThat(offset + 2 <= raw.length, 'Short native u16'); return raw.readUInt16LE(offset); };
const u32 = (raw, offset) => { requireThat(offset + 4 <= raw.length, 'Short native u32'); return raw.readUInt32LE(offset); };
const raw = hex => { requireThat(typeof hex === 'string' && /^(?:[0-9a-fA-F]{2})+$/.test(hex), 'Invalid raw native hex'); return Buffer.from(hex, 'hex'); };
const date = text => { requireThat(typeof text === 'string' && Number.isFinite(Date.parse(text)), 'Actual timestamp required'); return new Date(text); };
const cleanText = value => /^[=+@]/.test(String(value)) ? `'${value}` : String(value ?? '');
function freeze(value) { if (value && typeof value === 'object' && !Object.isFrozen(value)) { for (const nested of Object.values(value)) freeze(nested); Object.freeze(value); } return value; }

async function exactFile(root, binding) {
  requireThat(binding && typeof binding.Path === 'string' && !path.isAbsolute(binding.Path), 'Relative bound path required');
  const absolute = path.resolve(root, binding.Path);
  const realRoot = await fs.realpath(root), real = await fs.realpath(absolute);
  const relative = path.relative(realRoot, real);
  requireThat(relative && relative !== '..' && !relative.startsWith(`..${path.sep}`) && !path.isAbsolute(relative), 'Evidence leaves workspace');
  const bytes = await fs.readFile(real);
  requireThat(sha(bytes) === normHash(binding.Sha256), `Evidence changed: ${binding.Path}`);
  return { bytes, absolute, value: binding.Path.endsWith('.json') ? json(bytes) : null };
}

async function readLedger(root, binding) {
  const source = await exactFile(root, binding), ledger = source.value;
  if (ledger.SchemaVersion === 1) return ledger;
  requireThat(ledger.SchemaVersion === 2 && Array.isArray(ledger.RecordFiles), 'Unsupported ledger manifest');
  const records = [], paths = new Set();
  for (let index = 0; index < ledger.RecordFiles.length; index++) {
    const entry = ledger.RecordFiles[index];
    requireThat(!paths.has(entry.Path) && entry.Path.endsWith(`records-${String(index + 1).padStart(6, '0')}-${entry.Sha256}.json`), 'Ledger shard order/name changed');
    paths.add(entry.Path);
    const relative = path.posix.join(path.posix.dirname(binding.Path.replaceAll('\\', '/')), entry.Path);
    const chunk = await exactFile(root, { Path: relative, Sha256: entry.Sha256 });
    requireThat(chunk.bytes.length === entry.Bytes && chunk.value.SchemaVersion === 1 && chunk.value.Records.length === entry.Count, 'Ledger shard bytes/count/schema changed');
    records.push(...chunk.value.Records);
  }
  requireThat(records.length === ledger.RecordCount, 'Ledger total count changed');
  return { ...ledger, Records: records };
}

function actionSkill(packet) {
  const id = u16(packet, 0);
  if (id === 16863) { requireThat(packet.length >= 32, 'Short action'); return u16(packet, 10); }
  if (id === 42606) return u16(packet, 8 + 4 * u16(packet, 6));
  return null;
}
export { actionSkill as inspectActionSkillForSurvey };

async function loadRun(root, declaration, inventory, journal) {
  requireThat(/^work\/logs\/\d{8}\/skill-release-[A-Za-z0-9-]+$/.test(declaration.Directory), 'Exact native run directory required');
  const directory = path.resolve(root, declaration.Directory), disk = await fs.readdir(directory, { withFileTypes: true });
  const names = disk.filter(entry => entry.isFile()).map(entry => entry.name).sort();
  requireThat(Array.isArray(declaration.Files) && same(names, declaration.Files.map(entry => path.posix.basename(entry.Path)).sort()), 'Complete immutable run file membership changed');
  const files = new Map();
  for (const binding of declaration.Files) {
    requireThat(path.posix.dirname(binding.Path) === declaration.Directory && !files.has(path.posix.basename(binding.Path)), 'Duplicate/foreign native evidence');
    files.set(path.posix.basename(binding.Path), { ...await exactFile(root, binding), binding });
  }
  const get = name => { requireThat(files.has(name), `Missing original ${name}`); return files.get(name).value; };
  const setup = get('setup.json'), wrapper = get('wrapper-batch.json');
  requireThat(setup.Members.length === 1 && wrapper.Run === path.posix.basename(declaration.Directory).slice('skill-release-'.length), 'Native run identity differs');
  requireThat(setup.GameSha256 === inventory.GameSha256 && setup.PackageIndexSha256 === inventory.PackageIndexSha256, 'Current client/resource mismatch');
  const member = setup.Members[0], actor = member.Id, release = get(`release-${actor}.json`);
  requireThat(release.Confirmed === true && release.Retained === true && release.Owner.OwnerPresent === false && release.Owner.LeaseUntilUtcMs === 0, 'Exact native run is not Confirmed/released');
  const whole = get('frames.json'); requireThat(Array.isArray(whole), 'Original whole frame stream required');
  for (const entry of wrapper.Appends) {
    const actual = files.get(entry.File);
    requireThat(actual && actual.bytes.length === entry.End - entry.Start && sha(actual.bytes) === normHash(entry.Sha256), 'Bound complete runtime append differs');
  }
  if (!files.has(`sources-${actor}.json`)) {
    const entries = journal.flatMap(document => document.Rows ?? []).filter(row => row.RunDirectory?.replaceAll('\\', '/') === declaration.Directory && row.NativeExitCode === 1);
    requireThat(entries.length === 1 && entries[0].Completed && entries[0].NativeExitCode === 1 && wrapper.ExitCode === 1, 'Entry failure needs exact completed journal and wrapper failure');
    const entry = entries[0], before = (await exactFile(root, declaration.BeforeInspection)).value, after = (await exactFile(root, declaration.AfterInspection)).value;
    const beforePath = entry.BeforeInspection ?? entry.AfterSelectionInspection ?? entry.FreshBeforeSelection, afterPath = entry.AfterInspection ?? entry.FinalInspection;
    requireThat(beforePath?.replaceAll('\\', '/') === declaration.BeforeInspection.Path && afterPath?.replaceAll('\\', '/') === declaration.AfterInspection.Path, 'Inspector paths differ from original journal');
    for (const inspection of [before, after]) {
      requireThat(inspection.Passed === true && inspection.ReadOnly === true && inspection.ArchiveConfirmed === true && inspection.Retained === true, 'Inspector is not a real stable retained Confirmed read');
      requireThat(inspection.Identity.Id === actor && inspection.Identity.AccountId === member.AccountId && inspection.Identity.ClassId === member.ClassId && inspection.Snapshot.Profile.ClassMask === member.ClassId && inspection.Snapshot.Profile.WeaponExpert.SelectedBranch === wrapper.Branch, 'Entry failure inspector identity/selected branch differs');
    }
    requireThat(entry.Identity.CharacterId === actor && entry.Identity.AccountId === member.AccountId && entry.Identity.ClassMask === member.ClassId && (entry.SelectedBranch ?? entry.TargetBranch) === wrapper.Branch, 'Entry failure journal identity differs');
    requireThat(same(after.After, release.Owner) && after.Before.OwnerPresent === false && after.Before.LeaseUntilUtcMs === 0, 'Entry failure final inspector differs from actual normal release');
    const failure = get(`failure-${actor}.json`);
    requireThat(typeof failure.Error === 'string' && failure.Error.includes('EndOfStreamException') && /Role\.(EnterZone|Connect)/.test(failure.Error), 'Only exact original zone-entry EOF qualifies this entry-failure route');
    const released = get('release-acceptance.json');
    requireThat(released.Rows.length === 0 && released.Attempts.length === 0 && !names.some(name => /^(?:input-|ordered-input-|dedicated-input-)/.test(name)), 'Entry failure cannot hide an actual skill attempt');
    return { declaration, files, get, setup, wrapper, member, actor, mask: member.ClassId, branch: wrapper.Branch, whole, matrix: [], bySkill: new Map(), ended: date(wrapper.Ended),
      entryFailure: { reason: '真实进场读取EOF，未到技能来源/输入规划；当前分支技能均未发送，来源资格和释放效果未验', evidence: [`failure-${actor}.json`, 'release-acceptance.json', `release-${actor}.json`], journalEntry: entry } };
  }
  const source = get(`sources-${actor}.json`), mask = source.Profile.ClassMask, branch = source.Profile.WeaponExpert.SelectedBranch;
  requireThat(member.ClassId === mask && branch === wrapper.Branch && [0, 1].includes(branch), 'Native profession/branch mismatch');
  const matrix = get(`input-matrix-${actor}.json`), releaseRows = get('release-acceptance.json').Rows;
  requireThat(Array.isArray(matrix) && Array.isArray(releaseRows), 'Original complete plan/release rows required');
  const bySkill = new Map();
  for (const row of releaseRows) { requireThat(row.Character === actor && !bySkill.has(row.Skill), 'Duplicate or foreign release row'); bySkill.set(row.Skill, row); }
  const failure = files.get(`failure-${actor}.json`), inputErrors = [...files].filter(([name, file]) => /^(?:input-|ordered-input-)/.test(name) && (file.value?.NativeInput ?? file.value)?.Error).map(([name]) => name);
  const batchAborted = wrapper.ExitCode === 1 && typeof failure?.value?.Error === 'string' && inputErrors.length > 0 ? { failure: `failure-${actor}.json`, inputs: inputErrors, error: failure.value.Error } : null;
  return { declaration, files, get, setup, wrapper, member, actor, mask, branch, whole, matrix, bySkill, ended: date(wrapper.Ended), batchAborted };
}

// Embedded dedicated observation leaf: single-module binding, no external dependency.
// Unapplied, pure observation leaf. No imports, file access, process, workbook,
// ledger, database or game operations. The ordinary survey loader must first
// hash-bind the COMPLETE run and verify its resource/identity/normal release.
// This module NEVER grants formal acceptance, even with a complete raw chain.
const supported = new Set([62005, 62006, 62029]);
const demand = (ok, message) => { if (!ok) throw new Error(message); };
const integer = value => Number.isSafeInteger(value) && value >= 0;
const bytes = hex => { demand(typeof hex === 'string' && /^(?:[a-fA-F0-9]{2})+$/.test(hex), '原始Hex无效'); return Buffer.from(hex, 'hex'); };
const word = (raw, at) => { demand(at + 2 <= raw.length, '原始u16越界'); return raw.readUInt16LE(at); };
const dword = (raw, at) => { demand(at + 4 <= raw.length, '原始u32越界'); return raw.readUInt32LE(at); };
const number = (raw, at) => { demand(at + 4 <= raw.length, '原始float越界'); const value = raw.readFloatLE(at); demand(Number.isFinite(value), '原始float非有限值'); return value; };
const utc = text => { demand(typeof text === 'string' && Number.isFinite(Date.parse(text)), '实际UTC缺失'); return Date.parse(text); };
const value = (run, name) => run.files.get(name)?.value;
const filename = (run, skill) => `dedicated-input-${run.actor}-${skill}.json`;
const actualInputs = original => Array.isArray(original?.Inputs) ? original.Inputs.filter(input => typeof input.Phase === 'string' && /^actual-|\/actual-/.test(input.Phase)) : [];

// The context selector must include these actual dedicated inputs; an ordinary
// matrix with Requested=false must not hide a new dedicated observation.
export function hasActualDedicatedInputForSurvey(run, skill) {
  return supported.has(skill) && actualInputs(value(run, filename(run, skill))).length > 0;
}

function ownWhole(run) {
  demand(Array.isArray(run.whole), '本人全量frames缺失');
  return run.whole.filter(frame => frame.Character === run.actor).map(frame => {
    const raw = bytes(frame.Hex); demand(word(raw, 0) === frame.Id, '全量frames Id与原字节不符');
    return { ...frame, raw, time: utc(frame.Utc) };
  });
}

// S61419 is a listed-key delta; S26144 replaces the key set; S49406 replaces
// an exact old/new key. Absence in S61419 never erases another positive rank.
function registered(whole, skill, before) {
  let rank = 0, evidence = null;
  for (const frame of whole) {
    if (frame.time > before) continue;
    const raw = frame.raw;
    if (frame.Id === 61419) {
      demand(raw.length === 4 + 4 * word(raw, 2), 'S61419长度不符');
      for (let offset = 4; offset < raw.length; offset += 4) if (word(raw, offset) === skill) { rank = word(raw, offset + 2); evidence = frame; }
    } else if (frame.Id === 49406) {
      demand(raw.length === 12 && word(raw, 2) === word(raw, 6) && word(raw, 4) === word(raw, 8), 'S49406成对字段不符');
      if (word(raw, 2) === skill) { rank = 0; evidence = frame; }
      if (word(raw, 4) === skill) { rank = word(raw, 10); evidence = frame; }
    } else if (frame.Id === 26144) {
      let offset = 8; const keys = new Set();
      for (let index = 0; index < word(raw, 6); index++) { keys.add(word(raw, offset)); offset += 4 + 2 * word(raw, offset + 2); demand(offset <= raw.length, 'S26144列表越界'); }
      if (!keys.has(skill)) { rank = 0; evidence = frame; }
    }
  }
  return { rank, evidence };
}

function birth(raw) {
  if (word(raw, 0) !== 36124 || word(raw, 6) !== 63500) return null;
  const actor = dword(raw, 2); let offset = 34;
  offset += 2 + word(raw, offset);
  const level = word(raw, offset), picture = dword(raw, offset + 2);
  offset += 6 + 8 + 8 + 12 + 2;
  demand(offset + 3 <= raw.length, '源神出生mask缺失'); const mask = raw[offset];
  demand((mask & 3) === 3 && (mask & 32) !== 0, '源神出生HP/owner字段缺失'); offset += 3;
  const hp = dword(raw, offset), maximum = dword(raw, offset + 4); offset += 8 + ((mask & 16) ? 4 : 0);
  return { actor, level, picture, hp, maximum, owner: dword(raw, offset) };
}

function narrowFrames(original, whole) {
  demand(Array.isArray(original.Frames) && integer(original.StartedAt) && integer(original.EndedAt) && original.EndedAt >= original.StartedAt, '专项原始观察窗缺失');
  let cursor = 0, previous = original.StartedAt;
  return original.Frames.map(frame => {
    demand(integer(frame.At) && frame.At >= previous && frame.At <= original.EndedAt, '专项frame时间越界/倒序'); previous = frame.At;
    const raw = bytes(frame.Hex); demand(word(raw, 0) === frame.Opcode, '专项Opcode与原字节不符');
    // frames.json is the harness's complete collected stream, with its
    // original opcode filter. Bind every route/failure frame; unrelated
    // narrow-only attribute notifications are retained but not promoted.
    const mustBind = [554, 1978, 8941, 16863, 34024, 36124, 40994, 47983, 63186].includes(frame.Opcode);
    if (!mustBind) return { ...frame, raw, wholeUtc: null };
    // Ordered occurrence binding, not a loose Set membership. Repeated bytes
    // require repeated own-stream occurrences and retain their original UTC.
    const firstInput = original.Inputs?.find(input => typeof input.Utc === 'string');
    // UTC timestamps have millisecond precision here. The small tolerance is
    // an observation correlation boundary, never a flight/cooldown formula.
    const earliest = firstInput && frame.At >= firstInput.At ? utc(firstInput.Utc) - 2 : -Infinity;
    while (cursor < whole.length && !(whole[cursor].time >= earliest && whole[cursor].Id === frame.Opcode && whole[cursor].raw.equals(raw))) cursor++;
    demand(cursor < whole.length, '专项frame未对应本人全量frames中的准确顺序/次数');
    const bound = whole[cursor++]; return { ...frame, raw, wholeUtc: bound.Utc };
  });
}

function jumps(inputs, frames, whole, actor, skill) {
  const expected = skill === 62005 ? [62005] : [62005, 62006];
  demand(inputs.length === expected.length * 2, '起跳原始输入数量不符'); const observed = [];
  for (let index = 0; index < expected.length; index++) {
    const key = expected[index], report = inputs[index * 2], request = inputs[index * 2 + 1];
    demand(report.opcode === 36684 && report.raw.length === 6 && request.opcode === 41097 && request.raw.length === 10 && word(request.raw, 2) === key && request.raw.subarray(4).equals(Buffer.alloc(6)), 'C36684/C41097准确顺序或原字节不符');
    demand(report.At <= request.At && report.time <= request.time, '起跳高度报告晚于请求');
    const height = number(report.raw, 2); demand(index === 0 ? height === 0 : height > 0, '真实地跳/空跳高度条件未证');
    demand(registered(whole, key, request.time).rank > 0, `C41097/${key}实际正登记缺失`);
    const until = inputs[index * 2 + 3]?.At ?? Infinity;
    const window = frames.filter(frame => frame.At >= request.At && frame.At < until);
    const starts = window.filter(frame => frame.Opcode === 40994 && frame.raw.length === 14 && word(frame.raw, 2) === key && frame.raw[12] !== 0);
    // S16863 has implicit own source; offset2 is cast ID, offset6 is target.
    // Own whole-stream binding plus own S8941/S47983 supplies source identity.
    const actions = window.filter(frame => frame.Opcode === 16863 && frame.raw.length === 39 && word(frame.raw, 10) === key && dword(frame.raw, 2) > 0 && dword(frame.raw, 6) === 0 && dword(frame.raw, 28) === (key === 62005 ? 602 : 603));
    const results = window.filter(frame => frame.Opcode === 8941 && frame.raw.length === 26 && word(frame.raw, 2) === key && dword(frame.raw, 4) === actor && dword(frame.raw, 8) === actor);
    const motions = window.filter(frame => frame.Opcode === 47983 && frame.raw.length === 20 && dword(frame.raw, 2) === actor && word(frame.raw, 18) === 4 && Math.abs(number(frame.raw, 6) - height) < .001 && number(frame.raw, 14) > 0);
    demand(starts.length === 1 && actions.length === 1 && results.length === 1 && motions.length === 1, `${key}逐请求本人motion/start/action/result链未收齐或次数不唯一`);
    observed.push({ skill: key, input: request.Hex, height, startAt: starts[0].At, actionAt: actions[0].At, resultAt: results[0].At, motionAt: motions[0].At });
  }
  return { text: observed.map(item => `${item.skill}已见本人S47983+S40994接纳+S16863动作+S8941结果`).join('；'), facts: observed,
    boundary: '完整飞行结束、空跳高度推导与时序/原生图形表现尚待独立审核；没有捏造落地ACK' };
}

function eidolon(inputs, frames, whole, actor) {
  demand(inputs.length === 2 && inputs.every(input => input.opcode === 13189 && input.raw.length === 6), '源神专项需两次准确C13189');
  const [summon, recall] = inputs, slot = word(summon.raw, 2);
  demand(slot < 4 && word(recall.raw, 2) === slot && word(summon.raw, 4) === 1 && word(recall.raw, 4) === 0 && summon.At < recall.At, 'C13189同slot召出/收回顺序不符');
  // Latest actual slot update must qualify; an older positive slot cannot
  // rescue a later removal/invalid update. Partner ID is not in S36124.
  const team = whole.filter(frame => frame.Id === 62569 && frame.time <= summon.time && frame.raw.length === 13 && word(frame.raw, 2) === slot).at(-1);
  demand(team && team.raw[12] === 0 && dword(team.raw, 8) > 0, '当前slot最新原生S62569来源未证');
  const partner = dword(team.raw, 8), initialActors = new Map();
  for (const frame of whole) {
    if (frame.time > summon.time) continue;
    if (frame.Id === 36124 && word(frame.raw, 6) === 63500) { const parsed = birth(frame.raw); if (parsed.owner === actor) initialActors.set(parsed.actor, parsed); }
    if (frame.Id === 34024 && frame.raw.length === 6) initialActors.delete(dword(frame.raw, 2));
  }
  demand(initialActors.size === 0, '召出前本人源神仍在场，不能覆盖既有来源');
  const born = frames.filter(frame => frame.At >= summon.At && frame.At < recall.At && frame.Opcode === 36124 && word(frame.raw, 6) === 63500).map(frame => ({ frame, actor: birth(frame.raw) })).filter(item => item.actor.owner === actor);
  demand(born.length === 1 && born[0].actor.actor > 0 && born[0].actor.level > 0 && born[0].actor.maximum > 0 && born[0].actor.hp > 0 && born[0].actor.hp <= born[0].actor.maximum, '准确本人源神出生/owner/HP链未证');
  const summoned = frames.filter(frame => frame.At >= summon.At && frame.At < recall.At && frame.Opcode === 554 && frame.raw.length === 9 && frame.raw[2] === 1 && word(frame.raw, 3) === slot);
  const recalled = frames.filter(frame => frame.At >= recall.At && frame.Opcode === 554 && frame.raw.length === 9 && frame.raw[2] === 0 && word(frame.raw, 3) === slot);
  const removes = frames.filter(frame => frame.At >= recall.At && frame.Opcode === 34024 && frame.raw.length === 6 && dword(frame.raw, 2) === born[0].actor.actor);
  demand(summoned.length > 0 && recalled.length > 0 && removes.length === 1, '准确slot状态回执/对应actor移除链未收齐或actor移除不唯一');
  return { text: `slot${slot}/Partner${partner}原生来源；本人源神actor${born[0].actor.actor}出生、S554召出/收回与准确S34024移除已见`,
    facts: { slot, partner, born: born[0].actor, summonAt: summon.At, recallAt: recall.At, summonedStates: summoned.length, recalledStates: recalled.length, removedAt: removes[0].At },
    boundary: '这里只证明slot来源及本人出生/移除观察；冷却和完整End、源神战斗/成长/AI与原生图形表现另审，出生包本身不携带Partner ID' };
}

// Returns null when there is no dedicated original. Existing caller retains
// its precise unsent prerequisite/unsupported reason, including common62009.
export function inspectDedicatedAttemptsForSurvey(run, skill) {
  if (!supported.has(skill)) return null;
  const name = filename(run, skill), original = value(run, name); if (!original) return null;
  const sourceName = `sources-${run.actor}.json`, paths = [name, 'frames.json', sourceName, `admission-${run.actor}.json`, `release-${run.actor}.json`];
  const sent = actualInputs(original), inputLabel = sent.map(input => { try { const raw = bytes(input.Hex); return `C${word(raw, 0)}/${word(raw, 0) === 41097 ? word(raw, 2) : skill}`; } catch { return '实际输入原字节无效'; } }).join(', ');
  const outcome = (result, reason, facts) => ({ result, reason, input: inputLabel || '未发送专项技能输入', paths, ...(facts ? { observations: facts } : {}) });
  const errorNote = typeof original.Error === 'string' && original.Error ? `；保留原执行异常：${original.Error}` : '';
  if (!sent.length) return outcome('未执行：专项准备未完成', `专项原件未记录实际输入${errorNote}`);
  try {
    demand(original.Character === run.actor && original.Skill === skill, '专项原件角色/技能不符');
    const source = value(run, sourceName); demand(source?.Profile?.ClassMask === run.mask && source.Profile.WeaponExpert.SelectedBranch === run.branch, '实际来源职业/分支不符');
    const admission = value(run, `admission-${run.actor}.json`), released = value(run, `release-${run.actor}.json`);
    demand(released?.Confirmed === true && released.Retained === true && released.Owner?.OwnerPresent === false && released.Owner.LeaseUntilUtcMs === 0 && admission?.After?.OwnerEpoch === admission.Before.OwnerEpoch + 1 && released.Owner.OwnerEpoch === admission.After.OwnerEpoch, '本次准确正常Confirmed释放链缺失');
    const whole = ownWhole(run), frames = narrowFrames(original, whole);
    let previousAt = original.StartedAt, previousUtc = -Infinity;
    const inputs = original.Inputs.map(item => {
      demand(typeof item.Phase === 'string' && /^actual-|\/actual-/.test(item.Phase), '专项存在未识别输入phase');
      demand(integer(item.At) && item.At >= previousAt && item.At <= original.EndedAt, '专项输入时间越界/倒序'); previousAt = item.At;
      const raw = bytes(item.Hex), time = utc(item.Utc); demand(time >= previousUtc, '专项输入UTC倒序'); previousUtc = time;
      return { ...item, raw, time, opcode: word(raw, 0) };
    });
    const opcodes = new Set(inputs.map(item => item.opcode)), keys = new Set(skill === 62006 ? [62005, 62006] : [skill]);
    const refusals = frames.filter(frame => frame.At >= inputs[0].At && ((frame.Opcode === 1978 && frame.raw.length === 10 && opcodes.has(dword(frame.raw, 2))) || (frame.Opcode === 40994 && frame.raw.length === 14 && keys.has(word(frame.raw, 2)) && frame.raw[12] === 0) || (frame.Opcode === 63186 && frame.raw.length === 9 && dword(frame.raw, 2) === run.actor && keys.has(word(frame.raw, 6)))));
    if (refusals.length) return outcome('失败', `本次专项真实拒绝/取消：${refusals.map(frame => `S${frame.Opcode}/${frame.Hex}`).join(', ')}${errorNote}`);
    const ranks = inputs.filter(item => item.opcode !== 36684).map(item => registered(whole, item.opcode === 41097 ? word(item.raw, 2) : skill, item.time));
    demand(ranks.every(item => item.rank > 0) && registered(whole, skill, inputs[0].time).rank === original.NativeRegisteredValue, '专项实际正登记及原件rank对照未证');
    demand(original.DroppedFrames === 0, `专项观察丢帧${original.DroppedFrames}，实际完整链未证`);
    const parsed = skill === 62029 ? eidolon(inputs, frames, whole, run.actor) : jumps(inputs, frames, whole, run.actor, skill);
    return outcome('已施放，待审核', `${parsed.text}；${parsed.boundary}${errorNote}`, parsed.facts);
  } catch (error) {
    return outcome('已发送，释放未证', `专项实际输入已记录；${error.message}${errorNote}；不使用退出码或CandidatePassed布尔升级正式通过`);
  }
}

// Supplemental native queue-tail evidence has no complete release-window contract.
// This reader never uses Receipt Accepted/actions/damage or ExactTailConsumed booleans.
function bookTailAttempt(run, skill) {
  const candidates = [...run.files].filter(([name, file]) => /^book-tail-\d+-\d+\.json$/.test(name) && file.value?.Receipt?.Skill === skill);
  if (!candidates.length) return null;
  const paths = [], inputs = [];
  const queues = run.whole.filter(frame => frame.Character === run.actor && frame.Id === 37227);
  function state(value) {
    requireThat(value && Number.isSafeInteger(value.Sequence) && value.Sequence > 0 && Number.isSafeInteger(value.ObservedTimestamp) && value.ObservedTimestamp > 0, 'Supplemental queue state identity/time missing');
    const packet = raw(value.Hex), count = u16(packet, 6);
    requireThat(u16(packet, 0) === 37227 && count <= 3 && packet.length === 8 + count * 4, 'Supplemental S37227 queue shape differs');
    const queue = Array.from({ length: count }, (_, index) => u32(packet, 8 + index * 4));
    requireThat(queue.every(key => key > 0) && same(queue, value.Queue) && u32(packet, 2) === value.Energy, 'Supplemental queue fields differ from original bytes');
    const frame = queues[value.Sequence - 1];
    requireThat(frame && frame.Hex.toUpperCase() === value.Hex.toUpperCase(), 'Supplemental queue is absent at its exact whole-stream sequence');
    return { ...value, frame, queue };
  }
  for (const [name, file] of candidates) {
    const original = file.value, receipt = original.Receipt;
    requireThat(name.startsWith(`book-tail-${run.actor}-`) && receipt.Character === run.actor && receipt.Skill === skill && receipt.Phase?.endsWith('/actual-book-tail'), 'Foreign supplemental tail identity');
    requireThat(!original.Plan && !original.ReleaseObservation, 'Supplemental shape cannot replace a complete normal input contract');
    const packet = raw(receipt.RequestHex), opcode = u16(packet, 0), target = u32(packet, 4);
    requireThat(packet.length === 10 && opcode === 59811 && receipt.RequestOpcode === opcode && u16(packet, 2) === skill && target > 0 && u16(packet, 8) === 0, 'Supplemental actual request shape/skill differs');
    requireThat(Number.isSafeInteger(receipt.RequestSentTimestamp) && Number.isSafeInteger(receipt.ObservationEndTimestamp) && receipt.ObservationEndTimestamp > receipt.RequestSentTimestamp && Number.isFinite(receipt.ObservationMilliseconds) && receipt.ObservationMilliseconds > 0, 'Supplemental observation timestamps missing');
    const start = date(receipt.RequestSentUtc).valueOf(), end = start + receipt.ObservationMilliseconds;
    requireThat(date(run.wrapper.Started).valueOf() <= start && end <= date(run.wrapper.Ended).valueOf(), 'Supplemental request leaves its actual native run');
    const before = state(original.Before), after = state(original.After);
    requireThat(before.queue.length > 0 && before.queue.at(-1) === skill && same(after.queue, before.queue.slice(0, -1)) && after.Sequence === before.Sequence + 1, 'Supplemental raw tail was not exactly consumed');
    requireThat(before.ObservedTimestamp < receipt.RequestSentTimestamp && receipt.RequestSentTimestamp < after.ObservedTimestamp && after.ObservedTimestamp <= receipt.ObservationEndTimestamp && date(before.frame.Utc).valueOf() <= start && date(after.frame.Utc).valueOf() >= start && date(after.frame.Utc).valueOf() <= end, 'Supplemental queue/request ordering differs');
    const window = run.whole.filter(frame => frame.Character === run.actor && date(frame.Utc).valueOf() >= start && date(frame.Utc).valueOf() <= end);
    requireThat(window.some(frame => { const bytes = raw(frame.Hex); return frame.Id === 40994 && u16(bytes, 0) === 40994 && bytes.length === 14 && u16(bytes, 2) === skill && bytes[12] === 1; }), 'Supplemental exact native start absent from whole stream');
    requireThat(Array.isArray(receipt.ActionFrames) && receipt.ActionFrames.length === 1, 'Supplemental exact action identity missing');
    const action = receipt.ActionFrames[0];
    requireThat(action.Opcode === 16863 && action.Skill === skill && Number.isSafeInteger(action.Cast) && action.Cast > 0 && action.AtTimestamp > receipt.RequestSentTimestamp && action.AtTimestamp <= receipt.ObservationEndTimestamp && Number.isFinite(action.Ms), 'Supplemental action metadata differs');
    const actions = window.filter(frame => { const bytes = raw(frame.Hex); return frame.Id === 16863 && u16(bytes, 0) === 16863 && bytes.length >= 32 && u32(bytes, 2) === action.Cast && u32(bytes, 6) === target && actionSkill(bytes) === skill && Math.abs(date(frame.Utc).valueOf() - start - action.Ms) <= 2; });
    requireThat(actions.length === 1, 'Supplemental action absent or ambiguous in original whole stream');
    paths.push(name); inputs.push(`C${opcode}/${skill}`);
  }
  return { result: '已发送，释放未证', reason: `已核${candidates.length}次真实尾技RequestHex、本人原始S37227队列消费及对应原生动作；原件缺Plan/ReleaseObservation完整释放窗，不能据固定观察时长或汇总布尔值确认完整End、条件、效果或正式通过`, input: inputs.join(', '), paths: [...paths, 'frames.json'] };
}
// Pure parser only; it carries no workbook mutation authority.
export { bookTailAttempt as inspectSupplementalBookTailForSurvey };

function lanceChoiceAttempt(run, skill) {
  const candidates = [...run.files].filter(([name, file]) => /^lance-choice-\d+-\d+\.json$/.test(name) && file.value?.Receipt?.Skill === skill);
  if (!candidates.length) return null;
  const source = run.files.get(`sources-${run.actor}.json`)?.value;
  const definition = source?.Skills?.find(value => value.SkillId === skill), fields = definition?.Source?.RawFields;
  requireThat(definition?.ClassMask === run.mask && fields?.length === 87 && fields[31] === '27', 'Supplemental choice lacks exact current selector27 source');
  const markers = [Number(fields[79]), Number(fields[81])], required = [Number(fields[80]), Number(fields[82])];
  requireThat(markers.every(value => Number.isSafeInteger(value) && value > 0) && new Set(markers).size === 2 && required.every(value => Number.isSafeInteger(value) && value >= 0), 'Supplemental choice marker shape differs');
  const paths = [], inputs = [];
  for (const [name, file] of candidates) {
    const original = file.value, receipt = original.Receipt, before = original.Before, after = original.After;
    requireThat(name.startsWith(`lance-choice-${run.actor}-`) && receipt.Character === run.actor && original.Choice === skill && receipt.Phase?.endsWith('/actual-lance-choice') && !original.Plan && !original.ReleaseObservation, 'Foreign supplemental choice identity');
    const controller = source.Skills.find(value => value.SkillId === original.Controller), control = controller?.Source?.RawFields;
    requireThat(controller?.ClassMask === run.mask && control?.length === 87 && control[31] === '28' && control[81].split(';').map(Number).includes(skill) && source.Learned.some(value => value.Key === original.Controller && value.Value > 0), 'Supplemental choice lacks its actual registered selector28 controller/source');
    requireThat(same([original.Required?.FirstRequired, original.Required?.SecondRequired], required), 'Supplemental required marker counts differ from source');
    const rawMode = fields[32] === '' ? 0 : Number(fields[32]);
    requireThat(Number.isSafeInteger(rawMode) && rawMode >= 0 && rawMode <= 0xFFFFFFFF, 'Supplemental choice source target mode is invalid');
    const mode = rawMode === 7 ? 4 : rawMode === 8 ? 5 : rawMode, centered = mode <= 3;
    requireThat(definition.Targeting?.SourceTargetMode === rawMode && definition.Targeting.TargetMode === mode, 'Supplemental choice targeting differs from the complete original source');
    const packet = raw(receipt.RequestHex), target = u32(packet, 4), opcode = centered ? 41097 : 59811, actionTarget = centered ? run.actor : target;
    requireThat(packet.length === 10 && u16(packet, 0) === opcode && receipt.RequestOpcode === opcode && u16(packet, 2) === skill && (centered ? target === 0 : target > 0) && u16(packet, 8) === 0, 'Supplemental choice request shape differs');
    requireThat(Number.isSafeInteger(receipt.RequestSentTimestamp) && Number.isSafeInteger(receipt.ObservationEndTimestamp) && before?.CapturedTimestamp < receipt.RequestSentTimestamp && after?.CapturedTimestamp >= receipt.ObservationEndTimestamp && receipt.ObservationEndTimestamp > receipt.RequestSentTimestamp, 'Supplemental choice state/request timing differs');
    const start = date(receipt.RequestSentUtc).valueOf(), end = start + receipt.ObservationMilliseconds;
    requireThat(Number.isFinite(end) && end > start && date(run.wrapper.Started).valueOf() <= start && end <= date(run.wrapper.Ended).valueOf() + 2 && before.CapturedUtcMs <= start && after.CapturedUtcMs >= end - 2, 'Supplemental choice UTC window differs');
    const window = run.whole.filter(frame => frame.Character === run.actor && date(frame.Utc).valueOf() >= start && date(frame.Utc).valueOf() <= end);
    for (let index = 0; index < markers.length; index++) {
      const effect = markers[index], active = new Map();
      for (const frame of run.whole.filter(frame => frame.Character === run.actor && date(frame.Utc).valueOf() <= before.CapturedUtcMs)) {
        const bytes = raw(frame.Hex);
        if (frame.Id === 17501 && bytes.length >= 34 && u16(bytes, 0) === frame.Id && u32(bytes, 2) === run.actor && u32(bytes, 6) === effect) active.set(u32(bytes, 25), { stack: u16(bytes, 15), frame });
        else if (frame.Id === 28356 && bytes.length === 23 && u16(bytes, 0) === frame.Id && u32(bytes, 2) === run.actor && u32(bytes, 6) === effect) active.delete(u32(bytes, 15));
      }
      const saved = before.Buffs.filter(buff => buff.Effect === effect && buff.ExpiresUtcMs > start);
      requireThat(saved.reduce((sum, buff) => sum + buff.Stacks, 0) === required[index] && [...active.values()].reduce((sum, buff) => sum + buff.stack, 0) === required[index] && saved.every(buff => active.get(buff.Source)?.stack === buff.Stacks), 'Supplemental actual marker state differs from original whole Buff bytes');
      for (const buff of saved) requireThat(window.some(frame => { const bytes = raw(frame.Hex); return frame.Id === 28356 && bytes.length === 23 && u16(bytes, 0) === frame.Id && u32(bytes, 2) === run.actor && u32(bytes, 6) === effect && u32(bytes, 15) === buff.Source; }) && !after.Buffs.some(value => value.Effect === effect && value.Source === buff.Source), 'Supplemental exact marker removal is absent or state still holds it');
    }
    requireThat(window.some(frame => { const bytes = raw(frame.Hex); return frame.Id === 40994 && bytes.length === 14 && u16(bytes, 0) === frame.Id && u16(bytes, 2) === skill && bytes[12] === 1; }), 'Supplemental choice native start absent');
    requireThat(Array.isArray(receipt.ActionFrames) && receipt.ActionFrames.length === 1, 'Supplemental choice exact action missing');
    const action = receipt.ActionFrames[0];
    requireThat(action.Opcode === 16863 && action.Skill === skill && action.AtTimestamp > receipt.RequestSentTimestamp && action.AtTimestamp <= receipt.ObservationEndTimestamp && window.filter(frame => { const bytes = raw(frame.Hex); return frame.Id === 16863 && bytes.length >= 32 && u16(bytes, 0) === frame.Id && u32(bytes, 2) === action.Cast && u32(bytes, 6) === actionTarget && actionSkill(bytes) === skill && Math.abs(date(frame.Utc).valueOf() - start - action.Ms) <= 2; }).length === 1, 'Supplemental choice original action differs');
    paths.push(name); inputs.push(`C${opcode}/${skill}`);
  }
  return { result: '已发送，释放未证', reason: `已核${candidates.length}次真实选择子技RequestHex、当前selector27/28来源与本人原始刻印状态/准确移除及动作；原件缺Plan/ReleaseObservation完整释放窗，完整End和完整效果待复核，不升级正式通过`, input: inputs.join(', '), paths: [...paths, `sources-${run.actor}.json`, 'frames.json'] };
}
export { lanceChoiceAttempt as inspectSupplementalLanceChoiceForSurvey };

function correlatedNormalKeeping(run, original, skill, request, actions, terminals) {
  const context = original.ReleaseObservation?.Context;
  if (context?.KeepingInput !== true || terminals.length !== 1) return false;
  const definition = run.files.get(`sources-${run.actor}.json`)?.value?.Skills?.find(value => value.SkillId === skill), fields = definition?.Source?.RawFields;
  if (fields?.length !== 87 || ![2, 18].includes(definition.Kind) || !/^[0-9]+$/.test(fields[30])) return false;
  const flags = BigInt(fields[30]); let reason = null;
  if ((flags & (1n << 36n)) !== 0n && fields[31] === '0' && /^[0-9]+;?$/.test(fields[79]) && Number(fields[79].replace(/;$/, '')) > 0 && Number(fields[79].replace(/;$/, '')) <= 32767 && [80,81,82].every(index => fields[index] === '')) reason = 10;
  else if ((flags & (1n << 41n)) !== 0n && /^[0-9]+$/.test(fields[34]) && Number(fields[34]) > 0 && Number(fields[34]) <= 65535) reason = 0;
  if (reason === null || context.ExpectedKeepingStopReason !== reason) return false;
  const stops = original.Inputs.filter(input => input.Phase?.endsWith('/actual-keeping-stop') && raw(input.Hex).length === 2 && u16(raw(input.Hex),0) === 52904);
  const terminal = terminals[0], bytes = raw(terminal.Hex);
  return stops.length === 1 && stops[0].At > request.At && actions.some(frame => frame.At < stops[0].At) && stops[0].At <= terminal.At && bytes[8] === reason;
}

function nativeAttempt(run, skill) {
  const candidates = [];
  for (const [name, file] of run.files) {
    if (!/^(?:input-\d+-\d+-\d+|ordered-input-\d+-\d+-\d+)\.json$/.test(name)) continue;
    const original = file.value?.NativeInput ?? file.value;
    if (original?.Plan?.Skill === skill) candidates.push({ name, original });
  }
  if (!candidates.length) return bookTailAttempt(run, skill) ?? lanceChoiceAttempt(run, skill) ?? inspectDedicatedAttemptsForSurvey(run, skill);
  // Every actual repeated input remains visible. A later good input does not
  // erase an earlier refusal in this survey. No pass/release boolean is trusted.
  const outcomes = candidates.map(({ name, original }) => {
    const requests = original.Inputs.filter(input => input.Phase.endsWith('/actual-input'));
    if (!requests.length) return { sent: false, name, reason: [original.Outcome, original.Error].filter(value => typeof value === 'string' && value.length > 0).join('\n') || '准备阶段未发送技能输入' };
    requireThat(requests.length === 1, 'Ambiguous actual input');
    const request = requests[0], packet = raw(request.Hex), opcode = u16(packet, 0);
    requireThat(packet.length === 10 && [59811, 41097].includes(opcode) && u16(packet, 2) === skill, 'Unsupported/foreign actual request shape');
    if (!original.Receipt) return { sent: true, name, request, opcode, failed: false, released: false, reason: '真实技能输入已发送，但没有收齐Receipt；释放未证' };
    requireThat(original.Receipt.Character === run.actor && original.Receipt.Skill === skill, 'Foreign native receipt');
    if (original.Receipt.RequestHex) requireThat(original.Receipt.RequestHex.toUpperCase() === request.Hex.toUpperCase(), 'Raw request and receipt differ');
    const ended = original.ReleaseObservation?.EndedAt ?? original.Receipt.ObservationEndTimestamp;
    const frames = original.Frames.filter(frame => frame.At >= request.At && frame.At <= ended);
    for (const frame of frames) {
      const bytes = raw(frame.Hex); requireThat(u16(bytes, 0) === frame.Opcode, 'Native opcode mismatch');
      requireThat(run.whole.some(entry => entry.Character === run.actor && entry.Id === frame.Opcode && entry.Hex.toUpperCase() === frame.Hex.toUpperCase()), 'Focused native frame absent from whole own stream');
    }
    const starts = frames.filter(frame => frame.Opcode === 40994 && raw(frame.Hex).length === 14 && u16(raw(frame.Hex), 2) === skill);
    const refused = starts.some(frame => raw(frame.Hex)[12] === 0);
    const failures = frames.filter(frame => frame.Opcode === 1978 && raw(frame.Hex).length === 10 && u32(raw(frame.Hex), 2) === opcode);
    const accepted = starts.some(frame => raw(frame.Hex)[12] === 1);
    const actions = frames.filter(frame => [16863, 42606].includes(frame.Opcode) && actionSkill(raw(frame.Hex)) === skill);
    const results = frames.filter(frame => frame.Opcode === 8941 && raw(frame.Hex).length === 26 && u16(raw(frame.Hex), 2) === skill && u32(raw(frame.Hex), 8) === run.actor);
    const hp = original.Plan.Recovery === true ? frames.filter(frame => frame.Opcode === 53742 && raw(frame.Hex).length === 12 && u32(raw(frame.Hex), 2) === run.actor && u16(raw(frame.Hex), 6) === 0 && raw(frame.Hex).readInt32LE(8) > 0) : null;
    const effectNote = hp === null ? '' : hp.length ? `本次观察窗已见本人HP正增量${hp.length}次/合计${hp.reduce((sum, frame) => sum + raw(frame.Hex).readInt32LE(8), 0)}；来源归属与完整回血效果待核` : '本次原生观察窗未见本人HP正增量，回血效果待核';
    const terminals = frames.filter(frame => { const bytes = raw(frame.Hex); return frame.Opcode === 63186 && bytes.length === 9 && u32(bytes, 2) === run.actor && u16(bytes, 6) === skill; });
    const normalKeeping = correlatedNormalKeeping(run, original, skill, request, actions, terminals);
    const cancelled = terminals.length > 0 && !normalKeeping && original.ReleaseObservation?.Context?.KeepingInput === false;
    const uncertainKeeping = terminals.length > 0 && !normalKeeping && !cancelled;
    const cancellationReason = !normalKeeping && terminals.length ? terminals.map(frame => `原生S63186取消：actor=${run.actor},skill=${skill},reason=${raw(frame.Hex)[8]},raw=${frame.Hex}；${cancelled ? '本次普通释放无实际StopKeeping关联' : '未建立正常StopKeeping严格关联，释放未证'}`).join('\n') : '';
    const log = run.files.get('wrapper-map-whole-append.log')?.bytes.toString('utf8') ?? '';
    const requestTime = date(request.Utc).valueOf(), endTime = date(original.ReleaseObservation?.EndedUtc ?? run.wrapper.Ended).valueOf();
    const aborts = log.split(/\r?\n/).filter(line => {
      const match = line.match(/^\[([^\]]+)\] local targeted skill aborted: skill=(\d+), cast=(\d+), source=0x([A-Fa-f0-9]+), target=0x[A-Fa-f0-9]+, reason=(.+)$/);
      return match && Number(match[2]) === skill && parseInt(match[4], 16) === run.actor && Date.parse(match[1]) >= requestTime && Date.parse(match[1]) <= endTime;
    });
    return { sent: true, name, request, opcode, failed: refused || failures.length > 0 || aborts.length > 0 || cancelled,
      released: accepted && (actions.length > 0 || results.length > 0) && !uncertainKeeping,
      reason: refused ? '原生S40994明确拒绝' : failures.length ? `原生S1978拒绝本次C${opcode}请求` : [cancellationReason, ...aborts].filter(Boolean).join('\n'),
      observation: original.ReleaseObservation, effectNote };
  });
  const sent = outcomes.filter(value => value.sent), failure = sent.find(value => value.failed);
  const effectNotes = [...new Set(outcomes.map(value => value.effectNote).filter(Boolean))];
  if (failure) return { result: '失败', reason: [failure.reason, ...effectNotes].join('\n'), input: sent.map(value => `C${value.opcode}/${skill}`).join(', '), paths: candidates.map(value => value.name) };
  if (sent.some(value => value.released)) return { result: '已施放，待审核', reason: ['已见准确本体接纳及动作或结果；完整End、条件和实际效果等待独立审核', ...effectNotes].join('\n'), input: sent.map(value => `C${value.opcode}/${skill}`).join(', '), paths: candidates.map(value => value.name) };
  if (sent.length) return { result: '已发送，释放未证', reason: [...new Set(sent.map(value => value.reason).filter(Boolean)), '真实输入已发送，未取得准确本体动作或结果；不按工具退出或汇总布尔值判通过/失败'].join('\n'), input: sent.map(value => `C${value.opcode}/${skill}`).join(', '), paths: candidates.map(value => value.name) };
  return { result: '未执行：准备未完成', reason: outcomes.map(value => value.reason).join('\n'), input: '未发送技能输入', paths: candidates.map(value => value.name) };
}
// Pure parser export has no workbook authority; useful for bounded null-receipt checks.
export { nativeAttempt as inspectNativeAttemptsForSurvey };

async function reusePass(root, row, records) {
  const record = records.findLast(entry => keyFor(entry.ClassMask, entry.Branch, entry.SkillId) === row.Key);
  requireThat(record && record.Status === '已通过' && record.Batch === row.EvidenceBatch, 'Saved pass has no exact latest ledger record');
  requireThat(Array.isArray(record.EvidenceHashes) && same(record.Evidence, record.EvidenceHashes.map(entry => entry.Path)), 'Saved pass manifest differs');
  await exactFile(root, record.Review);
  for (const binding of record.EvidenceHashes) await exactFile(root, binding);
  return { result: '沿用已通过', reason: row.Issue || '沿用原表当前来源策略下仍有效的正式审核；本轮未重跑', input: '沿用已保存真实输入', evidence: record.Batch, checked: date(record.VerifiedAt), batch: record.Batch };
}

async function selectionPreparationTimeouts(root, descriptor, journal, baselineView) {
  const blocked = new Map(), directories = new Set();
  for (const declaration of descriptor.SelectionPreparations ?? []) {
    requireThat(/^work\/logs\/\d{8}\/retained-expert-selection-[A-Za-z0-9-]+$/.test(declaration.Directory) && !directories.has(declaration.Directory), 'Unique exact selection-preparation directory required');
    directories.add(declaration.Directory);
    const members = (await fs.readdir(path.resolve(root, declaration.Directory), { withFileTypes: true })).filter(entry => entry.isFile()).map(entry => entry.name).sort();
    requireThat(same(members, declaration.Files.map(binding => path.posix.basename(binding.Path)).sort()), 'Complete selection-preparation file membership changed');
    const files = new Map();
    for (const binding of declaration.Files) {
      requireThat(path.posix.dirname(binding.Path) === declaration.Directory && !files.has(path.posix.basename(binding.Path)), 'Duplicate/foreign selection-preparation evidence');
      files.set(path.posix.basename(binding.Path), await exactFile(root, binding));
    }
    const get = name => { requireThat(files.has(name), `Missing original selection-preparation ${name}`); return files.get(name).value; };
    const entries = journal.filter(document => document.Kind === 'retained21-alternate-branch-survey').flatMap(document => document.Rows ?? []).filter(row => row.SelectionDirectory?.replaceAll('\\', '/') === declaration.Directory);
    requireThat(entries.length === 1, 'Selection preparation must match one exact bound alternate journal row');
    const entry = entries[0], config = get('configuration.json'), result = get('result.json'), native = get('native-whole.json'), release = get('release.json'), wrapper = get('wrapper-batch.json');
    const before = (await exactFile(root, declaration.BeforeInspection)).value, after = (await exactFile(root, declaration.AfterInspection)).value;
    requireThat(entry.Completed && entry.SelectionExitCode === 1 && wrapper.ExitCode === 1 && entry.RunDirectory === null && entry.NativeExitCode === null && entry.FinalInspection === null && entry.RequestedSkills.length === 0, 'This boundary requires a completed preparation failure with no skill survey or retry');
    requireThat(entry.FreshBeforeSelection?.replaceAll('\\', '/') === declaration.BeforeInspection.Path && entry.AfterSelectionInspection?.replaceAll('\\', '/') === declaration.AfterInspection.Path && entry.SelectionResult?.replaceAll('\\', '/') === declaration.Directory + '/result.json', 'Selection preparation inspector/result paths differ from bound journal');
    requireThat(config.Id === entry.Identity.CharacterId && config.AccountId === entry.Identity.AccountId && config.ClassMask === entry.Identity.ClassMask && config.TargetBranch === entry.TargetBranch && config.ExpectedSelected === entry.PriorSelectedBranch && config.TargetBranch === 1 - config.ExpectedSelected && wrapper.TargetBranch === config.TargetBranch && wrapper.ExpectedSelected === config.ExpectedSelected && result.TargetBranch === config.TargetBranch && result.ExpectedSelected === config.ExpectedSelected && result.ClassMask === config.ClassMask, 'Selection preparation identity/target differs');
    requireThat(result.Status === 'unproven' && result.Records.length === 0 && result.ExpectedAfter === null && result.ActualPostConfirmedSkills === null && Object.keys(result.Checks).length === 0, 'Preparation timeout cannot claim a proven selection or skill');
    requireThat(Object.hasOwn(native, 'Input') && native.Input === null && native.ActualBeforeSkills === null && native.ActualAfterSkills === null && Array.isArray(native.Frames) && Array.isArray(native.Errors) && native.Errors.length === 0, 'No actual C64683 input must have been recorded');
    requireThat(typeof result.PrimaryError === 'string' && result.PrimaryError.includes('TaskCanceledException') && result.PrimaryError.includes('WaitPublished') && typeof result.VerificationError === 'string' && result.VerificationError.includes('There was no actual selection input.'), 'Exact original preselection publication timeout is required');
    requireThat(release.Confirmed === true && release.Retained === true && release.CleanupError === null && result.CleanupError === null && same(result.BeforeOwner, release.Before) && same(result.Released, release.Released) && release.Released.OwnerPresent === false && release.Released.LeaseUntilUtcMs === 0 && release.Released.OwnerEpoch === release.Before.OwnerEpoch + 1, 'Preparation attempt must have its exact normal Confirmed release');
    for (const inspection of [before, after]) {
      requireThat(inspection.Passed === true && inspection.ReadOnly === true && inspection.ArchiveConfirmed === true && inspection.Retained === true && inspection.NativeSessionOpened === false && inspection.Identity.Id === config.Id && inspection.Identity.AccountId === config.AccountId && inspection.Identity.ClassId === config.ClassMask && inspection.Snapshot.Profile.WeaponExpert.SelectedBranch === config.ExpectedSelected, 'Actual inspector identity/selected branch is not unchanged');
    }
    requireThat(same(before.After, release.Before) && same(after.Before, release.Released) && same(after.After, release.Released), 'Inspector and selection release fences differ');
    for (const field of ['Profile', 'Inventory', 'Currencies']) requireThat(same(result.Before[field], result.After[field]) && same(before.Snapshot[field], result.Before[field]) && same(after.Snapshot[field], result.After[field]), `Preparation timeout changed actual retained ${field}`);
    for (const append of wrapper.Appends) {
      const file = files.get(append.File);
      requireThat(file && sha(file.bytes) === normHash(append.Sha256) && file.bytes.length === append.End - append.Start, 'Complete selection-preparation runtime append changed');
      requireThat(!file.bytes.toString('utf8').includes('C->S message=64683'), 'Runtime log contains a real selection input; this unsent boundary is inapplicable');
    }
    for (const row of baselineView.Skills.filter(row => row.ClassMask === config.ClassMask && row.BranchValue === config.TargetBranch)) blocked.set(row.Key, { entry, declaration, actualSelected: config.ExpectedSelected, primaryError: result.PrimaryError });
  }
  return blocked;
}

// Pure selection only. Actual observations still pass loadRun/nativeAttempt.
// An unrequested planning row cannot erase an older observed skill context.
function selectSurveyContexts(runs) {
  const latest = new Map(), entryFailures = new Map();
  for (const run of runs) {
    if (run.entryFailure) {
      const key = `${run.mask}:${run.branch}`, previous = entryFailures.get(key);
      if (!previous || previous.run.ended < run.ended) entryFailures.set(key, { run, plan: null });
      continue;
    }
    for (const plan of run.matrix) {
      const hasActualInput = [...run.files].some(([name, file]) => {
        if (!/^(?:input-\d+-\d+-\d+|ordered-input-\d+-\d+-\d+)\.json$/.test(name)) return false;
        const original = file.value?.NativeInput ?? file.value;
        return original?.Plan?.Skill === plan.Skill && Array.isArray(original.Inputs)
          && original.Inputs.some(input => typeof input.Phase === 'string' && input.Phase.endsWith('/actual-input'));
      });
      if (plan.Requested !== true && !hasActualInput && !bookTailAttempt(run, plan.Skill) && !lanceChoiceAttempt(run, plan.Skill) && !hasActualDedicatedInputForSurvey(run, plan.Skill)) continue;
      const key = keyFor(run.mask, run.branch, plan.Skill), previous = latest.get(key);
      if (!previous || previous.run.ended < run.ended) latest.set(key, { run, plan });
      else requireThat(previous.run.ended > run.ended, 'Two runs have ambiguous equal completion times');
    }
  }
  return { latest, entryFailures };
}
// This pure selector carries no workbook mutation authority.
export { selectSurveyContexts as inspectSurveyContextSelection };

export async function verifyAndDeriveSurvey({ root, descriptorPath, descriptorSha256, expectedWorkbookSha256, expectedViewSha256, expectedLedgerSha256, baselineView, previousProof, originalWorkbookPath, currentLedgerPath = 'docs/modules/combat-skill-release-acceptance.json' }) {
  const descriptorBinding = { Path: descriptorPath, Sha256: descriptorSha256 }, descriptor = (await exactFile(root, descriptorBinding)).value;
  requireThat(descriptor.SchemaVersion === 1 && descriptor.Kind === 'all21-native-skill-survey' && /^[A-Za-z0-9-]+$/.test(descriptor.Batch), 'Explicit survey schema/batch required');
  requireThat(!('Items' in descriptor) && !('Status' in descriptor) && !('Outcomes' in descriptor), 'Survey cannot self-assert statuses');
  requireThat(normHash(descriptor.Baseline.Workbook.Sha256) === normHash(expectedWorkbookSha256) && normHash(previousProof.Sha256) === normHash(expectedWorkbookSha256), 'Exact imported workbook baseline required');
  const book = await exactFile(root, descriptor.Baseline.Workbook), savedView = await exactFile(root, descriptor.Baseline.View);
  requireThat([descriptor.Baseline.Workbook.Path, descriptor.Baseline.View.Path, descriptor.Baseline.Ledger.Path].every(name => name.startsWith('work/tmp/')), 'Survey baselines must be immutable evidence snapshots under work/tmp');
  await exactFile(root, { Path: originalWorkbookPath, Sha256: expectedWorkbookSha256 });
  await exactFile(root, { Path: currentLedgerPath, Sha256: expectedLedgerSha256 });
  requireThat(sha(book.bytes) === normHash(expectedWorkbookSha256) && sha(savedView.bytes) === normHash(expectedViewSha256) && normHash(previousProof.ViewSha256) === normHash(expectedViewSha256) && same(savedView.value, baselineView), 'Saved view/readback differs');
  requireThat(normHash(descriptor.Baseline.Ledger.Sha256) === normHash(expectedLedgerSha256), 'Explicit exact ledger baseline required');
  const ledger = await readLedger(root, descriptor.Baseline.Ledger), inventory = (await exactFile(root, { Path: baselineView.InventorySource, Sha256: baselineView.InventorySha256 })).value;
  const journalBindings = descriptor.Journals ?? (descriptor.Journal ? [descriptor.Journal] : []), journal = [];
  requireThat(Array.isArray(journalBindings), 'Explicit bound journal collection required');
  for (const binding of journalBindings) {
    const document = (await exactFile(root, binding)).value;
    requireThat(['retained21-actual-first-selected-branch-survey', 'retained21-alternate-branch-survey'].includes(document.Kind), 'Unknown native journal capability');
    journal.push(document);
  }
  const runs = [], directories = new Set();
  for (const declaration of descriptor.Runs) {
    requireThat(!directories.has(declaration.Directory), 'Duplicate native run declaration'); directories.add(declaration.Directory);
    runs.push(await loadRun(root, declaration, inventory, journal));
  }
  const { latest, entryFailures } = selectSurveyContexts(runs);
  const alternateBlocked = new Map();
  for (const alternate of journal.filter(document => document.Kind === 'retained21-alternate-branch-survey')) {
    requireThat(journalBindings.some(binding => normHash(binding.Sha256) === normHash(alternate.FirstPass?.Sha256)), 'Alternate journal lacks its exact original first-pass snapshot');
    for (const entry of alternate.Rows ?? []) {
      if (entry.Disposition !== 'same-character-entry-eof/alternate-not-executed') continue;
      requireThat(entry.Completed && entry.RunDirectory === null && entry.NativeExitCode === null && entry.SelectionDirectory === null && entry.FreshBeforeSelection === null, 'Alternate not-executed must not contain a real retry or selection');
      const first = runs.filter(run => run.entryFailure && run.actor === entry.Identity.CharacterId && run.member.AccountId === entry.Identity.AccountId && run.mask === entry.Identity.ClassMask);
      requireThat(first.length === 1, 'Alternate EOF boundary needs one exact original same-character actual EOF run');
      const original = first[0], afterPath = original.entryFailure.journalEntry.AfterInspection ?? original.entryFailure.journalEntry.FinalInspection;
      requireThat(entry.OriginalAfterInspection?.replaceAll('\\', '/') === afterPath?.replaceAll('\\', '/') && entry.PriorSelectedBranch === original.branch && entry.TargetBranch === 1 - original.branch, 'Alternate target must be the unselected opposite of the actual released Profile');
      const declaredFailures = entry.FirstPassFailures ?? [];
      requireThat(declaredFailures.length > 0, 'Alternate EOF must preserve original precise failure evidence');
      for (const failure of declaredFailures) {
        const relative = path.isAbsolute(failure.File.Path) ? path.relative(root, failure.File.Path).replaceAll('\\', '/') : failure.File.Path.replaceAll('\\', '/');
        const value = (await exactFile(root, { Path: relative, Sha256: failure.File.Sha256 })).value;
        requireThat(relative.startsWith(original.declaration.Directory + '/') && value.Error === failure.Error && value.Error.includes('EndOfStreamException') && /Role\.(EnterZone|Connect)/.test(value.Error), 'Alternate EOF failure is not the exact original same-character cause');
      }
      for (const row of baselineView.Skills.filter(row => row.ClassMask === original.mask && row.BranchValue === entry.TargetBranch)) alternateBlocked.set(row.Key, { entry, original });
    }
  }
  const preparationBlocked = await selectionPreparationTimeouts(root, descriptor, journal, baselineView);
  const rows = [];
  for (const row of baselineView.Skills) {
    const matched = latest.get(row.Key) ?? entryFailures.get(`${row.ClassMask}:${row.BranchValue}`); let outcome, checked = new Date(), evidence = '';
    if (matched) {
      const { run, plan } = matched;
      if (run.entryFailure) {
        rows.push({ Key: row.Key, CheckedAt: run.ended.toISOString(), Result: '未执行：进场断线', Reason: run.entryFailure.reason, Input: '未发送技能输入', Evidence: `${path.posix.basename(run.declaration.Directory)} / ${run.entryFailure.evidence.join(', ')}`, Batch: run.wrapper.Run });
        continue;
      }
      const releaseRow = run.bySkill.get(row.SkillId);
      requireThat(releaseRow && releaseRow.Character === run.actor, 'Complete survey release row is missing');
      outcome = nativeAttempt(run, row.SkillId); checked = run.ended;
      if (!outcome && row.Status === '已通过') {
        outcome = await reusePass(root, row, ledger.Records);
      } else if (!outcome) {
        requireThat(releaseRow.InputSent === false && !(releaseRow.Attempts ?? []).some(value => value.InputSent), 'Claimed actual input lacks original native evidence');
        const needsDedicated = plan.InputSupported === false && plan.Reason === 'current-initial-common-ability-requires-dedicated-native-route';
        const reason = needsDedicated ? '需既有专项流程' : plan.InputSupported === false ? `入口未覆盖：${plan.Reason}` : plan.NativeRegisteredValue === 0 ? '当前实际未登记' : plan.Requested === false ? null : '未完成合法条件或准备';
        const interrupted = plan.Requested === true && plan.InputSupported === true && plan.NativeRegisteredValue > 0 && run.batchAborted;
        outcome = interrupted ? { result: '未执行：前项错误导致批次中止', reason: `该项无技能输入原件；同批已有输入Error且wrapper失败，保留批次异常：${run.batchAborted.error}`, input: '未发送技能输入', paths: [run.batchAborted.failure, ...run.batchAborted.inputs, 'wrapper-batch.json'] } : { result: reason ? `未执行：${reason}` : '未巡检', reason: needsDedicated ? `本轮普通流程未执行，需既有专用入口；原始规划诊断：${plan.Reason}` : plan.Reason || '本轮尚未选择该技能', input: '未发送技能输入', paths: [`input-matrix-${run.actor}.json`, 'release-acceptance.json'] };
      }
      evidence = outcome.evidence ?? `${path.posix.basename(run.declaration.Directory)} / ${(outcome.paths ?? []).join(', ')}`;
      checked = outcome.checked ?? checked;
      // A fresh failure remains visible even if an older acceptance was green.
    } else if (row.Status === '已通过') {
      outcome = await reusePass(root, row, ledger.Records); evidence = outcome.evidence; checked = outcome.checked;
    } else if (alternateBlocked.has(row.Key)) {
      const { entry, original } = alternateBlocked.get(row.Key);
      outcome = { result: '未执行：同角色进场断线', reason: '同一真实角色首轮在进场阶段EOF；另一支未切换、未再进场、未发送技能。保留首轮原因，未证明目标分支来源或释放行为', input: '未发送技能输入', batch: `survey-pass2-${entry.Profession}` };
      checked = date(entry.Completed); evidence = `${path.posix.basename(original.declaration.Directory)} / failure-${original.actor}.json / alternate-not-executed`;
    } else if (preparationBlocked.has(row.Key)) {
      const { entry, declaration, actualSelected, primaryError } = preparationBlocked.get(row.Key);
      outcome = { result: '未执行：切支准备等待超时', reason: `切支前WaitPublished等待发布超时，未发送C64683；实际仍为分支${actualSelected}，未启动目标分支技能巡检。原始原因：${primaryError}`, input: '未发送切支或技能输入', batch: `survey-pass2-${entry.Profession}` };
      checked = date(entry.Completed); evidence = `${path.posix.basename(declaration.Directory)} / native-whole.json Input=null / result.json / release.json`;
    } else {
      outcome = { result: '未巡检', reason: '当前尚无该上下文的本轮真实计划/输入；不把静态提名或未选分支当成已巡检', input: '未发送技能输入' };
    }
    rows.push({ Key: row.Key, CheckedAt: outcome.result === '未巡检' ? '' : checked.toISOString(), Result: outcome.result, Reason: outcome.reason, Input: outcome.input, Evidence: evidence, Batch: outcome.batch ?? (matched ? matched.run.wrapper.Run : descriptor.Batch) });
  }
  const prepared = freeze({ SchemaVersion: 1, Kind: 'derived-native-skill-survey-columns', Descriptor: descriptorBinding, Baseline: descriptor.Baseline, Rows: rows,
    Boundary: 'Only M:R survey observations. No acceptance pass, denominator, ledger, business state, full-effect or GUI claim.' });
  verifiedSurveys.add(prepared); return prepared;
}

function snapshot(workbook, view) {
  requireThat(same([0, 1, 2].map(index => workbook.worksheets.getItemAt(index).name), ['职业进度', '技能验收', '联动来源']), 'Original three tabs required');
  let fourth = null; try { fourth = workbook.worksheets.getItemAt(3); } catch { /* original three tabs */ }
  requireThat(!fourth?.name, 'Extra worksheet is forbidden');
  const specs = [['职业进度', 'A1:H31'], ['技能验收', `A1:L${view.Skills.length + 5}`], ['联动来源', `A1:G${view.Sources.length + 5}`]];
  const result = specs.map(([name, address]) => { const range = workbook.worksheets.getItem(name).getRange(address); return { name, address, values: range.values, formulas: range.formulas }; });
  const count = result.flatMap(value => value.formulas.flat()).filter(value => typeof value === 'string' && value.replace(/^=/, '').trim()).length;
  requireThat(count === 133, 'Original formula count must remain 133');
  return JSON.stringify(result);
}

export function applySurveyColumns({ workbook, baselineView, derived }) {
  requireThat(verifiedSurveys.has(derived) && derived.Kind === 'derived-native-skill-survey-columns' && derived.Rows.length === baselineView.Skills.length, 'Only this same live module invocation may apply its immutable derived survey; JSON is not authority');
  const fixedResults = ['沿用已通过', '已施放，待审核', '失败', '未巡检', '已发送，释放未证'];
  requireThat(derived.Rows.every(row => typeof row.Result === 'string' && (fixedResults.includes(row.Result) || (row.Result.startsWith('未执行：') && row.Result.length > 4))), 'Every survey result must belong to the five fixed categories or nonexecution with an explicit reason');
  verifiedSurveys.delete(derived);
  const before = snapshot(workbook, baselineView), sheet = workbook.worksheets.getItem('技能验收'), last = baselineView.Skills.length + 5;
  const keyRows = new Map(sheet.getRange(`L6:L${last}`).values.map((row, index) => [String(row[0]), index + 6]));
  requireThat(keyRows.size === baselineView.Skills.length && baselineView.Skills.every(row => keyRows.has(row.Key)), 'Actual saved Key membership differs');
  sheet.getRange('M5:R5').values = [HEADERS];
  sheet.getRange('M5:R5').format = { fill: '#243A53', font: { name: 'Microsoft YaHei', size: 11, bold: true, color: '#FFFFFF' }, horizontalAlignment: 'center', verticalAlignment: 'center', wrapText: true };
  const byKey = new Map(derived.Rows.map(row => [row.Key, row])); requireThat(byKey.size === derived.Rows.length, 'Duplicate derived survey Key');
  const values = sheet.getRange(`L6:L${last}`).values.map(([key]) => {
    const row = byKey.get(String(key)); requireThat(row, `Missing derived Key ${key}`);
    // Excel has no timezone: match the original book's explicit China-time convention.
    return [row.CheckedAt ? new Date(date(row.CheckedAt).valueOf() + 8 * 3600000) : '', ...[row.Result, row.Reason, row.Input, row.Evidence, row.Batch].map(cleanText)];
  });
  sheet.getRange(`M6:R${last}`).values = values;
  sheet.getRange(`M6:M${last}`).setNumberFormat('yyyy-mm-dd hh:mm');
  sheet.getRange(`M6:R${last}`).format.font = { name: 'Microsoft YaHei', size: 11, color: '#243447' };
  sheet.getRange(`N6:R${last}`).format.wrapText = true;
  sheet.getRange(`M6:R${last}`).format.verticalAlignment = 'center';
  for (const [column, width] of [['M', 19], ['N', 27], ['O', 62], ['P', 26], ['Q', 64], ['R', 25]]) sheet.getRange(`${column}5:${column}${last}`).format.columnWidth = width;
  // Row height must also accommodate the retained formal result and issue columns.
  sheet.getRange(`A6:R${last}`).format.autofitRows();
  // The SAME table owns the added columns so native sorting keeps Key/results aligned.
  const original = sheet.tables.getItem('SkillAcceptance'); original.resize(`A5:R${last}`);
  const progress = workbook.worksheets.getItem('职业进度');
  progress.getRange('I3').values = [['本轮巡检（含专项及未登记，先记录问题）']];
  progress.getRange('I5:N5').values = [['沿用已通过', '已施放待审核', '失败', '未执行', '待巡检', '已发送待核']];
  progress.getRange('I5:N5').format = { fill: '#243A53', font: { name: 'Microsoft YaHei', size: 11, bold: true, color: '#FFFFFF' }, horizontalAlignment: 'center', verticalAlignment: 'center', wrapText: true };
  progress.getRange('I6:N26').formulas = baselineView.Summary.map((_, index) => {
    const row = index + 6, owner = `$A${row}`, count = value => `COUNTIFS('技能验收'!$A$6:$A$${last},${owner},'技能验收'!$N$6:$N$${last},"${value}")`;
    return [`=${count('沿用已通过')}`, `=${count('已施放，待审核')}`, `=${count('失败')}`,
      `=COUNTIFS('技能验收'!$A$6:$A$${last},${owner})-SUM(I${row}:K${row},M${row}:N${row})`,
      `=${count('未巡检')}`, `=${count('已发送，释放未证')}`];
  });
  progress.getRange('I28:N28').formulas = [['=SUM(I6:I26)', '=SUM(J6:J26)', '=SUM(K6:K26)', '=SUM(L6:L26)', '=SUM(M6:M26)', '=SUM(N6:N26)']];
  progress.getRange('I6:N28').setNumberFormat('#,##0');
  progress.getRange('I5:N28').format.columnWidth = 18;
  const status = sheet.getRange(`N6:N${last}`);
  status.conditionalFormats.deleteAll();
  status.conditionalFormats.addCustom('$N6="失败"', { fill: '#FBE7E5', font: { color: '#A12622' } });
  status.conditionalFormats.addCustom('$N6="未巡检"', { fill: '#FFF3D6', font: { color: '#7D5800' } });
  status.conditionalFormats.addCustom('LEFT($N6,4)="未执行："', { fill: '#EDF0F3', font: { color: '#576575' } });
  requireThat(snapshot(workbook, baselineView) === before, 'Survey changed original values, formulas, or tabs');
  const readback = sheet.getRange(`M6:R${last}`).values;
  requireThat(readback.length === values.length && readback.every((row, index) => row.slice(1).every((value, column) => String(value ?? '') === String(values[index][column + 1] ?? ''))), 'Survey readback differs');
  return { Descriptor: derived.Descriptor, SurveyRows: values.length, Columns: 'M:R', SurveySummaryColumns: 'I:N', OriginalValuesAnd133FormulasPreserved: true, AddedSurveyFormulaCount: 132, OriginalThreeTabsPreserved: true, OriginalTableName: original.name, Results: Object.fromEntries([...new Set(derived.Rows.map(row => row.Result))].map(result => [result, derived.Rows.filter(row => row.Result === result).length])) };
}
