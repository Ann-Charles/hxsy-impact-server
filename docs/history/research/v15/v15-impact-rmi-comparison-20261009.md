# V15 ZoneServer 与 Impact RMI 注册对照

> 2026-10-09 文档校正：各v5/v6/v8/v11对照表是其导出版本，旧拒绝、注解数和未接清单不随现行JSON回填。PC12/863严格对应不等于业务成功率；本轮校正快照115注解（后续以版本绑定JSON为准），见[RMI目录](../../snapshots/20261016/protocols/rmi-catalog.md)，玩家成功子集见[B23](../../implementation/combat/four-request-chain-b23-20261009.md)与[B28](../../implementation/combat/combat-live-fixes-b28-20261009.md)。

日期：2026-10-09。已确认两份样本的全量注册数、唯一工厂和当前方向分类。
跨版本已有 **12 条业务对应确认、46 条业务候选**；其余项保留结构候选或未映射。
业务对应不表示旧 wire ID、C++ 对象偏移、字段布局或算法已适用于 Impact。
最新导出为`comparison-v11/`：补闭合S65429原Field38在ShopWnd特定native价格分支的signed16附加百分比；
107项有注解，跨版本12/46/768/37保持。v10新增普通攻击C31053业务锚点及S8825标签，原件继续保留。
本次真实10836→store151请求链路只计为原生请求观察，界面与价格显示验收仍pending；
完整consumer来源见[B20交互研究](../../implementation/quests/npc-interaction-boundary-b20-20261009.md)。

## 样本与口径

| 样本 | 模块 / 基址 | 完整 SHA-256 | MCP |
| --- | --- | --- | --- |
| V15 参考服务端 | `ZoneServer` / `0x400000` | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` | `http://127.0.0.1:13338/mcp` |
| Aura Kingdom Impact `18.0.1.58` | `game.bin` / `0x140000000` | `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` | `http://127.0.0.1:13336/mcp` |

本轮分别执行 `uv run --frozen task ida:check -- --port 13338` 与默认检查，
再用 `task ida:read` 的 `server_health`、只读 `py_eval` 核对模块、输入哈希和基址。
均通过指定端点，未替换、移动、覆盖或关闭打开的数据库。

RMI 在本报告指网络消息注册类型。身份为 **注册表 + 消息号**，包含发送和接收，
不是服务端已实现处理器数、业务功能数、抓包次数或 AI 状态数。
V15 ZoneServer 同时链接服务器间网络消息，因此直接比较 1212 和客户端 1140 会混入不同范围。
可直接比较的场景客户端协议口径是 **V15 PC 863 与 Impact Zone 992**，净增加129项。

## 全量计数：已确认

| V15 网络注册表 | 入口 VA / RVA | 注册项 | 唯一工厂 | 用途 |
| --- | --- | ---: | ---: | --- |
| PC | `0x6509D0` / `0x2509D0` | 863 | 863 | 客户端与 Zone 双向 |
| Mission | `0x504930` / `0x104930` | 287 | 287 | Mission / Monster / World / DBA 消息 |
| ZoneWorld | `0x7ABBA0` / `0x3ABBA0` | 47 | 47 | Zone 与 World |
| Ticket | `0x7AA6E0` / `0x3AA6E0` | 4 | 4 | Ticket 服务 |
| GMTool | `0xBBBC70` / `0x7BBC70` | 11 | 11 | GM 网络接口 |
| 合计 | | **1212** | **1212** | 本轮 ZoneServer 已链接的五张网络表 |

Mission 的287项分为 `ZMis=190`、`DBA=57`、`MW=23`、`ZM=17`。
另有两个 `CGIZ` 工厂，经 `InitCGICommandTable(0xBBEA60)` 注册到
`CCGICommandGenerator`；它们属于独立 CGI 命令接口，不计入上述网络 RMI 总数。
不能据此给尚未通过 MCP 分析的 V15 LoginServer / WorldServer 二进制计数。

