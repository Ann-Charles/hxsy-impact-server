# 普通 buff 的添加、刷新与移除

> 2026-10-09 文档校正：首批持续HP药水只是本页初版范围。后续[怒气链](../../../implementation/combat/skill-fury-chain-20261009.md)与[B23技能效果](../../../implementation/combat/player-skill-effects-fury-adaptation-b23-20261009.md)已有51241..51244永久四档及51245伤害子链；这不证明通用叠加、驱散、全部负面状态或药水图标实机验收。

状态：当前 `.58` 的普通 actor buff 新增/移除线格式、图标通知、有限持续时间单位及主要缓存键已确认。
首批物品持续 HP、后续怒气四档已有独立通知实现；2026-10-10另接入显式资格下的技能效果批次通知，范围见下文。
通用 buff 数值叠加、驱散、全部负面状态和完整施法来源提供器仍未完成。
2026-10-10补齐最后图标残留的原生刷新，见[到期闪烁修复](../../../implementation/combat/buff-expiry-icon-20261010.md)；真实客户端图标、倒计时及过期移除仍待复测。HP 权威结算与绿色回血表现分别处理，
不能把新增图标消息当作 HP 加算或治疗飘字消息。

## 样本与依据

Impact / 源神启动 `18.0.1.58`，模块 `game.bin`，首选基址 `0x140000000`，SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
2026-10-08 先执行 `uv run --frozen task ida:check`，再通过
`scripts/ida/mcp.py` 的 `http://127.0.0.1:13336/mcp` 核实输入文件名和哈希。
下文均为该样本的 VA，不使用老版地址或直接读取 IDA 数据库。

本轮原始导出位于 `work/exports/18.0.1.58_21b311448cd9/buffs-20261008/`。
`registration-and-revision-cache.json` 核注册；`add-remove-body-and-constructors.json` 核 reader；
`handler-route-and-vtables.json`、`player-lifecycle-and-bridge-slots.json` 和
`effect-storage-and-handler-scan-corrected.json` 核分派与状态；
`buff-icon-time-consumer.json`、`stack-and-parameter-getters.json` 核 UI 单位与层数。
全部地址可换算为 RVA = VA - `0x140000000`。

官服交叉验证使用已冻结并严格解密的 stream2477，来源见
[官服采集](../../../research/impact/official-gameplay-capture-20261007.md)。
本轮对 S17501 的15条、S28356 的17条均按当前 reader 严格解析至 EOF，
结果保存在 `official-buff-safe.json`，只记录静态效果编号、字段统计和身份比较布尔值。
这批观测包含技能、骑乘等效果，不是一次药水操作的实机录制；不能据此称药水已验收。

### 当前怒气档位的永久图标分支（2026-10-09）

同一已授权stream2477按S8941普通51501来源限定自身身份，只输出身份关系别名与静态字段。
S17501自身51241有4次、51242有4次、51243有3次、51244有1次；替档时S28356旧档在前、S17501新档在后。
这些12条添加全部body32/packet34，duration raw `0xFFFFFFFE`（signed -2）、stack1、group0、
Field58=1、Field60=10、sourceKey为自身、flags0、optional0；revision保留实际连接顺序计数。
这确认当前实际使用的四档ID，不能只借用V15参数385..388的旧ID。

`BuffPackets.AddPermanent(actorId,effectId,sourceKey,CurrentBuffPresentation,revision)`
显式写永久sentinel；调用方提供StackCount/Group/Field58/Field60/Flags，不继承有限药水的Field60=FFFF。
该codec只表达已经提交的效果状态，永久效果的周期、互斥、移除及重新计算由业务消费者负责。
定义原38=10不等于这个永久icon的倒计时；当前parser14121AFC0将原38读到DWORD+184。
V15将对应原定义值作为Periodic间隔的算法独立归档，当前Periodic业务实现仍标候选。

