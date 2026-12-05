# 当前技能字段映射与通用执行器依据（2026-10-10）

最新：[2026-10-14剩余27列续查](skill-fields-remaining27-20261014.md)，60列语义确认、1列技能ID、26列待确认；原54文本宏确认、原69扩大依赖用途并兼容旧名迁移。下方日期记录保留各轮历史状态。

2026-10-13续查：[5列新增语义与41列剩余缺口](skill-field-followup-20261013.md)。原9/15/35/36/46已改名入库；最新为45列confirmed、1列source_key、41列unverified。下方87列表保留2026-10-11历史采集状态，不作为最新字段字典。

结论：沿用现有通用效果Runtime与SharedScene伤害/调度核心，把正式Session接到同一执行计划；按目标家族和效果宏扩充处理器，职业资源/形态/分身/召唤通过阶段接口提供。当前字段布局与业务语义分别登记，未知字段保留原值。

当前Impact 18.0.1.58，game.bin SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，资源索引 SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。当前C_Spell V.16/87列 SHA-256 `aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`；C_Enchant V.3/63列 SHA-256 `a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4`。

## 当前87列登记

2026-10-11已将当前语义确认的字段同步为物理SQL列名与字段字典；原始列号和原文保留。
其他未确认列仍保留序号，不宣称87列全部恢复：

| 原SQL列 | 可用业务名称 | 已确认范围 |
| --- | --- | --- |
| `client_id/client_key` | 技能ID | 原客户端引用键，不是自增id |
| `skill_action_id_raw` | 动作选择器 | 模型动作及Motion选择输入，不是KF序列索引或武器模型ID |
| `name_raw` | 名称原文 | 中文显示优先T_Spell_cn |
| `skill_kind_raw` | 技能类型kind | kind2/18职业面板分类；完整枚举含义仍分别核对 |
| `skill_flags_raw` | 技能标志flags | QWORD字段，位义逐项确认 |
| `target_mode_raw` | 目标模式 | 当前parser原7→4、8→5 |
| `weapon_class_mask_raw` | 武器职业掩码 | 主/副武器资格 |
| `base_cooldown_tenths_raw` | 基础冷却 | 正值十分之一秒；最终CD另有修正 |
| `base_max_cast_distance_raw` | 基础最大施放距离 | 距离输入，不是范围伤害半径；最终判定另有尺寸/状态修正 |
| `root_effect_ids_raw` | 根效果ID列表 | 分号分隔，引用C_Enchant；根可转发子图，不等于最终可见buff全集 |
| `effect_duration_tenths_raw` | 根效果基础时长 | 正值十分之一秒；负值及零分支仍分开验证 |
| `death_hint_text_raw` | 死亡应对提示 | 原79列；复活窗口按技能ID读取，当前已确认消费链不属于施法前预警 |
| `main_required_level_raw/sub_required_level_raw` | 主武/副武学习等级 | 学习必要条件；登记及特殊授予另验 |
| `registration_ceiling_raw` | 精通显示阈值 | 当前UI用途，不直接当Formula等级 |

原41现为`area_shape_extent_raw`，按形状解释；当前预警模式16转成角度，不能全表命名为“AOE半径”。
原64为已确认BYTE布局的根效果概率候选，随机判定依据V15；名称/算法证据范围不能由布局升级。
2026-10-10只读规范库例子：52333的动作2364、基础距离25、根120675、原65=50；52334的动作2365、基础距离25、根120678、原65=1。52334最终自身120679来自根内1082转发，不应把原63改存120679。

用户另报告普攻画面表现为空手/竖琴特效。其动作与装备显示研究见[普攻动作复核](../../validation/ordinary-player-action-review-20261010.md)，普攻并不从本表原4读取武器动作。

## 2026-10-11全87列复核

当前规范库共18,135条技能：**40列confirmed、46列unverified、1列source_key**。整批新增14个语义名，包含同批采集链确认的准备动作原3列；随后追加原79死亡应对提示，以及原32、80..83的当前特殊执行分支和参数；MCP恢复后继续确认6个弹道、挂点和动作保持字段。
87列均补充解析位置、状态与具体缺口，字典证据按game/index/source完整哈希绑定。布局或V15候选不升级为当前语义。
原列从1开始，内存偏移相对于Spell定义。非空数只描述原文，空值没有统一改成0。所有值、ID和原始序号保留。

