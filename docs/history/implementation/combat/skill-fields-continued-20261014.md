# C_Spell 剩余字段续查与入库（2026-10-14）

> 本页为前一批记录；[下一批4列](skill-fields-next-batch-20261014.md)已把原10/13/18/26确认并改名，最新56确认/1键/30待确认。

接续[10月13日字段记录](skill-field-followup-20261013.md)，本轮从45列确认、1列技能ID、41列待确认出发，新增确认并物理改名7列。
**当前字段字典为52列confirmed、1列source_key、34列unverified**。本轮也更新了尚未确认列的具体缺口；没有通过改成泛化参数名来减少未知列统计。

## 样本与证据规则

- 当前Impact `game.bin`，基址 `0x140000000`，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- packageindex SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- C_Spell V.16/87列/18,135行，源SHA-256 `aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`。
- 各支线先执行 `ida:check`，通过 `http://192.168.1.9:13336/mcp` 核对模块、完整输入哈希和基址。均使用当前Impact；本轮没有新V15查询或改动IDA数据库。
- 查询前核对规范库表、来源、布局、字段字典和源payload；引用按原client_key/client_id，未将SQLite自增id作游戏ID。
- 原始输出保存在 `work/exports/skill-fields-20261014/{visual,combat,relations,range}/`。视觉支线一次宽扫描达到MCP内部执行限额，空输出不算证据；成功的窄查询单独归档。不是穷举所有间接消费者的证明。

以下地址为本样本VA，RVA等于VA减去上述基址。

## 新确认并物理改名的7列

| 原列 | 新物理SQL名 | 当前用途与边界 |
| ---: | --- | --- |
| 11 | `execution_impact_visual_raw` | 执行视觉事件之后在目标actor/位置展开的主资源，含缩放和形状分支。这里的impact仅指表现展开，不表示伤害落点时间。 |
| 12 | `execution_impact_delay_tenths_raw` | 上述视觉展开的延迟，原值×0.1秒；0直接展开，非0排入计时器。不是角色施法门槛或伤害延迟。 |
| 14 | `execution_impact_secondary_visual_raw` | 与原11同一展开分支的附加资源，受原生形状/位置许可控制；不是第二次伤害或另一Buff。 |
| 20 | `target_hit_visual_raw` | 受击目标的主视觉通道，资源及缩放，使用目标模型挂点；可被缓存资源覆盖。 |
| 21 | `target_hit_secondary_visual_raw` | 受击目标第二视觉通道，事件code2，附源到目标方向计算；不足以命名为暴击特效。 |
| 23 | `target_hit_sound_raw` | 受击目标声音；parser追加.ogg，已追到sound\\目录和实际空间声音播放。 |
| 25 | `cast_preparation_color_ids_raw` | 施法准备的两个颜色表ID，原逗号顺序保留；不是RGB文本或坐标。过渡使用固定0.25/0.0625秒，不来自原24。 |

### 原11/12/14：执行视觉事件到目标展开

`1404D8380`经Spell目录虚槽832取得定义：`1404D9076..1404D908B`复制Spell+116/+120/+124至actor+380/+496/+384；`1404D90FC..1404D9108`复制+136/+140至actor+468/+492。
模型标记入口 `1404E4820`（e%zd）及 `1404D6B20`调用 `1404DDDF0`，要求执行态actor+228=0及第一个视觉事件QWORD+208=1。

`1404DDDF0`读取资源、坐标/目标ID和形状；+384=0时直接调用 `1404DF230`，非0使用vt `1414CB598`排期对象。
`1404DE232`读取秒延迟并转换为1000倍毫秒，交给 `141022730`；多目标/多个点复用同一延迟，并非逐目标叠加。
`1404DF230`解析主资源，目标ID存在时解析其位置；附加资源还需actor虚槽472和形状/位置许可。资源字段清零避免重复展开，组/效果覆写另有资格。

Parser原12的转换为unsigned raw<=9999时×0.1，否则999.9秒；保留原文，不修改超范围原值或将其当统一永久值。
主视觉模型事件和视觉排期的确认不能推广为服务端伤害结算阶段。

### 原20/21/23：受击目标表现

`140438860`处理命中结果actor/技能ID，经 `1404D7830`以Spell虚槽832查定义，将其放入命中payload+24并交给受击actor的 `1404D3C40`。
`1404D4015/1404D40C5`读取+192/+196，主通道事件5/code0；`1404D41C8/1404D41E5`读取+200/+204，第二通道事件5/code2。
`1404DD220`计算方向，`1404E0660`事件5解析受击模型挂点并交给表现组件虚槽24。
命中旗、`1404DD7A0`、形状以及缓存主资源可改变资格；第二通道并非总能独立播放，也不是已确认的暴击标志。

