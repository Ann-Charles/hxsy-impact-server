# 源神 RMI 台账、当前实现与 V15 差异

日期：2026-10-09。状态：当前请求与源码入口已核对；V15部分消费者调用链已确认，
完整源神移植和实机行为未完成。本次为审计与研究，没有修改业务代码、台账主文件或运行数据库。

## 样本与来源

| 样本 | 模块 / 基址 | SHA-256 |
| --- | --- | --- |
| 当前 Impact 18.0.1.58 | game.bin / 0x140000000 | 21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2 |
| V15参考端 | ZoneServer / 0x400000 | 363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f |

当前资料和字段仍依据规范 SQLite、[源神研究](../implementation/character/eidolon-system-20261008.md)与
[当前请求协议](../snapshots/20261016/protocols/eidolon-requests.md)。本次没有新增Impact IDA结论。
核对台账：`rmi-semantics.18.0.1.58.json`、`rmi-workbench.18.0.1.58.json`、
`rmi-progress-b22-20261009-v2`及`rmi-comparison-20261009/comparison-v11`原始注册与对照。
不同历史导出保留原位，不通过覆盖旧表改变进度。

V15先执行 `uv run --frozen task ida:check -- --port 13338`，成功后通过同一端点
核对模块与输入哈希。原始新结果在
`work/exports/v15-server_ff7e039fe330/eidolon-review-20261009/`，全部来自MCP。
经理函数反编译失败，改用同一MCP返回的完整汇编；未修改函数、类型或数据库。
`manager-asm.json`被MCP截断，未使用其不完整stdout作结论；
通过端点提供的`/output/`导出获取`manager-asm-full.json`并完整解析，
其中ToWork有72条、AddElf有827条指令。CallElf本批仅抽取调用链，不宣称完整算法已还原。
`idautils.Names()`未列出目标符号，因此通过同一MCP按精确符号解析地址；
不能把初次空检索结果解释为V15没有这些功能。

## 当前明确关联的请求及台账状态

所有下表身份均为Zone/C2S；ordinal与wire ID分开。

| wire ID | ordinal | 当前确认的关联 / body | 当前实际处理 | 核对时的注解 |
| ---: | ---: | --- | --- | --- |
| C21783 | 19 | 普通物品使用；类型70钥匙可走此入口 | 钥匙分支拒绝、不扣物；普通药水子集不代表源神可用 | 已注解，UseInventoryItem / partial |
| C13189 | 85 | 源神空间召唤/收起；u16队伍槽、u16操作 | 解析并回S1978，未调用Summon/Recall | 已注解，partial；仅解析/拒绝 |
| C57211 | 131 | 通用操作；洗炼窗口已见operation116；三u16、四u16集合、两u32集合 | 解析并回S1978；116分支未形成洗炼业务 | 已注解，partial；仅解析/拒绝 |
| C52390 | 133 | 洗炼窗口特定选择分支；一个u16 | 解析并回S1978；尚不能绑定任意候选确认 | 已注解，partial；仅解析/拒绝 |
| C12176 | 55 | 洗炼窗口条件性关闭链；空body | 解析并回S1978 | 已注解，partial；仅解析/拒绝 |
| C26951 | 94 | 通用关闭操作；一个u16，已见116 | 解析并回S1978 | 已注解，partial；仅解析/拒绝 |

首次审计时，五条请求已有注册与源码分派，但未进入语义注解与GM业务分类，
当时GM的`moduleId=eidolon`条目数为0。后续主台账负责人已合并登记；
2026-10-09文档校正复核时，这五条均已注解且GM分类条目数为5，C21783仍归普通物品使用。
登记遗漏已补齐，但补注解不代表拒绝占位已经变为成功接入。

五项当前登记如下。首次审计曾建议`handling=rejectOnly`，主台账实际采用`partial`，
并通过明确scope限定为解析/拒绝；下面记录实际值，不把历史建议视为已落入台账的状态。

| ordinal / wire | factory RVA | 注解名称 | wire / semantic | codec / handling / 实机 |
| --- | --- | --- | --- | --- |
| 85 / 13189 | 0x10b8e40 | EidolonSpaceOperation | confirmed / partial | true / partial / pending |
| 131 / 57211 | 0x10c2dc0 | GenericOperation（含源神洗炼116） | confirmed / partial | true / partial / pending |
| 133 / 52390 | 0x10c2f30 | GuardianWindowChoice | confirmed / partial | true / partial / pending |
| 55 / 12176 | 0x10bf4c0 | ConditionalWindowClose（源神洗炼关联） | confirmed / partial | true / partial / pending |
| 94 / 26951 | 0x10c9570 | GenericOperationClose（已见116） | confirmed / partial | true / partial / pending |

