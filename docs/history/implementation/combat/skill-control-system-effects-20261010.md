# 控制宏生成的系统子效果与当前 buff 缓存（2026-10-10）

本轮继续全技能/战斗/buff 修复。新结论改变2055完整控制链的接入方向：
V15 的 AntiStun 子效果来自启动时生成的系统定义，不能靠补一行当前 C_Enchant 解决。
当前系统效果身份和其抗连续控制消费仍未闭合；未把这段研究计作小兔子冻结链完成。

## 后续本人任务控制接入

后续复核已纠正生成布局，并确认即时发布和全量Buff同步都过滤该隐藏实例。
本人任务链保留服务端类型化生成状态、独立寿命和资格，已通过真实3236根2 TCP领取/剧情/交付；
旧版ID不需要映射到当前线包，其他对象资格与数值免疫语义仍未完成。
此前“必须先取得当前系统ID”的阻断结论在该范围内撤销，见
[完整控制本人接入与证据](../quests/quest-full-control-self-system-effects-20261010.md)。

## 样本、端点与来源

当前 Impact 18.0.1.58，模块 `game.bin`，base `0x140000000`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，
IDA MCP `http://127.0.0.1:13336/mcp`。
V15 参考模块 `ZoneServer`，base `0x400000`，SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，
独立 MCP `http://127.0.0.1:13338/mcp`。
两个端点均先执行规定的 `ida:check`；新查询逐项断言实际模块和完整输入哈希。
以下地址严格按对应样本归属，V15 仅为业务算法候选参考。

规范库仍为 `work/runtime/sqlite/impact_client_18_0_1_58.db`，用 SQLite `mode=ro` 审计来源和字段字典。
当前 C_Enchant V.3/63 SHA-256
`a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4`；
C_Parameter V.1/3 SHA-256
`d9dbcb6ee6a39fc888d191c113b9da02a8942288fa6af455abf2ef84ef8fd831`。
当前两表都没有 client_key=18 的行；这是静态来源的有限结论，不是当前系统效果不存在的证明。

## 已确认：V15 的生成链

`DecodeEffectCommand@0x8B46C0` 在2055的 p1/p2/p3 都非零时，
于 `0x8C30B4` 判定前两项计数2；`0x8C30CF` 给候选定义追加 repeat 禁止位0x200。
`0x8C30DE` 从静态符号 `CEffectFactory::AntiStunID` 读取子 ID，
把 `EffectNextID <id> 100 120 0 0;` 写入 Start stream；
随后写 `StateNoDodge;`。原定向汇编已证明此分支在 p3=0 时不执行。

静态符号位于 **V15** `0xF07A18`，当前 IDA 样本 DWORD=18。
它的另一个引用 `0x8CA633` 属于
`CSpellDBO::AddSystemEffectData@0x8C64A0`，而非 C_Parameter 读取。
该工厂新建定义，写入 ID、kind=1、flags=0x20、独立显示flags=2、WORD `+0x302`=2（语义未知），
然后在 `0x8CA667` 以文字 `AttrAntiStunRate 50` 调用 `ParseEffectCommands@0x8CA68F`，
输出容器为该样本 effect_data `+0x20`，并将定义插入系统效果索引。
这些是V15生成布局，不能复制成当前客户端对象偏移、当前客户端 ID 或当前静态表行。
该容器的实际统计/阶段消费需要继续追，未凭其偏移命名阶段。

伪代码：

```text
startup:
    create generated system effect under sample-local AntiStunID
    attach parsed AttrAntiStunRate(50) command and system metadata
    index generated definition separately from imported enchant rows
compile 2055 when p1 && p2 && p3:
    add candidate parent no-repeat policy
    append Start EffectNextID(AntiStunID, probability100, duration120, same participants)
    append StateNoDodge
```

