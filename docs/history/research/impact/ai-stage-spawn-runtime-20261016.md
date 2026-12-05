# AI阶段、概率、时间与普通刷新核心字段（2026-10-16）

## 本批结果与证据边界

本批实际修改通用AI调度与生成资格，并已更新规范SQLite：C_Ai原20/30/40确认具名为三组挥空技能引用；9个AI阶段/概率/间隔字段、4个生成字段的当前布局及V15业务映射写入同库字段字典，共3681条来源记录。后13个字段保留`unverified`和`field_NNN`，没有以参考算法冒充当前Impact业务确认。

当前Impact没有发现阶段/概率/间隔的服务端调度消费者；V15中这些消费者已由本次MCP重新完整读取。因此交付为“当前资料布局与ID + 读清的V15业务参考 + C#公共实现”，不是当前官服AI完整复原。原始输入及查询结果均留在work，不新增运行JSON/CSV资料来源。

## 样本、端点与原件

| 样本 | 实际端点 | SHA-256 / ImageBase |
| --- | --- | --- |
| Impact game.bin | 192.168.1.9:13336/mcp | 21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2 / 0x140000000 |
| V15 ZoneServer | 192.168.1.9:13338/mcp | 363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f / 0x400000 |
| V15 MissionServer | 192.168.1.9:13339/mcp | b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b / 0x400000 |

三个端点均独立执行规定的`ida:check`，经同端点MCP核模块、完整输入哈希和基址。下文地址为各自样本VA，不能跨样本套用。

规范库：`work/runtime/sqlite/impact_client_18_0_1_58.db`；packageindex SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。C_Ai V.3/48，原文SHA `bb8335f55d6cd727e25d8443d5498cefb1068d1efdecf4e4cb88a4a874e5525d`。

原件目录：

- `work/exports/impact58_21b311448cd9/ai-stage-spawn-20261016/`：当前身份、诊断原字节/CP950正文、怪物地图列表、整数转换、迁移摘要。`ai-reader-prior.c`来自上一批同样本归档，未冒充新查询。
- `work/exports/v15-server_ff7e039fe330/ai-stage-spawn-20261016/`：Zone身份、完整阶段/战斗概率/定时队列/倒计时/构造器等查询。
- `work/exports/v15-server_ff7e039fe330/ai-stage-spawn-mission-20261016/`：Mission身份、Born、OneDie、刷新事件Execute与带延迟构造器。

## 当前可确认的三列挥空技能引用

Impact解析器`0x141238660`以组基址32+64*i读取原20+10*i到DWORD88+64*i。非零且等于组主技能时，调用诊断`0x141599040`；经MCP取原字节并按CP950解码，正文为“Ai %d 戰鬥技能與揮空技能相同”。这明确区分战斗技能与挥空技能。

原20现有4个非零引用，全部能在当前C_Spell按原client_id解析；原30/40当前全空。三组同一循环布局均确认：`skill_group_1_whiff_skill_id_raw`、`skill_group_2_whiff_skill_id_raw`、`skill_group_3_whiff_skill_id_raw`。

Catalog已保留具类型的WhiffSkillId。挥空的实际触发条件没有闭合，非零配置返回`ai-groupN-whiff-skillID-trigger-unqualified`诊断；不猜测它等同“概率失败后施放”或“命中Miss后施放”，也不影响其他已合格动作独立执行。

## 阶段、概率与时间的精确参考映射

| 当前原列/存储 | 参考业务 | 本次直接读取的V15消费者 |
| --- | --- | --- |
| 11/21/31 → BYTE32+64*i | signed byte HP百分比门槛 | Zone GetNowPhase 0xA72D50；优先2→1→0，`threshold >= HP%`；第一阶段也不匹配则返回-1 |
| 14/24/34 → BYTE44+64*i | signed byte概率门槛 | CheckUseBattleSpell 0xA76180；一次random%100，阶段回退复用同一值，严格`draw < chance`；零不触发 |
| 17/27/37 → WORD52+64*i | 存储位按signed16解释的秒间隔候选 | CheckUseTimingSpell 0xA763A0/0xA76670；严格`nowSeconds > last[phase] + interval`，并非大于等于 |

当前整数helper`0x140201E08`经本次MCP确认调用unsigned long转换，当前解析器再写低BYTE/WORD。资料中原17有10条、原27有6条、原37有6条原文`86400`；写WORD后为20864。本地先解析uint32再按原生写入位宽截窄，最后显式采用V15 signed解释。不能使用`ushort.Parse("86400")`拒绝整份AI，也不能擅自把候选间隔改成86400秒。负文本、超uint32或其他坏值仍返回Catalog诊断，未复制CRT所有错误处理。

