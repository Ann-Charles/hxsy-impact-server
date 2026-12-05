import { itemCatalogPage, bindItemCatalog } from './item-catalog.js';
import { managementPage, bindManagement } from './management.js';
import { grantsPage, bindGrants } from './grant-picker.js';
import { presentationPage, bindPresentation } from './presentation.js';
import { runtimeConfigurationPage, bindRuntimeConfiguration } from './runtime-configuration.js';
import { mallManagementPage, bindMallManagement } from './mall-management.js';
import { serverManagementPage, bindServerManagement } from './server-management.js';

const icons = {
  overview: '<rect x="3" y="3" width="7" height="7" rx="1.5"/><rect x="14" y="3" width="7" height="7" rx="1.5"/><rect x="3" y="14" width="7" height="7" rx="1.5"/><rect x="14" y="14" width="7" height="7" rx="1.5"/>',
  accounts: '<circle cx="9" cy="8" r="3"/><path d="M3 21v-3a6 6 0 0 1 12 0v3M16 5a3 3 0 0 1 0 6m2 3a5 5 0 0 1 3 5v2"/>',
  items: '<path d="m12 3 9 5-9 5-9-5 9-5Zm-9 5v9l9 5 9-5V8M12 13v9M7.5 5.5l9 5"/>',
  dungeons: '<path d="M4 21V7l4-4h8l4 4v14M8 21v-7a4 4 0 0 1 8 0v7M2 21h20M8 7h8"/>',
  audit: '<rect x="5" y="3" width="14" height="18" rx="2"/><path d="M9 8h6m-6 4h6m-6 4h4"/>',
  settings: '<path d="M4 7h16M4 17h16"/><circle cx="9" cy="7" r="3"/><circle cx="15" cy="17" r="3"/>',
  rmi: '<circle cx="5" cy="12" r="2"/><circle cx="19" cy="5" r="2"/><circle cx="19" cy="19" r="2"/><path d="M7 12h5m0 0V5h5m-5 7v7h5"/>',
  arrow: '<path d="M5 12h14m-5-5 5 5-5 5"/>',
  search: '<circle cx="10" cy="10" r="6"/><path d="m15 15 5 5"/>',
  clock: '<circle cx="12" cy="12" r="9"/><path d="M12 7v5l3 2"/>',
};
const icon = (name, className = '') => `<svg class="icon ${className}" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">${icons[name] || icons.overview}</svg>`;
const pages = {
  mall: { nav: '商城管理', title: '商城管理', eyebrow: 'MALL OPERATIONS', description: '维护独立商品、目录树、炼金奖励、许愿池与英雄远征，查看官服采集和修改记录。' },
  overview: { nav: '工作台总览', title: '工作台总览', eyebrow: 'OPERATIONS OVERVIEW', description: '从账号、道具与副本开始管理本地世界。' },
  accounts: { nav: '账号管理', title: '账号管理', eyebrow: 'ACCOUNT MANAGEMENT', description: '查询本地账号与角色，创建账号或重置密码。' },
  characters: { nav: '角色管理', title: '角色管理', eyebrow: 'CHARACTER MANAGEMENT', description: '查找本地角色，查看保存的属性、背包与装备。' },
  items: { nav: '道具管理', title: '道具管理', eyebrow: 'LOCAL ITEM CATALOG', description: '按品质与分类查找道具，查看基础属性、固定效果和组合候选。' },
  grants: { nav: '道具发放', title: '道具发放', eyebrow: 'ITEM DELIVERY', description: '选择在线角色与道具，确认发放并查看到账记录。' },
  dungeons: { nav: '副本管理', title: '副本管理', eyebrow: 'DUNGEON MANAGEMENT', description: '查看副本定义与运行实例，管理开放和重置。' },
  resources: { nav: '资源与动作', title: '资源与动作', eyebrow: 'PRESENTATION RESOURCES', description: '查找光效、声音与模型动作，将测试发送到在线角色。' },
  audit: { nav: '操作记录', title: '操作记录', eyebrow: 'ACTIVITY LOG', description: '查看当前页面会话中的查询、账号操作与本地预览记录。' },
  settings: { nav: '连接设置', title: '连接设置', eyebrow: 'CONNECTION SETTINGS', description: '查看工作台运行状态与后续连接入口。' },
  configuration: { nav: '运营配置', title: '运营配置', eyebrow: 'RUNTIME CONFIGURATION', description: '调整掉落、商城、场景同步和经验倍率，保存后热生效。' },
  server: { nav: '服务端管理', title: '服务端管理', eyebrow: 'BUILD & DEPLOY', description: '编译服务端，部署已有构建，或重新启动当前运行副本。' },
};
const moduleDescriptions = {
  mall: ['商城管理', '独立商品与目录树，炼金、许愿池、英雄远征配置', '05'],
  accounts: ['账号与角色', '账号查询、新建与密码重置、角色详情', '01'],
  items: ['道具管理', '本地资源查询、分类筛选、物品详情', '02'],
  dungeons: ['副本与实例', '副本查询、开放状态、实例重置', '03'],
  resources: ['资源与动作', '光效与声音引用、角色动作检索及客户端播放', '04'],
};
const pendingButton = (text) => `<button class="button secondary" disabled>${text}<span class="button-tag">待接入</span></button>`;
const sectionTitle = (title, detail = '') => `<div class="section-heading"><h2>${title}</h2>${detail ? `<span class="muted">${detail}</span>` : ''}</div>`;
const field = (label, name, placeholder, options = '') => `<label class="field"><span>${label}</span><input name="${name}" placeholder="${placeholder}" ${options}></label>`;
const emptyTable = (headers, title, description) => `<div class="table-scroll"><table><thead><tr>${headers.map((header) => `<th scope="col">${header}</th>`).join('')}</tr></thead><tbody><tr><td colspan="${headers.length}"><div class="empty-state"><span class="empty-icon">${icon('search')}</span><strong>${title}</strong><p>${description}</p></div></td></tr></tbody></table></div>`;
const searchForm = (name, placeholder) => `<form class="search-form" data-query="${name}"><div class="search-input">${icon('search')}<input name="keyword" aria-label="查询关键词" placeholder="${placeholder}" maxlength="100"></div><button class="button" type="submit">查询占位</button></form>`;
const logs = [];
const views = new Map();
const controllers = new Map();
let draftCharacter = null;
let draftAccount = null;
let currentPage = 'overview';
let toastTimer;
let draftItem = null;
icons.grants = icons.items;
icons.resources = icons.rmi;
icons.characters = icons.accounts;
icons.configuration = icons.settings;
icons.mall = icons.items;
icons.server = '<rect x="3" y="3" width="18" height="7" rx="2"/><rect x="3" y="14" width="18" height="7" rx="2"/><path d="M7 6.5h.01M7 17.5h.01M11 6.5h6M11 17.5h6"/>';

