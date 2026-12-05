# 玩家死亡不同步及死亡后移动修复

日期：2026-10-10。用户报告“小兔子死亡后无动画、无死亡判定，仍能移动，其余操作失效”。
本批完成当前客户端死亡动作/窗口取证、服务端原生通知、死亡后移动/跳跃/攻击门控及定向验证。
运行更新和真实客户端验收独立登记，不能把自动测试当作动画已经正常。

## 已确认的问题

实际运行 `work/logs/20261010/local-server-105439-970.out.log`：12:18:17、12:19:52/53
小兔子 character2 的菜单退出因死亡/战斗/租约状态拒绝，同时12:18移动请求持续正常 ACK。
该菜单日志有合并原因，不能单条将“player dead”当作唯一证据；源码独立确认下面两处缺口：

- 共享 `IsAlive` 由 `CurrentHp>0` 决定，HP提交已产生一次死亡事件；本轮不另造死亡判定。
- `ZoneSceneRuntime.RefreshAsync` 只给死亡生物发送flags，自身只同步 HP，漏掉玩家状态与窗口。
- `ObservePlayerMovement` 只检查 NoMove，没有 `IsAlive`。跳跃会话入口也无死亡守卫。

样本 `18.0.1.58`、模块 `game.bin`、base `0x140000000`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；IDA MCP端点13336。
前置 `uv run --frozen task ida:check` 成功，各查询校验模块和完整哈希。
原始证据 `work/exports/18.0.1.58_21b311448cd9/player-death-20261010/`。

确认链：`1403C7760 -> 1403491B0 -> 140471E20` 的flags mask1起死亡动作；玩家专用getter
`1404E64B0` 选201/202。玩家UI另由 `S22629 -> 14116D550 -> secondary+112 14041F640
-> own virtual160 1403C5470 -> ReviveMenuUI1001` 进入。完整当前布局、注册与reader地址见
[玩家死亡协议](../../snapshots/20261016/protocols/player-death-state.18.0.1.58.md)。本批没有采用 V15 协议或旧版资料。

查询 r1/r2/r4/r10等保存完整关键函数且带END；r6/r7/r9是明确地址区间的指令扫描及选择窗口，
只用于找调用者，不宣称全客户端扫描。r11/r12按primary/仅call查找未找到目标，r13按secondary
仅call仍包含无关消费者；r15加入tail-jmp后才定位到正确14116D550，不能使用14119B5C0作为死亡handler。
r17..r21补全真实descriptor/factory、动态编号写入和reader。无MCP报错或服务器输出截断；终端摘要
截断时读取归档content正文，非用截断文本作结论。

## 实现范围

- `SharedSceneInstance.cs`：最新actor快照携带当前 `SceneDeathEvent`，保留实际killer，正HP清事件；
  死亡后来源位置报告拒绝。该窄移动区域已获总负责人明确临时授权，不接管其它AI/巡逻。
- `PlayerDeathPackets.cs`：新增已取证S22629，13B body含编号；普通本地byte0/word0不抑制窗口。
- `ZonePlayerDeathRuntime.cs` 与 `ZoneSceneRuntime.cs`：致死结果后Stop、完整flags、玩家死亡通知；
  保留ready其它位；自身准确租约、一次通知、新死者视图、替换登录隔离；无玩家尸体删除。
- `ZoneSession.cs`：传入当前ready flags；死亡后跳跃报告/动作拒绝；普攻取消仍允许，其余攻击和技能
  在属性重建前拒绝dead source。技能拒绝沿用S40994失败形式，不能换成通用1978。
- `ActorStatePackets.cs`：公共已确认mask1常量；未改编号或其它消息布局。

定向测试还暴露一个消费顺序缺口：技能入口先做装备属性重建，再判断来源死亡。隔离测试中共享HP0
与持久化活体Profile不一致时重建会恢复HP并起技能。现先对权威source做早退，避免一次死者请求触发
任何属性重建；这不是把测试不一致当作实际用户数据库已损坏的证据。

## 定向验证

私有runner `work/tmp/player-death-20261010/PlayerDeath.csproj`；独立构建输出前缀
`work/build/player-death-20261010`。最终 `build-r5.log`：0warning、0error；`test-r5.log` exit0：

- `PlayerDeathRuntimeTests`：真实加密TCP致死自动攻击，HP0一次持久化回调、death/killer、
  HP/result/Stop/flags/UI顺序；无其它玩家外观时不广播；重复/迟到视图及新旧租约边界。
- 同组真实 `ZoneSession`：活体跳跃基线，死者保留01000000并添加mask1；权威坐标ACK/Stop；
  地面跳跃本可成功的时机仍因死亡拒绝；普攻/技能无动作、耐久、Fury或HP变更。规范资料库哈希不变。
- `ZoneSceneRuntimeTests`：既有生物死亡/清理、晚视图、自己uint.MaxValue HP差分、显式HP重置清flag。
- `ZoneAutomaticCombatRuntimeTests`：既有致命前普通切片、独立视图、busy事务失败/重试。
- `SceneMovementControlTests`：原有2055 NoMove重叠/到期/租约、原生ACK/Stop和怪物暂停行为。

初轮断言误将怪物自己返回AI的Stop纳入玩家顺序、活体跳跃未带前置高度报告，已修正fixture；
r4暴露上述技能先重建缺口，r5修复后全部定向通过。没有启动全量check或全量服务端测试。

## 待集成与实机

需总负责人登记新 `PlayerDeathRuntimeTests` 公共入口并统一运行更新。当前运行旧DLL仍无本批修复。
本模块未直接重启、修改真实角色HP、写真实业务库或提交/推送。
实机验证：小兔子受致死伤害后停止移动、出现原生倒地与复活菜单；重复输入不再次起技能；
HP0角色重登仍显示死亡状态。复活请求/地点/费用和死亡Buff清理不属于本批已实现范围。

## 后续运行登记（2026-10-10 12:55）

新公共测试入口已登记，根4组相关定向通过。本批已纳入PID51960的独立运行快照，
四端口与DLL身份核查通过，业务库schema12及原有数据保持；详见
[任务、成长与死亡运行更新](../quests/task-growth-death-runtime-integration-20261010.md)。
上述“旧DLL”描述保留原交付时点；本批源码冻结已解除。
该快照当时仅含死亡修复；后续[复活与死亡重登](../../snapshots/20261016/protocols/player-revive.18.0.1.58.md)已完成普通附近子链，
验证与新运行快照单独记录，保留12:55历史时点。
按用户最新规则直接解决相关问题并记录，只做模块及受影响链路定向验证，不发送例行聊天交接或运行全量。