当前scope明确限定：严格解析、发本地S1978拒绝；不扣钥匙、不召唤、不改编队、不洗炼。
语义保留未确定枚举和通用消息其他用途，不能把全部C57211/C26951都归成源神专用协议。
证据引用本页、当前请求协议、`EidolonRequests.cs`与`ZoneSession.cs`。
本次文档校正只读取台账主文件，未修改业务代码或JSON。

## S回包目前是候选，不是已接通的源神同步

B22对照中存在以下候选；全部当前编号仍需通过Impact消费者闭合语义。

| V15通知 | V15 wire | 当前候选 wire | 对应状态 |
| --- | ---: | ---: | --- |
| ClientEnterNodeElfInfo | 361 | S54920 | business_candidate |
| ClientElfAdd | 358 | S62569 | sequence_candidate |
| ClientElfReturnOK | 359 | S36408 | sequence_candidate |
| ClientElfUpdateAttr | 356 | S2962 | sequence_candidate |
| ClientElfUpdateSkill | 357 | S58262 | sequence_candidate |
| ClientEnterNodeElfContainer | 386 | S4105 | sequence_candidate |
| ClientEnterElfReturn | 372 | S41166 | sequence_candidate |

S54920已有初始化空计数集合codec，但当前仍命名`InitialOpaqueCounters`，字段业务含义未知；
这不代表源神资料全量同步已实现。其余六项未查到源神成功生产者或对应codec。
S1978是共享失败通知，不能计成源神成功回包。
62029是技能ID，不是RMI编号；初始技能注册也不代表源神演员已生成。

## 当前服务端实际覆盖

核对`Program.cs`、`LocalServer.cs`、`ZoneSession.cs`与`EidolonStore.cs`：

- 内部业务原型存在：账号拥有列表、钥匙获得事务、角色四格编队、召唤占用、收起，
  洗炼候选/确认/取消以及续期/断线清理接口。
- Zone没有调用这些源神业务入口；五条请求统一失败，钥匙保持背包状态。
- `IEidolonGuardianRoller`默认未注入，BeginWash在扣物前返回UnsupportedGuardianPool。
- 初始等级1/星级1、60秒会话有效期是本地策略。续期/断线接口尚未挂入实际源神网络链。
- 没有源神场景演员、跟随/攻击、属性贡献、技能/合体联动、进化、正式洗炼随机池或成功同步。

所以应登记为“业务原型存在，网络拒绝占位”，不能登记为“源神功能已接入待实机”。
已有合成事务测试仅证明内部一致性，不证明V15等价或真实客户端可操作。

## V15新确认的处理链及差异

以下地址/RVA仅属于上表V15 ZoneServer样本。

| V15函数 | VA / RVA | 本批确认内容 |
| --- | --- | --- |
| ZoneServerElfWork::Execute | 0x73ec50 / 0x33ec50 | 连接/角色资格；请求操作范围0/1；查技能0xF24D；调用ToWork并走技能资格/计时相关虚调用 |
| CKFElfManager::ToWork | 0x478590 / 0x078590 | 校验角色、槽范围、槽对象和对象正值；work0→ToIdle，work1→CallElf，内部work3另走ToMix；更新当前宠物槽和InvokeEQPetBuff |
| CKFElfManager::CallElf | 0x477790 / 0x077790 | 调用链含节点禁止召唤检查、BornElfPet、RefreshEQPetAttr、SetElfStatus、SetEQPetEnchant、NotifyClient及BroadCastCommand |
| ZoneServerEudemonChoose::Execute | 0x744050 / 0x344050 | 空源神向量、角色EudemonLevel状态1及候选2..6限制；查资料后AddElf，成功更新角色EudemonLevel状态为2 |
| CKFElfManager::AddElf | 0x47c3f0 / 0x07c3f0 | 创建CKFElf/设置实例身份、UpdateSpell/GetMaxHP、临时宠物属性刷新、源神/银行容器、客户端通知、DBA命令、ItemDBO容器保存、协作技能/收藏buff联动 |
| ZoneServerEudemonEvolove::Execute | 0x743cf0 / 0x343cf0 | 角色资格后传bool与short，尾跳到EvoloveStar；进化经理的公式/扣物分支本批未展开 |
| ZoneServerEudemonBuffChange::Execute | 0x743980 / 0x343980 | 此入口只有连接/角色检查与角色类型虚调用，没有扣卷、生成候选或写守护逻辑 |

