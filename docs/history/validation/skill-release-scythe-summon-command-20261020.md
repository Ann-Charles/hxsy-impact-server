# 镰刀真实召唤与纯目标命令逐项验收（2026-10-20）

继续21职业全技能木桩释放验收。沿用真实持久角色，原表159项通过、169条历史记录作为本批起点。082左两项通过；083右两项真实失败保留，公共修复后084新批分别通过；085只核准精确专精经验增长，086另验右90档52505。最终原表634纳入、164通过、0失败、470待验，176条历史记录保留。没有Boss、夹具创建、角色删除或业务清理。

## Native082与保留状态

`scythe-left-summon-command-082`使用已核准的fix020验收工具及fix017五服务实例，真实角色2960，原左专精1/XP0、右60、Road[40]。显式启用当前Catalog六选三准备，仅发送52503“亡灵契约”与52509“亡灵攻击”的同owner顺序，不强授技能、补宠、清冷却或改专精经验。

实际进程退出0，普通52503动作独审通过：动作2115、完整Motion End1800毫秒及尾窗；没有本体伤害，不能因此判失败或虚构伤害。准确新出生模板为38807/38808/38809，实际HP各236236；随后真实命令cast8指向木桩`0xC000034C`，Map提交接收集合为`0xC000034D/34E/34F`。

角色正常释放准确`Confirmed`：epoch41、assetVersion239、无owner、lease0，角色与业务数据保留。本批完整原件在`work/logs/20261020/skill-release-scythe-left-summon-command-082/`；普通父审`work/tmp/skill-release-scythe-left-summon-command-082-52503-review.json`保留不改。

## 实际生效根与公共替换

基础52503的原C_Spell根为52503，但本次真实三只召唤物的Map来源均为51336、slots1/2/3、同一sourceInstance；不能硬比基础根后省略实际来源。

公共路径为`MapRuntime.Gameplay.TryApplyPassiveSkillEffects`：先应用当前专精swap，再按最终`SharedCooldownKey`读取编译属性`Skills.EffectReplacements`覆盖根。对本次保存Profile，原Road节点40对应当前`C_AdventureRoad`原始`client_id=104`，效果50729的2210第3槽贡献`(52503,51336)`。按当前完整Road、专精及属性Factory投影所得生效根为51336，与本次出生及原生根来源一致。

Catalog分别保留基础定义与实际生效定义，并绑定替换贡献的原始资料与执行源码。该映射是当前公共服务端业务与实际原生证据，不将C表提升为准确官服S定义，不新增技能ID成功白名单，也不因运行使用而确认未知字段。

## 工具原失败与修复

首次纯命令Catalog导出被辅助脚本参数`$Input`与PowerShell自动变量冲突阻断，尚未生成Catalog或通过记录。入口已改为`CommandInput`并保留`Input`别名；原冻结代码与失败请求保留，未重复施放082角色技能。

首次正式52509审核保留为`unproven/Records=[]`：新增工具错误地要求普通cooldown publication诊断。实际当前`TargetedSkillEventPackets.Started`对完整actionless target-command直接发送InstantStart与S3857，不经过repeat/reset/shift使用的诊断出口。原全流中准确S3857为`110F010001000A000000010001001DCD0000`：两个DWORD向量，本技能remaining10t、skill52509；它与独立cast gate0不是同一数值。后继独审已按实际公共出口与原始报文核准，不伪造send/revision日志或正冷却，也未覆盖该未证实原件。

后继副本反例又发现，仅检查Map接收集合是本次宠物集合的子集，会漏掉应接收的宠物。最终按当前typed controller、准确来源和存活资格逐一建立全部候选，要求提交集合严格等于所有匹配候选，未硬编码三只或任何actor。旧`direct-cooldown-review.json`及其`ce827...`工具组保留追溯并明确拒绝入账；最终`recipient-set-review.json`与`3a960...`冻结工具组才可入账。

