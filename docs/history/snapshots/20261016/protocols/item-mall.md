# 商城入口、空目录与待领取列表

2026-10-11商城运营目录按用户要求改为独立`mall.db`，不再按资源物品表生成售卖清单。
GM已接入5835条官服目录，原始活动包独立归档；游戏服尚未更新运行版本。
多币种目录增加相应209/309搜索控件登记，GP/LP交易不扣AKP代购。
实现、测试和接入边界见[独立商城管理](../../../implementation/items/item-mall-management-20261011.md)。

2026-10-11 检索补充：非空本地 S362 新增 109/page1、page2 的零模板控件登记行，
用于建立 category9 的关键词筛选控件；这两行不进入可购买目录。商品 `+102` 的 u16
按物品原始体型 mask 发送，FFFF 为全适用，四个勾选依次检查 bit1/0/3/2。
消费者、线布局定向验证及资料清理见[检索与图标清理](../../../implementation/items/item-mall-search-listing-20261011.md)。

2026-10-08 更新：当前实现已增加本地测试目录 v2、账户钱包、购买、增量待领取及领取入包，
详见 [商城交易与领取](item-mall-transactions.md)。本文保留此前空目录阶段的证据与验证历史；
“未实现购买/领取”和目录版本 1 的描述仅适用于该阶段。真实客户端商品展示与交易仍待验证。

GP/LP入口后续修正：S34943索引1/2/3分别启用AK/GP/LP，当前其余项仍为0。
下文只启用主商城的描述保留为早期记录，最新证据与范围见
[GP/LP开启状态](../../../implementation/items/item-mall-gp-lp-open.md)。

早期空目录阶段状态（2026-10-08 06:54）：补入能力键 2 的版本已通过统一检查（17 组 C#，`work/tmp/mall-capability2-check.log`），用户已确认本地空目录商城窗口可以打开。06:54 部署日志为 `work/logs/20261008/local-server-065455-365.out.log`，06:57:26 后仍有持续移动记录。余额字段编码为零，但用户没有明确确认其界面显示。商品展示、购买、领取发货及活动商城尚未实现。

此前只有 Zone 入口状态、World 零余额与空目录的版本通过检查后，实机仍打不开；随后才定位并补入功能按钮更早的全局能力键 2。早期 S60647 stage 2 和后期 S63789 均提供 `2=[1]`，完整失败与修正时间线见 [商城入口记录](../../../implementation/items/item-mall-open-state.md)。

样本：Aura Kingdom Impact / 源神启动 `game.bin` `18.0.1.58`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
本文地址均为该样本的 VA。验证方式为执行 `uv run --frozen task ida:check` 后通过端口 13336 的
IDA MCP 读取注册、工厂、字段读写和分派函数，并与用户本轮官服流交叉核对。

## 主商城入口与本地空目录

实际点击先经过 **FunctionWnd 的能力键 2 门控**，再经过 **ItemMall 的独立状态表门控**。
FunctionWnd loader `0x140777D60` 将 `/bg/button_7` 绑定到成员 `+304`（`a1[38]`），
`0x14077BDA0` 将 Clicked 事件绑定到 `0x14077A960`。
点击处理器在 `0x14077A9D3` 读取全局能力键 2；值为零时直接返回，尚未激活 ItemMall。
另要求角色运行字段 u16 `+3436` 不等于 610；该字段的完整业务语义未命名。
通过后向 ItemMall 发送事件 1006，经 `0x14072C0A0` 切换为开窗事件 1001，进入 `0x14072F640`。
`0x14077BC40` 也是键 2 的商城入口消费者；`0x14040C060` 在该键为零时关闭 ItemMall。

本地只补入已证实所需的 `2=[1]`，同时保留人物面板的 `133=[1]`。
早期 S60647 stage 2 和后期 S63789 使用一致的最小能力集合；不复制官服全能力 map。
特殊限制谓词 `0x1403CC6A0` 仅在第一 class mask 含 `0x800` 且能力 55 为零时为真，
此时点击还要求等级至少 60。本地 class mask 为 4，不触发该限制，因此不额外开启能力 55。

