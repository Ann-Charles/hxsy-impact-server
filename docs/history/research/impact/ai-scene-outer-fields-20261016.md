# AI组外与场景剩余字段：用途、几何引用及BYTE读取（2026-10-16）

## 本批结果

按用户要求，挥空技能保留待验证，本批不继续猜测其触发。实际新增2个当前已确认的场景语义列，并同步导入/迁移和通用消费者；另2个AI组外字段核实当前布局及V15业务，证据入同库但保留unverified。生产源码同时修正AI可选BYTE空值导致整份运行参数被丢弃的问题。

| 来源/原列 | 结论 | 实际落地 |
| --- | --- | --- |
| scene_position原8 | 当前确认：位置用途编号，DWORD64 | position_kind_code_raw；公共位置Catalog，入场/复活共用 |
| scene_gateway_area原2 | 当前确认：GATEWAY几何原键引用，DWORD4 | event_area_id_raw；通用传送门查找按数值及种类匹配 |
| C_Ai原5 | 当前布局确认、V15扫描概率参考确认 | 同库证据；原BYTE值保留，读取修正；完整主动选敌未启用 |
| C_Ai原9 | 当前布局确认、V15保持距离概率参考确认 | 同库证据；显式signed候选属性及普通AI资格门；退避位移未启用 |

并未将“参考业务已读清”计作当前业务确认。AI仍为9个confirmed、1个source_key、38个unverified；有界参考槽位从25增加至27，其中AI23、生成4。场景本批具名2列，不宣称其他几何字段、完整出生/复活选择或所有AI状态已还原。

## 样本、端点与原件

本轮先执行Impact默认端口与Zone的`ida:check -- --port 13338`，随后同端点MCP核实模块、完整SHA及基址。

| 样本 | 实际端点 | SHA-256 / ImageBase |
| --- | --- | --- |
| Impact game.bin | 192.168.1.9:13336/mcp | 21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2 / 0x140000000 |
| V15 ZoneServer | 192.168.1.9:13338/mcp | 363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f / 0x400000 |

当前packageindex为`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`，C_Ai V.3/48原文为`bb8335f55d6cd727e25d8443d5498cefb1068d1efdecf4e4cb88a4a874e5525d`。规范库仍为`work/runtime/sqlite/impact_client_18_0_1_58.db`。

本批MCP原始返回、完整反编译/ASM及摘要在以下目录。只读查询未改动打开的IDB；部分反编译None保留原件，没有据此编造类型或字段。

- `work/exports/impact58_21b311448cd9/ai-scene-outer-fields-20261016/`
- `work/exports/v15-server_ff7e039fe330/ai-scene-outer-fields-20261016/`

## 场景用途编号与传送门引用的当前证据

`LoadPosition@0x1411FE230`依次读取key、XYZ、两个float、另一个float，再读取原8到DWORD64，最后原9读入独立字符串。`0x14049C200`查询SceneData208的位置表，按record64与用途50..55比较后复制XYZ到transform translation128/132/136。输入分支0/10/20/30/40/100对应内部51/52/53/54/55/50；本批只确认字段为用途编号，不推断所有编号的业务名称。原9的文本不能误命名为分类值；原5/6/7的完整含义仍待验证。

`LoadGateway@0x1411FD2E0`不分版本先读取原2到DWORD4；6/9/13列布局共同使用该前缀，后面的事件列表/附加参数有版本分支，不能随意共用原序号。`0x1403C6320`、`0x1403D6EC0`经`0x1403C93A0`取得gateway记录，再用record4查询SceneData128的GATEWAY几何，复制其XY。

`LoadEventArea@0x1411FCC90`按种类分别把记录放入SceneData128 GATEWAY、160 NORMAL、112 BORN、192 REVIVE等索引。不同种类的同号记录不是同一索引中的重复。服务端原先先按全event_area的ID匹配再校验种类，会把潜在的跨种类同号当作歧义；Gateway还曾比较数值原键的字符串形式。现在Gateway和NORMAL传送均先按种类限定，再用原client_id匹配，同种类重复继续拒绝。当前规范库未发现GATEWAY/NORMAL跨种类同号配置，不能把该结构修正称为已复现的客户端故障根因。

## 公共位置消费者

新增ClientScenePositionCatalog，从同一只读ClientResourceCatalog按原ordinal读取位置；缓存只读的ID、XY、Z、用途编号、source_row及诊断。ForKind提供按实际用途值筛选，不维护另一个运行资料文件。

ClientSceneEntryCatalog与ClientPlayerReviveCatalog共用该位置读取。入场仍使用明确的本地首个合格位置策略，返回位置用途元数据；复活仍按已存节点/本地首个候选选择。这里没有把用途50..55强行设为官方出生枚举，也没有把出生/复活其它未知列忽略后伪造完整选择算法。