当前提交日志没有直接输出SourceInstance或owner incarnation字段；新审核以实际Map新birth的owner GUID、唯一当前epoch/zone、源Buff和接收宠集合，以及公共`PlayerCommandSummons`同owner incarnation与活源筛选作有边界的实现推断，不表示原生wire含有GUID。永久召唤完整寿命、宠物全部自主技能、A/B实际追击与全部公式、GUI仍需分别验收。

## Native083的真实异常

`scythe-right-summon-command-083`复用同一2960、右专精60及原Road，合法选择另外三个当前Catalog选项51295/51296/51297。实际新生模板38810/38811/38812与源51336成立，真实命令cast12提交给木桩`0xC0000350`及本次宠物`0xC0000351/352/353`；wrapper实际退出0。

完整Map原件同时存在`monster skills: biology=38810, ai=10015, actions=1, gaps=spell51344: monster-target-mode1-unqualified`。普通52503审核据此拒绝，52509实际typed审核也在完整Map错误门拒绝；未生成正式通过输出，未过滤这条真实诊断。两键分别保存失败，不能据新宠出生、命令已经提交或退出0标绿。失败表示完整验收未通过，不改写成角色没有发出技能。

083准确终态为epoch42、assetVersion251、`Confirmed`、无owner、lease0。左右原档位、账号、角色、库存和已提交业务状态保留。截至083尚未为该缺口改动或构建产品；后继公共修复及084新批另述，不能回填083。

## 公共修复与Native084复验

后继按当前Monster技能能力补齐owned self-utility资格并接入既有公共动作/效果出口，沿用公共效果图、owner incarnation和实际来源，不按51344或模板38810增加成功例外。必要生产构建fix023及工具构建fix024分别成功，随后发布的五服务实例与实际084 wrapper pins一致。最初fix021的uint模式编译错误及修正记录保留，不把失败构建改写成成功。fix023实际Core为`333be411a5ce59c66e3b174e218b5b5d8e53032199fc3e9f499c0366c41b109c`，fix024工具为`e451ffba84b97bcbf65b7da0a0a5bcb25aa5b9f6eb95c302f55a3d56868bbb4e`；生产编译、工具编译和原生验收不是同一证明。

`scythe-right-summon-command-fixed-084`重新加载真实2960的右60档，合法选择51295/51296/51297，按52503→52509实际执行，观察12000毫秒。52503独立动作2115及完整End通过，本次新生模板38810/38811/38812、正HP各242789、生效根51336/slots1..3与同一sourceInstance闭合。52509真实命令cast4指向木桩`0xC000032F`，提交接收者严格等于当前全部匹配存活候选`0xC0000336/337/338`，没有漏收或添加其它来源。早先交接文字曾误写03B6/7/8，正式原件与整数actor一直为0336/337/338，此处按原件澄清，不改写formal。

084完整原件不再出现083的资格诊断；普通父审、召唤复合审及typed命令审分别通过，再逐项入账和保存。真实释放为epoch43、assetVersion254、`Confirmed`、无owner、lease0。083两条失败历史仍在，当前两行被084新证据更新为通过，并未删除失败记录。

独立附审`work/tmp/owned-first-self-utility-084-independent-audit-20261020.json`（SHA256 `4edde757cca2a9f044e2afe40806c4b295b73ff1aae9571734903546222d61fd`）只证明本次38810首次51344自身动作2012、当前Motion完整End1566.666毫秒加1500毫秒尾窗、自身51344及主人120610准确原生根，来源和实际Map发布闭合。它有12项派生拒绝、`Records=[]`，未新增自主宠物技能通过行。第二次动作虽已观察到，但完整尾窗不足；100t完整到期、官方属性公式与倍率、全部自主技能及GUI仍未验收。

