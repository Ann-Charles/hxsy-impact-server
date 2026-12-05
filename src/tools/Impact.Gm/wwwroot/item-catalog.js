const number = (value) => value == null ? '—' : Number(value).toLocaleString('zh-CN');
const sourceName = (source) => source === 'C_Item.ini' ? '普通物品' : '商城物品';
const node = (tag, text = '', className = '') => {
  const element = document.createElement(tag); element.textContent = text; element.className = className; return element;
};
const cleanText = (text) => (text || '').replace(/\$\d+\$/g, '').replace(/\\n/g, '\n');
const qualityBadge = (item) => node('span', item.qualityName, `quality-badge quality-${item.qualityCode ?? 'unknown'}`);
const cell = (text, className = '') => {
  const element = document.createElement('td'); element.textContent = text; element.className = className; return element;
};
const option = (value, label) => {
  const element = document.createElement('option'); element.value = value; element.textContent = label; return element;
};

export function itemCatalogPage() {
  return `<div class="catalog-layout"><aside class="panel catalog-categories" aria-label="道具分类"><div class="eyebrow">ITEM CATEGORIES</div><h2>道具分类</h2><div id="item-categories"><p class="muted">正在读取分类…</p></div><p class="category-note">GM 浏览分类<br>保留原始类型编号</p></aside>
    <section class="panel catalog-results"><div class="section-heading"><h2>本地物品资料</h2><span class="read-only-badge">只读查询</span></div>
      <form id="item-search"><div class="catalog-filters item-catalog-filters"><label class="field"><span>资料来源</span><select name="source" aria-label="资料来源"><option value="all">全部来源</option><option value="C_Item.ini">普通物品 · C_Item</option><option value="C_ItemMall.ini">商城物品 · C_ItemMall</option></select></label><label class="field"><span>原始类型</span><select name="itemType" aria-label="原始类型"><option value="all">全部类型</option></select></label><label class="field"><span>品质</span><select name="quality" aria-label="品质"><option value="all">全部品质</option></select></label></div>
      <div class="search-form"><input class="catalog-keyword" name="keyword" aria-label="物品搜索关键词" placeholder="搜索物品名称、client_id 或中文说明" maxlength="100"><button class="button" type="submit">搜索</button><button class="button secondary" id="item-reset" type="button">重置</button></div></form>
      <div class="catalog-summary"><span id="item-result-count" role="status" aria-live="polite">正在读取资源库…</span><label>每页 <select id="item-page-size" aria-label="每页条数"><option value="10">10</option><option value="25" selected>25</option><option value="50">50</option><option value="100">100</option></select> 条</label></div>
      <div class="table-scroll catalog-table-wrap"><table class="catalog-table"><thead><tr><th scope="col">client_id</th><th scope="col">物品名称 / 来源</th><th scope="col">品质</th><th scope="col">分类 / 原始类型</th><th scope="col">等级</th><th scope="col">堆叠原值</th><th scope="col">固定效果</th></tr></thead><tbody id="item-rows"></tbody></table></div>
      <div class="catalog-pagination"><span id="item-page-caption">—</span><div><button class="button secondary" id="item-prev" disabled>上一页</button><button class="button secondary" id="item-next" disabled>下一页</button></div></div><div class="panel-bottom" id="item-source-caption">当前版本本地资源库 · 18.0.1.58</div>
    </section></div>
    <dialog id="item-detail-dialog" class="item-detail-dialog" aria-labelledby="item-detail-title"><div class="dialog-heading"><div><div class="eyebrow">ITEM REFERENCE</div><h2 id="item-detail-title">物品详情</h2></div><button class="icon-button" id="item-detail-close" aria-label="关闭物品详情">×</button></div><div id="item-detail-content"></div></dialog>`;
}