本轮13336 MCP check与module/SHA核对成功，当前`1403EB810`完整256行、`1404CC4F0`完整337行；
后者从wire的duration/stack/metadata构造effect缓存，并非以定义原38覆盖wire时长。
新增证据`work/exports/18.0.1.58_21b311448cd9/targeted-skill-transport-20261009/fury-official-buff-observations-safe.json`，
保存58条S8034和自身buff添加/移除的90条安全事件；不保存账号名、账号ID、session key或plaintext包副本。
这份JSON是研究证据，运行代码继续读取规范库并消费场景已提交状态。

## 已确认的消息与分派

| 用途 | ID / 登记 | Reader / factory | Handler / bridge |
| --- | --- | --- | --- |
| 添加或刷新 | S17501；调用 `0x141151A63` / ID存储 `0x141151A6D` | `0x141130250` → `0x141130260`；factory `0x1410D6BE0` | `0x14116D3B0` → primary +712 `0x140409760` |
| 移除 | S28356；调用 `0x141151A9A` / ID存储 `0x141151AA4` | `0x14113037C` → `0x141130390`；factory `0x1410D6E40` | `0x14116D410` → primary +720 `0x140409E70` |

注册原值为 `0x445D` / `0x6EC4`，当前完整空表注册模拟没有这两个 ID 的碰撞；
官服已解密消息 ID 和实际 reader 边界也相符。
handler 先更新正/负 actor 缓存，再调用 bridge。bridge 按 actor ID 找已建立实体，
没有实体或 PlayerData 时不会创建 buff。因此恢复已有状态须等自身 actor 已由初始化流程建立后发送。

## S17501 线格式

以下偏移从两字节消息 ID 后的 body 起算；所有整数为小端。

| Body 偏移 | 类型 | 对象偏移 | 已确认用途 |
| --- | --- | --- | --- |
| 0 | u32 | +32 | 受益 actor ID |
| 4 | u32 | +36 | signed effect ID；本地仅正 C_Enchant 编号 |
| 8 | u32 | +40 | 剩余时长计数，有限正值每单位0.1秒 |
| 12 | byte | +44 | actor 缓存更新字节；本地用会话计数 |
| 13 | u16 | +56 | 图标层数数字；1不显示数字 |
| 15 | u32 | +48 | 状态集合分组；0为普通 buff 集合 |
| 19 | u16 | +58 | Field58；普通group0悬停的效果Formula等级输入 |
| 21 | u16 | +60 | Field60；正signed值为周期0.1秒覆盖值，非正值回退模板 |
| 23 | u32 | +64 | 多来源去重/移除匹配用的来源区分键 |
| 27 | u32 | +52 | 特殊/镜像状态 flags；本地0 |
| 31 | byte | +68 | 是否存在后续 DWORD |
| 32（可选） | u32 | +72 | 仅前一 byte 非零时读取 |

无可选 DWORD 时 body32字节、含 ID34字节；有时 body36字节、含 ID38字节。
观测15条新增全部无可选字段、group0、Field52=0、层数1，
Field58 为1或3，Field60 为10或65535。后续已定位普通group0的真实悬停消费者，
确认前者进入C_SpellFormula查询、后者用于周期显示；其它状态集合/提示类型未据此统一命名。
本地编码采用 Field58=1、Field60=65535 的明确基线策略，不称精确的药水官服默认值。

