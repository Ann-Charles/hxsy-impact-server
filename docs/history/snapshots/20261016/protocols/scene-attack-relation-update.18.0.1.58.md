# 场景生物攻击目标关系更新 S38043

日期：2026-10-09。当前消息线格式、实体查找、关系字段写入及普通目标消费者已确认。
V15 具名消息的生产链独立确认其 byte 来自观察者的敌我判断；它不是完整 AI 状态同步。
本轮仅研究和记录，没有新增生产代码、修改字段字典或跨版本 RMI 语义表。

## 样本与验证

| 样本 | 模块 / 基址 | SHA-256 | MCP |
| --- | --- | --- | --- |
| Impact 18.0.1.58 | game.bin / `0x140000000` | `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` | 13336 |
| V15 参考服务端 | ZoneServer / `0x400000` | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` | 13338 |

V15 参考包 SHA-256 为 `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
开始前分别执行 `uv run --frozen task ida:check` 和带 `--port 13338` 的检查，并通过
对应 `task ida:read` 核对实际模块、输入哈希与基址。下文地址均为其各自样本 VA，不能跨版本复用。

## 当前 Impact：精确线格式

消息 ID 为 **S38043**，当前 Zone 注册 ordinal 575，工厂 `0x1410E2670`。
注册 ordinal 仅用于定位工厂；以下语义依据当前消费者，未按旧顺序命名。

| 顺序 | 编码 | 含义 / 验证边界 |
| --- | --- | --- |
| 消息头 | `u16`，38043 | 当前网络注册与消息工厂 |
| body 1 | `u32` | 运行时实体 ID；不是 biology 模板 ID或布置 ID |
| body 2 | `u8` | 原样写入目标关系 byte；普通目标判断精确比较它是否为 1 |

含消息 ID 总计 **7字节**，body 为5字节；整数采用已有当前协议的小端编码。
本消息没有路线、位置、目标实体、FSM 状态编号、计时器或技能参数。
当前消费者未将任意非零值归一化为 true，因此后续实现应明确输出0或1，并保留未知值边界。

当前调用链：

```text
factory 1410E2670
  input vtable 141576CA0 的 +16槽 = 14037FE64
    → reader 14037FE70
      → 141022C30：4字节，消息对象+32
      → 141022B90：1字节，消息对象+36
dispatch 14116FA40
  → 第二 bridge 虚槽+256 = 140423BC0
    → 按消息对象+32查场景缓存的运行时实体
    → (actor虚类型 & 0x13) == 0x13 时：
        14045FB30(actor, 消息对象+36)
          → actor byte+949 = 收到的byte
          → 关系表现刷新；当前选中该实体时刷新目标表现
```

类型门控是 **掩码包含 `0x13`**，不是严格 `type == 19`。
已知普通生物19和带所有者生物275都满足该掩码；不能因此声称后者的全部目标判断也只读取此byte。
`14045DF10` 的普通无所有者分支返回 `actor+949 == 1`，相邻友方关系消费者返回相反结果；
带所有者分支可能委托所有者。详见[场景生物类型与攻击目标关系](../../../implementation/scene/scene-target-relations.md)。

出生包 S36124 的 `+116 bit0` 也经同一个 `14045FB30` 写入 actor+949。
因此 S38043 是已存在实体的关系更新路径；它不会创建实体，也不负责启动移动或执行服务端战斗 AI。

## V15：生产者说明 byte 的实际来源

V15 具名 `CNC_CZ_ClientMobChangeAI`，旧 PC 模板159 / 旧消息 ID373。
`Serialize@0x45E400` 写实体 `this+8` 的4字节和 `this+12` 的1字节；
`Deserialize@0x45E440` 独立读相同宽度。旧 ID和地址不用于当前协议编码。

`CBiology::BroadCastChangeAI@0x93F0E0` 从生物 `+56` 取运行时实体 ID，并把消息byte初始化为0。
**这个0不是最终向所有玩家发送的固定值。** 它调用
`CZoneServer::BroadCastCommand@0x609D60`，使用 `SMobChangeAICondition` 的虚表
address point `0x1121730`。广播器对每个符合条件的观察者，在编码输出前调用 `UpdateCommand`：

```text
CanBroadCast@93BFE0(life, observer):
    return observer.virtual+64(life) // 广播可见性资格

UpdateCommand@93D020(life, observer, command):
    if command.GetNCID() != ClientMobChangeAI.NCID: return
    cmd = dynamic_cast<ClientMobChangeAI>(command)
    if cmd != null and observer != null
       and (observer.IsA() & 3) == 3:
        cmd.byte = observer.IsMyEnemy(life)
    // 然后该观察者的输出流编码此cmd
```

