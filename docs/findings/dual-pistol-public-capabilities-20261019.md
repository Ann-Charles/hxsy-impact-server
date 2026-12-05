# 双枪公共能力：当前资料、魅惑与魔弹候选

本页属于余下十一职业目标的实现记录，当前仍在推进。前段魅惑源码已有准备构建002记录，后续魔弹源码等待目标负责人统一构建、部署与真实持久账号验证；不能用静态覆盖或源码接通替代职业通过。

## 当前样本与全来源核对

只读数据库为`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`，dataset确认game SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`、index SHA-256 `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。本机SQLite MCP当前连接旧0431索引，故本批实际结论使用显式`mode=ro`打开指定规范库；没有将旧连接器的C_Spell/Enchant结果混入当前批次。

| 来源 | 当前SHA-256 | 布局/行数 |
| --- | --- | --- |
| C_Spell.ini | `23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6` | V.16/87列/18135行 |
| C_Enchant.ini | `86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa` | 63列/68084行 |
| C_WeaponSkill.ini | `c223fa182b073cda37f437454981a7bad335c973a216673cb0bbc87a658aa122` | V.6/45列/21行 |
| C_WeaponExpert.ini | `9da40f7d0b24f1cd1a6bb689790d36cfad29f77b966c7d471c945b80658df4b3` | 18列/66行 |
| T_TextIndex_cn.ini | `0b9d80d52566dfc34df58ccaf31f54960050b0ddfb8e6edebe720d95af5882bc` | 2列/50794行 |

查询先核source_tables、source_layouts及field_dictionary。职业原始键为C_WeaponSkill/5，原列2为16；C_Spell职业mask16的kind2/18共有29定义。当前技能selector、职业mask、macro/六参数已有字典语义；C_WeaponSkill原列2、18..24仍为unverified，本文的业务使用不将它们升级为confirmed。

原值导出`work/exports/18.0.1.58_21b311448cd9/dual-pistol-public-20261019/current-sources.json`（SHA-256 `733167b2ae0fdcaa608908f2006c7026a7e665a7b5aaf6d0b98e41e4f8996f8e`）是只读研究证据，不是另一份运行静态定义。

| 宏/能力 | 当前全部来源 | 原参数与说明 |
| --- | --- | --- |
| selector5 | 15条双枪kind2/18定义；包含基础攻击与两侧专精变体 | 四个Variable全空；描述一致提示弹匣魔弹的额外效果 |
| 6026 | 51906、71523 | 均`999,0,0,0,0,0`；前者说明对等级`#B1$100#`目标施加魅惑，后者为招降 |
| 2138 | 51005、51906、61287、61288、71523 | 51005为`0,100,0,0,0,0`；51906/71523为`0,999,0,0,0,0`；61287/61288为`2010,20/10,0,0,0,0`且为空说明测试定义 |

60221「邪魔领域」kind5/target5引用71523，不能因为和玩家诱惑弹共享宏就宣布NPC对玩家控制已经支持。没有新增V15查询、对照或算法。

## 已写入的公共源码

`PlayerSkillDualPistolHook`只接受主/副职业包含16、definition自身mask16、selector5及完整空Variable形状；不按技能ID放行，也不改学习、武器、冷却、目标或伤害入口。Hook注册与同selector多职业分派由公共职业Hook登记统一处理。

6026编译为带等级限制的ActorCondition，复用原效果图的资格与整组接纳。**本地候选**为目标等级不超过`min(原P1, 本次效果公式level)`，当前原文的`#B1$100#`支持等级关联，但999的官方哨兵定义和精确比较式未被证明。未知演员类别继续返回资格诊断。

2138的零action、正最大level及四尾零形状编译为typed `CandidateEffectCharmCommand`，由真实效果实例安装场景关系。P1=2010形状继续明确拒绝，没有忽略参数，也没有加入测试定义白名单。