`0x140409760` → `0x1403EB810` → `0x1404CC4F0` 写 PlayerData `+1856` 的树：
外层 key 是分组 `+48`，内层 key 是效果 `+36`；节点保存时间、层数和来源键。
同日完整复核 `0x1403EB810`、`0x1404CC4F0`、插入器 `0x1403B86C0` 后，
线对象 WORD `+58/+60` 分别保存到节点 WORD `+38/+44`；节点 DWORD `+40` 来自 bridge 显式传入的 `-1`，
不是线对象 DWORD `+52` 的 flags。后者另由 bridge 消费（包括 bit0 的清理分支）。
完整 `BuffWnd@0x1407481B0` 读取节点时间 `+32`、层数 `+36` 和来源 `+48`，
此函数未见两个辅助 WORD 的直接消费；不能据此推断它们在整个客户端无用途。
本次原件为当前样本 `skill-general-20261009/` 下的
`formal-buff-current-cache-and-window.json`、`formal-buff-current-word-cache-and-icon.json`，
两份结果均核对模块和完整 SHA，检查 isError/stderr/metadata，无 MCP 全局截断。
效果定义 flags `+152` 的 `0x100000` 决定多来源行为：无此位时先删同编号旧记录再插新，
有此位时按来源键区分并检查重复。不能把所有定义都当作无限叠加，也不把 SQLite rowid 当作该效果 ID。
本地自身物品的来源键取自身 actor ID；这是本地来源策略，移除必须使用同一个键。

普通分组0时 bridge 发送 event16 至 BuffWnd、BuffSelfTimeWnd、TargetInfoWnd 等界面，
再触发派生状态刷新。缓存 updater `0x14108C0D0` 仅读取 actor 并复制 `+44` 到缓存 `+489`；
`0x14116D3B0` 未按重复计数字节丢弃 bridge 调用。byte0不是已见的“拒绝刷新”值。
本地会话 byte 自增并允许回绕，但不把它当作持久化 buff 实例编号。

## 持续时间与刷新

`0x1404CC4F0` 保存对象 `+40` 到内层树节点 `+32`。
BuffWnd `0x1407481B0` 在 `0x140748AF3` 读取其正值；
`0x140748B13` 将 `(remaining-50)*0.1` 加到客户端本地 clock，进入最后5秒提示。
同函数读取节点 `+36`：层数<=1清数字，>1直接显示。
因此有限剩余毫秒需向上取整除以100；不能发送 UTC 时间戳。

wire 时间虽为 u32，UI 将其作为 signed DWORD 使用。官服出现 `0xFFFFFFFE` 等非正哨兵；
这些不是约49亿个正时长单位。本地仅支持有限正时长，范围为1至 `int.MaxValue` 个单位。
`remainingMs<=0` 发送移除，不通过新增编码零时长；超界拒绝，避免变为负哨兵。
舍入向上只影响不足0.1秒的显示精度，不更改服务端恢复 tick 的截止时间。

同一非多来源效果刷新可重发 S17501，不需要先删除再添加；此结论只适用于正actor实体路径。2026-10-13当前MCP补确认：负actor缓存每次新增都会追加一份记录，多来源实体重复键则不刷新，因此这两类真实刷新必须先删除旧槽再新增，详见[怪物Debuff缓存修复](../../../implementation/combat/debuff-native-cache-refresh-20261013.md)。
当前本地效果处理器选择“同一效果刷新既有进度”，见
[物品使用数据](../../../implementation/items/item-use-data.md)与[使用协议](item-use.md)。
刷新、离线时间补算和效果叠加策略须由服务器决定，协议编码器不自动扣物或结算 HP。

## S28356 线格式与生命周期

| Body 偏移 | 类型 | 对象偏移 | 用途 |
| --- | --- | --- | --- |
| 0 | u32 | +32 | 受益 actor ID |
| 4 | u32 | +36 | 与新增相同的效果编号 |
| 8 | byte | +40 | 缓存更新字节 |
| 9 | u32 | +44 | 普通分组0 |
| 13 | u32 | +52 | 与新增 `+64` 相同的来源键 |
| 17 | u32 | +48 | 清理 flags；本地0 |

body21字节，含 ID23字节。`0x1403EC0C0` → `0x1404CCAC0` 删除指定效果状态，
多来源定义同时匹配来源键；普通分组/flags0还执行效果与动作清理。
bridge 发送 BuffWnd / BuffSelfTimeWnd event17，并通知其他有关界面刷新。
客户端图标提示时钟不能替代服务端生命周期；最后一次恢复提交后应发送移除，
重登则在构建自身 actor 后逐条添加仍有效状态，已过期记录不重新添加。
断线后持续恢复仍由持久化业务时间处理，不依赖客户端图标是否存在。