function overviewPage() {
  return `<div class="overview-layout"><div class="overview-primary">
    ${sectionTitle('管理入口', '4 个业务模块 · 1 个移植工具')}
    <div class="module-list">${Object.entries(moduleDescriptions).map(([key, [title, description, number]]) => `<a class="module-row" href="#${key}"><span class="module-number mono">${number}</span><span class="module-icon">${icon(key)}</span><span class="module-copy"><strong>${title}</strong><span>${description}</span></span><span class="pill">${key === 'dungeons' ? '待接入' : '已接入'}</span>${icon('arrow', 'module-arrow')}</a>`).join('')}<a class="module-row" href="rmi.html"><span class="module-number mono">05</span><span class="module-icon">${icon('rmi')}</span><span class="module-copy"><strong>RMI 移植台账</strong><span>逐项查看接入状态、关联回包与业务链路</span></span><span class="pill">只读台账</span>${icon('arrow', 'module-arrow')}</a></div>
    <section class="panel status-panel">${sectionTitle('服务状态', '当前环境')}
      <div class="status-grid"><div><span>GM 工作台</span><strong><i class="status-dot green"></i>页面可用</strong></div><div><span>本地业务数据</span><strong>本地账号库已接入</strong></div><div><span>客户端资料版本</span><strong class="mono">18.0.1.58</strong></div></div>
      <div class="panel-bottom">账号与角色读取本地业务库；道具发放连接本地游戏服，副本实例待接入。</div>
    </section>
    <section class="panel activity-panel">${sectionTitle('最近活动', '<a href="#audit" class="text-link">查看全部 →</a>')}<div data-recent-logs class="recent-logs"></div></section>
  </div><aside class="overview-aside"><section class="launch-panel"><div class="eyebrow">QUICK START</div><h2>从一件物品<br>开始查找</h2><p>按分类浏览本地资料，查看中文说明与原始字段。</p><a class="button" href="#items">打开道具管理 ${icon('arrow')}</a><div class="launch-art" aria-hidden="true"><div class="orbit orbit-one"></div><div class="orbit orbit-two"></div>${icon('items')}</div><span class="launch-caption mono">ITEM / REFERENCE</span></section>
    <section class="scope-panel"><div class="eyebrow">THIS VERSION</div><h3>本版可用</h3><ul><li>本地物品分类与检索</li><li>物品详情与原始字段</li><li>账号新建与密码重置</li><li>角色属性与背包查询</li><li>选择在线角色与道具，确认发放并留存记录</li></ul><div class="scope-divider"></div><p>道具支持在线发放；副本操作待接入。</p></section>
  </aside></div>`;
}

