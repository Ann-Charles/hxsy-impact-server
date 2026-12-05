# 文档逐篇校正记录（2026-10-09）

> 历史校正记录：以下规则、统计及处置结论限于对应阶段。当前维护方式见[文档三层规则](../../snapshots/20261016/project/documentation-maintenance.md)，后续入口整理见[10月14日清理](../../implementation/tools/documentation-three-layer-cleanup-20261014.md)；现行架构以[五服务方案](../../snapshots/20261016/project/multi-service-deployment-plan-20261014.md)为准。

> 本文保留10月9日逐篇校正及当时统计；最新数据库、运行入口和执行指引整理见[10月12日记录](documentation-review-20261012.md)。原有241/243等数量不是当前文档总数。

本轮纳入原有241篇Markdown，另纳入期间交付的2篇模块报告。原有133篇已修改，其余保留；逐篇处置见下表。本清单自身另计1篇。

校正范围是文档中的版本、状态、统计、执行指引及证据边界：对照已登记的后续研究/实现报告、RMI台账与模块负责人交接，修正可证实的冲突。保留原始函数地址、算法伪代码、样本哈希、失败日志及批次统计。本轮没有重新执行IDA、官服采样、源码回归或实机验收；“保留”表示没有找到本轮可证实的冲突，不表示全部逆向结论经过重新验证。

当前支持范围以[状态页](../../snapshots/20261016/project/status.md)为入口，协议以当前Impact证据为准；V15逻辑可作候选实现参考，不能充当当前布局、ID或算法已确认的证据。

## 会改变实现方向的校正

| 问题 | 校正与依据 |
| --- | --- |
| 登录、入场、HUD、跳跃与位置一直“未实现” | 将早期失败限定原时点；后续最小入场/HUD/输入已有对应实机记录，SourceXY保存另有B26记录。见[场景初始化](../../snapshots/20261016/protocols/scene-initialization.md)、[位置](../../implementation/character/character-location-persistence-b26-20261009.md)。 |
| 耐久实例沿用Field58=0 | B27确认第二u16是最大耐久，0曾导致除零；当前取模板最大值，不能用品质码替代，也不能一律写100。见[B27](../../research/impact/client-entry-durability-crash-b27-20261009.md)。 |
| C59811统一S1978拒绝与C5016全拒绝 | S1978只闭合单个等待位；完整技能失败改用B28的S40994。C5016已有即时个人货币数量子链，其他家族保留缺口。见[失败UI](../../implementation/combat/hostile-hover-and-skill-refusal-ui-b28-20261009.md)、[数量货币](../../implementation/items/item-batch-currency-chain-20261009.md)。 |
| 无AI/无成功技能/无补刷或巡逻仅mode3 | 给早期基础和审计页明确后续B18/B21/B23/B28及mode0..6候选，不扩大到全部活动、事件、碰撞或实机完成。见[状态](../../snapshots/20261016/project/status.md)。 |
| 动态动作家族未闭合就不能攻击 | 区分动态默认家族缺口与已确认显式动作、当前KFM默认回退；保留缺hit/end的资格保护。见[B18](../../implementation/combat/ordinary-explicit-actions-b18-20261009.md)、[B26](../../research/v15/v15-player-kfm-fallback-b26-20261009.md)。 |
| 强化只编码展示、全部词条拒绝，或DB/scene已全原子 | 公共属性、六品质和B26词条已有子集；kind7消耗/实例先提交，派生属性另事务，一致性缺口仍待改造。见[专项审阅](../../validation/strengthening-rmi-v15-audit-20261009.md)。 |
| 统计快照当当前完成率 | 本轮校正快照115注解与1140注册分开；B24数值冻结。B29商店659/17、P0的1870/50、P1首批2018/70分批记录，购买不等于穿戴/钓鱼。见[RMI](../../snapshots/20261016/protocols/rmi-catalog.md)、[P1](../../implementation/items/npc-shop-p1-fishing-purchase-20261009.md)。 |
| 暂停指令、PID或状态JSON仍作现行证据 | 暂停属于历史；商城19:40快照已有修复特征，但状态JSON不证明存活，连续购买实机仍待确认。历史端点健康也不证明现在可连接。见[商城延迟](../../implementation/items/item-mall-pending-delay-20261009.md)。 |
| 模块收尾自行全量check | 源神/强化等当前指引已按模块定向检查与总负责人集中回归区分；保留原日期的全量检查日志。见[执行约定](../../snapshots/20261016/project/server-reference-policy.md)。 |

## 尚不能写成已确认的事项

- 复杂技能/效果、全部职业战斗、任务网络、Mission事件投递、联动物件、导航/碰撞与副本完整生命周期。
- 源神成功同步回包、真实洗炼池及生命周期；当前内部原型与Zone解析/拒绝分开。
- 强化派生属性/共享状态一致性改造，P0/P1及全模式巡逻共用运行集成，商城连续购买和各模块实机验收。
- 本轮仅收到负责人报告13336/13338连接拒绝；没有自行重检。恢复后按规定预检，不绕过MCP，也不回填历史健康结论。

## 逐篇处置

表内“校正/关联后续证据”包括限定早期状态与补具体后续入口；直接字段/执行指引冲突在正文改正。源码、原始导出和JSON未因本次文档校正回填。