PC 入口的完整函数区间有863个注册构造器调用，没有其他调用；每个构造器均对应
唯一 `CNetCommand<T>::NCID` 全局和唯一消息工厂。按 template `SNC_CZ_Z` / `SNC_CZ_C`
分别得到356个 Zone 请求、507个客户端通知；不能只按 `CNE` / `CNC` 名字前缀区分方向。
例如 `CNC_CZ_ZoneServerRequestAnimationTerrain` 是请求，而有一个 `CNE` 类注册在客户端方向。

`CNetCommandGenerator::Book` 的两个专用克隆 `0x650950`、`0x7ABB20` 把生成器追加到 vector，
返回新槽序号；PC 构造器中的内联追加同样写回该序号作为 NCID。
**V15 template index 是源码定义顺序，旧 wire ID 是实际注册序号，两者不同。**
例如 `TalkToNPC` 的 template index 为10，旧 PC wire ID 为73；当前 Impact ID 为27827。
本轮其余四张表的完整扫描分别得到287/47/4/11次不同 NCID 写入，并按相同类查到全部工厂。

| 当前 Impact 注册表 | 注册项 / 唯一工厂 | C2S | S2C |
| --- | ---: | ---: | ---: |
| Login | 9 / 9 | 4 | 5 |
| World | 139 / 139 | 61 | 78 |
| Zone | 992 / 992 | 414 | 578 |
| 合计 | **1140 / 1140** | **479** | **661** |

当前注册地址、ID 碰撞处理和完整工厂表沿用[客户端计数](../impact/client-rmi-count.md)，
本轮重新绑定实际 MCP 样本，并独立扫描1140个工厂和直接构造器引用。
S2C 具体事件虚表包含 `+8=0x140017B60`、`+24=0x1401F20D0`，`+16` 为实际分派函数；
排除 `+16=_purecall(0x1401F5BEC)` 的抽象基表后，每项最多一个具体事件虚表。
其余项保留两处非事件模板虚表证据。v6重新联结的全部105条方向注解与该分类一致。
不能把连续注册区间机械当方向：World 中有五个后段请求，Zone ordinal666 / C24501也是请求。

只按裸数字去重，Impact 有1129个 wire 数字、V15 有863个数字；这不是注册项总数。
V15不同表各自从0起算，当前跨表也有重复号，合并会丢失独立消息类型。

## 哪些业务能对上

以下七项基础消息 **业务对应已确认**：两边独立证据支持相同职责。
未把这一状态升级为跨版本字节兼容或本地业务全部实现。

| 业务 | V15 类 / 旧 PC ID / 代码 VA | 当前 Impact RMI / 工厂 VA | 依据 |
| --- | --- | --- | --- |
| 自身移动请求 | `ZoneServerMoveSelf` / 66 / `Execute 0x769510`、`Deserialize 0x769830` | C46982 / `0x1410C19E0` | 旧端进入玩家移动处理；当前发送与移动协议独立已确认 |
| 玩家普通攻击请求 | `ZoneServerMeleeAttack` / 70 / `Execute 0x764600` | C31053 / `0x1410C0D90` | 旧端实际玩家攻击入口；当前普通点击、命令和5字节writer独立闭合，Mode语义只部分确认 |
| NPC 实例交互 | `ZoneServerTalkToNPC` / 73 / `Execute 0x796E80`、`Deserialize 0x797060` | C27827 / `0x1410C9C10` | 旧端读u32交互对象并进入 `CPlayerFactory::TalkToNPC`；当前请求也是场景实例身份 |
| 普通物品使用 | `ZoneServerItemUse` / 80 / `Execute 0x758DE0` | C21783 / `0x1410BED50` | 旧端物品使用消费者见[物品审计](v15-implementation-audit-items.md)；当前使用协议已确认 |
| 生物进入视野 | `ClientSeeMob` / 527 / `Serialize 0x6C9990` | S36124 / `0x1410EB560` | 旧端序列化实例、模板、位置、状态等生物数据；当前缓存和新增 actor 消费链已确认 |
| 生物移动表现 | `ClientMovePrediction` / 533 / `Serialize 0x5A5C50` | S44113 / `0x1410E3360` | 旧端实例及预测移动字段；当前普通生物移动消费链已确认，具体算法另行适配 |
| 视野移除 | `ClientCantSee` / 803 / `Serialize 0x676F70` | S34024 / `0x1410D14B0` | 两边独立为u32实例通知；当前执行原生淡出/移除，不是战斗击杀 |