## 本地 API 与验证

`BuffPackets.AddOrRefresh(uint actorId, uint effectId, long remainingMs, uint sourceKey, byte revision=0)`
和 `Remove(uint actorId, uint effectId, uint sourceKey, byte revision=0)` 仅编码消息。
本地固定普通group0、单层1、Field58=1、Field60=65535、flags0及无可选DWORD；
支持正 C_Enchant ID，actor/source保留完整u32，未开放负增强效果编码、其他分组或任意可选状态。
有限剩余时间必须来源于提交后的权威效果期限，不能使用客户端请求字段创造 buff。

2026-10-10：新增 `AddFinite(actorId,effectId,remainingMs,sourceKey,CurrentBuffPresentation,revision)`，
允许效果 owner 显式提供叠层、group、Field58/60 和 flags，仍使用相同同版 S17501 布局及正有限时长。
旧 `AddOrRefresh` 委托此方法并保留原药水参数；永久 `AddPermanent` 继续使用明确的 `-2` 哨兵。
codec 可编码某个 metadata 不表示其业务含义或具体技能呈现已资格确认；调用方须提供对应映射，
不能把药水 `Field60=FFFF` 或怒气 `Field60=10` 自动套入所有冰效果。
`CombatEffectLifecycleTests` 新增显式多层/分组/来源字段与向上舍入检查，旧 `BuffProtocolTests` 同轮重跑通过。

### 技能效果批次的通知适配（2026-10-10）

`CombatEffectBuffNotifications.Prepare` 接受已批准效果提案的 transition 向量，
要求每项显式提供准确 owner/incarnation、实例 ID、实际层数、两个辅助 WORD、flags、sourceKey 和来源说明。
新增取 lifecycle 的 Before 实例，刷新取 After，移除/到期取 Before；不将字段名 Before 误判为新增前空状态。
当前适配仅接受普通 group0，因为现有移除 codec 不表达其他分组。
全部项目在该段 HP/效果提交前完成 codec 校验；返回帧持有本次实例和绑定，发送时仅按场景时间重算剩余 TTL。
有限时间从 tick 向上取整至毫秒，再向上取整至0.1秒；已经到期的待发新增转为移除，永久使用已确认的 `-2`。
sourceKey 由资格提供器明确映射，新增、刷新和移除必须保持当前业务规定的来源身份，不能统一假定施法者 actor ID。

`ScenePlayerSkillBuffSource` 在效果准备的重入保护下返回绑定，不允许访问传输、持久化或重入场景。
`SharedScenePlayerTargetSkill` 在普通 Effects 路径提交前准备整批通知，提交后只附于该段首个 cut journal，
避免多目标逐事件重复发送。字段不足或回调重入会记录 `skill-buff-notification-adapter-error` 并取消待执行技能，
该段 HP/效果不提交；此前施法资源、冷却、RNG及首击耐久不回滚。
同日后续 `OrderedEffects` 也接入该提供器：逐目标暂存伤害与效果后，
在任何该段 HP/效果提交前准备并校验整批绑定，提交后只附于首个 cut journal。
缺绑定、错误身份或回调重入记录 `skill-ordered-buff-metadata-unavailable`，该段不部分提交。
内部计算校验的临时 profile 同时清除 OrderedEffects 和 BuffNotifications；实际提交 profile 保留提供器。
普通 Effects 与 OrderedEffects 仍互斥，无效果适配器的单独 buff 提供器仍在施法预留前拒绝。