下游主入口 `0x14072F640` 再检查 GameManager `+1512` 的 u16 vector 第二项。
该项为 0 时发 ChannelWnd 事件 3，随后返回，尚未发送商城请求。
vector 来自 Zone **S34943**：`u32 count` 后接 `count` 个 u16，读取器
`0x141140DA0`、分派 `0x141175FD0`、桥接 `0x1404172A0`。
这是独立的第二层入口状态，不能用待领取列表或全局 capability map 的键替代。
capability 178 控制 LimitedTimeWnd，并非这里的主商城入口门控。

本地在场景完成请求 C15433 后发送 S34943，使用 11 项状态、第二项 1、其余项 0。
这只是允许本地空商城入口的策略，不复制官服完整功能状态，也不为这些原始项赋予未确认的业务名称。

| 鉴权后的 World 请求 | 严格 body 格式 | 本地回复 |
| --- | --- | --- |
| C1844 | 空，必须 EOF | S48600：`u32 0 / u32 0`，总长 10，表示本地两项余额字段为零 |
| C54370 | `u16 CurrentCatalogVersion`，必须 EOF | S362：本地目录版本 1、Field36=0、空条目集合、空字符串、完成字节 1 |
| C7200 | 见下节 | S33356：空待领取集合 |

S362 的最小空 body 为 `u16 Version / u32 Field36 / u16 count=0 / string="" / u8 FinalFlag=1`，
共 11 字节，含消息编号的消息共 13 字节。字符串使用 u16 字节长度。
版本 1、Field36=0 和完成字节 1 是本地空目录策略；Field36 的完整业务含义尚未确认。
请求的目录版本只用于读取校验，不能用来选择账号或复制官服目录。

S362 的 factory 为 `0x1411869C0`，读取器为 `0x1411931B0`，分派为 `0x14119FA00`，
桥接为 `0x140434DD0`。桥接先比较目录版本 `word_14174CC70`，版本变化时
调用 `0x140514320` 清旧目录、`0x140514880` 保存新版本，再执行 `0x140515D30`，
发送 ItemMall 事件 321。条目 count=0 时，目录存储函数安全跳过条目循环。
ItemMall 消费者 `0x14073ACC0` 更新容器与分类缓存后，只有 packet `+504` 非零才进入最终界面刷新；
因此空目录的最后字节使用 1。0 能更新部分状态，但会跳过最终刷新。

S48600 的 factory 为 `0x141186A30`，network vtable `0x14158F958+16` 指向
`0x141129844`，转入读取器 `0x141129850`，严格读取两个 u32，存入 packet `+32/+36`。
分派 `0x1411A0B40` 经桥接 `0x140434BE0`、setter `0x1404D2C00` 写入 player data
`+3504/+3508`，再给 ItemMall 等窗口发送事件 320。两个字段的具体币种名称尚未确认，
本地只发送零值，不使用官服金额。

本地 World 回复绑定既有鉴权角色会话；没有商品、交易和发货业务，不伪造购买成功或修改库存。

## 请求和空回复

| World 消息 | body（不含消息编号） | 当前行为 |
| --- | --- | --- |
| C7200 | u16、u16 字节长度字符串、u16 字节长度字符串 | 保留首字段的原始 u16，不为它命名业务含义；读取两条字符串后严格校验 EOF，不保存或回显字符串 |
| S33356 | u16 count，随后 count 个条目 | 本地只发送 count=0，表示尚无本地商城待领取物品 |