| 原列 | 物理SQL列 | 当前解析类型／位置 | 非空行 | 状态 | 已确认用途／具体缺口 |
| ---: | --- | --- | ---: | --- | --- |
| 1 | `client_key` | DWORD+0 | 18135 | source_key | 原客户端引用键；client_id为其数值形式，库内自增id另存 |
| 2 | `field_002` | vector<string>+8 | 18018 | unverified | 图标样式字符串向量；缺实际UI选图/变体索引消费者，不能只按E前缀命名 |
| 3 | `cast_preparation_action_id_raw` | DWORD+32 (0->FFFFFFFF) | 5345 | confirmed | 准备动作；1404D95E0→组件虚槽224/1404E6BC0读取+32；不同于原4执行动作 |
| 4 | `skill_action_id_raw` | DWORD+36 (0->FFFFFFFF) | 14543 | confirmed | 执行动作及Motion选择；0读成FFFFFFFF，武器普攻另查动作目录 |
| 5 | `field_005` | DWORD+40 | 10 | unverified | 动作相邻DWORD；缺actor消费者与特殊值含义 |
| 6 | `field_006` | DWORD+44 | 13 | unverified | 动作相邻DWORD；缺actor消费者与特殊值含义 |
| 7 | `cast_preparation_visual_raw` | packed DWORD+48 / scale float+52 | 3759 | confirmed | 准备阶段视觉资源及$缩放；14045C7C0→1404E2C20 |
| 8 | `field_008` | packed DWORD+56 / scale float+60 | 2 | unverified | 资源键及$缩放；缺施法/结束/命中阶段与挂接对象 |
| 9 | `field_009` | packed DWORD vector+64 / scale vector+88 | 12893 | unverified | 资源键/缩放成对向量；缺序列时间、拥有者及与原10关系 |
| 10 | `field_010` | float+112 | 8752 | unverified | float+112；V15及现有预检门限只是候选，当前消费者和单位未证实 |
| 11 | `field_011` | packed DWORD+116 / scale float+120 | 2315 | unverified | 资源键及$缩放；缺当前表现阶段、挂点与拥有者调用链 |
| 12 | `field_012` | float+124 (raw*0.1) | 555 | unverified | unsigned≤9999时×0.1，否则999.9；缺计时起点、阶段与sentinel业务含义 |
| 13 | `field_013` | packed DWORD+128 / scale float+132 | 10 | unverified | 资源键及$缩放；缺当前表现阶段、挂点与拥有者调用链 |
| 14 | `field_014` | packed DWORD+136 / scale float+140 | 4 | unverified | 资源键及$缩放；缺当前表现阶段、挂点与拥有者调用链 |
| 15 | `field_015` | packed DWORD+144 / scale float+148 | 3306 | unverified | 资源键及$缩放；缺当前表现阶段、挂点与拥有者调用链 |
| 16 | `execution_source_attachment_points_raw` | vector<string>+152 | 3283 | confirmed | 1404D8380→actor+272→事件9/17/65；1404E0660在施法者模型上解析挂点，1403EC3F0支持技能组覆写 |
| 17 | `execution_visual_speed_raw` | float+176 | 3020 | confirmed | 1404D9950→事件17→141370920→141378950/141378B10；距离÷速度决定表现飞行时间，0在这些分支默认40 |
| 18 | `field_018` | DWORD+180 | 4601 | unverified | 挂接向量邻近float/DWORD；缺阶段关联与单位 |
| 19 | `field_019` | packed DWORD+184 / scale float+188 | 0 | unverified | 资源键及$缩放；缺当前表现阶段、挂点与拥有者调用链 |
| 20 | `field_020` | packed DWORD+192 / scale float+196 | 13156 | unverified | 资源键及$缩放；缺当前表现阶段、挂点与拥有者调用链 |
| 21 | `field_021` | packed DWORD+200 / scale float+204 | 55 | unverified | 资源键及$缩放；缺当前表现阶段、挂点与拥有者调用链 |
| 22 | `execution_target_attachment_point_raw` | string+208 | 13601 | confirmed | 1404D8380→actor+304→事件9/33；1404E0660按目标ID在目标模型上解析，不是原16源挂点 |
| 23 | `field_023` | string+240 (.ogg) | 3382 | unverified | 读取时追加.ogg；缺声音播放阶段与空值行为 |
| 24 | `field_024` | DWORD+272 | 17822 | unverified | 表现块DWORD/逗号二元组/字符串；缺阶段、坐标等用途及单位 |
| 25 | `field_025` | comma pair DWORD+276/+280 | 851 | unverified | 表现块DWORD/逗号二元组/字符串；缺阶段、坐标等用途及单位 |
| 26 | `field_026` | string+288 | 3430 | unverified | 表现块DWORD/逗号二元组/字符串；缺阶段、坐标等用途及单位 |
| 27 | `name_raw` | localized string+320 | 18104 | confirmed | 技能源名称；1407E3060读取标题，中文优先T_Spell_cn |
| 28 | `name_color_code_raw` | DWORD+352 | 6427 | confirmed | 标题颜色代码；1407E3060→140557510→TextColours，不是直接RGBA |
| 29 | `skill_kind_raw` | DWORD+356 | 17544 | confirmed | 职业面板kind2/18；完整枚举仍需逐项核对 |
| 30 | `field_030` | DWORD+360 | 18126 | unverified | 1407E3060按1/2显示伤害、3..6显示治疗；完整枚举与派发未证实，不直接叫V15生成器类型 |
| 31 | `skill_flags_raw` | u64+368 | 18135 | confirmed | 技能标志；字段确认不等于所有位已解释 |
| 32 | `special_execution_selector_raw` | DWORD+376 | 18135 | confirmed | 1403C1AE0／1403DB050选择特殊预检、Buff条件及技能替换；1405CDF20选择变体／基础技能；不是目标模式 |
| 33 | `target_mode_raw` | DWORD+380 (7->4/8->5) | 18125 | confirmed | 目标模式；parser7→4、8→5，14052F2F0据此派发 |
| 34 | `weapon_class_mask_raw` | DWORD+384 | 18135 | confirmed | 主／副武器职业掩码；资格另判 |
| 35 | `field_035` | DWORD+388 | 18135 | unverified | V15资源/施法消耗仅参考；缺当前成本来源、单位和扣除阶段 |
| 36 | `field_036` | DWORD+392 | 40 | unverified | V15资源/施法消耗仅参考；缺当前成本来源、单位和扣除阶段 |
| 37 | `cast_warning_base_tenths_raw` | DWORD+396 | 5349 | confirmed | 预警时间基础；(原37−原86)×0.1秒，不是最终施法时间 |
| 38 | `base_cooldown_tenths_raw` | DWORD+400 | 14832 | confirmed | 基础冷却×0.1秒；最终冷却另有修正 |
| 39 | `area_shape_mode_raw` | DWORD+404 | 16283 | confirmed | 区域形状模式；14045C7C0构造预警几何，14052F2F0也据此选请求路径 |
| 40 | `base_max_cast_distance_raw` | float+408 | 13850 | confirmed | 基础最大施放距离；1404EBEBB→1403C1950，不是范围半径 |
| 41 | `area_shape_extent_raw` | float+412 | 11531 | confirmed | 形状尺寸；部分分支加1.2，模式16转弧度，不能全表当AOE半径 |
| 42 | `field_042` | vector<int>+416 item0 | 1469 | unverified | 预警7/13为射线数、10/11为重复环形预警数；kind19复用于表现选择器；不能全表命名段数 |
| 43 | `projectile_repeat_spacing_raw` | float+440 | 1307 | confirmed | 141378B10沿路径按间距生成重复表现，0在该分支默认速度×0.1；单弹道分支不消费，不是伤害段数 |
| 44 | `action_hold_duration_tenths_raw` | float+444 (raw*0.1) | 4 | confirmed | raw×0.1秒；1404E2320建立保持起止时间，1404E4790到期解除；不是预警时间或镜头震动 |
| 45 | `action_hold_action_id_raw` | DWORD+448 | 4 | confirmed | 1404E2320保存动作ID，1404E4790→140471AC0到保持起点触发，经模型动作资格检查 |
| 46 | `field_046` | DWORD+452 | 105 | unverified | DWORD+452→actor+480→事件9/33 DWORD11；重复目标表现进入14136FDA0，完整分支契约仍待资格 |
| 47 | `field_047` | vector<int>+456 item0 | 1078 | unverified | 预警7/13为总展开角度，乘π/360得到半角；16为空间距离输入；kind19为动作索引；缺全表契约 |
| 48 | `field_048` | vector<int>+456 item1 | 818 | unverified | 预警3几何布局、7/13分布标志；kind19为L%02d挂点选择器；不能统一称宽度或角度 |
| 49 | `field_049` | vector<int>+456 item2 | 893 | unverified | kind19参与者相对动作索引传给1404767E0；其它模式、单位与完整动作映射待追 |
| 50 | `field_050` | vector<int>+456 item3 | 268 | unverified | 预警12为完整线段跨度，中心±方向×值/2；kind19复用为动作参数；不能全表称长度 |
| 51 | `field_051` | vector<int>+456 item4 | 268 | unverified | kind19复制到actor+1390；后续消费、其它模式待追 |
| 52 | `field_052` | vector<int>+456 item5 | 16 | unverified | kind19选择双方／自己／对方，并用于组件布尔状态；完整枚举及其它模式待追 |
| 53 | `field_053` | compound DWORD+728/WORD+732/+734 | 145 | unverified | $分解为ID样式DWORD和两WORD；缺关联技能选择条件与等级消费者 |
| 54 | `field_054` | localized string+480 | 89 | unverified | 可本地化字符串；缺名称覆写/另一说明的UI资格 |
| 55 | `element_code_raw` | DWORD+512 | 17112 | confirmed | 元素代码；0物理/1风/2火/3雷/4冰/5圣光/6暗；7尚无当前标签证据 |
| 56 | `attack_coefficient_percent_raw` | WORD+516 | 12865 | confirmed | 攻击系数×attackInput×0.01；1407B0240 |
| 57 | `field_057` | WORD+518 | 112 | unverified | 当前直接偏移扫描仅解析器；V15相应位置用于额外基础能力选择，不是旧猜测的暴击率；当前消费者待证 |
| 58 | `field_058` | WORD+520 | 114 | unverified | 当前匹配对象未资格为Spell；V15相应位置用于额外基础能力百分比；当前消费者待证 |
| 59 | `formula_coefficient_percent_raw` | WORD+522 | 12826 | confirmed | 公式系数×选定SpellFormula记录+4×0.01；1407B0240 |
| 60 | `field_060` | WORD+524 | 12453 | unverified | V15伤害波动仅候选；缺当前随机分布与应用阶段 |
| 61 | `field_061` | WORD+526 | 8743 | unverified | 当前精确WORD偏移扫描仅解析器，不代表无间接消费者；V15 signed命中修正仍缺Impact实际消费/单位 |
| 62 | `field_062` | WORD+528 | 265 | unverified | 当前+528命中已排除TransportWnd及1174事件UI对象；V15 signed暴击率修正仍缺Impact消费者与叠算阶段 |
| 63 | `root_effect_ids_raw` | vector<int>+536 | 16954 | confirmed | 分号根效果ID向量；引用C_Enchant，不是宏或最终Buff全集 |
| 64 | `field_064` | BYTE+560 | 16967 | unverified | BYTE布局确定；当前随机比较、符号及概率范围未证实 |
| 65 | `effect_duration_tenths_raw` | DWORD+564 | 14199 | confirmed | 根效果正值时长×0.1秒；负值/零/永久分支仍分别资格 |
| 66 | `field_066` | vector<int>+568 | 42 | unverified | 分号非零ID向量；副效果/对目标或自身分支资格以及与原63的关系未证实 |
| 67 | `field_067` | BYTE+592 | 42 | unverified | BYTE/DWORD/DWORD；副效果、概率、时长或条件关系缺当前消费者 |
| 68 | `field_068` | DWORD+596 | 42 | unverified | BYTE/DWORD/DWORD；副效果、概率、时长或条件关系缺当前消费者 |
| 69 | `field_069` | DWORD+600 | 904 | unverified | BYTE/DWORD/DWORD；副效果、概率、时长或条件关系缺当前消费者 |
| 70 | `main_required_level_raw` | WORD+604 | 3557 | confirmed | 主武学习必要等级；登记及授予另判 |
| 71 | `sub_required_level_raw` | WORD+606 | 524 | confirmed | 副武学习必要等级；未知与无副手分开 |
| 72 | `field_072` | WORD+608 | 670 | unverified | 保留WORD；1407B3540的+608命中实际读其它对象DWORD，不能当Spell证据，不称自动学习/阶数 |
| 73 | `registration_ceiling_raw` | WORD+610 | 8500 | confirmed | 登记值精通显示阈值；不能直接当执行等级 |
| 74 | `field_074` | DWORD+612 | 1 | unverified | DWORD+612；成长/花费/消耗用途缺当前消费者 |
| 75 | `spell_group_key_raw` | WORD+616 | 8777 | confirmed | 技能组键；组加成kind14及其它消费者分别解释 |
| 76 | `field_076` | WORD+618 | 1214 | unverified | 1407B49B0/1407E4A30的+618属于带+712覆写指针的其它对象，已排除为Spell证据 |
| 77 | `description_raw` | localized string+624 | 16260 | confirmed | 主说明文本；1407E3060读取+624，伤害标题另算 |
| 78 | `effect_description_raw` | localized string+656 | 14269 | confirmed | 效果说明模板；14079EDF0读取+656、展开#49等，由1407E3060显示 |
| 79 | `death_hint_text_raw` | localized string+696 | 2751 | confirmed | 140410640→ReviveMenuUI1059→140629BF0→1406298A0；按技能ID读取+696，显示死亡后的应对建议 |
| 80 | `special_parameter_0_raw` | map+752/+768 key0 | 268 | confirmed | 当前按分支消费Buff／候选技能／变体向量，kind19消费动作掩码位；不统一当资源成本 |
| 81 | `special_parameter_1_raw` | map+752/+768 key1 | 206 | confirmed | 当前按分支消费Buff层数门限、序列token1，kind19消费相对位置向量 |
| 82 | `special_parameter_2_raw` | map+752/+768 key2 | 156 | confirmed | 当前按分支消费替换／基础技能、Buff／token2，kind19消费按参与者索引的动作ID |
| 83 | `special_parameter_3_raw` | map+752/+768 key3 | 103 | confirmed | 当前按分支消费第二Buff层数门限，kind19通过1411EF780消费原字符串；不强制全表为整数 |
| 84 | `field_084` | text consumed/discarded | 21 | unverified | V16解析器读入后丢弃；21行非空，不能挪给原85或擅自当效果 |
| 85 | `cast_warning_visual_raw` | packed DWORD+736 | 80 | confirmed | 预警视觉资源原文；14041C570编码资源键，14045C7C0按目标模式摆放 |
| 86 | `cast_warning_offset_tenths_raw` | DWORD+740 | 45 | confirmed | 预警时间偏移；原37减此值形成持续时间，部分分支按100×offset调度 |
| 87 | `tooltip_tier_code_raw` | DWORD+744 | 18122 | confirmed | 提示框档位标签；1/2/3选11915/11916/11917，3显示星耀；不是伤害段数 |

