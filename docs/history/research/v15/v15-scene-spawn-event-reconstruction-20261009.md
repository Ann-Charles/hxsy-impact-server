# V15 场景生成事件与 Zone 消费边界（B10）

> 2026-10-09 文档校正：本批未开放Mission或未读外部生成消费者是历史研究边界；后续13339样本已读[Mission场景事件](v15-mission-scene-events-b21-20261009.md)、[数量/补刷](v15-mission-spawn-population-b21-20261009.md)，并有[B21本地固定点接入](../../implementation/scene/scene-generator-business-adaptation-b21-20261009.md)。不重复以Zone空Execute判定无外部业务；Mission旧算法仍非当前Impact协议证据，完整事件投递尚未接入。

日期：2026-10-09。仅作参考业务研究；本批没有修改生产源码、规范资料库、运行服务或已归档的 B09 原始产物。

**结论：ZoneServer 的生成定义、出生、清理和生成器回包链可以继续作为 C# 业务参考；当前还不能实现 S002 的普通事件启停。** 已确认的 `Event_If_Monster 49 3 0` → `Event_RebornMonster 52 5 7` 是当前资料原文，但 `3/0/5/7`、后续 `6/8` 的实际消费者和 col14 的启停写回未读。不能按数字或宏名称补造枚举，也不能将删除现有实体当作停用生成器。

本批补证跨服务连接使用实际 `MissionServerIP/Port`，下一模块应优先检查参考包中的 `MissionServer`。`CNC_ZM_MonsterServer*` 名称不是存在独立 MonsterServer 进程的证据。

## 样本与证据

| 项目 | 身份 |
| --- | --- |
| V15 模块 / MCP / base | `ZoneServer`，`http://127.0.0.1:13338/mcp`，`0x400000` |
| V15 模块 SHA-256 | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` |
| 参考包 SHA-256 | `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d` |
| 当前 Impact | `game.bin`，18.0.1.58，base `0x140000000` |
| 当前模块 SHA-256 | `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| 当前资源索引 SHA-256 | `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |
| 规范资料库 | `work/runtime/sqlite/impact_client_18_0_1_58.db`，只读查询 |

开始前执行 `uv run --frozen task ida:check -- --port 13338`，握手成功；`identity-event-consumer-symbols.json` 核对实际模块、base 和完整输入哈希。查询均经 `task ida:read -- <job.json> --port 13338`，未访问其他 IDA 会话、未移动或关闭 IDB。本批当前资料来自规范 SQLite；当前布局地址引用既有同版本研究，不声称本批重新访问 13336。

原始证据分别放在：

- `work/exports/v15-server_ff7e039fe330/spawn-event-runtime-20261009/`
- `work/exports/18.0.1.58_21b311448cd9/spawn-event-runtime-20261009/`

新批次 `response-integrity.json` 记录响应哈希、错误与裁剪标记。宽泛符号探索的输出裁剪及失败反编译均保留，不能据其未命中断言整个模块没有消费者。本文实际结论使用下表完整结果及补读汇编。

| 已读入口 | VA / RVA | 主要原始响应 |
| --- | --- | --- |
| `CZoneServer::InitMonster` | `0x608030` / `0x208030` | `zone-init-monster-consumer.json` |
| `CNC_ZMis_ZoneServerRemoveRebornMonster::Execute` | `0x86D030` / `0x46D030` | `zone-remove-reborn-consumer.json` |
| `CNC_ZM_ZoneServerSetRebornMonsterResult::Execute` | `0x825D40` / `0x425D40` | `zone-set-reborn-result-consumer.json` |
| `CZoneServer::ClearMonsterByHandle` | `0x60D850` / `0x20D850` | `zone-clear-monster-by-handle.json` |
| `Mission_TC_ClearMonsterByHandle` | `0x8E2FB0` / `0x4E2FB0` | `mission-clear-monster-by-handle.json` |
| `main` 的 Mission 连接构造窗口 | `0x4073DF–0x407419` / `0x73DF–0x7419` | `main-mission-destination-asm.json` |
| `CNC_ZM_MonsterServerRemoveRebornMonster::Serialize` | `0x7D5C60` / `0x3D5C60` | `remove-reborn-outbound-serialize.json` |
| 外部命令在 Zone 中的 Set / Remove 空入口 | `0x7D5820 / 0x7D5880` | `external-set-execute-stub-asm.json`、`external-remove-execute-stub-asm.json` |

## 当前 S002 原始定义与事件

先查 `source_tables`、`field_dictionary` 和对应场景行。`S002.ini` 的 source_id 为 193，虚拟路径 `data/scene/S002.ini`，resource hash `24679f16d884470a`，1580 行，完整源表 SHA-256 为 `7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40`。`[globe_data]` 源行 1 声明 `S002.fsm,896,896,V8,S002.smp,`。

`scene_event` 的字段字典把第 1 列登记为源 key，第 2–8 列仍为 `unverified`；biology col14 也保留原始字段身份，不能把 V15 的业务解释写成已确认的当前字段字典。以下全部按原始 `client_id/client_key` 查询，SQLite 自增 id 不用于关联。

| placement / 源行 | Biology / 巡逻 | col4 / col5 | col10 | col13 / col14 |
| --- | --- | --- | --- | --- |
| 49 / 729 | 40338 / 20 | 1 / 5 | 601 | 0 / 1 |
| 52 / 732 | 20269 / 25 | 1 / 3600 | 701 | 5 / 0 |

| 当前 event client_id / 源行 | 第 4 列原文 |
| --- | --- |
| 601 / 1315 | `#:Event_If_Monster 49 3 0:#:Event_RebornMonster 52 5 7:` |
| 602 / 1316 | `#:Event_If_Monster 46 3 0:#:Event_RebornMonster 53 5 7:` |
| 701 / 1322 | `#:Event_If_Monster 52 3 0:#:Event_RebornMonster 52 6 8:` |
| 702 / 1323 | `#:Event_If_Monster 53 3 0:#:Event_RebornMonster 53 6 8:` |