| 文档 | 处置 | 校正内容或保留边界 |
| --- | --- | --- |
| [幻想神域：源神启动工作区](../../snapshots/20261016/workspace-README.md)<br>`README.md` | 校正/关联后续证据 | 更新当前支持范围、导航或已确认的阶段冲突；详见本页改动。 |
| [完整文档目录](../../snapshots/20261016/catalog.md)<br>`docs/catalog.md` | 校正/关联后续证据 | 更新当前支持范围、导航或已确认的阶段冲突；详见本页改动。 |
| [全职业主武器穿戴修正](../../implementation/items/all-profession-main-weapon-equipment-20261009.md)<br>`docs/findings/all-profession-main-weapon-equipment-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [垂耳羚羊受伤资格与普通 AI 分离（B29）](../../implementation/scene/antelope-combat-qualification-b29-20261009.md)<br>`docs/findings/antelope-combat-qualification-b29-20261009.md` | 校正/关联后续证据 | 本页单演员、mode3限定或无数量补刷等描述属于该批次；后续B21生成器接入及全模式巡逻分别扩大固定生成和巡逻子集。受伤资格与AI资格仍分开；不能据新增mode0..6称路线事件、联动物件、导航、全部恢复生成或实机验收已完成。 |
| [垂耳羚羊受击资格与巡逻 AI 错误耦合（B29，2026-10-09）](../../implementation/scene/antelope-incoming-combat-ai-coupling-b29-20261009.md)<br>`docs/findings/antelope-incoming-combat-ai-coupling-b29-20261009.md` | 校正/关联后续证据 | SupportsOrdinaryPatrol仅Mode3是复现故障时的源码快照；后续全模式巡逻已支持mode0..6候选。实际修复仍须将受伤资格与AI执行资格分开，不能靠改路线mode绕过；275演员只对应当时关闭活动配置。 |
| [自动普通攻击资格独立复核：B18](../../validation/automatic-combat-qualification-review-b18-20261009.md)<br>`docs/findings/automatic-combat-qualification-review-b18-20261009.md` | 校正/关联后续证据 | 资格检查限定B18快照。后续B23已有玩家请求及主武器成功子集，B26消费已映射装备词条；完整当前算法与实机动画仍未由这些候选证明。 |
| [共享普通 AI 自动攻击候选接入：B18](../../implementation/scene/automatic-ordinary-combat-adaptation-b18-20261009.md)<br>`docs/findings/automatic-ordinary-combat-adaptation-b18-20261009.md` | 校正/关联后续证据 | B18内部TryDamage建立仇恨的测试不是玩家请求验收。后续玩家普攻入口确认为C31053，C59811是目标技能，见B19普攻协议、B23成功子链及B28修复。本页PID39016与未接入清单只描述B18快照。 |
| [当前Impact普通生物攻击、防御输入（B12）](../../implementation/scene/biology-attack-defence-inputs-20261009.md)<br>`docs/findings/biology-attack-defence-inputs-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [当前Impact生物模板等级与攻防字段（B07）](../../implementation/scene/biology-attributes-and-level.md)<br>`docs/findings/biology-attributes-and-level.md` | 校正/关联后续证据 | 本批攻击/防御未映射是B07研究边界；后续攻防输入、最终候选和B18自动提交已有明确子集。不将模板读取或V15候选视为当前官服完整成长公式。 |
| [当前Impact生物战斗资料映射（B06）](../../implementation/scene/biology-combat-data.md)<br>`docs/findings/biology-combat-data.md` | 校正/关联后续证据 | 本批只接模板HP。模板等级后续在等级映射确认，攻防输入与候选合成见B13、B16及B18提交。当时Level1占位不代表当前普通模板仍全为1；完整官服成长公式仍未知。 |
| [普通生物最终属性候选（B16）](../../implementation/scene/biology-final-attributes-candidate-b16-20261009.md)<br>`docs/findings/biology-final-attributes-candidate-b16-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [角色离线位置保存与重登恢复 B26](../../implementation/character/character-location-persistence-b26-20261009.md)<br>`docs/findings/character-location-persistence-b26-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [客户端 NPC 与物品数据位置](../../research/impact/client-data-tables.md)<br>`docs/findings/client-data-tables.md` | 校正/关联后续证据 | 本页早期表量、初始化/效果未实现或部署状态保留当时范围。当前规范库核心schema5及模型扩展、SourceXY保存、HUD/跳跃和物品成功子集分别见当前状态与资料库约定。旧统计不作为当前全量来源；未验收项目不因后续定向检查变成实机通过。 |
| [选人加载后崩溃：耐久实例最大值为零 B27](../../research/impact/client-entry-durability-crash-b27-20261009.md)<br>`docs/findings/client-entry-durability-crash-b27-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [当前客户端物品图标位置](../../research/impact/client-item-icons.md)<br>`docs/findings/client-item-icons.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [人物面板卡退定位](../../research/impact/client-panel-crash-20261007.md)<br>`docs/findings/client-panel-crash-20261007.md` | 校正/关联后续证据 | 本页早期表量、初始化/效果未实现或部署状态保留当时范围。当前规范库核心schema5及模型扩展、SourceXY保存、HUD/跳跃和物品成功子集分别见当前状态与资料库约定。旧统计不作为当前全量来源；未验收项目不因后续定向检查变成实机通过。 |
| [全量客户端资料入库](../../research/impact/client-reference-full-import.md)<br>`docs/findings/client-reference-full-import.md` | 校正/关联后续证据 | 本页早期表量、初始化/效果未实现或部署状态保留当时范围。当前规范库核心schema5及模型扩展、SourceXY保存、HUD/跳跃和物品成功子集分别见当前状态与资料库约定。旧统计不作为当前全量来源；未验收项目不因后续定向检查变成实机通过。 |
| [客户端 RMI／协议消息注册项数量](../../research/impact/client-rmi-count.md)<br>`docs/findings/client-rmi-count.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [普通技能与效果表入库](../../research/impact/client-skill-database.md)<br>`docs/findings/client-skill-database.md` | 校正/关联后续证据 | 本页早期表量、初始化/效果未实现或部署状态保留当时范围。当前规范库核心schema5及模型扩展、SourceXY保存、HUD/跳跃和物品成功子集分别见当前状态与资料库约定。旧统计不作为当前全量来源；未验收项目不因后续定向检查变成实机通过。 |
| [客户端资料提取与入库缺口](../../research/impact/client-table-coverage.md)<br>`docs/findings/client-table-coverage.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [2026-10-08 入城闪退：时装初始化缺少 group7](../../research/impact/client-town-crash-20261008.md)<br>`docs/findings/client-town-crash-20261008.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [客户端任务、地图与源神数据](../../research/impact/client-world-data.md)<br>`docs/findings/client-world-data.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [战斗消息与客户端／服务端计算边界](../../implementation/combat/combat-client-server-authority.md)<br>`docs/findings/combat-client-server-authority.md` | 校正/关联后续证据 | 服务端权威与当前客户端消费证据仍限定原样本；初版“尚无通用战斗”不能覆盖后续B18、B23和B28明确成功子集。官服内部完整公式仍未由客户端反推确认。 |
| [死亡、横扫斩与敌对鼠标：B28 实机问题收口](../../implementation/combat/combat-live-fixes-b28-20261009.md)<br>`docs/findings/combat-live-fixes-b28-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [实机购买武器导致普攻、狂斩共同失败（B26）](../../implementation/combat/combat-live-loadout-b26-20261009.md)<br>`docs/findings/combat-live-loadout-b26-20261009.md` | 校正/关联后续证据 | 下文Field58=0是故障时库存快照，已由B27修正为耐久实例模板最大值；不继续按0创建装备。斧family1320只有start/end的缺口后续通过B26当前默认动作回退限定处理，不代表全部模型动作已可用。 |
| [当前Impact技能失败清理与非玩家HP增量路由](../../implementation/combat/combat-rejection-and-nonplayer-hp.md)<br>`docs/findings/combat-rejection-and-nonplayer-hp.md` | 校正/关联后续证据 | 本批S1978只确认清除0x40000等待位；后续B28技能失败UI确认应使用S40994失败结构，本地路径已在B28修复调整。不继续把S1978(59811,0)推荐为完整技能失败回包；S53742增量与非玩家路由证据仍按原样本有效。 |
| [加载后玩家输入标志](../../implementation/combat/control-input-gate.md)<br>`docs/findings/control-input-gate.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [时装穿脱与自身模型刷新](../../implementation/items/costume-equipment.md)<br>`docs/findings/costume-equipment.md` | 正文/范围校正 | 穿戴负责人：主职业资格，普通副武slot6未支持；时装显示待验。 |
| [初始派生属性与本地百分比基线](../../implementation/character/derived-stats-baseline.md)<br>`docs/findings/derived-stats-baseline.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [源神 RMI 台账、当前实现与 V15 差异](../../validation/eidolon-rmi-v15-audit-20261009.md)<br>`docs/findings/eidolon-rmi-v15-audit-20261009.md` | 正文/范围校正 | 源神负责人：五条请求注解已合并，初次零注解保留历史。 |
| [源神获得召唤与洗炼](../../implementation/character/eidolon-system-20261008.md)<br>`docs/findings/eidolon-system-20261008.md` | 正文/范围校正 | 源神负责人：扣卷/断线恢复只按本地策略，不冒称原生已确认。 |
| [装备强化：当前资料、客户端入口与协议线索](../../implementation/items/equipment-strengthening-20261008.md)<br>`docs/findings/equipment-strengthening-20261008.md` | 校正/关联后续证据 | 本页早期表量、初始化/效果未实现或部署状态保留当时范围。当前规范库核心schema5及模型扩展、SourceXY保存、HUD/跳跃和物品成功子集分别见当前状态与资料库约定。旧统计不作为当前全量来源；未验收项目不因后续定向检查变成实机通过。 |
| [源神小助手显示门控](../../implementation/character/eudemon-little-helper.md)<br>`docs/findings/eudemon-little-helper.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [四条原全拒绝请求的成功子链（B23）](../../implementation/combat/four-request-chain-b23-20261009.md)<br>`docs/findings/four-request-chain-b23-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [怒气第四档效果伤害的当前通知](../../implementation/combat/fury-on-hit-native-notification-20261009.md)<br>`docs/findings/fury-on-hit-native-notification-20261009.md` | 校正/关联后续证据 | 本页当时“待主链集成”“未接范围技能”等交接已部分由B23与B28推进。仍按51501/51502、四档怒气和已资格效果分别登记，不扩成全部技能、复杂烙印或21职业战斗实现；移动无敌候选另见全模式巡逻。 |
| [当前 S002 生成资格、出生参照与 V15 生成器边界（B13）](../../implementation/scene/generator-eligibility-b13-20261009.md)<br>`docs/findings/generator-eligibility-b13-20261009.md` | 校正/关联后续证据 | 本页单演员、mode3限定或无数量补刷等描述属于该批次；后续B21生成器接入及全模式巡逻分别扩大固定生成和巡逻子集。受伤资格与AI资格仍分开；不能据新增mode0..6称路线事件、联动物件、导航、全部恢复生成或实机验收已完成。 |
| [HP 恢复的绿色数字表现](../../implementation/combat/healing-presentation.md)<br>`docs/findings/healing-presentation.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [敌对鼠标与技能失败 UI：B28 当前客户端核验](../../implementation/combat/hostile-hover-and-skill-refusal-ui-b28-20261009.md)<br>`docs/findings/hostile-hover-and-skill-refusal-ui-b28-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [Impact 当前 AI 资料读取与普通 AI 参数候选（B11）](../../research/impact/impact-ai-runtime-fields-20261009.md)<br>`docs/findings/impact-ai-runtime-fields-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [Impact 生成点资料与固定中心候选适配（B21）](../../research/impact/impact-generator-adaptation-b21-20261009.md)<br>`docs/findings/impact-generator-adaptation-b21-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [Impact 场景巡逻资料与本地策略边界](../../research/impact/impact-patrol-policy.md)<br>`docs/findings/impact-patrol-policy.md` | 校正/关联后续证据 | 本页单演员、mode3限定或无数量补刷等描述属于该批次；后续B21生成器接入及全模式巡逻分别扩大固定生成和巡逻子集。受伤资格与AI资格仍分开；不能据新增mode0..6称路线事件、联动物件、导航、全部恢复生成或实机验收已完成。 |
| [当前 Impact 巡逻槽、速度单位与 AI 引用（B10）](../../research/impact/impact-patrol-runtime-fields-20261009.md)<br>`docs/findings/impact-patrol-runtime-fields-20261009.md` | 校正/关联后续证据 | 本页单演员、mode3限定或无数量补刷等描述属于该批次；后续B21生成器接入及全模式巡逻分别扩大固定生成和巡逻子集。受伤资格与AI资格仍分开；不能据新增mode0..6称路线事件、联动物件、导航、全部恢复生成或实机验收已完成。 |
| [当前巡逻休眠参数来源核对](../../research/impact/impact-patrol-runtime-parameters-20261009.md)<br>`docs/findings/impact-patrol-runtime-parameters-20261009.md` | 校正/关联后续证据 | 本页单演员、mode3限定或无数量补刷等描述属于该批次；后续B21生成器接入及全模式巡逻分别扩大固定生成和巡逻子集。受伤资格与AI资格仍分开；不能据新增mode0..6称路线事件、联动物件、导航、全部恢复生成或实机验收已完成。 |
| [Impact 场景生成字段与限时 NPC 能力边界（B20）](../../research/impact/impact-spawn-fields-b20-20261009.md)<br>`docs/findings/impact-spawn-fields-b20-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [一级角色属性快照](../../implementation/character/initial-character-profile.md)<br>`docs/findings/initial-character-profile.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [Impact 初始装备与物品定义](../../implementation/character/initial-inventory-data.md)<br>`docs/findings/initial-inventory-data.md` | 校正/关联后续证据 | 本页早期表量、初始化/效果未实现或部署状态保留当时范围。当前规范库核心schema5及模型扩展、SourceXY保存、HUD/跳跃和物品成功子集分别见当前状态与资料库约定。旧统计不作为当前全量来源；未验收项目不因后续定向检查变成实机通过。 |
| [C5016 带数量使用：即时个人货币子链](../../implementation/items/item-batch-currency-chain-20261009.md)<br>`docs/findings/item-batch-currency-chain-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [C5016 箱包家族：当前经营内容来源与 V15 抽组选取候选](../../implementation/items/item-batch-fortune-source-20261009.md)<br>`docs/findings/item-batch-fortune-source-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [商城主分类与子页签](../../implementation/items/item-mall-categories.md)<br>`docs/findings/item-mall-categories.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [商城资料库接入](../../implementation/items/item-mall-database.md)<br>`docs/findings/item-mall-database.md` | 校正/关联后续证据 | 本页早期表量、初始化/效果未实现或部署状态保留当时范围。当前规范库核心schema5及模型扩展、SourceXY保存、HUD/跳跃和物品成功子集分别见当前状态与资料库约定。旧统计不作为当前全量来源；未验收项目不因后续定向检查变成实机通过。 |
| [GP / LP 铺的独立开启状态](../../implementation/items/item-mall-gp-lp-open.md)<br>`docs/findings/item-mall-gp-lp-open.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [官服商城与本地模板目录的差异](../../implementation/items/item-mall-official-content-gap.md)<br>`docs/findings/item-mall-official-content-gap.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [商城入口的两层门控](../../implementation/items/item-mall-open-state.md)<br>`docs/findings/item-mall-open-state.md` | 校正/关联后续证据 | 开窗通过仅是该阶段实机结果。后续目录、扣款、暂存与领取已接入，见商城交易及增量延迟修复；连续购买实机验收仍待完成。 |
| [连续购买后的暂存列表延迟](../../implementation/items/item-mall-pending-delay-20261009.md)<br>`docs/findings/item-mall-pending-delay-20261009.md` | 正文/范围校正 | 商城负责人：19:40历史快照有修复特征、状态JSON不证明存活、连续购买实机未验收。 |
| [资料驱动的物品使用：固定量持续 HP 恢复](../../implementation/items/item-use-data.md)<br>`docs/findings/item-use-data.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [当前 KFM 动作注册与显式普通攻击资格：B18](../../implementation/scene/kfm-action-registry-b18-20261009.md)<br>`docs/findings/kfm-action-registry-b18-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [活动出生、下线位置与实际装备战斗修复 B26](../../implementation/combat/live-scene-position-combat-fixes-b26-20261009.md)<br>`docs/findings/live-scene-position-combat-fixes-b26-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [B23 实际双手斧装备、攻击输入与原子耐久](../../implementation/items/main-weapon-combat-adaptation-b23-20261009.md)<br>`docs/findings/main-weapon-combat-adaptation-b23-20261009.md` | 校正/关联后续证据 | 本页当时“待主链集成”“未接范围技能”等交接已部分由B23与B28推进。仍按51501/51502、四档怒气和已资格效果分别登记，不扩成全部技能、复杂烙印或21职业战斗实现；移动无敌候选另见全模式巡逻。 |
| [强化贡献接入主武与战斗资源事务（B23）](../../implementation/items/main-weapon-strengthening-integration-b23-20261009.md)<br>`docs/findings/main-weapon-strengthening-integration-b23-20261009.md` | 正文/范围校正 | 强化负责人：主武/技能/普攻投影子集与kind7一致性缺口。 |
| [Impact 普通攻击起手、模型 text key 与结果表现](../../implementation/combat/melee-action-presentation-20261009.md)<br>`docs/findings/melee-action-presentation-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [当前 Impact 模型边界资料接口](../../implementation/scene/model-bounds-catalog-20261009.md)<br>`docs/findings/model-bounds-catalog-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [模型规范入库与普通攻击责任收敛：B17](../../implementation/scene/model-kfm-canonical-adaptation-b17-20261009.md)<br>`docs/findings/model-kfm-canonical-adaptation-b17-20261009.md` | 校正/关联后续证据 | 本页静态资源与动态默认动作家族的缺口仍按原证据保留；后续B18显式动作、B18自动攻击及B26玩家动作回退已另有可用动作子集。不能因动态默认家族未闭合而否定所有显式动作，也不能把显式1020/1120等支持推广为全部动态家族已证明。库文件SHA限定本批补库快照。 |
| [当前模型动作与命中时间资料接口](../../implementation/scene/model-motion-catalog-20261009.md)<br>`docs/findings/model-motion-catalog-20261009.md` | 校正/关联后续证据 | 本页静态资源与动态默认动作家族的缺口仍按原证据保留；后续B18显式动作、B18自动攻击及B26玩家动作回退已另有可用动作子集。不能因动态默认家族未闭合而否定所有显式动作，也不能把显式1020/1120等支持推广为全部动态家族已证明。库文件SHA限定本批补库快照。 |
| [当前普通攻击动作家族与选中模型路径资格](../../implementation/scene/model-ordinary-action-family-b16-20261009.md)<br>`docs/findings/model-ordinary-action-family-b16-20261009.md` | 校正/关联后续证据 | 本页静态资源与动态默认动作家族的缺口仍按原证据保留；后续B18显式动作、B18自动攻击及B26玩家动作回退已另有可用动作子集。不能因动态默认家族未闭合而否定所有显式动作，也不能把显式1020/1120等支持推广为全部动态家族已证明。库文件SHA限定本批补库快照。 |
| [当前普通动作家族：具体 manager 写入口与实时事件链](../../implementation/scene/model-ordinary-action-family-b17-20261009.md)<br>`docs/findings/model-ordinary-action-family-b17-20261009.md` | 校正/关联后续证据 | 本页静态资源与动态默认动作家族的缺口仍按原证据保留；后续B18显式动作、B18自动攻击及B26玩家动作回退已另有可用动作子集。不能因动态默认家族未闭合而否定所有显式动作，也不能把显式1020/1120等支持推广为全部动态家族已证明。库文件SHA限定本批补库快照。 |
| [B17 补充：普通动作家族的精确下游与表现组件身份](../../implementation/scene/model-ordinary-action-family-followup-b17-20261009.md)<br>`docs/findings/model-ordinary-action-family-followup-b17-20261009.md` | 校正/关联后续证据 | 本页静态资源与动态默认动作家族的缺口仍按原证据保留；后续B18显式动作、B18自动攻击及B26玩家动作回退已另有可用动作子集。不能因动态默认家族未闭合而否定所有显式动作，也不能把显式1020/1120等支持推广为全部动态家族已证明。库文件SHA限定本批补库快照。 |
| [怪物死亡动画链修复（B28）](../../implementation/scene/monster-death-presentation-b28-20261009.md)<br>`docs/findings/monster-death-presentation-b28-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [普通装备店购买接入 B24](../../implementation/items/npc-equipment-shop-adaptation-b24-20261009.md)<br>`docs/findings/npc-equipment-shop-adaptation-b24-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [NPC10210／store514 装备实例创建适配](../../implementation/items/npc-equipment-shop-instance-adaptation-20261009.md)<br>`docs/findings/npc-equipment-shop-instance-adaptation-20261009.md` | 校正/关联后续证据 | 商品与可买店统计只对应本批资格快照，后续范围见B23购买、B27耐久及P0扩展。B29基线659项/17店保留为历史，P0为1870项/50店；购买成功不证明穿戴、战斗属性或实机已完成。创建耐久装备必须采用B27最大耐久修复，不能沿用旧Field58=0。P1仍按负责人独立研究/实现记录。 |
| [当前 NPC 对话与商店开窗边界（B20，2026-10-09）](../../implementation/quests/npc-interaction-boundary-b20-20261009.md)<br>`docs/findings/npc-interaction-boundary-b20-20261009.md` | 校正/关联后续证据 | 早期普通商店拒绝购买的验证仅属于打开商店阶段，后续金币购买与实例创建已有B23和P0明确子集；复杂条件对白/事件仍未随同完成。 |
| [NPC 药水与时装购买修复 B29](../../implementation/items/npc-potion-costume-purchase-b29-20261009.md)<br>`docs/findings/npc-potion-costume-purchase-b29-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [当前 NPC 商店商品索引修复 B24](../../implementation/items/npc-shop-native-indices-b24-20261009.md)<br>`docs/findings/npc-shop-native-indices-b24-20261009.md` | 校正/关联后续证据 | 商品与可买店统计只对应本批资格快照，后续范围见B23购买、B27耐久及P0扩展。B29基线659项/17店保留为历史，P0为1870项/50店；购买成功不证明穿戴、战斗属性或实机已完成。创建耐久装备必须采用B27最大耐久修复，不能沿用旧Field58=0。P1仍按负责人独立研究/实现记录。 |
| [NPC 商店 P1 首批：普通金币钓具与鱼饵（2026-10-09）](../../implementation/items/npc-shop-p1-fishing-purchase-20261009.md)<br>`docs/findings/npc-shop-p1-fishing-purchase-20261009.md` | 新增交接 | 新增P1首批：普通金币钓具/鱼饵148项；2018全店资格/70可买店，未集成/实机，穿戴钓鱼未完成。 |
| [NPC 商店 P0/P1/P2 与首批接入（2026-10-09）](../../implementation/items/npc-shop-priorities-p0-20261009.md)<br>`docs/findings/npc-shop-priorities-p0-20261009.md` | 正文/范围校正 | 物品负责人：P0批次计数冻结，追加P1首批入口。 |
| [普通 NPC 购买成功链路 B23](../../implementation/items/npc-shop-purchase-adaptation-b23-20261009.md)<br>`docs/findings/npc-shop-purchase-adaptation-b23-20261009.md` | 校正/关联后续证据 | 商品与可买店统计只对应本批资格快照，后续范围见B23购买、B27耐久及P0扩展。B29基线659项/17店保留为历史，P0为1870项/50店；购买成功不证明穿戴、战斗属性或实机已完成。创建耐久装备必须采用B27最大耐久修复，不能沿用旧Field58=0。P1仍按负责人独立研究/实现记录。 |
| [普通NPC商店购买检查点 B22](../../implementation/items/npc-shop-purchase-checkpoint-b22-20261009.md)<br>`docs/findings/npc-shop-purchase-checkpoint-b22-20261009.md` | 校正/关联后续证据 | 商品与可买店统计只对应本批资格快照，后续范围见B23购买、B27耐久及P0扩展。B29基线659项/17店保留为历史，P0为1870项/50店；购买成功不证明穿戴、战斗属性或实机已完成。创建耐久装备必须采用B27最大耐久修复，不能沿用旧Field58=0。P1仍按负责人独立研究/实现记录。 |
| [当前 Impact NPC 商店支持清单（2026-10-09）](../../validation/npc-shop-support-inventory-20261009.md)<br>`docs/findings/npc-shop-support-inventory-20261009.md` | 校正/关联后续证据 | 商品与可买店统计只对应本批资格快照，后续范围见B23购买、B27耐久及P0扩展。B29基线659项/17店保留为历史，P0为1870项/50店；购买成功不证明穿戴、战斗属性或实机已完成。创建耐久装备必须采用B27最大耐久修复，不能沿用旧Field58=0。P1仍按负责人独立研究/实现记录。 |
| [官服自有会话抓包解密（2026-10-07）](../../research/impact/official-capture-decryption-20261007.md)<br>`docs/findings/official-capture-decryption-20261007.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [官服操作采集的首批对齐项](../../research/impact/official-gameplay-alignment-20261007.md)<br>`docs/findings/official-gameplay-alignment-20261007.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [官服玩法参考抓包与解密（2026-10-07）](../../research/impact/official-gameplay-capture-20261007.md)<br>`docs/findings/official-gameplay-capture-20261007.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [官服角色入场参考抓包（2026-10-07）](../../research/impact/official-initialization-capture-20261007.md)<br>`docs/findings/official-initialization-capture-20261007.md` | 校正/关联后续证据 | 本页早期表量、初始化/效果未实现或部署状态保留当时范围。当前规范库核心schema5及模型扩展、SourceXY保存、HUD/跳跃和物品成功子集分别见当前状态与资料库约定。旧统计不作为当前全量来源；未验收项目不因后续定向检查变成实机通过。 |
| [官服地面起跳与二段跳参考](../../research/impact/official-jump-reference-20261007.md)<br>`docs/findings/official-jump-reference-20261007.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [官服 Click Start 卡住与连接中断](../../research/impact/official-login-network-20261007.md)<br>`docs/findings/official-login-network-20261007.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [玩家目标缓存、怪物最终属性候选与当前结果协议接入（B16/I12）](../../implementation/combat/ordinary-attack-cache-adaptation-b16-20261009.md)<br>`docs/findings/ordinary-attack-cache-adaptation-b16-20261009.md` | 校正/关联后续证据 | 本页实现/未接入清单限定标题所示批次；后续成功提交和请求闭环见B18自动攻击、B23请求成功子链及B28战斗修复。仅内部TryDamage测试、结果缓存或候选公式通过不等于所有玩家技能和实机画面完成；旧拒绝与测试结果保留原时点。 |
| [当前普通命中共用属性结果缓存：B16](../../implementation/combat/ordinary-attack-result-cache-b16-20261009.md)<br>`docs/findings/ordinary-attack-result-cache-b16-20261009.md` | 校正/关联后续证据 | 本页实现/未接入清单限定标题所示批次；后续成功提交和请求闭环见B18自动攻击、B23请求成功子链及B28战斗修复。仅内部TryDamage测试、结果缓存或候选公式通过不等于所有玩家技能和实机画面完成；旧拒绝与测试结果保留原时点。 |
| [普通怪对玩家近战的最小适配方案（B13）](../../implementation/combat/ordinary-combat-adaptation-plan-20261009.md)<br>`docs/findings/ordinary-combat-adaptation-plan-20261009.md` | 校正/关联后续证据 | 本页实现/未接入清单限定标题所示批次；后续成功提交和请求闭环见B18自动攻击、B23请求成功子链及B28战斗修复。仅内部TryDamage测试、结果缓存或候选公式通过不等于所有玩家技能和实机画面完成；旧拒绝与测试结果保留原时点。 |
| [普通生物战斗属性当前输入（B13）](../../implementation/combat/ordinary-combat-attributes-20261009.md)<br>`docs/findings/ordinary-combat-attributes-20261009.md` | 校正/关联后续证据 | 更新当前支持范围、导航或已确认的阶段冲突；详见本页改动。 |
| [当前显式普通动作与共享攻击接入边界：B18](../../implementation/combat/ordinary-explicit-actions-b18-20261009.md)<br>`docs/findings/ordinary-explicit-actions-b18-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [普通怪对玩家的独立近战伤害候选（B14）](../../implementation/combat/ordinary-melee-damage-candidate-b14-20261009.md)<br>`docs/findings/ordinary-melee-damage-candidate-b14-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [当前普通结果资源与起手责任：B17](../../implementation/combat/ordinary-result-resources-b17-20261009.md)<br>`docs/findings/ordinary-result-resources-b17-20261009.md` | 校正/关联后续证据 | S8941结果mask0x04的当前语义缺口仍保留；它不同于B28已接S63709死亡状态同步，不因另一路死亡通知已实现就给结果位补造含义。后续动作/攻击提交见B18显式动作、B18自动攻击及B26玩家动作回退。 |
| [当前普通技能输入：距离与伤害系数消费者](../../implementation/combat/ordinary-skill-inputs.md)<br>`docs/findings/ordinary-skill-inputs.md` | 校正/关联后续证据 | 更新当前支持范围、导航或已确认的阶段冲突；详见本页改动。 |
| [当前普通技能目标距离与资料接入（B12）](../../implementation/combat/ordinary-skill-target-distance-20261009.md)<br>`docs/findings/ordinary-skill-target-distance-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [B14 当前玩家最终防御、闪躲属性映射](../../implementation/character/player-combat-attributes-b14-20261009.md)<br>`docs/findings/player-combat-attributes-b14-20261009.md` | 校正/关联后续证据 | B14未闭合Defence/Dodge的结论已由B15补证；本页原候选、错误命名排除和查询失败保留为历史依据，不再指示重复搜索已闭合基础标签。完整当前伤害算法仍需独立证据。 |
| [B15 当前玩家防御、闪躲缓存字段与基础面板消费链](../../implementation/character/player-combat-attributes-b15-20261009.md)<br>`docs/findings/player-combat-attributes-b15-20261009.md` | 校正/关联后续证据 | 本批未开启自动扣血是当时交接；后续B18已接明确普通AI/HP提交子集。Defence/Dodge字段确认与V15候选公式、完整官服属性算法、实机数值分别判断。 |
| [职业学习条件与初始技能下发](../../implementation/character/player-initial-skills.md)<br>`docs/findings/player-initial-skills.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [B20 玩家普通裁定、生成职责与实机交互记录](../../implementation/combat/player-melee-candidate-and-npc-b20-20261009.md)<br>`docs/findings/player-melee-candidate-and-npc-b20-20261009.md` | 校正/关联后续证据 | B20运行副本仍为B19的描述是本批交接，后续B23请求链、B21生成器及B29商店另有更新。PID40332及391/574统计不能说明当前进程或演员数量。 |
| [B19 当前玩家进攻缓存字段与独立共享快照](../../implementation/character/player-offensive-attributes-b19-20261009.md)<br>`docs/findings/player-offensive-attributes-b19-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [B19 玩家普通请求、进攻快照与生成事件边界](../../implementation/combat/player-ordinary-attack-adaptation-b19-20261009.md)<br>`docs/findings/player-ordinary-attack-adaptation-b19-20261009.md` | 校正/关联后续证据 | 本页实现/未接入清单限定标题所示批次；后续成功提交和请求闭环见B18自动攻击、B23请求成功子链及B28战斗修复。仅内部TryDamage测试、结果缓存或候选公式通过不等于所有玩家技能和实机画面完成；旧拒绝与测试结果保留原时点。 |
| [玩家普通近战输入与共享实例执行接入（B20）](../../implementation/combat/player-ordinary-combat-adaptation-b20-20261009.md)<br>`docs/findings/player-ordinary-combat-adaptation-b20-20261009.md` | 校正/关联后续证据 | 本页实现/未接入清单限定标题所示批次；后续成功提交和请求闭环见B18自动攻击、B23请求成功子链及B28战斗修复。仅内部TryDamage测试、结果缓存或候选公式通过不等于所有玩家技能和实机画面完成；旧拒绝与测试结果保留原时点。 |
| [当前玩家普通攻击请求：B19](../../implementation/combat/player-ordinary-request-b19-20261009.md)<br>`docs/findings/player-ordinary-request-b19-20261009.md` | 校正/关联后续证据 | 本页实现/未接入清单限定标题所示批次；后续成功提交和请求闭环见B18自动攻击、B23请求成功子链及B28战斗修复。仅内部TryDamage测试、结果缓存或候选公式通过不等于所有玩家技能和实机画面完成；旧拒绝与测试结果保留原时点。 |
| [玩家技能效果与怒气档位业务适配（B23）](../../implementation/combat/player-skill-effects-fury-adaptation-b23-20261009.md)<br>`docs/findings/player-skill-effects-fury-adaptation-b23-20261009.md` | 校正/关联后续证据 | 本页当时“待主链集成”“未接范围技能”等交接已部分由B23与B28推进。仍按51501/51502、四档怒气和已资格效果分别登记，不扩成全部技能、复杂烙印或21职业战斗实现；移动无敌候选另见全模式巡逻。 |
| [当前版本职业技能与学习条件](../../research/impact/player-skill-targeting-catalog-20261009.md)<br>`docs/findings/player-skill-targeting-catalog-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [当前目标技能定时适配（B23）](../../implementation/combat/player-skill-timing-adaptation-b23-20261009.md)<br>`docs/findings/player-skill-timing-adaptation-b23-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [当前版本职业技能与学习条件](../../research/impact/profession-skill-catalog.md)<br>`docs/findings/profession-skill-catalog.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [公开服务端参考资源调查](../../implementation/combat/public-server-reference-20261008.md)<br>`docs/findings/public-server-reference-20261008.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [品质词条进入装备与战斗贡献（B26，2026-10-09）](../../implementation/combat/quality-combo-combat-adaptation-b26-20261009.md)<br>`docs/findings/quality-combo-combat-adaptation-b26-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [游戏任务系统线索（2026-10-08）](../../implementation/quests/quest-system-clues-20261008.md)<br>`docs/findings/quest-system-clues-20261008.md` | 校正/关联后续证据 | 本批网络/宏缺口保留；后续任务引擎已有接取/目标/交付与一次性奖励事务原型。内部原型不等于这些原生宏或任务网络已接，不能把“全部奖励事务未实现”当现行源码状态。 |
| [46项RMI业务候选审计checkpoint（B22）](../../research/impact/rmi-business-candidates-checkpoint-b22-20261009.md)<br>`docs/findings/rmi-business-candidates-checkpoint-b22-20261009.md` | 校正/关联后续证据 | B22候选与暂停时点保持历史。后续四请求成功子链见B23，当前台账见RMI目录。候选、拒绝占位、codec与成功处理是独立轴，不合并成全业务完成率。 |
| [RMI 相关业务函数名称示例](../../research/impact/rmi-business-name-examples.md)<br>`docs/findings/rmi-business-name-examples.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [World C44722：格式已确认，业务用途待验证](../../research/impact/rmi-c44722-20261009.md)<br>`docs/findings/rmi-c44722-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [RMI全量归类与独立进度轴](../../research/impact/rmi-migration-progress-20261009-b23.md)<br>`docs/findings/rmi-migration-progress-20261009-b23.md` | 校正/关联后续证据 | 本页是标题所示导出快照，注解数、codec/handling轴和待实现清单不随当前JSON回填。校正收口时115注解见RMI目录；1140注册、各批connected和成功业务子集独立计数。需要新统计时生成新批次，保留本批CSV/manifest及哈希。 |
| [RMI全量归类与独立进度轴](../../research/impact/rmi-migration-progress-20261009-b24.md)<br>`docs/findings/rmi-migration-progress-20261009-b24.md` | 校正/关联后续证据 | 本页是标题所示导出快照，注解数、codec/handling轴和待实现清单不随当前JSON回填。校正收口时115注解见RMI目录；1140注册、各批connected和成功业务子集独立计数。需要新统计时生成新批次，保留本批CSV/manifest及哈希。 |
| [RMI全量归类与独立进度轴（B22）](../../research/impact/rmi-migration-progress-20261009-v2.md)<br>`docs/findings/rmi-migration-progress-20261009-v2.md` | 校正/关联后续证据 | 本页是标题所示导出快照，注解数、codec/handling轴和待实现清单不随当前JSON回填。校正收口时115注解见RMI目录；1140注册、各批connected和成功业务子集独立计数。需要新统计时生成新批次，保留本批CSV/manifest及哈希。 |
| [RMI全量归类与独立进度轴（B22）](../../research/impact/rmi-migration-progress-20261009.md)<br>`docs/findings/rmi-migration-progress-20261009.md` | 校正/关联后续证据 | 本页是标题所示导出快照，注解数、codec/handling轴和待实现清单不随当前JSON回填。校正收口时115注解见RMI目录；1140注册、各批connected和成功业务子集独立计数。需要新统计时生成新批次，保留本批CSV/manifest及哈希。 |
| [S002 活动出生与本地运营开关（B26）](../../implementation/scene/scene-activity-operation-gates-b26-20261009.md)<br>`docs/findings/scene-activity-operation-gates-b26-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [共享生物死亡终态与注销候选接入（B15/I11）](../../implementation/scene/scene-biology-death-cleanup-adaptation-b15-20261009.md)<br>`docs/findings/scene-biology-death-cleanup-adaptation-b15-20261009.md` | 校正/关联后续证据 | 本页单演员、mode3限定或无数量补刷等描述属于该批次；后续B21生成器接入及全模式巡逻分别扩大固定生成和巡逻子集。受伤资格与AI资格仍分开；不能据新增mode0..6称路线事件、联动物件、导航、全部恢复生成或实机验收已完成。 |
| [S002 场景事件入口与生成启停边界（B18）](../../implementation/quests/scene-event-activation-reconstruction-b18-20261009.md)<br>`docs/findings/scene-event-activation-reconstruction-b18-20261009.md` | 校正/关联后续证据 | 本批未开放Mission或未读外部生成消费者是历史研究边界；后续13339样本已读Mission场景事件、数量/补刷，并有B21本地固定点接入。不重复以Zone空Execute判定无外部业务；Mission旧算法仍非当前Impact协议证据，完整事件投递尚未接入。 |
| [Impact .58 场景事件解析与 born_area 消费边界（B14）](../../implementation/quests/scene-event-consumers-b14-20261009.md)<br>`docs/findings/scene-event-consumers-b14-20261009.md` | 校正/关联后续证据 | 本批未开放Mission或未读外部生成消费者是历史研究边界；后续13339样本已读Mission场景事件、数量/补刷，并有B21本地固定点接入。不重复以Zone空Execute判定无外部业务；Mission旧算法仍非当前Impact协议证据，完整事件投递尚未接入。 |
| [Impact .58 SceneData 的实际读取链与活动生成边界（B15）](../../implementation/quests/scene-event-consumers-b15-20261009.md)<br>`docs/findings/scene-event-consumers-b15-20261009.md` | 校正/关联后续证据 | 本批未开放Mission或未读外部生成消费者是历史研究边界；后续13339样本已读Mission场景事件、数量/补刷，并有B21本地固定点接入。不重复以Zone空Execute判定无外部业务；Mission旧算法仍非当前Impact协议证据，完整事件投递尚未接入。 |
| [任务/活动 NPC 的 Zone 回包与条件对白边界（B19）](../../implementation/quests/scene-event-routing-and-dialogue-boundary-b19-20261009.md)<br>`docs/findings/scene-event-routing-and-dialogue-boundary-b19-20261009.md` | 校正/关联后续证据 | 本批未开放Mission或未读外部生成消费者是历史研究边界；后续13339样本已读Mission场景事件、数量/补刷，并有B21本地固定点接入。不重复以Zone空Execute判定无外部业务；Mission旧算法仍非当前Impact协议证据，完整事件投递尚未接入。 |
| [共享生成器数量、源槽与死亡补刷接入（B21）](../../implementation/scene/scene-generator-business-adaptation-b21-20261009.md)<br>`docs/findings/scene-generator-business-adaptation-b21-20261009.md` | 校正/关联后续证据 | 更新当前支持范围、导航或已确认的阶段冲突；详见本页改动。 |
| [普通追击、返程与原生止动接入（B11 / I07）](../../implementation/scene/scene-ordinary-ai-business-adaptation-20261009.md)<br>`docs/findings/scene-ordinary-ai-business-adaptation-20261009.md` | 校正/关联后续证据 | 本页实现/未接入清单限定标题所示批次；后续成功提交和请求闭环见B18自动攻击、B23请求成功子链及B28战斗修复。仅内部TryDamage测试、结果缓存或候选公式通过不等于所有玩家技能和实机画面完成；旧拒绝与测试结果保留原时点。 |
| [普通被动 AI 候选控制器接入（B11）](../../implementation/scene/scene-ordinary-ai-controller-adaptation-20261009.md)<br>`docs/findings/scene-ordinary-ai-controller-adaptation-20261009.md` | 校正/关联后续证据 | 本页实现/未接入清单限定标题所示批次；后续成功提交和请求闭环见B18自动攻击、B23请求成功子链及B28战斗修复。仅内部TryDamage测试、结果缓存或候选公式通过不等于所有玩家技能和实机画面完成；旧拒绝与测试结果保留原时点。 |
| [普通攻击提交与玩家HP同步接入（B14/I10）](../../implementation/scene/scene-ordinary-attack-commit-adaptation-b14-20261009.md)<br>`docs/findings/scene-ordinary-attack-commit-adaptation-b14-20261009.md` | 校正/关联后续证据 | 本页实现/未接入清单限定标题所示批次；后续成功提交和请求闭环见B18自动攻击、B23请求成功子链及B28战斗修复。仅内部TryDamage测试、结果缓存或候选公式通过不等于所有玩家技能和实机画面完成；旧拒绝与测试结果保留原时点。 |
| [普通攻击资料与候选计时接入（B13/I09）](../../implementation/scene/scene-ordinary-attack-inputs-adaptation-20261009.md)<br>`docs/findings/scene-ordinary-attack-inputs-adaptation-20261009.md` | 校正/关联后续证据 | 本页实现/未接入清单限定标题所示批次；后续成功提交和请求闭环见B18自动攻击、B23请求成功子链及B28战斗修复。仅内部TryDamage测试、结果缓存或候选公式通过不等于所有玩家技能和实机画面完成；旧拒绝与测试结果保留原时点。 |
| [普通AI返程恢复与战斗输入适配（B12 / I08）](../../implementation/scene/scene-ordinary-combat-business-adaptation-20261009.md)<br>`docs/findings/scene-ordinary-combat-business-adaptation-20261009.md` | 校正/关联后续证据 | 本页实现/未接入清单限定标题所示批次；后续成功提交和请求闭环见B18自动攻击、B23请求成功子链及B28战斗修复。仅内部TryDamage测试、结果缓存或候选公式通过不等于所有玩家技能和实机画面完成；旧拒绝与测试结果保留原时点。 |
| [全模式巡逻候选接入](../../implementation/scene/scene-patrol-all-modes-adaptation-20261009.md)<br>`docs/findings/scene-patrol-all-modes-adaptation-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [普通怪巡逻业务接入与地图复核（B10 / I06）](../../implementation/scene/scene-patrol-business-adaptation-20261009.md)<br>`docs/findings/scene-patrol-business-adaptation-20261009.md` | 校正/关联后续证据 | 本页单演员、mode3限定或无数量补刷等描述属于该批次；后续B21生成器接入及全模式巡逻分别扩大固定生成和巡逻子集。受伤资格与AI资格仍分开；不能据新增mode0..6称路线事件、联动物件、导航、全部恢复生成或实机验收已完成。 |
| [S002 布置、巡逻与官服坐标离线审计](../../validation/scene-placement-spatial-audit.md)<br>`docs/findings/scene-placement-spatial-audit.md` | 校正/关联后续证据 | 本页459实体、线性巡逻、mode0静止和源码行号属于B08审计快照。后续B21数量生成、B26活动开关与全模式巡逻已改变对应子集；原空间分布/失败原因保留，不当作现行行为规格。 |
| [普通生物返程完成后的共享HP恢复候选](../../implementation/scene/scene-return-hp-business-adaptation-20261009.md)<br>`docs/findings/scene-return-hp-business-adaptation-20261009.md` | 校正/关联后续证据 | 本页实现/未接入清单限定标题所示批次；后续成功提交和请求闭环见B18自动攻击、B23请求成功子链及B28战斗修复。仅内部TryDamage测试、结果缓存或候选公式通过不等于所有玩家技能和实机画面完成；旧拒绝与测试结果保留原时点。 |
| [地图生成与静态实体移动修正](../../implementation/scene/scene-runtime-business-corrections-20261009.md)<br>`docs/findings/scene-runtime-business-corrections-20261009.md` | 校正/关联后续证据 | 本页单演员、mode3限定或无数量补刷等描述属于该批次；后续B21生成器接入及全模式巡逻分别扩大固定生成和巡逻子集。受伤资格与AI资格仍分开；不能据新增mode0..6称路线事件、联动物件、导航、全部恢复生成或实机验收已完成。 |
| [当前场景出生资格与物件巡逻修正](../../implementation/scene/scene-spawn-eligibility-policy-20261009.md)<br>`docs/findings/scene-spawn-eligibility-policy-20261009.md` | 校正/关联后续证据 | 本页单演员、mode3限定或无数量补刷等描述属于该批次；后续B21生成器接入及全模式巡逻分别扩大固定生成和巡逻子集。受伤资格与AI资格仍分开；不能据新增mode0..6称路线事件、联动物件、导航、全部恢复生成或实机验收已完成。 |
| [场景生物类型与攻击目标关系](../../implementation/scene/scene-target-relations.md)<br>`docs/findings/scene-target-relations.md` | 校正/关联后续证据 | 2026-10-08敌对光标确认只覆盖当时实例和出生修复；后续B28光标问题仍有具体阻断待实机复核，不能由旧确认推断当前全部目标光标故障已解决。 |
| [自角色 HUD 面板资源前置条件](../../implementation/combat/self-hud-panel-resource.md)<br>`docs/findings/self-hud-panel-resource.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [自角色 HUD 刷新](../../implementation/combat/self-hud-refresh.md)<br>`docs/findings/self-hud-refresh.md` | 校正/关联后续证据 | 本页早期表量、初始化/效果未实现或部署状态保留当时范围。当前规范库核心schema5及模型扩展、SourceXY保存、HUD/跳跃和物品成功子集分别见当前状态与资料库约定。旧统计不作为当前全量来源；未验收项目不因后续定向检查变成实机通过。 |
| [服务端请求延迟诊断 B25（2026-10-09）](../../implementation/tools/server-latency-b25-20261009.md)<br>`docs/findings/server-latency-b25-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [当前Impact技能战斗字段映射](../../implementation/combat/skill-combat-data.md)<br>`docs/findings/skill-combat-data.md` | 校正/关联后续证据 | 本批射程候选的后续实际比较见目标距离；已支持狂斩/横扫斩子链见B18自动攻击、B23请求成功子链及B28战斗修复。未恢复全部C_SpellFormula、命中/暴击不表示已映射技能不能采用注明来源的V15候选；不能把旧偏移直接提升为当前字段。 |
| [定目标斧技能的怒气：当前字段、通知与 V15 候选状态](../../implementation/combat/skill-fury-chain-20261009.md)<br>`docs/findings/skill-fury-chain-20261009.md` | 校正/关联后续证据 | 本页当时“待主链集成”“未接范围技能”等交接已部分由B23与B28推进。仍按51501/51502、四档怒气和已资格效果分别登记，不扩成全部技能、复杂烙印或21职业战斗实现；移动无敌候选另见全模式巡逻。 |
| [当前技能日志传输与怒气图标证据](../../implementation/combat/skill-native-transport-and-fury-buffs-20261009.md)<br>`docs/findings/skill-native-transport-and-fury-buffs-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [强化实例到装备贡献与玩家属性的适配接口](../../implementation/items/strengthening-attribute-adaptation-20261009.md)<br>`docs/findings/strengthening-attribute-adaptation-20261009.md` | 正文/范围校正 | 强化负责人：公共API已接；kind7提交后派生属性另事务，不宣称原子接线。 |
| [实例六品质与强化属性合成（2026-10-09）](../../implementation/items/strengthening-quality-attribute-adaptation-20261009.md)<br>`docs/findings/strengthening-quality-attribute-adaptation-20261009.md` | 正文/范围校正 | 强化负责人：六品质与后续B26非零词条消费，旧保护范围属历史。 |
| [强化 RMI 台账、实现与 V15 差异核对](../../validation/strengthening-rmi-v15-audit-20261009.md)<br>`docs/findings/strengthening-rmi-v15-audit-20261009.md` | 新增交接 | 新增专项审阅：C64136 kind7与V15边界；存在一致性缺口，尚未实施修复。 |
| [横扫斩的完整范围与动作链（B28）](../../implementation/combat/sweep-skill-chain-b28-20261009.md)<br>`docs/findings/sweep-skill-chain-b28-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [当前目标技能的公式输入与动作映射（B23）](../../implementation/combat/targeted-skill-current-inputs-b23-20261009.md)<br>`docs/findings/targeted-skill-current-inputs-b23-20261009.md` | 保留 | 保留本页版本/批次证据与待验证范围；未发现本轮可依据后续记录纠正的冲突。 |
| [V15 普通 AI 参数、主动资格与选敌入口（B11）](../../research/v15/v15-ai-parameters-targeting-reconstruction-20261009.md)<br>`docs/findings/v15-ai-parameters-targeting-reconstruction-20261009.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [V15 技能属性修正与随机伤害下限](../../research/v15/v15-attribute-damage-reconstruction.md)<br>`docs/findings/v15-attribute-damage-reconstruction.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [V15角色基础成长与等级选行还原（B04）](../../research/v15/v15-base-growth-reconstruction.md)<br>`docs/findings/v15-base-growth-reconstruction.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [V15普通生物基础与动态属性（B07）](../../research/v15/v15-biology-attribute-reconstruction.md)<br>`docs/findings/v15-biology-attribute-reconstruction.md` | 校正/关联后续证据 | V15算法、地址与未展开分支继续限定原样本/本批；Impact实现缺口是当时对照，后续B18自动攻击、B23请求成功子链及B28战斗修复及B21生成器接入及全模式巡逻已有子集。不能把旧审计的“无战斗/无刷新/无属性消费”当现行全服状态，也不因接入候选而确认当前完整算法或实机。 |
| [V15：施法时间与技能冷却算法还原](../../research/v15/v15-cast-cooldown-reconstruction.md)<br>`docs/findings/v15-cast-cooldown-reconstruction.md` | 校正/关联后续证据 | 旧端施法/CD控制链是V15候选参考；本批Impact未映射范围已有目标技能时间适配子集，不代表所有类别、效果与资源状态都已恢复。 |
| [V15施法资源、材料消耗与打断还原（B03）](../../research/v15/v15-cast-resource-interruption-reconstruction.md)<br>`docs/findings/v15-cast-resource-interruption-reconstruction.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [V15：共享技能冷却、施法门控与保存恢复](../../research/v15/v15-cast-state-persistence-reconstruction.md)<br>`docs/findings/v15-cast-state-persistence-reconstruction.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [V15 ZoneServer 的命中、伤害与 HP 提交](../../research/v15/v15-combat-calculation-code.md)<br>`docs/findings/v15-combat-calculation-code.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [V15命中、闪避与防御换算参数（B06）](../../research/v15/v15-combat-rate-parameters-reconstruction.md)<br>`docs/findings/v15-combat-rate-parameters-reconstruction.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [V15 服务端资料的战斗参考](../../research/v15/v15-combat-reference.md)<br>`docs/findings/v15-combat-reference.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [V15 ZoneServer：战斗职责与处理链](../../research/v15/v15-combat-server-authority.md)<br>`docs/findings/v15-combat-server-authority.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [V15 普通怪死亡、经验与掉落代码还原（B01）](../../research/v15/v15-death-loot-reconstruction.md)<br>`docs/findings/v15-death-loot-reconstruction.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [V15 死亡清理、实体寿命与生成器边界（B12）](../../research/v15/v15-death-spawn-runtime-reconstruction-20261009.md)<br>`docs/findings/v15-death-spawn-runtime-reconstruction-20261009.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [V15 副本与场景机制参考](../../research/v15/v15-dungeons-reference.md)<br>`docs/findings/v15-dungeons-reference.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [V15动态属性getter还原（B03）](../../research/v15/v15-dynamic-attribute-reconstruction.md)<br>`docs/findings/v15-dynamic-attribute-reconstruction.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [V15 效果命令与可逆属性修改还原（B02）](../../research/v15/v15-effect-command-reconstruction.md)<br>`docs/findings/v15-effect-command-reconstruction.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [V15 Enchant 通用运行时还原（B01）](../../research/v15/v15-enchant-runtime-reconstruction.md)<br>`docs/findings/v15-enchant-runtime-reconstruction.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [V15装备属性合成算法还原 B01](../../research/v15/v15-equipment-attribute-reconstruction.md)<br>`docs/findings/v15-equipment-attribute-reconstruction.md` | 校正/关联后续证据 | V15算法、地址与未展开分支继续限定原样本/本批；Impact实现缺口是当时对照，后续B18自动攻击、B23请求成功子链及B28战斗修复及B21生成器接入及全模式巡逻已有子集。不能把旧审计的“无战斗/无刷新/无属性消费”当现行全服状态，也不因接入候选而确认当前完整算法或实机。 |
| [V15普通角色经验阈值与潜力点消费者（B05）](../../research/v15/v15-experience-points-reconstruction.md)<br>`docs/findings/v15-experience-points-reconstruction.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [V15 仇恨、攻击目标与奖励归属还原（B02）](../../research/v15/v15-hate-ownership-reconstruction.md)<br>`docs/findings/v15-hate-ownership-reconstruction.md` | 校正/关联后续证据 | 本批尚未本地接入属于早期交接，后续B18已使用实际提交伤害建立被动threat。它不证明主动scan、完整奖励归属与全部原生仇恨公式已实现。 |
| [V15 HP损伤与治疗提交](../../research/v15/v15-hp-damage-healing-reconstruction.md)<br>`docs/findings/v15-hp-damage-healing-reconstruction.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [V15 普通 Hunt / Return 控制流重建（B11）](../../research/v15/v15-hunt-return-runtime-reconstruction-20261009.md)<br>`docs/findings/v15-hunt-return-runtime-reconstruction-20261009.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [V15 ZoneServer 与 Impact RMI 注册对照](../../research/v15/v15-impact-rmi-comparison-20261009.md)<br>`docs/findings/v15-impact-rmi-comparison-20261009.md` | 校正/关联后续证据 | 各v5/v6/v8/v11对照表是其导出版本，旧拒绝、注解数和未接清单不随现行JSON回填。PC12/863严格对应不等于业务成功率；校正收口时115注解见RMI目录，玩家成功子集见B23与B28。 |
| [当前实现与 V15：战斗、技能、属性和移动审计](../../research/v15/v15-implementation-audit-combat.md)<br>`docs/findings/v15-implementation-audit-combat.md` | 校正/关联后续证据 | V15算法、地址与未展开分支继续限定原样本/本批；Impact实现缺口是当时对照，后续B18自动攻击、B23请求成功子链及B28战斗修复及B21生成器接入及全模式巡逻已有子集。不能把旧审计的“无战斗/无刷新/无属性消费”当现行全服状态，也不因接入候选而确认当前完整算法或实机。 |
| [V15 对照：背包、穿脱、使用/buff、商城与强化实现审计](../../research/v15/v15-implementation-audit-items.md)<br>`docs/findings/v15-implementation-audit-items.md` | 校正/关联后续证据 | V15算法、地址与未展开分支继续限定原样本/本批；Impact实现缺口是当时对照，后续B18自动攻击、B23请求成功子链及B28战斗修复及B21生成器接入及全模式巡逻已有子集。不能把旧审计的“无战斗/无刷新/无属性消费”当现行全服状态，也不因接入候选而确认当前完整算法或实机。 |
| [当前实现审计：场景、野怪 AI、任务与副本](../../research/v15/v15-implementation-audit-world.md)<br>`docs/findings/v15-implementation-audit-world.md` | 校正/关联后续证据 | V15算法、地址与未展开分支继续限定原样本/本批；Impact实现缺口是当时对照，后续B18自动攻击、B23请求成功子链及B28战斗修复及B21生成器接入及全模式巡逻已有子集。不能把旧审计的“无战斗/无刷新/无属性消费”当现行全服状态，也不因接入候选而确认当前完整算法或实机。 |
| [当前实现与V15参考端的差异审计](../../research/v15/v15-implementation-gap-audit-20261008.md)<br>`docs/findings/v15-implementation-gap-audit-20261008.md` | 校正/关联后续证据 | V15算法、地址与未展开分支继续限定原样本/本批；Impact实现缺口是当时对照，后续B18自动攻击、B23请求成功子链及B28战斗修复及B21生成器接入及全模式巡逻已有子集。不能把旧审计的“无战斗/无刷新/无属性消费”当现行全服状态，也不因接入候选而确认当前完整算法或实机。 |
| [V15 MissionServer 网络注册表补全（B22）](../../research/v15/v15-mission-rmi-registry-b22-20261009.md)<br>`docs/findings/v15-mission-rmi-registry-b22-20261009.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [Mission 场景条件、启停与排期消费者（B21）](../../research/v15/v15-mission-scene-events-b21-20261009.md)<br>`docs/findings/v15-mission-scene-events-b21-20261009.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [Mission 数量补足、启停与死亡补刷（B21）](../../research/v15/v15-mission-spawn-population-b21-20261009.md)<br>`docs/findings/v15-mission-spawn-population-b21-20261009.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [V15 怪物战斗 AI 原生代码参考](../../research/v15/v15-monster-combat-ai-code.md)<br>`docs/findings/v15-monster-combat-ai-code.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [V15 怪物出生、移除与刷新边界（B02）](../../research/v15/v15-monster-spawn-reconstruction.md)<br>`docs/findings/v15-monster-spawn-reconstruction.md` | 校正/关联后续证据 | 本批未开放Mission或未读外部生成消费者是历史研究边界；后续13339样本已读Mission场景事件、数量/补刷，并有B21本地固定点接入。不重复以Zone空Execute判定无外部业务；Mission旧算法仍非当前Impact协议证据，完整事件投递尚未接入。 |
| [V15 NPC 对话与商店业务参考](../../research/v15/v15-npc-interaction-business-20261009.md)<br>`docs/findings/v15-npc-interaction-business-20261009.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [V15 普通攻击执行、计时与返程恢复（B12）](../../research/v15/v15-ordinary-attack-execution-reconstruction-20261009.md)<br>`docs/findings/v15-ordinary-attack-execution-reconstruction-20261009.md` | 校正/关联后续证据 | V15算法、地址与未展开分支继续限定原样本/本批；Impact实现缺口是当时对照，后续B18自动攻击、B23请求成功子链及B28战斗修复及B21生成器接入及全模式巡逻已有子集。不能把旧审计的“无战斗/无刷新/无属性消费”当现行全服状态，也不因接入候选而确认当前完整算法或实机。 |
| [V15 普通攻击通知与当前最小接入候选（B17）](../../research/v15/v15-ordinary-attack-notification-reconstruction-b17-20261009.md)<br>`docs/findings/v15-ordinary-attack-notification-reconstruction-b17-20261009.md` | 校正/关联后续证据 | V15算法、地址与未展开分支继续限定原样本/本批；Impact实现缺口是当时对照，后续B18自动攻击、B23请求成功子链及B28战斗修复及B21生成器接入及全模式巡逻已有子集。不能把旧审计的“无战斗/无刷新/无属性消费”当现行全服状态，也不因接入候选而确认当前完整算法或实机。 |
| [V15 普通巡逻控制与 Impact 候选接入（B10）](../../research/v15/v15-patrol-runtime-reconstruction-20261009.md)<br>`docs/findings/v15-patrol-runtime-reconstruction-20261009.md` | 校正/关联后续证据 | 更新当前支持范围、导航或已确认的阶段冲突；详见本页改动。 |
| [V15 玩家普通攻击的空命中切片回退（B26）](../../research/v15/v15-player-kfm-fallback-b26-20261009.md)<br>`docs/findings/v15-player-kfm-fallback-b26-20261009.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [V15 玩家对普通怪物的普攻裁定与时序（B19）](../../research/v15/v15-player-ordinary-attack-reconstruction-b19-20261009.md)<br>`docs/findings/v15-player-ordinary-attack-reconstruction-b19-20261009.md` | 校正/关联后续证据 | V15算法、地址与未展开分支继续限定原样本/本批；Impact实现缺口是当时对照，后续B18自动攻击、B23请求成功子链及B28战斗修复及B21生成器接入及全模式巡逻已有子集。不能把旧审计的“无战斗/无刷新/无属性消费”当现行全服状态，也不因接入候选而确认当前完整算法或实机。 |
| [V15手里剑能量恢复与虚无队列使用还原（B04）](../../research/v15/v15-profession-resource-reconstruction.md)<br>`docs/findings/v15-profession-resource-reconstruction.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [V15 币种、好友经验与生产经验最终消费者（B05）](../../research/v15/v15-reward-consumer-reconstruction.md)<br>`docs/findings/v15-reward-consumer-reconstruction.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [V15 死亡奖励名单、队伍扩展与提交门槛（B03）](../../research/v15/v15-reward-qualification-reconstruction.md)<br>`docs/findings/v15-reward-qualification-reconstruction.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [V15 普通死亡金币、DKP、生产经验与积分提交（B04）](../../research/v15/v15-reward-submit-reconstruction.md)<br>`docs/findings/v15-reward-submit-reconstruction.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [V15 参考研究：野外、副本与战斗入口](../../research/v15/v15-runtime-research-summary.md)<br>`docs/findings/v15-runtime-research-summary.md` | 校正/关联后续证据 | V15算法、地址与未展开分支继续限定原样本/本批；Impact实现缺口是当时对照，后续B18自动攻击、B23请求成功子链及B28战斗修复及B21生成器接入及全模式巡逻已有子集。不能把旧审计的“无战斗/无刷新/无属性消费”当现行全服状态，也不因接入候选而确认当前完整算法或实机。 |
| [V15 场景生成事件与 Zone 消费边界（B10）](../../research/v15/v15-scene-spawn-event-reconstruction-20261009.md)<br>`docs/findings/v15-scene-spawn-event-reconstruction-20261009.md` | 校正/关联后续证据 | 本批未开放Mission或未读外部生成消费者是历史研究边界；后续13339样本已读Mission场景事件、数量/补刷，并有B21本地固定点接入。不重复以Zone空Execute判定无外部业务；Mission旧算法仍非当前Impact协议证据，完整事件投递尚未接入。 |
| [V15 生成点定义与实体寿命消费者（B03）](../../research/v15/v15-spawn-definition-reconstruction.md)<br>`docs/findings/v15-spawn-definition-reconstruction.md` | 校正/关联后续证据 | 本批未开放Mission或未读外部生成消费者是历史研究边界；后续13339样本已读Mission场景事件、数量/补刷，并有B21本地固定点接入。不重复以Zone空Execute判定无外部业务；Mission旧算法仍非当前Impact协议证据，完整事件投递尚未接入。 |
| [V15普通出生位置与巡逻策略（B08）](../../research/v15/v15-spawn-patrol-policy-reconstruction.md)<br>`docs/findings/v15-spawn-patrol-policy-reconstruction.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [V15 生成数量、补刷排期与可实现生命周期边界（B20）](../../research/v15/v15-spawn-population-reconstruction-b20-20261009.md)<br>`docs/findings/v15-spawn-population-reconstruction-b20-20261009.md` | 校正/关联后续证据 | 本批未开放Mission或未读外部生成消费者是历史研究边界；后续13339样本已读Mission场景事件、数量/补刷，并有B21本地固定点接入。不重复以Zone空Execute判定无外部业务；Mission旧算法仍非当前Impact协议证据，完整事件投递尚未接入。 |
| [V15 ZoneServer：施法距离与范围目标代码](../../research/v15/v15-spell-range-code.md)<br>`docs/findings/v15-spell-range-code.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [V15技能目标与敌我关系还原（B04）](../../research/v15/v15-target-relation-reconstruction.md)<br>`docs/findings/v15-target-relation-reconstruction.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [V15实体更新事件容器与实时调度还原（B05）](../../research/v15/v15-update-event-scheduling-reconstruction.md)<br>`docs/findings/v15-update-event-scheduling-reconstruction.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [V15 参考包：野外生物、AI、巡逻与掉落](../../research/v15/v15-wild-monsters-reference.md)<br>`docs/findings/v15-wild-monsters-reference.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [V15 Zone 出生位置、回程锚点与实体生命周期（B15）](../../research/v15/v15-zone-spawn-lifecycle-reconstruction-b15-20261009.md)<br>`docs/findings/v15-zone-spawn-lifecycle-reconstruction-b15-20261009.md` | 保留 | 保留限定V15样本的算法、地址、调用链及未读分支；不新增Impact语义确认。 |
| [客户端资料表与字段查询](../../snapshots/20261016/project/client-data-query-schema.md)<br>`docs/project/client-data-query-schema.md` | 校正/关联后续证据 | 核心schema5与模型扩展版本分别登记；后续KFM元数据、字段与原始payload仍存同一规范库，见模型扩展约定。文本表总量不包含模型资源，旧库文件SHA不是同版本补库后的永久身份。 |
| [客户端资料库](../../snapshots/20261016/project/client-reference-database.md)<br>`docs/project/client-reference-database.md` | 校正/关联后续证据 | 更新当前支持范围、导航或已确认的阶段冲突；详见本页改动。 |
| [源神模块第一版](../../snapshots/20261016/project/eidolon-module.md)<br>`docs/project/eidolon-module.md` | 正文/范围校正 | 源神负责人：内部事务原型与Zone解析/拒绝分开，默认候选池缺失，定向检查规则。 |
| [装备强化实现与运营配置](../../snapshots/20261016/project/equipment-strengthening.md)<br>`docs/project/equipment-strengthening.md` | 正文/范围校正 | 强化负责人：公共属性已接、六档效果、B27最大耐久与两次事务边界。 |
| [首个 Git 基线与远程仓库](git-baseline-20261009.md)<br>`docs/project/git-baseline-20261009.md` | 保留 | 保留本页限定规则或明确日期的交接；全量检查按总负责人执行约定。 |
| [浏览器 GM 工具框架](../../snapshots/20261016/project/gm-console.md)<br>`docs/project/gm-console.md` | 校正/关联后续证据 | RMI查看页的“只读、不写账号”边界只适用于该页。GM账号管理另有注册、改密等写操作，不以RMI查看能力覆盖整个工作台；早期“保持暂停”已由当前执行约定中的恢复移植授权替代。 |
| [实现位置与目录说明归档（2026-10-09）](layout-history-20261009.md)<br>`docs/project/layout-history-20261009.md` | 保留 | 归档原文冻结；只供追溯，不作为当前执行、功能、统计或运行状态。 |
| [目录规划](../../snapshots/20261016/project/layout.md)<br>`docs/project/layout.md` | 保留 | 保留本页限定规则或明确日期的交接；全量检查按总负责人执行约定。 |
| [本地账号注册与密码登录](../../snapshots/20261016/project/local-accounts.md)<br>`docs/project/local-accounts.md` | 校正/关联后续证据 | 文中的密码修改/找回缺口指登录器自助流程；GM管理员重置密码属于另一个已登记入口，见GM工作台。不将管理员重置写成用户自助找回已完成；历史schema6迁移和检查结果保留原时点。 |
| [本地登录器](../../snapshots/20261016/project/local-launcher.md)<br>`docs/project/local-launcher.md` | 校正/关联后续证据 | 更新当前支持范围、导航或已确认的阶段冲突；详见本页改动。 |
| [数据驱动任务引擎](../../snapshots/20261016/project/quest-engine.md)<br>`docs/project/quest-engine.md` | 校正/关联后续证据 | 业务库schema4“下次启动迁移”是引擎初版交接，后续共享业务库已有更高版本迁移，不能降级回4。任务事务原型仍不等于原生任务宏、网络成功反馈与实机任务闭环，当前边界见状态。 |
| [README 阶段记录归档（2026-10-09）](readme-history-20261009.md)<br>`docs/project/readme-history-20261009.md` | 保留 | 归档原文冻结；只供追溯，不作为当前执行、功能、统计或运行状态。 |
| [2026-10-09 本轮停止点](server-reconstruction-pause-checkpoint-20261009.md)<br>`docs/project/server-reconstruction-pause-checkpoint-20261009.md` | 校正/关联后续证据 | 更新当前支持范围、导航或已确认的阶段冲突；详见本页改动。 |
| [服务端业务逻辑分批还原进度](server-reconstruction-progress.md)<br>`docs/project/server-reconstruction-progress.md` | 校正/关联后续证据 | 本页是分批历史流水，90/98/107等数字、规范库41ba…及PID均限定各批归档快照。“最新”“当前”“下一步”按所在批次理解。校正收口时1140注册与115注解是独立轴，见RMI目录；后续支持范围统一见当前状态。暂停后已有B23/B26/B28/B29和全模式巡逻成果，不将历史未实现列表当现行需求。 |
| [服务端逆向参考与Impact适配约定](../../snapshots/20261016/project/server-reference-policy.md)<br>`docs/project/server-reference-policy.md` | 校正/关联后续证据 | 更新当前支持范围、导航或已确认的阶段冲突；详见本页改动。 |
| [共享场景与战斗基础：第一阶段](shared-scene-combat-foundation.md)<br>`docs/project/shared-scene-combat-foundation.md` | 校正/关联后续证据 | 本页正文是I01–I04/B08基础阶段记录。早期全无AI、成功技能、死亡补刷及C59811统一S1978拒绝均只适用于该阶段；后续已有B18自动攻击、B21固定生成器、B23请求成功子链和B28技能失败响应修复。奖励/掉落、完整多人可见及复杂事件仍未随同完成；历史失败与检查结果保持原批次。 |
| [状态流水归档（截至 2026-10-09）](status-history-20261009.md)<br>`docs/project/status-history-20261009.md` | 保留 | 归档原文冻结；只供追溯，不作为当前执行、功能、统计或运行状态。 |
| [当前状态](../../snapshots/20261016/project/status.md)<br>`docs/project/status.md` | 校正/关联后续证据 | 更新当前支持范围、导航或已确认的阶段冲突；详见本页改动。 |
| [场景生物速度更新：Impact 18.0.1.58](../../snapshots/20261016/protocols/actor-movement-speed.18.0.1.58.md)<br>`docs/protocols/actor-movement-speed.18.0.1.58.md` | 保留 | 保留当前Impact线格式/消费者记录；编码、成功子集和实机状态分别判断。 |
| [生物死亡状态通知](../../snapshots/20261016/protocols/biology-death-state.18.0.1.58.md)<br>`docs/protocols/biology-death-state.18.0.1.58.md` | 保留 | 保留当前Impact线格式/消费者记录；编码、成功子集和实机状态分别判断。 |
| [普通 buff 的添加、刷新与移除](../../snapshots/20261016/protocols/buffs.md)<br>`docs/protocols/buffs.md` | 校正/关联后续证据 | 首批持续HP药水只是本页初版范围。后续怒气链与B23技能效果已有51241..51244永久四档及51245伤害子链；这不证明通用叠加、驱散、全部负面状态或药水图标实机验收。 |
| [自身职业资源通知 S8034：斧系怒气](../../snapshots/20261016/protocols/class-resource-fury.md)<br>`docs/protocols/class-resource-fury.md` | 保留 | 保留当前Impact线格式/消费者记录；编码、成功子集和实机状态分别判断。 |
| [源神召唤与洗炼请求线索](../../snapshots/20261016/protocols/eidolon-requests.md)<br>`docs/protocols/eidolon-requests.md` | 正文/范围校正 | 源神负责人：网络拒绝占位与内部原型状态分开。 |
| [装备强化请求：通用加工kind7](../../snapshots/20261016/protocols/equipment-strengthening.md)<br>`docs/protocols/equipment-strengthening.md` | 正文/范围校正 | 强化负责人：packed倍率与六品质编码，消费及实机范围。 |
| [快捷栏保存与登录恢复](../../snapshots/20261016/protocols/hotbars.18.0.1.58.md)<br>`docs/protocols/hotbars.18.0.1.58.md` | 校正/关联后续证据 | 本批“运行服尚未更新”和全量失败只描述当时快照；本次未重新核实快捷栏部署或实机重登。保留失败日志，不以其他批次统一通过自动改写为本批通过；当前交接见状态。 |
| [本地背包与装备](../../snapshots/20261016/protocols/inventory.md)<br>`docs/protocols/inventory.md` | 正文/范围校正 | 更新当前支持范围、导航或已确认的阶段冲突；详见本页改动。 |
| [商城交易与领取](../../snapshots/20261016/protocols/item-mall-transactions.md)<br>`docs/protocols/item-mall-transactions.md` | 正文/范围校正 | 更新当前支持范围、导航或已确认的阶段冲突；详见本页改动。 |
| [商城入口、空目录与待领取列表](../../snapshots/20261016/protocols/item-mall.md)<br>`docs/protocols/item-mall.md` | 校正/关联后续证据 | 更新当前支持范围、导航或已确认的阶段冲突；详见本页改动。 |
| [普通物品使用](../../snapshots/20261016/protocols/item-use.md)<br>`docs/protocols/item-use.md` | 保留 | 保留当前Impact线格式/消费者记录；编码、成功子集和实机状态分别判断。 |
| [初始跳跃技能登记](../../snapshots/20261016/protocols/jump-learned-abilities.md)<br>`docs/protocols/jump-learned-abilities.md` | 校正/关联后续证据 | 早期二段未实现、HUD失败和mode2异常姿势属于当时复测；后续当前请求/实现及实机边界见起跳与空翻和HUD资源修复。保留原失败记录，不再将其当最终实现状态。 |
| [跳跃协议与当前对齐范围](../../snapshots/20261016/protocols/jumping.md)<br>`docs/protocols/jumping.md` | 校正/关联后续证据 | 本页“不实现普通攻击/通用技能CD”限定跳跃组件职责；服务端其他链路已有B23及B28成功子集，不能据跳跃模块边界判断全服仍无战斗。 |
| [登录与角色协议](../../snapshots/20261016/protocols/login-characters.md)<br>`docs/protocols/login-characters.md` | 校正/关联后续证据 | 更新当前支持范围、导航或已确认的阶段冲突；详见本页改动。 |
| [当前近战属性结果与命中缓存 S45144](../../snapshots/20261016/protocols/melee-attribute-result.18.0.1.58.md)<br>`docs/protocols/melee-attribute-result.18.0.1.58.md` | 保留 | 保留当前Impact线格式/消费者记录；编码、成功子集和实机状态分别判断。 |
| [场景移动协议](../../snapshots/20261016/protocols/movement.md)<br>`docs/protocols/movement.md` | 校正/关联后续证据 | 更新当前支持范围、导航或已确认的阶段冲突；详见本页改动。 |
| [Impact .58 NPC 对话与普通商店](../../snapshots/20261016/protocols/npc-interaction.18.0.1.58.md)<br>`docs/protocols/npc-interaction.18.0.1.58.md` | 正文/范围校正 | 物品负责人：P0/P1首批成功购买范围；旧拒绝用例属于早期开窗阶段。 |
| [当前普通攻击表现：S219 与权威 HP](../../snapshots/20261016/protocols/ordinary-melee-presentation.18.0.1.58.md)<br>`docs/protocols/ordinary-melee-presentation.18.0.1.58.md` | 保留 | 保留当前Impact线格式/消费者记录；编码、成功子集和实机状态分别判断。 |
| [当前玩家普通攻击命令 C31053](../../snapshots/20261016/protocols/ordinary-player-attack.18.0.1.58.md)<br>`docs/protocols/ordinary-player-attack.18.0.1.58.md` | 保留 | 保留当前Impact线格式/消费者记录；编码、成功子集和实机状态分别判断。 |
| [Impact 普通技能结果](../../snapshots/20261016/protocols/ordinary-skill-results.md)<br>`docs/protocols/ordinary-skill-results.md` | 校正/关联后续证据 | 前半是B07结果编码及当时拒绝阶段，末尾B23已接狂斩51501；后续B28扩横扫斩51502并修正技能失败响应与死亡同步。通用codec存在不等于全部技能、效果或实机完成；按具体成功子链登记。 |
| [玩家动作请求与失败通知](../../snapshots/20261016/protocols/player-actions.md)<br>`docs/protocols/player-actions.md` | 保留 | 保留当前Impact线格式/消费者记录；编码、成功子集和实机状态分别判断。 |
| [RMI 语义注解与完整标记表](../../snapshots/20261016/protocols/rmi-catalog.md)<br>`docs/protocols/rmi-catalog.md` | 正文/范围校正 | RMI负责人：115注解、C5016个人货币子集与历史导出范围。 |
| [场景生物攻击目标关系更新 S38043](../../snapshots/20261016/protocols/scene-attack-relation-update.18.0.1.58.md)<br>`docs/protocols/scene-attack-relation-update.18.0.1.58.md` | 保留 | 保留当前Impact线格式/消费者记录；编码、成功子集和实机状态分别判断。 |
| [场景生物实体](../../snapshots/20261016/protocols/scene-entities.md)<br>`docs/protocols/scene-entities.md` | 校正/关联后续证据 | 首批实体/线性巡逻数量与行为是当时阶段快照。后续共享生成器、AI、返程和mode0..6候选见当前状态；不同活动开关、定义与演员统计不互换，也不证明当前服务运行。 |
| [本地场景初始化](../../snapshots/20261016/protocols/scene-initialization.md)<br>`docs/protocols/scene-initialization.md` | 校正/关联后续证据 | 正文按2026-10-07/08各次复测保留失败与通过。22:08的HUD/单跳失败不是最终状态：后续HUD资源修复、二段跳与空翻有独立记录；SourceXY持久化与普通战斗另见当前状态。不把最小入场通过推广到全部背包、NPC、任务或战斗验收。 |
| [Impact 生物移动取消与位置校正（B11）](../../snapshots/20261016/protocols/scene-motion-cancel.18.0.1.58.md)<br>`docs/protocols/scene-motion-cancel.18.0.1.58.md` | 保留 | 保留当前Impact线格式/消费者记录；编码、成功子集和实机状态分别判断。 |
| [目标选择报告](../../snapshots/20261016/protocols/target-selection.md)<br>`docs/protocols/target-selection.md` | 保留 | 保留当前Impact线格式/消费者记录；编码、成功子集和实机状态分别判断。 |
| [World 与 Zone 协议](../../snapshots/20261016/protocols/world-zone.md)<br>`docs/protocols/world-zone.md` | 校正/关联后续证据 | 更新当前支持范围、导航或已确认的阶段冲突；详见本页改动。 |
| [文档导航](../../snapshots/20261016/docs-README.md)<br>`docs/README.md` | 校正/关联后续证据 | 更新当前支持范围、导航或已确认的阶段冲突；详见本页改动。 |

