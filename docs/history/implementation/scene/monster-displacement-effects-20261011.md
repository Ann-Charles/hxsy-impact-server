# 通用怪物跃击、击退与浮空接入

2026-10-11。按 C_Enchant 宏类别接入现有 Catalog、效果提案、场景位置权威及 TCP 出口，没有怪物 ID 成功例外。源码与定向验证通过；同日已补当前碰撞资料和通用截停，见[地图碰撞接入](scene-collision-adaptation-20261011.md)，实机动作仍待验证。

## 当前资料与样本

静态权威为 work/runtime/sqlite/impact_client_18_0_1_58.db。先核对 source_tables、source_layouts、field_dictionary、source_payloads 及 BLOB 哈希。C_Enchant V.3/63 SHA-256：`a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4`。原10..37已按四个宏槽与六个原参数具名存储，本轮没有新增确认语义列、迁移或并行资料副本。后续同类怪物直接查询原始 client_id，无需逐只入库 AI 白名单。

| 宏 | 不同效果数 | 通用消费者与独立样例 |
| --- | ---: | --- |
| 1802 | 417 | commands_move / DistanceGoto；58076、37042 |
| 1804 | 448 | commands_once / DistanceGoto(action105)；58078、10153 |
| 2000 | 244 | commands_once / LifeFloat；58078、37041 |

并集978条是含宏的效果定义数，不能当作完整技能或怪物覆盖率。其他未知宏仍阻断未适配根并返回原始效果、槽及原因；既有技能种类/目标模式限制仍存在。58076槽1参数为1802/[0,3,30,空,空,空]；58078槽1为2000/1600，槽2为1804/20，槽3为2055/[1,1,1,空,空,空]。

此前两端拒绝连接时停止依赖 IDA 的操作。用户恢复后重新执行两个 ida:check，并经各自 MCP 核对输入身份：

- Impact13336：game.bin，base0x140000000，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- V15 ZoneServer13338：base0x400000，SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。

## V15业务参考（不是当前Impact协议证据）

DecodeEffectCommand@0x8B46C0：1802分支0x8C1C30输出DistanceGoto(p1,p2+100,p3,swap=1,collision=0,offset=p4)，103转108，写流索引5；1804分支0x8C1B5C输出DistanceGoto(p1,105,p3,swap=0,collision=1,offset=0)，写索引1；2000分支0x8B7358输出 **LifeFloat(p1,flag1)**，写索引1，与 CEC_Action 坐下/站起无关。

LoadAllEffectData@0x8D19D0：索引1在0x8D25AD进入commands_once；索引5在0x8D297A..0x8D29D9进入commands_move。SEffectData.ExecuteMoveCmds@0xB466D0先检查再执行，CSpellToLife.CastTest@0xAB8980在0xAB8A40调用，其他形状也复用。1802属于施法检查阶段，不能放进命中Once，也不依赖命中/附加根概率。

CEC_DistanceGoto.Init@0xAEF850 / Execute@0xAF0B70：参与者交换、方向距离、零距离接近、105背离、109距离修正，以及阻挡/水域和控制检查。零距离移动施法者，远距离保留1.6间隔，近距离取半距离并读取offset。CEC_LifeFloat.Init@0xB2E460 / Execute@0xB2D7E0：毫秒转秒、非正默认1秒，flag1受术者；trace=-1与flag1不合法，返回诊断。ILifeEntity.AddFloatDuration@0xA37980增加剩余时间，非self总时长>=2秒的移除截止取3/4；NotifyFloatMovement@0xA35890只作业务字段参考。

原件：work/exports/v15-server_ff7e039fe330/monster-displacement-20261011/ 下 decode-specific-v2、load-phase-five-v1、move-phase-calls-v2、lifefloat-v1、float-notify-v1。距离执行沿用同样本 monster-skill-ai-20261011/distance-execute-v8.json。

## 当前协议与实现

[强制位移与浮空协议](../../snapshots/20261016/protocols/monster-world-effects.18.0.1.58.md)确认当前 S44113 强制模式与 S47983，没有套用V15消息号。原件：work/exports/impact58_21b311448cd9/monster-displacement-20261011/。

```text
ClientCombatEffectProgramCatalog → Movement / Once
怪物施法检查 → PrepareMovement → TryExecuteSpellMovement
命中效果键 → PrepareBatch → TryCommitCombatEffects
  全部属性/位移预检 → HP持久化 → 效果图提交 → 属性快照发布
  → CommitWorldEffects → 同步AI/patrol位置与控制 → 场景事件
ZoneSceneRuntime.RefreshAsync → HP/技能结果 → WorldEffectPackets
```

地图放置、按需加载及GM临时召唤都查询怪物自身能力，并保存独立实例状态。更新AI/patrol内部位置防止快照回滚；外来强制位移/浮空取消受术者攻击和施法，自身跃击保留当前施法。浮空到期/死亡发送终止状态；控制阻止普通移动覆盖。精确校验租约/incarnation，旧事件不能影响同ID新对象。TCP游标防重播，同帧强制位移不先发送终点Stop，避免先瞬移导致动作不可见。

必要跨模块修复：真实 HP 回执携带 CommittedProfile 时，不在 Buff 属性批内重编译同一角色核心；HP在内层提交，核心刷新等属性批退出后执行，再发布保留Buff的快照。SQLite5/6保留同一未提交提案用于重试，其余回调异常耗尽提案，不能重放已提交事务。未新建独立HP连接或持久化入口。

最新碰撞范围见[地图碰撞接入](scene-collision-adaptation-20261011.md)：当前SMP/FSMP和动态阻挡保守掩码已入库并供通用强制位移截停。免疫/抵抗、完整朝向、官方水域细分与完整寻路仍待恢复。浮空跨重连/首次进入视野的完整视觉恢复也未验收，本轮验证同一可见会话的发送。不能宣布全部怪物技能已还原。

## 验证

编译0警告0错误；七组直接链路通过：怪物施法、自动战斗TCP、效果生命周期、2055控制、Buff属性批、自动普攻、玩家目标技能。新增覆盖其他真实同类效果、施法前跃击、根效果键击退/浮空、SQLite重试唯一位移且不重掷、HP/原生消息顺序、观察者隔离、刷新不重播、自然终止、重合/坐标边界、非法动作/速度拒绝及旧租约隔离。既有地图3/4召唤自身技能验证通过，不替代实机验收。

日志：work/tmp/monster-displacement-20261011/final-targeted.log。未运行全量check、全量测试或历史审计。选定文件复用检查和本地运行更新记在本文后续段落。

## 本地运行更新

16个选定服务端文件通过 `server:reuse:check -- --files`，没有新增已确认语义列，未运行数据库历史审计。
10:58核对实际运行PID17128后，通过受保护Task停止并刷新公共构建。首次启动碰到另一项在途
ItemCastPackets使用不存在U8方法；重新读取时该区域已经改为公共Byte入口，本轮未覆盖该改动。
随后编译0警告0错误，10:59启动独立副本PID7232，SHA-256
`C22C6C8BEDB942BE26458F08BEEB482E284F5987542BC0298F12B692B7C35F99`。
6545..6548四端口全部属于7232，实际DLL哈希与记录相同，stderr为空。
日志 `work/logs/20261011/local-server-105900-357.out.log` 确认41071/1484有两招且gaps为空。
运行核查 `work/tmp/monster-displacement-20261011/runtime-verification.json`。
需重新登录游戏后验证实际跃击、红圈爆发和浮空/击退；运行更新不等于实机验收。