当前 placement 的 601/701 与 event 原始 ID 相同，脚本文本也引用 49/52，说明资料中存在可查的关联候选；触发时机、比较模式、动作模式和返回值仍需消费者证明。这些原值归档在 `current-scene-event-source-evidence.json`，不是运行时并行资料来源。

当前场景读取器 `0x1411FE550` 的 col14 → ushort `+56`（赋值 `0x1411FE814`）及 col13 → DWORD `+52` 已由[出生资格研究](../../implementation/scene/scene-spawn-eligibility-policy-20261009.md)确认。现行 col14=1 基础出生、0 暂缓是本地保守候选；本批没有将其升级为完整启停语义。

## 定义读取与 col14 的边界

`CZoneServer::InitMonster@0x608030` 只按顺序加载尺寸、模板、掉落、生成定义和其他资料；`0x6080E4` 调用 `CBiologyDBO::GetAllRebornMonsterInfo@0x880FA0`，目标索引为 `ZoneServer+0xE0`。没有在该初始化函数中按 col14 创建、启动或关闭生成器。

既有[生成定义研究](v15-spawn-definition-reconstruction.md)确认 V8 col14 经 `Atoi != 0` 写入 `CRebornMonsterInfo+0x48` 的 byte（`0x881460`）。本批检查 incoming Reborn `0x8233C0` 中 `+0x48` 汇编命中：命中的是栈或出生命令的 `this+0x48`，不能据相同偏移把它们当成 `RebornInfo+0x48`。后者的真正读取和启停写回仍未定位。

col13 → `RebornInfo+0x44` 的正值寿命和到期死亡属于已出生实体；与生成器是否启用、最大存活数和下一次排期分开。不能从寿命 5 秒推导 52 永久停用或每 3600 秒无条件重生。

## RemoveReborn：筛选定义并转发

`CNC_ZMis_ZoneServerRemoveRebornMonster::Execute@0x86D030` 的实际流程：

```text
handles = []
for info in ZoneServer.RebornInfo:
    if info != null and info.templateId == command.field24:
        if info.handle > 0 and (command.field28 == 0 or info.handle == command.field28):
            handles.add(info.handle)
for node in AllNodes:
    if node.origin != null and node.origin.mapId == command.field22:
        for handle in handles:
            outbound = MonsterServerRemoveRebornMonster(
                ServerStatusID, node.runtimeId, handle, command.field2C)
            MissionServerConnection.ComposeOutput(outbound)
```

模板与 handle 筛选在 `0x86D098–0x86D0C2/0x86D260`；node 来源地图筛选在 `0x86D178`；运行 node id 读取 `node+0x16C`（`0x86D195`），创建命令 `0x86D1AA`，发送 `0x86D230`。

命令实际 vptr `0x10C22D8` 的 RTTI 为 `CNC_ZM_MonsterServerRemoveRebornMonster`，不是仅靠调用名推断。其 serializer 依次写 `+0x22` ushort、`+0x24` ushort、`+0x28` uint32、`+0x2C` uint32；此为旧端内部契约，不能复制为 Impact RMI。`field2C` 被原样转发，含义没有恢复。

本入口未直接调用 `UnRegMonster`、没有修改 col14 bool、也没有本地暂停 timer。它是向外部请求的入口，不能被记为已经读清的生成器停用实现。

`main@0x4073DF–0x407419` 将 `MissionServerPort`、`MissionServerIP`、`MissionClient` 传给 `CMSTCPConnection`，随后赋值 `CGlobalInfo::MissionServerConnection` 并 `Open`。参考包原有 `zip-entries.json` 列出 `hxsy/MissionServer/MissionServer` 和 `hxsy/ZoneServer/ZoneServer`，没有独立 MonsterServer 条目。因此实际下一步应读 MissionServer 对这些内部命令的路由与非空消费者；不按命令类名臆造外部模块。