V15 ElfWork的技能查找常数0xF24D为62029，与Impact界面使用62029形成业务对照线索；
它不授权沿用旧消息编号、技能计时单位或虚表布局。
入口的+0x1B0/+0x1B8虚调用分别关联CheckInDownTime/PutInDownTime，复用
[V15战斗职责](../research/v15/v15-combat-server-authority.md)中已核对的同样本虚表身份，
本批确认实际读取62029定义后进行这些调用，并未重新推定冷却公式。
V15 ToWork的0/1语义已读清，但Impact C13189操作枚举仍需当前消费与实际状态对应，不能只因字段同形就直接映射。
V15 Choose里的SetEudemonLevel是角色方法，本批没有证明它就是“新源神等级2”或“星级2”，不得这样解释。

ToWork控制流伪代码（V15已确认；未命名字段保持原偏移）：

```text
if ch为空 or ch.byte102位0设置: return
if slot<0 or slot>=ch源神向量长度: return
elf=ch源神向量[slot]
if elf为空 or elf.dword20<=0: return
if work==0:
    ToIdle(ch, slot)
    if fromRide: return
    ch.word1DCC=FFFF
else if work==1:
    CallElf(ch,slot,call=true,die=false,territoryCheck=true,comboDownTime=!fromRide)
else if work==3 and elf.dword40!=3:
    ToMix(ch,slot,fromRide)
if !fromRide:
    ch.SetCurrentPetLoc(slot)
    ch.InvokeEQPetBuff()
```

网络ElfWork入口只允许0/1，内部work3不能当作当前C13189新增操作。
ToIdle、CallElf以及buff刷新子函数的完整成功/失败状态写回还需下一批展开。

| 功能 | 当前C# | 与V15本次确认链的差距 |
| --- | --- | --- |
| 获得 | SQLite拥有记录+原子扣钥匙，网络未调用 | 缺源神实例初始化、技能/HP、容器、通知、协作技能与收藏联动；V15类型70钥匙具体扣物链仍未读完 |
| 召唤/收起 | 保存会话占用或删除占用 | 缺节点资格、实际演员创建/状态、属性/效果、技能计时与广播 |
| 进化 | 未实现 | V15已有明确Execute→EvoloveStar入口；详细算法与Impact映射待补 |
| 洗炼 | 两阶段事务框架，真实候选源关闭 | V15真实洗炼消费者/池/概率尚未闭合，不能评价算法是否相同；BuffChange的名字不足以证明对应当前洗炼 |
| 存储架构 | 同一SQLite业务事务 | V15对象运行态并联动AgentDBA/容器保存；不同架构可以重建相同业务，当前原型却还缺消费与同步 |

V15的账号/角色共享方式、默认等级/星级、重复钥匙与进化扣物、洗炼取消/断线退款规则，
本批都没有足够消费者证据；不得把本地策略说成“已证明不同于V15”的规则。

按V15登记类名可检索Elf/Eudemon/Partner族：PC请求22项、PC通知36项，另有内部Mission接口10项。
这是按名称的家族候选统计，涵盖选择/进化、对话、收藏、皮肤、银行、源神屋、技能升级、背景、战斗等；
不能据此认定58项全都是当前已确认源神功能，更不能把57/69个顺序候选中的任一个当确定对应。

## 建议下一条完整链路

优先接C13189的召唤/收起子链：V15已有ElfWork→ToWork→ToIdle/CallElf消费者，
当前也有明确的按钮和请求body。补完旧端子状态机后，独立核对当前操作枚举、
源神身份/编队定位、状态回包与演员生命周期，再连接C#业务存储与共享场景、属性/效果及通知。
按请求→资格→状态/演员→成功通知→客户端消费收口，并只登记实际完成的子功能。

钥匙获得随后复用通用物品事务与旧端AddElf职责，补当前列表/容器/技能同步。
洗炼优先保留缺口，找到真实V15消费者及当前候选表/窗口语义再实现随机池；
旧功能的新字段适配不算新增功能，新旧对应未确认的条目仍标待判定。
