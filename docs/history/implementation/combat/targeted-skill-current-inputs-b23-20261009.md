# 当前目标技能的公式输入与动作映射（B23）

本轮已确认 Impact `.58` 的技能系数、等级公式行、动作与自身施法通知消费。
这些映射是通用施法流程的输入，不等于已完成所有职业或完整技能家族。

Impact `game.bin` SHA-256 为
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，
模块基址 `0x140000000`；资源索引 SHA-256 为
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
IDA 只经 `http://127.0.0.1:13336/mcp`，检查连接和实际模块/完整输入哈希后查询。
V15 伤害/施法算法仍是独立候选业务策略，地址不能替代当前协议证据。

## 已确认：当前资料与伤害输入

当前规范库 `C_Spell.ini` 是 V.16、87列，表 SHA-256
`aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`。
`C_SpellFormula.ini` 是 V.4、22列，表 SHA-256
`8147472d8618b78e6ed386c9137e53607fea5c9fe0757e74ec2ee7d28c856bdc`。
读取原始 client key；不使用自增行号作为等级或技能 ID。

当前 `0x1407B0240` 的实际汇编证明：技能原56列低16位乘攻击输入再乘 `.01`，
原59列乘所选 Formula 记录 `+4` 再乘 `.01`，合并后还有表现修正。
原55列 DWORD 是当前属性选择输入；原57/58/60/61/62列保留当前字段宽度，
命中、暴击、波动与属性加成的业务名独立标为 V15 候选。
Hex-Rays 隐藏了第五个栈参数和部分 float 数据流，以上采信实际指令。

`GameData` 构造 `0x1411AA380 → 0x1411AC9F0` 将 Formula 子表放在 singleton `+7800`；
`0x1411D81E0 → 0x14125D830 → 0x14125D250` 将原1列写记录 `+0`，
原2列写 `+4`。getter `0x1411E27F0` 通过 singleton `+7856` 按真实 key 查询。
因此公式行1的 OnceDamage=36、行2=42，不是从表名猜出。

`0x1407A0153` 与 `0x1407E3AE3` 传入描述用记录的 WORD `+28`
作为 Formula key、DWORD `+36` 作为攻击输入；不能仅凭该临时记录判定其所属角色对象。
2026-10-10 经同版 MCP 追构造链纠正：`0x1407E0FE0 → 0x1404F3B50/0x1404F18A0`
属于 Partner 分支，`0x1403C7E90` 取源神槽，`0x1404F0E60` 构造器查询
PartnerData / PartnerGrowData。此前将其写成“正常自身 master”错误。
普通自身 kind2/18 的当前链为 `0x1407E14F0`：SelfData `+3808` 技能登记表 WORD `+28`
加 SelfData DWORD `+2196`、group14 和 kind0 修正，先 WORD 回绕再按 signed16 最低1，
最后交 `0x1407E3060` 查询 Formula。登记不存在时的角色等级回退仅属于客户端展示；
服务端不能据此授予未学习技能。已接入范围和证据见
[普通自身登记值与公式选行](all-profession-skill-combat-repair-20261010.md#本批纠正并接入普通自身登记值与公式选行)。

| 当前技能 | 原4列动作 | 原56列 | 原59列 | 原60列 | 原38列基础冷却 |
| --- | --- | --- | --- | --- | --- |
| 51501 狂斩 | 2029 | 105 | 105 | 10 | 20 |
| 51502 横扫斩 | 2030 | 175 | 175 | 10 | 35 |

两个技能原35/36/37列均为0；原63列效果分别为51501/51502，原75列冷却键同技能 ID。
当前表只提供这些输入；范围、怒气、武器资格、效果和调度仍由业务处理器完成。

## 已确认：四种体型实际资源

规范库已导入同版本 `char/g.kfm`、`char/b.kfm`、`char/l.kfm`、`char/s.kfm`。
每种模型都实际登记2029/2030，并在当前 Motion 资料中存在对应 timeline。
2029 的 `hit` 秒值为 g/b=.78、l=.078、s=.687，`end`=1.5。
2030 的主要 `hit` 约1.518秒、`end`约2.2秒，并存在 `_hit1/_hit2`；
不能把这些名字自动当作所有职业的多段伤害切片。
当前时间资源如何换算 V15 事件仍是明确适配策略，不能复制普攻的预算公式。

独立输入短检通过：
`work/logs/20261009/skill-input-b23-check.log`。
规范库导入前后独立验证通过，既有8个模型原件、资料表及来源保持；新增4个模型。
验证原件见 `player-melee-chain-20261009/canonical-model-before.json` 与 `canonical-model-after.json`。

## 已确认：自身开始、动作和冷却消费

自有官服 stream2477 中51501/51502各8组 S40994/S16863：开始没有预施法条；
动作携带非零目标、技能2029/2030选择器及正的 UI 冷却 tick。
脱敏提取文件 `official-skill-start-action-safe.json` 不含账号或令牌。
JSONL SHA-256 `ce2abe42db3bed5ce976f013470ece61ea801caa0baf9cb23f5e0a540ab7b777`。

S40994 reader `0x14113DFD0`，桥 `0x140437D50 → 0x140475E20`。
该技能范围由`140475E20`调用自身wrapper vslot208 `0x140477C90`，该槽不消费Field40；
bridge `140437D50`返回前另通过组件vslot416清短技能等待位。
因此本地这条具体路径将未消费的Field40显式设0，不能复制官服不透明数值或泛化所有技能。
B28复核更正此前把slot208命名为“清pending action”的表述；失败分支的UI54消费见
[鼠标与技能失败界面](hostile-hover-and-skill-refusal-ui-b28-20261009.md)。

S16863 reader `0x14113DC80`，桥 `0x140436E50 → 0x140473880 → 0x1404D8380`。
它从当前 own actor 取得施法者，传入非零目标与实际动作选择器。
`0x14054C3A0 → 0x140C42DD0` 将显式正 tick 乘 `.1` 秒并刷新技能 WORD `+616` 冷却键；
传0会改走默认公式，不是清冷却。
通用 codec 位于 `Protocol/SkillCastPackets.cs`；跳跃 codec 的原有资格保持独立。

S8941 的目标在源之前，签名伤害值与 flags 只负责表现；HP 由 S53742 实际增量独立同步。
当前通用结果 codec `SkillResultPackets` 已保留字段52及末两字节的显式输入，
不能将它们未经资格判定自动当作成功标志。

## 待验证与后续链路

本报告提供当前字段映射；B23后续已接入51501狂斩的实际装备与 learned master 最终攻击、
独立冷却及动作门控、hit调度、HP/仇恨/死亡提交、怒气计时与四档效果、空子效果资格和关联通知。
完整业务接入范围见[四条请求链路](four-request-chain-b23-20261009.md)，
V15算法与当前效果映射见[效果与怒气适配](player-skill-effects-fury-adaptation-b23-20261009.md)。
51502 的范围筛选不能只命中所选单体后宣称完成；未映射特殊机制保持独立缺口。
实机验收仍待执行，不以 codec 或纯计算器存在计成功业务。

原始 MCP job/response、完整汇编/反编译和只读 DB 提取位于
`work/exports/18.0.1.58_21b311448cd9/targeted-skill-chain-b23-20261009/`。
主要 phase 为 `tooltip-player-master-inputs`、`tooltip-live-player-input`、
`tooltip-input-callers`、Formula getter/load 和 current start/action consumer。
