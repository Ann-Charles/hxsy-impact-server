# 施法者离场后目标效果不消失（2026-10-13）

后续运行状态：已随19:33用户授权的[完整更新](../../deployments/inventory-entry-fix-deployment-20261013.md)部署，最终PID35452，端口/health正常；以下未部署表述是源码交付阶段记录，真实图标仍待重连核对。

## 故障与确认范围

用户反馈太刀施加的暗牙突在换角色后仍留在练习用木桩上，无法自然消失。
本次以共享场景、可控时间和合成效果做最小复现，确认通用源码存在该故障；未读取运行数据库、未执行当前客户端实机验收，也未将截图数值当作算法证据。

原调用链：角色退出 → `SharedSceneInstance.UnregisterPlayer` → 场景更新移除旧代次效果 Owner → 目标周期调度 → `CandidateCombatEffectRuntime.EmitPeriodic` 查找已不存在的 Caster → `periodic-effect-caster-unavailable` → 场景将整个目标 Clock 标为 faulted。后续到期与局部贡献回收均跳过，同一目标上其他施法者的效果也可能被冻结。

最小复现在修复前明确失败于 `Departed caster froze the recipient clock.`。

## 通用实现与候选策略

- 原施法者身份按 `(ActorId, Incarnation)` 判断；离场后不能使用新角色、重连的新代次或目标本人冒充旧来源。
- 已存在效果的剩余时限仍由目标 Clock 推进；原来源不存在时跳过其周期命令及 HP 结算，静态属性、控制与显示继续按原生命周期到期。
- 到期总是撤销目标的贡献、排期、实例与显示绑定。来源相关 End 命令仅在原代次仍登记时运行；来源离场不能阻止目标回收。
- 已因持久化忙而保留的周期提案，若参与者离场，则释放整份旧预约。目标重新准备当前到期调度，不提交已失效的 HP/RNG 提案，也不将其当作目标永久故障。
- 活跃来源的周期、条件、End、事务与故障隔离规则保留。没有技能、职业、地图或怪物 ID 分支。

这属于服务端离场生命周期策略修复；未声称已通过 Impact 实机证明“离场后继续造成伤害”的语义。当前选择是停止旧来源的动态命令，保留目标剩余期限并正常到期。

## 文件与验证

生产改动：`CandidateCombatEffectRuntime.cs`、`SharedSceneCombatControls.cs`。
新增集中测试入口：`CombatEffectDepartedCasterTests.cs`，并登记 `Program.cs`。

本次实际故障最小验证通过：旧来源退出、同 ActorId 新代次入场、健康来源效果独立到期并执行 End、旧来源效果剩余期限继续、最终实例/属性/显示清除、旧伤害和 End 不误绑定新代次。
运行器仅链接上述单个用例和现有生产构建，位于 `work/tmp/departed-caster-repro/`；没有编译完整测试项目，也没有运行模块或全量回归。

生产必要增量编译最终 0 警告 / 0 错误；两生产文件 `server:reuse:check` 通过，限定文件 whitespace 检查通过。首次编译遇到并行在途代码 `CandidatePeriodicHealthMath` 局部变量冲突，该区域随后已有修复；本次没有改动其业务。

尚待集中测试：持久化忙后的预约参与者离场、多个真实玩家观察者 TCP 撤销、转地图/断线/菜单换角色组合、当前资料暗牙突及其他周期效果实机图标。未部署、未重启、未修改资料库。