本批当前IDA证据：13336握手通过；每条py_eval断言game.bin模块与页首完整SHA-256。
解析器VA`0x1411EC750`／RVA`0x11EC750`分页读到原ID及所有87列路径；原件位于`work/exports/skill-remaining-fields-20261011/`的`parser-*.json`、`window-*.json`、`follow-1411ec750-1204.json`。
提示框`0x1407E3060`／RVA`0x7E3060`、效果说明`0x14079EDF0`／RVA`0x79EDF0`、目标派发`0x14052F2F0`／RVA`0x52F2F0`、预警`0x14045C7C0`／RVA`0x45C7C0`、资源编码`0x14041C570`／RVA`0x41C570`用于新增语义。预警几何构造`0x140486440/0x1404865A0`也已读取。
准备动作原3列复核：`0x1404D95E0`取得当前Spell，检查动作+32/视觉+48，再通过组件虚槽+224选择动作；`0x1404E6BC0`读取Spell+32并做可用动作校验。原件`preparation-*-full.json`；完整角色准备门控链另见采集动作模块记录。
上述VA均为本页Impact样本、base`0x140000000`。`follow-*.json`、`detail-*.json`、`final-trace-1407e3060.json`保存消费者上下文，旧六列公式/距离/根引用复用既有同哈希证据。
偏移扫描`offset-skill-ui.json`仅定位候选；+608/+618等命中已排除其它对象。`offset-filtered.json`大输出截断，未当完整覆盖证据。原79旧候选`0x1407A29C0`未资格为Spell，后续完整上下文排除为当前证据；实际死亡窗口消费链见下节。