产品变化后，入账门继续重放各formal绑定的不可变审核和执行二进制，新增核对实际Map消费者与发布工件manifest。084生产者使用新的`8683...`能力工具组；纯命令审核源码未变，继续使用完整接收集合的`3a960...`工具组，同时独立绑定本批新产品。新增消费者缺失、错误hash、跨产品及实际接收者遗漏反例均拒绝，旧082冻结原件仍可重放；未因当前work/build替换而重写旧证据。

## Native085经验增长与086右90档输入

085为独立精确专精经验会话：右支原60级/33591150经验，实际请求及入账均为221216236903，结果右90级/0经验、丢弃0；左支仍1级/0经验，Road[40]及账号、库存、币种保留。实际`Confirmed`为epoch44、assetVersion259，无owner、lease0。结果明确`proven-expert-xp-only/Records=[]`，没有技能释放输入或通过记录；原生技能验收必须另开会话重新读取实际保存Profile。成长阈值、公共增量入口及持久边界详见[精确专精经验记录](weapon-expert-direct-xp-retained-20261020.md)。

086另开`scythe-right-high-shield-086`，重新读取右90档，以实际61419正登记rank88释放52505“邪骨盾”。实际请求、接受、动作2117、Motion End1801毫秒及完整观察窗通过，正常释放epoch45、assetVersion262、`Confirmed`、无owner、lease0。该项确认本次合法释放和动作窗口；正式审核的`QualifiedSelfGraph/QualifiedEffects`为空，不据技能名宣称护盾吸收量、全Buff期限或伤害公式已经验收。

当前原Route24在60–89选择50901/50904/50907，52505被52513替换；90–99只选择50901、授予52511且无swap，因此086真实登记恢复52505。这是当前Route+公共EffectsAt及实际登记的结果，不能跨档继承60档替换，也不宣称官服90档规则已确认。左1档剩余条目及其它低档仍分别待验。

## 正式分项与保存

| 分支 | 技能 | 结果 | 实际证据与边界 |
| --- | --- | --- | --- |
| 左1 | 52503亡灵契约 | 已通过 | 独立真实动作2115、End1800ms及尾窗；本次三新生的模板、主人、正HP与生效根51336/slots1..3闭合。根期限原值-2，不冒充有限Buff或永久完整寿命。 |
| 左1 | 52509亡灵攻击 | 已通过 | 正登记、实际请求、cast8准确目标和全部匹配存活宠物提交、直接S3857及完整观察窗；不制造action0、自体Buff或角色本体伤害。 |
| 右60 | 52503亡灵契约 | 083失败，084已通过 | 083真实资格异常保留；084另批动作/End与38810/38811/38812准确新生来源闭合。 |
| 右60 | 52509亡灵攻击 | 083失败，084已通过 | 083实际cast12仍未通过；084另批cast4与全部匹配候选0336/337/338提交闭合。 |
| 右90 | 52505邪骨盾 | 086已通过 | 新会话真实rank88、接受、动作2117与完整End/尾窗；护盾完整机制另验。 |

52503采用不可变普通动作base加独立新出生/来源审核的复合记录，52509采用完整typed纯目标命令记录。两者的公共入账门按各自ReviewKind验证准确单条formal、当前分档资格、全部原件SHA、实际Core/构建与不可变执行依赖；隔离进程只重放冻结纯审核并精确重建整行，不运行CLI或重写审核。纯命令仍是普通直接输入，不伪装触发子技。已有ground-field、旧审核及全部失败记录兼容保留。

082/083阶段仍为21职业、1222个Key、509来源行；634纳入、161通过、2失败、471待验，132专项与440来源待核另列，镰刀25通过、2失败、6待验。四条状态分别入账、逐次保存同一本工作簿；后继084、086仍逐项保存，没有重建无关页或减少旧分母。

