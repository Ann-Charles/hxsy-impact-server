# 四职业协议模拟器冷却接收时钟修复（2026-10-17）

本批只修测试模拟器的公共Role冷却观察/等待，不修改服务端冷却、施法资格、技能或资源算法。源码和最小独立入口已完成，统一必要测试构建为0警告0错误，独立冷却focused执行exit0，原包、共享组、时钟边界及连接隔离断言全部通过。旧批次处理后，角色2942的原生重跑也已通过五次正常Fill及后续爆发/保持主场景；原角色2939的拒绝保留为失败。

## 原失败与当前依据

角色2939本轮[原始帧](../../../work/logs/20261017/whip-native-142320/frames.json)记录52987首次S40994接纳时间为本地22:23:44.962328，第二次为22:23:46.4787481且接纳位为0，相隔1.5164201秒。服务端据正常Cooldown拒绝第二次Fill；该次测试没有完成后续爆发主场景，不能把失败视为121034已通过或把拒绝改成正例。

此前`WaitNativeProbeCooldown`在发包前记起点。首请求遇到冷目录处理，服务端实际接纳晚于该起点；第二次输入虽然满足发包时刻推算的间隔，距真实接纳仍不足当前2秒冷却。客户端模拟器不能用冷目录等待时间消耗尚未开始的冷却。

当前[132156资料原件](../../../work/logs/20261017/whip-native-132156/setup.json)保留C_Spell V.16源码SHA256 `23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`：52987原38为20、原75为52551；52988分别50和52552。样本game为`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，index为`f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。原38回退与原75共享键沿用现有测试解释，不冒充新的官服公式确认。

原失败准确S40994接纳包为`22A0FBCE00000000000000000100`，拒绝包为`22A0FBCE00000000000000000000`。当前[S3857生产器](../../../src/server/Shared/Impact.Gameplay.Core/Protocol/SkillCooldownPackets.cs)输出18字节：2/4及10/12偏移的四个WORD均为1；DWORD剩余tenths在6，DWORD技能ID在14。零值是明确清除，不能继续保留旧raw回退期限。

## 公共观察与生命周期

[Cooldowns测试partial](../../../tests/Impact.Server.Tests/FiveServiceLiveProtocolTests.Cooldowns.cs)由公共`EnterZone`在职业专用`onZoneOpened`之前安装同步接收路径观察，不依赖双刀自己的HP/Buff监听。每个当前C_Spell别名从同一规范Catalog读原75，共享非零组键；原75为空/0时使用自身技能ID，无技能ID白名单。

S40994必须为当前14字节，只有接纳位置非零才按接收时刻建立原38回退，准备型另计该包的准备tenths。S3857按上述准确布局读取实际剩余，以该包接收时刻替换同组期限，包括正值缩短、延长或0清除。保留100ms现有安全余量。拒绝不会开始/清除冷却；未映射的已识别包保存可定位故障，由下一严格等待明确抛出，不默默回退。

等待读取最新期限，在已知到期或状态变化signal后重新计算，单次定时不超过30秒；没有盲目固定sleep、Cooldown后自动重试或放松严格接纳/伤害断言。`EnterZone`、`DisconnectZone`、正常`ReturnToSelection`与`Close`均Dispose/reset观察器；状态绑定具体连接引用，旧连接迟到回调不能污染新Zone，已退出连接上的等待明确失效。

[Whip帧选择](../../../tests/Impact.Server.Tests/FiveServiceLiveProtocolTests.Whip.cs)同时保留S3857原始证据。原来位于DualBlade partial的发包前时间字典/等待方法已移除，各职业调用复用同一公共入口。

## 无数据库最小验收入口

[Program](../../../tests/Impact.Server.Tests/Program.cs)注册`--native-cooldown-observer-repro`，仅执行同一tracker的原包/时钟测试。不求值实时Catalog的Lazy、不打开SQLite/PG或网络，不等待真实多秒技能CD。局部测试夹具固定上述当前原值和原包，不能成为运行资料或替代真实协议证据。

可控时钟与短异步握手覆盖：

- 发包在0、真实接纳在5000ms，当前52987两秒冷却及100ms余量必须到7100ms才释放；同组52551输入共同等待，52552组独立。
- 准确18字节S3857将期限缩短或延长，等待被signal唤醒并以实际剩余重算，旧raw到期不能绕过新正值；0清除仍覆盖回退。
- 原拒绝包不建立新期限；换Zone和Close使旧等待失效，旧连接接纳/冷却回调不能留状态；畸形已识别向量明确失败。

快速时钟只替换时间/定时器，接纳解析、共享组、期限替换、等待和退出门与真实Role完全复用。两秒真实超时仅用于发现卡死的测试等待，不替代技能冷却。

## 实际构建与定向执行

2026-10-17 22:39完成的[统一必要测试构建](../../../work/tmp/four-profession-final-cooldown-event-test-build-fixed.log)为0警告0错误，使用独立`four-profession-final-cooldown-wire`构建目录。此前[首次构建失败](../../../work/tmp/four-profession-final-cooldown-event-test-build.log)保留原件：安全门代码的GetGuid API编译错误由总负责人改为GetFieldValue后重新构建；该错误与本批冷却逻辑无关，不改称首次即构建通过。

实际执行`--native-cooldown-observer-repro`取得[完整日志](../../../work/tmp/four-profession-final-native-cooldown-repro.log)和exit0。日志确认当前52987/共享52551、延迟接纳/准确到期、拒绝不建CD、实际缩短/延长/0清除、旧Zone与Close隔离，以及畸形向量拒绝均通过。该入口没有连接数据库、服务或等待真实技能时长；没有运行全量测试或将原生失败自动重试为成功。

## 更新后原生重跑

修复后[144214血能准备原件](../../../work/logs/20261017/whip-native-144214/blood-preparation.json)记录角色2942五次52987准确接纳，均无Rejected/Failure/Cancellation、各一次动作，血能0→5。本次没有出现原批次第二Fill的Cooldown拒绝，后续[主回执](../../../work/logs/20261017/whip-native-144214/receipts.json)中52554和52989也均准确接纳、无失败/取消。

52554窗口血5→3、Forms0→128；两请求间自然周期扣到2血，再进入52989并耗尽到0。本人121034在52554后1403.0055ms以SourceKey449新增，52989后3004.6016ms以同449移除，End121103随后准确新增/到期。完整分项与候选/UI边界见[自体附加验收](../implementation/combat/self-spell-hit-attribute-source-20261017.md#修复后原生新增与清理)，不能把这批写成旧批3→0或用总HP代替准确效果来源。

[驱动结果](../../../work/tmp/four-profession-final-self-native-fixed-results.json)为exit0、严格NO_REPEAT=1；[控制台](../../../work/tmp/four-profession-final-self-native-fixed-driver.log)和[独立原帧核对](../../../work/tmp/four-profession-final-self-native-audit.json)记录真实释放及准确前缀rg56ad9de4c647清理1账号/1角色。上述原生补跑验证本次正常接纳等待和玩法链，S3857全部期限调整/旧连接反例仍以无数据库focused为各自证据，不冒称在现场逐一强制。

## 边界

没有S3857时仍使用本次真实接纳后的raw38/准备时长回退；普通S16863动作包中的实际CD暂未作为本观察器输入。若某场景把实际冷却提高到超过该回退，应另取得当前修正依据和原包再扩展观察，不能因本次首请求冷目录延迟就改生产冷却。本稿确认构建、所列离线定向结果及144214正常原生补跑；其它时序/数值/图形客户端场景不由本例推定通过。
