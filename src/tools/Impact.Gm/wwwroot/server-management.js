const actions = {
  build: ['01', '编译服务端', '增量编译当前源码。服务保持运行，完成后可以部署新构建。', '开始编译'],
  deploy: ['02', '部署已有构建', '停止服务，复制完整构建及依赖，启动并确认健康状态。在线连接会断开。', '部署并启动'],
  restart: ['03', '重启当前副本', '使用当前运行副本重新启动服务，保留当前版本。在线连接会断开。', '重启服务端'],
};
actions.start = ['04', '启动服务', '按管理器依赖和构建身份检查启动。全部服务按既有顺序接纳。', '启动'];
actions.stop = ['05', '正常停止', '关闭新接纳，排空已接受业务并确认保存；未完成时保留原归属。', '正常停止'];
const statuses = { queued: '准备执行', running: '执行中', succeeded: '已完成', failed: '未完成' };
const pendingKey = 'impact-gm-server-pending';

export function serverManagementPage() {
  return `<div class="server-management-layout"><section class="panel server-live-panel"><div class="section-heading"><div><div class="eyebrow">LOCAL SERVER</div><h2>服务端运行状态</h2></div><button class="button secondary" id="server-refresh">刷新状态</button></div>
    <div class="server-health"><span id="server-health-dot" class="status-dot"></span><strong id="server-health" role="status">正在读取</strong><span class="mono muted" id="server-pid">PID —</span></div>
    <div id="server-fleet" class="server-fleet" aria-label="五服务状态"></div><div class="server-port-list" id="server-ports" aria-label="服务端监听端口"></div><dl class="settings-list"><div><dt>运行版本</dt><dd class="mono" id="server-running-hash">—</dd></div><div><dt>可部署构建</dt><dd id="server-build-state">正在读取</dd></div></dl>
    <details class="server-artifacts"><summary>构建与运行日志</summary><dl><dt>构建目录</dt><dd id="server-build-path"></dd><dt>运行副本</dt><dd id="server-runtime-path"></dd><dt>标准输出</dt><dd id="server-stdout-path"></dd><dt>错误日志</dt><dd id="server-stderr-path"></dd></dl></details>
    <p class="form-error" id="server-error" role="alert"></p><button class="button secondary" id="server-recover" hidden>重新确认提交</button></section>
    <section class="panel server-action-panel"><div class="section-heading"><h2>构建与运行</h2><label class="inline-field">操作目标 <select id="server-target" aria-label="操作服务目标"><option value="all">全部五服务</option><option value="gateway">Gateway</option><option value="login">Login</option><option value="game">Game</option><option value="map">Map</option><option value="archive">Archive</option></select></label></div>${Object.entries(actions).map(([key, [number, title, help, label]]) => `<div class="server-action-row"><span class="module-number mono">${number}</span><div><h3>${title}</h3><p>${help}</p></div><button class="button ${key === 'build' ? 'secondary' : ''}" data-server-action="${key}" disabled>${label}</button></div>`).join('')}</section>
    <section class="panel server-operation-panel"><div class="section-heading"><div><div class="eyebrow">OPERATION JOURNAL</div><h2 id="server-operation-title">最近一次操作</h2></div><span class="pill" id="server-operation-status">暂无记录</span></div><p id="server-operation-message" role="status" aria-live="polite">操作进度与结果会在这里显示。</p><ol class="server-steps" id="server-operation-steps"></ol><div class="server-log-heading"><span class="muted" id="server-operation-time"></span><label class="inline-field"><input id="server-follow-log" type="checkbox" checked>跟随日志</label></div><pre class="server-operation-log mono" id="server-operation-log" tabindex="0" aria-label="服务端操作日志">暂无操作日志。</pre><p class="muted server-log-path" id="server-operation-path"></p></section></div>`;
}