优先续追缺口：原32各枚举的完整职业生命周期；原53关联技能条件；原57/58额外基础能力候选、原61/62命中／暴击修正候选及原60随机波动；原66..69副效果目标；六元形状／动作复用参数与真实选敌算法。表现列继续按准备、执行、命中、结束及挂点／音效时机资格消费者。
列名确认不代表全部位、全部枚举或官服战斗公式均已完成。原41现在叫形状尺寸；模式16使用角度，现有圆形选敌仍是独立候选策略。原87为提示档位，源核炮的3显示星耀，不代表三段伤害。

## 2026-10-11剩余57列优先续追

问题：用户要求优先确认范围参数、暴击修正、关联技能和职业特殊参数；本轮从29个已确认字段继续。
结果：**新增5列当前语义，真实改名入规范库；其余52列继续保持unverified**。完整87列矩阵已同步，
不把预警几何局部用途、V15业务或同偏移的其它对象升级为当前字段确认。

### 当前职业特殊分支与四个参数

| 原列 | 真实SQL列 | 当前已确认的契约 |
| ---: | --- | --- |
| 32 | `special_execution_selector_raw` | DWORD+376选择特殊预检、技能替换、职业变体；目标模式是独立的原33 |
| 80 | `special_parameter_0_raw` | key0；Buff、候选技能、变体、动作掩码等，具体意义随分支改变 |
| 81 | `special_parameter_1_raw` | key1；Buff层数门限、序列token、相对位置向量等 |
| 82 | `special_parameter_2_raw` | key2；候选／基础技能、Buff、序列token、参与者动作ID等 |
| 83 | `special_parameter_3_raw` | key3；第二Buff门限或kind19的原字符串参数等 |