上述当前证据分别见[移动](../../snapshots/20261016/protocols/movement.md)、
[任务与NPC入口](../../implementation/quests/quest-system-clues-20261008.md)、[物品使用](../../snapshots/20261016/protocols/item-use.md)、
[场景实体](../../snapshots/20261016/protocols/scene-entities.md)。V15序列化和Execute原文在本轮MCP导出目录。
表中的类名省略公共 `CNC_CZ_` / `CNE_CZ_` 前缀，完整名称和全部地址保存在可查询表。
`ClientLeaveNode`（旧模板31）与 `ClientCantSee`（模板330）分别保留；没有凭名字把它们合并。

当前 NPC 对话/商店阶段又独立闭合 C58997、S19722、S65429 三项，随后 S38043 的
观察者相关生物攻击目标关系通知也闭合；B10 再独立闭合 S57191 的绝对速度属性更新，合计11项业务对应，
见[当前NPC协议](../../snapshots/20261016/protocols/npc-interaction.18.0.1.58.md)与
[V15对话/商店业务](v15-npc-interaction-business-20261009.md)。速度通知见
[当前速度更新协议](../../snapshots/20261016/protocols/actor-movement-speed.18.0.1.58.md)。
已另外保留46项业务候选，包含施法、buff、装备/背包初始化、任务窗口、任务增量、
热键、能力与金币类消息。候选由旧端具名注册和当前独立语义组成，
尚未逐项读清旧消费者或当前全部字段，因此不能直接用于生产协议命名与编码。
B19新增玩家普通请求后合计12项业务对应、58个锚点，见 [版本绑定对照目录](v15-impact-rmi-crosswalk.20261009.json)。

## NPC 对话、商店与 AI 的当前入口

| 主题 | V15 入口 / 旧 PC ID | 当前定位 | 本报告状态 |
| --- | --- | --- | --- |
| 对话选择 | `ReplyDialog` / 72；Execute `0x782D40`，Deserialize `0x783220` | C58997，ordinal11，工厂 `0x1410C5C90` | 业务对应已确认；当前u16服务器菜单索引已适配 |
| 对话窗口 | `ClientDisplayDialogView` / 508；Serialize `0x64F030` | S19722，ordinal436，工厂 `0x1410D43E0` | 业务对应已确认；当前reader、dispatcher与UI消费者已闭合，候选业务已接入 |
| 商店开窗 | `ClientEnterShop` / 521；Serialize `0x679A40` | S65429，ordinal454，工厂 `0x1410D96F0` | 业务对应已确认；当前普通ShopWnd消费链和只读Store资料已适配，待实机 |
| 商店购买 | `BuyItems` / 86；Execute `0x730960`，Deserialize `0x730B60` | C56923，ordinal21，工厂 `0x1410B6140` | 业务候选；旧端明确区分购买和买回分支 |
| 攻击目标关系通知 | `ClientMobChangeAI` / 373，旧模板159 | S38043，ordinal575，工厂 `0x1410E2670` | 两端业务对应已确认；逐观察者关系byte更新，不是完整AI状态同步 |
| 绝对速度属性更新 | `ClientUpdateAttr` / 515，旧模板17；ChangeSpeed `0xA74D90`，Serialize `0x5A5240` | S57191，ordinal431，工厂 `0x1410F2250` | 业务对应已确认；当前键2采用float(speed*100)，旧键3采用int32截断值，布局不同 |

