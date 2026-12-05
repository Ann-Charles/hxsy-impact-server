# 十源神公共目标类别与生物HP上限同步

日期：2026-10-18。来源只使用当前Impact规范SQLite和已保存的当前客户端证据；没有新增V15参考。此记录的生产改动仅完成隔离增量编译和修改文件reuse，尚未部署、未运行新账号/场景测试，不能称十源神实战通过。原单owner源神2/54001实际30156伤害等既有结果保持其原范围。

## 当前资料准入

只读runner引用本批已部署的Core（SHA256 `91cd427a68371ee0b988f3bda5a57b0585d4505dba3d29bacad1978782196f52`），通过公共`GetCombatAppearance(partner,80,1)`读取当前拥有编队计划中的十种。每种恰有三项基础动作，所选模型静态关联、实际KFM action、Motion hit/end、属性基线和所访问效果后代均无静态Gap。来源/原宏/模型资源/时序/后代完整导出在 `work/exports/20261018/eidolon-ten-current-catalog-audit.json`；修后隔离程序集另存 `eidolon-ten-after-public-fix-catalog-audit.json`，不覆盖旧结果。

| 源神 | 模型 | 80级1星候选HP / 攻击 | 三项基础技能 | 此次相关类别 |
| --- | --- | --- | --- | --- |
| 2 亞當 | m610 | 131654 / 64565 | 54001、54002、54003 | 直线、单体、自身范围伤害 |
| 3 夏娃 | m670 | 106577 / 77237 | 54004、54005、54006 | DOT、mode3范围恢复3001 |
| 4 燭龍 | m730 | 131654 / 64565 | 54007、54008、54009 | 目标范围、1082→49445减速 |
| 5 貝卡薩斯 | m790 | 106577 / 64565 | 54010、54011、54012 | 直线/目标范围、多hit、DOT |
| 6 阿璃 | m951 | 125385 / 68789 | 54432、54433、54434 | 多hit、mode3范围恢复3001 |
| 7 千玉 | m979 | 106577 / 77237 | 41253、41254、41255 | 目标范围、mode3次数盾2069→141931 |
| 103 阿基里斯 | m651 | 119116 / 64565 | 54055、54056、54057 | mode3增益2091 |
| 106 基加美修 | m661 | 131654 / 64565 | 54019、54020、54021 | mode3增益2091 |
| 109 加百列 | m711 | 131654 / 64565 | 54064、54065、54066 | 1081→53913周期7001→53912队伍增益 |
| 112 希瓦 | m721 | 119116 / 64565 | 54028、54029、54030 | 1081→53911周期7001→53910队伍增益 |

这些值沿当前成长原值的既有本地映射，不是官服公式。真实拥有等级如更高仍由Game/Map使用实际值，runner没有改持久数据；等级1..100、星1..4的现有边界不扩大。特殊模板63500的AI5仍用当前walk=5/run=0友方步行策略；不套用普通敌对AI。

## 公共执行缺口与修复

1. 旧`OwnedSummon`将所有属性7零伤害辅助交给owner单体，又用其`MaximumRange=0`追赶owner精确坐标，导致mode3的范围恢复、盾和增益既漏队友又可能迟迟不出招。现在mode1/3选择当前宠物作自身anchor；mode3以该宠物当前位置和当前资料extent收集同队存活玩家，通过同一原生动作/效果/HP出口逐接收者执行。源神队伍关系来自当前召唤实例绑定的准确owner lease与服务端队伍权威；模板、显示owner编号和距离均不能产生友军资格。队伍变更/死亡/退休后继续复核关系与代次。
2. 旧目标型范围伤害只结算primary，只有mode0自身范围有多目标。现在当前target4/5、正extent且shape0/1/2/16的类别复用现有`ScenePlayerTargetSkillAreaPolicy`，含目标圆、直线和锥形政策；shape2沿现有普通技能圆形政策，不能冒称已还原官方警示几何。每个接收者有独立结果、根效果、护盾和HP提交，仍共用同一个cast。未支持的形状不在源神Catalog中假装完整准入。
3. 109/112的1081交换后，短期包装实例的caster成为原敌方、target成为准确宠物。旧mode3/友方7001按caster找队友得到空集合；现在目标圆心类别按target的真实owner确定队伍，且`OriginalCaster=false`以该准确target作为child来源。caster中心/宠物关系类别保留原路径。这是当前参数形状和增益说明支持的本地源策略，仍需真实Buff来源、受益人、时长/周期与离场验证。
4. 正向kind1 HP动作的OwnedSummon友方门扩展到准确owner投影后的同队接收者；负向HP、无owner生物、未知原召唤实例、过期源效果和独立持久HP owner门继续拒绝。源神3001实际恢复仍必须有缺血和HP增长，Buff存在不能替代恢复证据。

