# 法书shape11环绕与1070固定效果发射体（cut6实施设计）

实施后续：收到CUT5完整构建已固定后，生产公共路径及睡眠真实失败修复已落CUT6；原设计过程保留，当前实现/检查/待实机边界见[实施记录](../history/implementation/combat/book-orbit-fixed-emitter-and-sleep-handoff-cut6-20261018.md)。

0x40/WholeGraph的cut5生产源码保持冻结。本稿只读设计及独立纯几何草案不触默认build、运行服务或真实角色；收到cut5完整构建已固定后再落必要生产源码。目标是闭合52015实际技能，不以接受施法或只分类图腾替代持续伤害/拉拽/退役。

## 当前原值与边界

来源为当前规范SQLite，game/package身份沿[cut5记录](../history/implementation/combat/book-sleep-source-transition-cut5-20261018.md)。已有当前Impact原53布局与shape11表现消费者记录见[几何矩阵](../history/implementation/combat/skill-fields-next-batch-20261014.md#范围参数跨模式复用)、[周回消费者](../history/implementation/combat/skill-fields-remaining30-20261014.md#范围参数本轮补齐的下游)。原42/47..52仍按序号保存，不能把表现读取升级成官服伤害判定。

| 当前引用 | 原值与正式说明约束 |
| --- | --- |
| C_Spell52015 | target4/shape0，原53=`52868$1$0`；说明目标处召唤图腾持续攻击周围敌人、每秒拉至身边、移速-3%可6层、每击中本技能伤害+3%可6层、6秒；重置副武效果移除 |
| C_Enchant52015 | 1070(39762,1,0,0,60,0)，另1081(100,120557,10)；固定模板、目标处、60t寿命，不能当1080等级组 |
| C_Biology39762 | 固定模板150级、Type4/category6、AI10020；birth120558与120569；不降级150或伪造普通AI/攻击者 |
| AI10020 | 当前零walk/run，三组技能均空；真实工作来自birth效果 |
| birth120558 | period10，7001(4,0,15,120559,10)：每秒对15m范围敌方执行真实1807拉拽 |
| birth120569 | period60，7001(mode1,friend1,radius1,120570,10)；120570为1092(0,0,0,0,0,0)自退，非HP cost |
| C_Spell52868 | target4/shape11/无actor action，显式s129131$130投射表现、速度原值8，range70、extent3、原42=4、47=0、48=0、49=0、50=1、51=8；167/167攻击公式，root52868/60t |
| C_Enchant52868及120557 | 52868通过2051(-3)累积真实移速6层、1081进入120557；120557通过2202(52015,52868,...,3)累积真实技能伤害6层，不能按“圈数”直接改层 |

已知shape11几何表现：`r_i=i*(extent+raw47)+extent/2+raw49`，角起点`j/raw50*2π+朝向`；原51消费为圆周phase周回乘数。速度8是当前表现输入，单位/对应服务端伤害轨迹未confirmed。下列时间、碰撞与命中规则均为显式本地候选。

## 环绕候选及纯值接口

1. 复用父技能真实effect-hit后一次关联调度；中心固定在该次父命中位置，与1070目标处出生点一致，不跟踪后来移动/换代的目标。原MaximumTriggers仍来自原53，当前仅一次中心。
2. 层数raw42、每层采样raw50均须显式正整数、有界，半径/角度/extent有限且正；raw48/52只支持已理解零形状，未知组合明确拒绝，不给空串补样本数值。当前4层半径为1.5/4.5/7.5/10.5，每层1颗orb。
3. 生命周期取子技能自身已映射root时长60t，并要求父完整1070有限寿命与其一致；当前均6秒。不得把未知原49叫生命期。父/子缺显式有限一致时长拒绝。
4. 本地角轨迹：`theta(t)=theta0+2π*raw51*t/L`，即当前6秒8周回。不是从客户端周回表现直接证明官服判定；raw51不被命名为通用命中次数。速度原值8保留在当前native投射表现/诊断，不将其臆当“米/秒”再混入圆周伤害时钟。若后续实机证实两者时基差异，调整候选版本并保留旧记录。
5. 每颗orb使用extent/2作为本地碰撞半径，再加当前目标body radius。连续圆弧扫掠计算真正接触，不用一次圆形爆发或line1近似。每次推进按周回边界拆分，确定最早交点时间，避免慢帧漏过一整圈；每个orb/每圈/精确target incarnation最多一次，成功commit后才记入去重集合。
6. 同一推进内按预定接触时间/orb/周回/actor排序。每个共同cut先完整发现实际接触者及2075闭包，预约忙/奖励忙保留该cut，不消耗RNG、保护或去重标记；原子失败不发布命中。延迟重试保留接触集合和原时间，不把冻结历史目标偷换成新同号actor。
7. 每次命中沿原`ExecuteLinkedField`的实时source frame、目标属性、伤害公式、root、2202/2051、共同HP/盾/死亡与原生结果出口。持续命中独立触发当前6层封顶；不预先堆满、不按视觉orb数量加固定Buff。
8. 来源死亡/退出/退役或源基础offensive cache被实际装备/副武重置替换时，沿原linked owner出口撤销后续轨迹。Buff revision变化不能误取消，不能用宽松revision接纳旧来源。生存6秒后不继续回放晚到未提交伤害；已共同提交的结果仍沿原队列完成。

建议纯值类型 `CandidateOrbitSkillGeometry`：ReadCurrentShape/Validate、PositionAt、TryFirstArcContact、枚举lap片段。纯值检查只覆盖切线/跨0角/多圈/大步长/首末边界/去重键与保留cut，不当角色玩法证据。源码草案和输出先放work独立项目，不修改根tests现有CUT4引用。

## 固定1070发射体的准确来源与birth

固定39762不是普通玩家宠物，也不因150级缺通用战斗core而改成88级。为“当前type4/category6、零速度/无AI action、有限1070寿命、完整非攻击birth图”的整类能力记录正式 `FixedEffectEmitterSource`：实际玩家caster incarnation、parent runtime、source effect/instance provenance、出生incarnation、截止时间和原基础cache。这个关系为内部来源证明；不凭RewardOwnerCharacterId、显示owner号或模板近似关系重建。

- 保留emitter自身作为120558/120559的caster与范围中心。友方/敌方准入可经精确仍活着的原玩家owner解释阵营；不能把caster直接改成玩家以掩盖出生体身份。
- birth由已存在script birth队列执行；本类只需要已完整编译的区域child、displacement及准确有限自退能力，不伪造150级普通攻击模板或数值回退。原AI没有的skill仍不产生。
- 1092全零形状复用现有TargetTool RemoveMonster语义，新增严格typed self退役command；只接纳本次公共1070有限发射体的准确自指对象。未知参数、普通无来源NPC、跨目标或新同号actor继续拒绝。
- 自退复用当前临时召唤expire→公共HP归零/无奖励/自然移除出口。120570的正式链与60t自然截止同幂等边界，不能重复击杀/奖励。原玩家离场/死亡/cache变更同时撤其发射体及linked圈，不让旧角色控制残留NPC。
- 对1070其它模板维持其现有能力与诊断，不因这个类别扩开所有NPC区域攻击。ambient15535→112836→45926 Kind6缺口独立保留，不能借此放行。

`AdvanceScriptBirthEffects` 当前在推进尾部，而普通效果时钟及area-child在前、`AdvanceGeneratorLifetimes`在后。固定发射体birth必须以实际 `Entry.BornAt` 为生效起点，不能用稍晚的队列安装帧延长120569的period60；本类使用准确出生时刻安装，保持自然召唤截止仍为born+60t。这样同一截止帧先执行真实period60→120570自退，后面的自然期限仅作幂等兜底。若出生队列一直忙至期限已过，只退役而不补跑过期birth。此为必要的公共有限发射体时间契约，不改变其它既有script birth的起点。

接口上不能简单调用全runtime的 `PrepareBatch(..., bornAt)`，它会改写共享 `lastObservedTime`。应增加仅由本类准确scene source调用的内部birth准备路径：共享操作观察时间仍为当前now，单个新owner的根安装/clock origin采用bornAt，准备后Work.Now恢复now；其它owner时钟既不倒退也不被补跑。birth准入仍验证当前真实owner、余下期限及完整图。

## 文件区域与集中验收

几何新partial与linked调度复用既有LinkedField/容量/预约/退休设施；shield7014只约束实际线性路径，新圆弧不能伪装线性去碰它。与其共享文件仅在独立shape11分支合并。固定emitter契约、birth阵营、1092分别接现有CommandFactory/Runtime WorldActions/SharedSceneWorldEffects/SpellParticipants公共类别，严格谓词同步新command。

### 已选共同预约及一次提案接口

不新增环绕专属锁或HP入口。每个已捕获的orb/lap/准确incarnation接触通过现有 `TryReserveMapAction` 取得源、目标及当前2075转移来源的完整共同预约；预约前有其它owner忙，只保留接触队列，不创建随机提案。资格图限制为普通目标/来源属性及其完整children，未知世界副作用不能借shape11放行。

预约内仅一次创建伤害/护盾/root提案，并用现有 `ReserveStorage` 保留准确图和RNG；所有提案参与者必须属于原Map预约。通过 `CandidateEffectCommitReservation.Rebase` 合并其它owner无关revision，仍比较本次真实owner基线，不宽松接纳旧revision。真实 `HealthResolution.After` 和共同HP列表保持原值。

沿现有 `PreparePeriodicHealth`、`PrepareJointHealth`/`PreviewPeriodicRewardHealth` 计算完整死亡候选；`TryReserveRewardDeaths` 忙时保留Map预约、图提案及接触，不调用一次性 `SceneMapActionReservation.Install`。重试只在 `Inspect` 下对同一提案rebase/检查完整性。正式Install前先持有原死亡预约；实际Install只走既有 `TryCommitCombatEffects`、共同HP及结果/属性出口，成功后ConfirmCompletion再记去重。Install后的未知失败保持未决根，不冒充可Abort的预提交失败。

所有linked移除出口须统一释放尚未安装的预约；来源退出、重置、死亡、自然6秒截止与target incarnation丢失均不得把旧cut迁到新actor。已经开始Install的未知结果不能删除/重跑，由既有Map未决与排空边界保留。每个新推进使用当帧实际目标位置的静止截面扫弧，不凭后来位置伪造目标历史轨迹；此项也是候选边界。

### 已完成的独立纯值草案

`work/tmp/book-orbit-geometry/` 已含 `CandidateOrbitSkillGeometry` 与 `CandidateOrbitContactPlan`。后者只接收实际供入的位置/incarnation，保留原pending对象，成功commit后才记录orb/lap去重及一周回最短重复间隔；未决时禁止扫描下一帧替换目标。独立项目输出在 `work/build/book-orbit-values006/`：0警告0错误；1500个有界连续圆弧对采样检查、切线/跨0角/慢帧8圈、精确incarnation、保留cut及commit后去重检查通过。一处草案局部变量重名的初编失败已修复，未改任何生产源码或根tests。

这些是纯几何/状态值验证，不涉及场景、DB、账户、伤害公式或玩法证据；生产接合仍待CUT5完整构建固定后的下一cut。草案不作为运行静态资料源。

预计实施15–25分钟，超出cut5已冻结项则供cut6；不将未实现作为整个goal最终完成。必要隔离build/reuse，实际验证由root复用真实2965/当前角色与机制Boss：52015接纳后实际39762出生、6秒圈轨迹/各orb每圈实际HP、慢/伤害6层、每秒15m拉拽、自然自退/副武重置/owner退出、预约延迟与无重复结果。native投射表现生命周期与服务器候选轨迹的吻合度单独记录，不能以当前通用报文布局代替实机观察。
