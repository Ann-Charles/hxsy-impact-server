export function presentationPage() {
  return `<div class="presentation-intro"><div><span class="eyebrow">CLIENT RESOURCE EXPLORER</span><h2>找到资源，在角色身上试一次。</h2><p>按原始资源名和动作 ID 检索，播放结果在游戏客户端里查看。</p></div><span class="pill mono">18.0.1.58</span></div>
    <div class="presentation-layout"><section class="panel presentation-catalog" aria-label="资源目录">
      <div class="presentation-tabs" aria-label="资源类型"><button type="button" data-kind="effect" aria-pressed="true">光效</button><button type="button" data-kind="sound" aria-pressed="false">声音</button><button type="button" data-kind="action" aria-pressed="false">人物动作</button></div>
      <form class="search-form resource-search"><label class="search-input"><input name="keyword" aria-label="搜索资源" placeholder="资源名 / ID / 原文关键词" maxlength="100"></label><button class="button" type="submit">搜索</button></form>
      <label class="field resource-model" hidden><span>角色模型</span><select name="model" aria-label="角色模型"><option value="char/g.kfm">char/g.kfm</option><option value="char/b.kfm">char/b.kfm</option><option value="char/l.kfm">char/l.kfm</option><option value="char/s.kfm">char/s.kfm</option></select></label>
      <div class="resource-summary"><strong data-count>读取资源中…</strong><span class="mono" data-page-label></span></div>
      <p class="form-help resource-coverage" data-coverage></p><div class="table-scroll"><table><thead><tr><th scope="col" data-id-title>光效 ID</th><th scope="col">资源文件</th><th scope="col" data-meta-title>原始引用</th><th scope="col">操作</th></tr></thead><tbody data-resource-rows></tbody></table></div>
      <div class="resource-pagination"><button class="button secondary" type="button" data-prev disabled>上一页</button><span data-page-status></span><button class="button secondary" type="button" data-next disabled>下一页</button></div>
    </section><aside class="panel presentation-preview"><div class="eyebrow">IN-GAME PREVIEW</div><h2>客户端播放</h2><p class="form-help">先登录角色并完成入场；存活且脱离战斗后可测试。</p>
      <div class="resource-online-heading"><label for="presentation-character">在线角色</label><button class="text-link" type="button" data-refresh-online>刷新</button></div><select id="presentation-character" aria-label="在线角色"><option value="">读取在线角色中…</option></select><p class="form-help" data-online-status role="status"></p>
      <form data-preview-form><label class="field" data-effect-field><span data-effect-label>光效 ID</span><input name="effectId" type="number" min="1" max="2147483647" step="1" placeholder="从左侧选择或输入 ID" required></label>
      <label class="field" data-action-field hidden><span>动作 ID</span><input name="actionId" type="number" min="1" max="8388607" step="1" placeholder="从当前模型动作表中选择"></label>
      <label class="field" data-sound-field hidden><span>声音资源名</span><input name="soundStem" maxlength="64" pattern="[A-Za-z0-9_-]+" placeholder="例如 UI252，不含路径和扩展名"></label>
      <label class="field" data-seconds-field><span>光效持续时间 / 秒</span><input name="seconds" type="number" min="1" max="30" step="1" value="3" required></label>
      <p class="resource-action-note form-help" data-action-note hidden>当前原生动作消息会同时播放光效，请指定伴随光效 ID。此时间仅控制光效，动作及其自带效果由客户端资源决定。</p>
      <button class="button full-width" type="submit" data-play>发送到客户端</button><button class="button secondary full-width" type="button" data-stop hidden>停止 GM 声音</button><button class="button secondary full-width" type="button" data-retry hidden>确认原表现请求</button></form>
      <p class="resource-result" role="status" aria-live="polite" data-result>选择资源后可发送测试。资源缺失、静音或模型不匹配时可能无表现。</p>
      <div class="resource-command"><span class="eyebrow">GAME CHAT COMMAND</span><code data-command>选择或输入资源</code><button type="button" class="text-link" data-copy>复制命令</button></div>
      <details class="resource-details"><summary>原始来源与定位</summary><div data-detail>从目录选择一项查看来源。</div></details>
    </aside></div>`;
}

