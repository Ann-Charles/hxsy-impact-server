# 当前 Impact 巡逻槽、速度单位与 AI 引用（B10）

> 2026-10-09 文档校正：本页单演员、mode3限定或无数量补刷等描述属于该批次；后续[B21生成器接入](../../implementation/scene/scene-generator-business-adaptation-b21-20261009.md)及[全模式巡逻](../../implementation/scene/scene-patrol-all-modes-adaptation-20261009.md)分别扩大固定生成和巡逻子集。受伤资格与AI资格仍分开；不能据新增mode0..6称路线事件、联动物件、导航、全部恢复生成或实机验收已完成。

日期：2026-10-09。**已确认当前巡逻槽布局、模板字段类型和普通模型速度的场景单位/秒；
尚未确认当前 C_Biology/C_Ai 哪些字段直接提供服务端 walk/run 参数。**
巡逻原列5不应命名为逐点等待秒数：本批 V15 完整 loader 也跳过该列，旧普通巡逻等待另取全局 SleepTime。
本报告只补研究证据，不修改生产代码、SQLite、字段字典或既有 B09 报告。

## 来源与访问

先读 [B08 巡逻边界](impact-patrol-policy.md)、ClientSceneCatalog、SceneMapData、LocalScenePatrol、
LocalScenePatrolPosition 与规范库的来源/字段字典。数据库通过 SQLite `mode=ro` 查询，
没有重新提取资源，没有增加运行时 CSV/JSON 数据源。

当前 MCP：`http://127.0.0.1:13336/mcp`。开始前 `uv run --frozen task ida:check` 成功，
随后 `task ida:read` 的 identity 核对真实模块 `game.bin`、基址 `0x140000000`、完整 SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
版本为 Impact 18.0.1.58，以下 VA/RVA 均只属于该样本。

规范库 `work/runtime/sqlite/impact_client_18_0_1_58.db` 的 dataset.game_sha256 与 MCP 相同；
packageindex SHA-256 为 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。

| 当前资料 | source_id / 版本 / 列 / 行 | 原文 SHA-256 |
| --- | --- | --- |
| C_Biology.ini | 17 / V.11 / 71 / 27,006 | `10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450` |
| C_Ai.ini | 16 / V.3 / 48 / 5,119 | `bb8335f55d6cd727e25d8443d5498cefb1068d1efdecf4e4cb88a4a874e5525d` |
| S002.ini | 193 / scene；patrol V5 / 115 / 455；biology V8 / 30 / 470 | `7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40` |

字段字典中 C_Biology 原列14/15/28、C_Ai 非 key 列、巡逻参数仍是 `unverified`。
本批布局证据与独立业务候选写在本报告，未把字典状态自行升级。
SQL 表分别是 `data_biology`、`data_ai`、`scene_mob_patrol_mode`、`scene_biology`。
引用一律按原始 client_key/client_id；source_id 仅表示库内来源主键。

## C_Biology：当前字段类型与速度消息分属不同责任

`0x14120F780` / RVA `0x120F780` 当前记录读取器顺序消费原始字段。
原默认导出为500/1001行，本批又通过只读 Hex-Rays 查询取得同一函数完整1001行。

| 当前原列 | 当前写入证据 | 可接入的定义及边界 |
| --- | --- | --- |
| 14 | `0x14120FE01` → definition+248，整数解析结果 DWORD | 保留原值与当前整数布局；尚未读到当前普通生物路径以该成员设置模型 speed |
| 15 | `0x14120FE17` 调 `0x141291A30` → definition+252 float32 | 保留 float32；旧同源列已闭合为攻击范围候选，不能把示例3/4当移动速度 |
| 28 | `0x14120FF74` 调 `0x1411E5680` → definition+296 DWORD | 可保存原始 uint32 引用；作为 AI template key 属 V15 业务候选与当前资料关联证据 |

float helper `0x141291A30@0x141291A4F` 解析当前 token，再在 `0x141291A61` 写 float 并推进一个 token。
这里只确认其类型与顺序；未将 C# 严格字段验证等同于客户端 CRT 对空/异常文本的转换行为。

