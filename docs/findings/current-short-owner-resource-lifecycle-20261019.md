# 短时正向职业资源 carrier 与附加 owner 图

2026-10-19，prod040切换后下一源码节点。当前040/041及真实042/043仍使用冻结旧版本；本修复尚未构建、部署或实打。没有PG、服务、原生输入、IDA或夹具操作。

## 当前资料与失败边界

原值、规范DB来源核对、3025全13根分类以及真实040失败详见[太刀只读定位](current-tachi-additional-owner-resource-20261019.md)。当前C_Enchant来源42、SHA `86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`；C_Spell来源107、SHA `23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`。原66..68未升级confirmed；没有新增V15依据。

3025共13根：11个正值、2个负值。当前短1t正族包含纯资源、条件资源、资源加条件child、资源加End；period20t的长期恢复与period2t的爆发负值保留。120827/120828是短资源加非交换条件child，120815含额外End，不能为了同族去重删除其End。相同120828也有duration−2的被动引用，短主动资格不能外推到该来源。

| 当前3025根 | 分型 | 本次生命周期边界 |
| --- | --- | --- |
| 51286 | period1，纯+10 | 实际有限短寿命且Once已尝试才去重 |
| 52454、120584、120585、120586、120587、120588 | period1，3103条件后+5 | 条件保留；同上 |
| 120815 | period1，+40及End | 去重资源命令，完整End仍执行 |
| 120827、120828 | period1，+10/+20及条件child | 附加owner完整图新增资格；每个引用仍核实际寿命 |
| 120806 | period20，长期+5及属性/技能修饰 | 长寿命不属于短去重，原周期保留 |
| 50690、52403 | period2，负1/负2及爆发/End | 负drain不属于正向命令，原周期/End保留 |

040真实2975的52421因`additional-root-effect120828: original66..68-recipient-or-stage-unqualified`拒绝，保持失败；52401的10→20资源帧只是既有Once/final结构的线索，不补写独立+5次数。52421原37=`1.5`、当前ASCII整前缀准备计时边界不变，本节点没有证明其原生蓄力表现。

## 已接公共算法，仍为本地候选

`CandidateShortOwnerResourceCapabilities`按typed正向Grudge/BloodEnergy命令处理，不按效果、技能或职业样本ID分支。对Kind1、完整编译、有限正寿命不大于一个正period的实例，仅在整个Once阶段成功返回后记录实际尝试过的命令；记录完整typed命令及slot。资源因已有爆发而被自身规则跳过仍算本次尝试，不能在稍后结束时自动补领。异常导致整提案失败则无已提交记录。

实例新增`internal`且`JsonIgnore`的只读尝试列表，不持久化、不扩跨服务载荷。`RestoreWithoutOnce`与未执行Once的实例默认无记录；仅定义中存在Once不会被当作结算证据。标记只在已有admission的Detach之后、Attach/Clock.Set之前设置；最终周期只读该列表，不替换实际live实例，不更改Clock generation。Lifecycle缓存继续由原Attach/SetDeadline失效；新增标记没有伪装成周期中的refresh，保留继承寿命最终清理的ReferenceEquals契约。

`EmitPeriodic`去掉旧纯blood整函数早退，改为逐命令判断：在实际到期的sole-final，某正资源周期命令与本实例已尝试Once命令完整相等，才跳过该命令。相同数值但其它slot、没有Once尝试记录、恢复实例、尚未到期的refresh周期、长期恢复、负drain及其它周期命令不走此门。其它PeriodicHealth与End继续原公共图；不改寿命为−1，不删除carrier、条件、child、Buff或End。

附加根增加完整短正资源owner图资格：原additional duration必须为正且不大于period；PeriodicCommands须按完整有序序列等于Once中的正资源命令。其余Once必须经现有owner图递归核准非交换child；全部后代继续核Kind1、普通namespace、完整属性能力，拒绝被动生命周期、召唤阶段、临时授技/交换/次数授技、SpellHits等越界能力。未知宏或不支持后代不能因当前条件不成立而省略。条件subject/ByType/stack语义和实际判断全部保留，条件合法但不成立可沿现有`AllowSuppressed`路径完成真实无效果结果。

资格投影只用于分类，运行使用原program全部命令和原寿命；资源owner仍由现有Runtime职业检查与0..100夹限负责。已存在的准备/释放链保持：带Preparation的additional延后，在真实release的ChargeReleaseSelfEffects之后、主命中之前结算，并保留AdditionalRootsApplied防重。没有新造入包、资源账本或持久真值。

## 集中验证边界

当前仅源码与轻量静态检查；编译、source资格重核、部署和真实账号验收由后续集中批完成，不回填040/041及042/043。

- 保留2975及实际登记52421，分别早放、半蓄、满蓄、准备取消，核S40994、真实release/Action、S8034(mask1024)、准确Buff及目标HP。未登记52410不得借登记发送。
- 短+10/+20及带条件+5只在Once尝试一次；检查饱和、已有爆发、短寿命内爆发结束，避免final补领。
- 全蓄+40根保持End后续状态的真实授予、到期与移除；不能只凭资源帧宣布完整链通过。
- 纯资源、条件叶、非交换child、含End的短根以及其它并存Periodic分别确认；长期20t正恢复、负2t爆发消耗不受影响。
- 恢复但未Once、负stack变化未Once、refresh、同命令不同slot必须按尝试证据区分；本次改动不把旧blood纯短wrapper的refresh整函数跳过当作新策略，现统一只在sole-final去重，相关blood refresh列入集中边界。
- 不定期duration−2、无对应周期、非法typed参数、未知后代或交换参与者保留可定位拒绝，不按相同ID借用短主动资格。
