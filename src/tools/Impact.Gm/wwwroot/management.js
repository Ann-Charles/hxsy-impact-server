const node = (tag, text, className = '') => {
  const element = document.createElement(tag); element.textContent = text; element.className = className; return element;
};
const facts = (pairs) => {
  const list = node('dl', '', 'item-facts');
  pairs.forEach(([key, value]) => list.append(node('dt', key), node('dd', value ?? '—'))); return list;
};
const action = (text, run) => {
  const button = node('button', text, 'button secondary compact-button'); button.type = 'button'; button.addEventListener('click', run); return button;
};
const message = (rows, text, span) => {
  const row = document.createElement('tr'); const td = node('td', text, 'table-message'); td.colSpan = span; row.append(td); rows.replaceChildren(row);
};
export function managementPage(kind) {
  const accounts = kind === 'accounts';
  return `<section class="panel management-panel"><div class="section-heading"><h2>${accounts ? '本地账号' : '角色目录'}</h2><span class="read-only-badge">${accounts ? '账号库已接入' : '属性与背包查询'}</span></div>
    <div class="panel-toolbar"><form class="search-form" id="management-search"><input class="catalog-keyword" name="keyword" aria-label="${accounts ? '账号搜索' : '角色搜索'}" placeholder="${accounts ? '搜索账号名、账号 ID 或角色名' : '搜索角色名、角色 ID 或所属账号'}" maxlength="100"><button class="button" type="submit">搜索</button></form><div class="toolbar-actions"><button class="button secondary" id="management-refresh">刷新</button>${accounts ? '<button class="button" id="account-create">新建账号</button>' : '<button class="button secondary" id="character-filter-clear" hidden>全部角色</button>'}</div></div>
    <p class="management-status muted" id="management-count" role="status" aria-live="polite">正在读取…</p><div class="table-scroll"><table class="management-table"><thead><tr>${(accounts ? ['账号 / ID', '登录凭据', '角色数量', '创建时间', '操作'] : ['角色 / ID', '所属账号', '等级 / 生命值', '背包与装备', '操作']).map(title => `<th scope="col">${title}</th>`).join('')}</tr></thead><tbody id="management-rows"></tbody></table></div>
    <div class="catalog-pagination"><span id="management-page">—</span><div><button class="button secondary" id="management-prev">上一页</button><button class="button secondary" id="management-next">下一页</button></div></div>
    <div class="panel-bottom">${accounts ? '本地登录账号与游戏角色共用业务库。历史账号需在登录器绑定原登录名。' : '显示数据库中已保存的属性；在线状态尚未接入，详情查询不会生成角色数据。'}</div></section>
    ${accounts ? '<section class="panel" id="account-detail"><div class="section-heading"><h2>账号下的角色</h2><span class="muted">选择账号后显示</span></div><p class="muted">点击账号列表中的“查看角色”。</p></section><dialog class="account-dialog" id="account-dialog" aria-labelledby="account-dialog-title"><div class="dialog-heading"><h2 id="account-dialog-title">新建账号</h2><button class="icon-button" type="button" id="account-dialog-close" aria-label="关闭账号操作">×</button></div><form id="account-form"><label class="field" id="account-name-field"><span>账号名</span><input name="loginName" aria-label="账号名" autocomplete="off" pattern="[A-Za-z0-9]{1,32}" maxlength="32" required placeholder="1–32 位英文字母或数字"></label><p id="reset-account-caption" class="muted" hidden></p><label class="field"><span>设置密码</span><input type="password" name="password" aria-label="设置密码" autocomplete="new-password" minlength="8" maxlength="128" required placeholder="8–128 位密码"></label><label class="field"><span>确认密码</span><input type="password" name="confirmPassword" aria-label="确认密码" autocomplete="new-password" minlength="8" maxlength="128" required placeholder="再次输入密码"></label><p class="form-help">密码以加盐哈希保存；重置会替换该账号的登录密码。</p><p id="account-form-error" class="form-error" role="alert"></p><div class="dialog-actions"><button class="button secondary" type="button" id="account-cancel">取消</button><button class="button" type="submit" id="account-submit">创建账号</button></div></form></dialog>' : '<dialog class="item-detail-dialog" id="character-dialog" aria-labelledby="character-dialog-title"><div class="dialog-heading"><div><div class="eyebrow">CHARACTER PROFILE</div><h2 id="character-dialog-title">角色详情</h2></div><button class="icon-button" id="character-dialog-close" aria-label="关闭角色详情">×</button></div><div id="character-detail"></div></dialog>'}`;
}