规范库原列28在 C_Ai 原键中命中 **27,006/27,006**，共4,471个不同 key。
这个完全命中支持引用候选，但不是客户端 AI 执行链的证明。
本批未找到从 definition+296 到当前 C_Ai 执行/调度的完整链；一次 IDA 字符串枚举未命中
`C_Ai`/`C_AI` 字面量，只是该次枚举结果，不能证明客户端没有加载或间接使用此资源。

S002 type5 的53条布置引用22个不同 Biology、10个不同 AI key；小范围前缀值已归档，
没有全量导出 C_Ai 行。该53条的 Biology 原列14全部为空，原列15分布为3×33、空×18、4×2。
全库 type5 模板9,483条的原列14为：空8,691、10×787、15×2、52/54/55各1；
原列15空1,505，非空取值1–200，常见3×4,355、4×852、5×852、6×540。
这里按模板和布置分别计数，不能混作实际已生成实例。

当前模板初始化 `0x14045E080` 完整265行及普通生物出生 `0x14045A9C0` 的完整739行
定向字段上下文，没有闭合上述静态成员到模型 speed 的读取。
当前明确的初始速度来源是 S36124 对象+60：
`0x14045A9C0@0x14045AF26` 原位复制到 actorData+16，
`0x14045B0AF` 将该 float 传给模型 setter `0x140458730`。
因此静态资料的业务取值责任可以放在服务端候选策略，当前客户端负责消费已发速度；
无需声称客户端执行了旧服务端 AI。

## 当前普通模型速度单位：场景坐标单位/秒

已有 S44113 布局和当前桥链见 [场景生物协议](../../snapshots/20261016/protocols/scene-entities.md)。
本批复核速度乘积并补齐时间和实际 XY 推进：

1. `0x140424090` 读取 actorData+16，传 `0x1404727D0` 创建运动命令；
   构造器 `0x14052A160@0x14052A18C` 保存为 command+20。
2. `0x14052B5C0@0x14052B683/0x14052B688` 的真实汇编算
   `descriptor.float8 × command.float20`，以 XMM1 调模型 setter。
   getter `0x140539AF0` 取72字节步长的动作表；mode7倍率为1，modes0/1为0.5，
   这些初始化已有同样本归档。动作表倍率不是巡逻槽速度枚举的直接映射。
3. `0x140458730@0x140458757` 将传入 float 保存到 model+44；
   animation 支路另按模型参数归一，不能把归一后的动画倍率当世界移动速率。
4. 模型表 `0x1414C7A78` 的虚槽+56为 `0x140457320`，返回 `0.033333335`；
   +64为 `0x140457310`，其完整两条指令是 `movaps xmm0,xmm1; retn`。
   +64反编译有 local-variable-allocation 警告，本结论采用汇编，不采用错误参数声明。
5. Update `0x1404590E0@0x140459120..0x140459147` 算
   `dt = logicalNow + lookAhead - model.lastTick`，正值时把 dt 放 XMM1，更新lastTick；
   `0x140459152` 调实际移动函数 `0x1404596E0`。
6. 移动函数入口 `0x1404596F9` 保留传入dt；`0x14045978A` 虚槽+64透传dt，
   `0x14045986C` 乘 model+44 speed。结果小于剩余XY距离时按单位方向推进，
   否则夹到目标。由此是 `advanceDistance = dt × speed`，带目标夹取及另外的减速/停止支路。
7. `0x1400D8D60@0x1400D9150` 获取 Counter/Frequency，`0x1400D917C` 保存 `1/Frequency`；
   `0x1400D6B60@0x1400D6BA4` 将 `(counter-baseCounter)` 乘倒数转换成秒。
   来源是 QueryPerformanceCounter/Frequency wrapper `0x1400D8D20`，或选择的 NtQueryPerformanceCounter。
   `0x14022ADA0` 再维护逻辑时间，model使用的 `0x1417470F8` 仍是秒量纲。

因此当前普通模型输入 speed 的单位是**当前场景坐标单位/逻辑秒**，可与服务端
`elapsed.TotalSeconds` 的距离推进相配。S44113 XY 仍以1/16单位量化。
这确认显示/运动量纲，没有确认静态资料中的官方 walk/run 值，也没有确认服务端15Hz等AI调度。
本地 policy.PatrolSpeed=3 仍是本地策略；不能由单位已确认进一步推成官服速率3。

