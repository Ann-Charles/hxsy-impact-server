# 手里剑替身公共发射体缺口：D205／206／209

## 实际失败与范围

本次修复起因是真实保留角色2976的四次事件提案拒绝，不是静态扫描得到的假设。原件保持不变：D205的`map-whole-append.log`原行34、51，D206原行46，D209原行29，均为：

```text
equipment-event/51000: times-shield-follow-up-unavailable/52748:
slot1: fixed-emitter-template-level-model-body-or-lifetime-unqualified
proposedRevision=0, canCommit=False, mayCommitHealth=False
```

目录分别是`work/logs/20261019/cde-boss-D-43680-repeat1-205/`、`cde-boss-D-43680-repeat2-206/`、`cde-boss-D-45903-repeat1-209/`。这证明该公共事件提案没有成功提交；不能据此宣称之前已经产生的全部Boss伤害被回滚，也不能把整场Boss结果升级为职业事件通过。逐行原文、原件SHA与字节数见[独立审计](../../work/tmp/remaining-decoy-fixed-emitter-D205-D209-audit.json)。

本轮未发协议、未访问业务PG、未创建夹具、未构建、未部署或操作服务。仅修改下述七个公共产品源；原角色、套装、物品实例、源神与既有失败原件保留。

## 当前来源、原值与模型

当前样本为Impact18.0.1.58，game SHA256=`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，packageindex SHA256=`f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。只读规范库为`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`；已核`source_tables`、`source_layouts`、`field_dictionary`及原始`client_key/client_id`，未以自增ID查业务定义。

`equipment-event`是共用事件执行入口的名称，不足以判定授予来自物品。当前C_WeaponExpert原client_id28、weapon mask8192、右路第三成长串为`50998$29;50999$59;51000$89`，既有upper-bound消费者在专精60选择51000。该角色073实际配装为套装371／372／315、武器17399、源神7；武器42851与三套装根37357／37358／42658均不授予51000。源神7为千玉，并非从技能名称推出来的“羽黑源神”。

| 当前定义 | 完整相关原值 | 解释边界 |
| --- | --- | --- |
| Enchant51000「羽黑替身术」 | 事件槽1，event kind3，概率20，持续100t，CD50t；`2069(1,30,52748,50,0,0)` | 一次30%次数盾及原break child；现行事件时序和同次触发击减伤须实际验证 |
| Enchant52748 | `1070(39965,1,6041,11,50,0)`；Start `7004(100,6,0,0,52749,10)`；End `7002(100,1,1,0,52916,0)` | 当前固定模板、FX／bone与5秒寿命；Start／End仍由原公共运行时执行 |
| Biology39965「替身杂物」 | type4、category2、Lv60、HP110602、AI1；birth原30／31为52794／59965 | 不是category6；不改成邻近模板或玩家等级 |
| AI1 | walk2、run4；完整48列与runtime；三阶段技能、阶段效果、对话、whiff引用均空 | 原速度非零；固定发射体不安装移动AI，不能把原值改写为零 |
| Enchant52794 | period原38=5；`7001(4,0,10,52742,10,0)`及`7001(6,0,0,52741,1,0)` | 敌方范围子及发射者自身清理子；0.5秒周期是既有本地映射 |
| Enchant52742 | kind1、1124六参数全空／数值零 | 当前名为「替身杂物嘲讽」；按下文显式本地候选映射 |
| Enchant52741 | `1823(52794,0,0,0,0,0)` | 只清当前发射者的birth祖先根 |
| Enchant59965→59980 | 原period50的mode1子59980／10t；后者period5、`3024(-100,-100,0,0,0,0)` | 原自灭图与5秒自然寿命出口保留；不制造额外伤害攻击者 |
| Enchant52916 | 条件3103(51000)，`1004(3,3,0,0,0,0)` | 原自根End恢复；不能凭说明宣布已经观察到3%恢复或提前死亡时的准确恢复时刻 |

39965的首个当前模型选择是M400010。BiologyList原DB265指向`m400.kfm`；BoundInfo原键`m400010`指向`m400.nif`，候选body半径0.964151。现有资源`biology/m400.kfm` SHA256=`214a1e572317590da3b4b44fc282c274113100ded3630402cbf8177543319295`，包含实际action1／2／201。没有为无攻击动作的杂物编造普通攻击动画。

zero代理的[当前目标core只读结果](../../work/tmp/decoy39965-current-target-profile-derived.json)使用既有h199 Core，`SceneBiologyPlayerCombatProfile.TryCreate`确实成功：Lv60、Def13613、Dodge908、body0.964151及完整TemplateAttributes。现fixed placement保留该目标core，BIO属性工厂复用它；无需再加攻击者或假目标属性。这是旧已编译工厂的只读资格证据，不是新源码编译或真实出生证明。

