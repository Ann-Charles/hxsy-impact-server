# 当前 Impact 公共蓄力四向量和无动作自体图

本批修复由真实火炮输入触发：52107已实际注册88，但Map在`GetRegistered`拒绝`invalid-current-skill-action`；52109在selector0非空变量门拒绝。原输入、Map stdout和回执由总目标批次保留。本文件记录源码映射和待测边界，不把注册、静态资格或构建记成战斗成功。

## 来源和完整形状

规范库为`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`，Game SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，index SHA-256 `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。已核source_tables、source_layouts、field_dictionary和source_payloads；C_Spell V.16/87列/18135行，C_Enchant V.3/63列/68084行，payload实际哈希分别与登记的`23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`、`86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`相符。按原client_id查询，未用库内自增id。

全库kind2/18、bit34有36条：mask0共10条，剑盾2共1条，双手杖8共1条，火炮32共2条，战弓512共16条，太刀1024共5条，手里剑8192共1条。它们不是同一个二键形状。原80..83分别为Variable key0..3的有序向量；只确认当前存储布局，并未将四列改成confirmed业务命名。

| 当前来源 | 原3准备动作 / 原4释放动作 | target / shape | key0 | key1 | key2 | key3 |
| --- | --- | --- | --- | --- | --- | --- |
| 52107 机工组装 | 351 / -1 | 1 / 0 | 空 | 52111 | 空 | 52112 |
| 52109 相转移雷射 | 351 / 2330 | 4 / 1 | 52146 | 54578;52147 | 54564;52152 | 54565;52153 |

52107基础52107含1999→52114炮塔及1084→51130/51393公共子图；满蓄52111含1999→52115疗愈水晶；52112是2302(52114,空,E36321)。52109普通释放52146含1082→52113；满蓄54578/52147含1082→54577昏迷20t、52117；半蓄54564含2202 +16，52152条件3103(50813)后1082→52161/60t；满蓄54565含2202 +24和2208范围+4，52153条件后→52162/60t。没有只取第一个向量值，或丢弃key0/额外根。

当前C原文和T中文数值存在差异：雷射原值+16、+24累加为+40，而T说明为半蓄50%、满蓄120%；晶体C原文6%，T说明20%。本批继续执行当前C效果/公式图的原值，不用T文本覆盖数值，不称它们为官服精确公式。T说明支持分阶段和互斥召唤的业务意图；具体阶段阈值、接收方和原值合成仍是显式本地候选。

原始审计仅作证据，运行仍使用只读Catalog：

- `work/exports/18.0.1.58_21b311448cd9/held-public-shapes-20261019/current-sources.json`，SHA-256 `3edc07273c71f962e7a5e88f0ffb93232f571d2d1de1cfd9c01d9bc3e5723c3a`。
- 同目录`layout-provenance.json`，SHA-256 `190a63ae846b66aae8ffb616d04ce370b869143be1f787afdf1ed30004359079`。

## 公共实现

`PlayerSkillChargeVariables`资格为selector0、bit34、仅keys0..3、全部非空正整数向量；主副职业及武器门继续由原入口核对。新的`TryAttachCharge`核每一根的完整Program/Gaps与kind，不为火炮ID或单个技能增加成功白名单。

本地映射为：key2在准备时长一半安装临时自体图，key3在全长时追加临时自体图；key0选择非满蓄释放根，key1选择满蓄释放根。攻击技能的kind2释放根随各实际命中目标进入原伤害/effect batch，kind1释放根在释放时对准确施法者执行一次。战弓52319和太刀52410/52421的混合kind1/2向量没有被当作纯敌方根丢弃。DirectReleaseFlag也携带stage0/key0，不能因跳过准备动画而跳过真实效果图。

自体控制图选择有值的当前阶段向量替换基础释放根，避免炮塔和水晶在同一次释放中同时召唤。若基础图含typed1999及其它Once命令，投影只去掉被替代的1999，保留其它公共命令，再执行选中的根；52107两条1084因此保留。投影保留原definition和RuntimeProgram归属，没有按ID重新拼接业务图。

临时阶段复用普通Runtime和cast scope，仅记录本次新永久实例的准确InstanceId；同scope内部替换/refresh可以接续，修改其它已有永久实例则拒绝整个detached proposal。有期限的Once子图继续原寿命/结束语义，取消、正常完成、死亡清理不能按effect ID删除别人的同名实例。失败清理仍排队重试，不删除owner或伪造提交。

释放时以公共group12当前值与admission值之差修正已资格的Area.Radius，覆盖54565范围+4；未重新计算伤害公式或另造范围常量。非法范围通过定位取消返回，不抛出未捕获的场景异常。

空/-1释放动作规范为无释放动作，再通过完整actionless self/command资格；351等准备动作仍须当前KFM中实际存在。已有`BuiltInActionEnd`和S3857出口用于结束有准备的无释放动作通道；这是复用当前已有codec的本地组合，客户端的最终表现仍待实机验证。

同时增加`IsEffectOnlySelf`完整谓词：target1、shape0、四个直接伤害系数为0且根非空，不依赖单ID或恢复属性7；Timing允许这种自体图使用完整end-only动作。52347源核炮因此可按正动作2373进入原自体effect adapter，全部根仍必须资格，零伤害不被伪装成恢复。

现代Map及旧薄宿主调用同一charge adapter。没有新增PG表、业务写入、服务启停或IDA查询。

## 明确保留的边界

- 37719属于mask0，key2/3为kind2；当前临时自体阶段不冒充敌方效果，保留`held-skill-self-stage-root-unqualified/<id>`诊断。
- 52410/52421当前准备原值1.5不满足既有整数tenths门。本批不静默取整；混合释放图已映射不代表这两条完整施放已资格。
- 52107的T说明要求半蓄炮塔、满蓄水晶；当前通用策略的不足半蓄仍选择base。这一不足半蓄边界尚待校准，不能将全部召唤阶段记为通过。
- 1/2准备时长作为半蓄阈值、半/full累加、key0/1按kind接收方分流、自体根替换及共有Once投影，均为本地候选。C表不是当前准确S端定义；未找到客户端裁定消费者不会否定服务端用途，也不证明官服算法。
- 未运行真实输入、模块回归或客户端观察。旧失败不回填为成功。

## 集中测试逐项证据

1. 保留火炮真实身份和现有专精，52107获取真实S40994准备接受；分别不足半蓄、半蓄、全蓄和直接释放输入。记录准确召唤actor/来源、仅对应一种炮塔或水晶、实际炮塔命中或晶体HP恢复；注册/动作帧不能替代这些证据。
2. 52109分别stage0、half、full：准确请求/接受/动作/根、目标HP、52113或52117、满蓄54577控制有效期；有/无50813两种状态核52161/52162条件和60t寿命。Miss与执行失败分开记。
3. 在原范围内及原范围外但full+4覆盖的位置各保留一个真实目标，观察同一满蓄cast的范围接收方和HP；普通阶段不能借full增益。不得用多个单体样本冒充AOE通过。
4. 完成与取消后核临时2202/2208/2302和准确scope均清除；计时子图按原期限/End变化；已有同名永久实例不得被接管或误删。整个图失败不得留下部分新阶段。
5. 52347 end-only真实正动作、自体120723/120745及其实际贡献；回归一个原attr7自体技能，证明没有借恢复分支造零伤害成功。
6. 直接相关的既有剑盾/法杖2/3键、战弓含多根/混合kind和一条普通keeping输入，分别留接受、效果、清理与拒绝边界。只有Ready和准确owner仍成立才进入后续输入，最后按原Committed/Confirmed释放并保留角色和业务数据。

12个server文件轻量`server:reuse:check`通过；文件清单`work/tmp/remaining-held-public-files.json`。选定文件diff检查未报空白错误。构建、部署与上述实际验收由总负责人统一记录，本模块未执行。

## 部署011后只读审计与下一源码节点

只读确认重复窗口按`ScenePlayerLease + group`归属；实际来源由当前Catalog的RawFields原ID解析Variable，期间切来源不能借旧quota。初始完整CD使用Timing资格值0..32767t并锚定首轮admission，公共shift同步其期限。当前候选没有“任意6秒最多四次”的滑动上限：当完整CD校正到5秒、四次quota已用尽时，5秒后可开新一轮。首次S16863携带的是key2短CD，完整期限须从最后一次/到期S3857或已有profile证据核对。

公共`PlayerResourcesPending`包含`pendingChargeCleanups`和`pendingCastEffectCleanups`，失败清理会阻止新动作，避免同lease下一cast覆盖旧scope。死亡普通effect移除后再按InstanceId清scope为幂等；断线准确Runtime owner被移除，同actor新lease不会继承旧quota或scope。它们均为在线场景内存状态，没有承诺跨重登持久保留CD。

审计发现清scope的时间缺口：`PrepareTransientEffectScopeRemoval`原来从`Fork.Now=lastObservedTime`执行End图，没有传当前场景时刻，晚于最近Runtime操作的正常结束、取消或清理重试可能给End子图错误的出生时刻。这是公共源码缺口，没有把它描述成已在当前火炮真实输入复现。

下一源码节点只改3个server文件：该API改为强制显式`TimeSpan now`并赋`work.Now`，charge与transient的正常/重试四处调用全部传`elapsed`。仍只移除准确InstanceId，不推进其它owner时钟，不改quota、伤害、协议、PG或账号身份。`work/tmp/remaining-scope-clock-files.json`列全部文件，三文件轻量reuse检查通过。该变更晚于运行011，未由本模块构建、部署或实测，不能回填为011已有修复。

运行011随后真实火炮010发现52107已接受但水晶召唤图被空action/birth门拒绝；公共完整idle-owned图修复及实际出生/owner恢复/寿命验收边界见`idle-owned-summon-20261019.md`。该失败与后续源码节点单独保留，不能由52109伤害成功替代。
