# 效果宏与 BuffCheck 公共接线（2026-10-11）

> 2026-10-11 宏语义对照纠正：下文原先把 V15 `ScreenMessage@8B9E2F` 记为1074，
> 完整汇编确认实际为1077（`8B5FA0 cmp eax,435h`）。旧1074是`SummonInEventArea ... normal`。
> 当前源码case1074仍按提示执行，这条参考依据存在编号冲突；本报告原有定向测试不构成该对应正确的证明。
> 详见[完整宏语义对照与冲突记录](../../research/v15/v15-impact-effect-macro-semantic-census-20261011.md)。本次只纠正证据，未修改或部署业务逻辑。

本批实现执行、事务和原生 TCP 出口。没有按道具或任务 ID 添加生产成功例外。

## 证据和版本边界

| 样本 | 模块 / SHA-256 |
| --- | --- |
| 当前 Impact 18.0.1.58 | game.bin / `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| 当前资源索引 | `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |
| V15 参考 | ZoneServer / `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` |
| V15 参考 | MissionServer / `b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b` |

通过规定 MCP 检查 13336、13338、13339 并核对实际模块/输入哈希。原始结果仅保存在
`work/exports/18.0.1.58_21b311448cd9/quest-effect-macros-buffcheck-20261011/`。
Zone 与当前身份以 `zone-identity.json`、`client-identity.json` 为准；Mission 为 `identity-names.json`。
同目录早期 `zone-identity-names.json` / `client-identity-names.json` 是失败作业遗留的 Mission 输出，不能作为端点身份证据。

已确认 V15 调用链：

- Zone `DecodeEffectCommand@0x8B46C0`，1077 分支 `0x8B9E2F` 把原 p1/p2 转为 Once `ScreenMessage p1 p2`，其余四输入没有发出；原记录1074有误，不能据此证明当前case1074的映射。
- `ScreenMessage.Init@0xB29BD0` 查非零文本索引并解析 duration；`CanExecute@0xB29B60` 限玩家，`Execute@0xB29D90` 发送旧样本 type12、duration 截断 WORD 的提示。这是当前实现的业务候选，旧包字段不直接复制。
- 1081 分支 `0x8B9FFE` 发出 Once `EffectNextID2Other p2 p1 p3 1 p4`：child、概率、时长、save、force-zero-level。`Execute@0xAF4940` 的 `0xAF4A00/0xAF4A0C` 交换旧 caster/target，`0xAF4A15` 可强制等级 0，`0xAF4A69` 调用 EffectToLife，初始 stack1。`RollBack@0xAF5D00` 空实现，子实例独立到期。
- Mission 实际注册 `0xF01370` 把五参数 `Event_If_BuffCheck` 绑定到 `Event_If_BuffCheckByStack@0x54C940`；`0x54C930` 空桩不能当作实现。本人 selector13 读取第一个匹配效果的实际层数，缺失按0比较；比较1/2/3/4分别是 >=、<=、==、!=。队伍 selector14 有独立人数语义，本批未实现。

已确认当前协议：Impact `S25526 reader@0x14113BC10` 按 U16、string、U16、U32 读取，最后 DWORD 非零时再读参数向量。
因此最后 DWORD 是向量长度，不能填 V15 文本索引。当前出口为 type12、规范库解析的文本、duration、空向量0。
当前 `C_Enchant.ini` 原63列、`C_Item.ini` 原69列和 `C_Spell.ini` 原87列复用既有 Catalog/字典与来源记录；本批没有新增已确认 SQL 字段语义或迁移。

## 公共实现

1. 效果1074编译为 typed Once 提示命令，从当前 `T_TextIndex_cn.ini` / `C_TextIndex.ini` 唯一原 client_id 解析文本。允许当前整数 WORD 时长；缺失、歧义、格式化参数和不合格文本明确拒绝。运行时准备世界动作，持久提交成功后进入公共 journal，只向精确目标玩家发送；失败不发送、不重复消费，不产生位移。
2. 效果1081复用公共概率、子图资格、caster/target incarnation、持续时间、独立终止和恢复链。没有按效果 ID 单独加宏结果。
3. BuffCheck编译为 `ScenePlayerBuffCondition`，资格限本人13、比较1..4、signed-short合法层数及尾参数0；完整闭包验证当前效果定义存在且唯一。共享场景从权威 KnownEnchants 观察；道具使用前从待提交效果提案的 ProposedKnownStates 观察，使同次实际子效果能成为条件输入。
4. 当前空命令标记 Buff 成为公共效果实例，复用添加、层数、期限、删除、持久化与重登，不把它当作一次成功假动作。GiveBuff 仍对其他未实现命令/条件/事件/周期保持完整资格门槛。
5. 场景 GiveBuff 持久化改为保存公共 Runtime 实际接受的 transitions，复用道具效果同事务写入器。实际层数、等级和绝对期限写入，不再每次保存请求的 stack1；恢复重建 Start 并抑制 Once，避免重登重播事件。