**不能将 `50` 直接实现为已确认的减免率：**
`CEC_AttrAntiStunRate::Init@0xAC7C80` 以 strtol 读取参数，保留为 WORD，并以非零判定 Init 成功。
`CanExecute@0xAC7B70` 要求有效 arg0、目标/施法者、未死亡和非空效果实例；
另外限定双方均为样本类型7，或目标为样本类型11且其分类WORD为4/11。
这些旧类型号需要当前业务类别映射，不把所有 Biology 或所有玩家混合目标自动判合格。
`Execute@0xAC7C30` 实际只有 `mov eax,1; ret`，
`Rollback@0xAC7C40` 为 `rep ret`。故此处没有直接修改属性/计数的实现；
是否由其他属性汇总、系统类型索引或效果存在性消费者应用，仍待定位。
不能因 Execute 返回true就宣布抗连续眩晕数值已生效，也不能因此删除该系统效果。

`Generate@0x4702A0` 分配0x18字节对象，绑定 vtable `0x113BE90` 并调用 Init。
此 vtable 保留上述 CanExecute/Execute/Rollback，Passive 使用通用 `0x465600`。
RTTI `0x113BE50` 的本次直接引用只有vtable；这是有限交叉引用，不证明无间接消费者。

## 已确认：当前 buff 缓存并不要求静态定义存在

复用同版 bridge `0x1403EB810` 的完整原件：wire对象WORD `+58/+60` 分别传
`0x1404CC4F0` 的 a6/a8；a5为层数，a9为sourceKey，a7显式传-1。
后者先按 singleton vslot864 查 C_Enchant。
模板不存在时仍跳到 LABEL_78，构造并存入缓存记录：effectId、duration、stack、
Field58、a7、Field60、sourceKey依次保存。**这证明缓存保存路径可以接受无静态模板的正ID，
不证明任意ID的系统语义、图标表现或服务端合法来源。**

树节点布局中的时长/时间缓存 DWORD `+32`、stack WORD `+36`、Field58 WORD `+38`、
a7 DWORD `+40`、Field60 WORD `+44`、sourceKey DWORD `+48` 可按当前写入链继续追消费者。
两个辅助WORD仍保留中性名字；本轮只确认其存储，不把它们猜成等级/周期/剩余次数。
当前正ID模板不存在时，bridge 的后续模板视觉消费也会跳过；不能因缓存成功就称视觉验收完成。

## 后续复核：图标与缓存查询的真实消费者

同版13336 MCP再次检查及完整输入哈希核对通过。`BuffWnd@0x1407481B0`
完整函数636行中，图标流程查询模板，按kind/隐藏flags/组合显示规则筛选。
节点WORD `+36` 以signed16读作层数，<=1时清角标，其余调用数值格式器。
sourceKey DWORD `+48` 保存到图标组件QWORD `+520`，没有把它用作角标数值。
时间缓存 DWORD `+32` 则供倒计时/临近过期表现使用；该检查未发现两个辅助WORD的直接图标消费。

真实缓存查询接口为 `0x1404CD420(a1,effectId,group)`：先按group查外层map，
再按效果ID查内层map，返回节点 `+32` 的数据指针。
因此返回数据内的层数在 WORD `+4`，Field58在 WORD `+6`，Field60在 WORD `+12`，
sourceKey在 DWORD `+16`。本轮对23个直接调用函数各保存调用后的有限窗口：
技能可用条件 `0x1403C1AE0` 读取 `+4` 判断/累加层数，
`0x1404CAA30`、`0x1403DB050` 也消费层数；
`0x1403ECA00`、`0x1404CFAD0` 等只判断效果存在性。
倒计时调用者 `0x140AA38B0/0x140AA3F60/0x140C948D0` 消费返回数据开头的时间值。
这些局部窗口没有将 `+6/+12` 消费成等级、周期或次数，仍不足以给辅助字段命名。
该接口按ID返回同组匹配记录，不按sourceKey遍历所有来源；
多来源聚合语义需要独立保留，不能因为接口返回一条记录就将它解释成全部来源的层数总和。

另外确认此前可能的tooltip入口 `0x1407E0D80/0x1407E2670/0x1407E5640`
查询的是 C_Spell vslot832，来自 `0x1407E9000` 的不同提示类型，
并非本次buff辅助字段的消费者；未据其临时技能记录给buff字段命名。
直接扫描 BuffWnd 周边和缓存getter周边指定WORD位移只是有限定位，空结果不证明无间接/打包读取。

