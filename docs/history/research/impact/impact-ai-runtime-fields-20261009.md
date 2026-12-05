# Impact 当前 AI 资料读取与普通 AI 参数候选（B11）

日期：2026-10-09。当前客户端的 `C_Ai` 完整读取函数已确认，前十列可以建立 typed 资料模型。
Roam、初始扫描、搜索半径、Guard 和攻击范围的业务含义来自 V15 已展开消费者，
在 Impact 中仍是候选；本文没有把旧对象布局、旧消息编号或旧整数宽度用于当前资料读取。

## 样本与资料来源

| 来源 | 身份与验证 |
| --- | --- |
| 当前模块 / 基址 | `game.bin` 18.0.1.58 / `0x140000000` |
| 当前完整 SHA-256 | `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| 当前 MCP | `http://127.0.0.1:13336/mcp`；本轮先 `task ida:check`，实际模块、基址和完整输入哈希由同端点核对 |
| 规范资料库 | `work/runtime/sqlite/impact_client_18_0_1_58.db`，schema 5，查询前后 SHA-256 均为 `9908f98271133d27f19449c094d03af662a6610029b0166e162b80caf4c0e949` |
| 资源索引 SHA-256 | `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`；现有 Catalog 同时核对它与 game.bin 身份 |
| 当前 C_Ai | `V.3 / 48`，source SHA-256 `bb8335f55d6cd727e25d8443d5498cefb1068d1efdecf4e4cb88a4a874e5525d`，resource hash `406df7e89ee90855` |
| 当前 C_Biology | `V.11 / 71`，source SHA-256 `10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450`，resource hash `ff79b814adfad478` |
| 当前 S002 | `globe_data` 的场景版本 `V8`，biology 布置 30 列；source SHA-256 `7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40`，resource hash `24679f16d884470a` |
| V15 独立样本 | `ZoneServer` / `0x400000`，SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，MCP `13338` |
| V15 AI 原文 | `S_Ai` **V.1 / 44**，SHA-256 `f5f7ad9a0b8726f28eb63dce5c16ed8eadbda6df0ac63bd7caff53d18f016082` |

S002 的 `source_tables` 元数据版本字符串为 `scene`、最大节列数为 115，
不能把这两个值称为实际 `V8 / 30` 布置布局。当前字段字典中的未命名字段保持原状。
运行数据始终通过只读 `ClientResourceCatalog` / `ClientSceneCatalog` 查询规范库；
小范围证据只含 53 条普通 type5 布置、22 个生物定义的选定列、10 个 AI 原始行和字段字典来源。
没有重新导出整库，也没有新增运行 JSON 数据源。

## 当前 C_Ai 的实际加载和原始键查询

文件名不是 IDA 普通字符串。`0x141595E90` 的 16 字节按位取反得到 `.\\data\\db\\C_Ai.i`；
`GameData` 初始化 `0x1411D81E0` 在 `0x1411D839B` 装入该常量、拼接 `ni`，
在 `0x1411D83A3` 取 holder `this+488`，随后调用 `0x141238E80`。
后者在 `0x141238E99` 安装回调 **`0x141238660`**，在 `0x141238EFF` 调用通用资料加载器。
`ai-current-parser.json` 是完整 **321 / 321 行，truncated=false**，实际消费 48 个源字段。
此前普通字符串查不到 `C_Ai.ini` 的缺口在本轮闭合，仍未恢复完整当前服务端 AI 状态机。

当前查询也有独立消费者：`0x14045F4E0` 在 `0x14045F82B` 取 C_Biology definition `+296`，
在 `0x14045F851` 用该键调用 GameData 虚槽 `+768`。
构造函数 `0x1411AA3E3` 设置实际虚表地址点 `0x1415952E8`；
其 `+768 = 0x1411D9510`，`+2392 = 0x1411D81E0`。
`0x1411D9510`（完整 26 行）按 uint32 原始键查询 `this+544` 的树，属于 AI holder 的内部 `+56`。
找到后，消费者在 `0x14045F860` 读取 AI `+16`，进入客户端显示分支。
这证明 Biology AIKey 和当前 C_Ai 对象的关联；显示分支不能自动作为当前敌人扫描算法的证明。

## 前十列：当前类型与 V15 业务候选分开

下表当前偏移均相对当前 C_Ai 对象，VA 属于当前 `0x141238660` 读取函数。