## 本轮文档验证

本轮136份改动/新增Markdown的指定文件pre-commit与git diff --check通过；1512个本地链接及锚点核对无错误，完整目录241项与逐篇清单243项覆盖一致，三份历史入口归档字节保持不变。该次校正收口时RMI主台账实读115注解；后续变化见下段，不回填本次验证结果。未启动工程全量check、全量服务端测试或业务部署。
本轮前后文件SHA与逐篇机器清单保存在忽略目录`work/tmp/doc-audit-20261009/`，供本机复核；公开结论与后续入口保存在本页及各模块正文。

## 校正收口后的菜单退出交接

2026-10-09，RMI负责人后续交付C25499 Type1/Field16=FFFFFFFF菜单回选人子集，台账由115增至116注解，未注解由1025降至1024。上方243项逐篇表和115计数保留为此前校正快照，本段先纳入以下2份退出报告，随后登记2份登录器/选人故障报告；当前完整目录增至245项。

| 后续文档 | 登记范围 |
| --- | --- |
| [菜单退出协议](../../snapshots/20261016/protocols/session-exit.18.0.1.58.md) | 当前9字节解析、退出等待与World角色列表消费证据；Zone清理定向通过，宿主整合/实机待验。 |
| [退出接入记录](../../implementation/character/session-exit-rmi-20261009.md) | 六组Zone及RMI目录定向结果；原World路由、再入场和部署由总负责人收口，不扩返回登录后的SDK/重新鉴权。 |

