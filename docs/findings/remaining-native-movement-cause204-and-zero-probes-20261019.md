# C204 普通移动取消原因与独立零方向验证入口

## 原始事实与因果

原件为 `work/logs/20261019/cde-boss-C-45903-repeat2-204/`，独立派生证据为 `work/tmp/c204-movement-cancellation-derived.json`，生成脚本 `work/tmp/audit-c204-movement-cancellation.ps1`。原件哈希保存在派生文件；未修改原始日志、角色、业务数据或既有战斗结论。

2974 的原始 52301（三重矢）为当前实际注册值 88、TargetMode4、15t 的 held-full-key-up 输入，目标 `0xC000036B`。原始请求后 18.5155ms，自己的 S40994 接纳 15t 准备；该准备后 2.1962ms，既有已证明机制的真实圆形预警躲避开始。自己的 S65238 确认位置由 `(460.5625,648.5)` 到 `(457.51923,650.7961)`，HP 均为 31135/40143。原请求后 172.7507ms 收到 S63186 取消，1750.0002ms 才发送原输入的实际松键，2702.8136ms 才出现目标最终 HP0 所对应的最后负 HP 包。该原请求没有 action 和直接伤害结果，实际取消一次；后面的观察中断对应自然死亡后的既有取消令牌，不能当作先前取消原因。

实际 Map append 第 239 行（全 Map 原定位行1601）保持原文：`skill=52301, cast=42, source=0x00000B9E, target=0xC000036B, reason=skill-cancellation-cause-unclassified`。现 `ObservePlayerMovement` 在真实位置变化时已有保持型及尚未启动 action 的取消调用，原先均未传 optional reason；`CancelPlayerTargetSkill` 在没有控制阻塞原因时落到 unclassified。现有证据足以定位合法移动触发的诊断分类缺口，没有支持共享时钟或 scene observer 故障的因果证据。仍不能声称 C204 全窗没有诊断，也不把原失败改写成目标死亡或新原因已经实测。

## 最小公共修复

只修改 `src/server/Shared/Impact.Gameplay.Core/Domain/SharedSceneInstance.cs` 的同一个普通移动入口两处现有调用：保持型传 `skill-keeping-interrupted-by-native-movement`，尚未启动 action 的准备型传 `skill-preparation-interrupted-by-native-movement`。没有改变原条件、调用顺序、位置、准备时间、取消包、HP 或事务边界，不添加技能/职业成功例外。强制位移已有的 `skill-interrupted-by-forced-movement` 保持其独立含义。

产品在本次区域修改前 SHA 为 `5396114FD05F5E7741B1AD5F855B1A44BB8CF16CAC0C2E0968ADE1543159B9BD`，修改后为 `9F036DE3F69BA1840750CF68E7F22D5B6A217E52EC6F03E49A403A58E30CCA7C`。完整前像由两处精确反替换复原并核对前述原 SHA，保存在 `work/tmp/remaining-native-movement-cause-204-preimage.cs`；独立 diff 为 `work/tmp/remaining-native-movement-cause-204-product.diff`，只有两行诊断参数改动，不将当前分支全部已有改动归于本修复。

## 两个独立真实账号验证入口

实现位于 `tests/Impact.Server.Tests/FiveServiceLiveProtocolTests.EidolonZeroDirection.cs`，以两个明确 CLI 和 Task 登记，默认 Boss/普通流程不进入它们。两次各自接纳保留的 2974，核对准确下一 owner epoch，正常关闭并等待该代真实 Confirmed 释放，不创建或删除账号、角色、库存或进度。固定原身份/原宠是此故障的有限复现范围，产品没有对应 ID 特例。

| 独立范围 | CLI / Task | 必要环境与端点 |
| --- | --- | --- |
| 源神原始零方向线 | `--live-eidolon-zero-direction` / `server:eidolon:zero:wire` | 全新 `HXSY_EIDOLON_ZERO_EVIDENCE`；有限 `HXSY_EIDOLON_ZERO_X=458.5`、`HXSY_EIDOLON_ZERO_Y=650.75` |
| 准备期普通移动取消 | `--live-movement-preparation-cancellation` / `server:combat:movement-cancel:wire` | 另一个全新 `HXSY_MOVEMENT_CANCEL_EVIDENCE`；有限 `HXSY_MOVEMENT_CANCEL_X=459.5`、`HXSY_MOVEMENT_CANCEL_Y=650.75` |