本次新原件仍在当前 `skill-general-20261009/`：
`buff-tooltip-related-callers.json`、`buff-description-dispatch-locator.json`、
`buff-icon-cache-copy.json`、`buff-cached-word-icon-use.json`、`buff-word-reader-scan.json`、
`buff-auxiliary-word-getters.json`、`buff-record-query-functions.json`、
`buff-record-query-consumers.json`、`buff-record-usage-after-query.json`。
过滤脚本使用函数作用域并去显示tag；检查isError/stderr和MCP metadata，未发生全局截断。
所有调用后窗口明确为局部页，不计作23个函数全部控制流还原。
本次继续仅补研究证据和文档，未修改运行代码/真实账号库，未编译、全量检查或部署。

## 边界与下一实现方向

同日后续已找到真实buff悬停 `1407499B0` 的多来源记录向量，并确认普通group0的
Field58用于C_SpellFormula、Field60用于周期覆盖/模板回退。此前图标和单记录getter的有限空结果
不再作为这两字段尚无消费者的依据。已接入候选实例绑定器，仍保留独立来源资格与正式root缺口，见
[普通buff悬停字段](skill-buff-hover-metadata-20261010.md)。

当前程序来源只读 C_Enchant；系统定义需要独立、明确的生成规则/当前身份绑定，
保留 Start 子效果的随机、等级、生命期、执行顺序、资格和父级重复策略。
不能伪造63列资料、将V15 ID18写进规范库或以18对当前客户端发布成功通知。
当前2164仍不能借这次系统定义发现命名为 Sleep/Freeze；同日后续规范库审核已取得“目标属性变更”候选映射，
并确认独立S36517属性覆写通知。后续已接入显式稳定基线/独占槽位资格下的候选施加、刷新、重叠/撤销、
属性伤害适配和原生当前状态发布；官方阶段/重叠算法、正式会话资格与完整AntiStun仍未完成，见
[2164资料与当前属性通知](../../snapshots/20261016/protocols/actor-attribute-override.18.0.1.58.md)。
先追当前系统身份及保存后的消费，再补系统定义 provider 和2055完整 Start 图。

本轮伤害字段复核也保留缺口：当前原57/58/61/62仍无直接语义证明。
对 `0x14079EDF0/0x1407E3060` 的完整函数指令仅做指定位移匹配；前者0命中，
后者唯一 `+0x208` 命中属于UI组件索引，不属于 Spell 字段读取。
这不是全客户端不存在消费者的结论；不据此交换伤害列。

## 原件与查询质量

当前原件位于 `work/exports/18.0.1.58_21b311448cd9/skill-general-20261009/`：
`skill-control-system-current-source-audit.json`、`skill-word-description-consumers.json`、
`skill-word-description-consumers-mcp-output.json`、`skill-word-description-fields-corrected.json`、
`buff-auxiliary-word-storage-signature.json`、`buff-auxiliary-word-storage-corrected.json`。
首次 description 输出发生全局截断，已按其 metadata 从同一13336 `/output/` URL 保存完整导出。
普通 tooltip 函数只打印首450/1427行，明确局部页，不用该页证明后部无字段消费。
初次 auxiliary-word/指令筛选采用顶层变量与生成器，出现不可靠空输出；已改函数作用域并去掉显示tag复核，
仅 corrected 结果用于匹配计数与字段存储结论。

V15 原件在 `work/exports/v15-server_ff7e039fe330/skill-effects-20261010/`：
`antistun-parameter-source.json`、`antistun-static-origin.json`、
`antistun-system-construction-runtime.json`、`antistun-stat-consumer.json`、
`antistun-attribute-stat-readers.json`、`antistun-generator-attribute-index.json`。
`antistun-system-effect-details.json` 中0x8C9890不是正确工厂入口，且工厂本身反编译只返回一行；
相关语义以 `0x8CA633` 所属函数核对和完整指定窗口汇编为准，未将一行反编译当成成功函数还原。
其他本轮有效输出均核验 isError/stderr/metadata，无MCP全局截断。

本轮只新增/修正文档和原始研究证据；未修改运行代码，未启动编译或测试，
未运行全量检查、未部署/重启或修改真实账号库。持续目标保持全部技能、战斗与buff验收，尚未完成。
