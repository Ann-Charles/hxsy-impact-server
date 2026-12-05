# 关联子技能释放验收与追加来源：太刀051/066

## 范围及实际结果

接续[太刀051～065](skill-release-tachi-native-20261020.md)的134项，本批新增左52880与右52420两个独立通过上下文，累计136项；当前太刀已纳入28项通过，但两个追击专项和27个来源待核上下文继续保留。21职业全技能目标未完成，没有运行Boss，不把当前60档阶段计数当作全职业完成。

本批正式追加14个遗漏的合法关联上下文，旧1208行逐值保留，当前1222个上下文、487已纳入/136通过/351待验，专项138、来源待核532继续另列。新增行先全部待验，只有这两项取得独立证据后逐项标绿；原历史144条保留，最终146条。角色2975真实账号、库存和业务进度保留，066终态epoch37/asset385、Confirmed/Retained、owner=false、lease=0。

当前Impact资源身份与前批相同：game SHA256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`、packageindex SHA256 `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。没有新增V15依据、IDA分析或静态字段语义确认；当前原值、公共能力候选与实际原生观察分别保留。

## 公共来源闭包与表格扩展

`export_linked_skill_acceptance_contexts.ps1`只读当前ClientResourceCatalog/ClientTargetedSkillCatalog及冻结Core，从原inventory已资格分支的常驻父和双向对应的合法临时选择父，沿原C_Spell[52]显式link递归。按owner/branch/child去重，分别保存ParentSkillId/ChildSkillId与ParentRootEffectIds/ChildRootEffectIds；不强授技能、不将原classMask0改写成职业定义、不把三父来源重复算三个子技能。静态FormulaKey1仅用于形状探查，不冒称真实角色rank。

最终只读证据`work/tmp/skill-acceptance-linked-catalog-002-20261020.json`含50定义、32来源上下文，其中18个已有Key原样复用、14个新增；SHA256 `b8b0ae5c8cbdf842b26aaf38a6434d043f2e1799e74bb2e202286c938b349b22`。首版46定义/28上下文缺临时父闭包的证据保留，不用其替代最终版。

新增为双刀两项、双手斧一项、法书一项、太刀两项、撼魂弦两项与源核炮六项。原职业Classes、Gaps、Coverage及509行Sources等所有原字段逐值保留，派生清单只新增四个Linked字段并绑定原件哈希；读取时重核完整来源闭包。原inventory未覆盖，新增派生为`work/tmp/skill-acceptance-inventory-linked-20261020.json`，SHA256 `546246bae1b3d6528b2a81344a042cc99ace36e2cdae5e69cc1720a47ac84359`。

`skill_release_acceptance.py`接入新的impact-projectile/self-command结构合同，严格匹配合法分支、准确父子、原link和分别的根数组。递归来源另需准确SeedSkillId/SkillPath及真实中间来源证据；linked-only行不能冒充普通或授予输入。旧event-carrier/orbit与不可变分片合同保持兼容。51项定向纯内存检查及Python/PS解析通过，原144条历史、134通过、1208行前缀、509来源页和原始职业资料行汇总均保持，负例包括错父/根/路径、循环、漏边、假登记及改写原Gaps。

工作簿通过独立`EXTEND_SOURCES`模式导入准确已核原文件，逐值核旧行及原来源，明确追加14条待验、扩展原SkillAcceptance表和相邻格式/验证；没有重建三页或放宽普通IMPORT/WATCH来源一致门。扩展阶段没有新增通过，证明为`work/tmp/skill-release-linked-source-extension-proof-20261020.json`。后续两个结果分别经IMPORT保存、独立读回，再推进下一条。

## 左52880：有限impact投射释放

重用051真实原件，补齐此前缺的完整资格和独审，不修改旧输入/结果：父技能52879实际正登记88、原生Cast16、父根52402；子技能52880为shape1/无独立actor动作、子根52880。原link`52880$3$0`中的3是候选最多命中目标中心，不是三层计数；本次一个目标发出一个子投射。

`export_linked_impact_acceptance_catalog.ps1`以051原发布Core `b942cb669f129d591e8b462cd576f28ee7db39701a02836753861925397ca638`只读同规范库，按已审实际g/2103完整Motion、公共HitExpansion生成时间轴DTO，实际调用`CandidateLinkedImpactProjectile.Read`及同Core完整子图qualifier。DTO没有运行时actor/伤害权威，空的未用攻防字段不构成业务数据或效果成功。首次导出误把internal字段证据类型当公开类型而失败，未写Catalog或触碰业务；改读该原Core准确常量后新只读导出成功，原API边界另存`work/tmp/tachi-impact-catalog-initial-api-boundary-20261020.json`。