数值等价的重复位置ID（如02与2）统一拒绝，不能因字符串不同而选出两份同ID记录；同种类几何引用也按数值处理。未知用途值保留，不按样本ID或用途白名单排除。非法XYZ、用途原文、重复或缺失原键产生包含场景/节点/源行的诊断。

## AI组外两个参考消费者与源码修正

当前`0x141238660`把原5写BYTE16，原9写BYTE28；V15 `CAiQuery::Deserialize@0xC548F0`分别写BYTE12、BYTE20。字段顺序/布局独立核对，不把旧偏移直接用于当前对象。

V15 `DoSeekEnemy@0xA79350`先检查原5对应BYTE非零，2秒扫描节拍到期后按signed chance与随机值比较，条件为`chance >= draw`；不是战斗技能的严格小于概率规则。随机helper `CRandom::GetShortRand@0x5D3030`反编译None，本次同MCP读取完整ASM，非零Bound分支调用random并idiv取余，Bound100对应0..99。后续还依赖类别/潜行/守卫范围/敌我/排序与混乱状态等，不能仅凭概率字段就宣布完整主动选敌接通。

V15 `CheckKeepDistance@0xA727B0`只处理旧普通怪类型11，有当前敌人，处于近身范围、运行状态允许且signed chance>0，严格`now > last + 3`后更新检查时间并抽取random%100；只有`draw < chance`才计算退避方向/目标并广播移动。近身阈值来自模型width的一半乘0.95，再取平方；原9是概率，不是距离。完整退避还依赖运行flags、GetAwayAngle、SetOppositeEnemyGoal及地形，未在本批擅自启用。

CandidateAiRuntimeDefinition新增显式KeepDistanceChance signed候选属性；普通AI适配门从“Field9任意非零”改为signed正值才需要特殊技能追击资格，避免负signed概率被误作启用。原BYTE与原文仍保留，Field10业务继续未知。

当前整数helper及AI解析器先读uint32再取低BYTE，精确空串为0；原有ClientAiMovementCatalog的byte.TryParse会把原9/10空串当作整个运行定义无效。本批统一修正原2/5/9/10读取：空串0，完整uint32再取低8位；负数、超uint32、非完整数字仍拒绝，不复制CRT宽松前缀解析。规范库319条原始AI行至少有一个相关空BYTE，修正不保证它们全都通过独立的速度/模型/战斗/状态资格。

## 入库与验证

ClientSceneCoreFieldEvidence同时驱动新导入、物理语义列、字段字典及来源校验；ClientAiRuntimeFieldEvidence的同一For入口覆盖新导入和现库原5/9参考证据。调用现有`scene-ai-fields`资料工具，一次来源/样本校验事务内执行2次DDL：

| 目标表 | 行数 | 本批改变的字典记录 | 原ordinal |
| --- | ---: | ---: | --- |
| scene_position | 3299 | 335，confirmed具名 | 8 |
| scene_gateway_area | 11925 | 914，confirmed具名 | 2 |
| data_ai | 5119 | 2，保持unverified | 5、9 |

返回`Confirmed semantic columns renamed: 2`。定向迁移前后逐表数据摘要完全一致，包含行身份、source_row、raw_text和原字段值；字典中只有上表列出的来源记录改变。摘要与前后字段清单保存在本批Impact目录`db-before.json`、`db-after.json`。源payload由现有事务在DDL前逐份校验，不新增全库备份、运行资料副本或PG结构变动。

必要生产/资料工具增量编译通过，0警告0错误；10个修改生产文件的server:reuse:check及规范库字段检查通过，修改文件空白/冲突、文档引用检查完成。日志为`work/tmp/ai-outer-build.log`、`ai-outer-migration.log`、`ai-outer-reuse.log`。本批没有编译测试工程、执行测试、更新重启服务或作实机验收。

已补充/调整测试源码并接已有入口，待集中测试：位置用途/文本序号与重复数值键、GATEWAY/NORMAL同号及零填充引用、入场共用位置读取、真实AI空BYTE、uint32低位转换、signed保持距离资格，既有合成AI夹具的来源绑定也需在集中测试中按当前规则适配，不能放宽生产来源哈希校验。另待覆盖旧快照兼容/新导入往返、不同场景版本、复活已存节点、同种类重复拒绝、正常跨图/传送门及319条原始AI记录的实际能力分布。

本轮读取的区域尺寸/旋转、出生/复活关联其余列、AI原2/3/4/6/7/8/10和尾部等字段没有获得足够新的当前业务证据，继续保留原序号。挥空按用户要求保留待验证，不作为阻碍继续研究其它字段的前置。

本批修改前4篇在用正文完整保存在`docs/history/snapshots/20261016/ai-outer-before/`，路径/SHA在本批Impact目录`documents-before.json`。其它在途改动均保留。
