# 当前Impact AI与场景核心静态字段

本页字段绑定Impact18.0.1.58，样本、完整哈希和原生消费者见[登记证据](../history/research/impact/ai-scene-core-field-registration-20261016.md)。SQL列保存原始TEXT，以下原生类型用于解释，不能以库内自增id代替引用键。

| SQL表 | 原始序号 | SQL列 | 含义与范围 |
| --- | --- | --- | --- |
| data_ai | 15/25/35 | skill_group_1_primary_skill_id_raw / skill_group_2_primary_skill_id_raw / skill_group_3_primary_skill_id_raw | 三组主技能引用，原生DWORD，指向C_Spell原client_id |
| data_ai | 18/28/38 | skill_group_1_skill_ids_raw / skill_group_2_skill_ids_raw / skill_group_3_skill_ids_raw | 三组分号分隔技能引用，原生ushort向量，指向C_Spell |
| data_ai | 20/30/40 | skill_group_1_whiff_skill_id_raw / skill_group_2_whiff_skill_id_raw / skill_group_3_whiff_skill_id_raw | 当前解析器诊断确认挥空技能引用；V15每组9项没有对应槽位，实际触发仍未确认 |
| data_biology | 9/11/12 | template_level_raw / interaction_type_raw / template_flags_raw | 普通模板初始等级BYTE、交互类型DWORD、静态模板64位标志；非运行flags及完整位语义 |
| data_biology | 28 | ai_template_id_raw | 原生DWORD，引用C_Ai原client_id |
| scene_globe_data | 4 | format_version_raw | V前缀格式版本原文，reader按数值后缀分支；确认版本字段不等于支持所有版型 |
| scene_biology | 2 | biology_template_id_raw | 原生DWORD，引用C_Biology原client_id |
| scene_biology | 3 | patrol_mode_id_raw | 原生DWORD，引用同场景mob_patrol_mode原键 |
| scene_biology | 6/7 | position_x_raw / position_y_raw | 原生float，布置位置XY |
| scene_mob_patrol_mode | 2/3 | first_point_x_raw / first_point_y_raw | 原生float，第一巡逻点XY；83/99/115列布局共同前缀 |
| scene_mob_patrol_mode | 114 | v5_location_selection_mode_raw | 仅115列布局；原生int32，值3参与客户端巡逻点位置选择，其余值未确认 |
| scene_event_area | 2/3/7 | position_x_raw / position_y_raw / area_kind_raw | 区域XY与原文种类，NORMAL等区段索引按种类分开；种类非事件ID |
| scene_normal_area | 2/3 | normal_area_id_raw / event_area_id_raw | 普通区域编号与NORMAL几何引用；首列编辑记录键不作入场事件ID |
| scene_position | 2/3/4 | position_x_raw / position_y_raw / position_z_raw | float XYZ被当前消费者复制到transform translation；其余几何/选择字段未确认 |
| scene_position | 8 | position_kind_code_raw | DWORD用途编号；当前消费者按50..55筛选特定用途位置，其他枚举保留原值；原9是独立文本槽 |
| scene_gateway_area | 2 | event_area_id_raw | DWORD，引用同场景GATEWAY种类的event_area原client_id；6/9/13列布局的稳定前缀 |
| scene_gateway_area | 3 | first_event_id_raw | 首个事件ID；6列V1隐式kind0，9/13列后接显式kind。reader写入事件向量，当前consumer选kind0项查询SceneData352事件程序；原4不是跨版本共同kind列 |

三组技能引用已确认，组的战斗/定时执行、阶段阈值、概率和间隔按下述有界参考映射处理。巡逻列数随场景格式变化，后续点坐标不能统一套用V5的7列步长。原始空串与缺失NULL保留原区别；布局已知不等于业务含义已确认。

生物等级/类型/模板标志、场景版本、区域引用/坐标/种类及位置XYZ的当前直接消费者、实际入库及剩余限制见[字段闭环](../history/research/impact/scene-field-consumers-registration-20261016.md)。

| 来源/原列 | 当前布局 | 已读清的V15业务参考，当前业务仍待验证 |
| --- | --- | --- |
| C_Ai 11/21/31 | BYTE32+64*i | HP百分比门槛，阶段2→1→0；无匹配阶段不选技能 |
| C_Ai 5 | BYTE16 | V15扫描概率候选，非零门、2秒周期及signed chance>=draw0..99；完整主动选敌仍独立待接 |
| C_Ai 9 | BYTE28 | V15保持距离概率候选，signed chance>draw0..99、严格整数秒now>last+3，失败也消耗间隔；近身用最大攻击范围一半再乘0.95，目标距离用一半；非模型尺寸/距离值。上层另有HP阶段门 |
| C_Ai 12/22/32 | DWORD36+64*i | 阶段喊话，普通怪物每阶段、每次出生一次；C_Dialogue原键 |
| C_Ai 13/23/33 | DWORD40+64*i | 阶段附加C_Enchant效果，自身施加、duration=-2；已有同效果时不重复，并保留以后尝试机会 |
| C_Ai 14/24/34 | BYTE44+64*i | 一次0..99随机值，阶段回退复用，严格小于门槛 |
| C_Ai 16/26/36 | DWORD80+64*i | 战斗技能喊话，跟随实际选中的回退组，在施放准入后发出 |
| C_Ai 17/27/37 | WORD52+64*i | signed16秒候选，严格整数秒截止，共享待执行队列、独立阶段时钟 |
| C_Ai 19/29/39 | DWORD84+64*i | 定时列表重填后选中有效技能才喊话；消费同队列后续技能不重复喊话 |
| scene_biology 4/5 | DWORD12/16 | 最大数量/补刷秒数；mode3数量受空点限制、死亡回报后排补刷，既有事件不推迟 |
| scene_biology 13/14，仅29/30列布局 | DWORD52/WORD56 | incarnation寿命/初始启用候选；不与补刷或尸体保留混用 |

这些27个原始槽位仍用`field_NNN`和`unverified`，参考样本、消费者及当前布局证据直接保存在规范库`field_dictionary.evidence`。其中AI分组21槽、组外2槽、生成4槽；AI的另外9个技能引用已由当前消费者确认具名。当前整数转换后按BYTE/WORD截窄，原17/27/37中的`86400`实际存为20864，不能擅自扩宽时间。阶段/队列见[前批研究及实现](../history/research/impact/ai-stage-spawn-runtime-20261016.md)，分组剩余12槽见[分组闭环](../history/research/impact/ai-group-runtime-20261016.md)，组外初次登记见[字段证据及公共消费者](../history/research/impact/ai-scene-outer-fields-20261016.md)；随后[退避与事件字段闭环](../history/research/impact/ai-retreat-scene-events-20261016.md)补齐原9的阶段/时间/范围及碰撞通路，纠正旧模型width表述，原9仍保留unverified。

规范导入/迁移使用ClientAiFieldEvidence、ClientAiRuntimeFieldEvidence、ClientBiologyFieldEvidence和ClientSceneCoreFieldEvidence。`client:scene-ai:fields`在同一来源校验事务内更新物理列及字段字典；Catalog按字典恢复原始字段顺序，旧快照只允许明确登记的原序号列兼容。挥空技能配置由Catalog独立保留原始DWORD、组号、可解析的技能定义及能力缺口，未加入普通技能选择。现有4份配置的挥空技能目标模式均为0，不能交给只支持4/5的玩家目标执行器；触发条件与该目标策略均待证，详见[本次MCP核对及准入修正](../history/research/impact/ai-whiff-trigger-20261016.md)。