原生唯一S47988为子Cast17、source2975，S8941准确target`0xC0000330`、子正结果134140；Map原件准确关联parentCast16→cast17及实际impact，父子合计与HP变化`-302840`闭合。按当前候选range27/speed40，完整飞行界限675ms；实际投射后观察3306.0883ms、末子结果后2803.405ms，均覆盖界限和1500ms尾窗。额外核051全部八份实际输入，无52880直接请求，准确原生帧在全frames中唯一匹配，Map追加与实际stdout字节范围一致。

正式独审`work/tmp/skill-release-tachi-left-normal-051-linked-impact-52880-review-002-20261020.json`，SHA256 `419cb61bae4c16ab54fe2e82bfa9760ab66f1703be110ac3e47bd031440d0e6e`；15个内存负例拒绝。其中旧short-full-window核父窗一致性；新增两例才独立核完整飞行界限及末结果尾窗，直接子输入例准确命中其专门扫描。旧13例工具中间review保留，不入账。此公共单目标版本及其直接绑定的源码已冻结，未来若需改变该版本须保留历史路径/字节另开版本，不能使已绑定历史失效。

该版本源码另有逐字节一致的保存副本`work/tmp/review-linked-impact-frozen-002-20261020.py`，用于保留/恢复已绑定原代码；它不是新验收或另一次执行。新家族和后续改版另开入口，不原位改写已绑定`review_linked_impact_skill_release.py`导致历史哈希失效。

该项仅证明有限投射释放，不证明目标Buff自然寿命、显式field-retired标记、完整几何、官方公式或图形表现。此前checkpoint所列Buff生命周期仍属于未验效果边界；本次按impact自身有限飞行审核，未套orbit以父Buff决定场寿命的规则，也未弱化父技能完整End。

## 右52420：真实冷却重置与提前重施

053原件只见52411提前清冷却而缺准确子来源和再次输入，仍为历史候选；本批不追认053。新增公共诊断把真实linked父skill/cast、child/root传至实际ExecuteOnce，再加入实际根SourceEffectId/SourceInstanceId、SourceSlot及Correlation；缺失来源保持null。仅诊断，不改资格、概率、命令顺序或Reset算法。

原命令提交沿既有world/Map公共入口，实际Reset后记录旧deadline、当前deadline、准确owner和revision；成功SendAsync之后记录同revision、完整原生Hex、发送起止QPC和来源列表。相同skill/同截止合并多次reset时保留每次来源及revision，最多256并显式Omitted；不把后续null/过期deadline借给早先来源。失败发送不记成功或推进发送基线。

066使用原2975、右分支、真实顺序`52411,52424,52411`、每项4000ms，未改概率、清CD、强授或补资源。父52424此次移动动作Cast4、根52404；子52420无动作self-command、根54544，原typed1085直接重置52411。两类技能ID和根效果ID始终分开，不要求该子技能有伤害、投射或可见Buff。

| 核对项 | 066实际值 |
| --- | --- |
| 命令SourceInstance | `84bde6c7-da81-442a-a952-3ee6c641eb93` |
| Correlation | `92820bed-a6cc-4be0-bcc4-881f942be907` |
| 旧截止 / 实际reset AppliedAt | 22.5581886s / 9.5698951s |
| 真正S3857清除 | `110F010001000000000001000100BBCC0000` |
| 再施52411 | 真实接纳及S16863 Cast6，完整End |
| 提前量 | 比“首次请求发送+原生162t CD”的保守最早旧截止早7238.6002ms |
| 父命令发布尾窗 | 3287.3729ms |
| 正常保存释放 | epoch37 / asset385、Confirmed/Retained、无owner/lease0 |

使用首次请求发送时间而非较晚原生动作收包时间计算保守到期，不能靠观察延迟放宽提前量。publication的发送完成可能晚于客户端到包，所以按实际发送起止区间核对，不虚构ACK时序。子登记rank0与无直接子请求均保留；父本体伤害166484不当作子效果。

正式独审`work/tmp/skill-release-tachi-right-linked-reset-066-linked-self-command-52420-review.json`，SHA256 `2d02d4e55966fae0873f42d38d87a4f1fa3155d30cb8746473866ed0d5891142`。44个内存负例全部拒绝，两个精确发送/合并来源正边界接受；32份原件哈希、五份内容寻址冻结审查代码匹配。该review不绑定未来可变公共脚本本体；无触发或自然等待CD结束的候选返回unproven，不生成通过记录。此次只验52424这条父→子及原截止前重施，其它父/触发率/别名窗口仍另验。

