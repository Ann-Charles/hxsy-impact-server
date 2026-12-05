# C_Spell 未确认字段续查（2026-10-13）

最新进展见[2026-10-14剩余27列续查](skill-fields-remaining27-20261014.md)：最新60列confirmed、1列source_key、26列unverified；同日各批另存证据。下文45/41保留本轮历史状态。

本轮新增确认并物理改名5列，当前为 **45列confirmed、1列技能ID、41列unverified**。原87列序号、文本和值保留；没有把布局或V15算法当作当前Impact语义，也没有按技能ID增加成功例外。

## 样本与访问

当前Impact `game.bin`，base=`0x140000000`，SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
packageindex：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
C_Spell V.16/87列/18,135行，SHA-256：
`aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`。

先核对source_tables/source_layouts/field_dictionary/source_payloads，按client_key查询。每次IDA分析先运行ida:check，使用 `http://192.168.1.9:13336/mcp` 核对模块及完整输入哈希。中途一次连接超时后停止依赖查询；用户重启后重新检查身份，再继续，未绕过MCP。本轮没有新V15取证。

原始MCP输出及反编译/汇编片段保存在 `work/exports/skill-field-followup-20261013/`。以下均为此样本VA，RVA为VA减去上述base。

## 新确认并入库的5列

| 原列 | 新物理 SQL 名 | 当前消费者与确认边界 |
| ---: | --- | --- |
| 9 | `execution_visual_variants_raw` | 资源/缩放向量+64/+88；1404D8380经Spell虚槽832取得定义，按源角色body位36–37选择0/1项，再交给1404E2C20建立执行动作和actor+184视觉定义。不是逐项播放的命中序列；组/效果覆盖另判。 |
| 15 | `execution_projectile_visual_raw` | packed键+144/scale+148→actor+336/+500；1404D9950使用此资源派发源至目标的事件9/33及形状分支17/65，1404E0660解析挂点及表现组件。包括形状专属传递表现，不是Buff ID或统一伤害时间。 |
| 35 | `required_form_mask_raw` | 1403C21C0读Spell+388，1403C21CB与actorData+60位与，无交集拒绝并显示TextIndex1467；1403F1E90的自身整数属性默认分支确认key13写+60。要求掩码交集，不是MP/SP消耗，也不要求所有位同时存在。 |
| 36 | `required_cast_item_id_raw` | 1403C2577读取Spell+392到EDX，1403C258C经虚槽776查物品，1403C25A7调用1404B3AB0统计背包内同ID数量。为0拒绝并显示TextIndex1468及物品名+344。仅确认所需物品身份/存在性，不是扣除数量。 |
| 46 | `target_visual_repeat_window_tenths_raw` | Spell+452→actor+480→事件9/33 payload+48；1404E0F30/1404E0F70传入目标组件虚槽64第10参数。虚表1415A26D0前一槽指向14136FDA0；其delay=index/(repeatCount−1)×window×0.1秒，再经14136FC80排期。重复数不足2或未开启重复的分支绕过。不是伤害段数。 |

原35非零样本52409=4仅为核对，确认依据是通用位与消费者。原36任务投放技能引用32416/32417等规范库物品，不以样本ID特判。52333/52334原42=4、原46=2，客户端重复视觉窗是0.2秒；四次视觉对象不自动证明四次伤害。

## 优先列继续保留的边界

- 原42、47–52按模式复用：42在预警7/13是射线数、10/11是环数、kind19是表现选择器；47在7/13是角度、16是空间参数、领域14另走资源表现；48是几何/分布开关或kind19挂点；50在12是完整线段跨度、kind19又是动作参数。本轮复核14045C7C0、140486900、140353430，仍不足以统一命名半径、宽度或段数。
- 原46的视觉时间窗已确认，但 `CandidatePlayerSkillHitExpansion` 仍使用既有V15伤害时间线候选。主hit键分支与当前目标视觉的分母不同；本次只更新语义出口，不调整伤害次数、每击/总量或排期，不以视觉证据宣布伤害算法验收。
- 原57/58、60–62：重新扫描直接位移后，+518/+526仍只有解析写入匹配，其它偏移命中需排除不同对象。1404B1300的+528通过虚槽776读取物品定义，不能用作Spell暴击证据；1408EAFD0的+528属于1175通知。V15的命中/暴击修正仍是候选，当前消费者未确认就不改名。
- 原53复合布局+728/+732/+734确认；精确+734标量命中只有解析器写入，其它同偏移命中有actor/UI/其它序列化对象，尚未找到合格Spell读者，不能声明为子技能ID、等级、概率。
- 直接位移扫描会漏掉指针平移、宽加载和间接访问；没有合格匹配不表示字段无用或应置0。原始扫描包含不同对象及非代码解码候选，不能用匹配数量替代对象资格证明。