export function bindManagement(view, kind, { request, toast, record, onUseCharacter, onViewCharacters }) {
  const accounts = kind === 'accounts'; const form = view.querySelector('#management-search'); const rows = view.querySelector('#management-rows');
  const prev = view.querySelector('#management-prev'); const next = view.querySelector('#management-next');
  let page = 1; let accountFilter = null; let sequence = 0; let detailSequence = 0; let resetAccount = null;
  const dialog = view.querySelector(accounts ? '#account-dialog' : '#character-dialog');
  async function load(log = false) {
    const seq = ++sequence; prev.disabled = next.disabled = true; rows.closest('table').setAttribute('aria-busy', 'true');
    view.querySelector('#management-count').textContent = '正在读取…';
    const parameters = new URLSearchParams({ keyword: form.elements.keyword.value.trim(), page, pageSize: 25 });
    if (accountFilter) parameters.set('accountId', accountFilter.accountId);
    try {
      const { body } = await request(`/api/gm/${kind}?${parameters}`); if (seq !== sequence) return;
      page = body.page; rows.replaceChildren();
      body.items.forEach(item => {
        const row = document.createElement('tr');
        const name = node('td', ''); name.append(node('strong', accounts ? item.loginName : item.name), node('small', `ID ${accounts ? item.accountId : item.characterId}`, 'item-cell-caption mono')); row.append(name);
        if (accounts) {
          row.append(node('td', item.hasPassword ? '已设置密码' : '历史账号 · 未绑定'), node('td', item.characterCount), node('td', new Date(item.createdUtc).toLocaleString('zh-CN'), 'muted'));
          const actions = node('td', ''); const group = node('div', '', 'row-actions');
          group.append(action('查看角色', () => { void accountDetail(item); }), action('重置密码', () => openAccount(item)));
          group.lastChild.disabled = !item.hasPassword; actions.append(group); row.append(actions);
        } else {
          const owner = node('td', item.loginName); owner.append(node('small', `账号 ID ${item.accountId}`, 'item-cell-caption mono'));
          const level = node('td', item.level == null ? '未初始化' : `Lv. ${item.level}`); level.append(node('small', item.currentHp == null ? '暂无已保存属性' : `HP ${item.currentHp} / ${item.maxHp}`, 'item-cell-caption'));
          const actions = node('td', ''); const group = node('div', '', 'row-actions'); group.append(action('详情', () => { void characterDetail(item); }), action('选为发放目标', () => onUseCharacter(item))); actions.append(group);
          row.append(owner, level, node('td', `${item.itemCount} 个实例`), actions);
        }
        rows.append(row);
      });
      if (!body.items.length) message(rows, '没有匹配的记录，请调整搜索条件。', 5);
      const pages = Math.max(1, Math.ceil(body.total / body.pageSize)); prev.disabled = page <= 1; next.disabled = page >= pages;
      view.querySelector('#management-count').textContent = `${accountFilter ? `${accountFilter.loginName} · ` : ''}共 ${body.total} ${accounts ? '个账号' : '个角色'}`;
      view.querySelector('#management-page').textContent = `第 ${page} / ${pages} 页`;
      if (log) record(kind, '查询列表', `${body.total} 条匹配`);
    } catch (error) { if (seq === sequence) { message(rows, error.message, 5); view.querySelector('#management-count').textContent = '读取失败'; view.querySelector('#management-page').textContent = '—'; } }
    finally { if (seq === sequence) rows.closest('table').setAttribute('aria-busy', 'false'); }
  }
  async function accountDetail(account) {
    const seq = ++detailSequence; const detail = view.querySelector('#account-detail'); detail.replaceChildren(node('h2', account.loginName), node('p', '正在读取角色…', 'muted'));
    try {
      const { body } = await request(`/api/gm/characters?accountId=${encodeURIComponent(account.accountId)}&pageSize=100`); if (seq !== detailSequence) return;
      detail.replaceChildren(node('h2', `${account.loginName} · 角色列表`));
      detail.append(facts([['账号 ID', account.accountId], ['角色数量', body.total], ['登录凭据', account.hasPassword ? '已设置密码' : '尚未绑定原登录名'], ['在线状态', '尚未接入']]));
      body.items.forEach(character => { const row = node('div', '', 'character-summary-row'); const text = node('div', ''); text.append(node('strong', character.name), node('small', `ID ${character.characterId} · 槽位 ${character.slot + 1} · ${character.level == null ? '未初始化' : `Lv. ${character.level}`}`, 'item-cell-caption'));
        row.append(text, action('选为发放目标', () => onUseCharacter(character))); detail.append(row); });
      if (!body.total) detail.append(node('p', '该账号还没有角色，请在游戏中创建。', 'muted'));
      detail.append(action('在角色管理中查看', () => onViewCharacters(account)));
    } catch (error) { if (seq === detailSequence) detail.replaceChildren(node('p', error.message, 'form-error')); }
  }
  async function characterDetail(character) {
    const seq = ++detailSequence; const detail = view.querySelector('#character-detail'); view.querySelector('#character-dialog-title').textContent = character.name; detail.textContent = '正在读取属性与背包…'; dialog.showModal();
    try {
      const { body } = await request(`/api/gm/characters/${encodeURIComponent(character.characterId)}`); if (seq !== detailSequence) return;
      const c = body.character; detail.replaceChildren(facts([['角色 ID', c.characterId], ['所属账号', c.loginName], ['角色槽位', c.slot + 1], ['职业掩码', c.classMask], ['等级', c.level ?? '未初始化'], ['生命值', c.currentHp == null ? '未初始化' : `${c.currentHp} / ${c.maxHp}`]]));
      detail.append(action('选为发放目标', () => { dialog.close(); onUseCharacter(c); }), questRetest(c), node('h3', '背包与装备', 'inventory-heading'));
      if (!body.containers.length) { detail.append(node('p', '角色背包尚未初始化，请先在游戏中进入场景。', 'muted')); return; }
      const wrapper = node('div', '', 'table-scroll inventory-detail-table'); const table = document.createElement('table'); table.innerHTML = '<thead><tr><th scope="col">容器 / 格位</th><th scope="col">物品</th><th scope="col">数量</th><th scope="col">耐久 / 绑定</th></tr></thead>';
      const tbody = document.createElement('tbody');
      body.items.forEach(item => {
        const container = body.containers.find(entry => entry.id === item.containerId); const row = document.createElement('tr');
        const name = node('td', item.name); name.append(node('small', `client_id ${item.templateId} · 实例 ${item.instanceId}`, 'item-cell-caption mono'));
        row.append(node('td', `${container?.kind === 1 ? '装备' : '背包'}组 ${container?.groupId ?? '—'} · 格 ${item.slot + 1}`), name, node('td', item.quantity), node('td', `${item.durability} / ${item.bindFlags}`)); tbody.append(row);
      });
      if (!body.items.length) message(tbody, '背包与装备为空。', 4);
      table.append(tbody); wrapper.append(table); detail.append(wrapper, node('p', '显示已保存数据；在线状态与即时同步尚未接入。', 'form-help'));
    } catch (error) { if (seq === detailSequence) detail.textContent = error.message; }
  }
  function questRetest(character) {
    const section = node('section', '', 'quest-retest');
    section.append(node('h3', '任务重测'), node('p', '退出角色并等待保存后预览。清理所选任务及相关后续、任务道具与运行记录，保留已有经验、货币、奖励和位置。', 'form-help'));
    const root = document.createElement('input'); root.type = 'number'; root.min = '1'; root.max = '65534'; root.placeholder = '从哪个任务重新接取';
    const anchor = document.createElement('input'); anchor.type = 'number'; anchor.min = '0'; anchor.max = '65534'; anchor.placeholder = '保留的已交付前置任务（可空）';
    const reason = document.createElement('input'); reason.type = 'text'; reason.maxLength = 200; reason.placeholder = '重测原因';
    for (const [title, input] of [['重测起始任务 ID', root], ['保留前置任务 ID', anchor], ['原因', reason]]) {
      const label = node('label', title, 'field'); label.append(input); section.append(label);
    }
    const result = node('div', '', 'form-help'); let plan = null; let operation = null;
    const apply = action('按此预览执行', async () => {
      if (!plan || !reason.value.trim()) { result.textContent = '请先预览并填写原因。'; return; }
      operation ??= { requestId: crypto.randomUUID(), selection: plan.selection, planHash: plan.planHash, reason: reason.value.trim() };
      apply.disabled = true;
      let body;
      try {
        ({ body } = await request('/api/gm/quests/retest/apply', { method: 'POST', body: operation, timeoutMs: 20000 }));
      } catch (error) { result.textContent = `${error.message} 重试会沿用操作单号 ${operation.requestId}。`; apply.disabled = false; return; }
      plan = null;
      result.textContent = `重测起点已保存。已清理任务：${body.plan.resetMissions.join('、')}；奖励保持。重新登录后接取。操作单号 ${body.requestId}`;
      record('characters', '任务重测已保存', body.requestId);
    });
    apply.disabled = true;
    const preview = action('预览重测范围', async () => {
      apply.disabled = true; preview.disabled = true; operation = null; plan = null;
      try {
        const selection = { accountId: character.accountId, characterId: character.characterId,
          rootMissionId: Number(root.value), preserveCompletedMissionId: Number(anchor.value || 0) };
        const { body } = await request('/api/gm/quests/retest/preview', { method: 'POST', body: selection, timeoutMs: 20000 });
        plan = body;
        result.replaceChildren(node('p', `撤回任务：${body.resetMissions.join('、')}；解除禁用分支：${body.reopenBranches.join('、') || '无'}。`),
          node('p', `回收道具：${body.removeItems.map(item => `${item.itemId} × ${item.quantity}`).join('、') || '无'}；清理 Buff：${body.removeBuffs.join('、') || '无'}。`));
        body.blockers.forEach(text => result.append(node('p', text, 'form-error')));
        apply.disabled = body.blockers.length !== 0;
      } catch (error) { result.textContent = error.message; }
      finally { preview.disabled = false; }
    });
    [root, anchor].forEach(input => input.addEventListener('input', () => { plan = null; operation = null; apply.disabled = true; }));
    reason.addEventListener('input', () => { if (operation) { plan = null; operation = null; apply.disabled = true; } });
    section.append(preview, apply, result); return section;
  }
  function openAccount(account = null) {
    resetAccount = account; const accountForm = view.querySelector('#account-form'); accountForm.reset();
    view.querySelector('#account-dialog-title').textContent = account ? '重置账号密码' : '新建账号'; view.querySelector('#account-submit').textContent = account ? '重置密码' : '创建账号';
    view.querySelector('#account-name-field').hidden = !!account; accountForm.elements.loginName.disabled = !!account;
    const caption = view.querySelector('#reset-account-caption'); caption.hidden = !account; caption.textContent = account ? `${account.loginName} · ID ${account.accountId}` : '';
    view.querySelector('#account-form-error').textContent = ''; dialog.showModal();
  }
  if (accounts) {
    view.querySelector('#account-create').addEventListener('click', () => openAccount());
    ['#account-dialog-close', '#account-cancel'].forEach(selector => view.querySelector(selector).addEventListener('click', () => dialog.close()));
    const accountForm = view.querySelector('#account-form');
    dialog.addEventListener('close', () => accountForm.reset());
    accountForm.addEventListener('submit', async event => {
      event.preventDefault(); const error = view.querySelector('#account-form-error'); error.textContent = '';
      if (accountForm.elements.password.value !== accountForm.elements.confirmPassword.value) { error.textContent = '两次输入的密码不一致。'; return; }
      const target = resetAccount; const payload = { password: accountForm.elements.password.value };
      if (!target) payload.loginName = accountForm.elements.loginName.value;
      const submit = view.querySelector('#account-submit'); submit.disabled = true;
      view.querySelector('#account-cancel').disabled = true; view.querySelector('#account-dialog-close').disabled = true;
      try {
        const { body } = await request(target ? `/api/gm/accounts/${encodeURIComponent(target.accountId)}/password` : '/api/gm/accounts', { method: 'POST', body: payload });
        dialog.close(); toast(body.message); record('accounts', target ? '重置密码' : '新建账号', '成功'); await load();
      } catch (e) { error.textContent = e.message; }
      finally { submit.disabled = false; view.querySelector('#account-cancel').disabled = false; view.querySelector('#account-dialog-close').disabled = false; payload.password = ''; }
    });
  } else {
    view.querySelector('#character-dialog-close').addEventListener('click', () => dialog.close());
    dialog.addEventListener('close', () => { detailSequence++; });
    view.querySelector('#character-filter-clear').addEventListener('click', () => { accountFilter = null; page = 1; view.querySelector('#character-filter-clear').hidden = true; void load(); });
  }
  form.addEventListener('submit', event => { event.preventDefault(); page = 1; void load(true); });
  view.querySelector('#management-refresh').addEventListener('click', () => { void load(); });
  prev.addEventListener('click', () => { page--; void load(); }); next.addEventListener('click', () => { page++; void load(); });
  void load();
  return { filterAccount(account) { accountFilter = account; page = 1; form.reset(); view.querySelector('#character-filter-clear').hidden = false; void load(); } };
}