export function bindServerManagement(view, { request, record, toast }) {
  const find = selector => view.querySelector(selector);
  const buttons = [...view.querySelectorAll('[data-server-action]')];
  let state = null; let operation = null; let submitting = false; let active = false; let timer; let reading = false; let needsStateRefresh = false;
  let pending = null;
  try { pending = JSON.parse(sessionStorage.getItem(pendingKey)); } catch { sessionStorage.removeItem(pendingKey); }
  const savePending = value => { pending = value; if (value) sessionStorage.setItem(pendingKey, JSON.stringify(value)); else sessionStorage.removeItem(pendingKey); };
  const running = () => ['queued', 'running'].includes(operation?.operation.status);
  const updateControls = () => {
    buttons.forEach(button => {
      const action = button.dataset.serverAction;
      const target = find('#server-target').value;
      const selected = target === 'all' ? state : state?.services?.find(service => service.role === target);
      button.disabled = submitting || running() || !state || state.busy || !!pending
        || !selected || action === 'deploy' && (target !== 'all' || !state.buildAvailable)
        || action === 'restart' && !(target === 'all' ? state.services?.every(service => service.dll) : selected.dll)
        || action === 'stop' && !(target === 'all' ? state.services?.some(service => service.running) : selected.running)
        || action === 'start' && target !== 'all' && selected.running;
    });
    find('#server-target').disabled = submitting || running() || !!pending;
    find('#server-refresh').disabled = submitting || reading;
    find('#server-recover').hidden = !pending;
    find('#server-recover').disabled = submitting || running();
  };
  const showState = body => {
    state = body;
    find('#server-health').textContent = body.busy ? '服务端操作执行中' : body.fleetReady ? '五服务已就绪' : '五服务尚未全部就绪';
    find('#server-health-dot').classList.toggle('green', body.fleetReady);
    find('#server-pid').textContent = `${body.services.filter(service => service.ready).length} / 5 就绪`;
    find('#server-running-hash').textContent = body.sha256 ? body.sha256.slice(0, 16) : '—';
    find('#server-running-hash').title = body.sha256 || '';
    find('#server-build-state').textContent = body.buildAvailable ? '五服务完整构建可用' : '尚无完整构建，请先编译';
    find('#server-build-state').title = body.buildSha256 || '';
    find('#server-fleet').replaceChildren(...body.services.map(service => {
      const row = document.createElement('article'); row.className = 'server-service';
      const title = document.createElement('strong'); title.textContent = service.role.toUpperCase();
      const status = document.createElement('span'); status.className = service.ready ? 'pill' : 'muted';
      status.textContent = service.ready ? '已就绪' : service.running ? service.authenticated ? service.healthState || service.lifecycle : '健康未确认' : '未运行';
      const detail = document.createElement('p'); detail.className = 'mono muted';
      detail.textContent = `PID ${service.pid ?? '—'} · 管理端口 ${service.managementPort ?? '—'} · ${service.sha256?.slice(0, 12) || '—'}`;
      const builds = document.createElement('p'); builds.className = 'muted';
      builds.textContent = `构建 ${service.buildAvailable ? service.buildSha256?.slice(0, 12) || '可用' : '不完整'} · ${service.diagnostic || ''}`;
      const paths = document.createElement('details');
      const summary = document.createElement('summary'); summary.textContent = '副本与日志'; paths.append(summary);
      for (const [label, key] of [['运行副本', 'dll'], ['构建目录', 'buildDirectory'], ['输出日志', 'stdout'], ['错误日志', 'stderr']]) {
        const path = document.createElement('p'); path.className = 'mono muted'; path.textContent = `${label}：${service[key] || '—'}`; paths.append(path);
      }
      row.append(title, status, detail, builds, paths); return row;
    }));
    for (const [selector, key] of [['#server-build-path', 'buildDirectory'], ['#server-runtime-path', 'dll'], ['#server-stdout-path', 'stdout'], ['#server-stderr-path', 'stderr']]) find(selector).textContent = body[key] || '—';
    find('#server-ports').replaceChildren(...body.ports.map(port => {
      const element = document.createElement('span'); element.className = `server-port ${port.listening ? 'listening' : ''}`;
      element.textContent = `${port.port} · ${port.listening ? '监听中' : '未监听'}`; return element;
    }));
  };
  const showOperation = body => {
    const previous = operation;
    operation = body;
    if (!body) { updateControls(); return; }
    const job = body.operation;
    if (pending?.requestId?.toLowerCase() === job.id.toLowerCase()) savePending(null);
    find('#server-operation-title').textContent = `${actions[job.action]?.[1] || '服务端操作'} · ${job.target || 'all'}`;
    find('#server-operation-status').textContent = statuses[job.status] || job.status;
    find('#server-operation-status').dataset.status = job.status;
    find('#server-operation-message').textContent = job.message;
    find('#server-operation-time').textContent = `${new Date(job.startedUtc).toLocaleString('zh-CN', { hour12: false })}${job.completedUtc ? ` — ${new Date(job.completedUtc).toLocaleTimeString('zh-CN', { hour12: false })}` : ''}`;
    const steps = job.action === 'build' ? [['build', '增量编译']] : job.action === 'stop' ? [['stop', '排空并停止']] : job.action === 'start' ? [['start', '启动服务'], ['health', '管理健康']] : job.action === 'restart' ? [['stop', '排空并停止'], ['start', '启动副本'], ['health', '管理健康']] : [['stop', '排空并停止'], ['copy', '复制完整构建'], ['start', '启动服务'], ['health', '管理健康']];
    const index = steps.findIndex(([key]) => key === body.phase);
    find('#server-operation-steps').replaceChildren(...steps.map(([, label], i) => {
      const item = document.createElement('li');
      item.dataset.state = job.status === 'succeeded' || i < index ? 'done' : i === index ? job.status === 'failed' ? 'failed' : 'active' : 'waiting';
      item.textContent = `${String(i + 1).padStart(2, '0')} / ${label}`; return item;
    }));
    const log = find('#server-operation-log');
    if (log.textContent !== body.log) { log.textContent = body.log || '等待操作输出…'; if (find('#server-follow-log').checked) log.scrollTop = log.scrollHeight; }
    find('#server-operation-path').textContent = `操作 ${job.id} · ${body.logPath}`;
    if (previous?.operation.id === job.id && ['queued', 'running'].includes(previous.operation.status) && !running()) {
      record('server', actions[job.action][1], job.message); toast(job.message); needsStateRefresh = true;
    }
    updateControls();
  };
  const schedule = () => {
    clearTimeout(timer);
    if (active) timer = setTimeout(() => refresh(!running()), running() ? 1000 : 15000);
  };
  const refresh = async full => {
    if (reading) return;
    reading = true; updateControls();
    try {
      if (full || !state) {
        const { body } = await request('/api/gm/server?refresh=true', { timeoutMs: 15000 }); showState(body.state); showOperation(body.operation);
      } else { const { body } = await request('/api/gm/server/operations/current'); showOperation(body); }
      find('#server-error').textContent = '';
      if (needsStateRefresh) { const { body } = await request('/api/gm/server?refresh=true', { timeoutMs: 15000 }); showState(body.state); needsStateRefresh = false; }
    } catch (failure) {
      find('#server-error').textContent = failure.message;
      if (full) {
        state = null;
        find('#server-health').textContent = '状态读取失败';
        find('#server-health-dot').classList.remove('green');
        find('#server-build-state').textContent = '构建状态未确认';
      }
    }
    finally { reading = false; updateControls(); schedule(); }
  };
  const submit = async action => {
    if (submitting || running()) return;
    const payload = pending || { requestId: crypto.randomUUID(), action, target: find('#server-target').value };
    savePending(payload); submitting = true; updateControls(); find('#server-error').textContent = '';
    try {
      const { body } = await request('/api/gm/server/operations', { method: 'POST', body: payload }); showOperation(body);
      record('server', actions[payload.action][1], '操作已提交');
    } catch (failure) {
      if ([400, 403, 409, 415].includes(failure.status)) savePending(null);
      find('#server-error').textContent = `${failure.message}${pending ? ' 使用原操作编号重新确认提交，避免重复执行。' : ''}`;
    } finally { submitting = false; updateControls(); schedule(); }
  };
  buttons.forEach(button => button.addEventListener('click', () => submit(button.dataset.serverAction)));
  find('#server-target').addEventListener('change', updateControls);
  find('#server-recover').addEventListener('click', () => { if (pending) submit(pending.action); });
  find('#server-refresh').addEventListener('click', () => refresh(true));
  return {
    activate() { active = true; void refresh(true); },
    deactivate() { active = false; clearTimeout(timer); },
  };
}
