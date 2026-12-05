const make = (tag, text, className = '') => { const e = document.createElement(tag); e.textContent = text; e.className = className; return e; };
const option = (value, text) => { const e = make('option', text); e.value = value; return e; };
export function grantsPage() {
  return `<div class="grant-workspace"><section class="panel grant-picker"><div class="section-heading"><h2>选择道具</h2><a class="text-link" href="#items">查看完整资料 →</a></div><form id="grant-item-search"><div class="catalog-filters"><label class="field"><span>来源</span><select name="source"><option value="all">全部物品</option><option value="C_Item.ini">普通物品</option><option value="C_ItemMall.ini">商城物品</option></select></label><label class="field"><span>分类</span><select name="category"><option value="all">全部分类</option></select></label></div><div class="search-form"><input class="catalog-keyword" name="keyword" aria-label="搜索可选道具" placeholder="搜索道具名称或说明" maxlength="100"><button class="button" type="submit">搜索</button></div></form><p class="muted management-status" id="grant-item-count" role="status">正在读取道具…</p><div id="grant-item-options" class="picker-options"></div><div class="catalog-pagination"><span id="grant-item-page">—</span><div><button class="button secondary" id="grant-item-prev">上一页</button><button class="button secondary" id="grant-item-next">下一页</button></div></div></section>
  <section class="panel grant-panel"><div class="eyebrow">DELIVERY DRAFT</div><h2>发放单</h2><form id="grant-form"><div class="field"><span>所选道具</span><div class="selection-card" id="grant-selected-item"><strong>尚未选择道具</strong><small>从左侧列表中选择</small></div></div>
    <div class="field"><span>目标角色</span><div class="selection-card" id="grant-selected-character"><strong>尚未选择角色</strong><small>搜索并选择下方角色</small></div></div>
    <label class="field"><span>查找角色</span><input id="grant-character-search" aria-label="搜索发放目标" placeholder="角色名或所属账号" maxlength="100" autocomplete="off"></label><button type="button" class="button secondary compact-button" id="grant-character-find">搜索角色</button><div id="grant-character-options" class="recipient-options" aria-live="polite"></div><div id="grant-character-pagination" class="catalog-pagination"><span id="grant-character-page"></span><div><button type="button" class="button secondary" id="grant-character-prev" disabled>上一页</button><button type="button" class="button secondary" id="grant-character-next" disabled>下一页</button></div></div>
    <label class="field"><span>发放数量</span><input name="quantity" type="number" min="1" max="65535" step="1" value="1" required></label><label class="field"><span>操作原因</span><textarea name="reason" rows="3" placeholder="填写发放用途" maxlength="200" required></textarea></label><p class="form-help">目标须已登录并进入场景。按堆叠上限自动入包，空间不足整单回滚。测试策略：永久、不绑定；普通装备逐件生成品质，未接入的实例规则拒绝发放。</p><div class="form-actions"><button class="button" type="submit">预览发放单</button><button class="button secondary" type="reset">清空</button></div><button class="button secondary full-width" type="button" id="grant-recover" hidden>恢复未确认发放单</button></form></section></div><section class="panel"><div class="section-heading"><h2>最近成功发放</h2><button class="button secondary" id="grant-history-refresh">刷新记录</button></div><p class="muted">最近 50 笔 · 记录保存在本地业务库，刷新页面后仍可查看</p><div class="table-scroll"><table><thead><tr><th>时间</th><th>角色 ID</th><th>道具 / 来源</th><th>数量</th><th>原因 / 单号</th></tr></thead><tbody id="grant-history"></tbody></table></div></section>`;
}

