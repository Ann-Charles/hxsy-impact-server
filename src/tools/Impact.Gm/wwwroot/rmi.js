const $ = (selector) => document.querySelector(selector);
const stageLabels = { connected: '已接入业务子集', parsedOnly: '仅解析', rejectOnly: '显式拒绝', codecOnly: '仅编码', unimplemented: '未实现', unknown: '待确认' };
const progressLabels = { pending: '已接入待实机', validated: '实机通过（子集）', remaining: '未接入' };
const v15Labels = { confirmed: '业务对应', candidate: '业务候选', sequence: '顺序 / 结构', unknown: '待确认' };
const evidenceLabels = { confirmed: '已确认', confirmedSubset: '实机子集', partial: '部分确认', candidate: '候选', pending: '待实机', unknown: '待确认', unannotated: '未注解', sequenceCandidate: '顺序候选' };
const kindLabels = { request: 'REQUEST', business: 'BUSINESS', data: 'DATA / TX', notification: 'RESPONSE', client: 'CLIENT', gap: 'GAP' };
const state = { data: null, items: [], byId: new Map(), filtered: [], module: '', page: 1, pageSize: 25, ascending: true, selected: null, detail: null, tab: 'overview', detailRequest: 0, sourceRequest: 0, loading: false };
const detailContent = $('#detail-content');
const mobileQuery = window.matchMedia('(max-width: 1279px)');
let detailAbort;
let sourceAbort;
let toastTimer;
let keywordTimer;

