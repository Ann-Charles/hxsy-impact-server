# 普通 buff 的添加、刷新与移除

适用Impact `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`。正文偏移不含消息ID；多字节数值按已核codec解释，未知字段/枚举不扩大命名。

本页维护当前线格式和消费者边界。实现职责与成功范围见[模块说明](../modules/combat.md)，运行、测试和实机分别见[模块状态](../project/status.md)。新IDA查询使用[当前LAN端点](../project/ida-mcp-endpoints.md)，历史端点/样本不回填。

## 样本与依据

Impact / 源神启动 `18.0.1.58`，模块 `game.bin`，首选基址 `0x140000000`，SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
2026-10-08 先执行 `uv run --frozen task ida:check`，再通过
`scripts/ida/mcp.py` 的 `历史MCP端点127.0.0.1:13336` 核实输入文件名和哈希。
下文均为该样本的 VA，不使用老版地址或直接读取 IDA 数据库。

原证据导出位于 `work/exports/18.0.1.58_21b311448cd9/buffs-20261008/`。
`registration-and-revision-cache.json` 核注册；`add-remove-body-and-constructors.json` 核 reader；
`handler-route-and-vtables.json`、`player-lifecycle-and-bridge-slots.json` 和
`effect-storage-and-handler-scan-corrected.json` 核分派与状态；
`buff-icon-time-consumer.json`、`stack-and-parameter-getters.json` 核 UI 单位与层数。
全部地址可换算为 RVA = VA - `0x140000000`。

官服交叉验证使用已冻结并严格解密的 stream2477，来源见
[官服采集](../history/research/impact/official-gameplay-capture-20261007.md)。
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

原证据13336 MCP check与module/SHA核对成功，当前`1403EB810`完整256行、`1404CC4F0`完整337行；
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

同一非多来源效果刷新可重发 S17501，不需要先删除再添加；此结论只适用于正actor实体路径。2026-10-13当前MCP补确认：负actor缓存每次新增都会追加一份记录，多来源实体重复键则不刷新，因此这两类真实刷新必须先删除旧槽再新增，详见[怪物Debuff缓存修复](../history/implementation/combat/debuff-native-cache-refresh-20261013.md)。
当前本地效果处理器选择“同一效果刷新既有进度”，见
[物品使用数据](../history/implementation/items/item-use-data.md)与[使用协议](item-use.md)。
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

## 当前Buff生产与权威

Game核资产消耗及需恢复投影，Map维护临时实例、周期/到期/撤销和HP。普通固定恢复、SelfBuff、职业四档等按已接能力生产原生图标，不再限定首批药水；持续时间/叠加/来源撤销和全部负面状态不能从一张图标推定。实例按准确source/target incarnation保留版本，周期恢复不逐tick写业务SQLite。

## 证据与历史

字段、地址、原始导出及未确认语义保留在本页与[整理前完整记录](../history/snapshots/20261016/protocols/buffs.md)。原失败、旧验证、旧部署、历史实现与当前支持分开保存；本次整理没有重新执行IDA、业务测试或实机验收。