V15 `BuyItems::Execute` 先验证连接、玩家与活动状态，随后按请求byte选择
`CItemFactory::BuyBackItems` 或 `BuyItems`，不是任意物品ID直接入包。
旧 `ClientEnterShop` 写出u32、两个short和字符串；当前独立reader确认
`u32 biologyId + u16 storeId + u16 field38 + string16 shopType`，其中 `field38` 当前语义未知。
旧端折扣参数不能直接证明当前 `field38` 的含义；填0只保留为V15候选策略，不能称当前无折扣。
对话请求中的运行时实例、窗口状态、任务ID与模板ID也要分别处理。

额外补读 S38043：body 为 `u32 runtimeActorId + u8 gateByte`，工厂对应reader thunk
`0x14037FE64 → 0x14037FE70`，分别调用4字节 reader `0x141022C30` 与1字节 reader `0x141022B90`。
dispatcher `0x14116FA40` 调第二bridge虚槽256=`0x140423BC0`，按消息对象+32查缓存中的actor，
对满足 `(actorType & 0x13) == 0x13` 的实体调用 `0x14045FB30(actor, message+36)`，写actor+949。
普通生物19与带所有者生物275都通过此掩码，不能写成仅 `type == 19`。
普通无所有者目标判定精确比较这个byte是否为1；带所有者分支可能委托所有者，
见[生物目标关系](../../implementation/scene/scene-target-relations.md)。

V15 `ClientMobChangeAI::Serialize(0x45E400)` 独立写u32与byte；后续已补读生产者：
`CBiology::BroadCastChangeAI(0x93F0E0)` → `BroadCastCommand(0x609D60)` 逐观察者调用
`SMobChangeAICondition::UpdateCommand(0x93D020)`，
`0x93D0AA` 调观察者虚槽 `+0x110=IsMyEnemy`，`0x93D0B0` 将返回byte写入 `cmd+12`。
两端因此独立闭合了“观察者相关生物攻击目标关系通知”职责，可升级为业务对应确认。
该确认不包括完整 `IsMyEnemy` 算法、特殊对象规则或AI状态机相同。
完整边界、当前精确消费和旧生产链见
[攻击目标关系更新协议](../../snapshots/20261016/protocols/scene-attack-relation-update.18.0.1.58.md)。
当前原始链在本轮目录的 `client/ai-notice-*`，新V15生产链在
`work/exports/v15-server_ff7e039fe330/mob-ai-message-20261009/`。

B10 的速度链补证由当前 `0x140415AE0 movss xmm2,[message+40]` 及虚槽+352确认
S57191 的浮点第三参数，经 `0x1403F2090` 键2乘0.01写 ActorData+16。
当前 body11 / 含ID13字节，末尾byte未知；S36124出生速度直接float原值，无此缩放。
旧 `CAI::ChangeSpeed` 生产绝对属性通知的职责支持新的业务锚点，
不支持复制旧键3、整数值或body10。完整当前/旧证据分别保存于各版本
`patrol-motion-runtime-20261009/` 与 `patrol-runtime-20261009/`，详见速度更新协议。

地图出生资格和 AI 是否允许移动是服务端业务状态，不能通过是否存在 RMI 或是否有巡逻坐标
推断。木箱/土堆及事件NPC应优先由当前资料、出生策略与AI消费者决定；
上述出生、移动和移除消息只是已经定位的表现边界。

