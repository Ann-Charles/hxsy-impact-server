# 法书环绕、固定图腾和睡眠原子交接（CUT6源码）

## 来源及候选边界

当前资料与样本身份沿[设计稿](../../../findings/book-shape11-fixed-emitter-design-20261018.md)、[CUT5记录](book-sleep-source-transition-cut5-20261018.md)。本次未新增V15参考，没有另建运行资料副本、业务DB夹具或假账号。C表原42/47..52依旧保持ordinal及其当前表现消费者证据；服务器轨迹、碰撞及命中规则是明确本地候选，不能称官服算法。

52015当前原53关联52868；父1070固定39762/count1/目标处/60t。39762原模板150级、Type4/category6、AI10020零速度/无动作，birth120558及120569。52868为target4/shape11、隐藏weapon mask0、无actor action、明确投射表现，原42=4/50=1/51=8，extent3、root60t。隐藏子技能仍由完整父原53及准确Formula选择资格进入，没有单独授予或按ID放行。1081的原参与者交换保留，伤害/移速叠层仍从真实根产生。

公共准入同时检查完整父固定发射体、子根/所有modifier descendants及显式一致寿命。几何候选为半径1.5/4.5/7.5/10.5的4颗orb、6秒8圈/0.75秒一圈；原速度8仅保留native表现输入。连续圆弧按圈拆段、实际当帧目标位置和body radius确定最早接触；每orb/lap/准确incarnation最多一次，且成功commit后才记整周期间隔。先按最大圈半径+orb radius+实际目标body做空间过滤，超过有界接触容量返回诊断，不能取前128个actor冒充几何选择。7014保持真实line消费者，环绕不冒充line或一次圆爆。

## 共同提案、固定发射体与退场

每个接触先发现source/target及2075来源闭包，复用TryReserveMapAction；忙时保留接触且不创建随机提案。准确预约内只创建一次伤害、保护及根提案，ReserveStorage保留原RNG、HealthResolution.After和owner基线。奖励忙时只Inspect/rebase原提案，不Install、不重抽或改目标；完整奖励预约后原公共TryCommitCombatEffects/HP/属性/通知出口Install并ConfirmCompletion。未安装cut随6秒、死亡、退出或实际基础cache替换Abort释放；Install后未知结果保留未决根，不能当预提交失败删除。

1070本类建立内部FixedEffectEmitter正式来源：准确原玩家lease、runtime、effect/instance、基础cache与有限期限。emitter自身仍是范围caster，阵营经准确存活owner投影；不伪装宠物、不生成普通AI/攻击者、不将150降级。完整birth图仅接已注册的范围child/拉拽及严格1092全零自退。未知模板/动作/命令继续拒绝。

固定birth根安装单独使用实际BornAt作为clock origin，runtime观察时间仍为当前now。每秒120558→120559沿原1807公共位移；6秒120569→120570实际1092沿临时生物无奖励HP归零/退场。到期不再执行晚到拉拽，允许准确自退child在自然期限兜底前完成；owner退出/死亡/cache替换也撤其后续工作。普通1070及已有script birth时基保持各自契约。

## CUT5真实睡眠碰撞与修复

原件 `work/logs/20261018/six-book-emitter-cut5-001/` 由root保留；准确Map stderr为 `work/logs/20261017/services/map/54026763cd124263b3ef502ce364607e/stderr.log`。03:51:50原普通51203与eventProjection51203共享native身份，观察连接因BuffDisplayLifecycle冲突退出。原target3221226314/incarnation a7265dcfdd6540279d22312c21fb13a3；普通instance038d4243bc2e48a19d95f71fa56116d9，投影bf5b452b891a4cf3844df214364a9ea3，真实caster3221226318/c5ce44e3fd87411e87aeefd40a76b7b3。

具体断口是投影先以group203/priority2/level88注册，原sleep清理的7002按既有语义传literal level1创建51280，受本次高等级投影冲突而被拒；ApplyChild未将该已知拒绝升级为未知图错误。缺失免疫后下一pulse可重新加入普通sleep。没有压低/忽略native碰撞门，也没有把7002统一改成继承88级。

0x40现在额外要求完整有限mode1/100% End及同组高priority空marker。交接只暂detach本次准确projection的生命周期索引，保留其贡献与clock；精确移除原formal父guid并执行原End，验证实际remove及marker新增/刷新transition和最终存在，再attach同一projection。任何身份/transition/End不完整整Work拒绝。最终只有一个51203投影及真实51280，后续普通sleep按51280优先级拒绝；源投影自身属性与期限没有被偷删或改名。

`work/tmp/book-sleep-handoff-values/` 只读取规范Catalog，并使用上述实际collision GUID/instance快照做Lifecycle值检查：原88投影阻止End1可重现；交接后原父消失、同guid投影保留、51280新增、下一sleep拒绝。无Runtime、Scene、假actor、协议、真实角色或业务写；这不替代自然20%触发及真实S17501/删除通知验收。root同批owned effect journal保持真实pet Source，并捕获准确SummonOwner提供原生结果出口，另由root复测。

## 检查和待真实验收

独立输出 `work/build/book-orbit-emitter006/`；Map、ClientData工具与独立纯值项目必要编译均0警告0错误。几何probe引用实际生产Core，覆盖1500个有界连续对采样cut、切线/跨0角、慢帧8圈及准确pending/去重。当前只读六职业报告 `work/exports/20261018/six-profession-capabilities-orbit006.json` 显示52015完整OrbitCandidate、39762准确150/AI10020/无Attacker/Actions0，120558/120569/120570及父/子root闭包无gap。只证明资料、编译与值层，不能作为技能玩法通过。

修改文件清单 `work/tmp/book-orbit-emitter-cut6-files.txt` 包含root同批owned journal/publisher三小hunk。未写默认构建、未启停或运行真实角色，未运行根tests/全套。待root正常发布后先重放52007：准确pet的120574正HP原生结果、sleep撤销→51280、重复pulse期间无collision；再52015：准确39762出生/原级别、真实52868持续HP/各orb去重、2051/2202六层、每秒15m拉拽、1092/自然截止、owner退出/重置和预约延迟。native环绕表现与本地时基吻合度另列实机边界。

26个选定生产文件reuse PASS、定向diff check PASS。Task初次被全局uv cache权限拒绝，指定work cache后又被全局TEMP环境锁拒绝；原失败保留，最终直接用项目`.venv/Scripts/python.exe`执行同一`check_server_reuse.py --files`通过，没有改检查规则或扩大范围。字段未新增confirmed命名，故未运行全库字段检查。