## 巡逻16槽：保留原序号、重复点与未知成员

当前 `0x1411FDDF0` / RVA `0x11FDDF0` 本批193/193行完整。
V5固定读16槽，每槽六个 float 加一个整数；没有独立 point count 标量。

| 当前原列，i=0..15 | 实际目标与 VA | 当前语义 / V15 候选边界 |
| --- | --- | --- |
| `2+7i` | point+0 float，`0x1411FDF74` | 已读查位路径的绝对X |
| `3+7i` | point+4 float，`0x1411FDF7D` | 已读查位路径的绝对Y |
| `4+7i` | V>=5读临时float，`0x1411FDEF7` | 28字节点对象未复制到+8；不能登记为已确认运行高度 |
| `5+7i` | point+12 float，`0x1411FDF87` | 当前消费者未知；V15 loader直接跳过，不能作为等待秒数候选来源 |
| `6+7i` | point+16 float，`0x1411FDF91` | 当前玩家查位非零gate；V15 loader直接跳过；不证明NPC执行过滤 |
| `7+7i` | point+20 float，`0x1411FDF9B` | 当前消费未知；旧侧同源位置为事件候选，当前类型差异须保留 |
| `8+7i` | point+24整数，`0x1411FDFA3` | 当前消费未知；旧侧同源位置为Walk/Run候选，不等同S44113 move action |
| 114 | record+32整数，`0x1411FE004` | 原始模式；当前玩家查位只处理3 |
| 115 | record+40字符串，`0x1411FDFFF` | 当前消费未知；保留原文 |

当前 point 仅在 `X>0 || Y>0` 时入vector。每个原槽仍需保存 source_slot及全部7个原参数：
未入vector的槽不能把后面槽的索引提前；重复XY也不能 `Distinct` 后丢掉参数和份额。
[B08 完整消费者](impact-patrol-policy.md) 已确认地图查位随机抽取后测试 point+16，
不是NPC顺序巡逻、等待或概率权重规则。本批没有找到新入口把+12/+20/+24直接用于当前 NPC AI。

旧 V15 `ZoneServer` 样本完整 SHA-256：
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，base `0x400000`。
同批独立研究的 `GetAllMobPatrolPoint@0x882310` 全量汇编在
`work/exports/v15-server_ff7e039fe330/patrol-runtime-20261009/patrol-loader-asm-{000,256,512}.json`。
它的旧V5+槽读取跳过col5/6；事件与速度另分别读取col7/8。
旧普通巡逻等待取全局SleepTime，见同目录 `sleep-time-global-symbols.json`、`sleep.json`。
这纠正“按当前col5示例2直接等待2秒”的推测；本批不把旧地址或类型当作当前协议证据。
旧完整调度与速度生产链由同批独立V15报告负责。

同批旧侧另已纠正 Biology 原列15的语义：`S_Biology col15 -> data+0x9C ->
template+0x70 = trunc(value*100)`，`CCharFormula::AttackRange@0x981CBE` 消费该位置。
当前 col15 的 float 布局支持保留这个**V15攻击范围候选**，不支持移动速度候选。
旧walk/run基速来自 `S_Ai col4(float)->AI+8` 和 `col7(float)->AI+16`，
`GetAllMonsterTemplate@0x883372/0x883380` 分别写 template+316/+320，
`CCharFormula::Movement@0x9814E0` 再消费这两项；旧原始证据仍留在上述V15目录。
当前 C_Ai 第4/7原序号由规范库字典/原文归档独立确定，可作为候选策略的float取值位置。
本批只查询本图10个AI前缀：第4列2×9、4×1；第7列4×1、8×8、12×1。
本地候选可以严格float解析这两列，但**当前客户端的C_Ai读取函数/存储类型尚未定位**，
不能把这类本地解析声明为已确认的当前MCP reader类型。

## S002 type5 门控与原参数分布

只读审计逐槽保留原 source_slot0..15、原序号、原文本及 parsed标志。
“active”在该导出中只表示通过现有 BasicPlacement 参数门控，
没有应用模型可显示性、玩家出生半径、兴趣范围或数量执行；不等于运行时最终实例数。