export function bindPresentation(view, { request, record, toast }) {
  const el = selector => view.querySelector(selector);
  const form = el('[data-preview-form]');
  const input = name => form.elements.namedItem(name);
  const state = { kind: 'effect', model: 'char/g.kfm', page: 1, pages: 1, keyword: '', characters: [], sequence: 0, busy: false };
  let onlineSequence = 0;
  const pendingKey = 'impact-gm-presentation-pending';
  let pending = null;
  try { pending = JSON.parse(sessionStorage.getItem(pendingKey)); } catch { sessionStorage.removeItem(pendingKey); }
  const retain = value => {
    pending = value;
    if (value) sessionStorage.setItem(pendingKey, JSON.stringify(value)); else sessionStorage.removeItem(pendingKey);
    el('[data-retry]').hidden = !value;
    el('[data-play]').disabled = !!value; el('[data-stop]').disabled = !!value;
  };
  retain(pending);
  function command() {
    if (state.kind === 'sound') return input('soundStem').value ? `/gm sound ${input('soundStem').value}` : '';
    if (!input('effectId').value) return '';
    return state.kind === 'action' ? (input('actionId').value ? `/gm action ${input('actionId').value} ${input('effectId').value} ${input('seconds').value}` : '')
      : `/gm effect ${input('effectId').value} ${input('seconds').value}`;
  }
  function syncCommand() { el('[data-command]').textContent = command() || '选择或输入资源'; }
  function syncFields() {
    const action = state.kind === 'action', sound = state.kind === 'sound';
    for (const [selector, show] of [['[data-effect-field]', !sound], ['[data-seconds-field]', !sound], ['[data-action-field]', action], ['[data-action-note]', action], ['[data-sound-field]', sound], ['[data-stop]', sound], ['.resource-model', action]]) el(selector).hidden = !show;
    for (const name of ['effectId', 'seconds']) { input(name).disabled = sound; input(name).required = !sound; }
    input('actionId').disabled = !action; input('actionId').required = action;
    input('soundStem').disabled = !sound; input('soundStem').required = sound;
    el('[data-effect-label]').textContent = action ? '伴随光效 ID' : '光效 ID';
    el('[data-id-title]').textContent = action ? '动作 ID' : sound ? '资源名' : '光效 ID';
    el('[data-meta-title]').textContent = action ? 'KF 序列' : '原始引用';
    syncCommand();
  }
  function select(item, row) {
    view.querySelectorAll('[data-resource-rows] tr').forEach(tr => tr.classList.toggle('selected', tr === row));
    if (state.kind === 'effect') input('effectId').value = item.id ?? '';
    else if (state.kind === 'action') input('actionId').value = item.id ?? '';
    else input('soundStem').value = item.key;
    const detail = el('[data-detail]'); detail.replaceChildren();
    const heading = document.createElement('p'); heading.textContent = `${item.resource} · ${item.referenceCount} 处引用`; detail.append(heading);
    for (const reference of item.references) {
      const block = document.createElement('div'); block.className = 'resource-source';
      const title = document.createElement('strong'); title.textContent = `${reference.source} / ${reference.section}`;
      const locator = document.createElement('p'); locator.textContent = `${reference.clientKey} · ${reference.byteOffset != null ? `字节偏移 ${reference.byteOffset}` : `源行 ${reference.sourceRow}`}`;
      const hash = document.createElement('code'); hash.textContent = reference.sourceSha256;
      block.append(title, locator, hash);
      if (reference.fields.length) {
        const fields = document.createElement('ol');
        reference.fields.forEach(value => { const li = document.createElement('li'); li.textContent = value || '（空）'; fields.append(li); });
        block.append(fields);
      }
      detail.append(block);
    }
    if (item.referenceCount > item.references.length) { const note = document.createElement('p'); note.textContent = `展示前 ${item.references.length} 处原始引用。`; detail.append(note); }
    el('[data-result]').textContent = item.playable ? `已选 ${item.resource}。点击发送后在游戏里查看。` : `已选 ${item.resource}。此引用尚无可直接发送的原生 ID，请查看来源；不会自动猜测映射。`;
    syncCommand();
  }
  async function load() {
    const sequence = ++state.sequence;
    el('[data-count]').textContent = '读取资源中…';
    el('[data-resource-rows]').replaceChildren();
    el('[data-coverage]').textContent = '';
    el('[data-page-label]').textContent = '';
    el('[data-page-status]').textContent = '';
    el('[data-prev]').disabled = true; el('[data-next]').disabled = true;
    try {
      const query = new URLSearchParams({ kind: state.kind, model: state.model, keyword: state.keyword, page: String(state.page), pageSize: '25' });
      const { body } = await request(`/api/gm/presentation/resources?${query}`, { timeoutMs: 30000 });
      if (sequence !== state.sequence) return;
      state.pages = body.pages;
      el('[data-count]').textContent = `${body.total.toLocaleString('zh-CN')} 项${state.keyword ? '匹配' : '资源'}`;
      el('[data-page-label]').textContent = state.kind === 'action' ? state.model : state.kind === 'sound' ? 'SCENE REFERENCES' : 'EFFECT.INI';
      el('[data-coverage]').textContent = body.coverage;
      el('[data-page-status]').textContent = `${body.page} / ${body.pages}`;
      const rows = el('[data-resource-rows]'); rows.replaceChildren();
      if (!body.items.length) {
        const row = document.createElement('tr'), cell = document.createElement('td'); cell.colSpan = 4; cell.textContent = '没有匹配资源，请换一个关键词。'; row.append(cell); rows.append(row);
      }
      for (const item of body.items) {
        const row = document.createElement('tr');
        for (const value of [item.id ?? item.key, item.resource, state.kind === 'action' ? item.sequenceId : `${item.referenceCount} 处`]) {
          const cell = document.createElement('td'); cell.textContent = String(value); cell.className = 'mono'; row.append(cell);
        }
        const cell = document.createElement('td'), button = document.createElement('button');
        button.className = 'button secondary resource-select'; button.type = 'button'; button.textContent = item.playable ? '选择' : '查看';
        button.setAttribute('aria-label', `选择 ${item.key} ${item.resource}`); button.addEventListener('click', () => select(item, row)); cell.append(button); row.append(cell); rows.append(row);
      }
      el('[data-prev]').disabled = state.page <= 1; el('[data-next]').disabled = state.page >= state.pages;
    } catch (error) {
      if (sequence !== state.sequence) return;
      el('[data-count]').textContent = '读取失败'; el('[data-coverage]').textContent = error.message;
      el('[data-resource-rows]').replaceChildren(); el('[data-page-status]').textContent = '';
    }
  }
  async function online() {
    const sequence = ++onlineSequence, selector = el('#presentation-character'), previous = selector.value;
    el('[data-online-status]').textContent = '读取在线角色中…';
    try {
      const { body } = await request('/api/gm/presentation/online', { timeoutMs: 12000 });
      if (sequence !== onlineSequence) return;
      state.characters = body.characters;
      selector.replaceChildren(new Option('请选择在线角色', ''));
      for (const character of body.characters) selector.add(new Option(`${character.name} · Lv.${character.level} · ${character.ready ? character.scene : '入场中'}`, String(character.characterId)));
      if (body.characters.some(character => String(character.characterId) === previous)) selector.value = previous;
      else if (body.characters.length === 1) selector.value = String(body.characters[0].characterId);
      el('[data-online-status]').textContent = body.characters.length ? `${body.characters.length} 个在线角色；发送前服务端会再次检查状态。` : '暂无在线角色。资源目录可继续浏览。';
      syncCharacter();
    } catch (error) {
      if (sequence !== onlineSequence) return;
      state.characters = []; selector.replaceChildren(new Option('游戏服未连接', ''));
      el('[data-online-status]').textContent = error.message;
    }
  }
  function syncCharacter() {
    const character = state.characters.find(item => String(item.characterId) === el('#presentation-character').value);
    if (character?.model && character.model !== state.model) {
      state.model = character.model; el('[name="model"]').value = character.model;
      input('actionId').value = ''; state.page = 1; syncCommand();
      if (state.kind === 'action') void load();
    }
  }
  async function play(stop = false, retry = false) {
    if (state.busy) return;
    if (pending && !retry) { toast('请先确认原表现请求，避免重复发送。'); return; }
    const characterId = Number(el('#presentation-character').value);
    if (!retry && (!Number.isSafeInteger(characterId) || characterId <= 0)) { toast('请先选择在线角色。'); return; }
    const payload = { characterId, kind: stop ? 'soundstop' : state.kind };
    if (!stop && state.kind !== 'sound') { payload.effectId = Number(input('effectId').value); payload.seconds = Number(input('seconds').value); }
    if (!stop && state.kind === 'action') { payload.actionId = Number(input('actionId').value); payload.model = state.model; }
    if (!stop && state.kind === 'sound') payload.soundStem = input('soundStem').value.trim();
    const submission = retry ? pending : { requestId: crypto.randomUUID(), payload };
    if (!submission) return;
    retain(submission); el('[data-retry]').disabled = true;
    state.busy = true; el('[data-play]').disabled = true; el('[data-stop]').disabled = true;
    el('[data-result]').textContent = '正在发送，请在游戏客户端观察…';
    try {
      const { body } = await request('/api/gm/presentation/preview', { method: 'POST', headers: { 'X-GM-Request-Id': submission.requestId }, body: submission.payload, timeoutMs: 25000 });
      retain(null); el('[data-result]').textContent = body.message; record('resources', submission.payload.kind, body.message);
    } catch (error) { if ([400, 403, 404, 409, 415].includes(error.status)) retain(null); el('[data-result]').textContent = `${error.message}${pending ? ' 请使用原请求确认结果。' : ''}`; record('resources', submission.payload.kind, error.message); }
    finally { state.busy = false; el('[data-play]').disabled = !!pending; el('[data-stop]').disabled = !!pending; el('[data-retry]').disabled = false; }
  }
  el('[data-retry]').addEventListener('click', () => play(false, true));
  view.querySelectorAll('[data-kind]').forEach(button => button.addEventListener('click', () => {
    if (state.kind === button.dataset.kind) return;
    state.kind = button.dataset.kind; state.page = 1; state.keyword = ''; el('[name="keyword"]').value = '';
    view.querySelectorAll('[data-kind]').forEach(tab => tab.setAttribute('aria-pressed', String(tab === button)));
    el('[data-detail]').textContent = '从目录选择一项查看来源。'; syncFields(); void load();
  }));
  el('.resource-search').addEventListener('submit', event => { event.preventDefault(); state.keyword = el('[name="keyword"]').value.trim(); state.page = 1; void load(); });
  el('[name="model"]').addEventListener('change', event => { state.model = event.target.value; input('actionId').value = ''; state.page = 1; syncCommand(); void load(); });
  el('[data-prev]').addEventListener('click', () => { if (state.page > 1) { state.page--; void load(); } });
  el('[data-next]').addEventListener('click', () => { if (state.page < state.pages) { state.page++; void load(); } });
  el('[data-refresh-online]').addEventListener('click', () => void online());
  el('#presentation-character').addEventListener('change', syncCharacter);
  form.addEventListener('input', syncCommand);
  form.addEventListener('submit', event => { event.preventDefault(); void play(); });
  el('[data-stop]').addEventListener('click', () => void play(true));
  el('[data-copy]').addEventListener('click', async () => {
    if (!command()) { toast('先选择或输入资源。'); return; }
    try { await navigator.clipboard.writeText(command()); toast('GM 命令已复制。'); }
    catch { toast('无法写入剪贴板，可手动选中下方命令复制。'); }
  });
  syncFields(); void load(); void online();
}