C_Enchant SHA256=`86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`；C_Biology=`75e1bcb532d425b0120c242ba8b58f352a1259629d69ecc21709f95b27a23b06`；C_Ai=`1abcdb0240161294c74823b67b230927cec4da09d4086670cb4b022cc1eb6597`；C_WeaponExpert=`9da40f7d0b24f1cd1a6bb689790d36cfad29f77b966c7d471c945b80658df4b3`。其余来源及全部原行见独立审计。

## 整类公共修复与候选策略

只读整类1070关联到type4的宏槽共有17个：category6七槽、category2六槽、category1四槽。原资格把category6与零速AI都作为唯一前置，误把有完整有限birth图的category2杂物挡在公共入口之前。此次按能力替换该门：正有限寿命、完整当前type4模板／已解析category／level／HP／模型／body，完整AI且无任何战斗或阶段行为引用，再验证封闭非攻击birth图。AI的显式非负原速可以保留；只有该固定发射体分支采用此读取，普通移动与原零速owned入口不变。placement继续不安装AI／普通攻击者。

birth图保留深度16／操作64／循环拒绝以及原全部未知行为拒绝；只增加下列可定位能力：

- mode6／13回到准确发射者；mode1沿原目标，mode4仍走现有真实范围选择。
- 敌方正半径范围中的taunt子必须有正时长且不超过该发射体寿命；不能对发射者自身装嘲讽。
- 1823只能在发射者自身清除当前DFS路径中的birth祖先根，不能借此获得任意目标或无关根的移除权。
- 周期HP只允许发射者自身、纯目标MaxHP、端点均为−100且无攻击项／施法恢复项的自灭终态。普通伤害、任意恢复、属性、事件、召唤、控制计数、技能授予／替换等不由此放行。

1124整类九槽中七槽六参数数值全零，两槽P1=1。当前零参同类名包括「替身杂物嘲讽」「水滩嘲讽2」「仇恨转移」；因此将全零且kind1／2显式接现有`CandidateEffectTauntCommand`，作为**本地注意力转移候选**。不是当前官服1124算法确认，也不是把其现行字段字典升级为confirmed。P1=1的「蓝方仇恨／红方仇恨」、额外参数和其它kind继续返回诊断；没有单52742／52748／51000成功白名单。

通用taunt复用现有真实parent instance、准确caster／BIO target和公共强制目标出口。它本身沿原parent真实寿命；新增的正有限期限制属于上述fixed-emitter birth路线，不能写成全局新加finite门。现有2124／3201资格不变。Boss的`ForcedTargets`与BIO普通攻击／技能、HP提交已有公共路径，本轮没有另写Boss→杂物循环或以近旁玩家替代目标。

字段字典仍保留原序号、原文与未知状态；本次没有新增字段语义确认或SQL列名迁移，因此不改规范库。命令字典通过原`RegisteredMappings`将1124登记为`ExistingCandidate`；Catalog及公共消费者同批变化。既有V15来源标签保留历史追溯，本轮未查新V15、未移植算法。

## 源码、检查和待验边界

七个产品源为`ClientAiMovementCatalog.cs`、`ClientCombatEffectCatalog.cs`、`ClientEffectCommandFactory.cs`、`ClientEffectTauntHandlers.cs`、`ClientEffectFixedEmitterHandlers.cs`、`ZoneSceneDefinition.cs`、`SceneMonsterSkillProfile.cs`。准确路径／完整SHA／字节数见[源码冻结清单](../../work/tmp/remaining-decoy-fixed-emitter-D205-D209-source-stable.json)，manifest SHA256=`713fb06a8f6b9e3f2d6214137f65e6e04516165a0f7ac02f38ed06c729cc2c0f`。本轮测试源文件清单为空；拳刃helper由root另行安装，不能并入这七个产品文件。

七文件`server:reuse:check`通过，`git diff --check`退出0。仅两处原CRLF规范化提示；未做新字段confirmed检查。未编译、未部署、未实测；原D205／206／209失败保持失败。

后续真实2976至少记录：当前右60实际被动51000、受击概率与CD；事件／次数盾的真实接纳及减伤HP；准确39965出生、level／HP／位置／寿命／owner／source instance；原52794敌方范围子与真实52742实例；Boss实际切换到该BIO并对其产生动作与HP损失；源死亡／退出／cache变化及5秒自然期限后的公共退场；52916恢复的准确触发时刻与正HP。单次正常出生不能代表这些都通过。

现有准确owner lease、存活／退休、原SourceCache身份检查和有限截止线保留；本轮未改其候选策略。尤其不能把说明的“同次触发击减伤30%”“杂物消失立即恢复3%”当作已验事实：现事件入口及父End时序需要按真实HP／动作再核。缺少概率触发、Boss切靶、BIO伤害、完整恢复或释放证据时逐项保留未证明，不靠伪造受击、清owner或改模板补足。