`ZoneSceneRuntime` 对准确自身 lease 或已经建立的 biology owner 发送已提交通知，
biology 还复核当前 incarnation；技能结果 S8941 的原有来源过滤保持独立。
初版每连接按技能 journal cursor消费；同日后续已改为下面的权威有效状态同步，覆盖独立到期和可见性恢复。
其它玩家实体通知仍待其当前外观注册链接入。
正式 `ZoneSession` 尚未提供通用 root effect / metadata 资格，该接口不会自动放开此前拒绝的未知技能。

`CombatEffectBuffNotificationTests` 以独立 reader 检查完整新增/移除 body、层数、辅助字段、来源、延迟 TTL、
永久/到期、绑定快照及错误身份/缺绑定/错误分组/反向时钟拒绝。
`SharedScenePlayerTargetSkillTests` 检查效果提交后的通知、缺绑定/重入时无该段 HP/效果提交，
并通过本机双观察连接验证同版规范库120675效果一次发送真实 S17501、重复 Refresh 无消息。
这属于隔离自动验证，未部署运行服务，也未完成小兔子角色实机验收。

### 已资格实例的自然到期与观察状态恢复（2026-10-10）

`SharedSceneCombatBuffs` 将明确提供的绑定按 owner/incarnation 与实例 GUID 保存到场景。
普通技能效果、独立 `TryCommitCombatEffectState(proposal,buffBindings)`、时钟以及有序效果提交
均在 HP/效果提交前准备绑定变化，提交后同步账本；旧无绑定的效果不产生猜测元数据。
已有绑定的删除/到期直接使用上次已提交 sourceKey，不需要重新查询初次施法上下文；
删除提供了不匹配来源键则拒绝。刷新必须有新资格，不默认沿用未知辅助 WORD。
显式资格允许刷新迁移 sourceKey，观察连接先删除旧来源，再新增新来源；不把合法来源变化统一拒绝。
有序链已接入新增/刷新提供器，使用同一账本处理已跟踪实例的来源迁移、删除和到期。

`SharedSceneSnapshot.CombatBuffs` 在同一场景 gate 下复制当前实例、截止时间、绑定及准确存活 owner 集合，
保留 FrozenSet / 只读数组；取当前 runtime 实例也覆盖延迟 periodic 调度造成的截止时间变化。
该集合表达已有元数据资格的实例，不表达规范库所有效果，也不提供跨服或持久化重登恢复。
自然时钟提交 Expired transition 后移除实例和绑定；观察连接对比自己的上次状态，发送一次 S28356。

`ZoneSceneRuntime` 不再依赖技能历史逐项发 buff，也不在传输中重入场景读取而推进时钟。
它按同一 observation 同步有效状态：首次连接/首次出现/重新可见在 biology Spawn 之后发送仍有效 buff，
TTL按该 snapshot.Elapsed计算；之前有、当前没有则用旧来源键移除，已过期状态不恢复。
HP/技能结果与该状态使用同一世界快照；重复 Refresh 不发消息。
实体 Remove 会清 native缓存，因此不可见或lease已替换的旧 owner只清本连接记录，不向新身份发送旧移除。
同一 lease 的新观察连接可以恢复有效永久 buff；替换 lease 不继承旧实例。
中间在两次观察之间新增又删除的效果不会重放历史图标，动作/数值通知仍由对应事件路径负责。

新增 TCP 用例验证120675的迟到观察者TTL41、可见性离开/返回TTL21、
显式刷新TTL20与新辅助字段、错误移除来源/缺刷新资格拒绝、来源迁移旧删后增、
自然到期各连接一次删除、到期后新观察者仅Spawn、自身永久恢复、独立删除及lease替换不继承。
本批编译与 `SharedScenePlayerTargetSkillTests`、受影响 `SceneMovementControlTests`、`PlayerTargetSkillSessionTests.Run` 定向通过；
日志在 `work/tmp/skill-effects-lifecycle/buff-state-lifecycle-*.log`。
正式 Session 通用 root/metadata、完整宏与目标模式、跨进程持久化及小兔子实机仍未完成。

