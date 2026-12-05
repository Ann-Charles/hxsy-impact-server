# 木桩释放验收：太刀普通技能、耗材、保持停止与专项入口

## 范围与固定截点

接续[战弓批次](skill-release-bow-held-and-costs-20261020.md)，本批继续“先完成21职业全部技能”的逐项木桩验收，未运行Boss。复用保留的太刀角色2975、classMask1024、原选择键`remk`及原进度，左右分支分别核实际来源与正登记；木桩为47941。账号、角色、库存及业务数据继续保留，不创建或删除业务夹具，不强授技能、资源或冷却，不清owner，不伪造Committed/Confirmed。

当前Impact资料身份仍为`18.0.1.58`，game SHA256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，packageindex SHA256 `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。本批C_Spell来源SHA256为`23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`；原值、业务候选、工具资格和实际原生观察分开记录，没有新增V15依据。

**051～065最终新增26个通过上下文，累计134项。**其中051～057固定截点先新增18项至126；058/059另以新原件通过左右保持停止两项，060～065逐项通过六个专项入口。下文分别保留两个阶段，不倒填056/057的原诊断缺口或重复计准备输入。当前太刀已纳入26项全部通过，但仍有两个追击专项、27个来源待核上下文以及未投影的合法关联子技能待继续核清；这不是全部太刀或21职业完成。[唯一账本](../../modules/combat-skill-release-acceptance.json)与[派生可读表](../../modules/combat-skill-release-acceptance.md)保存逐项证据。

## 原件与18项已登记结果

原件目录为`work/logs/20261020/skill-release-tachi-<分支与用途>-<编号>/`，保存当前来源及正登记、准确输入、完整帧/连续观察、真实释放及wrapper截取的Map stdout/stderr原始追加段。独审文件位于`work/tmp/skill-release-tachi-<Run>-<Skill>-review-20261020.json`；051的52421使用另列的`held-centered-review.json`，054/055入账各使用一次成本合并review，不将普通review与成本review重复计数。

下表只复述已登记独审的有限结论。本体结果来自准确本人source、技能和正结果，未将HP总变化或关联子技能计作本体伤害公式。

| Run | 分支 | 技能 | 本体正结果/合计 | 释放及效果边界 |
| --- | --- | --- | ---: | --- |
| left-normal-051 | 左 | 52401 舞翔闪 | 3 / 128276 | 普通释放及完整动作窗 |
| 同上 | 左 | 52403 斩击魂 | — | 实际动作/合法状态；完整增益语义另验 |
| 同上 | 左 | 52406 煌龙闪 | 1 / 124680 | 普通释放及完整动作窗 |
| 同上 | 左 | 52407 一瞬千斩 | 6 / 176163 | 普通释放；完整效果另验 |
| 同上 | 左 | 52421 疾龙闪 | 4 / 171044 | 当前caster-centered输入及满蓄门成立，完整动作窗 |
| 同上 | 左 | 52844 居合斩 | 1 / 243291 | 本分支当前替换键，真实蓄力及松键 |
| 同上 | 左 | 52879 飞燕返 | 3 / 168700 | 本行仅父技能本体与释放；关联子技不自动通过 |
| left-movement-052 | 左 | 52404 暗牙突 | 1 / 125659 | 新批实际S44113移动动作及完整End，051原窗不足保留 |
| right-normal-053 | 右 | 52401 舞翔闪 | 3 / 127907 | 普通释放及完整动作窗 |
| 同上 | 右 | 52402 飞燕返 | 3 / 124460 | 本行仅父技能本体与释放 |
| 同上 | 右 | 52403 斩击魂 | — | 实际动作/合法状态；完整增益语义另验 |
| 同上 | 右 | 52405 居合斩 | 1 / 284938 | 真实蓄力及松键，完整动作窗 |
| 同上 | 右 | 52411 烈龙闪 | 1 / 200755 | 当前本分支键及完整动作窗 |
| 同上 | 右 | 52416 煌龙闪 | 1 / 162230 | 当前本分支键及完整动作窗 |
| 同上 | 右 | 52417 一瞬千斩 | 6 / 183278 | 当前本分支键；完整效果另验 |
| 同上 | 右 | 52424 暗牙突 | 1 / 146860 | 当前本分支键及完整动作窗 |
| left-cost-054 | 左 | 52408 刀语 | — | 实际动作/合法状态及13727准确扣1；不声称恢复量 |
| right-cost-055 | 右 | 52408 刀语 | — | 本分支独立释放及13727准确再扣1；完整效果另验 |

七场wrapper均实际exit0，准确释放均`Confirmed=true`、`Retained=true`、`OwnerPresent=false`、`LeaseUntilUtcMs=0`。释放终态不代替技能验收，尤其不能将056/057因退出0或已有伤害而标绿。

| Run | 正常释放OwnerEpoch / AssetVersion | 该批技能边界 |
| --- | --- | --- |
| 051 | 22 / 306 | 七项通过，52404原完整窗不足 |
| 052 | 23 / 312 | 新批52404通过 |
| 053 | 24 / 317 | 右八项通过 |
| 054 | 25 / 323 | 左52408释放与实际成本合并一次登记 |
| 055 | 26 / 328 | 右52408释放与实际成本合并一次登记 |
| 056 | 27 / 336 | 52409保持停止原件保留，未通过 |
| 057 | 28 / 345 | 52409保持停止原件保留，未通过 |

## 051原问题与052新批复验

051的52404实际发出本人的S44113，mode106、action2104、visual43121；原工具完整动作观察只识别S16863/S42606，最终`WindowComplete=false`、`TimedOut=true`。这不是“没有技能动作”的证据，但仍不能拿已有动作或伤害代替完整End，也不能延长旧原件或修改原结果补绿。原记录见`work/tmp/skill-release-tachi-051-original-review-boundaries-20261020.json`及051的准确`ordered-input-2975-001-52404.json`。

公共工具按当前完整定义资格化普通并发移动：本次根的1809参数为21、2、70、0、0、0，实际S44113的本人、mode106、速度70、start action2104、visual43121与之匹配；原生S44113没有cast字段，移动epoch不能当cast。052另由准确Map `owner/skill/cast=2`绑定、实际移动发送记录和原生零冷却核对关联，以实际S44113收到时间起算当前Motion完整End1167ms并加1500ms余量，未以命中或Map日志时间代替原生动作起点。

052新批独审为`work/tmp/skill-release-tachi-left-movement-052-52404-review-20261020.json`，SHA256 `5e64b950830d0d525ea0a60a2fce2dc6fbcf6401115534c77c98a402b2a2f62a`。它证明本次释放、准确动作和完整观察，不扩大为位移距离、碰撞几何、图形动画或官服公式全部验收；051原失败完整保留。

051的52421另遇旧独审入口推断错误：原断言仅按`Plan.SelfTarget`选择C41097或C59811；当前定义TargetMode0是caster-centered，原件实际C41097且`SelfTarget=false`。新独审按当前请求几何、准确S40994/context、实收准备1tenths、正登记rank88、真实keyup及完整动作窗核定，保存为`work/tmp/skill-release-tachi-left-normal-051-52421-held-centered-review.json`，SHA256 `1320375b165f52b16f7814084d60eda6f72f0626c2b6d640abb04eb145a9e7e1`。没有改变输入或取消满蓄门；原始1.5文本与整数前缀的现行业务映射仍分开，不能称官服准确准备公式。

原件观察顺序为满蓄门之后、keyup之前出现释放动作。该review保留`ServerTimingCause=not-recorded-by-this-audit`，没有当场准确Map held cause日志，不能把冻结调度源码的解释伪作原生因果记录。

051还保留首次工作簿保存被WPS占用的`EBUSY`失败：当时账本已新增一项至109，工作簿仍是最后已核108；未结束WPS进程或声称保存成功。该历史差异由原边界JSON保存，后续实际逐项保存及最终工作簿状态待本批最终收口，不改写原失败。

## 054/055真实耗材：同一实例98→97→96

两场当前C_Spell原36/index35均明确13727，实际请求均为本人C41097/52408。保留真实before库存、原生库存消息、正常Confirmed后同epoch/version的真实after库存；公共planner及`expectedHex`只用于对照，不能替代实际原件，也不依据receipt的Accepted推断已扣。

| Run | 实际内部地址与实例 | 实例数量 | 同材料可扣总数 | after准确释放身份 |
| --- | --- | --- | --- | --- |
| 054左 | container0、kind0、group0、slot0；实例1208934 | 98→97 | 198→197 | epoch25 / asset323、无owner、lease0 |
| 055右 | 同一实例与地址1208934 | 97→96 | 197→196 | epoch26 / asset328、无owner、lease0 |

同材料另一实例1208935为100件，未因本次两次扣物改变。原生准确数量更新与持久实例/地址、材料及数量独立匹配；释放review和成本证据按哈希合并，只各登记一项。054与055的成本合并review分别为`work/tmp/skill-release-tachi-left-cost-054-52408-cost-review-20261020.json`（SHA256 `3ce109e5e43ae1e5bf5f6cfa4840b87992cf9c517aae7399b875ccd438f58d3d`）及`work/tmp/skill-release-tachi-right-cost-055-52408-cost-review-20261020.json`（SHA256 `903155ccb64d670d4d1270607c89960685bb9efdf87894562ca3072356183121`）。

两场只证明已保存的非耐久、数量一成本场景，不扩大为耗尽移除、不同容器占料、拒绝不扣、退款或全部材料类别。没有补发材料、退款、清owner或重写原件；刀语的实际释放/状态不构成恢复量或全部增益语义证明。

## 056/057实际停止与未通过边界

056左与057右均有真实`A8CE` StopKeeping输入、准确52409正登记88、同cast四个动作周期0～3及原生reason0终态；原receipt的取消计数1和原始reason0均保留，没有抹成零。两场工具均记录完整观察及零丢帧，Map也确有`reason=release`完成，不能误写成服务端没有停止或缺少原生终态帧。

| 原件 | cast / 最后cycle | 真实StopKeeping QPC | Map最后周期End | Map实际完成elapsed |
| --- | --- | ---: | ---: | ---: |
| 056左 | 26 / 3 | 194379870739 | 695.8381857 | 695.8419256 |
| 057右 | 38 / 3 | 195993507523 | 857.1963476 | 857.1988832 |

末周期当前Motion `lastHit=0.4204550`、`motionEnd=0.5667110`；上述Map完成均在完整End之后。本原件的缺口是**实际终态发送位置未记录准确terminal emit诊断**，无法把客户端reason0到包与准确服务端发送时点/cast/cycle/释放原因完整独立绑定。因此两场52409不登记通过，父准备技能的有效既有证据也不借此重复加计数；已有伤害、summary完成及准确角色释放均不能填补该门。

后继公共fix013只补保持Completed与Cancelled两种终态实际发送处的诊断，不改变保持调度、Stop reason或取消语义；tool fix014同步该产品依赖。056/057原件不补造发送日志；后续058左、059右以独立真实批次取得新证据，见下文，原结论保持。

## C18447发布中间态竞争与最小纯内存验证

太刀显式普通技能的实际请求带准确目标或caster-centered上下文，本轮既有普通释放不依赖C18447追击门。只读核其当前根、Once/Movement/Periodic/End闭包，没有Float、ActiveFloat、FloatDown或TraceFloat命令；因此已通过普通项不因后继公共追击实现自动失效，也不被反向用作追击真实验收。

公共选择存在实际竞争：observer持view updateGate完成原生birth后，先发布view FrozenSet，再取world gate同步同一身份集合；原C18447无锁读取能拿到新view身份，却在旧world interest上被拒绝。世界侧保留当前集合、防止旧输入覆盖较新remove的规则是必要门，不能用覆盖集合或交换两行掩盖竞争。

修复在`ZoneSceneRuntime`新增持updateGate的async身份捕获，Map和旧组合宿主C18447先await该完整发布，再传不可变身份集合进入原世界资格校验。原同步无锁accessor留给世界内的重验证回调，不发生持world gate等待view的逆序。capture后如有移除、同号换代或owner失效，当前世界资格门仍拒绝旧身份。

必要纯内存用例使用实际`ZoneSceneRuntime.RefreshAsync`及可控原生连接，覆盖出生发送阻塞、view已新/world未同步的准确间隙、移除发送阻塞、等待取消不误释放发布者，以及真实移除/重进后旧capture不能恢复同号新incarnation。它们不只测Semaphore，不接PG/账号/服务。仅出生测试用独立worker持真实world gate制造两步间隙；移除流程本就先调用同样取world gate的退休来源查询，测试保留该真实路径。

两个测试源先经纯语法解析和轻量检查，后由根构建工具并**只运行改变的selection组**：`work/tmp/selected-interest-fix011-mechanisms-001-20261020.json`记录实际exit0，日志`work/tmp/selected-interest-fix011-mechanisms-001-20261020.log`的SHA256为`c1a269f35a193a15c2acecfd471ef1afb1abea3c674237bd00954ea1ffd3010b`，结束为`Public selection identity PASS`。该运行明确`RealNativeAcceptance=false`，没有PG、服务或新原生，也未因发布重复跑已通过的trajectory/trace组。它不证明真实62009合法浮空前置、坐标框架、图形物理或全部追击表现。

## 产品与工具的实际版本

| 范围 | 实际产品Core SHA256 | 原生工具DLL SHA256 | 边界 |
| --- | --- | --- | --- |
| 051 / fix010 | `b942cb669f129d591e8b462cd576f28ee7db39701a02836753861925397ca638` | `8f15ea67b1c41251b809d552822414d19fb2b67d3ab141291020a4f8d8a4dc6c` | 已发布完整196工件，051据此运行；不能改写为未发布 |
| 052～057 / fix011产品、fix012工具 | `9997195bff217faf7532fc94aa01b7cd1fc4cdcda79bd80bd1aa372a80c21f4b` | `45343a70c559c5893dcf8b4727f00259caf3dbfc03433df36218fe9fbe0da6b6` | 公共选择修复、S44113完整观察及新增selection窄例；原wrapper逐场绑定 |
| 056/057之后 / fix013产品、fix014工具 | `63d1d76047086bfdda9f53a2398380c1f38ed5e544103419bdb7adfc1294de22` | `45343a70c559c5893dcf8b4727f00259caf3dbfc03433df36218fe9fbe0da6b6` | 产品已完成发布、五Ready；工具DLL相同而同步了新产品依赖，后续新原生另审 |

fix011与fix013分别保存一次必要产品增量构建、1201冻结来源及196完整工件；fix012/014各保存一次工具增量构建及520来源。编译阶段证明中的`Deployed=false`只表示当时构建尚未发布，后续实际发布由对应`published-20261020-{fleet,all-artifact-hashes,verify}`原件独立确认，不能把编译证据状态套作最终运行状态。相关证明为`work/tmp/skill-release-selected-interest-fix011-product-build-proof-20261020.json`、`skill-release-tachi-motion-fix012-harness-build-proof-20261020.json`、`skill-release-keeping-terminal-fix013-product-build-proof-20261020.json`及`skill-release-keeping-terminal-fix014-harness-build-proof-20261020.json`。

## 058/059新保持停止验收

fix013实际发布完成后，新058左由52421合法满蓄取得资源和形态；059右按52401、52411、52402、52401、52403取得足够自然资源，再实际输入52409。重复52401只用于合法前置，不新增或重复计算通过项。没有强授Grudge、改冷却或将资源直接写入角色。

| Run | cast / 周期 | 真实动作 / 本体正结果 | completion晚于末End | emit至原生终态 | 终态后观察 | Confirmed epoch / version |
| --- | --- | --- | --- | --- | --- | --- |
| left-keeping-058 | 4 / 0～3 | 4 / 16次，合计522980 | 3.7158ms | 2.256ms | 1731.15ms | 29 / 354 |
| right-keeping-059 | 16 / 0～3 | 4 / 16次，合计393292 | 2.8770ms | 1.878ms | 1816.2961ms | 30 / 363 |

两批均为唯一真实C52904停止，准确Map release/completion/terminal-emitting各一次，原生S63186均为本人2975/52409/reason0。该终态帧没有cast字段，cast由同窗S16863及准确Map链绑定；不把任意reason0判成功。当前Kind2、bit41、required form mask4与该有界停止语义一致，原`Cancellations=1`保留。末周期Motion End之前没有提前发终态，释放后没有新周期，零丢帧及准确正常释放成立。

两份独审为`work/tmp/skill-release-tachi-left-keeping-058-52409-review-20261020.json`，SHA256 `cc251ab0f8fc70eb9a231888a9e572a2522c427976a1b42e5498e97062720f01`，及`work/tmp/skill-release-tachi-right-keeping-059-52409-review-20261020.json`，SHA256 `8a8d1ea2caa461765fbac597c5b281af44da57b14f01370b86873d31a1dbe057`。仅验本次正常输入、周期和主动停止后的完整释放，耗尽、最长持续、死亡/断线、完整效果公式与图形表现另验。056/057不因新批通过追认为旧批通过。

## 060～065六个专项入口

每项使用独立真实原生批次和`review_dedicated_skill_release.py`，不以普通Spell回执数量套判；每项独审后追加一条账本、刷新原工作簿并核保存文件，再推进下一项。

| Run | 分支 / 技能 | 实际释放边界 | Confirmed epoch / version |
| --- | --- | --- | --- |
| left-ground-jump-060 | 左62005 | 实际起跳、动作/结果、当前飞行结束窗 | 31 / 368 |
| left-air-jump-061 | 左62006 | 原生地面起跳前置、实际空中高度与二段跳、完整飞行窗 | 32 / 370 |
| left-eidolon-062 | 左62029 | 本人已拥有源神登记、出场/状态回执、实际冷却后准确收回 | 33 / 373 |
| right-ground-jump-063 | 右62005 | 右分支独立起跳及完整飞行窗 | 34 / 376 |
| right-air-jump-064 | 右62006 | 右分支独立空中二段跳及完整飞行窗 | 35 / 378 |
| right-eidolon-065 | 右62029 | 右分支本人源神召出及准确收回 | 36 / 381 |

六批wrapper均实际exit0，零丢帧、无非预期失败，准确角色释放均Confirmed/Retained、owner=false、lease=0；当前两个源神召收批次没有由此验收源神成长、技能战斗或图形表现。跳跃的计算飞行结束窗不冒称收到原生落地ACK，也不证明图形物理全部完成。各自原件目录、`dedicated-input-2975-<skill>.json`及独审`work/tmp/skill-release-<run>-dedicated-review.json`均由账本绑定准确哈希。

## 表格保存及本批停止位点

用户关闭被占用工作簿后，继续编辑同一本`work/outputs/01a14ae8-936b-7f71-8176-3718af8d53ed/职业技能释放验收.xlsx`，没有结束WPS或另建业务验收表。逐项保存26次，当前21职业、1208技能上下文与509来源行仍在，已纳入473项中134通过/339待验，专项138/来源待核532继续另列；账本历史144条。太刀当前54来源技能行、26纳入/26通过、两个专项/27来源待核不改作完成。

最终导出导入准确已核工作簿及其baseline，保留原三页、表格、状态下拉、条件格式、冻结及133个汇总公式；仅修改新增结果相关值和当前职业提示，并调整本批26条已通过行的自适应高度以完整显示效果边界。最终已渲染三页及太刀普通/专项区域并目视复核，保存ZIP/XML独立读回全部上下文、来源身份与汇总缓存，公式错误单元格为0。原生WPS交互行为不由文件读回证明，051原EBUSY失败继续保留。最终导出及保存证明另存`work/tmp/skill-release-tachi-native065-final-workbook-proof-20261020.json`。

最终工作簿SHA256为`c75ed3fcc02ba6cc8538b988d92c8b9655f61f26e0d8043e16356c40b2f62685`，派生view SHA256为`634387432f30765d570a82c8362b30e9cf28afcc5d2331f078fc0803cd47abdc`。实际保存文件另核三页、原SkillAcceptance/SkillSources两表、两个list validation、九条状态规则、明细冻结5行/4列与来源冻结5行/3列。最终截图的长效果说明未覆盖相邻行；没有为适配展示删减证据或重建原表。

原生运行停在065，角色2975为epoch36 / asset381、准确Confirmed、无owner且lease0，账号/角色/库存/业务进度继续保留，没有运行Boss。下一批先补合法关联子技能的公共审核与表格上下文，再推进其它职业；原有有效通过和全部失败原件继续复用。

52880是左52879当前父link的线性impact子技能，不是orbit；051已有准确子伤134140及父子HP闭合，但未观察子Buff完整自然结束，不能仅凭父通过标绿。右52420则是self effect-only冷却重置路径，root54544/1085，不能要求伤害帧或套52880审核。053的52424窗已见52411提前约3383ms清冷却，仍缺准确子来源归属与提前实际重施。二者当前尚未在原inventory/view中投影，后续应按合法父link与左右分支追加上下文，保留全部既有Key/分母，不替换父项或缩小21职业目标。只读证据与建议分别为`work/tmp/tachi-linked-review-gaps-20261020.json`、`tachi-linked-typed-review-and-projection-plan-20261020.md`。

62009的公共选择/受击float轨迹已另有实现与纯内存边界，真实合法受击浮空来源仍须独立证据；不得用施法者跳跃、上报伪造目标高度或强授资源补齐。被替换、低档、隐藏、Road及间接来源继续逐项核清，不能从分母删除后宣布21职业全技能完成。

本批产品修改文件的复用检查、必要编译及工具定向检查按前述原件留存；最终表格导出器的Node语法检查和指定文档/账本的diff空白检查通过。曾将`.mjs`传入仅收服务端源码的复用检查入口，被明确拒绝为`Not a server source`，不计该脚本复用检查通过，也未为此扩跑服务端检查或回归。最终收口没有再编译、重启、迁移或启动新原生批次。