function el(tag, className, text) {
  const element = document.createElement(tag);
  if (className) element.className = className;
  if (text !== undefined && text !== null) element.textContent = String(text);
  return element;
}
function append(parent, ...children) {
  for (const child of children.flat()) if (child) parent.append(child);
  return parent;
}
function valueText(value) {
  if (value === undefined || value === null || value === '') return '未记录';
  if (typeof value === 'string' || typeof value === 'number' || typeof value === 'boolean') return String(value);
  return JSON.stringify(value, null, 2);
}
function labelFor(value) { return evidenceLabels[typeof value === 'object' ? value?.status : value] || valueText(typeof value === 'object' ? value?.status : value); }
function directionOf(item) { return String(item.direction || '').toUpperCase(); }
function validationOf(item) { return typeof item.clientValidation === 'object' ? item.clientValidation?.status : item.clientValidation; }
function idOf(item) { return item.id || `${item.channel}:${item.ordinal}`; }
function identityOf(item) { return `${directionOf(item) === 'C2S' ? 'C' : directionOf(item) === 'S2C' ? 'S' : '?'}${item.wireId ?? '—'}`; }
function countText(value) { return Number.isFinite(Number(value)) ? Number(value).toLocaleString('zh-CN') : '—'; }
function stageOf(item) { return Object.hasOwn(stageLabels, item.stage) ? item.stage : 'unknown'; }
function progressOf(item) {
  if (stageOf(item) !== 'connected') return 'remaining';
  return validationOf(item) === 'confirmedSubset' ? 'validated' : 'pending';
}
function progressCounts(items) {
  const counts = { pending: 0, validated: 0, remaining: 0 };
  for (const item of items) counts[progressOf(item)] += 1;
  return counts;
}
function statusBadge(item) { return el('span', `status-badge ${stageOf(item)}`, item.stageLabel || stageLabels[stageOf(item)]); }
function v15Badge(item) { return el('span', `v15-badge ${item.v15Status || 'unknown'}`, v15Labels[item.v15Status] || '待确认'); }
function readablePath(path) { return typeof path === 'string' && (/^docs\/.+\.(?:md|json)$/i.test(path) || /^src\/.+\.cs$/i.test(path)); }
function shortPath(path) { return String(path || '').split(/[\\/]/).at(-1) || '证据'; }
function sourceButton(path, line, label) {
  if (!path) return null;
  if (!readablePath(path)) return el('span', 'detail-muted mono', `${path}${line ? `:${line}` : ''} · 路径记录`);
  const button = el('button', 'source-link', label || `${shortPath(path)}${line ? `:${line}` : ''}`);
  button.type = 'button';
  button.title = `只读查看 ${path}${line ? `，第 ${line} 行` : ''}`;
  button.addEventListener('click', () => openSource(path, line));
  return button;
}
function rmiLink(id) {
  const item = state.byId.get(id);
  if (!item) return el('span', 'detail-muted mono', `${id} · 未登记`);
  const link = el('a', 'rmi-link', `${identityOf(item)} · ${item.channel}`);
  link.href = `#${id}`;
  link.title = `${item.displayName || item.name || '未注解消息'} / ${id}`;
  link.addEventListener('click', (event) => { event.preventDefault(); selectItem(id, { reveal: true, history: true }); });
  return link;
}
function facts(entries) {
  const list = el('dl', 'facts');
  for (const [label, value, className] of entries) {
    if (value === undefined || value === null || value === '') continue;
    append(list, el('dt', '', label), el('dd', className || '', valueText(value)));
  }
  return list;
}
function section(title, caption, ...children) {
  const block = el('section', 'detail-section');
  append(block, append(el('div', 'section-caption'), el('h3', '', title), caption ? el('span', '', caption) : null), ...children);
  return block;
}
function announce(text) { $('#announcer').textContent = text; }
function toast(message) {
  $('#toast').textContent = message;
  $('#toast').hidden = false;
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => { $('#toast').hidden = true; }, 4500);
}
async function request(path, signal) {
  const response = await fetch(path, { signal, headers: { Accept: 'application/json' }, cache: 'no-store' });
  if (!response.ok) throw new Error(`本地接口返回 HTTP ${response.status}`);
  return response.json();
}
function tableState(title, description, { loading = false, retry, reset } = {}) {
  const row = el('tr');
  const cell = el('td'); cell.colSpan = 5;
  const block = el('div', 'table-state');
  append(block, loading ? el('span', 'loader') : el('span', 'empty-symbol', retry ? '!':'∅'), el('strong', '', title), el('p', '', description));
  if (retry || reset) {
    const button = el('button', 'button secondary', retry ? '重新读取' : '清除筛选');
    button.type = 'button';
    button.addEventListener('click', retry || reset);
    block.append(button);
  }
  append(row, append(cell, block));
  $('#rmi-rows').replaceChildren(row);
}
function detailState(title, description, retry) {
  const block = el('div', 'detail-empty');
  append(block, retry ? el('span', 'empty-symbol', '!') : el('span', 'loader'), el('h2', '', title), el('p', '', description));
  if (retry) {
    const button = el('button', 'button secondary', '重试详情');
    button.addEventListener('click', retry);
    block.append(button);
  }
  detailContent.replaceChildren(block);
}
function renderSummary() {
  const summary = state.data.summary || {};
  const total = summary.total ?? state.items.length;
  const counts = progressCounts(state.items);
  $('#metric-total').textContent = countText(total);
  $('#metric-pending').textContent = countText(counts.pending);
  $('#metric-validated').textContent = countText(counts.validated);
  $('#metric-remaining').textContent = countText(counts.remaining);
  const c2s = summary.c2s ?? state.items.filter((item) => directionOf(item) === 'C2S').length;
  const s2c = summary.s2c ?? state.items.filter((item) => directionOf(item) === 'S2C').length;
  $('#metric-directions').textContent = `请求 ${countText(c2s)} · 通知 / 回包 ${countText(s2c)}`;
  $('#chain-count').textContent = `${countText(summary.chainCount ?? state.data.chains?.length ?? 0)} CHAINS`;
  $('#version-tag').textContent = `IMPACT ${summary.gameVersion || '版本未记录'}`;
  $('#sidebar-version').textContent = `IMPACT / ${summary.gameVersion || '—'}`;
  $('#scope-notice').textContent = summary.classificationNotice || '已有业务子集或下发路径计入接入；仅解析、显式拒绝和仅编码分别记录。';
  $('#progress-secondary').textContent = `已接入 ${countText(counts.pending + counts.validated)} · 已注解 ${countText(summary.annotated)} / ${countText(total)}`;
  const dates = (summary.inputs || []).map((input) => Date.parse(input.lastModifiedUtc)).filter(Number.isFinite);
  $('#progress-updated').textContent = dates.length ? `台账更新 ${new Date(Math.max(...dates)).toLocaleString('zh-CN', { timeZone: 'Asia/Shanghai', hour12: false })}` : '以当前文件为准';
  $('#snapshot-caption').textContent = 'LOCAL / REGISTER SNAPSHOT';
  $('#snapshot-caption').title = summary.snapshotNotice || '资料台账快照；当前页面未采集实时游戏流量。';
  $('#metrics').setAttribute('aria-busy', 'false');
  renderModuleProgress();
}
function selectProgress(module, progress) {
  $('#filter-form').reset();
  state.module = module; state.page = 1;
  $('#progress-filter').value = progress;
  filterItems(); renderModules();
  $('#main').scrollIntoView({ behavior: 'smooth', block: 'start' });
  $('#main').focus({ preventScroll: true });
}
function renderModuleProgress() {
  const holder = $('#module-progress-rows');
  holder.replaceChildren();
  const modules = [...(state.data.modules || [])];
  modules.sort((a, b) => progressCounts(state.items.filter((item) => item.moduleId === b.id)).remaining
    - progressCounts(state.items.filter((item) => item.moduleId === a.id)).remaining);
  for (const module of modules) {
    const items = state.items.filter((item) => item.moduleId === module.id);
    const counts = progressCounts(items);
    const row = el('tr', module.id === 'unknown' ? 'module-unidentified' : '');
    const name = el('th', '', module.label); name.scope = 'row'; name.title = module.description || module.label;
    row.append(name);
    for (const [key, count] of [['', items.length], ['pending', counts.pending], ['validated', counts.validated], ['remaining', counts.remaining]]) {
      const button = el('button', `module-progress-count mono ${key}`, countText(count));
      button.type = 'button'; button.disabled = count === 0;
      button.setAttribute('aria-label', `${module.label}，${progressLabels[key] || '全部'} ${count}项，点击筛选`);
      button.addEventListener('click', () => selectProgress(module.id, key));
      row.append(append(el('td'), button));
    }
    holder.append(row);
  }
  const unknown = state.items.filter((item) => item.moduleId === 'unknown' && progressOf(item) === 'remaining').length;
  $('#unidentified-note').textContent = `未接入中 ${countText(unknown)} 项业务仍待识别，其余按已确认模块列出。`;
}
function renderModules() {
  const navigation = $('#module-navigation');
  navigation.replaceChildren();
  const modules = [{ id: '', label: '全部消息', total: state.items.length, connected: state.data.summary?.connected, description: '完整登记目录' }, ...(state.data.modules || [])];
  modules.forEach((module, index) => {
    const button = el('button', `module-button${index ? '' : ' module-total'}${state.module === module.id ? ' active' : ''}`);
    button.type = 'button'; button.setAttribute('aria-pressed', String(state.module === module.id));
    button.title = `${module.description || module.label} · 已接入 ${module.connected ?? 0} / ${module.total ?? 0}${!module.total ? ' · 待识别登记' : ''}`;
    append(button, el('span', 'module-number', index ? String(index).padStart(2, '0') : '∑'), el('span', 'module-label', module.label), el('span', 'module-count', countText(module.total ?? 0)));
    button.addEventListener('click', () => { state.module = module.id; state.page = 1; filterItems(); renderModules(); closeNavigation(); });
    navigation.append(button);
  });
}
function currentFilters() {
  return { keyword: $('#keyword').value.trim().toLocaleLowerCase(), channel: $('#channel-filter').value, direction: $('#direction-filter').value, progress: $('#progress-filter').value, stage: $('#stage-filter').value, v15: $('#v15-filter').value };
}
function matches(item, filters) {
  if (state.module && item.moduleId !== state.module) return false;
  if (filters.channel && item.channel !== filters.channel) return false;
  if (filters.direction && directionOf(item) !== filters.direction) return false;
  if (filters.progress && progressOf(item) !== filters.progress) return false;
  if (filters.stage && stageOf(item) !== filters.stage) return false;
  if (filters.v15 && (item.v15Status || 'unknown') !== filters.v15) return false;
  if (filters.keyword) {
    const text = [idOf(item), identityOf(item), item.wireId, item.ordinal, item.channel, item.name, item.displayName, item.moduleLabel, item.classificationBasis, item.implementationScope, item.stageLabel, item.handling, item.searchText, item.sourceFiles, item.evidence].map((value) => value === undefined ? '' : valueText(value)).join(' ').toLocaleLowerCase();
    if (!filters.keyword.split(/\s+/).every((keyword) => text.includes(keyword))) return false;
  }
  return true;
}
function filterItems() {
  if (!state.data) return;
  const filters = currentFilters();
  state.filtered = state.items.filter((item) => matches(item, filters));
  const channelOrder = { Login: 0, World: 1, Zone: 2 };
  state.filtered.sort((a, b) => ((channelOrder[a.channel] ?? 3) - (channelOrder[b.channel] ?? 3) || Number(a.ordinal) - Number(b.ordinal)) * (state.ascending ? 1 : -1));
  const maxPage = Math.max(1, Math.ceil(state.filtered.length / state.pageSize));
  state.page = Math.min(state.page, maxPage);
  const module = state.data.modules?.find((item) => item.id === state.module);
  $('#register-title').textContent = module?.label || '全部消息';
  $('#result-count').textContent = `${countText(state.filtered.length)} / ${countText(state.items.length)} ITEMS`;
  renderChips(filters, module);
  renderRows();
}
function renderChips(filters, module) {
  const holder = $('#active-filters');
  holder.replaceChildren();
  const chips = [];
  if (module) chips.push([module.label, () => { state.module = ''; renderModules(); }]);
  if (filters.keyword) chips.push([`“${$('#keyword').value.trim()}”`, () => { $('#keyword').value = ''; }]);
  for (const [key, selector] of [['channel', '#channel-filter'], ['direction', '#direction-filter'], ['progress', '#progress-filter'], ['stage', '#stage-filter'], ['v15', '#v15-filter']]) {
    if (filters[key]) chips.push([$(`${selector} option:checked`).textContent, () => { $(selector).value = ''; }]);
  }
  chips.forEach(([label, clear]) => {
    const button = el('button', 'filter-chip', label);
    button.type = 'button'; button.setAttribute('aria-label', `清除筛选：${label}`);
    button.append(el('span', '', '×'));
    button.addEventListener('click', () => { clear(); state.page = 1; filterItems(); });
    holder.append(button);
  });
  holder.hidden = !chips.length;
}
function renderRows() {
  const rows = $('#rmi-rows');
  rows.replaceChildren();
  const start = (state.page - 1) * state.pageSize;
  const visible = state.filtered.slice(start, start + state.pageSize);
  const focusedIndex = Math.max(0, visible.findIndex((item) => state.selected === idOf(item)));
  if (!visible.length) {
    const zeroModule = state.module && !state.data.modules?.find((module) => module.id === state.module)?.total;
    tableState(zeroModule ? '该模块尚待识别登记' : '没有匹配的 RMI', zeroModule ? '此模块保留在工作台中，关联消息与链路仍需证据确认。' : '尝试缩短关键词或放宽接入状态与 V15 对应条件。', { reset: resetFilters });
  }
  visible.forEach((item, index) => {
    const row = el('tr', `message-row${state.selected === idOf(item) ? ' selected' : ''}`);
    row.dataset.id = idOf(item); row.tabIndex = index === focusedIndex ? 0 : -1;
    row.setAttribute('aria-selected', String(state.selected === idOf(item)));
    row.setAttribute('aria-label', `${item.channel}，${identityOf(item)}，${item.displayName || item.name || '未注解消息'}，${item.stageLabel || stageLabels[stageOf(item)]}，查看详情`);
    const identity = el('td');
    append(identity, el('span', 'message-id', identityOf(item)), el('span', 'message-channel', `${item.channel} / #${item.ordinal}`));
    const name = el('td');
    append(name, el('span', 'message-name', item.displayName || item.name || '未注解消息'), el('span', 'message-business', `${item.moduleLabel || '待归类'}${item.name && item.name !== item.displayName ? ` · ${item.name}` : ''}`));
    const status = append(el('td'), statusBadge(item));
    const validation = validationOf(item);
    if (progressOf(item) === 'validated') status.append(el('span', 'validation-caption', '实机通过 · 已验子集'));
    else if (stageOf(item) === 'connected') status.append(el('span', 'validation-caption', '已接入待实机'));
    else status.append(el('span', 'validation-caption', '未接入成功业务'));
    append(row, identity, name, status, append(el('td', 'v15-cell'), v15Badge(item)), el('td', 'row-arrow-cell', '↗'));
    row.addEventListener('click', () => selectItem(idOf(item), { history: true }));
    row.addEventListener('keydown', (event) => rowKeyboard(event, row));
    rows.append(row);
  });
  $('#table-region').setAttribute('aria-busy', 'false');
  const pages = Math.max(1, Math.ceil(state.filtered.length / state.pageSize));
  $('#page-range').textContent = state.filtered.length ? `${countText(start + 1)}–${countText(Math.min(start + state.pageSize, state.filtered.length))} / ${countText(state.filtered.length)}` : '0 / 0';
  $('#page-position').textContent = `${state.page} / ${pages}`;
  $('#previous-page').disabled = state.page <= 1 || !state.filtered.length;
  $('#next-page').disabled = state.page >= pages || !state.filtered.length;
}
function rowKeyboard(event, row) {
  if (event.key === 'Enter' || event.key === ' ') { event.preventDefault(); selectItem(row.dataset.id, { history: true }); return; }
  const rows = [...$('#rmi-rows').querySelectorAll('.message-row')];
  const index = rows.indexOf(row);
  let target;
  if (event.key === 'ArrowDown') target = rows[index + 1];
  else if (event.key === 'ArrowUp') target = rows[index - 1];
  else if (event.key === 'Home') target = rows[0];
  else if (event.key === 'End') target = rows.at(-1);
  else return;
  event.preventDefault();
  if (!target) {
    if (event.key === 'ArrowDown' && !$('#next-page').disabled) { changePage(1); $('#rmi-rows .message-row')?.focus(); }
    else if (event.key === 'ArrowUp' && !$('#previous-page').disabled) { changePage(-1); [...$('#rmi-rows').querySelectorAll('.message-row')].at(-1)?.focus(); }
    return;
  }
  rows.forEach((item) => { item.tabIndex = item === target ? 0 : -1; });
  target.focus();
}
function changePage(delta) { state.page += delta; renderRows(); }
function resetFilters() {
  $('#filter-form').reset();
  state.module = ''; state.page = 1;
  filterItems(); renderModules();
}
function revealItem(item) {
  const filters = currentFilters();
  if (!matches(item, filters)) {
    $('#filter-form').reset(); state.module = ''; renderModules();
    filterItems();
  }
  const index = state.filtered.findIndex((candidate) => idOf(candidate) === idOf(item));
  if (index >= 0) state.page = Math.floor(index / state.pageSize) + 1;
}
function placeDetail(open = false) {
  const host = mobileQuery.matches ? $('#mobile-detail-host') : $('#detail-pane');
  if (detailContent.parentNode !== host) host.append(detailContent);
  if (!mobileQuery.matches && $('#detail-dialog').open) $('#detail-dialog').close();
  if (mobileQuery.matches && open && !$('#detail-dialog').open) $('#detail-dialog').showModal();
}
async function selectItem(id, { reveal = false, history = false, initial = false } = {}) {
  const item = state.byId.get(id);
  if (!item) return;
  if (reveal) revealItem(item);
  state.selected = id; state.detail = null; state.tab = 'overview';
  if (history && location.hash !== `#${id}`) window.history.pushState(null, '', `#${id}`);
  renderRows();
  placeDetail(!initial || !mobileQuery.matches);
  detailState('正在追踪这条消息', `${identityOf(item)} · ${item.channel} / #${item.ordinal}`);
  detailAbort?.abort(); detailAbort = new AbortController();
  const sequence = ++state.detailRequest;
  try {
    const detail = await request(`/api/gm/rmi/${encodeURIComponent(item.channel)}/${encodeURIComponent(item.ordinal)}`, detailAbort.signal);
    if (sequence !== state.detailRequest) return;
    state.detail = detail; renderDetail();
    announce(`已读取 ${identityOf(item)} ${item.displayName || item.name || '消息'} 的链路详情`);
  } catch (error) {
    if (error.name === 'AbortError' || sequence !== state.detailRequest) return;
    detailState('详情读取失败', error.message, () => selectItem(id));
  }
}
function detailHeader(item) {
  const header = el('div', 'detail-heading');
  const close = el('button', 'icon-button close-button detail-close', '×');
  close.setAttribute('aria-label', '关闭 RMI 详情'); close.addEventListener('click', () => $('#detail-dialog').close());
  append(header, append(el('div', 'detail-overline'), el('span', 'eyebrow', 'MESSAGE / IMPLEMENTATION'), close));
  append(header, append(el('div', 'detail-identity'), el('h2', '', identityOf(item)), el('span', '', `${item.channel} / #${item.ordinal}`)), el('h3', '', item.displayName || item.name || '未注解消息'));
  if (item.name) header.append(el('div', 'detail-name', item.name));
  const badges = append(el('div', 'detail-badges'), statusBadge(item), v15Badge(item));
  header.append(badges);
  const copy = el('button', 'text-button', '复制详情链接 ↗');
  copy.addEventListener('click', async () => {
    try { await navigator.clipboard.writeText(`${location.origin}${location.pathname}#${idOf(item)}`); toast('已复制这条 RMI 的详情链接'); }
    catch { toast(`详情地址：${location.pathname}#${idOf(item)}`); }
  });
  header.append(append(el('div', 'detail-actions'), copy));
  return header;
}
function renderDetail() {
  const detail = state.detail;
  if (!detail) return;
  const item = detail.item || state.byId.get(state.selected);
  detailContent.replaceChildren(detailHeader(item));
  const tabs = el('div', 'detail-tabs'); tabs.setAttribute('role', 'tablist'); tabs.setAttribute('aria-label', 'RMI 详情视图');
  const panels = [];
  [['overview', '业务链路', () => renderOverview(detail, item)], ['fields', '字段', () => renderFields(detail, item)], ['evidence', '对应与证据', () => renderEvidence(detail, item)]].forEach(([key, label, renderer]) => {
    const tab = el('button', '', label); tab.type = 'button'; tab.id = `detail-tab-${key}`;
    tab.setAttribute('role', 'tab'); tab.setAttribute('aria-selected', String(state.tab === key)); tab.setAttribute('aria-controls', `detail-panel-${key}`); tab.tabIndex = state.tab === key ? 0 : -1;
    const panel = el('div', 'detail-tab-panel'); panel.id = `detail-panel-${key}`; panel.setAttribute('role', 'tabpanel'); panel.setAttribute('aria-labelledby', tab.id); panel.hidden = state.tab !== key;
    panel.append(renderer());
    tab.addEventListener('click', () => changeTab(key));
    tab.addEventListener('keydown', (event) => {
      const buttons = [...tabs.querySelectorAll('button')]; const index = buttons.indexOf(tab); let next;
      if (event.key === 'ArrowRight') next = buttons[(index + 1) % buttons.length];
      else if (event.key === 'ArrowLeft') next = buttons[(index + buttons.length - 1) % buttons.length];
      else if (event.key === 'Home') next = buttons[0];
      else if (event.key === 'End') next = buttons.at(-1);
      else return;
      event.preventDefault(); next.click(); next.focus();
    });
    tabs.append(tab); panels.push(panel);
  });
  append(detailContent, tabs, ...panels);
}
function changeTab(key) {
  state.tab = key;
  for (const tab of detailContent.querySelectorAll('[role="tab"]')) { const selected = tab.id === `detail-tab-${key}`; tab.setAttribute('aria-selected', String(selected)); tab.tabIndex = selected ? 0 : -1; }
  for (const panel of detailContent.querySelectorAll('[role="tabpanel"]')) panel.hidden = panel.id !== `detail-panel-${key}`;
}
function renderOverview(detail, item) {
  const fragment = document.createDocumentFragment();
  fragment.append(section('服务端接入范围', 'IMPLEMENTATION SCOPE', el('p', 'scope-box', detail.implementationScope || '当前条目尚未记录业务接入范围。'), facts([
    ['模块归属', item.moduleLabel || '待归类'], ['分类依据', item.classificationBasis], ['接入观察', item.stageSource], ['线格式', labelFor(item.wireStatus)], ['业务语义', labelFor(item.semanticStatus)], ['编码器', item.codecImplemented ? '已实现；业务范围见上方' : '未记录已实现']
  ])));
  const chains = detail.chains || [];
  if (!chains.length) fragment.append(section('业务链路', 'CHAIN NOT REGISTERED', el('p', 'detail-muted', '尚未登记这条消息的关联链路。请求、业务处理、资料事务、回包及客户端表现需逐项补证据。')));
  chains.forEach((chain) => {
    const content = document.createDocumentFragment();
    append(content, el('div', 'chain-title', chain.title), el('p', 'chain-note', chain.scope || '链路范围待记录'));
    const track = el('ol', 'chain-track');
    (chain.steps || []).forEach((step) => {
      const isGap = step.kind === 'gap' || step.status === 'blocked' || step.status === 'unknown';
      const node = el('li', `chain-node${isGap ? ' gap' : ''}`);
      append(node, append(el('div', 'node-heading'), el('strong', 'node-title', step.label || '节点待命名'), el('span', 'node-kind', kindLabels[step.kind] || 'EVIDENCE')), el('p', 'node-description', step.description || '当前节点细节未记录。'));
      const links = el('div', 'node-links');
      (step.messageIds || []).forEach((id) => links.append(rmiLink(id)));
      (step.sourceFiles || []).forEach((source) => links.append(sourceButton(typeof source === 'string' ? source : source.path, typeof source === 'object' ? source.line : null)));
      (step.documents || []).forEach((path) => links.append(sourceButton(path)));
      if (links.childNodes.length) node.append(links);
      track.append(node);
    });
    content.append(track);
    if (!chain.steps?.length) content.append(el('p', 'detail-muted', '该链路尚未登记节点。'));
    fragment.append(section('关联业务链路', `${(chain.steps || []).length} NODES`, content));
  });
  fragment.append(section('客户端验证范围', 'CLIENT / SUBSET', el('p', 'scope-box validation', detail.clientValidationScope || '实机表现尚待验证；编码及本地回归不代替客户端验收。'), facts([['验证记录', labelFor(item.clientValidation)]])));
  if (detail.localPolicies?.length) {
    const list = el('ul', 'gap-list'); detail.localPolicies.forEach((policy) => list.append(el('li', '', policy)));
    fragment.append(section('本地策略与边界', 'LOCAL POLICY', list));
  }
  const related = [...new Set(chains.flatMap((chain) => chain.messageIds || []))].filter((id) => id !== idOf(item));
  if (related.length) fragment.append(section('相关 RMI', `${related.length} RELATED`, append(el('div', 'related-list'), ...related.map(rmiLink))));
  return fragment;
}
function renderFields(detail, item) {
  const fragment = document.createDocumentFragment();
  fragment.append(section('当前协议布局', 'IMPACT / WIRE', el('p', 'scope-box mono', item.layout || '线格式尚未注解。当前字段不能从 V15 布局直接推定。')));
  const fields = detail.fields || [];
  const list = el('div', 'field-list');
  fields.forEach((field) => {
    const card = el('article', 'field-card');
    append(card, el('h4', '', field.name || '未命名字段'), el('p', 'field-description', field.meaning || '业务含义待确认'));
    const metadata = el('div', 'field-meta');
    append(metadata, el('span', '', field.wireType || '类型未记录'), el('span', '', labelFor(field.meaningStatus)));
    if (field.bodyOffset !== undefined) metadata.append(el('span', '', `body +${field.bodyOffset}`));
    if (field.objectOffset !== undefined) metadata.append(el('span', '', `object +${field.objectOffset}`));
    card.append(metadata);
    if (field.observedValue !== undefined) card.append(facts([['观察值', field.observedValue, 'mono']]));
    list.append(card);
  });
  fragment.append(section('已登记字段', `${fields.length} FIELDS`, fields.length ? list : el('p', 'detail-muted', '这条 RMI 尚未登记字段。未知布局保留缺口，不能据同序号候选补齐。')));
  return fragment;
}
function renderEvidence(detail, item) {
  const fragment = document.createDocumentFragment();
  const mappings = detail.v15Mappings || [];
  const mappingList = document.createDocumentFragment();
  mappings.forEach((mapping) => {
    const card = el('article', 'evidence-card');
    append(card, el('strong', '', mapping.v15_class || 'V15 对应记录'), facts([
      ['映射状态', labelFor(mapping.mapping_status)], ['方向', mapping.v15_direction, 'mono'], ['模板序号', mapping.v15_template_index, 'mono'], ['V15 线 ID', mapping.v15_wire_id, 'mono'], ['工厂地址', mapping.v15_factory_va, 'mono'], ['对应依据', mapping.mapping_reason], ['证据记录', mapping.evidence]
    ]));
    mappingList.append(card);
  });
  fragment.append(section('V15 参考对应', 'REFERENCE / SEPARATE SAMPLE', el('p', 'detail-muted', 'V15 记录用于业务流程参考。当前协议、字段和 ID 仍以 Impact 样本为准；顺序候选不代表业务已确认。'), mappings.length ? mappingList : el('p', 'detail-muted', '尚未登记业务对应。保持待确认，不能直接认定为当前新增功能。')));
  const documents = detail.evidence?.documents || [];
  const docs = document.createDocumentFragment();
  documents.forEach((path) => docs.append(append(el('article', 'evidence-card'), el('strong', '', path), sourceButton(path, null, '只读查看文档 ↗'))));
  fragment.append(section('结论与协议文档', `${documents.length} DOCUMENTS`, documents.length ? docs : el('p', 'detail-muted', '未记录关联文档。')));
  const sources = detail.evidence?.sourceFiles || [];
  const sourceList = document.createDocumentFragment();
  sources.forEach((path) => sourceList.append(append(el('article', 'evidence-card'), el('strong', '', path), sourceButton(path, null, '只读查看源码 ↗'))));
  fragment.append(section('服务端源码证据', `${sources.length} SOURCE FILES`, sources.length ? sourceList : el('p', 'detail-muted', '未记录源码文件；关联链路节点可能包含独立调用位置。')));
  const addresses = detail.evidence?.addresses || [];
  fragment.append(section('当前样本地址', 'IMPACT / GAME.BIN', facts([['工厂 RVA', item.factoryRva, 'mono'], ['工厂 VA', item.factoryVa, 'mono'], ...addresses.map((address, index) => [`证据 ${index + 1}`, address, 'mono'])]), !addresses.length && !item.factoryRva && !item.factoryVa ? el('p', 'detail-muted', '地址尚未记录。') : null));
  const summary = state.data.summary || {};
  fragment.append(section('台账来源与样本', 'PROVENANCE', facts([['游戏版本', summary.gameVersion, 'mono'], ['游戏 SHA-256', summary.gameSha256, 'hash-value']]), el('p', 'detail-muted', summary.snapshotNotice || '这是资料台账快照。实机证据范围独立记录，页面不采集实时游戏流量。')));
  const inputHolder = el('div');
  (summary.inputs || []).forEach((input) => {
    const card = el('article', 'evidence-card');
    const timestamp = input.lastModifiedUtc ? new Date(input.lastModifiedUtc) : null;
    append(card, el('strong', '', input.label || shortPath(input.path)), facts([['来源路径', input.path, 'mono'], ['SHA-256', input.sha256, 'hash-value'], ['更新时间', timestamp && !Number.isNaN(timestamp.valueOf()) ? timestamp.toLocaleString('zh-CN', { hour12: false }) : input.lastModifiedUtc]]));
    inputHolder.append(card);
  });
  fragment.append(inputHolder);
  return fragment;
}
async function openSource(path, line) {
  if (!readablePath(path)) return;
  $('#source-title').textContent = path.startsWith('docs/') ? '文档证据' : '源码证据';
  $('#source-path').textContent = path;
  $('#source-meta').textContent = '正在读取';
  $('#source-body').replaceChildren(append(el('div', 'table-state'), el('span', 'loader'), el('strong', '', '正在读取证据文件')));
  if (!$('#source-dialog').open) $('#source-dialog').showModal();
  sourceAbort?.abort(); sourceAbort = new AbortController();
  const sequence = ++state.sourceRequest;
  try {
    const source = await request(`/api/gm/rmi/source?path=${encodeURIComponent(path)}`, sourceAbort.signal);
    if (sequence !== state.sourceRequest) return;
    const lines = String(source.content || '').replace(/\r\n/g, '\n').split('\n');
    $('#source-meta').textContent = `${countText(lines.length)} 行${source.truncated ? ' · 正文已截断' : ' · 只读'}`;
    const list = el('ol', 'source-lines');
    lines.forEach((text, index) => {
      const sourceLine = el('li', `source-line${line === index + 1 ? ' highlight' : ''}`);
      sourceLine.dataset.line = String(index + 1);
      sourceLine.append(el('code', '', text || ' '));
      list.append(sourceLine);
    });
    $('#source-body').replaceChildren(list);
    if (line) $('#source-body .highlight')?.scrollIntoView({ block: 'center' });
  } catch (error) {
    if (error.name === 'AbortError' || sequence !== state.sourceRequest) return;
    $('#source-meta').textContent = '读取失败';
    const retry = el('button', 'button secondary', '重试读取'); retry.addEventListener('click', () => openSource(path, line));
    $('#source-body').replaceChildren(append(el('div', 'table-state'), el('span', 'empty-symbol', '!'), el('strong', '', '证据文件读取失败'), el('p', '', error.message), retry));
  }
}
function hashIdentity() {
  try { return decodeURIComponent(location.hash.slice(1)); } catch { return ''; }
}
function preferredItem() {
  return state.items.find((item) => Number(item.wireId) === 64136 && item.channel === 'Zone' && directionOf(item) === 'C2S') || state.items.find((item) => item.connected && item.chainIds?.length) || state.items[0];
}
async function loadRegister() {
  if (state.loading) return;
  state.loading = true;
  $('#refresh-button').disabled = true;
  $('#data-status').className = 'data-status';
  $('#data-status').replaceChildren(el('i'), document.createTextNode('读取本地台账'));
  $('#table-region').setAttribute('aria-busy', 'true');
  if (!state.data) tableState('正在连接本地台账', '读取完整登记与源码接入观察', { loading: true });
  try {
    const data = await request('/api/gm/rmi');
    if (!Array.isArray(data.items)) throw new Error('接口未返回完整消息目录');
    state.data = data; state.items = data.items; state.byId = new Map(data.items.map((item) => [idOf(item), item]));
    renderSummary(); renderModules(); filterItems();
    $('#data-status').className = 'data-status success';
    $('#data-status').replaceChildren(el('i'), document.createTextNode('本地台账已读取'));
    $('#data-status').title = data.summary?.snapshotNotice || '资料台账，不是实时游戏抓包';
    const hash = hashIdentity();
    const valid = state.byId.has(hash);
    if (hash && hash !== 'main' && !valid) toast('该 RMI 未在当前台账登记，已打开默认业务链路');
    const target = valid ? state.byId.get(hash) : state.byId.get(state.selected) || preferredItem();
    if (target) await selectItem(idOf(target), { reveal: true, initial: !valid });
    announce(`已读取 ${countText(state.items.length)} 条 RMI 登记`);
  } catch (error) {
    $('#data-status').className = 'data-status error';
    $('#data-status').replaceChildren(el('i'), document.createTextNode('台账读取失败'));
    if (state.data) toast(`刷新失败，保留已读取台账：${error.message}`);
    else {
      tableState('台账读取失败', `${error.message}。检查本地 GM 服务后重试。`, { retry: loadRegister });
      $('#module-navigation').replaceChildren(el('div', 'sidebar-loading', '模块目录尚未读取'));
      $('#metrics').setAttribute('aria-busy', 'false');
      $('#table-region').setAttribute('aria-busy', 'false');
    }
  } finally { state.loading = false; $('#refresh-button').disabled = false; }
}
function closeNavigation() { document.body.classList.remove('nav-open'); $('#nav-scrim').hidden = true; $('#menu-toggle').setAttribute('aria-expanded', 'false'); $('#menu-toggle').setAttribute('aria-label', '展开模块导航'); }
$('#menu-toggle').addEventListener('click', () => {
  const open = !document.body.classList.contains('nav-open');
  document.body.classList.toggle('nav-open', open); $('#nav-scrim').hidden = !open; $('#menu-toggle').setAttribute('aria-expanded', String(open)); $('#menu-toggle').setAttribute('aria-label', open ? '关闭模块导航' : '展开模块导航');
});
$('#nav-scrim').addEventListener('click', closeNavigation);
$('#filter-form').addEventListener('submit', (event) => { event.preventDefault(); state.page = 1; filterItems(); });
$('#filter-form').addEventListener('reset', (event) => { event.preventDefault(); $('#keyword').value = ''; for (const selector of ['#channel-filter', '#direction-filter', '#progress-filter', '#stage-filter', '#v15-filter']) $(selector).value = ''; state.module = ''; state.page = 1; filterItems(); if (state.data) renderModules(); });
$('#keyword').addEventListener('input', () => { clearTimeout(keywordTimer); keywordTimer = setTimeout(() => { state.page = 1; filterItems(); }, 160); });
for (const selector of ['#channel-filter', '#direction-filter', '#progress-filter', '#stage-filter', '#v15-filter']) $(selector).addEventListener('change', () => { state.page = 1; filterItems(); });
for (const button of document.querySelectorAll('[data-progress]')) button.addEventListener('click', () => selectProgress('', button.dataset.progress));
$('#sort-id').addEventListener('click', () => { state.ascending = !state.ascending; $('#sort-id span').textContent = state.ascending ? '↑' : '↓'; $('#sort-id').closest('th').setAttribute('aria-sort', state.ascending ? 'ascending' : 'descending'); $('#sort-id').setAttribute('aria-label', state.ascending ? 'RMI 按注册序号升序，点击改为降序' : 'RMI 按注册序号降序，点击改为升序'); state.page = 1; filterItems(); });
$('#previous-page').addEventListener('click', () => changePage(-1));
$('#next-page').addEventListener('click', () => changePage(1));
$('#page-size').addEventListener('change', () => { state.pageSize = Number($('#page-size').value); state.page = 1; filterItems(); });
$('#refresh-button').addEventListener('click', loadRegister);
$('#source-close').addEventListener('click', () => $('#source-dialog').close());
for (const selector of ['#source-dialog', '#detail-dialog']) {
  $(selector).addEventListener('click', (event) => { if (event.target !== $(selector)) return; const rect = $(selector).getBoundingClientRect(); if (event.clientX < rect.left || event.clientX > rect.right || event.clientY < rect.top || event.clientY > rect.bottom) $(selector).close(); });
}
$('#source-dialog').addEventListener('close', () => { sourceAbort?.abort(); state.sourceRequest += 1; });
$('#detail-dialog').addEventListener('close', () => { const row = [...$('#rmi-rows .message-row')].find((candidate) => candidate.dataset.id === state.selected); row?.focus({ preventScroll: true }); });
mobileQuery.addEventListener('change', () => placeDetail());
window.addEventListener('hashchange', () => {
  if (!state.data) return;
  const id = hashIdentity();
  if (id === 'main') return;
  if (state.byId.has(id)) selectItem(id, { reveal: true });
  else { const fallback = preferredItem(); if (fallback) selectItem(idOf(fallback), { reveal: true, initial: true }); if (id) toast('该 RMI 未在当前台账登记，已打开默认业务链路'); }
});
document.addEventListener('keydown', (event) => {
  if (event.key === 'Escape' && document.body.classList.contains('nav-open')) closeNavigation();
  if (event.key === '/' && !event.ctrlKey && !event.metaKey && !event.altKey && !['INPUT', 'TEXTAREA', 'SELECT'].includes(document.activeElement?.tagName) && !document.querySelector('dialog[open]')) { event.preventDefault(); $('#keyword').focus(); }
});
placeDetail();
loadRegister();