此前World S60647创建/选人实机confirmedSubset保留，新菜单回选人另标pending；不将旧实机子集迁移成新入口验收。此次文档同步未执行IDA、业务测试或重启。

同时登记[登录器启动等待修复](../../implementation/tools/launcher-server-startup-wait-20261009.md)及[选人时装外观](../../validation/character-selection-costume-preview-20261009.md)：前者有19项登录器定向结果，后者有持久group0/1时装的定向/TCP证据；运行副本与新画面验收仍按总负责人后续交接。后续入口同步只检查改动文档，未重审此前逐篇快照或执行工程全量检查。

## 2026-10-10：主武器共用契约入口增补

武器负责人交付[全职业主武器共用战斗契约](../../implementation/combat/all-profession-main-weapon-combat-contracts-20261009.md)，原穿戴报告另有后续链接。本次只同步导航、状态与目录入口，此前逐篇审阅快照及验证计数保留。21种当前定义、动作/掩码、单主手选择和属性基线持久化的定向结果，不等于21职业实际战斗或实机完成；正式核心、宏消费、模型时序与Runtime仍由相应负责人对接。未新增工程测试、IDA或部署。

## 2026-10-10：退出倒计时阶段最终运行交接

总负责人交付的新流程为C25499准备→S41293倒计时；C45423/S23117取消；C80合格确认后持有准确原World gate清理旧Zone，先S23181清场，再S60647列表/完成。会话负责人五组定向通过，00:12快照已部署，PID41952、DLL SHA-256 `9e773ca3e09c5df5bce08f85e5d837bda2a0d719202d54ff032236a50cc8bd52`。运行及manifest路径见[状态页](../../snapshots/20261016/project/status.md)。本页仅记录总负责人交接，没有重新探测进程或执行业务验证。

