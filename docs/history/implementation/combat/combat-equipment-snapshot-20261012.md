# 战斗装备内存快照与资源事务优化

用户授权施法改读登录装备快照、装备变化后更新。此批是本地C#战斗入口优化，不增加Impact或V15协议/算法结论。
起因：角色3在2026-10-11 23:15的59811请求耗时6575.505ms，其中会话门等待1223.171ms；
实际PG预热后SELECT 1约30ms，运行InventoryStore.Get约205ms，库存仅3件。
证据见[圣剑实机卡顿复核](holy-sword-skill-20261011.md)。

## 已实现

- 登录原有完整装备重算回执直接建立会话缓存；缓存保留完整装备贡献、武器动作、攻击组合、
  攻防资格、来源缺口和当前临时百分比。无主武器时缓存明确的空手能力。
- `ReadCombatEquipment`复用缓存。库存仅背包部分变化不重建装备；当前HP不参与缓存失效。
  装备/耐久/强化、成长与属性Profile、Fury百分比等输入变化才更新投影。
- 普攻和主动技能启动删除`RefreshWeaponAttributesAsync`、额外`Inventory.Get`及只读资源校验事务。
  第一次技能命中删除额外`progress.GetOrCreate`和`Inventory.Get`；共同消费会话已提交装备状态。
- 攻防公共资格回调`CombatEquipmentIsCurrent`改为内存对账，怪物攻击也不为装备资格读库。
  穿戴/强化/任务强制穿戴的提交过程标记变更中，完成更新前拒绝旧装备资格。
- Fury档位投影改为`ProjectSnapshot`内存入口，不再调用持久化`Project`读取业务库。
  完整属性公式、Buff来源/版本及战斗条件通道继续使用现有属性工厂和统一伤害消费者。
- 可变HP每次通过场景`ProjectPlayerCurrentHp`出口投影，装备缓存不承担HP权威，
  无消耗回执不能恢复旧HP，也不能覆盖先到的真实耐久回执。
- 没有施法物品消耗时只返回内存资格回执；有消耗时仍走既有`CommitSkill`与公共扣物事务。
  未抽中耐久扣减时不访问业务库；实际扣减只抽一次，直接进入一次写事务，保留所属角色、
  完整装备/永久属性/实例/来源校验。扣减、破损属性重建及提交仍原子，失败不发布快照。

实现：`Hosting/ZoneSession.CombatEquipment.cs`、普攻/技能/职业资源接线、
`Persistence/PlayerWeaponResourceStore.Snapshot.cs`。新增回执元数据
`ActiveAttributePercentages`只说明缓存输入，不增加静态资料来源或持久化表。
在线状态由会话与场景租约负责；绕过在线业务入口直接改数据库不构成快照更新通知。
GM在线发放、升级/加点、穿戴、强化及任务入口继续消费各自提交回执；重登重新建快照。

## 验证与范围

定向入口`uv run --frozen task server:combat-snapshot:check`，仅八个指定组。
新增验证覆盖：连续100次缓存读取不重算、背包移动不失效、原生穿脱装备失效；
不存在的业务库下100次无消耗施法/未扣耐久命中成功且没有生成库文件；实时1HP不被装备值覆盖；
空手/错误武器资格拒绝、实际扣物、单次耐久抽取和提交、旧耐久来源拒绝不改库存。
实际PG资源事务使用当次独立GUID测试schema，不能向运行schema写测试数据。
直接回归圣剑普通主动技能、源核炮多段、普攻、两职业升级/Fury、强化完整属性和资源链。

强化旧夹具将“临时Fury也不再有实时属性差异”改为验证永久属性重算幂等，
与已落地的临时来源不保存策略一致；真实贡献值、回滚和耐久断言保留。
限定七个生产文件复用检查通过；未确认新的资源字段，不扩为数据库字段历史审计。
不运行全量检查/测试。日志在`work/logs/20261012/combat-equipment-cache-*.log`。

编译0警告/0错误，七个SQLite/原生TCP直接依赖组及独立PG资源组全部通过。
PG扣物、单次真实耐久、旧来源拒绝后库存不变通过；成功schema已由当次夹具清理。
限定文件`git diff --check`、Task解析及七个生产文件复用检查通过。

2026-10-12 00:28经既有`server:stop/start`刷新并启动独立运行副本，旧PID7272替换为30368，
账号/登录/World/Zone四端口6545..6548均由新进程监听，stderr空，账号`/health`返回ready。
运行DLL为`work/runtime/server/9273e3b74b664e3ebebc54d412723737/Impact.Server.dll`，
SHA-256 `CB6355127D42A1744C0503166C3C0FC6C53F2649CA54B7E3E36C26003339A19B`。
仍使用已迁移的PG运行目标，没有切回旧SQLite；GM未重启。
七个生产文件与验证前SHA-256清单复核一致，见`combat-equipment-cache-source-manifest.json`；
运行身份及健康结果见`combat-equipment-cache-runtime-health.json`。此次更新也包含当时工作区已验证的
高频写入与会话初始化改动，未覆盖其他作者改动；本批只验收上述战斗装备链。

本批没有宣称整个施法零数据库访问：任务/奖励、地面掉落首次租约加载与真实生成/拾取/维护、真实资源变化及持久Buff
仍有独立I/O；地面可见性日常扫描已由[共享投影](../tools/postgres-login-ground-optimization-20261011.md)改为内存读取，不能继续计为每请求SQL。没有做多人容量验收，实机整体延迟须在更新后的运行服再次采样。