B11进一步独立闭合当前 `C_Ai V.3/48` 全部读取顺序、前十列类型/空浮点行为，
Biology原列7类别、12完整u64 flags、15float攻击范围候选与28DWORD AI原始键；
BoundInfo原列8也补到当前模型字段与getter，见
[当前AI参数资料](../impact/impact-ai-runtime-fields-20261009.md)。
Roam/初始扫描/Guard/类别Boss/模板flags掩码的执行含义仍标为V15候选，
普通Hunt/Return参考见[旧AI参数与选敌](v15-ai-parameters-targeting-reconstruction-20261009.md)
及[旧Hunt/Return](v15-hunt-return-runtime-reconstruction-20261009.md)。
资料和AI状态机适配不增加网络注册项，也不把服务端内部状态直接命名成新的RMI。
本次只读profile审阅已促成明确type5门控：可攻击type2不能据此启动普通AI；
显式无route与未知/特殊/事件路线分开，特殊路线不退化成普通出生点Return策略。
这些是本地候选执行资格，当前wire flags的语义边界保持原证据口径。

## 全量候选结构与边界

本轮把863个V15 PC类型按方向与源码template index排序，并将57个业务锚点关联到
当前独立确认的wire ID。对锚点之间的未知项，仅在 **conditional_insert_hypothesis** 下
给出所有可容纳的当前注册项范围：假设该局部旧顺序保留，只插入当前新项。
有多个可容纳位置时全部保留，不随意选一个ID。

| 状态 | V15 PC项数 | 可作何种结论 |
| --- | ---: | --- |
| `confirmed_business` | 11 | 业务职责对应；布局兼容另验 |
| `business_candidate` | 46 | 独立当前语义 + 旧具名注册的研究锚点 |
| `sequence_candidate` | 769 | 条件结构范围；没有消息业务语义证明 |
| `unmapped` | 37 | 当前候选锚点之间无法满足纯插入范围；重新检查锚点、消费者与顺序 |
| 合计 | **863** | 每个旧PC项都有明确状态 |

37项冲突既可能来自旧功能移除/重排，也可能来自未读清的候选锚点，不能单凭此表断言原因。
这说明“净多129项”不等于“旧863项全保留再加129项”。
769条结构候选也不能当作已对上769条，单一候选位置仍然需要当前消费者证据。
这一表仅用于安排研究优先级，**服务端runtime不读取它，不按它生成协议ID、字段或生产业务名**。

## 导出与复核

原始结果与完整MCP输出保存在
`work/exports/v15-server_ff7e039fe330/rmi-comparison-20261009/`。
有截断标记的结果均通过同一端点返回的 `/output/<id>.json` 保存完整文件再解析；
第一次失败/截断结果和补读文件均保留，没有覆盖已有导出。

正式可查询产物在该目录的 `comparison-v10/`：

- `v15-network-registry.csv/json`：全部1212项，含注册表、旧wire ID、类名、工厂、NCID全局与注册证据地址。
- `impact-registry.csv/json`：全部1140项，含当前方向、工厂及实际事件分派地址，未知语义保留unknown。
- `pc-sequence-crosswalk.csv/json`：全部863项的业务状态与候选当前ordinal/ID/工厂列表。
- `manifest.json`：样本哈希、输入/输出SHA-256、全量计数与纯插入假设说明。
- `impact-registry-annotated.csv` 与对应 `.manifest.json`：按当前版本语义注解联结1140项，107项有注解、1033项未注解。
- `validation-manifest.json`：独立复核新旧输入/产物哈希、注册身份、方向、状态计数和旧v9完整保留。

旧 `comparison/`、`comparison-v2/`、`comparison-v3/`、`comparison-v4/` 与 `comparison-v5/` 按各自生成时证据保留。
v3将已独立闭合的三项NPC交互提升为业务对应，并将S38043从结构候选提升为业务候选；
不覆盖旧导出，也不在当前RMI注解中用旧端符号替换未知字段。
v4按新补齐的V15逐观察者敌我判断生产链，将S38043提升为业务对应确认，并纠正当前类型掩码边界；
其余候选与总数量保持不变，没有修改生产编码或RMI语义表。
v5新增 S57191 / `ClientUpdateAttr` 速度业务锚点，并把当前浮点消费证据登记到版本绑定注解；
原 v4 的该项是结构候选，因此当前为11确认、46业务候选、769结构候选、37未映射，
没有从既有46业务候选中减少一项。全量注册数、方向计数与原注册表哈希不变。
v5 manifest SHA-256 为 `88ac2f439cd24360788dddce71cad71d59f784807c470662f7401a309d2a04ae`。