自动技能仍按三基础组原顺序和实际单技/共享组CD轮转；未选敌时不会跳过前序攻击单独构造离战治疗轮转。utility范围只收集活的同队玩家，不包含全部友方NPC/其它宠物。每次cast在首次hit冻结范围接收者，后续slice核当前代次/存活/队伍；没有将这项本地时序解释为官方每hit重新选取。手动、连携、守护、熟练度升级、独立普攻和完整拥有UI不属于此次自动出战入口，仍保持模块原边界。

## 51701真实HP净差与动态最大HP

`work/logs/20261018/six-harp-right60-002/`原件保留。出生S36124的current/max均为1999999999；51701的S8941正伤138069，同次S53742/key0净差却为-199999999。当前effect51701含主武条件3107/50373、移速2051=-15及2085六轴全-10，文字也明确全基础能力-10%。公共算法先提交伤害，当前HP1999861930，再把新MaxHP按float候选编译为1800000000并夹限，最终净差恰为199999999。它不是2亿直接伤害，也不是模板override丢失。独立原帧、公式、顺序和所有原件SHA在 `work/tmp/harp51701-hp-002-independent-audit.json`。

原`ZoneSceneRuntime`只同步当前HP，动态生物MaxHP留在出生缓存。本次补S53742/key6准确整数差量：当前出生constructor `14045AEA9`和getter `140477DC0`均取actor.data+32；当前完整41行`1403ECF60`对非2/12的key<33执行`data+8+4*key += delta`，故key6精确指向MaxHP。样本完整SHA仍是 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；带内身份和setter证据见 `combat-closure-20261008/biology-stats/identity.json`、`biology-property-key-read-set.json`、`biology-delta-and-level-ui-context.json`。没有新查IDA或造未知property。

出口仅遍历生物，记录每观察者spawn/remove对应的sentMaxHp，在同snapshot当前HP纠正前发送；超signed32差值以原有符号累加语义分段，未用float绝对值丢精度。玩家自身和其他玩家仍沿既有DerivedStats/出现链，本次不重复发送玩家MaxHP。

`SharedSceneSnapshot.HealthLimitChanges`增加有界、按sequence缓存的`SceneHealthLimitChange`，保留actor/incarnation和旧新HP/MaxHP，区分`MaximumChanged`与`MaximumClamped`；受共同操作before-image/隐藏出生的变化在发布前过滤。夹限另有结构化日志，未写ActualDamage、hit、proc、仇恨、奖励或第二HP发布通道。公开key0依然是净HP，不能从其单值反推各技能伤害。动态MaxHP的真实协议/UI刷新、所有旁观者与夹限日志仍待root集中批次；静态getter/写入不等于图形客户端已验收。

## 检查与后续验收

隔离构建目录 `work/build/eidolon-friend-maxhp-20261018/`，MapHost必要增量编译；修改文件`server:reuse:check`单独记录于 `work/tmp/eidolon-friend-maxhp-20261018-{build,reuse}.log`。没有默认build、服务启停、真实账号操作或夹具。随后由总负责人选择正常更新并串行复用真实账号验证：每源神三基础技能精确来源/效果key、DOT/治疗/盾/增益、同cast范围多目标、同队受益/队外排除、召回/替换/owner死亡/离场，以及MaxHP施加/到期的HP净差分类。