声音在 `1404D3C40`和 `1404D7830`读取Spell string+240，`1404D4513/1404D7FC2`调用 `1402F5660`。
声音入口检查文本、前缀sound\\，坐标全0走全局播放，否则走空间 `140546CB0`。空原文不代表所有其它默认命中声音也必须静音。

### 原25：施法准备颜色

`1404D95E0`经Spell虚槽832取得定义，`1404D9816/1404D9855`读取+276/+280，经颜色目录虚槽1080取得记录DWORD+4，RGB按字节/255归一化。
两项ID均非0才走此分支，`1404D992E`调用源actor的 `1403EA020`记录颜色端点与过渡。
XMM1/XMM2分别来自常数 `14146D060`=0.25和 `14144AD68`=0.0625，与原24+272独立。

## 本轮收窄但仍未确认的列

- **范围/联动动作原42、47–52**：同列在几何与kind19动作复用，继续保留编号。新增闭环：kind19原50/index3复制为actor WORD+1388，`140353A41/140353A5B`把它格式化成s%d；原51/index4为WORD+1390，`140353A97..140353AA6`格式化成L%02d。调用者 `140471E20`在动作转换时调用 `140353A20`。因此原51在该分支是表现挂点，不能改成全表宽度/时长；其它形状及服务端用途仍缺。
- **原30、57/58、60–62**：扩查重叠DWORD/QWORD/SIMD/LEA而不是重复精确WORD扫描。排除 `1403C0DB0/1403EAF60` 的移动碰撞矩阵，`1404C4E10/1404C55E0` 的容器，以及 `1405C2730/1405D0130/1405D0AE0` 的UI/快捷节点。原30的1/2选择攻击标签、3–6选择治疗标签；预览数值 `1407B0240`不读取原30，攻击基数由调用者技能状态+36传入，实际还有7/8/9类型，因此保留未知业务枚举。原57/58/60–62仍无合格消费者，不置0、不套V15名称。
- **原53、66–69**：原53的143个可解析首段都匹配Spell，但121也撞Enchant；原66的42引用全匹配Enchant、8也撞Spell，原67全100，原68含-2及正值；原69的904引用同时撞两库，同名等级前驱只是候选。引用吻合不证明目标/自身、副效果、触发、概率、时长或技能依赖。当前物品虚槽776/+712覆盖链已明确排除。
- **原54**：89条非空为Boss战斗/施法提醒原文；实际提示派发消费者尚未闭环，不能命名为技能名称覆写或实现猜测频道。
- **原74**：已定位合格Spell虚槽832→`1407E14F0`的showNextLevel分支，非0值控制下一等级预览，但不能据此声明升级费用/倍率。
- **原13、18、24、26**：13走+128/+132→`1404E2C20`→actor+464/+488→`1404DDDF0/1404DEA30`，与原14不同；18在 `1404D7830`无覆盖时填充反应参数，但下游枚举未明；24不控制本次颜色过渡；26虽有SkillCutscene文本，未找到播放/资格出口。
- **原84**：parser消费并丢弃的行为已知，原始业务名未知，未臆造“废弃/旧版”字段名。

详细原件分别在visual/confirmed-report.md、combat/combat-field-review.md、relations/notes.md和range目录；资料统计用于优先级与反例核对，不作算法证明。

## 实施、验证和待测

- `ClientSpellFieldEvidence`注册7个语义名、原序号、当前消费者和哈希；更新上述未知列的缺口。新导入与范围迁移继续共用 `ClientSemanticFieldNames`，没有新建并行字段目录。
- `ClientTargetedSkillCatalog`材料化 `CurrentSkillNativePresentationFields`原文出口：保留资源/缩放复合文本、声音与颜色原文，不解析装备/Buff或增加视觉发包。既有伤害、施法资格和命中时间线没有因为字段确认而改变。
- 当前规范库执行公共 `semantic-names ... C_Spell.ini`，实际改名7列并同步字典/布局，保留源payload、原值、原序号和ID；未知列仍保留原名。未修改PG。
- 必要服务端/资料工具增量编译成功，0警告/0错误；3个修改生产文件的 `server:reuse:check`含 `--database`通过。
- `ClientSpellExecutionFieldTests`补齐52列迁移/新导入名单、原文出口前后相等与关键消费者边界断言。**未编译或执行测试项目，待集中测试**，未跑全量/联测/实机，未部署或重启运行服。
- 待集中测试：视觉事件首个/重复及取消，原12零值/正值/解析上界，主/附加资源缺失或被门控，多目标排期，第二命中通道与方向，空声音/空间声音，两颜色ID缺失、RGB与固定过渡，数据数组及Catalog缓存重载。

## 当前34列缺口清单