有序提供器的后续定向验证：`ordered-buff-build-v3.log` 为0警告/0错误，
`ordered-buff-shared-native-v3.log` 中 `SharedScenePlayerTargetSkillTests` 通过。
当前规范库120678多目标图验证逐目标顺序、暂存来源变更、整批元数据缺失/错误身份/回调重入拒绝，
两目标通知只归属首个 cut，以及显式删除不遗留账本。
120675的上述 TCP 生命周期用例同时执行普通与有序两条路径；辅助 WORD 和 sourceKey 使用明确合成 fixture，
这些通过结果不为真实职业技能提供元数据资格。日志位于 `work/tmp/skill-element-formal-20261010/`。
受影响 `PlayerTargetSkillSessionTests.Run` 同轮通过，日志 `ordered-buff-session-v3.log`，测试前后规范库 SHA 一致。

### 普通悬停消费者闭合后的实例字段生成

当前 `1407499B0 → 1404CD690` 按sourceKey选择同ID记录，
`1407E9000(type5) → 1407C5710 → 1407B7490` 将Field58用于C_SpellFormula查询，
层数另从 `stack*1000+Field58` 的商取得。`14055CDF0` 以signed Field60的正值覆盖周期，
非正回退模板原38；正周期乘0.1显示秒，与剩余时长独立。
完整链、样本、地址及查询质量见[普通buff悬停字段](../../../implementation/combat/skill-buff-hover-metadata-20261010.md)。

`CurrentOrdinaryEffectBuffBindings.Resolve` 据已批准实例产生group0/flags0绑定，
保留真实层数、效果公式等级0及候选周期，不再借用药水或Fury常数。
sourceKey由独立资格回调供应，未知不自动取caster/owner ID。
输入等级须小于1000、层数处于正signed WORD域，周期与已实现runtime规则共享；特殊来源/系统周期仍须独立资格。
有序120678图消费该绑定器；实际120675/51244和独立reader验证字段及拒绝边界。
私有build与codec/runtime/shared-native三组v4b定向PASS，未重跑上一批已通过的Session组，未部署或实机。
普通显示语义已闭合仍不等于正式root/master/sourceKey提供器、所有技能宏及目标模式完成。

`BuffProtocolTests` 以独立合成 fixture 检查34/23字节、非自然对象字段顺序、
效果与来源键一致、刷新/计数字节回绕、0.1秒向上舍入及零/负/超界时间拒绝。
最大发送正时长与 u32 哨兵边界分别检查。
`ItemBuffSessionTests` 使用合成角色、SQLite 与本机 TCP 握手直接进入 Zone，
检查重连按绝对期限恢复剩余时长、过期效果不重现，以及 C21783 刷新同效果时保持来源键、
持久行和单层状态并仅扣一件。测试通过提前建立恢复进度及推进持久时间，避免等待真实 TTL。
这些测试已注册，`uv run --frozen task check`全部通过，包含35组C#回归；
记录见`work/tmp/buff-healing-rmi-check.log`。
本轮不重启官服或本地客户端，尚无用户药水 buff 实测确认。

### 最后图标残留修复的通用战斗接线（2026-10-10）