function dungeonsPage() {
  return `<section class="panel">${sectionTitle('副本目录', '定义与运行状态')}<div class="panel-toolbar">${searchForm('dungeons', '副本名称 / client_id')}<div class="toolbar-actions">${pendingButton('刷新状态')}</div></div>${emptyTable(['client_id', '副本名称', '开放状态', '运行实例', '操作'], '副本查询待接入', '连接业务服务后将在此显示副本与实例。')}</section>
    <section class="panel detail-panel">${sectionTitle('实例操作', '功能占位')}<div class="instance-fields">${field('副本 client_id', 'dungeonId', '输入客户端原始副本 ID', 'inputmode="numeric" maxlength="10"')}${field('实例 ID', 'instanceId', '输入需要管理的实例 ID', 'maxlength="80"')}<label class="field"><span>操作原因</span><input name="dungeonReason" placeholder="记录开放、关闭或重置原因" maxlength="200"></label></div><div class="action-bar">${pendingButton('开放副本')}${pendingButton('关闭副本')}${pendingButton('重置实例')}</div></section>`;
}

function auditPage() {
  return `<section class="panel">${sectionTitle('会话记录', '仅保存在当前页面内存中')}<div class="panel-toolbar"><label class="inline-field">模块<select id="log-filter" aria-label="模块"><option value="all">全部模块</option><option value="accounts">账号管理</option><option value="characters">角色管理</option><option value="items">道具管理</option><option value="grants">道具发放</option><option value="dungeons">副本管理</option><option value="resources">资源与动作</option><option value="settings">连接设置</option></select></label><button class="button secondary" id="clear-logs">清空会话记录</button></div><div class="table-scroll"><table><thead><tr><th scope="col">时间</th><th scope="col">模块</th><th scope="col">操作</th><th scope="col">结果</th></tr></thead><tbody id="audit-rows"></tbody></table></div><div class="panel-bottom">刷新或关闭页面后清空。道具成功发放的持久记录请在道具发放页查看。</div></section>`;
}

function settingsPage() {
  return `<div class="two-column"><section class="panel settings-panel">${sectionTitle('工作台连接')}<dl class="settings-list"><div><dt>工作台地址</dt><dd id="host-address" class="mono"></dd></div><div><dt>页面服务</dt><dd id="host-status">检查中…</dd></div><div><dt>本地业务数据</dt><dd><span class="pill">账号与角色已接入</span></dd></div><div><dt>运行模式</dt><dd>本地业务库与资源库</dd></div></dl><button class="button secondary" id="refresh-status">检查页面服务</button></section>
    <section class="panel settings-panel">${sectionTitle('业务连接', '功能占位')}<label class="field"><span>GM 服务地址</span><input placeholder="待定义服务端 GM 接口" disabled></label><label class="field"><span>管理员身份</span><input placeholder="待接入认证与权限" disabled></label><button class="button full-width" disabled>连接业务服务 · 待接入</button><p class="form-help">工作台暂不具备登录、业务权限与远程管理能力。</p></section></div>`;
}

const renderers = { overview: overviewPage, accounts: () => managementPage('accounts'), characters: () => managementPage('characters'), items: itemCatalogPage, grants: grantsPage, resources: presentationPage, dungeons: dungeonsPage, audit: auditPage, settings: settingsPage, configuration: runtimeConfigurationPage };
renderers.mall = mallManagementPage;
renderers.server = serverManagementPage;
document.querySelector('#navigation').innerHTML = Object.entries(pages).map(([key, page], index) => `${index === 6 ? '<div class="nav-divider"></div><div class="nav-label">工具 <span>TOOLS</span></div>' : ''}<a href="#${key}" data-page="${key}">${icon(key)}<span>${page.nav}</span>${index < 6 ? '<span class="nav-indicator"></span>' : ''}</a>`).join('') + `<a href="rmi.html">${icon('rmi')}<span>RMI 移植台账</span></a>`;