目前实际支持方向为玩家→存活、敌对、具备真实AI的普通/精英biology；受控召唤、固定发射器、源神不被转换。当前Boss类别4/11免疫是明确的本地控制策略。玩家受体返回unknown，NPC来源没有本轮玩家控制入口，保留拒绝，不能冒充接受后空执行。

魅惑关系引用准确caster/bearer incarnation、runtime及effect instance；自然到期、驱散、替换、承载者死亡、施加者死亡/离场及同ID新代都会失效。只改变当前AI选敌；原仇恨表保留，不修改角色归属、PG、召唤控制器或掉落收益归属。切换时撤销已捕获的原玩家普攻/技能，避免旧目标切片继续伤害主人。临时关系按场景Tick及实际原根存续清理，不另造计时器或伪造Buff。

**选敌本地候选**：优先施加者当前真实指令的合格敌对biology，否则在该受体既有AI守卫范围内选最近合格biology；排除同施加者当前魅惑对象、受控召唤及源神。没有合格敌人时不回打施加者。现有`SharedSceneScriptedNpcCombat`与`SharedSceneScriptedNpcMelee`负责biology→biology的动作、公共HP/盾、效果、逐切片和记录，没有新增职业伤害计算。

## 魔弹原值与当前客户端事实

当前TextIndex/5823明确：弹匣按时间随机填入六种魔弹，四项基础射击可击发。当前15条selector5说明还覆盖部分隐藏/专精技能。当前规范库C_Enchant原列7保留实际效果名称；不能拿相同数字的T_Spell名称替代C_Enchant命名空间。该原列仍为unverified，没有因本文引用原文而提升字典语义。

目标负责人按当前远程MCP流程补核：Zone/784 S49261，dispatch`141175180`→consumer`1404235B0`→GunTacticWnd/event1084。reader`141135D20`调用`140492B50`读取u16数量和逐项u32，再由`141022C30`读取原DWORD；event`14097D270`将message+32的vector及message+56的float转交`14097D330`。**当前wire已确认是u16 count + count×u32 IDs + f32 timer**。原件为`work/exports/18.0.1.58_21b311448cd9/remaining-professions-20261019/gun-vector-reader-010.json`、`gun-tail-reader-010.json`、`gun-event-body-010.json`及`gun-message-apply.json`，样本身份同本页game SHA和base`140000000`。没有另开IDA或混用端点。

`14097D330`按vector实际ID查询GameData+864并送MagicBulletItem；处理剩余槽的循环为i<4，第一个空槽显示装填占位51276。动画计算读取当前Parameter423×0.1，规范Catalog当前423=12，故本批周期候选为1.2秒，源码没有写死12。**4槽与上述读取是客户端事实；服务端采用4槽上限是本地策略，不能冒充官服容量公式。** timer表达式为`now-(Parameter423*0.1-a3)-0.2`；本批发送当前装填已过去秒数，`a3`的业务阶段和动画偏移仍为本地phase候选，未升级confirmed。

`ClientDualPistolCatalog`从规范资源全体按完整形状选择六弹：Kind1/无period/无event，具有双枪技能2302及同一个7011消费子图，六个图标各不相同；再要求唯一同图标Kind2、无period/event、仅1081/1082的命中wrapper。没有按六个样本ID或译名建立成功白名单；缺失/重名/形状变化直接给定位诊断。

| 当前图标 | caster carrier | target wrapper | C_Enchant原名称 |
| --- | --- | --- | --- |
| E10373 | 51256 | 51250 | 強擊魔彈 |
| E10374 | 51257 | 51251 | 爆裂魔彈 |
| E10375 | 51258 | 51252 | 活性魔彈 |
| E10376 | 51259 | 51253 | 恢復魔彈 |
| E10377 | 51260 | 51254 | 癱瘓魔彈 |
| E10378 | 51261 | 51255 | 蝕魂魔彈 |

## 已接源码与显式候选算法