export function bindItemCatalog(view, { request, record, toast, onUseItem }) {
  const form = view.querySelector('#item-search');
  const rows = view.querySelector('#item-rows');
  const count = view.querySelector('#item-result-count');
  const prev = view.querySelector('#item-prev');
  const next = view.querySelector('#item-next');
  const typeSelect = form.elements.itemType;
  const qualitySelect = form.elements.quality;
  const dialog = view.querySelector('#item-detail-dialog');
  const detailContent = view.querySelector('#item-detail-content');
  let category = 'all';
  let page = 1;
  let pageSize = 25;
  let total = 0;
  let queryNumber = 0;
  let detailNumber = 0;

  function messageRow(title, detail = '') {
    const row = document.createElement('tr'); const content = document.createElement('td'); content.colSpan = 7;
    const container = document.createElement('div'); container.className = 'empty-state';
    const heading = document.createElement('strong'); heading.textContent = title; container.append(heading);
    if (detail) { const paragraph = document.createElement('p'); paragraph.textContent = detail; container.append(paragraph); }
    content.append(container); row.append(content); rows.replaceChildren(row);
  }

  function updateCategories(data) {
    const container = view.querySelector('#item-categories'); container.replaceChildren();
    const allCount = data.sources.filter((source) => form.elements.source.value === 'all' || source.name === form.elements.source.value).reduce((sum, source) => sum + source.count, 0);
    [{ id: 'all', name: '全部道具', count: allCount }, ...data.categories].forEach((entry) => {
      const button = document.createElement('button'); button.className = 'category-button'; button.type = 'button';
      button.setAttribute('aria-pressed', String(entry.id === category));
      const label = document.createElement('span'); label.textContent = entry.name;
      const badge = document.createElement('span'); badge.className = 'mono'; badge.textContent = number(entry.count);
      button.append(label, badge); button.addEventListener('click', () => {
        category = entry.id; page = 1; typeSelect.value = 'all'; void load(true);
      }); container.append(button);
    });
    const previousType = typeSelect.value;
    typeSelect.replaceChildren(option('all', '全部类型'));
    data.types.forEach((entry) => typeSelect.append(option(entry.id == null ? 'unknown' : String(entry.id),
      `${entry.id == null ? '未解析类型' : `类型 ${entry.id}`} · ${number(entry.count)} 条`)));
    typeSelect.value = [...typeSelect.options].some((entry) => entry.value === previousType) ? previousType : 'all';
    const previousQuality = qualitySelect.value;
    const previousQualityLabel = qualitySelect.selectedOptions[0]?.textContent;
    qualitySelect.replaceChildren(option('all', '全部品质'));
    data.qualities.forEach((entry) => qualitySelect.append(option(entry.code == null ? 'unknown' : String(entry.code), `${entry.name} · ${number(entry.count)} 条`)));
    if (![...qualitySelect.options].some((entry) => entry.value === previousQuality))
      qualitySelect.append(option(previousQuality, (previousQualityLabel || '当前品质').replace(/ · [\d,]+ 条$/, ' · 0 条')));
    qualitySelect.value = previousQuality;
  }

  function renderRows(items) {
    rows.replaceChildren();
    items.forEach((item) => {
      const row = document.createElement('tr'); row.append(cell(item.clientId == null ? item.clientKey : String(item.clientId), 'mono'));
      const nameCell = document.createElement('td');
      const button = document.createElement('button'); button.className = 'item-name-button';
      button.textContent = item.name || '未命名物品'; button.setAttribute('aria-label', `查看 ${item.name || item.clientKey} · ${sourceName(item.source)}`);
      button.addEventListener('click', () => { void showDetail(item); });
      const caption = document.createElement('small'); caption.className = 'item-cell-caption'; caption.textContent = `${sourceName(item.source)} · ${item.source}`;
      nameCell.append(button, caption); row.append(nameCell);
      const qualityCell = cell(''); qualityCell.append(qualityBadge(item)); row.append(qualityCell);
      const categoryCell = cell(item.categoryName); const type = document.createElement('small'); type.className = 'item-cell-caption';
      type.textContent = item.itemType == null ? '未解析类型' : `类型 ${item.itemType}`; categoryCell.append(type);
      row.append(categoryCell, cell(number(item.requiredLevel)), cell(number(item.stackLimit)), cell(item.fixedEffectCount ? `${item.fixedEffectCount} 个引用` : '—')); rows.append(row);
    });
    if (!items.length) messageRow('没有匹配的物品', '调整分类、来源、类型或关键词后重试。');
  }

  async function load(logQuery = false) {
    const sequence = ++queryNumber;
    const parameters = new URLSearchParams({ source: form.elements.source.value, category, keyword: form.elements.keyword.value.trim(), page: String(page), pageSize: String(pageSize) });
    if (typeSelect.value === 'unknown') parameters.set('unknownType', 'true');
    else if (typeSelect.value !== 'all') parameters.set('itemType', typeSelect.value);
    if (qualitySelect.value === 'unknown') parameters.set('unknownQuality', 'true');
    else if (qualitySelect.value !== 'all') parameters.set('qualityCode', qualitySelect.value);
    count.textContent = '正在查询资源库…'; prev.disabled = next.disabled = true;
    rows.closest('table').setAttribute('aria-busy', 'true');
    try {
      const { body } = await request(`/api/gm/items?${parameters}`);
      if (sequence !== queryNumber) return;
      total = body.total; page = body.page;
      updateCategories(body); renderRows(body.items);
      rows.closest('.catalog-table-wrap').scrollTop = 0;
      count.textContent = `找到 ${number(total)} 条物品资料`;
      const pages = Math.max(1, Math.ceil(total / pageSize));
      view.querySelector('#item-page-caption').textContent = `第 ${page} / ${pages} 页${total ? ` · ${number((page - 1) * pageSize + 1)}–${number(Math.min(page * pageSize, total))} 条` : ''}`;
      prev.disabled = page <= 1; next.disabled = page >= pages;
      view.querySelector('#item-source-caption').textContent = body.sources.map((source) => `${source.name}：${number(source.count)} 条`).join(' / ');
      if (logQuery) record('items', '查询物品资料', `${number(total)} 条匹配`);
    } catch (error) {
      if (sequence !== queryNumber) return;
      messageRow('无法读取物品资料', error.message); count.textContent = '查询失败';
      view.querySelector('#item-page-caption').textContent = '—';
      if (logQuery) record('items', '查询物品资料', '读取失败');
    } finally { if (sequence === queryNumber) rows.closest('table').setAttribute('aria-busy', 'false'); }
  }

  function detailsList(values) {
    const list = document.createElement('dl'); list.className = 'item-facts';
    values.forEach(([label, value]) => { const dt = document.createElement('dt'); dt.textContent = label; const dd = document.createElement('dd'); dd.textContent = value; list.append(dt, dd); });
    return list;
  }

  function renderDetail(data) {
    detailContent.replaceChildren();
    const item = data.item;
    document.querySelector('#item-detail-title').textContent = item.name || '未命名物品';
    const identity = node('div', '', 'item-identity');
    identity.append(qualityBadge(item), node('span', `${sourceName(item.source)} · ID ${item.clientKey}`, 'mono'), node('span', '模板资料', 'read-only-badge'));
    detailContent.append(identity);
    detailContent.append(detailsList([
      ['client_id', item.clientId == null ? '无法解析为数值' : String(item.clientId)], ['原始 client_key', item.clientKey],
      ['来源', item.source], ['GM 浏览分类', item.categoryName], ['原始类型', number(item.itemType)],
      ['需求等级', number(item.requiredLevel)], ['堆叠原值', number(item.stackLimit)], ['初始耐久原值', number(data.initialDurability)],
      ['职业掩码原值', data.classMask == null ? '—' : String(data.classMask)], ['效果 ID 原文', data.effectIds || '空'],
      ['品质码 / 原文', `${item.qualityCode ?? '未解析'} / ${item.qualityRaw || '空（默认0）'}`], ['装备部位原值', number(data.equipmentPart)],
      ['等级上限原值', number(data.maximumLevel)], ['体型掩码原值', number(data.bodyTypeMask)], ['静态flags原文', data.staticFlagsRaw || '空'],
      ['原名称', item.nameBase || '空'], ['中文名称', item.nameCn || '无中文名称']
    ]));
    const attributes = node('section', '', 'item-attribute-section'); attributes.append(node('h3', '模板基础属性'));
    const stats = node('div', '', 'item-stat-grid');
    data.baseAttributes.forEach((attribute) => {
      const stat = node('div', '', 'item-stat'); stat.append(node('span', attribute.name), node('strong', number(attribute.value), 'mono'));
      stat.title = `原文：${attribute.raw || '空（基础贡献0）'}`; stats.append(stat);
    });
    attributes.append(stats, node('p', '基础原值；实例品质、强化和组合贡献另行计算。', 'item-section-note')); detailContent.append(attributes);
    const fixed = node('section', '', 'item-effect-section'); fixed.append(node('h3', `固定效果 · ${data.fixedEffects.length} 个引用`), node('p', '由模板直接引用，独立于组合四槽。概率触发和指定目标条件按原说明展示。', 'item-section-note'));
    data.fixedEffects.forEach((effect) => fixed.append(effectCard(effect)));
    if (!data.fixedEffects.length) fixed.append(node('p', '模板没有直接效果引用。', 'muted'));
    detailContent.append(fixed);
    const combos = data.combinations;
    if (combos) {
      const section = node('section', '', 'item-combo-section');
      section.append(node('h3', `组合候选 · 组 ${combos.group ?? '未解析'} · ${combos.candidates.length} 条`), node('p', combos.note, 'item-section-note'));
      if (combos.candidates.length) {
        const wrap = node('div', '', 'table-scroll item-combo-table'); const table = node('table');
        table.innerHTML = '<thead><tr><th scope="col">组合ID / 名称</th><th scope="col">类别 / 等级</th><th scope="col">属性 / 效果</th><th scope="col">权重 / 去重键</th></tr></thead>';
        const body = node('tbody');
        const elementNames = ['无元素', '风', '火', '雷', '冰', '圣光', '黑暗'];
        combos.candidates.forEach((combo) => {
          const row = node('tr');
          row.append(cell(`${combo.clientId} · ${combo.name || '未命名组合'}`), cell(`类别${combo.category} · ${combo.minimumLevel || '0'}～${combo.maximumLevel || '0'}`));
          const value = cell('');
          if (combo.category === 0) value.append(node('div', `攻击属性：${elementNames[Number(combo.attackAttribute || 0)] ?? `未映射 ${combo.attackAttribute}`}`));
          const contributions = combo.attributes.filter((a) => a.value !== 0).map((a) => `${a.name} ${a.value == null ? a.raw : number(a.value)}`);
          if (contributions.length) value.append(node('div', contributions.join(' / ')));
          if (combo.effect) value.append(effectCard(combo.effect));
          if (!value.childNodes.length) value.append(node('span', '六轴数值与直接效果为空', 'muted'));
          row.append(value, cell(`${combo.weight || '0'} / ${combo.uniqueKey || '0'}`, 'mono')); body.append(row);
        });
        table.append(body); wrap.append(table); section.append(wrap);
      }
      detailContent.append(section);
    }
    const descriptionTitle = document.createElement('h3'); descriptionTitle.textContent = '物品中文说明';
    const description = document.createElement('p'); description.className = 'item-description';
    description.textContent = data.description ? cleanText(data.description) : '资源中没有中文说明。';
    detailContent.append(descriptionTitle, description);
    const use = document.createElement('button'); use.className = 'button secondary'; use.textContent = '选择此道具';
    use.disabled = item.clientId == null || item.clientId === 0;
    use.addEventListener('click', () => { dialog.close(); onUseItem(item); toast('已选择道具，可继续选择目标角色并预览。'); });
    const actions = document.createElement('div'); actions.className = 'item-detail-actions';
    const hint = document.createElement('span'); hint.className = 'muted'; hint.textContent = '数值按资源原值显示，发放条件待业务服务校验。';
    actions.append(use, hint); detailContent.append(actions);
    const rawSection = document.createElement('details'); rawSection.className = 'raw-fields-section';
    const summary = document.createElement('summary'); summary.textContent = '原始字段与来源证据'; rawSection.append(summary);
    const tools = document.createElement('div'); tools.className = 'raw-field-tools';
    const sourceSelect = document.createElement('select'); sourceSelect.setAttribute('aria-label', '字段资料来源');
    data.resources.forEach((source, index) => sourceSelect.append(option(String(index), `${source.source} · 原始行 ${source.sourceRow}`)));
    const search = document.createElement('input'); search.placeholder = '搜索字段名、序号或原值'; search.setAttribute('aria-label', '搜索原始字段');
    tools.append(sourceSelect, search); rawSection.append(tools);
    const confirmedLabel = node('label', '', 'confirmed-field-filter'); const confirmedOnly = document.createElement('input'); confirmedOnly.type = 'checkbox';
    confirmedLabel.append(confirmedOnly, node('span', '只看已确认字段')); rawSection.append(confirmedLabel);
    const metadata = document.createElement('p'); metadata.className = 'source-evidence mono'; rawSection.append(metadata);
    const wrapper = document.createElement('div'); wrapper.className = 'table-scroll raw-fields-table';
    const table = document.createElement('table'); table.innerHTML = '<thead><tr><th scope="col">序号</th><th scope="col">字段</th><th scope="col">状态</th><th scope="col">原值</th></tr></thead>';
    const tbody = document.createElement('tbody'); table.append(tbody); wrapper.append(table); rawSection.append(wrapper); detailContent.append(rawSection);
    function updateFields() {
      tbody.replaceChildren();
      const source = data.resources[Number(sourceSelect.value)]; if (!source) return;
      metadata.textContent = `SHA-256: ${source.sha256}\n原始行：${source.sourceRow}（从 0 起） · 字段数：${source.fields.length}`;
      const keyword = search.value.trim().toLowerCase();
      source.fields.filter((field) => (!confirmedOnly.checked || field.status === 'confirmed') && (!keyword || `${field.ordinal} ${field.column} ${field.value ?? ''}`.toLowerCase().includes(keyword))).forEach((field) => {
        const row = document.createElement('tr'); const status = cell(field.status === 'confirmed' ? '已确认' : field.status === 'source_key' ? '原始键' : '待验证');
        status.title = field.evidence;
        row.append(cell(String(field.ordinal), 'mono'), cell(field.column, 'mono'), status,
          cell(field.value == null ? 'NULL（字段未出现）' : field.value === '' ? '空字符串' : field.value, 'raw-field-value')); tbody.append(row);
      });
    }
    sourceSelect.addEventListener('change', updateFields); search.addEventListener('input', updateFields); confirmedOnly.addEventListener('change', updateFields); updateFields();
  }

  function effectCard(effect) {
    const card = node('article', '', 'item-effect-card');
    const heading = node('div', '', 'effect-card-heading'); heading.append(node('strong', effect.name), node('span', `效果ID ${effect.clientKey}`, 'mono'));
    card.append(heading, node('p', effect.description ? cleanText(effect.description) : '没有唯一的中文效果说明。', 'effect-description'));
    if (effect.issue) card.append(node('p', effect.issue, 'effect-issue'));
    if (effect.macros.length) {
      const raw = node('details', '', 'effect-macros'); raw.append(node('summary', '查看效果命令与条件槽'));
      effect.macros.forEach((macro) => raw.append(node('p', `槽${macro.slot} · ${macro.isEvent ? '事件槽' : '普通槽'} · 宏${macro.id} (${macro.arguments.map((arg) => arg || '0').join(', ')})`, 'mono')));
      card.append(raw);
    }
    return card;
  }

  async function showDetail(item) {
    const sequence = ++detailNumber;
    document.querySelector('#item-detail-title').textContent = '物品详情'; detailContent.textContent = '正在读取物品定义…';
    if (!dialog.open) dialog.showModal();
    try {
      const { body } = await request(`/api/gm/items/detail?${new URLSearchParams({ source: item.source, clientKey: item.clientKey })}`);
      if (sequence !== detailNumber) return;
      renderDetail(body);
    } catch (error) { if (sequence === detailNumber) detailContent.textContent = error.message; }
  }

  view.querySelector('#item-detail-close').addEventListener('click', () => dialog.close());
  dialog.addEventListener('close', () => { detailNumber++; });
  form.addEventListener('submit', (event) => { event.preventDefault(); page = 1; void load(true); });
  form.elements.source.addEventListener('change', () => { typeSelect.value = 'all'; page = 1; void load(true); });
  typeSelect.addEventListener('change', () => { page = 1; void load(true); });
  qualitySelect.addEventListener('change', () => { page = 1; void load(true); });
  view.querySelector('#item-page-size').addEventListener('change', (event) => { pageSize = Number(event.target.value); page = 1; void load(); });
  view.querySelector('#item-reset').addEventListener('click', () => { form.reset(); category = 'all'; page = 1; void load(true); });
  prev.addEventListener('click', () => { page--; void load(); }); next.addEventListener('click', () => { page++; void load(); });
  messageRow('正在读取物品资料'); void load();
}
