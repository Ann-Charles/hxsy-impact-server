const groups = [
  ['01', '掉落策略', '新掉落使用新存活时间，已有掉落保持原过期时间。', [
    ['dropLifetimeMilliseconds', '保留时间（毫秒）', 1000, 86400000, 1],
    ['dropVisibilityRadius', '显示半径', 3.6, 4096, .1],
    ['rewardRetryMilliseconds', '奖励失败重试间隔（毫秒）', 100, 60000, 1],
  ]],
  ['02', '商城钱包', '商品分类、单价与上下架请到商城管理维护。首次赠额仅作用于尚未初始化的钱包。', [
    ['mallInitialCredits', '首次钱包赠额', 0, 2147483647, 1],
  ]],
  ['03', '场景可见与同步', '在线视图在下次刷新应用范围与数量。新的调度间隔在下一次计时边界应用，保留场景实体和战斗状态。', [
    ['spawnRadius', '进入显示半径', .1, 4096, .1],
    ['despawnRadius', '离开显示半径', .1, 4096, .1],
    ['maximumVisibleActors', '可见实体上限', 1, 4096, 1],
    ['tickMilliseconds', '视图同步间隔（毫秒）', 20, 10000, 1],
    ['reentryDelayMilliseconds', '重新显示延迟（毫秒）', 0, 60000, 1],
    ['automaticCombatTickMilliseconds', '战斗调度间隔（毫秒）', 20, 1000, 1],
    ['healthCheckpointMilliseconds', '退出血量保存重试间隔（毫秒，0 为默认）', 0, 3600000, 1],
    ['healthCheckpointBatchSize', '每批保存角色上限', 1, 4096, 1],
    ['deathSettlementBatchSize', '每批死亡结算上限', 1, 128, 1],
    ['groundCleanupMilliseconds', '掉落清理间隔（毫秒）', 1000, 3600000, 1],
    ['groundCleanupBatchSize', '每批清理掉落上限', 1, 4096, 1],
  ]],
  ['04', '经验倍率', '任务与打怪分别计算，逐笔向下取整；0 倍关闭对应经验奖励。GM 直接加经验保持原数量。', [
    ['questExperienceBasisPoints', '任务经验倍率', 0, 100, .0001, 10000],
    ['monsterExperienceBasisPoints', '打怪经验倍率', 0, 100, .0001, 10000],
  ]],
];

export function runtimeConfigurationPage() {
  return `<section class="panel"><div class="section-heading"><div><div class="eyebrow">LIVE OPERATING POLICY</div><h2>当前运行配置</h2></div><span class="version-tag" id="config-version">读取中</span></div>
    <div class="panel-toolbar"><p id="config-state" role="status" aria-live="polite">正在连接配置服务…</p><div class="toolbar-actions"><button type="button" class="button secondary" id="config-refresh">重新读取</button><button type="button" class="button secondary" id="config-reload">立即重载</button></div></div>
    <p class="muted">保存经 Archive 事务提交，再分别发布到 Game、Map。加载版本单独确认；已有业务继续使用其固定配置。</p></section>
    <form id="runtime-config-form">${groups.map(([number, title, help, fields]) => `<section class="panel settings-panel"><div class="section-heading"><h2><span class="mono muted">${number} / </span>${title}</h2></div><p class="muted">${help}</p><div class="instance-fields">${fields.map(([key, label, min, max, step]) => `<label class="field"><span>${label}</span><input name="${key}" type="number" min="${min}" max="${max}" step="${step}" required disabled></label>`).join('')}</div></section>`).join('')}
    <section class="panel"><label class="field"><span>修改原因</span><input name="reason" maxlength="200" placeholder="例如：本地测试任务成长速度" required disabled></label><p id="config-error" class="form-error" role="alert"></p><div class="action-bar"><button type="submit" id="config-save" class="button" disabled>保存并发布</button></div></section></form>
    <section class="panel"><div class="section-heading"><h2>强化配置快照</h2><span class="muted">共用重载入口</span></div><p id="config-strengthening" class="muted">等待配置读取。</p></section>`;
}

export function bindRuntimeConfiguration(view, { request, toast, record }) {
  const form = view.querySelector('#runtime-config-form');
  const state = view.querySelector('#config-state');
  const error = view.querySelector('#config-error');
  const buttons = [view.querySelector('#config-refresh'), view.querySelector('#config-reload'), view.querySelector('#config-save')];
  let snapshot = null; let busy = false;
  const setBusy = value => {
    busy = value;
    buttons.forEach(button => { button.disabled = value || button.id === 'config-save' && !snapshot; });
    form.querySelectorAll('input').forEach(input => { input.disabled = value || !snapshot; });
  };
  const display = body => {
    snapshot = body;
    groups.forEach(([, , , fields]) => fields.forEach(([key, , , , , scale = 1]) => { form.elements[key].value = body.runtime[key] / scale; }));
    view.querySelector('#config-version').textContent = `数据库版本 ${body.revision}`;
    state.textContent = `数据库已保存版本 ${body.revision}。${(body.publication || []).map(item => `${item.role}：${item.loadedRevision ?? '未确认'}（${item.applied ? '已加载' : item.message}）`).join('；')}`;
    const strength = body.strengthening;
    view.querySelector('#config-strengthening').textContent = `强化版本 ${strength.revision} · ${strength.enabled ? '开启' : '关闭'} · 最高 ${strength.maximumLevel} 阶 · 单批最多 ${strength.maximumBatch} 次`;
  };
  const load = async reload => {
    if (busy) return;
    setBusy(true); error.textContent = '';
    try { const { body } = await request(reload ? '/api/gm/configuration/reload' : '/api/gm/configuration', reload ? { method: 'POST', body: {}, timeoutMs: 65000 } : { timeoutMs: 65000 }); display(body); }
    catch (failure) { error.textContent = failure.message; state.textContent = '配置读取失败；编辑内容已保留。'; if (!snapshot) view.querySelector('#config-version').textContent = '未连接'; }
    finally { setBusy(false); }
  };
  buttons[0].addEventListener('click', () => load(false));
  buttons[1].addEventListener('click', () => load(true));
  form.addEventListener('submit', async event => {
    event.preventDefault(); if (busy || !snapshot) return;
    const runtime = { ...snapshot.runtime };
    groups.forEach(([, , , fields]) => fields.forEach(([key, , , , , scale = 1]) => { runtime[key] = scale === 1 ? Number(form.elements[key].value) : Math.round(Number(form.elements[key].value) * scale); }));
    if (runtime.despawnRadius < runtime.spawnRadius) { error.textContent = '离开显示半径不能小于进入显示半径。'; return; }
    setBusy(true); error.textContent = '';
    try {
      const { body } = await request('/api/gm/configuration', { method: 'POST', timeoutMs: 65000, body: { expectedRevision: snapshot.revision, runtime, reason: form.elements.reason.value.trim() } });
      display(body); form.elements.reason.value = ''; toast(body.publication?.every(item => item.applied) ? '配置已保存，Game、Map 已加载。' : '配置已保存，部分服务尚未确认加载。'); record('configuration', '保存运营配置', `版本 ${body.revision}`);
    } catch (failure) { error.textContent = failure.message; state.textContent = '保存未确认；请重新读取版本确认结果，编辑内容已保留。'; }
    finally { setBusy(false); }
  });
  load(false);
}