主职业16在Map入场时从Catalog配置准确incarnation的同一Runtime Owner。时钟复用公共effect clock的proposal/CAS/commit路径，每周期等权选当前六个定义之一，最多填4个，FIFO消费；满匣不累计补偿爆发，满匣消费后开始下一装填周期。队列、nextFill和revision随Owner.Fork与SameOwner一起参与整图防重。装填仅改资源，不执行carrier的7011。

当前selector5主职业合法cast在同一公共admission图中消费队首一个；空匣允许普通技能，副职业保留普通射击并不自行生成主职业弹匣。原carrier的公共属性/2302视觉及其新增永久子项只在准确cast scope存续，结束/取消/故障按实例GUID移除，既有同ID实例相交时拒绝该提案，避免清理他人来源。清理失败进入公共cast-effect重试队列并阻止新的资源动作；离场仍按准确owner/runtime清理，不写PG。carrier的7011抽出后单独执行，故其有时限消费子图不随cast scope一起消失。

命中时在该cast首个effect key追加同图标target wrapper，复用普通效果/HP/恢复/DoT/条件/免疫门；多切片不重复击发，同切片实际多目标分别按当前wrapper子图处理。死亡后受体不通过wrapper入门。首key、FIFO、等权、主职业资源及cast scope阶段都是明确本地候选；需要下列真实事件证明实际行为，代码存在不代表六弹已经通过。

六carrier共享7011→120867（60t）。120867当前原图为2111=4、MaximumStack5；其子图120868检查5层，再按左右专精条件选择120871/120872，2215命中触发120873/120875，1083消费和1999→C_Spell51911/51912继续走现有公共隐藏技能/HP路径，120878负责清理，未新增五击伤害公式。原值与文本存在冲突：C_Enchant50400原59描述“5%/4层”，而本次消费子图为“4%/5层”；T_Spell同ID文本也不能取代原图。当前实现选择消费子图原值作为候选，不宣称这是官服算法，层数/伤害/5秒窗口分别待测。

Road50400的唯一全空2215向量按**整类永久正向无周期/事件、全为零2215**投影为source-owned presence marker，供子图3103检查真实已选择Road来源；没有凭空生成属性或命中效果。普通不满足完整形状的空向量继续诊断。Road50401的1999触发技能含original66..68纯属性caster根，新增明确typed opt-in：仅完整Kind1、无周期/事件且全部宏为已编译属性的有限时根，在触发技能取得属性快照及伤害前应用一次。其它普通linked/biology路线的原拒绝保持，复杂子图不借此获得caster定向。

本批还修正2302整类资源参数：全库27个来源slot中，P2/P4/P5为s资源，P3为E动态资源；8个E-slot/7个根引用E309421/E36321/E316522/E317022，均按当前dynEffect.ini及effect.ini验证。双枪左路50797..50799的E309421不再误判为非法数值。混合passive源复用公共SourceLifecycle，Road只移交该实际owned slots，保留其它属性/授予，不将部分投影当整根完成。原件`dual-pistol-public-20261019/macro2302-current-sources.json`保留全部来源。

S49261通过现有ZoneSceneRuntime self-only资源发布发送，按已提交revision防止对同一队列重发；字段包括完整队列及观察时的装填阶段候选，未复用S8034的其它职业格式。当前没有原生客户端图形验收结论。

## 精确待集中测试事件