完整汇编 `93D0AA call [vt+0x110] → 93D0B0 mov [cmd+0xC],al`
闭合了1字节来源；实际 `CCharacter` 虚表 `0x112FC60+16` 的 `+0x110` 为
`CCharacter::IsMyEnemy@0x9DAF90`。不能仅凭名字中的“ChangeAI”把它解释为巡逻/追击/攻击枚举。
同一个生物对不同观察者可以产生不同的关系byte。
已归档的 V15 `CCharacter::IsMyEnemy` 入口会拒绝目标 AI `+0x139` 非零；
这个偏移就是本轮调用点写的 `+313`，解释了清一次移动无敌标志后为何重发关系通知。
完整旧目标资格边界见[V15目标与敌我关系](../../../research/v15/v15-target-relation-reconstruction.md)。

| V15 通知触发点 | 已读行为与边界 |
| --- | --- |
| `CMonsterGroupBoss::SetOnceMoveInvincible@A44CC0` | 修改生物 `+258 bit7`及 AI `+313` 后通知；成员也逐一处理 |
| `CAIFSMRoam::SetNewGoalPatrol@A844D0` | `A849C0` 清 AI `+313` 的一次移动无敌标志，`A849C7` 通知，随后继续资格分支；不是发送新的 FSM 编号 |
| `CEC_MobChangeAI::Execute@B180C0` | 保存/替换阵营及 AI模板，可能安排 AI重置，随后发关系通知；消息本身没有携带这些模板或状态 |
| `CEventDuelCountdown::NotifyPetIsEnemy@6495A0` | 对可见的普通宠物，直接把玩家 `IsMyEnemy(pet)` 返回byte写入此消息并单发 |
| `CDuelFactory::ChangeIsEnemy@45BF70` | 已读部分宠物路径发送此消息byte0；特殊角色表现路径另走 SeeChar及额外命令 |

## 后续接入边界

**跨版本业务对应可标记 confirmed**：当前的运行时ID查找→关系byte写入→普通攻击目标判断消费链，
与旧消息的运行时ID+byte编码及逐观察者 `IsMyEnemy` 生产链均已独立闭合。
结论依据相同的关系通知职责和字段消费，不再依赖注册顺序或结构宽度相似。
确认范围是这对消息的“观察者相关生物攻击目标关系更新”业务职责，
不是两版完整 `IsMyEnemy` 算法或特殊对象规则一致。
它可以成为无敌状态解除、阵营变化或观察者关系变化后刷新客户端关系的表现边界。
后续 FSM 接入仍应在服务端保存巡逻、追击、攻击等权威状态，使用各自已确认的移动和战斗消息；
不能用 S38043代替这些状态，也不能因为 byte=1就启用静态物件 AI。

当前完整关系函数、特殊地图/PVP/召唤物规则及实机动态更新仍待验证。
本报告不把 V15 `IsMyEnemy` 内部算法自动当作当前 Impact 算法证据。

## 原始证据

当前独立小批位于 `work/exports/18.0.1.58_21b311448cd9/mob-ai-message-20261009/`：

- `identity.json`：当前端点模块、完整哈希、基址。
- `factory.json`、`vtables.json`、`reader-thunk.json`、`reader.json`、`dispatcher.json`：工厂到分派与body。
- `message-id-body.json`：当前消息头写入引用 `word_141F5EBD4`；具体ID还由全量当前注册导出交叉核对。

RMI代理独立当前消费链位于
`work/exports/v15-server_ff7e039fe330/rmi-comparison-20261009/client/`；目录名来自对照批次，
`client/` 文件是当前 Impact 端点证据：`ai-notice-reader-body.json`、`ai-notice-dispatch.json`、
`ai-notice-bridge-slot.json`、`ai-notice-bridge.json`。已有当前setter原文为
`work/exports/18.0.1.58_21b311448cd9/hostility-biology-relation949-update.json`。

V15 独立小批位于 `work/exports/v15-server_ff7e039fe330/mob-ai-message-20261009/`：

- `identity.json`、`symbol-discovery.json`、`serialize.json`、`deserialize.json`。
- `broadcast-change-ai.json`、`broadcast-command.json`、`broadcast-condition-vtable.json`、
  `condition-can-broadcast.json`、`condition-update-command.json`、`condition-update-command-asm.json`。
- `once-move-invincible.json`、`roam-patrol-broadcast-asm.json`、`effect-change-ai.json`、
  `duel-pet-enemy.json`、`duel-change-enemy.json`、`broadcast-caller-xrefs.json`。

失败的 `producer-xrefs.json` 查询遇到Python局部作用域错误，改为
`producer-xrefs-fixed.json`；`effect-change-ai-plus-rollback.json` 反编译失败，
`roam-patrol-broadcast-context.json` 未获得有效上下文。这些原样保留，不用于业务结论。
本轮未重跑测试；产物仅为证据和协议记录。