`GetCurrentTimingSpellCountDown@0xA72E10`同样按阶段选块；`DetermineAutoSpell@0xA76690`不匹配阶段时不选择定时技能。构造器`0xA744E0`把三个阶段时钟初始化为当前整数秒，且待执行队列只有一份。

定时选择时，过期则清共享队列并复制当前阶段列表；随后先弹出一个技能，再查定义。定义存在时才更新本阶段重填时钟。后续冷却、距离或施法能力拒绝不把已消费的队首重新塞回。缺失技能定义不伪造成功，保留参考分支和来源诊断。

本地以单调场景年龄整数秒替代参考的墙钟秒；0间隔参与严格比较，不作为“禁用”。返程/死亡清待执行队列，阶段时钟归属于该次incarnation，重生会有新实例。已知C_Spell引用集合在Catalog构造时冻结，场景Tick不为判定“定义存在”查询数据库。

本批处理静态阶段资料，不含V15运行时SetPhaseModify覆盖；当前对应指令与覆盖来源仍未映射，不能据此宣布所有AI脚本已接通。

## 刷新数量、排期、寿命与启用

当前`0x1411FE550`原4/5分别写DWORD12/16，支持布局中原13写DWORD52、原14写WORD56；当前NPC地图列表`0x140CDB630`只证明原14非零准入，不能独立证明服务端启用算法。

| 原列 | 参考业务与本地公共消费 |
| --- | --- |
| 4 | Mission MaxAmount；mode3初次bulk按空点出生。Max大于点数不等于定义无效，实际数量受空点限制，不复制占用点 |
| 5 | OneDie 0x68FB10在实际回报处理时刻、无既存事件时按RebornSeconds排期；既有deadline不推迟。事件0x69D800重复执行时，零间隔提升至1秒；首次零延迟仍可立即执行 |
| 13 | Zone已读清的每次incarnation寿命；与补刷延迟、尸体保留分别处理 |
| 14 | Mission加载/构造器初始running参考；当前资格仍只支持资料已有的0/1，复杂日历、事件或未支持条件不能删除后直接出生 |

Mission Born `0x68F610`无空点时取消事件；普通死亡释放点位后可再排补刷。现有公共生成器已实现此状态机，本批移除Catalog资格中`maximum > points.Count`拒绝整份mode3的过严限制。已有有效点照常出生，释放点位后按原配置间隔补回，其他布局/生命周期/事件资格保持各自校验。

现行场景链`AdvanceBiologyCleanup → CompleteGeneratorDeath → CandidateSceneGenerator.Complete`在实际死亡通知就绪时释放并排期；它不等后台日志落盘，不用Boss尸体注销时刻代替普通回报时刻。已有寿命/死亡/补刷控制复用同一公共生成链。

## 入库、接线与验证

使用现有`client:scene-ai:fields`资料工具入口，同一事务验证当前AI来源、各场景原始payload及SHA，修改确认列及来源字典。新导入经过相同FieldEvidence/Schema/Importer；当前来源以ClientResourceCatalog/ClientSceneCatalog读取，阶段解析由ClientAiRuntimeFieldEvidence统一完成。

实际结果：三列DDL具名完成；9个AI字段与四类场景字段共3681条字典记录写入边界明确的参考证据，保留原状态与序号。资料中不足29列的旧场景仅登记稳定的原4/5，未把原13/14跨版型强行解释。后续修正整数截窄的说明再次同步元数据，返回0列DDL改名。

定向只读摘要核对：data_ai 5119行的完整48字段及原文/行身份、scene_biology 90189行的四个目标字段及原文/行身份，迁移前后完全一致；只改变语义名和字典证据。严格未确认计数：AI41→38，场景315、生物66不变，合计422→419。13个参考业务字段没有从此分母偷偷移除。

生产/资料工具增量编译0警告0错误；未编译测试工程。新增阶段边界、单次概率回退、定时队列/零间隔/取消，以及mode3数量超过点数后出生和补刷的待测代码，均登记待集中测试；不以编译宣称功能组已通过。`server:reuse:check --files ... --database ...`通过，覆盖10个修改的服务端文件及规范库具名状态；日志`work/tmp/ai-stage-spawn-reuse.log`。本批文件`git diff --check`、新增文档链接及定向字典/截窄证据核对通过；后者归档为`canonical-evidence-audit.json`。

本批未部署或重启服务，未进行真实客户端阶段切换、技能表现或刷怪验收。
