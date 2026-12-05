# 双手杖、法书、魔枪与圣剑：当前准入及真实角色矩阵

2026-10-18。新目标的源码和当前规范资料审查；本记录没有运行测试、构建、服务生命周期或业务PG操作。没有新增夹具，也没有新增V15研究。资料中保留的旧候选来源不升级为当前官服算法。

## 当前来源和计数口径

只读库为 `work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`。核对 dataset 的 game SHA `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` 和 index SHA `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`，以及 source_tables/source_layouts/field_dictionary/source_payloads。当前 C_Spell 为 V.16/87列，SHA `23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`；C_Enchant SHA `86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`。

按原 client_id、kind2/18 和精确职业mask筛选得到下列资料行。包括隐藏子技能、互斥替换和内部标记，不是已授予或已验收的主动技能数量。取证脚本及有界原值在 `work/tmp/new-four-profession-canonical-readonly.{py,json}`。

| 职业 | mask | 当前资料行 / selector分布 | 源码边界 |
| --- | ---: | --- | --- |
| 双手杖 | 8 | 27；4=17、0=10 | selector4未注册。51601/02/03/05/06/07/09/10等会在资源准入拒绝；selector0不因此自动证明完整效果图可执行。 |
| 法书 | 64 | 22；2=9、3=11、0=2 | 基础幽能增量、50阈值、五项候选生成、三项队列、准确队尾授权及OnCast消费已有链。52018–52022极意生成规则仍明确拒绝；条件/child附加根也不能只执行主根。 |
| 魔枪 | 16384 | 37；10=19、27=8、28=6、0=4 | 初查时10/27未注册；当前工作区已新增Lance链，接10获得/27释放、28控制器准确选择与临时等级授权。原66子图和来源撤销仍须按下文边界核对，未有本轮原生验收。 |
| 圣剑 | 4096 | 41；8=18、0=23 | 已有selector8资格、Map圣能owner、普通/满能准备/短按回退/长按消费和公共命中链；旧集中测试或旧单宿主部署不代替本次真实持久组队验收。 |

## 已定位的具体入口

`MapRuntime.TargetSkills.cs` 将当前变量交 `MapRuntime.Gameplay.cs:TryQualifySkillResource`。后者只对selector0的完整半蓄力/满蓄力向量有专门资格，其余交 `PlayerSkillProfessionHooks.TryPrepare`。初查时默认registry没有4、10、27、28；未匹配返回 `current-skill-resource-selector-unavailable`。随后工作区已有 `PlayerSkillLanceHook(10/27)`，不能继续把最初结论当作最终源码状态。4仍缺完整owner链；28是按当前状态选择实际27技能的控制器，不应以空hook把控制按钮伪装成有伤害的主动。上述均为静态审查，不冒称失败或成功原生请求。

双手杖selector4生产者的原80..83为 `(元素码,100,当前wrapper,1)`；当前四个wrapper120629–120632用7011指向51227–51230，后者有原39冲突组11227–11230及命中后元素承伤投影。51609则只有key0=0，根51609以四个1083引用这些组。它不是四种可忽略参数：必须把获得、转换、层数/来源及结束处理作为完整owner链，不能新增空hook放行。C_Enchant原39的组11227不等于同编号的C_Enchant定义11227。

魔枪selector10的19行当前都给出两个独立marker和时长，形状为52917/600/52918/0或相反。52917/52918是kind1、无宏、上限3的当前marker。`ClientCombatEffectCatalog.ReadTriggeredEffectOnlySpell` 与 `CandidateCombatEffectRuntime.ApplyPairedCharge` 已有受限完整算法：两者共容量；满层时替换一层相反marker并保留其剩余期限；同类已满不增层。其旧候选来源标签保留。原生接线应复用这个算法和效果proposal/公共Buff发布，不另建计数表。

selector27当前向量包含两种marker的精确需求，selector28包含marker族、总需求和候选技能向量。当前客户端字段证据表明存在按状态选择实际技能的消费者；不能把一个按钮ID当作固定伤害技能，也不能只允许条件而漏掉资源消费。当前新增 `ClientLanceChargeCatalog` 按这些原值验证选择族，`TryAssessLanceLearning` 由唯一已登记28控制器授予准确27技能的临时等级，`CandidateLanceCast` 在公共proposal里获得/消费marker。其新真实验证仍待执行。52957/58/60等还带11139/11143/11151附加根，包含条件、2111和7011；单属性self资格不能据此宣称覆盖这些图。