function toast(message) {
  const element = document.querySelector('#toast');
  element.textContent = message;
  element.hidden = false;
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => { element.hidden = true; }, 5000);
}

function record(module, action, result) {
  logs.unshift({ time: new Date().toLocaleTimeString('zh-CN', { hour12: false }), module, action, result });
  if (logs.length > 200) logs.pop();
  updateLogs();
}

function updateLogs() {
  const rows = views.get('audit')?.querySelector('#audit-rows');
  if (rows) {
    const filter = views.get('audit').querySelector('#log-filter').value;
    const visible = logs.filter((entry) => filter === 'all' || filter === entry.module);
    rows.replaceChildren();
    if (!visible.length) {
      rows.innerHTML = '<tr><td colspan="4"><div class="empty-state"><strong>暂无会话记录</strong><p>查询、账号操作与发放单预览将在此记录。</p></div></td></tr>';
    } else {
      visible.forEach((entry) => {
        const row = document.createElement('tr');
        [entry.time, pages[entry.module]?.nav ?? entry.module, entry.action, entry.result].forEach((value) => {
          const cell = document.createElement('td'); cell.textContent = value; row.append(cell);
        });
        rows.append(row);
      });
    }
  }
  const recent = views.get('overview')?.querySelector('[data-recent-logs]');
  if (recent) {
    recent.replaceChildren();
    if (!logs.length) recent.innerHTML = `<div class="recent-empty">${icon('clock')}<span>暂无操作。查询或预览发放单后，记录将在此出现。</span></div>`;
    logs.slice(0, 3).forEach((entry) => {
      const row = document.createElement('div'); row.className = 'recent-entry';
      const time = document.createElement('span'); time.className = 'mono muted'; time.textContent = entry.time;
      const text = document.createElement('span'); text.textContent = `${pages[entry.module]?.nav ?? entry.module} / ${entry.action}`;
      const result = document.createElement('span'); result.className = 'muted'; result.textContent = entry.result;
      row.append(time, text, result); recent.append(row);
    });
  }
}

async function request(path, options = {}) {
  const controller = new AbortController();
  const timeout = setTimeout(() => controller.abort(), options.timeoutMs || 5000);
  try {
    const response = await fetch(path, { signal: controller.signal, cache: 'no-store', ...options, ...(options.body ? { headers: { 'Content-Type': 'application/json', 'X-GM-Action': 'local', ...options.headers }, body: JSON.stringify(options.body) } : {}) })
      .catch(() => { throw new Error('本地服务无法连接或请求超时，请检查服务后重试。'); });
    const body = await response.json().catch(() => { throw new Error('服务返回了无法识别的数据，请重试。'); });
    if (response.status === 501 && body.status === 'not_implemented') return { pending: true, body };
    if (!response.ok) { const error = new Error(body.message || '查询未能完成，请检查本地服务。'); error.status = response.status; throw error; }
    return { pending: false, body };
  } finally { clearTimeout(timeout); }
}

async function checkStatus(view) {
  const status = view.querySelector('#host-status');
  const button = view.querySelector('#refresh-status');
  status.textContent = '检查中…'; button.disabled = true;
  try {
    const { body } = await request('/api/gm/status');
    status.textContent = body.mode === 'local-resources' ? '可用 · 本地资源与账号管理' : body.mode === 'placeholder' ? '可用 · 框架预览' : '未知运行模式';
  } catch { status.textContent = '页面服务不可用'; }
  finally { button.disabled = false; }
}