Impact已资格的Spell目录虚槽+832将当前定义传给`0x1403C1AE0`、`0x1403DB050`等。
解析器`0x1411EC750→0x1411EC390`把80..83同时存入整数向量map+752和原字符串map+768；
字符串map解析证据复用[此前同哈希完整尾部复核](skill-fury-chain-20261009.md#当前-c_spell-原80与整数变量map)。
本轮补齐实际消费者，而非仅凭map布局改名。

| 当前使用条件 | key0／key1／key2／key3的已确认使用方式 | 消费者VA |
| --- | --- | --- |
| selector27，weapon mask含0x4000 | effect0、要求层数1、effect2、要求层数3；读取实际Buff层数进行资格判断 | `0x1403C1AE0` |
| selector27，mask含0x8000 | key0..2按位置比较角色保存的三个token；0有条件跳过，不能把序列去重排序 | `0x1403C1AE0` |
| selector27，mask含0x10000 | key0查效果，key1作为层数门限 | `0x1403C1AE0` |
| selector28，mask含0x4000 | key0效果列表、key1阈值、key2候选技能；按候选的资格与冷却选择实际施法ID | `0x1403C1AE0/0x1403DB050` |
| selector28，mask含0x8000 | key0候选技能，候选key0..2与角色三个token比较 | `0x1403DB050/0x140A6D350` |
| selector30 | key0按槽位索引变体技能，空位零不能删除 | `0x1405CDF20` |
| selector31／32 | key0效果资格；selector32的key2查基础技能 | `0x1403C1AE0/0x1405CDF20` |
| kind19的脚本表现链 | key0向量元素转成动作掩码位；key1作为相对位置向量；key2按参与者槽索引动作ID；key3读取原字符串送组件 | `0x140353430/0x1404377E0/0x140437D50/0x14045FC00` |

字段名称确认的是**上下文特殊参数**。怒气、影子、元素蓄积等其它selector的完整状态机、
每个token的业务名称及所有单位仍分别验证；本批没有宣称所有职业机制已接入。
特别是`0x1411EF6E0`：单元素取唯一值，多元素执行`rand()%count`；
`0x1411EF7D0`返回完整有序向量，`0x1411EF780`返回原字符串。
现有Variables Catalog明确支持完整整数子集，`.First()`是已有资源策略选择；
不能据此将所有参数消费者改成首项，也不能将字符串参数静默当0。

### 当前范围参数的条件含义

预警入口`0x14045C7C0`取得Spell后，按原39形状分支构造几何。
本轮继续读取构造器、虚表+32网格消费者及角度调用汇编，区分画面预警和服务端实际选敌。

| 原列／条件 | 当前读清的局部用途 | 尚缺的全表契约 |
| --- | --- | --- |
| 42，形状7/13 | `0x140486900`写shape+160；`0x14048A300/0x14048FF80`循环生成射线／条带数量 | kind19用作s%d／L%2d表现选择器；不能全表命名伤害段数 |
| 42，形状10/11 | 重复生成环形预警；0或缺项默认1 | 预警数量不证明伤害次数 |
| 47，形状7/13 | 总展开角度，单位度；shape+164→`0x14048A4C1`乘π/360得到半角，角度非零时第i条为`2*half*i/(count-1)-half` | 形状16复用为空间距离输入，kind19复用为动作索引 |
| 48，形状3／7／13 | 几何布局／分布标志；构造器将`value==0`写入布尔位 | kind19格式化为L%02d挂点，不是通用宽度 |
| 50，形状12 | 在中心两侧各取`direction*value/2`构造完整线段；横向尺寸另取原41+上下文修正+1.2 | kind19向动作组件传参数3，不能全表命名长度 |
| 49／51，kind19 | 参数2相对参与者槽形成动作索引；参数4写actor+1390 | 后续动作映射与其它形状消费者未完整资格 |
| 52，kind19 | 0/缺项作用双方、2作用自己、其它分支作用对方；另以value==0设置组件状态 | 其它枚举与状态语义仍缺证据 |

角度常量通过MCP读取字节确认：`0x141449930=0.00872664712369442`（π/360），
加速路径`0x1414C9438=0.0027777778450399637`（1/360）。不能把原47误写为“半角值”，
也不能从decompile遗漏的XMM参数推断构造器只接收位置。
原43进入actor+296及表现覆写；原44×0.1、原45参与带`sh`动作标记的虚槽+592调用，
但虚函数最终职责尚未资格，因此保留序号，未臆定为弹道速度／震屏时间／震屏强度。

### 暴击与关联技能：V15参考及当前缺口

独立MCP13338样本为`ZoneServer`，SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，base`0x400000`。
本轮先执行`ida:check -- --port 13338`，各查询断言实际模块及完整输入哈希。
以下是**V15已确认／Impact待验证**，不是当前字段改名依据。

| 相应原列 | V15解析与加载位置 | V15实际消费者 |
| ---: | --- | --- |
| 57/58 | `CSpellQuery::Deserialize 0xC1CD40`写native WORD+294/+296；`LoadAllSpellData 0x8C4940`复制到SSpell WORD+306/+308 | `CalculateMagicSkillDamage 0x9878D0`汇编`0x987FF8..0x988060`：非零选择器且攻击者为角色时，selector1保留当时xmm1输入，其它调用GetBaseAbility(selector)，按rate/100附加基础能力伤害；完整基础能力枚举另验 |
| 61 | native WORD+302→SSpell WORD+314 | `CalculateHitRate 0x985B80`按signed读取，加入基础参数+攻击方命中、减去目标闪避，另有角色／组修正及下限 |
| 62 | native WORD+304→SSpell WORD+316 | `CalculateMagicCriticalRate 0x984FA0`按signed读取，加入暴击率通道，另含武器／种类／技能组／元素条件，最终round(rate*100)限制到0..10000 |
| 53 | native DWORD+360、WORD+364/+366→SSpell WORD+392/+394、BYTE+396；加载后按ID解析追加技能指针+384，拒绝本体自引用及缺失ID | `ISpell::OnHitLifeExtraSpell 0xA9B580`校验caster/victim、追加技能、当前生成器及触发计数；上限+394大于ISpell计数+178才追加并递增；`CastExtraSpell 0xA9B1F0`按追加技能生成器派发，+396布尔进入SFlag位4 |

由此撤销旧矩阵“57/58命中／暴击、61/62额外属性”的位置猜测。
上述基础能力枚举、公式和标志位仍只属于V15样本；不能拿它们替代Impact概率算法或网络结果位。
原53中段在V15是追加触发次数上限，**不是从$1/$5外观直接猜测的追加技能等级**；
最后段目前只证明进入SFlag位4，未命名为施法对象或概率。

当前Impact原53仍为DWORD+728／WORD+732/+734；静态源出现`技能ID$数值$数值`。
本轮直接位移扫描+734仅找到解析器，+728/+732匹配中已排除网络结构、Actor属性与UI对象；
不能把所有同偏移读取当Spell，也不能把有限扫描当作“全程序绝无消费者”。
原57+518直接位移扫描仅解析器，原58+520候选尚未资格。
原61/62本轮没有完成当前概率消费者资格，四列与原53继续保留unverified。

### 迁移、验证与暂停点

`ClientSpellFieldEvidence`同批更新真实列名、全部87条字典证据及细化缺口；
既有源码注册使新导入与原子迁移共用这些名称，Resource Catalog继续原列顺序读取，
Variables Catalog使用具名索引并记录三种当前参数读取方式的差别。
字段确认没有引入按技能ID成功例外，也未修改现有伤害／职业生命周期策略。

规范库实际改名5项：34 confirmed、52 unverified、1 source_key。
备份`work/runtime/sqlite/backups/impact-client-spell-priority57-20261011-before.db`；
前后18,135条记录摘要均为`7ff4695c38ec52b91268676daaf94875b12237bb4f01152af927272ee318d1fb`，
源BLOB仍为页首C_Spell完整SHA；重复迁移0项且LastWriteTimeUtc不变。
编译0警告/0错误，三个直接组通过：当前技能字段原子迁移、公共语义迁移、完整当前Fury资料消费者。
验证涵盖物理列／字典、新导入、原序列／参数读取保持、不同样本拒绝、重复迁移不改写、DDL整批回滚。

本轮Impact MCP成功读取的原件：`work/exports/skill-priority57-20261011/`的
`area-hook-link-untruncated.json`、`shape-constructors-special.json`、`parameters-untruncated.json`、
`parameter-getter-xrefs.json`、`parameter-vector-shape-full.json`、`special-phases-angle-asm.json`、
`string-map-scripted-motion.json`。这些已核对END及空stderr；工具截断的响应经其提供的MCP下载URL取回，
不使用截断正文宣称完整覆盖。偏移扫描`priority-offsets-full.json`仅定位候选。
V15原件`v15-parser-loader-untruncated.json`、`v15-crit-hit-data.json`、`v15-damage-linked-offsets.json`、
`v15-extra-spell-damage-asm.json`、`v15-extra-spell-asm.json`、`v15-cast-extra-asm.json`。
部分V15 decompile返回None，相关结论依据后续实际汇编，不能把None或END当作成功反编译。
本节当前地址均为本页Impact样本VA，RVA=VA−`0x140000000`；V15 RVA=VA−`0x400000`，不混用。

后续当前虚表／概率／关联资格查询在MCP13336握手阶段超时：
`work/logs/20261011/skill-priority57-qualify.log`。
已明确通知用户并停止依赖该端点的新分析，未改用UI或直接读取IDA数据库。
独立13338已握手并核对身份，可完成以上V15参考研究；13336恢复后先重新`ida:check`再追当前消费者。
日志`work/logs/20261011/skill-priority57-{ida-check,v15-check,build,tools-build,tests,apply,repeat,reuse}.log`
及`skill-priority57-{before,after}.json`。本轮没有运行重启、全量检查或提交推送。

## 2026-10-11原79列死亡应对提示

用户截图中的“請閃避技能，或請穿戴火焰屬性的身體裝備”等文字，原79列共2,751条非空。
当前Impact MCP13336确认其显示在**死亡后的复活窗口**，据此命名为`death_hint_text_raw`。
这是静态应对建议文本；本链没有按Boss类型过滤，也没有在技能准备阶段发布该文本，不能据此将其命名为“Boss施法提醒”。

```text
140410640：消息对象WORD+32 / DWORD+36
 -> ReviveMenuUI内部事件1059（0x423），携带提示类型及技能ID
 -> 140629BF0：type=事件WORD+8，skillId=DWORD+16
 -> 1406298A0：type0通过资料目录虚槽+832取得Spell
 -> 复制Spell string+696（length+712、capacity+720）
 -> 14057B0E0：设置ReviveMenuUI+344的文本
```

窗口`0x1406290D0`／RVA`0x6290D0`将+344（QWORD索引43）绑定到
`/Background/Embed/InfoBG/content`，源码路径为`ReviveMenuUI.cpp`。
`0x140629040`／RVA`0x629040`析构同一窗口；其vtable`0x1414D8D88`的消息槽为`0x140629BF0`。
`0x1406298A0`／RVA`0x6298A0`仅在type0且技能提示非空时使用原79；空文本回退T_TextIndex760/761，
type1/2也走通用提示，特定角色状态另可覆写为7861。1059是窗口内部事件号，未当作网络RMI编号。

上述地址全部为页首当前Impact样本，base`0x140000000`，无V15推导。
原件：`work/exports/skill-warning79-20261011/warning-{consumer-full,caller-full,event1059-producers,revive-proof,widget-proof}.json`；
`string79-lea.json`及`candidates-*.json`仅作为定位过程，结论来自已资格的完整消费者。
字典与物理列同步迁移，新导入复用同一证据注册；原字段顺序、原文及归档不变。

## 效果表执行字段

| C_Enchant原列 | 当前映射 | 消费约定 |
| --- | --- | --- |
| 1 | 原效果ID | 与C_Spell分开命名空间 |
| 8 / 9 | kind / flags | 当前布局；业务位义按明确消费者执行 |
| 10..16 / 17..23 / 24..30 / 31..37 | 四个槽，每槽宏ID＋6个参数 | 保留slot与原参数；部分命令含资源字符串，不能全部转数值 |
| 38 | 周期tenths原值 | 周期与图标duration分开；当前零值的候选无周期sentinel另记 |
| 39 / 40 / 41 | 冲突group / priority / 原stack cap | 替换、叠加、刷新和回滚由效果生命周期处理 |
| 42 | 移入event map的槽向量 | 在原槽位置标记事件，不按压缩宏列表索引 |
| 43 / 44 | 事件kind / 概率 | Attack/Hit等时机分开；不能只执行Start而忽略事件 |

当前C_Enchant parser0x14121AFC0/RVA0x121AFC0；消费入口ClientCombatEffectCatalog和ClientCombatEffectProgramCatalog。四槽、事件槽、完整根向量与子图是复用核心。其余效果列也保留原文；当前模板kind/flags的完整合法性并未由“入库”证明。

## 本轮V15 MCP实证

样本：V15 ZoneServer，imagebase0x400000，输入完整SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`；授权参考包SHA-256 `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。端点http://127.0.0.1:13338/mcp。分析前执行uv run --frozen task ida:check -- --port 13338，三批查询内再次断言模块与输入哈希。没有用旧枚举当当前枚举。

| V15函数 | VA / RVA | 本轮验证 |
| --- | --- | --- |
| CSpellFactory.InitSpellTable | 0x5F0B00 / 0x1F0B00 | 完整174行伪代码及汇编；按short类型注册0..24共25个键 |
| CSpellGenerator.Book / GetGenerator | 0x5F0AD0 / 0x1F0AD0；0x5ECCB0 / 0x1ECCB0 | 完整10/14行及汇编；map<short,ISpellGenerator*>登记/查找 |
| CSpellGenerator.Generate | 0x5ECCF0 / 0x1ECCF0 | 完整60行；查类型对应generator，再调其虚槽+0x10 |
| CSpellGeneratorImpl<CSpellToLife>.operator | 0x5F2FD0 / 0x1F2FD0 | 完整51行；保存本次spell_data/reference、caster/target/node，复用ISpell基类 |
| CSpellFactory.CastToLife | 0x5EFE40 / 0x1EFE40 | 总358条汇编，调用窗口5F022C取SSpellData+0x24的signed BYTE作为generator type |
| ISpell.OnCast / OnCastDown | 0xAA47D0 / 0x6A47D0；0xA9E1F0 / 0x69E1F0 | 完整函数call索引543/381条汇编；公共阶段调用资源/职业helper |

V15 generator键与当前TargetMode/DefinitionSelector是不同维度。尤其旧SSpellData+0x24生成器type不能直接复制为Impact原33目标模式；当前原30整体语义仍待核对。

### V15实际生成器注册表

| 旧键 | 实际注册对象 |
| ---: | --- |
| 0 | SpellToLifeG |
| 1 | SpellToLocationG |
| 2 | SpellToDirectionG |
| 3 | SpellToNowhereG |
| 4 | SpellToNearbyG |
| 5 | SpellToCrossG |
| 6 | SpellToSectorG |
| 7 | SpellToDirectionRayG |
| 8 | SpellToDirectionTwoLinesG |
| 9 | SpellToScatterG |
| 10 | SpellToChainG |
| 11 | SpellToAnnulusG |
| 12 | SpellToAnnulusG |
| 13 | SpellToAnnulusFlyG |
| 14 | SpellToAnnulusFlyG |
| 15 | SpellToHorizontalKeepG |
| 16 | SpellToHorizontalKeepG |
| 17 | SpellToLifeCrossG |
| 18 | SpellToLocationKeepG |
| 19 | SpellToDirectionKeepG |
| 20 | SocialSpellG |
| 21 | SpellToHalfCircleG |
| 22 | SpellToLineEndKeepG |
| 23 | SpellToAreaChainG |
| 24 | SpellToOutsideCircleG |

25个注册键对应22个对象，11/12、13/14、15/16分别共享对象。Init中共享对象自己的type字段会被后一次登记写入，不能据注册表假定每个键有独立状态。这里确认的是注册与调度结构；各种形状的完整几何算法尚未全部读取。

### V15职业差异放在公共阶段的钩子

| 钩子 | VA / RVA | 已确认条件/行为 |
| --- | --- | --- |
| GetFury | 0xA9DE20 / 0x69DE20 | selector1，角色，Variables key0 first int加入怒气；本入口上限100并创建衰减事件 |
| GetVoid | 0xA9DB80 / 0x69DB80 | selector2，角色，key0 low signed WORD交AddVoidSpell；特殊队尾消费另有CheckCanCast/Pop阶段 |
| GetGrudge | 0xA9DD20 / 0x69DD20 | selector7，角色且CheckForm(4)为false；key0加入、上限100并通知 |
| GetBloodEnergy | 0xA9DC20 / 0x69DC20 | selector29，角色且CheckForm(128)为false；key0加入、上限10并通知 |
| GetElementSpellBuff | 0xA9D970 / 0x69D970 | selector4且角色；完整115条汇编；key1概率、key2效果ID、key3时长；随机后交同一EffectToLife |
| GetMagicBulletBuff | 0xAA04F0 / 0x6A04F0 | selector5且角色；完整90条汇编；GetMagicBulletEnchantForSelf选效果，角色当前技能等级、旧duration50交同一EffectToLife |
| SetKagemushaBuff | 0xA9F150 / 0x69F150 | selector9且角色/分身对象存在；完整137条汇编；key1效果ID、key2时长（0→-1）、key3选择caster来源，target为分身，交同一EffectToLife |

上述三钩子Hex-Rays失败后在同一13338 MCP补读完整汇编。元素分支实际probability<rand%100才跳过，不能擅改成概率0必定不执行；missing-key fallback与empty vector也不得混成一件事。这里不引入旧效果ID、duration50或旧selector作为当前已确认常量。

OnCast实际调用Fury@AA4BCF、Void@AA4BD7、Element@AA4BFD、MagicBullet@AA4C05、Kagemusha@AA4C0D、Grudge@AA4C15、Blood@AA4C1D。OnCastDown的A9E89D才UseShurikenEnergy；资源准备、增加、消耗发生在不同阶段，不能统一接收请求就扣一次资源，也不能将打断统一退款。此前完整业务见[V15资源与打断](../../research/v15/v15-cast-resource-interruption-reconstruction.md)及[V15职业恢复/虚无队尾](../../research/v15/v15-profession-resource-reconstruction.md)。

本轮原件：work/exports/v15-server_ff7e039fe330/skill-executor-inventory-20261010/v15-generator-and-profession-phases.json、v15-target-registry.json、v15-profession-hooks.json及对应job；检查日志work/tmp/skill-inventory-20261010/v15-check.log。三个结果isError=false、stderr为空、输出包含END，未报告MCP输出截断。

## 实施结构：一个执行计划，按家族与钩子扩展

```text
当前只读Catalog -> SkillDefinition（保留未知原字段与来源）
  -> 登记/Formula选行 + ProfessionHooks.Prepare
  -> TargetHandler（实体/自身/位置/方向/链式/持续区域等）
  -> CastSchedule（预施法/门控/CD/蓄力/打断）
  -> ProfessionHooks.OnCast / OnCastDown / FirstImpact
  -> 通用Impact（按切片顺序：触发 -> 伤害/治疗 -> 根效果图）
  -> Effects（条件 / Start / Once / Periodic / Event / RollBack）
  -> 原子提交HP、资源、效果台账、耐久事务
  -> 通知与AOI / 到期清理
```

上图是当前实现收口决策，部分已有，正式Session全家族尚未接通。需要的接口建议为IProfessionSkillHooks（准备与各阶段）、ISkillTargetHandler、ISkillImpactHandler；它们只产生有来源的执行/事务计划，Scene统一提交和发布。不是每职业另写完整施法类，也不按技能名称写switch。

| 共用职责 | 已有实现基础 | 接线缺口 |
| --- | --- | --- |
| 当前资料、学习/等级引用 | ClientSkillCatalog、ClientTargetedSkillCatalog、CurrentPlayerSkillFormula | 其它目标家族Definition适配与特殊授予 |
| 时序/CD/命中切片 | ClientPlayerSkillTimingCatalog、SharedScenePlayerTargetSkill | 非零预施法、蓄力/持续施法、完整打断和其它目标家族 |
| 伤害/元素/基础附加 | CandidatePlayerTargetSkillDamage、CandidatePlayerSkillElementDamage、CandidatePlayerSkillBaseDamage | 真实元素/修正来源接正式Session；治疗与特殊impact |
| 效果图 | CandidateCombatEffectRuntime、ClientCombatEffectProgramCatalog、SharedScenePlayerOrderedEffects | 88宏中未纳入的通用命令、Period/Event与特殊flags |
| 图标/属性/控制通知 | CombatEffectBuffNotifications、CurrentOrdinaryEffectBuffBindings、SharedSceneCombatBuffs/Attributes/Controls | 正式来源键与根时长资格、完整持久化/AOI生产者 |
| 职业差异 | ClientSpellVariableCatalog、ClientCurrentFuryCatalog及Scene Fury owner | 将各资源/形态/召唤阶段接同一ProfessionHooks契约 |

### 52333/52334作为同一执行器的不同数据

两者同职业mask1048576、mode4、属性原值4，动作2364/2365；根分别120675/120678，当前duration50/1。共有伤害、时序、元素与效果生命周期处理；不同的2050/2142/1082/7011/310x/1823图由资料驱动。后续同日已接入正式Session，并通过两项真实TCP与连续施法定向验证，见[正式通用执行接线](all-profession-skill-combat-repair-20261010.md#正式通用执行接线2026-10-10)。尚未更新运行服或实机验收，不把资料表覆盖数登记为已修好数量。

### 当前与V15分层

当前sourceID、client_id、87/63列、目标消息、动作、Variables和协议消费均来自Impact。上面的generator/阶段钩子/资源提交顺序来自V15，作为C#候选业务；旧地址、旧selector、对象偏移和消息编号保留在证据层。职业新机制先有独立接口与缺口条目，不妨碍已经映射的普通技能家族接入。

盘点阶段完成资料覆盖、字段台账和实际V15分发/职业钩子取证，未修改执行行为。同日后续正式接线已修改普通目标技能执行入口；仍未重启或部署。后续实现以该总表与通用处理器覆盖登记推进。

## 2026-10-11 MCP恢复后的弹道与动作保持续追

本轮恢复13336后重新握手，通过game.bin模块与页首完整SHA-256校验。**新增6列当前语义，当前40 confirmed、46 unverified、1 source_key**。字段名、实际SQL列、字典证据、新导入/迁移与Catalog投影同批同步。没有把重复表现当成多段伤害或改动战斗调度。

| 原列 | 新物理SQL名 | 当前消费链与边界 |
| ---: | --- | --- |
| 16 | `execution_source_attachment_points_raw` | Spell vector+152→actor+272；事件9/17/65读取源挂点，模型虚槽80解析。原始数值条目在parser转成L%02d；1403EC3F0还支持技能组覆写，向量顺序/原文保留 |
| 17 | `execution_visual_speed_raw` | Spell float+176→actor+340→事件17 DWORD9→141370920参数6→1413707E0→141378950参数4／141378B10参数6；水平距离除以速度形成飞行时间。原0保留，当前表现分支在运行时默认40 |
| 22 | `execution_target_attachment_point_raw` | Spell string+208→actor+304→事件9/33；1404E0660读取目标ID取得目标实体，再在其模型上解析挂点，与原16的源挂点分开 |
| 43 | `projectile_repeat_spacing_raw` | Spell float+440→actor+296→事件17 DWORD11→141370920参数8→141378B10参数8；按distance/spacing+0.5取采样数，沿路径逐次增加spacing。原0在此分支用speed×0.1；单弹道14137C1C0不使用它，不当伤害段数／弹速／AOE半径 |
| 44 | `action_hold_duration_tenths_raw` | raw×0.1→float+444；动作sh标记有效时start=now+marker，end=start+duration；标记缺失（-FLT_MAX）时start=now，end=now+duration。1404E4790触发保持动作，并在期限后重置动作和保持状态 |
| 45 | `action_hold_action_id_raw` | DWORD+448→调用r8d→actor+628；保持起点1404E4790调用140471AC0，经模型动作资格/播放路径处理；不是特效资源ID |

关键纠正：原44/45不是镜头震动。当前四条非空记录均为射线类表现，原44=100（10秒）、原45=857；这仅作资料回查，字段确认依据实际消费链，不按四个ID做例外。保持阶段声音回调1404DE5B0使用`%s_holdup%d`变体，正常模型动作切换1404E9E80会检查保持截止时间。

当前样本VA／RVA（base0x140000000）：

- Spell绑定1404D8380／0x4D8380（另一1404DC2D0同类路径），启动表现1404D9950／0x4D9950；源挂点覆写1403EC3F0／0x3EC3F0。
- 角色虚表1414C3488、1414C9520、1414CCDC0的+128均指向1404E0660／0x4E0660；+592均指向1404E2320／0x4E2320。
- 表现组件由1404DD460→14136C9E0→14136A870创建，虚表1415A2688的+72为141370920／0x1370920；事件17携带的字段顺序据此资格，不能拿同偏移的其它对象当Spell。
- 运动构造1413707E0／0x13707E0、141378950／0x1378950、141378B10／0x1378B10，tick14137C1C0／0x137C1C0、14137C610／0x137C610读清速度/路径采样。
- 动作保持参数的反编译漏掉浮点实参，另读1404D94DA..1404D9591与1404E2320..1404E238F汇编，确认xmm1持续时间、xmm3标记、r8d动作ID。结束/触发tick1404E4790／0x4E4790，动作校验140471AC0／0x471AC0，sh取值140457200／0x457200，恢复动作1404588C0／0x4588C0。

原61精确WORD+526直接偏移扫描仍仅解析器；原62的+528命中140659750为TransportWnd，1408EAFD0/1408EB160为1174事件UI对象，排除。该扫描不能排除基址调整、间接或聚合读取，不能宣称字段未使用。原53当前合格关联技能消费链仍缺，V15条件/计数参考保持独立。原46虽已追到重复目标表现的时间分配输入，完整模式与枚举尚未确认；原15/20及其它视觉列继续按阶段/分支追踪，不因邻接或布局而命名。

原件：`work/exports/skill-priority52-20261011/`，`hold-full.json`、`event-full.json`（如MCP返回未截断则对应原输出JSON）、`components-constructor.json`、`effect-creation-consumers.json`、`travel-tick.json`、`projectile-update.json`、`projectile-step-qualified.json`及其完整stdout文本；全部保存MCP返回及完整结束标记/空stderr。恢复检查日志`work/logs/20261011/skill-priority52-resume-ida-check.log`。

本轮交付验证：规范库范围迁移6项；备份`work/runtime/sqlite/backups/impact-client-spell-priority52-20261011-before.db`；18,135条记录原值/ID/顺序摘要保持`7ff4695c38ec52b91268676daaf94875b12237bb4f01152af927272ee318d1fb`，源BLOB为页首C_Spell完整SHA。编译0警告/错误，当前字段迁移/原子回滚、公共语义DDL/字节幂等两个直接定向组通过；本次1个修改服务端文件与规范库reuse通过，87列文档/字典名称及状态一致。构建期并行战斗改动造成短暂未定义函数，已保留新到位的公共实现并移除本任务的重复定义。未重启运行服、全量检查或提交推送。

本批重复迁移确认0项且数据库LastWriteTimeUtc不变；规范库无WAL/SHM/journal残留。
