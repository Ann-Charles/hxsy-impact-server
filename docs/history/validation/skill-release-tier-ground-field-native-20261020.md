# 21职业分档资格与镰刀地面场逐项验收（2026-10-20）

本批继续“21职业全技能逐项通过”的目标，只打木桩，复用真实持久账号与角色。资格、实际释放和完整效果分别记录；静态资格不计为通过。既有角色、库存、专精、冒险之路、历史失败与原始证据保留。

## 全职业分档来源

当前只读资料派生覆盖21职业、42分支、168区间。修正原先只按高档快照判断登记资格的问题，实际输入按本次所选分支的真实等级匹配唯一区间，不跨档放行。新增资格只影响待验范围，不继承相邻档位的验收结果。

- 冻结输入：`work/tmp/skill-acceptance-inventory-tier-20261020.json`，SHA-256 `121b710e8eb845cb98c7c09ba00c073616a5f0bf5f25a8d6b93f13d8b55db846`。
- 资格视图：`work/tmp/skill-acceptance-tier-qualified-view-002-20261020.json`，SHA-256 `51de5aa95965690b7e8796d7f92d196bb96ef66623228fe6f28a2f273c7f5c3f`。
- 141个既有Key补齐待验资格（114直接输入、27联动）；1222个Key、509条来源、157项既有通过、167条历史记录保持。纳入范围由493变为634，这141项没有标记通过。
- 50项分档定向检查通过；原工作簿显式资格迁移预检及7个拒绝例通过。迁移使用独立的`REQUALIFY_SOURCES`入口，普通`IMPORT`仍拒绝静默扩充资格、改来源或覆盖通过记录。
- 已实际保存原表并独立核对ZIP/XML：迁移后634纳入/157通过/477待验，原表SHA-256为`087b1c382678aff1df46badc2da943f45ba051ba972f44f4df0a46e86b3ae497`；原有157项通过完整保留。准确证明为`work/tmp/skill-release-tier-existing-key-workbook-migration-20261020.json`与`work/tmp/skill-release-tier-existing-key-workbook-saved-check-20261020.json`。

这是当前资料与本地公共投影的资格映射，不是官服公式确认。镰刀该组90–99原始表项返回本体及尚无可执行消费者的项继续保留诊断；两条原先不存在的太刀联动Key列为显式追加候选，本批没有偷偷新增。

## 公共实现与必要构建

`SharedScenePlayerGroundFieldDiagnostics`仅为当前shape14周期场增加出生、成功提交与退休诊断，包含场Key、父cast、子技、源/目标incarnation、HP、真实周期与自然到期原因。诊断不更改伤害、命中、调度、资源或角色成长。

产品fix017必要增量构建通过（0错误/0警告），按公共开发部署入口发布并核验五服务健康和196份构建文件；Core为`6D4DA8447F18D24668C5793ADD2BC8A67DDDFD14D4205C0E5AE45E407B5F7AFF`。修改的三个服务端文件轻量复用检查通过，没有迁移或全量回归。完整原件见`work/tmp/skill-release-ground-field-fix017-product-build-proof-20261020.json`与`work/tmp/skill-release-ground-field-fix017-published-20261020-fleet.json`。

召唤选择工具为显式启用入口，按当前Catalog保留合法选择并补足选择容量，后继命令前要求本请求后新出生、准确owner、正HP和有效来源。没有GM补宠、强授技能或隐式专精升级。fix018实际编译失败（新局部变量与外层`selected`重名，CS0136），保留失败证明；仅将新增局部名改为`summonSelection`后fix019构建通过。召唤与命令功能的实际验收另列，构建不算验收。

## Native080：本体与子场分开

运行`scythe-left-low-tier-080`，实际工具fix019，角色2960左专精Level1/XP0、右60、Road[40]，只发本次实际正登记52845“凶灵降世”，观察20秒；没有向子技52848直接输入。

- 本体独立审核通过：3次正结果、合计90521。原件为`work/tmp/skill-release-scythe-left-low-tier-080-52845-review.json`。
- 子技52848“黑暗地带”：1场、6次完整周期提交，首次合法Miss（0伤害、HP不变），随后5次Critical正结果合计88215；本体与子技合计178736，与原生HP差闭合。场按6秒寿命自然`expired`，源始终存活；子根Buff的10秒独立期限未冒称已完整验收。
- 原全批与输入观察器都遗漏S35255，Map“已发送”日志不能替代实际收到的报文。因此本批子技审核为`unproven`、`Records=[]`；完整原件`work/tmp/skill-release-scythe-left-low-tier-080-linked-ground-field-52848-review.json`不回填、不改写。
- 正常释放准确`Confirmed`：epoch39、assetVersion230、无owner、lease0，角色和业务数据保留。

定位到公共`IsWhipFrame`捕获谓词缺少`GroundFieldPackets.AddMessage`，仅补充这一协议类别。必要工具fix020构建通过，没有产品重建或服务重启；081只为子场补齐真实报文，本体不重复增加通过数。

## Native081与逐项原表保存