两者均要求 `HXSY_BOSS_MAP_LOG` 指向当前真实 Map stdout，复用已有 `BossMapLogCapture` 同时保存对应 stderr 和固定 byte 区间。无真实日志时拒绝，不用 native S63186 的无类型字段臆造取消原因。

零方向入口先以既有普通 Move/own ACK 到达合法点，之后才正常 C13189 召唤一次既有 slot0/Partner5。实际 S62569/slot状态及原宠 S36124 绑定准确源，使用真实防御姿态和现有 command mode0 关闭自动动作，等待原生 greeting 完整结束，再通过既有公共 GM47941 出生一个静止且 HP 正常的练习木桩。两次 S36124 的原始 float 出生坐标必须逐 bit 一致；之后不再移动 owner/source/target、不重生宠、不换源。真实攻击姿态后只发送一次现有 operation101/mode2 手动请求，经过正常 owned dispatcher，要求该新 S47988 的 Aim float 与两个原始出生位置逐 bit 一致。分别记录出生同 bit、无中间移动、新 action Aim 三项，不虚构线包没有的 raw Origin 字段。

随后完整观察当前 54010 的原始双 hit224/1199.3349ms 和 End2333.3361ms 加有限发布余量，要求原宠、原目标、原技能的直接正伤与目标负 HP 闭合，无其它来源伤害或该源 deferred/aborted 诊断。原几何修复仍是公共本地候选边界：合法 width/range 的精确零向量仅允许覆盖原点的 center/body，不制造方向、不扩大圆、不加 EPS。此次验证不是自然自动选择贡献、Boss18胜场、图形表现或官服公式确认；189 的 cast65 原失败及 200/202 没有精确零方向例子的结论保持原样。

取消入口是另一独立接纳，不召唤宠或共享上场目标/窗口。读取当前 52301 原生注册和 held 输入形态，现行模型 hit/End/cast gate 完整资格成立后，出生另一个实际练习目标，只发一次 key-down。收到真实正准备后立即发一次合法普通 CMove，要求自己的真实 ACK 到达碰撞合格的不同点，且取消在原准备期内发生；之后仅关闭原已发送输入的 key-up，不重发技能/移动。继续观察原准备、hit、End、gate 完整窗口，要求没有该原请求 action/result、目标 HP 不变且仍存活，并在这次真实 Map append 精确 source/target/skill 的唯一 cast 诊断中核对新的 preparation cause。失败即保留失败，不等待重试来替代原请求。

候选点依据为 C204 最后实际自己的 S65238 `(457.51923,650.7961)`。只读当前 Catalog 碰撞检查表明该点到 A、A到B、该点到B、B到A 四段，终点均 wire 合法且不阻塞，`ClipMove` 均完整到达且 Blocked=false；证据 `work/tmp/zero-cancel2974-collision-candidates-derived.json`。没有据此声称当前 PG 保存位置；新接纳会从当前实际 native 起点重核碰撞和真实 ACK，失败不传送或放宽门。

## 冻结与验收边界

`work/tmp/remaining-zero-cancel-204-source-freeze.json` 分开列出产品与测试/Program/Task 的完整 SHA；测试源 SHA 为 `46B0B157B1114180D956439BFD2BEA9B42ABA4006307586A324B6EFCE13F5DCF`。`work/tmp/remaining-zero-cancel-source-static-check.json` 仅完成 UTF8、冲突标记、空白和 SDK Roslyn 语法解析，Issues为空，没有语义构建或运行通过含义。本处理者没有构建、发包、操作 PG 或启停服务；统一产品220/测试h221及随后222/223的实际结果由总负责人串行执行后另记。

薄 wrapper `work/tmp/run-zero-cancel2974-node220-h221.draft.ps1` 仅做过 PowerShell 语法解析，尚未执行。它明确读取220发布fleet与h221构建证明，核对五服务 host/Core 文件、准确 PID/创建时间及测试 DLL/source pin，并从调用前保留完整 Map stdout/stderr byte append。建议分别 `-Case ZeroDirection -Batch 222 -X 458.5 -Y 650.75` 和 `-Case MovementCancel -Batch 223 -X 459.5 -Y 650.75`，使用不同新目录。wrapper 的文件/process pin与原件捕获不是额外玩法/当前 live health 验收，不能用它取代实际回包、HP、诊断和释放审阅。