| 原列 | 当前SQL列 | 具体缺口 |
| ---: | --- | --- |
| 2 | `field_002` | semicolon string vector at+8; resource-like icons observed; qualify actua…<48 chars omitted> |
| 5 | `field_005` | DWORD slots adjacent to action; actual actor consumers and sentinel meanings not …<13 chars omitted> |
| 6 | `field_006` | DWORD slots adjacent to action; actual actor consumers and sentinel meanings not …<13 chars omitted> |
| 8 | `field_008` | packed visual key and scale; identify cast/end/hit attach…<51 chars omitted> |
| 10 | `field_010` | float+112; existing V15/precheck gate candidate; current actor consumer and uni…<15 chars omitted> |
| 13 | `field_013` | packed+128/+132 ->1404E2C20 a5/a8 ->actor+464/+488 ->1…<179 chars omitted> |
| 18 | `field_018` | DWORD+180 fills a hit-result reaction parameter in1404D7830 when incoming overr…<118 chars omitted> |
| 19 | `field_019` | packed resource+184/scale+188; visual phase/attachment…<30 chars omitted> |
| 24 | `field_024` | DWORD+272; not the confirmed original25 color duration (fixed0.25/0.0625 second…<94 chars omitted> |
| 26 | `field_026` | string+288 includes SkillCutscene/NewSkillCutscene source values; runtime play…<89 chars omitted> |
| 30 | `field_030` | DWORD+360; tooltip branches1/2 attack and3..6 heal; current1407B0240 ASM does n…<198 chars omitted> |
| 42 | `field_042` | 14045C7C0 modes7/13 ->486900+160 ray count; modes10/11 count repeat…<121 chars omitted> |
| 47 | `field_047` | mode7/13 spread in degrees:486900+164 ->48A4C1 uses pi/360 and dist…<154 chars omitted> |
| 48 | `field_048` | mode3 geometry layout flag; mode7/13 distribution flag; kind19 1403…<88 chars omitted> |
| 49 | `field_049` | kind19 140353430 passes participant-relative motion index2 to140476…<44 chars omitted> |
| 50 | `field_050` | mode12 14045C7C0 constructs endpoints at center +/- direction*value…<233 chars omitted> |
| 51 | `field_051` | kind19 copies index4 to actor WORD+1390;140353A97..140353AA6 format…<150 chars omitted> |
| 52 | `field_052` | kind19 1404377E0/140437D50 chooses participants (0 both,2 own,other…<93 chars omitted> |
| 53 | `field_053` | $ compound ->DWORD+728/WORD+732/WORD+734; static skill-l…<83 chars omitted> |
| 54 | `field_054` | localizable string+480 has89 nonempty boss battle/cast notice texts;…<126 chars omitted> |
| 57 | `field_057` | WORD+518/+520; current518 direct-displacement scan finds parser only;520 matches…<132 chars omitted> |
| 58 | `field_058` | WORD+518/+520; current518 direct-displacement scan finds parser only;520 matches…<132 chars omitted> |
| 60 | `field_060` | WORD+524; V15 damage variation candidate; current random distribution and applic…<22 chars omitted> |
| 61 | `field_061` | WORD+526; exact-word and overlapping-wide-load/LEA scans still find parser only …<276 chars omitted> |
| 62 | `field_062` | WORD+528; current140659750 belongs to TransportWnd and1408EAFD0/1408EB160 to UI …<339 chars omitted> |
| 64 | `field_064` | 已确认解析布局；当前概率消费者、符号与范围仍缺。 |
| 66 | `field_066` | semicolon DWORD vector+568;42/42 static refs match Enchant,8 also collide…<114 chars omitted> |
| 67 | `field_067` | BYTE+592/DWORD+596 follow42 candidate secondary effects (67=100;68 includes-2); …<141 chars omitted> |
| 68 | `field_068` | BYTE+592/DWORD+596 follow42 candidate secondary effects (67=100;68 includes-2);…<142 chars omitted> |
| 69 | `field_069` | DWORD+600;904 static refs collide with both Spell and Enchant; same-name predec…<110 chars omitted> |
| 72 | `field_072` | WORD+608; preserve raw; matched UI offset helper1407B3540 reads DWORD on other o…<50 chars omitted> |
| 74 | `field_074` | DWORD+612; qualified Spell getter832 ->1407E14F0 showNextLevel branch uses nonz…<138 chars omitted> |
| 76 | `field_076` | WORD+618;1407B49B0/1407E4A30 matches use an override pointer+712 unlike Spell st…<43 chars omitted> |
| 84 | `field_084` | current V16 parser consumes text then discards it; 21 nonempty so…<65 chars omitted> |

下一阶段按上述尚缺消费者继续追；52列确认不表示完整87列或所有职业技能已验收。
