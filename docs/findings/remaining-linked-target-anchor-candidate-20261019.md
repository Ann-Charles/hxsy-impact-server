# Linked第三控制1：完整目标锚点relay/pull候选

2026-10-19已完成公共源码、轻检和production130统一构建发布；harness131b上[132/132b真实记录](../history/validation/remaining-pistol-blackhole-native-132-132b-20261019.md)保留左侧零输入，右侧51910有三目标伤害、两条实际拉拽与有限子根撤销。caster与主目标同点，独立中心仍未验，不能将本批归入此前node100或扩大至完整黑洞验收。原53仍为 `field_053 / unverified`，没有把第三值1升为当前客户端已确认业务语义，没有改字典、SQL或导入。旧设计与实打前说明分别保留在[设计快照](../history/snapshots/20261019/remaining-linked-target-anchor-before-implementation/remaining-linked-target-anchor-candidate-20261019.md)、[实打前快照](../history/snapshots/20261019/remaining-linked-target-anchor-before-native132b/remaining-linked-target-anchor-candidate-20261019.md)。

## 当前原值与映射依据

规范只读库为 `work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`。先核来源、87/63字段布局与字典，再按原client_id查询。全库145行非空原53中，132行为完整第三值0、1行为完整第三值1，另12行残留/未知形状继续拒绝；完整第三值1为51910→`52883$1$1`。这是来源事实，不是ID白名单。

| 来源 | 当前完整形状 |
| --- | --- |
| 父51910 | kind18、selector5、target4、shape0、mask16；说明在目标处触发黑洞、吸引周围敌人。普通伤害、3001及1082→120602/120603等原根仍按公共完整图执行。 |
| 子52883 | kind2、selector0、target4、shape0、相同mask/动作来源，四项直接伤害系数全0，唯一根52883/100%/10t。它不是target1。 |
| 根52883 | kind2、flags0x1000、period0；完整单宏7004，原值 `100,4,1,8,54580,1`。 |
| 叶54580 | 相同来源、kind2、flags0x1000、period0；完整单宏1807、参数全空。没有2077或合法独立召唤actor定义。 |

全图审计：`work/exports/18.0.1.58_21b311448cd9/remaining-professions-20261019/linked-third1-target-anchor-current.json`，SHA-256 `2b3d00506310d46f1a14aa6173eb021bb19fee2239f88cc31fbc7dab3a21c529`；脚本 `work/tmp/audit-linked-third1-current.py`。另保留全134个当前1807槽，资料覆盖不代表功能通过。库内raw_text/value_raw为空时按字典序号读取规范语义列，没有新增运行时平行静态来源。