| S002 审计口径 | 数量 |
| --- | ---: |
| 全部biology布置 / patrol记录 | 470 / 455 |
| type5布置、通过当前basic门控 | 53 / 53 |
| 原mode3 / 0 / 1 / 2 / 4 | 42 / 2 / 1 / 4 / 4 |
| 当前ReadPoints可形成demo循环 | 41 |
| active type5已解析XY槽 / 原gate0槽 | 230 / 7 |
| 当前demo路线已解析XY槽 / gate0槽 | 211 / 0 |
| type5重复已解析XY布置 | 0 |

active type5 的230槽中，float+12原值2×134、0×24、13×72；float+16为1×223、0×7；
float+20及int+24全0。当前demo的211槽中，float+12为2×133、13×72、0×6；
float+16全1，+20/+24全0。因此本图目前不能用非零事件或速度模式实例验证候选执行。
S002没有重复XY样例也不能成为全局去重依据。

## 生产模型可接字段与缺口

可直接按当前证据接入中性定义：原模式、source_slot、X/Y、三项保存的float参数、
原第3个float、slot整数、尾字符串、原始AI引用及Biology原列14/15；未知成员保留源序号名。
运行资料继续由 ClientSceneCatalog / ClientResourceCatalog 查询规范库，不读取本报告的导出。

在用户授权范围内，可结合已读V15流程接入**显式候选策略**：顺序游走、事件中断、
walk/run选择以及全局等待。具体旧参数必须按已闭合源列映射到当前中性字段，
不能按相近对象偏移硬套，也不能把客户端没有执行服务端AI当作必须停工的理由。
当前col5应继续未知/忽略；旧loader跳过它，不能因此建立逐点等待规则。
当前slot整数速度候选通过业务策略选择base速度，不能直接作为当前运动消息mode。

仍缺：当前C_Ai reader和其余业务字段映射、当前静态walk/run消费者及其它模式执行验证、
事件非零/速度非零实例验证、其它巡逻模式执行、完整路径/不可达处理、战斗与回巢中断。
type5+mode3可继续作为有限候选启用条件；物件type2、NPC type3和未映射类型不因有路线自动启AI。

## 归档与覆盖

本批原始目录：`work/exports/18.0.1.58_21b311448cd9/patrol-runtime-20261009/`。
11个job、27项只读MCP查询全部exit0，无响应错误、stderr或全局output_truncated。
只有第一次 Biology默认反编译500/1001行内部截断，完整补导另存为 `biology-parser-complete.json`。
选择性上下文与完整函数分别在响应中记录total_lines；不将选择性输出称全量消费者扫描。

- `db-metadata*.json`：先查来源、分节和字段字典。
- `s002-type5-route-audit-compact.json`：53条type5布置/关联16槽、聚合、source/dataset identity；约504KB。
- `biology-type5-column14-15-distribution.json`：字段原值的聚合；不保存全量模板行。
- `type5-biology-ai-prefix.json`：22个本图type5模板及10个引用AI的原始前缀，小范围候选上下文。
- `model-speed-time-and-clock.json`、`clock-frequency-scale-constructor.json`、
  `delta-getters-and-frequency-scale-asm.json`、`model-update-delta-call-asm.json`：秒量纲与汇编修正证据。
- `evidence-manifest.json`：实际job/响应、覆盖与SHA-256；仅用于研究归档。

最初 `s002-type5-route-audit.json` 含多余dataset来源摘要和全图槽，原文件保留，
后续没有重复导出全量AI/资料行；该大文件与compact均不作为运行数据源。
本批没有更改注册/RMI crosswalk、生产编码或服务端参数。

同批root补读的S57191绝对属性key2以float值乘0.01写actorData+16；
`0x140415AE0` 的 `movss xmm2,[message+40]` 明确浮点第三参数，排除整数解释。
当前编码应发送 `float(speed*100)`，与出生原生float分开，见[速度更新协议](../../snapshots/20261016/protocols/actor-movement-speed.18.0.1.58.md)。
本批 `spawn-speed-copy-and-set-asm.json` 独立复核 `0x14045AF22/0x14045AF26` 为DWORD原位复制，
`0x14045B0A7/0x14045B0AF` 为float原值送setter；该出生路径没有乘0.01。
因此出生参数float3仍显示为3场景单位/秒；将来发送动态速度属性应采用同批已确认的通知布局与量纲。