法书的 `ClientBookVoidCatalog`、`PlayerSkillBookVoidHook`、`CandidateBookVoid` 和公共S37227已接。客户端原生解放应发送S37227准确队尾技能，服务端临时授权来自实际已登记解放控制的等级；不能总发52009或自行指定抽签结果。50阈值有当前说明；溢出归零、三项满队淘汰最早和五槽等索引抽样仍保留候选边界。当前极意未定生成组不得并入基础池。

圣剑在Map入场注册当前parameter534推导的半秒增量，`SharedScenePlayerHolySword` 按真实租约维护0..1000，死亡/离场与新租约隔离。短按C44639、显式普通DirectReleaseFlag、准备完成后的消费以及成功不误发取消已有公共分支；新原生矩阵必须分别记录普通和爆发实际技能，而非仅看到施法动作就合并通过。

## 建议的真实持久角色矩阵

四职业各用不同真实账号和角色，保留身份、物品、装备、进度和owner历史；等级85、主武器mask准确。先基础档，左右专精60分开记录实际登记和替换，不同时授予互斥键。主副武资格另设阶段，不能用主武正例推定副武资源门。

| 角色档 | 首轮来源链 | 必须独立保留的正/负边界 |
| --- | --- | --- |
| 双手杖 | 51601火、51602冰、51605风、51607雷；51609转换；51604/51608队伍来源；合法专精替换 | 每种真实获得来源、层/期限、目标命中投影、转换前后资源、已空时拒绝/抑制的明确政策；旧来源自然结束和重入，不以GM灌资源替代。 |
| 法书 | 52001–52008积累/队伍来源，真实S37227队尾解放，合法52015–52017替换 | 跨50、满三项、逐次消费和旧revision；空队列/错误尾项拒绝；实际吸魂HP；极意未定组保留明确诊断，不冒充随机正例。 |
| 魔枪 | 成对刻印生产者52951/52954等，再按实际3层组合走27/28解放 | 1/2/3层、同类满层、相反层替换及期限、错误组合拒绝、成功恰好消费一次；原66子图另验，隐藏marker不当作普通已学主动技能。 |
| 圣剑 | 52601–52610普通和实际登记的专精替换；同一技能短按/长按两路径 | 非满/满能、准备前松开、完成后松开及重复松开；普通与爆发准确动作/来源/HP，爆发一次消费、普通保留；位移/地面场和断线新owner不继承资源。 |

各档再共用真实boss原actor的并发、越界/无效目标、死亡、复活、队伍/队外筛选、主/副武变化和普通退选/重入；不重新创建或删除角色，不清owner、不造Committed/Confirmed。每次原生输入次数包含真Miss尝试，父伤/子伤和共享HP分别记录。上述是待执行矩阵，不是已通过列表。

## 本轮实施窗口

当前工作区已有 `PlayerSkillLanceHook`、`ClientLanceChargeCatalog`、`CandidateLanceCast` 及Map/Scene接线，且负责人生成的 `work/tmp/ten-profession-canonical-source-build-003.log` 为0警告/0错误。本审查者未运行该构建。为避免平行入口，本审查者未启用的独立proposal已移至 `work/tmp/CandidateMagicGunResources.draft.cs` 保留，其他Adapter/Scene草案也仅在work/tmp，不进入正式source注册。

只读审查记录的剩余来源边界：`ApplyPairedCharge` 的普通 `ApplyRoot` 没有携带原施法SpellSource/SkillOrigin，因此native marker目前没有这一来源绑定；52917/52918的原flags为2101248，没有现有 `RemoveOnWeaponClassChange` 使用的bit23。现有职业切换移除门仅覆盖bit23/独占队伍Buff，因此这些marker失去16384时的撤销尚不能因新hook存在就宣称完成。`CandidateLanceCast.Expected` 目前只有两类计数，不含实例/期限；同计数替换是否允许由旧请求消费，仍需明确其事务语义。本记录不把这些静态边界作为既有现场故障根因。

双手杖4仍保持明确准入诊断。不得因为魔枪已有成对层的完整局部算法，就以空hook放行元素魔纹，或宣称全部魔枪高级根已经可执行。