export function bindGrants(view, { request, record, toast }) {
  const search = view.querySelector('#grant-item-search'); const form = view.querySelector('#grant-form');
  let selectedItem = null; let selectedCharacter = null; let itemPage = 1; let characterPage = 1; let itemSequence = 0; let characterSequence = 0;
  const pendingKey = 'impact.gm.pendingGrant.v1';
  const dialog = document.querySelector('#preview-dialog'); const send = document.querySelector('#grant-send');
  const notice = document.querySelector('#grant-notice'); const recover = view.querySelector('#grant-recover');
  let prepared = null; let sending = false;
  function pending() {
    try { const saved = localStorage.getItem(pendingKey); return saved ? JSON.parse(saved) : null; }
    catch { toast('无法读取未确认发放单，请检查浏览器本地存储。'); return null; }
  }
  function refreshPending() { recover.hidden = !pending(); }
  function clearPending() { try { localStorage.removeItem(pendingKey); } catch { toast('发放单缓存未清除；可恢复原单确认结果，不会重复入包。'); } }
  function preview(order) {
    prepared = order; send.disabled = false; send.textContent = '确认发送道具';
    notice.textContent = '确认后将实际入包。目标须已进入场景；重复重试同一单号只会到账一次。';
    const details = document.querySelector('#preview-details'); details.replaceChildren();
    [['目标角色', order.targetName], ['道具', `${order.itemName} · ${order.request.source} · client_id ${order.request.itemClientId}`],
      ['发放数量', order.request.quantity], ['操作原因', order.request.reason], ['测试策略', '永久、不绑定；普通装备使用已接入的品质规则'],
      ['发放单号', order.request.requestId]].forEach(([label, value]) => details.append(make('dt', label), make('dd', String(value))));
    if (!dialog.open) dialog.showModal();
  }
  async function history() {
    const rows = view.querySelector('#grant-history'); const button = view.querySelector('#grant-history-refresh'); button.disabled = true;
    try {
      const { body } = await request('/api/gm/items/grants'); rows.replaceChildren();
      body.items.forEach(item => { const row = make('tr');
        [new Date(item.committedUtc).toLocaleString('zh-CN', { hour12: false }), item.characterId,
          `${item.itemName} · ${item.source} / ${item.clientKey}`, item.quantity, `${item.reason} · ${item.requestId}`]
          .forEach(value => row.append(make('td', String(value)))); rows.append(row); });
      if (!body.items.length) { const cell = make('td', '尚无成功发放记录。', 'muted'); cell.colSpan = 5; rows.append(make('tr')); rows.lastChild.append(cell); }
    } catch (error) { rows.replaceChildren(make('tr')); const cell = make('td', error.message, 'muted'); cell.colSpan = 5; rows.firstChild.append(cell); }
    finally { button.disabled = false; }
  }
  recover.addEventListener('click', () => { const order = pending(); if (order) preview(order); });
  view.querySelector('#grant-history-refresh').addEventListener('click', () => void history());
  send.addEventListener('click', async () => {
    if (!prepared || sending) return;
    const order = prepared;
    try { localStorage.setItem(pendingKey, JSON.stringify(order)); }
    catch { notice.textContent = '无法保存发放单号，未发送。请检查浏览器存储后重试。'; return; }
    sending = true; send.disabled = true; send.textContent = '正在发放…'; refreshPending();
    document.querySelector('#dialog-back').disabled = document.querySelector('#dialog-close').disabled = true;
    try {
      const { body } = await request('/api/gm/items/grant', { method: 'POST', body: order.request, timeoutMs: 25000 });
      const message = body.replayed ? '此发放单已成功入包，未重复发放。若背包显示未更新，请重新登录。'
        : body.syncStatus === 'sent' ? '发放成功，已入包并发送在线背包更新。' : '已成功入包；在线同步未完成，请重新登录。勿重复发放。';
      notice.textContent = message; send.textContent = '已发放'; prepared = null;
      clearPending(); refreshPending(); record('grants', '发放道具', `${body.itemName} × ${body.quantity} · ${body.requestId}`); toast(message); void history();
    } catch (error) {
      const uncertain = !error.status || error.status >= 500;
      notice.textContent = uncertain ? `${error.message} 原单号已保留，点击重试可确认到账，勿另建重复单。` : `未发放：${error.message}`;
      send.textContent = uncertain ? '重试确认原发放单' : '重新编辑发放单';
      send.disabled = !uncertain;
      if (!uncertain) { prepared = null; clearPending(); }
      refreshPending(); record('grants', '发放道具', uncertain ? '结果待确认 / 原单号保留' : error.message);
    } finally {
      sending = false; document.querySelector('#dialog-back').disabled = document.querySelector('#dialog-close').disabled = false;
    }
  });
  function showSelection() {
    const item = view.querySelector('#grant-selected-item'); item.replaceChildren(make('strong', selectedItem?.name || '尚未选择道具'), make('small', selectedItem ? `${selectedItem.source === 'C_Item.ini' ? '普通物品' : '商城物品'} · client_id ${selectedItem.clientId}` : '从列表中选择'));
    const character = view.querySelector('#grant-selected-character'); character.replaceChildren(make('strong', selectedCharacter?.name || '尚未选择角色'), make('small', selectedCharacter ? `${selectedCharacter.loginName} · 角色 ID ${selectedCharacter.characterId}` : '搜索并选择角色'));
    view.querySelectorAll('[data-item-choice]').forEach(e => { const active = e.dataset.itemChoice === `${selectedItem?.source}:${selectedItem?.clientKey}`; e.setAttribute('aria-pressed', String(active)); e.textContent = active ? '已选择' : '选择'; });
    view.querySelectorAll('[data-character-choice]').forEach(e => { const active = e.dataset.characterChoice === selectedCharacter?.characterId; e.setAttribute('aria-pressed', String(active)); });
  }
  async function items() {
    const seq = ++itemSequence; const container = view.querySelector('#grant-item-options'); container.textContent = '正在查询…';
    const prev = view.querySelector('#grant-item-prev'); const next = view.querySelector('#grant-item-next'); prev.disabled = next.disabled = true;
    try {
      const { body } = await request(`/api/gm/items?${new URLSearchParams({ source: search.elements.source.value, category: search.elements.category.value, keyword: search.elements.keyword.value.trim(), page: itemPage, pageSize: 10 })}`);
      if (seq !== itemSequence) return; itemPage = body.page; container.replaceChildren();
      const category = search.elements.category.value; search.elements.category.replaceChildren(option('all', '全部分类'));
      body.categories.forEach(c => search.elements.category.append(option(c.id, c.name))); search.elements.category.value = category;
      body.items.forEach(item => {
        const row = make('div', '', 'picker-row'); const copy = make('div', '', 'picker-copy');
        copy.append(make('strong', item.name || '未命名物品'), make('small', `${item.categoryName} · ${item.source === 'C_Item.ini' ? '普通物品' : '商城物品'} · ${item.clientKey}`));
        const choose = make('button', '选择', 'button secondary compact-button'); choose.type = 'button'; choose.dataset.itemChoice = `${item.source}:${item.clientKey}`;
        choose.setAttribute('aria-label', `选择道具 ${item.name || item.clientKey} · ${item.source}`); choose.disabled = !item.clientId;
        choose.addEventListener('click', () => { selectedItem = item; showSelection(); }); row.append(copy, choose); container.append(row);
      });
      if (!body.items.length) container.append(make('p', '没有匹配的道具，请调整条件。', 'muted'));
      const pages = Math.max(1, Math.ceil(body.total / 10)); prev.disabled = itemPage <= 1; next.disabled = itemPage >= pages;
      view.querySelector('#grant-item-count').textContent = `${body.total.toLocaleString('zh-CN')} 条匹配 · 点击“选择”加入发放单`;
      view.querySelector('#grant-item-page').textContent = `第 ${itemPage} / ${pages} 页`; showSelection();
    } catch (e) { if (seq === itemSequence) { container.textContent = e.message; view.querySelector('#grant-item-count').textContent = '读取失败'; view.querySelector('#grant-item-page').textContent = '—'; } }
  }
  async function characters() {
    const seq = ++characterSequence; const container = view.querySelector('#grant-character-options'); container.textContent = '正在查找角色…';
    const prev = view.querySelector('#grant-character-prev'); const next = view.querySelector('#grant-character-next'); prev.disabled = next.disabled = true;
    try {
      const { body } = await request(`/api/gm/characters?${new URLSearchParams({ keyword: view.querySelector('#grant-character-search').value.trim(), page: characterPage, pageSize: 5 })}`);
      if (seq !== characterSequence) return; characterPage = body.page; container.replaceChildren();
      body.items.forEach(c => {
        const choose = make('button', '', 'recipient-choice'); choose.type = 'button'; choose.dataset.characterChoice = c.characterId;
        choose.append(make('strong', c.name), make('small', `${c.loginName} · ID ${c.characterId}`)); choose.addEventListener('click', () => { selectedCharacter = c; showSelection(); }); container.append(choose);
      });
      if (!body.items.length) container.append(make('p', '没有匹配的角色，请先在游戏中创建角色。', 'muted'));
      const pages = Math.max(1, Math.ceil(body.total / 5)); prev.disabled = characterPage <= 1; next.disabled = characterPage >= pages;
      view.querySelector('#grant-character-page').textContent = `${body.total} 个角色 · ${characterPage} / ${pages} 页`; showSelection();
    } catch (e) { if (seq === characterSequence) { container.textContent = e.message; view.querySelector('#grant-character-page').textContent = '—'; } }
  }
  search.addEventListener('submit', e => { e.preventDefault(); itemPage = 1; void items(); });
  ['source', 'category'].forEach(key => search.elements[key].addEventListener('change', () => { itemPage = 1; void items(); }));
  view.querySelector('#grant-item-prev').addEventListener('click', () => { itemPage--; void items(); }); view.querySelector('#grant-item-next').addEventListener('click', () => { itemPage++; void items(); });
  view.querySelector('#grant-character-find').addEventListener('click', () => { characterPage = 1; void characters(); });
  view.querySelector('#grant-character-search').addEventListener('keydown', e => { if (e.key === 'Enter') { e.preventDefault(); characterPage = 1; void characters(); } });
  view.querySelector('#grant-character-prev').addEventListener('click', () => { characterPage--; void characters(); }); view.querySelector('#grant-character-next').addEventListener('click', () => { characterPage++; void characters(); });
  form.addEventListener('reset', () => { selectedItem = selectedCharacter = null; showSelection(); });
  form.addEventListener('submit', async e => {
    e.preventDefault(); const outstanding = pending(); if (outstanding) { preview(outstanding); toast('请先确认上一次发放结果，原单号已恢复。'); return; }
    if (!selectedItem || !selectedCharacter) { toast('请先选择道具和目标角色。'); return; }
    const reason = form.elements.reason.value.trim(); if (!reason) { toast('请填写操作原因。'); return; }
    const submit = form.querySelector('[type="submit"]'); submit.disabled = true;
    const item = selectedItem; const target = selectedCharacter; const quantity = form.elements.quantity.value;
    try {
      // Re-read both selections so stale or deleted entities cannot be presented as verified.
      await request(`/api/gm/characters/${encodeURIComponent(target.characterId)}`);
      const { body } = await request(`/api/gm/items/detail?${new URLSearchParams({ source: item.source, clientKey: item.clientKey })}`);
      if (item !== selectedItem || target !== selectedCharacter || quantity !== form.elements.quantity.value || reason !== form.elements.reason.value.trim()) { toast('发放内容已变化，请重新预览。'); return; }
      preview({ targetName: `${target.name} · ${target.loginName} · ID ${target.characterId}`, itemName: body.item.name,
        request: { requestId: crypto.randomUUID(), characterId: target.characterId, source: item.source, clientKey: item.clientKey,
          itemClientId: item.clientId, quantity: Number(quantity), reason } });
      record('grants', '预览发放单', '已选择角色与道具 / 等待确认');
    } catch (error) { toast(error.message); } finally { submit.disabled = false; }
  });
  refreshPending(); void history(); void items(); void characters();
  return { selectItem(item) { selectedItem = item; showSelection(); }, selectCharacter(character) { selectedCharacter = character; showSelection(); } };
}