`ItemMallRequests.ParseReceivableList` 的 byte[] 重载接受不含消息编号的 body；
返回 `ItemMallReceivableRequest(Field)`。首字段不用于选择账号或更改本地身份。
`ItemMallPackets.EmptyReceivableList()` 返回含消息编号的四字节消息，
固定字节为 `4C 82 00 00`。本地没有商城发货业务，因此不产生领取条目或改动库存。
World handler 只在已有鉴权角色会话时处理该请求；不使用请求首字段或字符串选择账号，
日志只记录空列表消息编号。

S33356 非空条目读取器依次读取 `u32/u32/u16/string/u32/u16`。本轮未确认这些条目的完整业务语义，
不将官服实例、领取字符串或账号状态复制到本地。这个回复只覆盖待领取集合，不能代替商品目录或购买确认。

## 静态与抓包证据

- C7200：注册调用 `0x141196A97`，编号 word `0x141F5F210`，factory `0x141182120`；字段写入器 `0x140452100` 按 u16/string/string 顺序序列化。
- S33356：注册调用 `0x141197C60`，编号 word `0x141F5F278`，factory `0x141186C70`；读取器 `0x141193760` 先取 u16 count，分派 `0x14119EB00` 明确创建 `CNE_CW_ClientItemMallReceivableList` 事件。
- 官服采集 `work/captures/20261007/official-initialization-222611-609/` 的 World 流 2467 有五次 C7200（总长 8）与五次 S33356（总长 4），每个回复都经严格字段长度验证为 count=0；请求两条字符串也都为空。请求后、下一次同编号请求前均出现该空回复，中间存在其他消息，因此对应关系有重复时序证据，前端发送入口尚未完整闭合。
- PCAP SHA-256：`7255a9f7664229ba540ac77b5f375a7c9ea2886763311dda8200917512aa0217`。原始解密仅留在忽略的 work；公开记录不含密钥或身份数据。

原始 MCP 与安全交叉核对导出位于 `work/exports/18.0.1.58_21b311448cd9/alignment-gameplay-*`，
主要文件为 `alignment-gameplay-receivable-list-wire.json`、
`alignment-gameplay-short-world-codecs.json`、
`alignment-gameplay-mall-receivable-request-fields.json` 和 `alignment-gameplay-safe-deltas.json`。
初步分流与自动装备差异见 [官服操作对齐记录](../../../research/impact/official-gameplay-alignment-20261007.md)。

本轮新增原始证据位于同样本目录的 `mall-data-*` 和经恢复样本后复核的 `mall-open-*`：
`mall-data-restored-input-identity.json`、`mall-data-primary-catalog-reader-bridge.json`、
`mall-data-primary-catalog-state-store.json`、`mall-data-inner-catalog-readers-handlers.json`、
`mall-open-feature-vector-reader-body.json`、`mall-open-feature-vector-bridge-layout.json`、
`mall-open-button-state-and-event321-refresh.json`。
实际按钮绑定、能力键和特殊 class 分支另见 `mall-failure2-button-click-cap2.json`、
`mall-failure2-button-handler-event-binding.json`、`mall-failure2-main-mall-button-path.json`、
`mall-failure2-special-role-predicate.json`、`mall-failure2-special-role-copy-source.json`、
`mall-failure2-official-capability-safe-comparison.json`。

## 官服时序与排除项

本轮 World 流 2467 的四次主商城打开均依次发送 C7200、C1844、C54370、C33784、C27414，
之后收到 S33356（总长 4）、S38570（总长 6）、S48600（总长 10）。
另有一次独立 C1844 后收到 S48600。安全时序只保存时间、方向、编号与长度，见
`mall-data-safe-opening-sequences.json`；不保存账号、字符串、余额或原始明文。