| 当前源列 | 当前读取 / 写入 | V15 已确认消费者与本地候选用途 |
| --- | --- | --- |
| 1 | DWORD `+0`，`0x14123869E / 0x1412386A9` | 原始 AI client ID，查询不能用 SQLite 自增 ID |
| 2 | byte `+4`，`0x1412386C1` | 旧 `CAIData+4` → `Roam::Update@A85CC7`：signed chance > 0，然后 chance >= rand%100；候选 `RoamChance` |
| 3 | **float** `+8`，`0x1412386D1` | 旧列3是 u16 `+6` → template `+328` → `SetNewGoalNormal@A841BE` 的随机活动范围；当前按 float 保存候选 `RoamRange` |
| 4 | float `+12`，`0x1412386DD` | 旧 float `+8` → template `+320@883380`，候选 Walk，沿用 B10 移动资料接口 |
| 5 | byte `+16`，`0x1412386F8` | 旧 byte `+12` → `DoSeekEnemy@A79350`：非零 gate、每两秒 signed chance >= GetShortRand(100)；候选 `ScanChance` |
| 6 | **float** `+20`，`0x141238708` | 旧 byte `+13` → template `+324` → `CanSee@94AF90` XY 逐轴范围、`DoSeekEnemy` 圆形搜索半径；候选 `SearchRadius` |
| 7 | float `+24`，`0x141238714` | 旧 float `+16` → template `+316@883372`，候选 Run，沿用 B10 移动资料接口 |
| 8 | float `+236`，`0x141238723` | 旧 float `+372` → template `+332@8833B3` → `CheckOutOfGuardArea@A71E20`，候选 `GuardRadius` |
| 9 | byte `+28`，`0x14123873E` | 旧 `CheckKeepDistance@A727B0` signed chance > rand%100，在目标/距离/时间/状态条件满足时后退；本地暂保留 **Field9** |
| 10 | byte `+29`，`0x141238760` | 旧 `ProcessMessage@A781F2` 的消息301分支，signed chance > rand%100；求援半径为 **template+324（列6）**；本地暂保留 **Field10** |

当前 byte 原生走整数转换后截窄；本地 typed 模型只接受 `0..255` 的十进制原文，
不复刻负数/溢出截窄，也不把 V15 signed byte 或概率上限100偷偷当成当前资料类型。
当前列3/6是浮点，不能沿用旧 u16 / byte 转换。
攻击关系、阵营、现有 hate 候选、Retaliation 和初始主动扫描是不同职责；列5为0不能证明整只怪永久被动。

V15 完整消费者与 oldtail 证据见
[旧 AI 参数与选敌](../v15/v15-ai-parameters-targeting-reconstruction-20261009.md)，
[旧 Hunt / Return](../v15/v15-hunt-return-runtime-reconstruction-20261009.md)。

## 当前 48 列完整读序与旧 44 列结构差异

当前有三组，各占源列 `11+10i .. 20+10i`（i=0,1,2），对象基址 `32+64i`。
旧三组各占 `11+9i .. 19+9i`，对象基址 `24+112i`。

| 组内源序 | 当前类型 / 相对组偏移 / VA | 旧相对组偏移 | 对照级别 |
| --- | --- | --- | --- |
| 11+10i | byte `+0`，`0x141238790` | `+0` | 结构候选 |
| 12+10i | int32 `+4`，`0x1412387B1` | `+4` | 结构候选 |
| 13+10i | int32 `+8`，`0x1412387D2` | `+8` | 结构候选 |
| 14+10i | byte `+12`，`0x1412387F3` | `+12` | 结构候选 |
| 15+10i | int32 `+16`，`0x141238814` | `+16` | 结构候选 |
| 16+10i | int32 `+48`，`0x141238835` | `+104` | **旧16仍对应当前16，不能称新增字段** |
| 17+10i | u16 `+20`，`0x141238856` | `+20` | 结构候选 |
| 18+10i | `;` 拆分、逐项转 u16，vector `+24..48`，`0x14123887D / 0x1412388D6` | deque `+24..104` | 容器由80字节缩至24字节，相差56 |
| 19+10i | int32 `+52`，`0x141238936` | `+108` | 同一56字节缩减后的结构候选 |
| 20+10i | int32 `+56`，`0x141238957` | 无该组内项 | 当前新增尾成员候选，业务未知 |

当前组内20非零且等于组内15时，在 `0x141238969..986` 记录 `AiQuery.cpp` 诊断。
尚未展开其行为消费者，不能将组内16误称新增技能字段，也不能按旧19列后的顺序直接命名当前后续列。