## SetRebornResult：本地回包动作已读

`0x825D40` 先验证 command `+0x22` 等于本机 `ServerStatusID`，再按 `+0x24` 查运行 node；缺 node 返回。`+0x28` 的 character id 为 -1 时不取角色。`+0x4C` 是此回包分支值，已确认的本地操作为：

| 值 | 本地动作 | 地址 |
| --- | --- | --- |
| 0 | 要求生成点 handle 不存在；分配 `0xA0` 的 RebornInfo，填入模板、数量、刷新参数、位置、范围与巡逻索引并注册 | `0x825EB7–0x825FBF`、`0x826445–0x8264AD` |
| 1 | 要求 handle 存在；更新上述定义与巡逻指针 | `0x8260D0–0x82622F` |
| 2 | 遍历该 node 的实体，按 `biology+0x758` 等于 handle 调用 `KilledBy(null,false,0)`；随后从全局 RebornInfo 索引删除定义并释放 | `0x825E1C–0x825E9A`、`0x826053–0x826093` |
| 其他 | 返回，不执行上述操作 | `0x825DFA` 后的分派 |

这是 **SetRebornResult 的 0/1/2**，不是当前 `Event_RebornMonster` 参数 5/6/7/8 的映射。add/modify 没有读到 `RebornInfo+0x48` 的初始化/启停赋值，不能推广为完整普通生成器生命周期。也未证实 `RemoveReborn@0x86D030` 必然返回此结果；外部路由仍需闭合。

此处虚调用 `+0x170` 已重新按真实 vptr 补证：CBiology 的 vtable 符号起点为 `0x11212A0`，RTTI 槽为 `0x11212A8`，runtime vptr 为 `0x11212B0`，`vptr+0x170` 槽 `0x1121420` 指向 `KilledBy@0x940280`。既有 B03 对死亡动作的语义成立，但把 vtable 起点写作 vptr 的文字不精确；本批使用这个修正后的地址关系。

## 清理现有实体与其他探索

`Mission_TC_ClearMonsterByHandle@0x8E2FB0` 从参数列表取 int handle 与 ushort node id，调用 `CZoneServer::ClearMonsterByHandle@0x60D850`。后者复制该 node 的实体集合，只选择 handle 相同且 `biology+0x102 & 1 == 0` 的实体；依次执行 `LifeEntityRemoveDo(entity,7,true)`、`ClearSlaves`、`KilledBy(null,false,0)`。这是现有实体清理链，没有停用或删除生成定义的操作，`7` 的枚举含义也未恢复。

`CEC_RemoveMonster@0xB25640` 是效果命令：广播一项表现命令后，经同一虚调用进入 `KilledBy`；其反编译有局部变量分配警告，本批不将它映射为 `Event_RemoveMonster` 场景宏。`InitNPC@0x613CC0` 用的是独立 `CNPCDB` 目录及出现/消失时间，在 BornNPC 和 DelayBornNPC 间选择；不能用这条 NPC 链解释生成点 `RebornInfo+0x48`。

辅助读到 `CNC_ZMis_ZoneServerTransitionCommands@0x873EF0` 把已经收到的文本命令交给角色 `IZoneServerTextCommand::Execute`（`0x873F80`）。它不证明本批事件宏如何解析，亦不证明 `Event_If_Monster` 的比较模式。exact 字符串查询未命中及宽泛符号探索不足以证明这些宏全部不存在于 Zone。

## 可接入范围与下一消费者

当前可供实现参考的是生成定义与 actor 身份分离、外部确认后的 add/modify/remove 顺序、按 handle 找实体并通过统一死亡链清理，以及已经确认的限时实体寿命。普通事件启停仍应保持隔离，不应把 49/52 或 NPC 模板写成特殊放行项。

下一项需要在独立 MCP 样本中核对模块和完整 SHA-256 后读：

1. **MissionServer 的实际命令路由**，从 `CNC_ZM_MonsterServerRemoveRebornMonster/SetRebornMonster/ModifyRebornMonster` 的非空 Execute 或注册消费者继续；Zone 中 Set `0x7D5820` 与 Remove `0x7D5880` 汇编仅有 `rep retn`。
2. **场景宏注册与参数解释**：`Event_If_Monster`、`Event_RebornMonster`、`Event_RemoveMonster` 如何查询 placement、检查状态并改变生成器，以及 3/0/5/6/7/8 的具体含义。若路由仍转发到另一模块，继续按实际调用证据记录下一目标。
3. **生成器定义读取与排期消费者**：col14 bool 首次读取、启停写回、MaxAmount 活体数量、死亡/失败报告、等待起算与重试、remove 与本地回包的对应关系。

这三个缺口闭合后，才能按当前 SQLite 原始 ID 和布局适配普通事件业务；本批没有新的 Impact 协议映射或实机行为验证，也无需构建生产代码。