来源指纹：Game.bin `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；packageindex `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`；C_Spell `23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`；C_Enchant `86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`。本批没有新增IDA/协议确证，不引用V15。

## 整类资格与本地候选

`CandidateLinkedTargetAnchor.Read`同时供服务端adapter和测试planner调用：完整87字段父kind2/18、target4/shape0、非零一致mask及来源指纹；完整第三值1/limit1；零伤害target4子、无额外控制/嵌套linked/charge/ground、唯一100%正有限根。完整63字段根仅允许100% mode4/friend1有限7004，完整后代仅允许零参数1807。事件、周期、条件、属性、控制、End、未知命令或来源不符均定位拒绝，不按任何样本ID分支。

7004的原mode/friend、概率、等级/时长与原图保持不变。仅该完整relay/pull能力采用显式本地策略：以**实际选中目标的非Miss effect-hit位置**作有限空间锚点，caster/lease/incarnation保持真实；受体为相对caster敌对、当前存活、已成功向该连接发送原生出生且准确incarnation的普通biology。排除玩家、源神、自有召唤、友方owner和当前魅惑目标。AOI候选注册不等于已发布可见；成功Spawn/Remove维护不可变身份集合，场景读取不会重入视图锁。

父原选目标Miss不能借旁边AoE命中建立锚点。中心取命中快照，原目标后续移动不拖动中心；提交前仍核原目标身份、存活、可见。期限使用子原根正有限时长，不新建召唤actor、资产或持久注册。受体超过126或完整应用预算超过128时明确拒绝，不静默截断。

所有7004→1807受体应用折入**同一Runtime Work及原始proposal**，保留概率/RNG消费与零伤carrier。准确参与者共同Map预约，保留同一storage reservation，rebase原提案后Install/Confirm提交；不逐怪提交，不绕过070b公共RNG/owner/储存门，不直接改坐标。预提交失败释放预约；已Install但完成未知时保留未决cut，不因期限/退出重放或伪造完成。普通third0、7004友方caster中心、1807向caster和普通area-child队列语义未变。

位移仅增加typed空间中心，继续复用公共1807的action102/speed100、停靠距离、坐标量化、碰撞与世界变化出口；既有候选数值不升级官服算法。`TryPrepareWorldEffects` 对NoMove、浮空及碰撞后同点均按受体 `continue`，一个免移动敌人不会连带失败其它pull；原目标就在中心允许有限根成立而空位移。碰撞资料缺失、非法坐标或来源失效等真实提案错误仍整次拒绝。

planner调用同一完整能力及父完整根审核后才映射可发送父输入，并记录 `LinkedAnchorPolicy`。Formula1只作静态图形状探测，实际施放仍需真实正登记、actual formula、资源和owner；不授予/借用child登记。未知第三值、不完整图保留 `UnsupportedInput`。

## 文件、检查和待验边界

11项product冻结清单 `work/tmp/remaining-linked-target-anchor-source-stable.json`；新增 `CandidateLinkedTargetAnchor.cs`、`SharedSceneLinkedTargetAnchors.cs`、`CandidateCombatEffectRuntime.TargetAnchors.cs`。共享Map文件后来有其它在途修改，保留原freeze，另存 `work/tmp/remaining-linked-target-anchor-source-integrated-observed.json`，anchor接线仍在。最初测试单文件冻结清单 `work/tmp/remaining-linked-target-anchor-tests-stable.json`保留；最新两文件清单 `work/tmp/remaining-linked-target-anchor-movement-tests-stable.json`（SHA-256 `5e156d878e9daff0b2ed9c0c12c7c5b6d49b27170f845dafc598e60611ff5f78`）包括RemainingInputs linked资格和施放Move/Spawn/Remove捕获、Six全局Move捕获，保留target-count/几何/输入行为。数量成本观察不在本批实现。

最终selected+database轻检PASS11，日志 `work/tmp/remaining-linked-target-anchor-reuse-final.log`；diff check通过。最初uv cache访问失败和第一次scoped重试原件分别为 `remaining-linked-target-anchor-reuse.log`、`remaining-linked-target-anchor-reuse-retry.log`，均保留。本批无构建、tests/native、PG业务/journal或服务操作。

最小真实验证顺序由统一发布/驱动负责人执行：

1. 复用真实双枪2971右侧账号，核51910实际正登记与资源资格；只请求父技能，不请求52883、不填资源。旧right007仅登记未输入保留，不能回填。
2. 真实native多目标布局：3个已原生出生、准确位置/HP的敌方，间距2..4；caster与原选目标明显分离。保存每个Actor/incarnation、输入前后几何、移动/HP原帧及Map共同提交。先核实实际半径8内成员，不能仅由targetCount3认定覆盖；现布局若不能区分锚点/玩家中心，明确该判据未验。
3. 分别核父伤害、旧DOT、零伤child有限Buff和每个受体位置；至少一个非中心敌方距命中锚点实际缩短，且不错误拉向caster。中心原目标空移动合法。窗口HP不能全归吸引，登记/Action/queued或committed不能单独证明移动；视觉另待人工实机。
4. 必要边界另批：范围外/友方不入组；主目标Miss不建锚点；原目标死亡/离场/替换incarnation、未发布可见、源退休及期限后不提交；单个NoMove/浮空不动但其它合法受体正常；障碍公共裁剪。保留未决Install、定位拒绝和未发送输入。

当前**源码、轻检、130发布及132b一次真实有限结果已完成**。两个非中心目标距离3.02335→1.59712，实际MoveMessage是S44113，两条action102/speed100与原生几何相符；协作消息的37551口误在历史记录明确纠正，代码使用符号常量并正确捕获44113。HP总−296438按本体170078、51910周期64692、魔弹51273周期61668分别闭合，不能全归吸引。本次52883/475与三份54580/475均自然撤销。独立caster/anchor中心、范围外/友方、取消/NoMove/异常恢复、全部魔弹、长DOT期限及视觉仍未验，不宣称官方第三值语义或完整黑洞功能通过。其余共享当前入口待总负责人统一整合，未在本次改动。