| 当前尾列 | 当前写入 / VA | 对应旧尾列（结构候选） |
| --- | --- | --- |
| 41 | byte `+230`，`0x141238A9E` | 38 → byte `+366` |
| 42 | byte `+225`，`0x141238AC3` | 39 → byte `+361` |
| 43 | u16 `+226`，`0x141238AE8` | 40 → u16 `+362` |
| 44 | byte `+228`，`0x141238B0E` | 41 → byte `+364` |
| 45 | byte `+229`，`0x141238B33` | 42 → byte `+365` |
| 46 | byte `+230`，`0x141238B58`，覆盖当前列41 | 43 → byte `+366`，覆盖旧38 |
| 47 | u16 `+232`，`0x141238B7D` | 44 → u16 `+368` |
| 48 | `0x141238B92` 调用 `0x141291D20(a2,1)`，消费并跳过一列 | 无可直接对应业务项 |

`0x141291D20` 完整17行，确认为 token 游标前移一项并检查边界。
上述布局已经读全；组内与尾部业务含义仍分项待验证，本次 typed prefix 不包含这些未知行为。

## 空浮点与 Biology 字段

当前 float helper `0x141291A30` 从 token 调用 `0x1402ED654`，
在 `0x141291A61` 写入 float。wrapper `0x1402ED4FC` 汇编在 `0x1402ED540..543`
初始化结果0，在 `0x1402ED582` 把结果装入 XMM0；Hex-Rays 把上层返回值显示为 void，不能据此丢掉浮点返回。
其 `0x14020B6C0` 调用 CRT parser `0x14020B800` 和 float writer `0x140204E34`。
parser 完整366行，空字符串没有数字，在 `0x14020BA7D` 返回 status7；writer 在
**`0x140204F8A` 写 float0**。这是当前独立证据，适用于 AI 列3/4/6/7/8和 Biology 列15。

typed 模型对范围字段的真实空串保存0并单独保存 `WasEmpty`；非空无效文本、负数、NaN、Infinity和溢出不进入候选运行参数。
Walk/Run 继续要求严格正值和 `speed*100` 有限，后一个约束来自当前 S57191 的编码，属于传输界限。
native reader 会容忍部分无数字文本和特殊浮点；本地拒绝这些非空异常文本是资料合法性策略。

| 当前 C_Biology 列 | 当前 native 读取 | 本轮结论 |
| --- | --- | --- |
| 7 | integer conversion → DWORD `+172@14120FD38` | 原始类别；本地严格 int32，不按字段名称直接认定 Boss |
| 11 | DWORD `+208@14120FDB3` | interaction type；沿用既有已确认分类 |
| 12 | **unsigned64** `+160@14120FDC4`，helper `141291BD0` → unsigned64 CRT parser `140217F1C` | 静态模板 flags；不能截成32位或当 S36124 运行 flags |
| 13 | byte `+240@14120FDE4` | 业务未知 |
| 14 | DWORD `+248@14120FE01` | 本范围原文全空，业务未知 |
| 15 | **float** `+252@14120FE17` | 候选 AttackRange；空→0+WasEmpty，非空有限非负值进入资料模型；**不用于移动速度** |
| 28 | DWORD `+296@14120FF74` | 当前 AI 原始键；查询链见上文 |

完整 Biology parser 复用 B10 的 `patrol-runtime-20261009/biology-parser-complete.json`（1001 / 1001行）。
当前 getter `0x14045DD00` 读取 definition `+160` 的低DWORD，测试 `0x80000`；该具体 mask 的业务名称未闭合。
`0x14045A990` 另测试低DWORD的 `0x10000`。类别消费者 `0x14045DEF0`、`0x14045E060`、
`0x1404639F0` 分别比较 definition `+172 == 1 / 5 / 4`，完整7/7/11行；
`0x14045A930` 对 category4 或模板63499/63500进入特殊分支，没有据此证明当前 Boss 类别集合。
当前 Biology 虚槽 `+392=0x14045DF10` 会检查实例 byte `+949` 或递归 owner，
并非直接读取模板列12的bit9，不能以这个虚槽给静态 flags 增添 NoAttack 协议名称。

整数转换空值也有当前证据：`0x140201E08` 调用32位 CRT integer parser `0x140200740`（完整213行），
无数字分支在 `0x140200965..973` 返回0；`0x140217F1C` 调用64位 parser `0x1402011CC`（完整185行），
同类分支在 `0x1402013FA..408` 返回0。原生转换容忍截窄/部分文本的行为不等于业务合法性。
本地 category按严格signed int32保留负值，flags按严格uint64完整保留；exact空→0+WasEmpty，非空非法/溢出留空并诊断。
V15 AttackRange 独立链为 S_Biology 列15 float → CBiologyData `+0x9C` → template `+0x70=trunc(value*100)`
→ `CCharFormula::AttackRange@981CBE` 加 effect `+0x34` 后除100。
当前列15布局已经确认，当前运行攻击范围消费者和全部模板 flags 用途仍有缺口。