v6使用最新 `rmi-semantics.18.0.1.58.json`（SHA-256
`5336bc54b9535b3384c80bf3cc10a0a283bf556ccd615ee1f40d9110786dada0`）重新执行
`task rmi:compare` 与 `task rmi:annotate`，引用现存当前协议/核实文档，不修改语义表或crosswalk目录。
全量注册仍为1212/1140、PC863/Zone992，业务确认/业务候选/结构候选/未映射仍为
**11/46/769/37**，注解仍为105；六项非注解输入哈希与v5相同。
v6 comparison manifest SHA-256为 `31d125a8c089f94c35078fdfd1d8c003f79279c993b9b532a8a85ebc571472cb`，
annotation manifest SHA-256为 `184eb37b286573d771e2da45a99bccb8b6861d1e6169e82fac761628b14c09cd`。
两个生成命令与各自self-test均exit0；本次没有重新读取IDA或复制规范资料库。

B16的v7重新执行两个导出命令并独立复核，六项非注解输入与v6相同，原注册身份/方向/计数保持。
新增S45144当前wire与partial业务注解，不推断V15业务对应；S8825两个标签由实际EquipmentWnd证据更新。
注解覆盖为106/1140，旧comparison-v6产物哈希全部保持。当前实现/实机边界见
[B16结果缓存](../../implementation/combat/ordinary-attack-result-cache-b16-20261009.md)和[缓存接入](../../implementation/combat/ordinary-attack-cache-adaptation-b16-20261009.md)。

B17最新v8重新执行两入口并独立核对；旧v7保持。只升级Zone443/S45144 Field40的当前Enchant来源注释，
没有新增跨版本业务anchor。全量1212/1140、PC863、11/46/769/37和106注解都保持。
普通切片HP与S219直接结果不因Field40确认而改用效果向量，见
[当前结果资源](../../implementation/combat/ordinary-result-resources-b17-20261009.md)和[V15普通通知](v15-ordinary-attack-notification-reconstruction-b17-20261009.md)。

B18最新v9更新Zone422/S219的当前正action/直接结果实现和来源，保持partial/pending；
全量1212/1140、11/46/769/37、106注解与旧v8输出保持，无新增跨版本anchor。
起手、持久化cut和每view发布见[自动候选接入](../../implementation/scene/automatic-ordinary-combat-adaptation-b18-20261009.md)。

B19的v10只新增旧PC template5/wire70→当前Zone ordinal5/C31053业务anchor，
原1212/1140注册、方向和factory全部保持；结构候选769→768，业务对应11→12，另46候选/37未映射保持。
当前C31053新注解使覆盖107；S8825实际进攻字段标签及BaseMovement body34已补齐，旧body30注记纠正。
当前普通业务仍拒绝，Mode1/专属反馈、目标Dodge及实际武器输入待映射；见
[B19接入](../../implementation/combat/player-ordinary-attack-adaptation-b19-20261009.md)。两导出命令exit0，独立validation通过，旧v9输出哈希保持。

辅助入口为 `task rmi:compare`；代码位于 `scripts/dev/compare_rmi_reference.py`，
只连接既有MCP导出和版本绑定注解，不读取IDA数据库或重新抽取静态资料。
输出限定在新的 `work/exports/` 子目录并拒绝覆盖，存在方向或工厂身份冲突时直接失败。
工具自测覆盖插入造成的多个候选位置、冲突锚点拒绝与导出不可覆盖；已纳入 `task check`。
本轮辅助工具Ruff与自测通过；统一项目检查由主任务在所有并行改动完成后执行。