RMI注解现为121、未注解1019，此前115/116快照与各阶段验证结果仍冻结。旧立即清理方案曾实机失败，不能因追加前的PASS改为成功；新倒计时整链画面仍pending。选人时装已由用户确认正常，返回登录后的SDK/重新鉴权继续延期，坐下动作仍未知。

角色会话与切换角色、角色属性与成长已有独立负责人；名称和职责按[联络约定](../../snapshots/20261016/project/server-reference-policy.md)及当前聊天列表核对，RMI汇总不接管业务实现。本次只同步四份入口文档，未扩大历史审计、工程测试或部署范围。

## 2026-10-10：切换角色主链用户汇总验收

约00:26（Asia/Shanghai），用户在角色会话负责人聊天直接反馈“验收无问题”。负责人已在[退出协议](../../snapshots/20261016/protocols/session-exit.18.0.1.58.md)及[接入记录](../../implementation/character/session-exit-rmi-20261009.md)登记本轮切换角色返回选人及重入链实机通过，中央[状态页](../../snapshots/20261016/project/status.md)同步。00:12 ready/clientVerified=false、原始定向manifest、前文各阶段pending及旧方案失败仍保留为当时事实。

该反馈是主链汇总验收，没有逐项操作记录；不将异常取消、战斗、并发或故障注入逐项标为用户实测。返回登录/SDK重新鉴权、坐下、立即按钮、频道与完整跨地图仍是独立缺口。本次仅同步两份状态/交接入口，没有再改业务源码、部署、操作数据库或执行业务测试。
