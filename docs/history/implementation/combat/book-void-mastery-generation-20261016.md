# 虚空的极意：生成条件、权重与公共资格边界

2026-10-16。续接[法书基础幽能链](book-void-public-chain-20261016.md)。本轮确认当前客户端的50点生成说明，并查清V15五槽参数的实际内容；**当前Impact的极意进入条件、替换阶段和概率仍未恢复，未开放极意生成**。已补公共生成资料校验和缺失效果诊断。未更新、停止、重启或复制服务端，未写业务PG或规范SQLite。

## 样本与取证范围

| 样本 | 模块 / imagebase | SHA-256 | 本轮实际MCP |
| --- | --- | --- | --- |
| Impact18.0.1.58 | game.bin / `140000000` | `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` | `192.168.1.9:13336/mcp` |
| V15参考 | ZoneServer ELF64 / `400000` | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` | `192.168.1.9:13338/mcp` |

两端均先执行`ida:check`（V15带`--port 13338`），再从同端点核模块、完整输入哈希和基址。原始job、JSON、完整失败输出和构建日志在`work/exports/book-void-mastery-20261016/`。未使用其他IDA会话或UI绕过MCP。V15 `9C49A0`、`AA0C40`、`AA0090`反编译失败后分别读取完整汇编，失败原文保留；后两者没有提供当前附加效果执行阶段的证明。探索性字段偏移搜索有分页上限，不能用作不存在消费者的证明。

规范资料仍为`work/runtime/sqlite/impact_client_18_0_1_58.db`，只读连接。先核source_tables/source_layouts/field_dictionary/source_payloads，再按原始client_key查询。dataset的game哈希同上，索引SHA-256为`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。

| 当前来源 | SHA-256 |
| --- | --- |
| C_Spell.ini（V.16/87列） | `aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04` |
| C_Enchant.ini（V.3/63列） | `a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4` |
| C_Parameter.ini | `d9dbcb6ee6a39fc888d191c113b9da02a8942288fa6af455abf2ef84ef8fd831` |
| C_TextIndex.ini | `d360d973d9d1dd82512c0a2941a4ab2ac0ab56183faa7028d28f55cbfe3fa45b` |
| T_TextIndex_cn.ini | `7e41c82b67312bb3c1323c51c3745748c961cdba2f8f6d32ed43b514978dfef6` |
| C_WeaponSkill.ini | `c223fa182b073cda37f437454981a7bad335c973a216673cb0bbc87a658aa122` |

来源元数据见`source-metadata.json`及`threshold-and-extra-root-evidence.json`。没有新确认未知字段语义，不改语义列、字典或导入；原66..68继续保留原序号。

## 当前Impact可以确认的条件

当前TextIndex原始key5812明确说明“幽能达到50时产生一个虚空咒术”，并列出缚影箭、吸魂术、血之印、魔之印、烈焰冲击、再生真言、梦魇图腾作为积累来源。`14097A240`通过资源接口虚表+896取key5812，填入当前幽能。此前仅列V15候选的50点阈值，现在有当前客户端文字证据；该说明仍不证明服务端的溢出、概率或所有变体规则。

当前客户端的已读链为`S37227 reader → 14041E5D0 → event1080 → 14097A020 → 14097A240`：显示服务端提供的幽能与技能vector；`1403DB112..157`以vector末项替换selector3解放请求。已读路径没有给出服务端极意生成权重。协议顺序和本轮不变的线格式见[当前协议](../../../protocols/book-void.18.0.1.58.md)。

当前C_Spell的52018..52022，87列除原始ID外完全相同：selector3、mask64、kind2、自身target1、bit37、动作2068、组52018、主根52018、原66..68为`52021 / 100 / 100`。这能识别一个同组领域族，不能推出五份抽签权重、五个可互换别名，或任一技能等级/主副手生成限制。

当前描述将“主力武器为法书”限定在自身伤害/穿透增益；神速另要求施展时已在极意状态下。说明没有写“仅主手才能生成极意”。当前C_Ability、C_WeaponExpert、C_Class、C_WeaponSkill及C_Parameter的本轮定向检索没有找到可确认的极意生成表；这只是已查范围内的缺口。宽松文本检索中的`E52021`美术名和其他长数字的子串不算技能引用，原始候选保留在`current-mastery-references.json`。

## V15的五槽随机，不是当前极意权重

本地V15参考文件`work/samples/aurakingdom-v15-server_ff7e039fe330/hxsy/Data/db/S_Parameter.ini`，SHA-256 `1bea464421691d5558d6619f19356b0e32dcc0db8dbeebdea571e2e0d8dc4086`，原413..417行明确为参数412..416依次填52010..52014。Big5注释说明满虚空能量时从这五项随机选一个放入队列。原件摘要见`v15-generation-parameters.json`。

该样本`S_Spell.ini` SHA-256 `da70a23823f8acf3be7bc3bd6fc3f53780f25fdfbc2b8147131fc4ee817cd6ff`，有52010..52017，没有52018..52022。不能从此样本恢复后来极意的生成机制，也不把旧参数或ID导入当前规范库。

| V15 VA（RVA=VA−400000） | 已确认链 |
| --- | --- |
| `A9DB80` GetVoid | selector2/key0的有符号低WORD交AddVoidSpell |
| `9E2E90` AddVoidSpell | 达50清零 → GetIntRand(5) → AllFormulaParas[412+index] → 检查定义 → 满三项删最早 → 追加 |
| `9C49A0` GetIntRand | 完整20条汇编：调用`__random`，除以Bound取余数；没有逐项权重表 |