成长/buff模块通过当前Impact MCP13336提供S28336消费者证据，样本game.bin完整SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`、base`0x140000000`；
原件`work/exports/impact58_21b311448cd9/buff-expiry-20261010/`，查询任务显式核对模块和输入哈希。
S28356正确移除效果，但BuffWnd event17只置dirty，最后group0消失时旧计数未清；
S28336经`14116FB20→14040A2D0→1403EC1E0/1404CD0D0`处理同effect的secondary索引并发event230，
空集合隐藏/清列表。reader`14113031C→141130330`确认actor/effect/byte/opaque DWORD；本地byte沿用revision、DWORD取0，完整业务语义不据此命名。
这条通知与S28356配对使用，不作为独立驱散或清除其他活动buff。

战斗模块在`ZoneSceneRuntime`两处普通移除/来源迁移和Fury撤销统一消费
`BuffPackets.RemoveWithPresentationRefresh`，先S28356、紧接S28336，沿用相同actor/effect/revision，
仅一个revision推进。通用`CurrentEffectBuffNotification.RenderWithPresentationRefresh`也覆盖
已准备但渲染时过期的实例，活动新增仍只发S17501。复活清理经同一实例状态比较完成，无独立假buff。
本批不修改药水SynchronizeItemBuffs或BuffPackets codec，由该生命周期修复批次提供。

定向runner`work/tmp/buff-removal-combat-20261010/BuffRemoval.csproj`，
独立输出`work/build/buff-removal-combat-20261010/`；`build-r1.log`0警告/0错误。
`SharedScenePlayerTargetSkillTests`包含普通及有序120675的自然到期、来源迁移、独立移除、
多视图/重入恢复，以及新增死亡→复活最后图标有序清理TCP断言。
`ZoneFuryRuntimeTests`在每次真实传输读取中独立核对所有移除紧跟S28336且actor/effect/revision一致，
覆盖替档、死亡、抢先复活、裁剪恢复与重复状态去重；不改变永久图标哨兵或活动面板比例。
`CombatEffectBuffNotificationTests`检查延迟过期渲染的通知对与活动新增单包边界；
完整SQLite复活/死亡重登回归另执行`PlayerReviveRuntimeTests`。
最终`test-r1.log`exit0，上述四组全部PASS；原生通用新增/刷新包不变，
Fury原有事件数断言继续保持，新增独立校验在过滤前检查移除通知对，不能被旧过滤器掩盖。
运行更新与小兔子最后图标画面验收按本次buff生命周期批次记录，TCP通过不能代替实机确认；不跑全量。

2026-10-10 13:41总负责人已将这组药水及战斗通知对纳入独立运行快照，PID19348，
DLL SHA-256 `81358f5e8514001e787838790f795d97e0ad1ac72db9cb8d29dfcdbc33222ce0`。
Zone:580/S28336已登记语义及工作台链，两个opaque字段保持unknown；新增元数据仅做RMI一组定向验证。
既有药水两组和战斗四组未重复执行，未跑全量。就绪四端口、schema12/27表数据保持及一致备份见
[到期图标修复运行记录](../../../implementation/combat/buff-expiry-icon-20261010.md)；
最后图标消失与其它活动图标保持仍待真实客户端复测。

2026-10-10 用户复测确认13:41副本药水到期仍残留，运行版本及日志已核对。
再次通过当前Impact MCP13336确认：event230空集合隐藏没有清event17留下的dirty，
下轮BuffWnd tick可用旧缓存计数重新显示窗口；紧邻通知对的TCP顺序通过不代表画面通过。
14:05运行更新仅将药水的S28336推迟到既有计时器后续轮次，最早250ms，沿用同revision；
同effect重加取消旧待发刷新，租约失效丢弃，避免误删新实例的secondary索引。
此间隔为本地候选策略，实际客户端调度仍待复测；两个尾字段语义保持unknown。
通用战斗/Fury/复活的紧邻通知对本轮未修改，不能据药水候选推断它们已实机通过。
两组对应定向测试及新PID40708 / DLL `7e237dad…` 的数据一致性记录见上述到期图标修复记录；未跑全量。


2026-10-10 后续实施：物品恢复、普通战斗与 Fury 已统一来源快照和生命周期显示出口，
原生 sourceKey 移除后恢复其他存活来源的次索引；最后移除统一后续轮次250ms清理，同 effect 重加取消旧刷新。
持久 tick 和战斗事务保留，已撤销战斗/Fury 的紧邻清理接线。当前实现、定向验证和运行身份见
[Buff生命周期整合记录](../../../implementation/combat/buff-lifecycle-integration-20261010.md)。上述较早批次的通知时序和运行身份保留为历史；实机仍待验。