主目录已在初始化期间缓存。本轮 93 个 World **S54475** 是通用大消息分片：
`u16 group / u16 stage / u32 byteLength / raw`。stage 0 清该 group 缓存，1 追加，
2 追加并完成；完成后从重组消息首 u16 读取真正的 World 消息编号并分派。
读取器 `0x141178870`、分派 `0x1411A38E0`、重组 `0x141086480`。
严格按 group 重组后得到 S362（总长 334852）与 S46230（总长 217822），
无缺起点、非法 stage、长度错误或未完成 group；仅输出编号及长度的证据为
`mall-data-world-fragment-inner-metadata.json`。
S362 的非空条目按该版读取器的字段宽度与字符串字节长度逐项跳读，恰好消费至 EOF，
末尾完成字节也确认为非零；安全布尔验证见 `mall-data-catalog-strict-safe-validation.json`，
不输出商品字符串、价格或官服目录内容。
本地空 S362 可直接发送，无需套大消息分片格式。S46230 的非空附加资料尚未实现。

**S47484 不是主商城目录。** 它的外层为 u32 长度加原始字节向量，内部 type 经
`0x14050B460` 分派：1 更新 RadarUI，2/3 更新 GrowthFundWnd，4..10 进入受 capability 165
门控的 PaybackWnd 路径。不能发一个 length=0 的 S47484 替代目录，因为内部消费者仍会读取 type。
证据为 `mall-data-directory-wire-reader.json`、`mall-data-directory-stream-parser.json`、
`mall-data-directory-stream-types.json`。

C33784 是带内部 type 的活动数据请求，不能仅按开窗时间归为商品目录。
C27414 的 u32 请求与 S38570 的 u32 状态有重复时序关联；后者经 `0x140416A90`
发送 **ConsumeFortuneBagWnd** 事件 1309，目标静态窗口名由 `0x1401DBFD0` 初始化，
已排除为主商城目录或主开窗必需回复。2026-10-11活动页核对确认该窗口对应英雄远征：
S38570的u32写窗口+1032，并在C52494再次查询时复用，属于缓存标量；不把它作余额
或主商城关闭门控。本轮研究没有新增服务端回复实现。
固定 518 字节的 C30651 也未作为商城目录或余额请求实现。

当前活动页增量：S13481为三类炼金奖励与许愿池配置；C52494 / S46458为独立
ConsumeFortuneBagWnd目录查询与六档状态；S56218为演出序列，S3391为远征暂存回复。
SkyFortuneBagWnd的共享S17886 / S51252仅在选择器61 / 62 / 63归入流星花园，
默认关闭页仅显示文本9401。Payback不属于英雄远征。具体当前样本地址、线宽度、
严格EOF、实包数量与尚未验证的事务见[商城活动取证](../../../implementation/items/item-mall-activities-capture-20261011.md)。

新版 `work/logs/20261008/local-server-004040-263.out.log` 中，06:40:18 只有初始化 C7200，
06:40:19 在 C15433 后自动发送一次 C54370 和 C33784，随后收到本地 S362 回复。
观察至 06:43:13，没有 C1844 或 C27414，也没有官服点击对应的整组查询。
**自动 C54370 及其目录回复不证明 UI 已打开。** 该版实机失败不能归因于缺 S38570 回复；
请求组尚未到达，证据支持继续处理更早的按钮门控。
安全记录为 `mall-failure2-safe-findings.json` 和 `mall-failure2-state38570-window-registration.json`。

`ItemMallProtocolTests` 使用完全合成的固定字节验证 u16 保留、UTF-8 字节长度、两条字符串完整消费、
每个前缀截断、虚报长度、尾随字节拒绝以及空回复的准确四字节布局。TCP 回归另加入本地场景建立后的
World C7200 → S33356 空集合断言。新增固定字节回归覆盖S34943的11项独立状态、零余额、
空目录末尾完成byte、严格余额/版本请求边界；TCP验证状态先于S8825/S55735，重复版本查询均完成。
该批已随 17 组 C# 及统一检查通过。追加能力键 2 后的服务端测试与完整检查也均通过，
记录分别为 `work/tmp/mall-capability2-tests.log` 和 `work/tmp/mall-capability2-check.log`。
本轮真实客户端另已确认空目录开窗；测试与开窗实测均不等于商品、余额显示、购买或发货已验证。
