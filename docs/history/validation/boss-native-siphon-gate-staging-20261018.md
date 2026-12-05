# Boss吸收验收硬门与C11未发布记录 2026-10-18

本记录保留C11暂停阶段，区分必要构建、纯机制最小验证与实际发布。该阶段运行仍为C10五服务，C11从未部署；不得用当时默认构建输出的F29A Core冒充当时运行中的AA80 Core。随后已正常发布[C12](../deployments/ten-profession-native012-20261018.md)，具体运行身份以该发布记录为准。

`TwoBossTeams`现从当前完整怪物profile发现实际命中吸收要求；未知路径在账号入场前拒绝。所有Boss均必须显式传当前Map stdout，捕获操作前EOF后的固定字节；没有吸收要求只免相应数值证明，不免实际clock观察。阶段观测后、贡献和并行轮换之前，在同一场原300秒余额内等待准确吸收提交与受害者本人原生正伤害、负HP证据，缺失则Incomplete。最终战斗门再次核对该证据。

每队保存不同文件名的`map-append-team-A/B.raw.log`，元数据和SHA使用同一固定窗口，不以可变全日志hash冒充。区间是从首个角色入场前开始的整批累计窗口，故B文件包含此前A的字节；不是独立的各队时间窗口，输出`MapCaptureScope`明确声明。所有已入场角色、准确原宠和Boss均加入本批clock-fault范围；正常健康检查和最终战斗门发现范围内故障即停止依赖工作。无Map捕获在入场前失败，不能称零故障。每轮`HpAfter`立即物化，防止后续轮次和恢复修改旧摘要；旧C10懒枚举原件保留，不回写。

最后一队全部角色正常Close/Confirmed之后、写`complete.json`之前再次检查Ready与累计scope clock fault；即使故障出现在最后Boss死亡或释放期间，也不能生成通过文件。该终态捕获无论检查是否抛错，均在finally保存`map-append-batch-final.raw.log`和`batch-final-map-health.json`，不为检查而中断任何角色的正常释放。

必要的tests006-fixed、007、008编译均为0错误/0警告，不运行全套。006最小用例因测试随机provider在`Draw(1)`返回1而准确失败；007正吸收已经提交，但致死用例把普通AI归巢满HP混作吸收，仍失败。008修正仅测试的随机域和归巢分账后，指定`--monster-siphon-actual-hit-repro`退出0：实际伤害100、预算5、受害者1000→900、来源60→65；致死5→0无吸收事件，普通归巢`ReturnCompletions=1`、来源正常恢复100。非内存受害者整体拒绝、换代lease与重复dispatch断言同时完成。没有账号、PG/schema或业务夹具操作；这些不是Boss实战结果。

原件为`work/tmp/ten-profession-native011-harness006-fixed-build.log`、`...harness007-build.log`、`...harness008-build.log`及相应`monster-siphon-cut11-wire006/007/008-repro.log`。三份构建输出分别冻结在`work/build/ten-profession-cut11-wire006/007/008`；008测试SHA为`64E4CC9762221D4CC7028CFD5A037D45E922ACBED55704FA3DC5ED7DD4EC2A51`，Core为`F29A14114835AA9CB0A10121560509FD168596743C53A6191BD91AC4C8F4A129`。

C10 AB43460独审随后发现B2自然死亡前的2960效果clock fault，原因`periodic-health-biology-effect-sources-unqualified`，准确原日志bytes `[8115676,8117029)`。因此虽六场自然Boss死亡/贡献证据保留，两轮稳定性仍有真实故障，C11发布与依赖live已停止。后续须按公共来源/生命周期机制定位、必要增量构建并正常发布，再重新取得实战和稳定性证据；不能靠五服务Ready或原批次`Passed`覆盖该故障。

B1原帧还存在不同观察者数值不同的Boss正HP；现不能按邻近伤害独占归为技能治疗，也不能只依据发布器源码回填成某条S45144纠正。为下批定位，公共`CommitHealth`新增只读的biology正恢复完成日志，记录实际actor/incarnation、前后HP、最大值、调用来源、共同时间、AI阶段/归巢计数和既有health step。共同发布器另在确实发送正HP之后记录`biology hp publication correction`或`biology hp snapshot advance`，分别保留准确观察者、原sent基线、delta、effect序号/原before或最终snapshotHP及版本/共同时间。它们不写HP、不创建恢复、不改变发送内容或客户端协议。此新增诊断后由C12实际发布；C10原件仍保留未唯一归因边界。

## C12反射失败后的观察门补充

C12反射002已实际接纳51404并记录一次准确51370反射HP-335；随后同source481的持续carrier与一次性回血事件投影发生native槽碰撞，Map在stderr关闭2962观察者。三段专项未通过、未收到准确原source删除，两人最终同代Confirmed释放且Road不变。stdout没有该异常不表示无故障，五服务Ready也不抵消这个场景失败。

后续C13 tests011已统一0错误/0警告编译的Boss公共捕获同时绑定明确stdout及其同目录`stderr.log`，两个文件各自记录原始起止byte/SHA；每条诊断还携带LogPath，避免相同offset混淆。每次Refresh即使stdout没有新字节也读取stderr；保存后缀`.stderr`使用同一固定捕获、不再次读取。`ScopedMapFaults`分别保留clock、observer failed和native identity collision原文，均阻止本场等待/最终完成。它是异常监测修复，不会把C12已失败专项改写成通过。