function bindView(view, page) {
  view.querySelectorAll('[data-query]').forEach((form) => form.addEventListener('submit', async (event) => {
    event.preventDefault();
    const module = form.dataset.query;
    const button = form.querySelector('button'); button.disabled = true; button.textContent = '查询中…';
    try {
      const keyword = new FormData(form).get('keyword').trim();
      const { pending } = await request(`/api/gm/${module}?keyword=${encodeURIComponent(keyword)}`);
      toast(pending ? '查询接口待接入，未读取游戏数据。' : '真实数据展示适配器待接入。');
      record(module, '查询占位', pending ? '待接入' : '待适配');
    } catch {
      toast('页面服务不可用，请检查本地 GM 服务。'); record(module, '查询占位', '连接失败');
    } finally { button.disabled = false; button.textContent = '查询占位'; }
  }));
  if (page === 'items') {
    bindItemCatalog(view, { request, record, toast, onUseItem: (item) => { draftItem = item; location.hash = 'grants'; } });
  }
  if (page === 'accounts' || page === 'characters') {
    controllers.set(page, bindManagement(view, page, { request, record, toast,
      onUseCharacter: character => { draftCharacter = character; location.hash = 'grants'; },
      onViewCharacters: account => { draftAccount = account; location.hash = 'characters'; }
    }));
  }
  if (page === 'grants') controllers.set(page, bindGrants(view, { request, record, toast }));
  if (page === 'resources') bindPresentation(view, { request, record, toast });
  if (page === 'configuration') bindRuntimeConfiguration(view, { request, record, toast });
  if (page === 'mall') bindMallManagement(view, { request, record, toast });
  if (page === 'server') controllers.set(page, bindServerManagement(view, { request, record, toast }));
  if (page === 'audit') {
    const serverFilter = document.createElement('option'); serverFilter.value = 'server'; serverFilter.textContent = pages.server.nav;
    view.querySelector('#log-filter').append(serverFilter);
    view.querySelector('#log-filter').addEventListener('change', updateLogs);
    view.querySelector('#clear-logs').addEventListener('click', () => { logs.length = 0; updateLogs(); toast('当前会话记录已清空。'); });
  }
  if (page === 'settings') {
    view.querySelector('#host-address').textContent = location.origin;
    view.querySelector('#refresh-status').addEventListener('click', async () => {
      await checkStatus(view); record('settings', '检查页面服务', view.querySelector('#host-status').textContent);
    });
    void checkStatus(view);
  }
}

function navigate() {
  controllers.get(currentPage)?.deactivate?.();
  const requested = location.hash.slice(1);
  currentPage = Object.hasOwn(pages, requested) ? requested : 'overview';
  if (requested && requested !== currentPage) history.replaceState(null, '', '#overview');
  const page = pages[currentPage];
  document.querySelector('#page-title').textContent = page.title;
  document.querySelector('#page-description').textContent = page.description;
  document.querySelector('#page-eyebrow').textContent = page.eyebrow;
  document.querySelector('#breadcrumb-title').textContent = page.nav;
  document.querySelector('.version-tag').textContent = currentPage === 'items' ? '资源库只读' : '本地工作台';
  document.title = `${page.title} · 源神启动 GM`;
  document.querySelectorAll('[data-page]').forEach((link) => {
    const active = link.dataset.page === currentPage;
    link.classList.toggle('active', active);
    if (active) link.setAttribute('aria-current', 'page'); else link.removeAttribute('aria-current');
  });
  if (!views.has(currentPage)) {
    const view = document.createElement('div'); view.className = 'page-view'; view.innerHTML = renderers[currentPage]();
    views.set(currentPage, view); bindView(view, currentPage);
  }
  document.querySelector('#page-content').replaceChildren(views.get(currentPage));
  controllers.get(currentPage)?.activate?.();
  if (currentPage === 'grants') {
    if (draftItem) { controllers.get('grants').selectItem(draftItem); draftItem = null; }
    if (draftCharacter) { controllers.get('grants').selectCharacter(draftCharacter); draftCharacter = null; }
  }
  if (currentPage === 'characters' && draftAccount) { controllers.get('characters').filterAccount(draftAccount); draftAccount = null; }
  updateLogs();
  document.body.classList.remove('nav-open');
  document.querySelector('#menu-toggle').setAttribute('aria-expanded', 'false');
}

document.querySelector('#menu-toggle').addEventListener('click', (event) => {
  const open = document.body.classList.toggle('nav-open'); event.currentTarget.setAttribute('aria-expanded', String(open));
});
document.querySelector('.skip-link').addEventListener('click', (event) => {
  event.preventDefault();
  document.querySelector('#main').focus();
  document.querySelector('#main').scrollIntoView();
});
document.addEventListener('keydown', (event) => {
  if (event.key === 'Escape') { document.body.classList.remove('nav-open'); document.querySelector('#menu-toggle').setAttribute('aria-expanded', 'false'); }
});
['#dialog-close', '#dialog-back'].forEach((selector) => document.querySelector(selector).addEventListener('click', () => document.querySelector('#preview-dialog').close()));
window.addEventListener('hashchange', () => { navigate(); document.querySelector('#main').focus(); window.scrollTo(0, 0); });
navigate();