## 必要构建、发布与保存证明

九处产品区域仅增加公共命令来源及实际提交/发布诊断；修改文件复用检查通过，八源语法解析通过。必要产品fix015一次增量构建0错误/警告，1202源冻结、196完整工件；Core SHA256 `0f08a51a03658cd8f2db7cf0ea4aea028ab3cf9ceee2a2e10c55e16716a54a67`。工具fix016只做必要依赖同步，520测试源未变，没有重复跑旧selection/trajectory/trace或全量测试；实际工具DLL `ecd2b2dccb7434e745263a6a6aa242a548de985fff2f780622505694b65499dd`。

通过管理器准确开发停止、刷新pin、复制完整工件、启动及认证Ready核对，196运行文件匹配，随后才执行066；不按名称杀进程、不改owner/Committed/Confirmed。原件为`work/tmp/skill-release-linked-cooldown-fix015-product-build-proof-20261020.json`、`skill-release-linked-cooldown-fix015-published-20261020-fleet.json`、`skill-release-linked-cooldown-fix015-published-20261020-all-artifact-hashes.json`及`skill-release-linked-cooldown-fix016-harness-build-proof-20261020.json`，均在work/tmp；066 wrapper另绑定准确证明及哈希，没有由编译状态推定发布或玩法通过。

辅助脚本按解析和定向只读/内存检查验收；服务端复用检查器拒绝把辅助脚本当src/server源码，不虚报其通过，不扩跑检查或回归。实际正常释放及逐技能独审与这些纯内存结果分别记录。

最终同一本工作簿SHA256 `82554edf9110e87588251dd3ae03e781d9a53e36c7c9e49b3114612a683222d9`，view SHA256 `aabf877e1c9907e8e1e5b82fd550857bfa606eedb18965df299c8b71aa1a0877`。135保存核对后才写136，最终三页及追加子技区域已渲染/目视检查，保存ZIP/XML逐上下文、来源与汇总独立读回，133公式、0错误。没有改变原汇总公式或原来源页；原SkillAcceptance表、下拉、状态规则及冻结随新增区正确扩展。

本轮尝试非交互stdin的WATCH进程实际EOF并exit0，后续refresh返回Unknown process；有准确终态后改为每项单次IMPORT，135与136均实际保存并读回。不把观察超时当进程退出，不重复执行原生业务。最终保存及原生释放证明另存`work/tmp/skill-release-linked-child-final-workbook-proof-20261020.json`。

## 下一批位点

接续镰刀原角色2960/mask2048/原scythe路由，先读取当前真实双支等级和登记，不将静态合成60当持久事实，也不先prepareBothBranches升满潜在低档。原60分支无法用切支/重置点数降到低档；保留原角色进度，仍低档的支路先验当前低档再正常推进，均60时另核长期保留真实低档角色的公共准备路径，不回写降级或创建删除夹具。

现PersistentCombatRoster的LoadExisting/Prepare按原journal要求每账号恰一角色和准确slot0/name/id，未支持原账号直接加第二角色。低档若需新持久身份，先采用不影响原组的独立真实账号/journal，或先完成按准确character/slot选择的公共支持；不能先加槽导致原三组重入失败。本批没有创建角色、账号或修改原journal。

无宠前置的当前候选安全键为左52501/52502/52504/52505（52510需实际专精登记），右52501/52502/52504/52507/52511；使用每次实际sources和正登记决定发送。52503/52509需要本次真实选择及owned召唤；52506为Kind2/bit36保持，需先修公共独审的Kind18误限；左关联地带、完整召唤生命周期和低档替换继续各自核验。62009仍待合法实际受击浮空来源，不用施法者跳跃、GM浮空、伪高度或强授补齐。全部旧成功与原失败保留，目标持续为21职业全部技能，不进入Boss阶段。

只读接续计划为`work/tmp/scythe-retained-next-native-plan-20261020.md`，SHA256 `cc66d84d1e3608bac6c61b002c464d8988451ba87d86eaed10cd0e03c7d932cc`。现行Expert23/24资料另核52510/52511在已开分支1～89均授予，不要求先抬60；真正左分档为52507→52845/52846/52847三个档。原真实left是否已开及当前等级仍须下批实际sources，不能由这份静态计划确认。该计划未执行战斗、登录或修改角色数据。