`scythe-left-ground-field-081`实际退出0；同一真实角色仍左1/XP0、右60/Road[40]，只发本次实际登记的52845，使用fix020公共捕获。新的同批父review核准3次正结果合计98268，仅供子场绑定，没有再追加父成功记录。

子52848独审实际通过：1个场、6次周期正结果合计108503、6次准确子根Buff；S35255的场Key1879048194、源2960、子52848与源/中心坐标`(547.5,525.75)`精确相符。本体98268加子108503为206771，与本次原生HP差及独立渠道闭合。6秒完整寿命后源仍存活，自然`expired`，原生观察再覆盖约12.87秒退休尾窗。正常释放`Confirmed`为epoch40/assetVersion233、无owner、lease0。

完整审查：`work/tmp/skill-release-scythe-left-ground-field-081-linked-ground-field-52848-review.json`，SHA-256 `8251fb3159630328887b2744dff54a84c7ced19cb54019cc01173d7ce214aebc`；36个真实原件脱离副本反例全部拒绝。另用080实际Miss与Critical原件完成8个命中/HP/标志不一致拒绝例，不依赖081随机命中结果。实际执行Core前后哈希相符，Core字节与15份审查/公共源码依赖均内容寻址固定，后续构建不会覆盖已验收证据。

| 保存步骤 | 纳入 | 通过 | 待验 | 原表SHA-256 |
| --- | ---: | ---: | ---: | --- |
| 分档资格迁移 | 634 | 157 | 477 | `087b1c382678aff1df46badc2da943f45ba051ba972f44f4df0a46e86b3ae497` |
| 080本体52845单独入表 | 634 | 158 | 476 | `fac367716a007c7f34925633ca5f4172156887618b53578824b15365fcbbd62c` |
| 081子场52848单独入表 | 634 | 159 | 475 | `5ff5f8320cdcdd94a6e42498d2be7f09ed3bb15922632ac823948fb757276fbd` |

每步实际保存同一份`职业技能释放验收.xlsx`并完成独立ZIP/XML核对后再推进下一次入表；保留21职业、1222个Key、509来源、133个公式且0错误单元格。账本169条历史，镰刀累计23项通过；132专项与440来源待核仍分别列出，不宣称21职业全技能已通过。逐项证明分别为`work/tmp/skill-release-scythe-left-low-tier-080-52845-workbook-proof.json`和`work/tmp/skill-release-scythe-left-ground-field-081-52848-workbook-proof.json`及对应`saved-check.json`。

最终只读渲染已核对职业进度、镰刀低档及剑盾/法书/双手杖资格样例，原表字节保持不变。首次同实例连续局部渲染的双手杖样例漏显“待验”文字；原表值与字体XML均正确，重新独立导入只读渲染后六个“待验”完整显示，没有据预览问题改业务或改表值。两次预览及证明均保留，见`work/tmp/skill-release-tier-ground-field-native081-saved-render-proof-20261020.json`与`work/tmp/skill-release-tier-ground-field-staff-isolated-render-proof-20261020.json`。WPS及游戏GUI仍不由工具预览代替。

## 验收门与后续边界

新增地面场独审要求当前完整typed定义/根图、实际档位与父输入、完整周期、自然退休与1500毫秒尾窗、原生S35255、逐次S8941及HP渠道闭合、全流双向覆盖、准确Confirmed。允许合法Miss，但不把Miss算作正伤害，整场至少有一次正结果。子技能通过不由父技能通过推定。

子场入账结构门绑定独立审查工具与原始证据；同一新批的父review须完整复核。已有父Key通过可复用，不能借旧批观察窗口，也无需为补证重复写父成功记录。静态Tier、事实布尔值或缺少原生报文均不能直接入账。原167条历史兼容、080未证明子场及12个结构拒绝例已核对；081真实正例、真实168条账本前缀和内存169条saved结构核对通过，32个结构反例拒绝。实际正例发现有限Decimal检查未接纳内部Decimal计算结果，只修正有限数值类型兼容，bool/NaN/Inf继续拒绝；正式081及冻结审查原件不改写，当前入账消费者另行固定为`3be29566ec8e9b2b7f5a941ef1118996619f7c6e57fe210b8fbac21cb8282f81`。

本批新增Python/PowerShell脚本以AST、实际只读Catalog调用与原件正/反例核对。`server:reuse:check`只接受服务端源码，对脚本明确返回不适用（exit2），不报检查通过；产品三个修改文件的复用检查确已通过。

下一批先用已构建的显式六选三/新出生围栏验52503及52509；纯命令新工具尚待实号正式验证，不据静态检查标绿。中高档需要精确在线专精经验工具入口：现普通GM经验只涨角色XP，不能冒充专精成长；已接自然怪物结算会附带其它奖励，后续先按公共事务补齐专精经验入口，不直接改PG等级或调用原强制双支准备。当前规范阈值左1/XP0至30/XP0需16193501，30至60需1003159347；零阈值终档99是当前本地候选，不能声称官服上限或85等级自动封顶。右60/Road[40]继续保留。

本批没有Boss、GUI验收、全量测试或夹具清理。多目标、最大场中心数、完整根Buff、全部战斗公式、专精成长及其它职业技能继续逐项推进。