- 左52503正式复合：`work/tmp/skill-release-scythe-left-summon-command-082-52503-producer-composite-review.json`，SHA256 `b4a709597d74c59049b0690944bcc14b2159175cbb2627d62129d9330029312f`。
- 左52509最终正式：`work/tmp/skill-release-scythe-left-summon-command-082-52509-recipient-set-review.json`，SHA256 `00a4eb9e92432ebf7be0b5509cad9439c66572da6e0dca68cfd65b2800162afc`。
- 161阶段保存原表：`work/outputs/01a14ae8-936b-7f71-8176-3718af8d53ed/职业技能释放验收.xlsx`，SHA256 `d4d51ddfef93a6feeb4ee9a7a64ed09b05e952433f08103cf526ba022d0bef52`；view SHA256 `4c7eeb15e621be2536825cfa6bfdbe85ea11bebf07809060d6d350d8442a09da`。
- 保存证明`work/tmp/skill-release-scythe-left-summon-command-082-52509-workbook-proof.json`及`work/tmp/skill-release-scythe-left-summon-command-082-52509-saved-check.json`核对保存ZIP/XML全部Key/状态/来源及133公式、0错误。后继只读新import再核进度与四行，5张新预览已目视，XLSX字节不变；证明为`work/tmp/skill-release-scythe-summon-command-saved161-visual-check-20261020.json`，SHA256 `78dfa40ba31ee0cd5d5ae77174a602f53373999296bd13adeea312f2180c465b`。

必要只读检查包括生产者31项raw反例与24份入账结构副本拒绝、最终命令4个正例/70项raw反例、最终入账门28份结构副本拒绝及173历史记录兼容。旧不完整工具版本的检查仅留诊断，不借旧PASS替代新合同。详细原件分别见`owned-summon-producer-082-pure-checks-20261020.json`、`typed-ordinary-producer-082-intake-checks-20261020.json`、`targeted-command-082-actual-boundary-proof-20261020.json`及`typed-ordinary-command-082-intake-checks-003-20261020.json`，均在work/tmp；这些检查不重跑native或PG，也未运行全量回归。

最终164阶段保持21职业、1222个Key、509来源行、634纳入，164通过/0失败/470待验，176条历史记录；镰刀28通过/0失败/5待验。新增正式原件与最终保存如下：

- 084右52503复合审：`work/tmp/skill-release-scythe-right-summon-command-fixed-084-52503-producer-composite-review.json`，SHA256 `e6f67a5b98325a3b7407b44a0e1c337aa0d1ef7244cb24ad8af2b826e41b2e7c`。
- 084右52509最终typed审：`work/tmp/skill-release-scythe-right-summon-command-fixed-084-52509-recipient-set-review.json`，SHA256 `a4a9c5dfdcc9d275fd57a80b21e1e2708ce75b6443ee4955de9794d5a6f5feb6`。
- 086右52505普通审：`work/tmp/skill-release-scythe-right-high-shield-086-52505-review.json`，SHA256 `e6c9ea286e1b0ae0bd28c8b514c26c3ce0c7fbcb429ce14c46a7dcaf61fb6abf`。
- 最终同本XLSX SHA256 `3aacd1c21d843619537fd0d226289f975c0ad22d54304f7860bc2bb134badbaf`，view SHA256 `d7208e504f956889135f9721c9d67d042d5375f47f607e4ce3f1cdd5c2efc35a`；086逐项`workbook-proof.json`及`saved-check.json`核对保存ZIP/XML、全部Key/状态/来源与133公式、0错误。
- 新只读导入进度、084右两绿行及086新行，三张预览已实际目视，原XLSX字节不变。证明`work/tmp/skill-release-scythe-high-tier-saved164-visual-check-20261020.json`，SHA256 `f8f3641b34c7eda2c96f3c48b96615b5baf01a28ffba3e1b28a9d9da7d9f5a86`。导入器把52505空Issue读作null，只在只读比较时归一为空文本；首次比较拒绝诊断保留，未改工作簿。

继续位点是剩余镰刀低档/关联条目与其它职业。完整永久召唤寿命、宠物自主技能、A/B追击、真实浮空前置、全部公式及图形客户端仍各自待验；首次51344附审和085经验增长均不增加技能通过数，当前目标仍是21职业全技能通过。