AddVoidSpell本身没有极意、主武、角色等级或已有Buff的替换分支；这不排除当前版本在其他阶段新增规则。五槽抽签可作为受限基础候选，但不能写成当前官服每项精确20%，更不能把极意算作第六项或五份额外权重。当前C_Parameter缺412..416，当前ID依旧来自规范C_Spell族解析。

## 极意效果图与公共链的缺口

以下编号必须区分C_Spell与C_Enchant，不以相同编号视作同一对象。

| 当前C_Enchant根/子根 | 数据链 | 可以得出的边界 |
| --- | --- | --- |
| 52018领域 | 7001 `(4,0,20,52019,2,0)`；7001 `(4,1,20,52020,2,0)` | 敌友半径子效果；复用既有普通效果参与者选择、子图与生命周期。不是随机生成规则 |
| 52019敌方 | 2050黑暗/火焰各5 | 描述为领域内受到两属性伤害+5% |
| 52020友方 | 2142 `(8,10)`；1084到120582 | 描述为所有属性技能伤害+10%，存在神速子链 |
| 52021自身 | 3103条件50372；2033 3/3；2111主武5；1082到52022 | 50372是主力法书标记，约束此自身增益，不是极意入池证明 |
| 52022自身子链 | 2180穿透500；1082到120582 | 穿透与神速继续用公共效果图 |
| 120582神速 | 3103条件52021；2051移动10；堆叠上限原41=5 | 已有极意状态的效果条件，不是抽签权重 |
| 120566邪鬼庇护 | 2215组52018→120567 | 解放组触发的额外禁术，不能倒推生成条件 |

上述宏解析与公共筛选入口已有源码，本轮没有按极意ID写领域特例。**仍缺C_Spell原66..68的附加根接入阶段与受体证明**：原66为独立vector<int>、当前对象+568，但不能仅因极意这一行指向52021就断言是施法时给自身或命中时给目标。当前42条非空原66记录还包含其他职业/生物；不能以单技能样本定义整列语义。主根原63可解析不代表整技能可执行。

## 本轮源码

- `CurrentBookVoidDefinition / ClientBookVoidCatalog`增加数据驱动的未定生成组：按当前selector3/mask64/根和组字段收集基础族以外的记录，仅记录原始ID/组/根，不为组赋概率，也不替换请求ID。当前得到组52018的五条记录。
- 基础候选生成政策要求恰好五个非零、互异技能；扩池、重复ID或资料歧义明确拒绝，防止数据行数变化悄悄改变候选权重。基础ID继续只从当前Catalog取，不引用V15编号常量。
- `TryAssessBookVoidLearning / TryAttachBookVoid`对未定生成组返回`book-void-generation-policy-unavailable`及skill/group，不沿普通已学或队尾资格伪装成已开放极意。原有基础队尾、revision、成功OnCast提交、S37227观察出口保持公共路径。
- `ClientTargetedSkillCatalog.Map`对非零原66给出`original66..68-additional-effect-stage-unqualified`及原文，普通、已登记、触发及生物技能映射共用这一限制，阻止漏掉附加根的部分执行。它会收紧此前仅执行主根的记录，不能算作已完成这些技能；该范围的功能仍待集中测试。
- Game增量编译发现`ZoneSession.Shuriken.cs`共享召唤分支与后续旧分支的reason/accepted/runtime重名（CS0136），仅将前者局部变量改名，保留原分支行为；修复后编译通过。原失败在`game-build.log`，最终为`game-build-final.log`。

没有改变五服务权威、持久化、协议包体或运行状态。所有状态仍由Map公共Owner维护，没有新增数据库连接、独立随机队列或技能成功白名单。

## 验证、归档与后续证据

| 范围 | 本次结果 |
| --- | --- |
| Map增量编译`--no-restore` | 通过，0警告/0错误，`map-build.log` |
| Game增量编译`--no-restore` | 局部变量重名修复后通过，0警告/0错误，`game-build-final.log` |
| `server:reuse:check --files` | 5个本轮服务端文件通过，`reuse-check.log`；没有新字段语义，不执行`--database` |
| 修改文档编码/链接、冲突标记、快照保真和`git diff --check` | 见本轮`document-check.json` |
| 测试工程/回归/实机 | 未编译或运行，待集中测试；未部署 |

`BookVoidResourceTests`补充：未定组不得流入基础池；扩池/重复项资格不得随机或改状态；极意从普通/内部触发映射均不能漏掉附加根；基础五技能仍可映射。原有阈值/队尾/包体测试保留。**这些用例仅补源码，尚未执行，不能称测试通过。**

集中测试还需覆盖生成资格缺口不扣资源、所有非零原66的受影响路径诊断与主根不部分执行、同组多ID不可冒名解放，以及原基础幽能全链。极意真正入池需要当前版本生成配置/代码或可归因的S37227实机生成样本；记录等级、主副武、被动/Buff、积累技能与每次队列变更，才能区分独立抽签、基础结果替换及保底。有限样本只能估计概率，不能证明精确权重。

当前正文已更新，前版完整保留在`docs/history/snapshots/20261016-book-void-mastery/`及manifest；前次阶段报告保持原样，50点证据边界的最新结论以本报告和当前正文为准。