1. 双枪主/副职业selector5完整空形状，非双枪/额外Variable/非法selector保持拒绝；真实正学习、左右替换、变体引用和同代准确Formula一致。
2. 当前法式level与目标等级低于、等于、高于临界值；原P1 cap和2138第二上限分别生效，Boss/召唤/玩家未知方向不变成空成功。
3. 魅惑前真实怪物对玩家已捕获动作；魅惑安装后原切片停止，怪物转向另一biology产生真实S8941/S45144与逐点目标HP结果；无其它敌人时不伤害施加者。
4. 原根存续、刷新/替换、驱散、自然到期、承载者/施加者死亡、施加者离场和同ID新代；结束后原仇恨恢复，原目标失效时不继承旧incarnation。
5. 2138/P1=2010及NPC→玩家根保留可定位拒绝；不将编译成功或控制图标作为该方向通过。
6. 六弹每种实际填充→S49261完整向量/浮点timer→原生槽位→一次合法消费→准确后代效果；检查每弹的真实属性、目标HP/恢复/periodic切片及2302启用/撤销。
7. 满匣暂停、空匣普通cast、拒绝/冷却不消费、多切片仅首effect key、多目标各受体；准确scope在正常结束、取消、故障、死亡/切图、清理背压及同ID后来授予时不串源。
8. Road50400有/无来源的3103差异；实际每弹120867层数/6秒到期、5层后首次命中、两路风/暗隐藏技能51911/12真实五击HP、层消费与独立5秒窗口。保留原文5%/4层和原图4%/5层差异，不用图标替代伤害证明。
9. Road50401每个随机触发技能51913..51916的original66..68 caster属性在命中前生效、有限时到期；非纯属性/多根/不完整来源仍拒绝。Road50402事件16由目标负责人公共事件批次处理，本页不替其宣布通过。

本模块未自行构建或执行测试，目标负责人统一构建。首次构建发现`playerSummonTargets`实际以`ScenePlayerLease`为键，新代码误传`CombatEffectEntity`导致CS0411；已改为准确actorId/incarnation构造同代lease键，保留首次失败日志`work/tmp/remaining-professions-preparation-build-001.log`。随后准备工具构建002通过，22.04秒/0警告/0错误，日志`work/tmp/remaining-professions-preparation-build-002.log`；此项只证明魅惑阶段源码快照可编译。随后2302的6个修改文件及魔弹阶段22个关联修改文件`server:reuse:check`通过，选定文件diff空白检查通过；新增magic及Road源码等待本目标统一增量构建和真实账号批次。没有字段确认或数据库写入，未将数据库语义检查列为本批成果。后续真实账号协议、部署与图形表现需由目标批次分别补记。账号、角色、库存、道路和专精进度未因本源码批次修改或删除。

收口只读审查另外发现新增scope代码误把公共Added事件的After当作新实例；该公共模型实际将Added实例放Before，After仅供Refreshed使用。已修为只接纳Kind.Added并捕获Before.InstanceId；Refreshed/Removed或跨owner变化整图拒绝，既有同ID来源不会被收编。修复文件`CandidateDualPistolMagazine.cs`单文件reuse/diff通过；不是运行失败重写为成功，实际有弹cast仍待目标批次。其它新scope清理/receipt未发现同类After假设。

真实身份准备后的`work/logs/20261019/remaining-profession-source-recheck-002/summary.json`保留Road50401失败：`equipment-event-child/51945:slot1:triggered-spell-additional-self-attribute-root-unqualified`。最小只读定位为51945→C_Spell51914→original66根120880；该根是Kind1/flags0/无period，两条2142分别对风1、暗6提高3%。公共DecodeAttribute将2142放入typed elemental Start，并不放入BasicAttributes，因此新增“仅BasicAttributes”的门错误拒绝了完整属性根。120879为两条2202，而51915/51916的120881/2属于原63敌方根，不能全部称为original66自体根。

本批后续修复新增`CandidateEffectAttributeCapabilities.IsPureSelfModifier`，统一按BasicAttributes与typed Element Start的完整来源slot覆盖识别纯自体属性；无period/event/条件/Once/End/控制/位移/授予/其它效果命令才接纳。普通additional adapter与1999 factory复用同一门，不为120880或某个技能设例外。3文件reuse及diff通过，33文件清单更新在`work/tmp/remaining-dual-pistol-files.json`；该源码晚于production008节点，仍待目标负责人下一增量和source复核，不能回填原002为成功。真实风/暗属性、叠加、先后阶段及自然到期仍待实际账号验证。