特别是当前 Guard 原文为空时，native值是0；V15 `CheckOutOfGuardArea` 仅判断 **radius == 0**，
随后根据 `IsBoss` 取参数59/60默认值，非零值直接平方比较。
因此空值/0不能解释成无限 leash，也不能凭空给它指定正半径。默认参数及候选执行策略由独立模块处理。

旧 Biology 原列12的 mask 已由 V15 独立读取证明：禁用 Guard `0x4`、以 birth 作 leash anchor `0x800000000`、
Return 不重置HP `0x4000000000000`、NoMelee `0x8000000000`、NoAttack 静态输入 `0x200`。
当前同源列12已独立确认完整u64读取，因此这些可作为 **V15候选业务输入**；
本轮没有证明当前全部同mask消费者，也没有将它们写成 Impact wire flag 名称。
旧 `IsBoss@93E210` 按类别4/11，当前类别原值可支持候选策略，实际当前 Boss 判断仍待验证。

## 当前模型尺寸资料的额外闭合

复用 `ai-hunt-return-20261009/current-size-source-gap.json` 的规范库 metadata 查询，未重复复制整表：
`BoundInfo.ini`，source3，`config_bound_info / preamble`，`ini / 9`列、6554行，
source SHA-256 `de22c2a1e9cab8e05c2b8b5673e92a2995e6d31ee0447ac6abbc7b68e2088a20`，
resource hash `b503a8798e5bef29`；字段字典原列2..9仍未命名。

当前 `0x1411F1290@1411F137A` 加载真实 BoundInfo 文件，并以回调 `0x1411F1C20` 处理，
后者完整 **144行**。generic file-dispatch `0x141211AF0` 在 `0x141211E1E`
已经将原列2（模型文件）预读到 `stream+32`，`0x141211E26` 才调用回调。
因此回调七次 `0x141211E70` 从 **原列3..9** 起读，写 model record float `+0,+4,+8,+12,+16,+20,+24`。
原列8精确落在 **record+20@1411F1E5E**；不能在未展开dispatch时误从列2起算。
`0x141211E70` 完整46行，按 `,=\t\n` 分隔并推进游标。

键识别直接比较小写 `m/n/r`：m/n共用 `global141F5F3E0+24` 的树，n加1,000,000；
r使用独立 `+40` 的树，其数值ID不能与m/n的picture ID混查。该回调没有tolower；
模型选择和对应原始键必须固定到已经选定的实体模型，不能每次攻击距离查询随机重选。

当前消费者也已闭合：Biology constructor `0x140459BC0` 查询所选模型并在 `0x140459D30`
调用 `0x1403ED8E0`（完整141行）。后者在 `0x1403ED944 / 0x1403ED94F`
把 record `+20` 复制到 `actor.model+52`，record `+24` 复制到 `model+56`，另用 record `+40` 作模型scale。
getter `0x1403EC3A0` 完整10行：模型存在返回 float `model+52`，不存在返回1.0。
当前 Biology 虚表地址点 `0x1414C7AE8` 的 **+200** 指向该getter；旧GetSize虚槽+48不能代替当前槽位。
当前原列8→真实模型字段→getter读取已经确认，作为攻击距离的size/radius用途采用 V15 业务候选，
本轮没有恢复完整当前攻击距离公式。独立只读 ModelBounds Catalog 的接入由对应模块负责，本文不改其源码。

## S002 普通 type5 的小范围分布

以基本出生策略筛选后的 **53 条布置**为权重，共22个 Biology、10个AI原始ID：
`1,1484,1485,2304,2305,2344,2347,2358,2377,5002`。

| 源字段 | 按53条布置统计 |
| --- | --- |
| AI2 | 80×32，100×2，0×19 |
| AI3 | 8×32，15×3，10×18 |
| AI4 | 2×52，4×1 |
| AI5 | **0×53** |
| AI6 | 8×32，12×3，20×18 |
| AI7 | 8×34，4×18，12×1 |
| AI8 | **空×53**，当前 native读成0 |
| AI9 | 0×53 |
| AI10 | 0×51，100×2 |
| Biology14 | 空×53 |
| Biology15 | 3×33，4×2，空×18（当前native0） |