共享属性模块的新宏参数沿当前 decimal 数据流检查整数，再在既有 factory double 边界转换，修复本批编译遇到的类型不匹配。对应属性测试纳入已新增的被动渠道，不修改原生槽数量/条件隔离断言。

## 定向实测与覆盖口径

实际原生 TCP 验证：

- 当前32982 → S043 event422/423：无前置拒绝且不消费；三段真实 BuffCheck 分支、实际标记111966..111968、延迟汇聚111969并删除三段标记；重登不重放、自然到期按0观察。测试明确通过公共 Runtime 注入三个当前前置 Buff，**没有宣称它们的上游生产任务已接通**。
- 当前任务2727：仅注入已完成前置2726作为测试起点，完整当前任务脚本接取、奖励道具36180、真实读条/施用、黑屏、延迟 Ready、NPC13707交付、奖励及10385原子回收；没有替换任务/事件配置。
- 当前60115：公共 Runtime 三次叠层，实际结果及SQLite记录均为1/2/3，重登仍3，自然到期归0。
- 当前111316/111317的1081宏：实际当前宏输入在隔离夹具中验证交换 caster/target、继承等级、stack1和子实例到期。夹具隔离其他场景 Once，不能据此宣称对应道具完整任务通过。
- 当前45444/36251的1074宏：隔离其他当前条件/动作，验证原生加密 TCP type/text/duration/空向量、目标隔离、持久失败不发送和无位移；完整关联任务还受其他能力限制。
- 既有村医30300/3237、31128持续恢复、30181生成/死亡、3236完整场景事件链及Buff原子交付回收定向回归通过。

8组直接相关验证通过（新增链路、事件编译、效果生命周期、世界效果TCP、既有自身道具、任务场景、Buff回收、共享属性）。服务端/测试/资料工具私有构建0警告0错误，15个修改服务端文件 reuse 检查通过。未运行全量check、全量测试或历史审计。
复测命令登记 `uv run --frozen task server:quest:effects:check`（7组任务/效果链）；属性共享集成单独使用 Program 中的属性 factory 定向组。

当前规范库全部212种自身1076道具重新扫描：**定义完整资格6→21（9.91%），生成器预检3→9（4.25%）**。
这是两个静态资格指标，不能作为实际可玩接通率；原始报告 `final-audit.json` 标记 `QualificationOnly=true`。
生成器预检9种为30181、30300、30570、31128、31466、31467、32917、32982、36180；其中仍可能存在真实任务上游前置或当前开放等级限制。
例如30570的前置45017仍有2072/7001宏缺口；31466/31467关联任务8091当前配置等级999，不宣称实际开放。

## 剩余公共能力

1070 SummonMonsterEX仍是主要效果宏缺口，另外1913、1077、2131、2081、1078、7002等仍未全部实现。
当前文本40340、40349、40490在两类规范文本源中均缺失，1074关联闭包明确拒绝，不伪造文本。
队伍BuffCheck、五参数GiveBuff、ShowMessage、PlayEffect、其他过场语法、生成器玩家上下文仍按完整闭包诊断。
后续需要补真实生产者和剩余事件消费者；本批不能把21个资格定义或原118种生命周期分类宣布为完整验收。

## 运行更新

12:58核对实际运行指针已由前批PID7996更新为物品模块PID31764及其哈希，停止前再次核对进程命令行，没有按旧PID重复停服。
停止后通过SQLite backup保存 `work/runtime/sqlite/backups/impact-before-quest-macros-buffcheck-20261011-125843.db`。
运行使用本批已验证私有构建快照，后续并行源码改动不自动混入该DLL：

- 新PID32472，DLL `work/runtime/server/d592c960772942758a7931d125dd180a/Impact.Server.dll`。
- SHA-256 `F29254CFD04C1D39BA28ED4DFD1DA1B587D783B39C745B2235B784DE017CDB24`，与定向测试使用的Server DLL一致。
- 日志 `work/logs/20261011/local-server-125843-138.out.log`，stderr为空。
- 12:58:55场景预热完成；6545/6546/6547/6548监听归属PID32472，6545/health返回ready，业务schema20未更改。

中途构建曾与运行中的测试DLL发生锁冲突，待测试退出后干净构建通过；后续共享GM源码正在修改时出现独立语法错误，未重新编译或打入运行快照。
最后属性测试源码调整通过 `BuildProjectReferences=false` 链接同一已验证Server DLL，属性与任务Buff回收定向组均通过。
实机界面仍待用户重登复测，不把自动TCP链验证描述为人工通关。
