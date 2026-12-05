# 当前自身技能登记 S41655 与等级更新 S61419

2026-10-11。当前 Impact `18.0.1.58`，模块 `game.bin`，ImageBase `0x140000000`。
SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；
资源索引 SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
分析前 `uv run --frozen task ida:check` 成功，核对实际 MCP13336 模块与输入哈希。

## 已确认：当前注册、宽度与消费者

Zone ordinal437 / wire41655；工厂 `0x1410DCC80`（RVA `0x10DCC80`）。
注册入口 `0x14114B8A0`，注册调用 `0x1411517CF`，ID写入 `0x1411517D9`，
ID全局 `0x141F5EA9C`；描述器 vtable `0x14158BAB0` / ctor `0x14109F860`。
冻结注册表 `work/exports/18.0.1.58_21b311448cd9/rmi-function-map.json` SHA-256
`ddca9bbb72e143d8ae63eebdca81b0bf5c079d0629889d1a9d5374aa97b27c40`。

包 vtable `0x141572F58`；reader thunk `0x14113331C` → `0x141133330`，
writer thunk `0x14115EFB4` → `0x14115EFD0`。字段按下表顺序序列化，小端；
消息ID另占2字节，完整包12字节。对象+38的内存对齐空洞不进入网络。

| 消息体偏移 | 对象偏移 | 宽度 | 名称 | 证据范围 |
| --- | --- | --- | --- | --- |
| 0 | 32 | u16 | LearnedKey | 自身已学技能表的键 |
| 2 | 34 | u16 | DefinitionId | C_Spell定义查找、UI刷新所用ID |
| 4 | 36 | u16 | RawValue | 自身技能值表写入的原始WORD；完整推进语义未确认 |
| 6 | 40 | u32 | Field40 | reader确认宽度；当前登记消费者未读取，语义未知 |

callback `0x14116E140` 使用 `xmmword_141F5E000` 低qword的 bridge slot136。
`0x140314FB0` 创建该 bridge，ctor `0x140435530` 装入 vtable `0x1414C69C0`，
slot136地址 `0x1414C6A48` 指向消费者 `0x140435950`。
消费者取得自身 SelfData，按对象+32查找/插入 SelfData+3768，
按对象+34查询技能资料，按对象+36写入 SelfData+3808。
随后刷新 `SkillMainWnd`、`SkillNormalWnd`、`SkillHeroWnd`、`FunctionMenu` 等窗口。
此包无actor字段，只发给所属角色连接；不能向观察者广播以代替自身登记。

MCP原始记录：`work/exports/18.0.1.58_21b311448cd9/level-skill-grant-20261011/`，
其中 `skill-notification-a.json` 保存消费者；`work/logs/20261011/level-skill-ida-read*.log`
保存读取日志。以上地址仅适用此哈希，均由规定的MCP读取。

## 候选业务与实现

`ClientSkillCatalog.GetLevelAbilities` 从只读当前资料库按原始职业mask、类型2、
主武学习等级不超过持久化等级选取普通技能，延续已有 `0x20` / `0x2000000000` 分流。
普通登记采用 `LearnedKey=DefinitionId=原始SkillId`、`RawValue=角色等级`、`Field40=0`。
基础技能等级等于角色等级是本轮用户明确指定规则，适用现有普通成长1..100；
等级门槛及定义来自 Impact；flag0x20业务分流仍为候选。公共跳跃/功能登记保留观察值1。
它不实现技能升阶、副武、类型18或特殊转换技能的独立学习条件。

V15仅作业务参考：ZoneServer SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，
`CCharacter::DoSkillLevelUp@0x9DA120` → `SetSpellLevel@0x5F4FE0`。
本轮未新增V15分析，沿用已有记录；没有用V15消息ID/布局替代当前协议。

共享成长提交成功后，`ZoneSession` 在会话操作锁内更新已学映射，
把缺失或零值的新技能放入 `PlayerProgressCommit.NewAbilities`，
把已登记但基础等级有变化的技能放入 `UpdatedAbilities`。服务端映射在发送前同步，
额外公式等级仍由既有 global/group14/kind0 属性通道提供，不写进基础值重复相加。
GM、任务和怪物经验复用 `PlayerProgressPublisher`，发送升级/属性后再发送S41655，
再通过S61419批量更新旧技能，最后发送绝对经验。失败事务不授予；发送失败不重做已提交奖励。
重新入场通过S4480按持久化等级重建普通登记，不重发带装备尾的全量初始化来刷新在线技能。

当前资料例：源核炮 mask1048576 的52335「寒霜冰枪」主武等级4；
双手斧 mask4 的51503「翔空斩」主武等级4。实现没有按这两个ID设成功例外。

## 验证与实机边界

定向入口 `uv run --frozen task server:skill-level:check`。
覆盖原始宽度、职业/旗标/等级隔离、真实资料3→4级经验升级、原子回滚、
重复通知隔离、服务器施法资格、S4480重连、GM多级升级及直接受影响的任务/怪物链。
日志 `work/logs/20261011/level-skill-check.log`；只编译服务器和测试项目，未运行全量检查。
客户端真实技能面板显示及拖入快捷栏仍待实机观察，TCP验证不表示全部技能效果已实现。

## 2026-10-11：已学技能基础等级批量更新

MCP13336本轮再次核对相同game.bin、SHA-256与ImageBase。
Zone ordinal738 / wire61419，工厂 `0x1410F6590` / RVA `0x10F6590`，
注册调用 `0x14115587A`、ID写入 `0x141155884`、ID全局 `0x141F5EAD8`，
描述器vtable `0x14158CD80` / ctor `0x1410A38B0`。这是与S41655不同的当前注册项。
序列化接口vtable `0x141573B60`，decode thunk `0x14114321C` → `0x141143230`。
reader先读一个u16计数，再逐对读 `u16 learnedKey + u16 rawValue`，分别放入对象+32/+56的两个WORD向量；
客户端按有符号正计数循环，因此服务端限制非空计数不超过32767。线上是交错键/值，不是两个分离数组。

callback `0x14116ECD0` → `xmmword_141F5E000`低qword的bridge slot168，
vtable `0x1414C69C0`、slot地址 `0x1414C6A68` → consumer `0x140439570`。
consumer通过 `0x1403E2310` 取得当前自身资料，匹配SelfData+3808已有键，只更新对应WORD值，
最后发送SkillMainWnd刷新1004；没有S41655中新技能提示/声音调用。
因此新技能先S41655登记，已学技能等级变化只发一包S61419，不向观察者广播。
当前技能面板 `0x140C95C50` 与公式入口 `0x1407E14F0` 均读取这份登记值及独立附加等级。
本轮没有修改附加等级、伤害公式或原始字段语义，也不新增一套战斗等级来源。

原始MCP证据 `work/exports/18.0.1.58_21b311448cd9/skill-base-level-20261011/`。
`skill-values-decode-body.json`、`skill-value-consumer.json`、`skill-values-callbacks.json`
及`identity.json`保存原始输出。部分reader/writer文件名是定位时名称；以本节最终调用链为准。
验证新增2/4/100级基础值、已有技能整批同步、GM降级与施法门槛隔离，
角色4级的已学主武技能与当前公式键均为4，公共功能登记仍为1。
真实TCP二级成长施法验证公式键随角色等级变化，额外修正的WORD/有符号选行算法保持既有测试契约。