22个独立模板的列12分别为：0×8、281474976710657×2、281475111996307×1、
282034563009427×1、571746047520496×9、985720765352595×1。
后五种超32位，按原始 ulong 读取的布局证据不能用低位整数近似替代。
以上是资料分布，不是官服 AI 实机行为采样；候选初始扫描机会为0与受到攻击后加入 hate/反击没有矛盾。

## 本地资料层接入边界

`CandidateAiMovementDefinition` 保留已有 Walk/Run API，追加可空 `Runtime`。
`CandidateAiRuntimeDefinition` 保存原始 AI ID、RoamChance、RoamRange、ScanChance、SearchRadius、GuardRadius、
三范围字段的空原文标记、Field9/Field10，以及 source table/version/SHA-256/source row/client key/full RawFields。
所有业务用途保留 V15 candidate 说明，组字段和尾部没有加入推测业务名。

`ClientAiMovementCatalog` 继续通过当前原始键关联 hash-checked `V.3/48` 资料。
范围空→0；异常 prefix 记录 `InvalidAiRuntimeDefinition`，保留已经合法的 Movement，Runtime 留空。
`ClientSceneCatalog` 从当前 Biology 原列15读可空 `TemplateAttackRange` 和 `TemplateAttackRangeWasEmpty`；
非空无效、负数或非有限值记录 `InvalidTemplateAttackRange`，保留出生定义和原文字段。
source row / client key / 原始列号写入诊断，不从 Biology15提供移动速度。
同时追加 `TemplateCategory / TemplateCategoryWasEmpty` 和 `TemplateFlags / TemplateFlagsWasEmpty`，
分别保存原列7 int32和原列12 ulong；异常分别记录 `InvalidTemplateCategory / InvalidTemplateFlags`。
模型只保存原值，Boss、leash、NoAttack/NoMelee、Return回血规则由候选业务策略解释。
没有 C_Ai 的合成或缺项资料库仍走已有明确 `MissingAiMovementSource` policy fallback，不要求所有 fixture 新增临时 AI 行。

本文数据层不实现 Hunt、Return、选敌、战斗或默认 Guard 参数，不改资料库/字典。
本地策略接入、自动验证及实机边界由主任务对应报告继续登记。

本批三个资料文件定向 `dotnet format` exit0；隔离目录的 server restore/build exit0、0警告/0错误。
独立 current-profile canonical check 通过现有 Catalog 验证53/53 type5都有完整Runtime，10个AI原始键和来源SHA保留，
Guard空53/53、AttackRange空18/53保持native0，资料库查询前后哈希相同。
聚合结果 `current-profile-canonical-check.json` 不包含第二份资料行；全套测试由主任务统一执行。

## 原始证据和复核

当前新目录：`work/exports/18.0.1.58_21b311448cd9/ai-runtime-parameters-20261009/`。
主要证据为 `identity-and-ai-strings.json`、`obfuscated-ai-resource-search.json`、
`ai-source-loader-obfuscation-proof.json`、`ai-source-loader.json`、`ai-current-parser.json`、
`game-data-ai-query-vslot-identity.json`、`game-data-ai-query.json`、`biology-ai-key-consumer.json`、
`biology-prefix-flag-layout-and-xrefs.json`、`decimal64-conversion.json`、
`current-float-crt-wrapper-asm.json`、`current-crt-float-string-parser.json`、`current-crt-float-result-writer.json`、
`current-unsigned32-integer-parser.json`、`current-unsigned64-integer-parser.json`、
`biology-category-flags-current-candidates.json`、`biology-category4-model-predicate.json`、
`current-boundinfo-file-dispatch.json`、`current-boundinfo-token-advance.json`、`current-boundinfo-model-lookup.json`、
`current-model-bounds-actor-bind.json`、`current-model-radius-getter.json`、`current-model-radius-vslots.json`、
`s002-ai-source-scope.json`；所有 MCP 调用均由 `task ida:read`归档。

`biology-definition-use-candidates.json` 保留一次 py_eval TypeError：wrapper exit0/isError=false并不代表 Python 查询成功。
有效重读为 `biology-definition-use-candidates-fixed.json`，使用同端点，没有覆盖失败原件。
MCP 原始结果中的 stderr 和分页完整性另列在本批 `manifest.json`；完整反编译、局部定位窗口和失败查询分开登记。
旧原始目录为 `work/exports/v15-server_ff7e039fe330/ai-runtime-parameters-20261009/`，
以及 `ai-hunt-return-20261009/guard-area.json`；两套样本的来源和地址不能交叉替代。