## 实施与验证

`ClientSpellFieldEvidence`登记原序号、语义名、消费者和来源哈希，复用 `ClientSemanticFieldNames` 的新导入/范围迁移/字典/数组恢复公共链。Timing、场景、移动表现、执行适配器改用语义常量；`CurrentTargetedSkillDefinition.TargetVisualRepeatWindowRaw`提供原文出口。

当前规范库仅执行 `semantic-names ... C_Spell.ini`：首批4列，随后确认46列再1列，均走现有身份/源payload哈希/事务DDL保护。实际物理列和字典已更新，未改原始值、PG或创建并行运行数据源。

必要服务端/资料工具增量编译0警告/0错误；7个修改生产文件的复用检查含 `--database` 通过，物理列与字典检查一致。未编译测试项目、未运行回归/联测、未部署或重启运行服。

`ClientSpellExecutionFieldTests`补齐45个确认列及形态/物品/时间窗边界，待集中测试。另待测：body0/1与2/3选择、形态交集、物品存在/不足、重复0/1/多次时间窗、原始数组和来源不变、运行Catalog字段缓存随服务更新重载。字段确认不代表物品消耗链或整职业验收。

## 当前41列缺口

| 原列 | 当前 SQL 列 | 尚缺证据 |
| ---: | --- | --- |
| 2 | `field_002` | semicolon string vector at+8; resource-like icons observed; qualify actual icon selection/variant consumers before naming |
| 5 | `field_005` | DWORD slots adjacent to action; actual actor consumers and sentinel meanings not yet qualified |
| 6 | `field_006` | DWORD slots adjacent to action; actual actor consumers and sentinel meanings not yet qualified |
| 8 | `field_008` | packed visual key and scale; identify cast/end/hit attachment stage, not inferred from neighboring original7 |
| 10 | `field_010` | float+112; existing V15/precheck gate candidate; current actor consumer and unit require proof |
| 11 | `field_011` | packed resource key plus optional $ percent scale; visual phase/attachment/owner consumers require proof |
| 12 | `field_012` | unsigned raw<=9999 ->raw*0.1, else999.9; qualify timer start/phase and sentinel semantics |
| 13 | `field_013` | packed resource key plus optional $ percent scale; visual phase/attachment/owner consumers require proof |
| 14 | `field_014` | packed resource key plus optional $ percent scale; visual phase/attachment/owner consumers require proof |
| 18 | `field_018` | DWORD+180 next to the confirmed source anchors and visual speed; current consumer and phase unverified |
| 19 | `field_019` | packed resource key plus optional $ percent scale; visual phase/attachment/owner consumers require proof |
| 20 | `field_020` | packed resource key plus optional $ percent scale; visual phase/attachment/owner consumers require proof |
| 21 | `field_021` | packed resource key plus optional $ percent scale; visual phase/attachment/owner consumers require proof |
| 23 | `field_023` | string has .ogg appended; sound reference layout known, playback phase/empty behavior unverified |
| 24 | `field_024` | DWORD/comma pair/string visual block; qualify phase, coordinate semantics and units |
| 25 | `field_025` | DWORD/comma pair/string visual block; qualify phase, coordinate semantics and units |
| 26 | `field_026` | DWORD/comma pair/string visual block; qualify phase, coordinate semantics and units |
| 30 | `field_030` | DWORD+360; tooltip branches1/2 attack and3..6 heal; full family/dispatch contract unverified; do not call V15 generator type |
| 42 | `field_042` | 14045C7C0 modes7/13 ->486900+160 ray count; modes10/11 count repeated ring warnings; kind19 140353430 instead uses an s%d/L%2d presentation selector; no universal hit count/radius semantic |
| 47 | `field_047` | mode7/13 spread in degrees:486900+164 ->48A4C1 uses pi/360 and distributes rays from -half to +half; mode16 instead uses spatial radius/offset; kind19 indexes motion; universal name and server target inclusion unqualified |
| 48 | `field_048` | mode3 geometry layout flag; mode7/13 distribution flag; kind19 140353430 formats L%02d attachment selector; shape-dependent role, not universal width/angle |
| 49 | `field_049` | kind19 140353430 passes participant-relative motion index2 to1404767E0; other shape consumers/units unqualified |
| 50 | `field_050` | mode12 14045C7C0 constructs endpoints at center +/- direction*value/2 (full line span); kind19 instead passes motion parameter3 to1404767E0; no universal length contract |
| 51 | `field_051` | kind19 copies index4 into actor+1390; subsequent motion consumer/other shape roles unqualified |
| 52 | `field_052` | kind19 1404377E0/140437D50 chooses participants (0 both,2 own,other peer) and140353430 calls140476970 with value==0; complete enum/other shape roles unqualified |
| 53 | `field_053` | $ compound ->DWORD+728/WORD+732/WORD+734; static skill-like references observed; runtime selection/condition/dependent rank consumer needed |
| 54 | `field_054` | localizable string+480; distinguish name override/alternate description and identify active UI consumer |
| 57 | `field_057` | WORD+518/+520; current518 direct-displacement scan finds parser only;520 matches not qualified as Spell; V15 native294/296 ->SSpell306/308, not the hit/critical revisions; actual current role/consumer unqualified |
| 58 | `field_058` | WORD+518/+520; current518 direct-displacement scan finds parser only;520 matches not qualified as Spell; V15 native294/296 ->SSpell306/308, not the hit/critical revisions; actual current role/consumer unqualified |
| 60 | `field_060` | WORD+524; V15 damage variation candidate; current random distribution and application stage unverified |
| 61 | `field_061` | WORD+526; current exact-word direct-displacement scan found parser only, not proof of no indirect consumers; V15 native302 ->SSpell314 ->CalculateHitRate985B80 signed hit revision; current probability consumer/sign/units remain unqualified, V15 does not confirm Impact semantic |
| 62 | `field_062` | WORD+528; current140659750 belongs to TransportWnd and1408EAFD0/1408EB160 to UI event1174, not Spell; V15 native304 ->SSpell316 ->CalculateMagicCriticalRate984FA0 signed critical revision; current probability consumer/sign/stacking remain unqualified, V15 does not confirm Impact semantic |
| 64 | `field_064` | 根效果概率只有BYTE布局；当前概率消费者、符号和范围仍未确认。 |
| 66 | `field_066` | semicolon nonzero DWORD vector+568; identify target/secondary roots versus ordinary root vector+536 |
| 67 | `field_067` | BYTE+592/DWORD+596/DWORD+600; secondary effect relation, probability/duration/source conditions unverified |
| 68 | `field_068` | BYTE+592/DWORD+596/DWORD+600; secondary effect relation, probability/duration/source conditions unverified |
| 69 | `field_069` | BYTE+592/DWORD+596/DWORD+600; secondary effect relation, probability/duration/source conditions unverified |
| 72 | `field_072` | WORD+608; preserve raw; matched UI offset helper1407B3540 reads DWORD on other object, not qualified Spell; not auto-learn or rank |
| 74 | `field_074` | DWORD+612; progression/cost/expenditure role requires current consumer |
| 76 | `field_076` | WORD+618;1407B49B0/1407E4A30 matches use an override pointer+712 unlike Spell string length at+712; rejected as Spell proof |
| 84 | `field_084` | current V16 parser consumes text then discards it; 21 nonempty source rows; do not reassign to next field or invent runtime effect |

下一阶段优先追47–52的分模式目标选择契约、53/66–69的关系及执行阶段、57/58/60–62的宽加载/间接读者，以及职业参数复用。原始40/46盘点保留为历史记录，不能用本轮5列确认宣称剩余字段完成。
