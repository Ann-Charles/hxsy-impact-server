# 菜单退出倒计时与返回选人链（2026-10-09）

状态：当前 Impact 的 C25499 准备、S41293 开始倒计时、C45423/S23117 取消与 C80 到期确认已映射；宿主整合及最终五组定向验证已通过，包含正常菜单停发送和同 World gate 内的精确旧会话清理/返回。当前返回链为 final确认后，在准确原 World 发 S23181 清场前导，再发 S60647 列表/完成。总负责人已于2026-10-10 00:12:50更新运行副本，PID41952，精确DLL SHA-256为 `9e773ca3e09c5df5bce08f85e5d837bda2a0d719202d54ff032236a50cc8bd52`；用户于同日00:26直接反馈“验收无问题”，本轮切换角色返回选人及重入链登记为用户实机验收通过。依据文末部署快照与用户反馈记录，旧立即退出或追加前九组PASS仍保留各自历史范围。

## 样本、方式与证据范围

| 项目 | 当前证据 |
| --- | --- |
| 版本 / 模块 | Impact `18.0.1.58 / game.bin` |
| 完整 SHA-256 | `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| image base | `0x140000000`；本文地址为VA，RVA=VA−image base |
| MCP | 分析前 `uv run --frozen task ida:check`；实际端点 `http://127.0.0.1:13336/mcp` 核对模块、哈希与基址 |
| 初批原始目录 | `work/exports/18.0.1.58_21b311448cd9/session-exit-rmi-20261009/` |
| 本次纠正目录 | `work/exports/18.0.1.58_21b311448cd9/session-exit-return-ui-20261009/` |

未把 V15 消息号、字段布局或枚举移作当前证据；所有新结论来自当前 MCP 与规范资料库。

## 已确认：初次点击是准备，倒计时结束另有确认

Zone ordinal29 / C25499，注册 `14114C027`，factory `1410C6F80`，sender `14038DF80`，writer `140388620`，正文 u32/u8/u32 共9字节。菜单 `140610BE0` 与 `140611410` 均发送 `(selfData DWORD+152,1,FFFFFFFF)`，本地目的标志 `141F5DFBA` 分别为0/1。sender 设置 actor 退出等待位，而非证明服务端最终退出成功。

fresh `1406104A0` 注册按钮点击直接调用 `140610BE0`，证明该 C25499 在点击时发送；没有等待倒计时结束。S41293 / Zone ordinal472，经 `14116D880 → primary slot288/140412C20 → OptionMenu event166 → LogoutWnd event166/1001`，启动 deadline=now+11.0。

`140610930` 每帧以 float 剩余时间判断到期，显示 int(remaining)；到浮点0才经 `14038FBC0` 发 **C80 / Zone ordinal34**。其 bool 经 `1403885E8 → 141022E40` 写成 U16。false对应菜单退出，true对应频道转换；不能误写成单字节或“显示0即完成”。S41293 正文只有U16，业务回调忽略该字段，本地写0保留候选标记。

取消 sender `14038DD80` 发送 **C45423 / Zone ordinal33**，空正文。**S23117 / Zone ordinal471** 通过 `14116D850 → primary slot280/140412B90` 清 actor 等待位、隐藏 LogoutWnd。当前 tick 检查 actor 状态并取消，规范文本297“进入战斗，无法登出”进一步提供当前业务依据。原生移动到此状态/取消的完整调用链未闭合。

OptionMenu `140470C90` 清某些排队动作/运动状态，尚未确认坐下动作ID。立即按钮 `140610BC0 → 14038DE70` 与 S5945 强制到期分支受 capability145 控制，不能当作上述正常确认链；本轮未启用或实现这些分支。

## 已确认：角色列表不负责完整清场

S60647 / World ordinal60 的正确消费者为 `14119B5C0 → primary slot112 → 140418DF0`，reader `141192620`。stage0 清所选状态并重建列表；stage2 处理能力、角色界面或 flag1 登录界面。初批曾写“stage2清原Zone”，本次更正：这里清的是 **manager+16 的 Login连接**；实际 Zone 为 manager+8。

连接身份由 fresh `14107DFF0`（Login+16）、`14107E1D0`（World+0）、`14107E3D0`（Zone+8）及对应清理 helper `14107DF40/14107DF90`核对。primary World UI `1414C4BD0` 的构造/安装链已查实际写入位置，没有发现可支持“入场后换了消费者”的证据。

**S23181 / World ordinal95** 注册 `141197F99`，factory `1411849D0`，reader `141190670`读取 u16/u32/u16/u16/u16；dispatch `1411A1380 → slot184 → 1404188A0`。Field42=0 调用 `14054CEA0 → 1405849E0` 清 HUD/UI、场景、自身演员，再清实际 Zone 连接，进入返回服务器/角色界面阶段。候选 `(worldId,0,mapId,0,0)`只采用这条已读分支，尚无官服退出报文证实其整条顺序。

因此本地链路由宿主在准确原 World 的同一发送序列发送前导、stage0、stage2。它是当前消费者支持的候选整合，不能用“列表发送成功”代替画面验收。旧 `140418D90` 实际属于 `140418C50` 的 Login错误文本消费；它不是当前 S60647 wrapper。

## 实机失败与实现修正

旧候选在收到 C25499 时立即 Dispose，再发 fresh角色列表。2026-10-09 22:44 与22:48实机显示“连线成功”，随后模型消失、城镇/HUD保留，未回列表。日志 `work/logs/20261009/local-server-224025-749.out.log` 中22:48:22.6893977 Zone11收到C25499，22:48:22.6912529 World10列表完成，随后Zone host循环结束；该“peer closed”日志不能证明客户端先关闭。用户截图与manifest存于 `work/captures/20261009/session-exit-user-failure-2253/`。

当前 `SessionExitRequests/SessionExitPackets/ZoneSession` 改为：

```text
C25499合法且未处于已识别战斗 → 记录准备时间，S41293，保留角色/连接
重复prepare → 不重置时钟、不重复通知
取消、移动、攻击/技能/跳跃、死亡/战斗/租约失效 → 清prepare，S23117
C80(false)且prepare存在、资格仍有效、elapsed>=本地10秒 → final closing
宿主在Zone gate外Dispose → 原World S23181 → S60647 List/Complete
```

原生11.0 deadline与本地10秒最低门槛分开登记；后者只是候选容差。准备期250ms检查复用会话后台任务，即使没有物品恢复也能取消失效准备。`TryGetPlayerMenuExitState` 在场景锁内调用现有UpdateActors推进时钟/AI，然后查询玩家普通/目标技能计划、怪物攻击计划及有效AI战斗关系；不额外结算伤害或访问数据库。过期Return/Hold/Dead仇恨不单独阻止退出，这不代表完整脱战计时已恢复。

最终Dispose保留初批已验证的幂等、保存最后SourceXY、停止后台任务、精确actor/token detach及故障收尾。已报告：Dispose取消场景token若遇到RC4已推进的in-flight写，GameConnection会主动关流；仅Host等待peer-close不足以保证保留旧Zone传输。总负责人随后授权本模块落一个最小候选：`ZoneSceneRuntime.StopForMenuExitAsync`先等待updateGate、标停止再取消，3秒超时日志并回退abort；ZoneSession仅final menu退出使用。普通fault/peer路径和GameConnection失败闭流语义保持。

用户紧接着明确RMI负责人只负责汇总管理，因此该负责人停止业务源码/测试工作，并交总负责人分配角色会话负责人接管。当时追加候选**尚未编译及暂停Write验证**；下面九组历史PASS仅覆盖追加之前的两阶段实现。角色会话负责人随后完成追加候选验证及宿主接线审查，最终记录见文末。

## 可复核原始索引

以下文件位于纠正目录；完整文件SHA-256、错误与分页状态见其新增 `proof-index-countdown.json`。原phase12索引保留，不覆盖历史证据。

| 阶段 | 关键文件与用途 |
| --- | --- |
| phase5–7 | `phase5-0x14107DFF0.json` 等连接身份；`phase6-ui-scene-teardown.json`；`phase7-player-post-list-reset.json` |
| phase8–12 | `phase8-scene-transition-dispatch.json`；`phase10-s23181-factory.json`；`phase11-s23181-reader-body.json`；`phase12-read-u16.json` |
| phase13–16 | `phase14-0x1406104A0.json`；`phase15-0x14060F9E0.json`（287行）；`phase16-0x140610930.json`、`phase16-0x14038FBC0.json`、`phase16-0x14038DD80.json` |
| phase17–22 | 主UI slot映射、C80/C45423序列化；`phase18-0x1403885E8.json`；`phase22-c80-factory.json`；`phase22-write-u16.json` |
| phase23–27 | `phase23-0x14116D880.json`；`phase24-cancel-notification-dispatch.json`；notification factory/reader；`phase27-0x140470C90.json`；`phase27-logout-cancel-callers.json` |

phase20首个job误写为JSON对象，CLI报错，后以数组 `phase20-job-retry.json`成功，原失败记录保留。phase18–20部分py_eval生成器扫描返回空匹配，不能采纳其阴性结论；phase22用操作数字段的显式循环重新核对。phase15对`14060FD10`返回所属完整`14060F9E0`，不是一个独立函数。初批phase2的局部作用域NameError仍不作为证据。

规范库只读查询归档 `countdown-text-evidence.json`：source169 `data/db/T_TextIndex_cn.ini` SHA-256 `7e41c82b67312bb3c1323c51c3745748c961cdba2f8f6d32ed43b514978dfef6`，client_key296/297/299/387/4724/7963/7964为登出、战斗禁止、倒计时、连线成功、频道及立即按钮明文。当前规范库和资源索引哈希附查询产物，未确认的字段字典语义仍保留；没有更新资料库或建立并行运行资料源。

## 定向结果及交接

私有根 `work/build/session-exit-countdown-directed/` 编译0警告/0错误；`ZoneSessionExitTests`九组及`RmiCatalogTests`通过。检查严格正文、重复/孤立/提前确认、准备保留、移动取消、玩家待执行普攻/目标技能阻止准备/到期确认、关闭阻断与最终位置、旧lease保护、故障收尾以及S23181正文。未专门实机验证怪物来袭期间的窗口取消；不能把关系查询或合成计划覆盖提升为该验收。

日志 `work/logs/20261009/session-exit-countdown-build.log` 与 `session-exit-countdown-tests.log`。初批六组日志 `session-exit-rmi-zone-tests-build-final.log` / `session-exit-rmi-zone-tests-final.log`作为旧候选历史保留。测试均用合成场景和独立临时业务库，未重启/部署、未运行全量检查。

本节历史交接时RMI注解新增准备链的五项独立消息，C25499及S60647同步纠正范围；当时保留`partial`与实机`pending`，宿主整合及实机验收待总负责人收口。后续完成情况见下方接管、部署及用户验收记录。精确线格式和生命周期见[退出协议](../../snapshots/20261016/protocols/session-exit.18.0.1.58.md)；坐下动作、立即按钮、频道切换和返回Login后鉴权仍为独立缺口。

## 2026-10-10：角色会话负责人接管与定向收口

直接接手既有两阶段候选和MCP证据，本轮没有新开IDA分析或更改资料库。角色会话范围为 `SessionExitRequests/SessionExitPackets`、`ZoneSession`退出状态与幂等cleanup、`ZoneSceneRuntime`正常菜单停发送、`SharedSceneInstance.TryGetPlayerMenuExitState`、`LocalServer`原World/票据/业务lease接线，以及 `ZoneSessionExitTests/SessionTransitionTests`。角色列表时装沿用已实机确认编码，另跑预览定向验证；返回登录/Native_Login/SDK重新鉴权继续延期。

本负责人新增修改只有 `LocalServer`退出调用/返回方法、两组退出测试及本报告/协议。战斗负责人确认其同文件编辑范围不涉及menu-query、退出/Dispose或lease释放；未改其算法或其他模块源码。继承的正常菜单停发送候选审查后保留，新增真实TCP暂停写验证，不把追加前的九组历史PASS代替它。

已修正一个本地并发缺口：旧宿主先在原World gate外Dispose/Release旧Zone，再进入gate返回列表。在两步之间，同一原World若选择并进入相同角色，旧返回仅凭同一个SelectedCharacter值可能清掉新选择。现持有准确原World gate完成旧Zone cleanup、精确Release、S23181、fresh List/Complete。用例先占住runtime updateGate阻塞cleanup，再并发发送同角色选择，确认World gate已持有且新选择没有提前回应；放行后对端先读完整返回，再读新ticket、入场和正常移动。原World已消失时仍清理精确旧Zone，不向其他同账号World补发。

私有输出 `work/build/session-exit-owner-20261009/`：编译0警告/0错误，`ZoneSessionExitTests`原九组及新增四组、`SessionTransitionTests`、`CharacterPreviewTests`、`GameConnectionFailureTests`、`RmiCatalogTests`均PASS。新增四组分别验证session final的在途scene写等待、直接runtime stopper与已排队refresh顺序、普通abort取消、3秒超时abort。正常释放由真实peer解密核对一份HP变化与后续barrier，流保持连续；abort保留GameConnection已推进RC4后失败必须闭流的语义。队列测试同步调用runtime stopper先登记gate等待，不依赖“Dispose大约已到某一步”的调度猜测。

构建途中遇到战斗负责人新增 `CandidatePlayerSkillElementDamage.cs` 的CS0675，经聊天交由该负责人修正后重新构建通过。本负责人没有扩为其他模块修复。最终证据为 `work/logs/20261009/session-exit-owner-build-gate-final.log`、`session-exit-owner-tests-gate-final.log`、`session-exit-owner-precommit-final.log`；失败及较早成功日志保留。日志目录沿用本轮20261009批次，最终执行时间已跨到2026-10-10。

可交接服务端 `work/build/session-exit-owner-20261009/Impact.Server/bin/Debug/net8.0/Impact.Server.dll`，SHA-256 `9e773ca3e09c5df5bce08f85e5d837bda2a0d719202d54ff032236a50cc8bd52`；定向runner旁的服务端DLL同哈希。只做所列文件pre-commit和diff检查，未运行全量check或全量服务端测试，未重启/部署、未写运行库。产物是当时共享源码快照，技能/装备其他改动的模块验收由对应负责人交接，全量收口由总负责人安排。

定向交接时待总负责人组织实机验证的项目为：正常倒计时与取消、战斗期间禁止或取消、返回时HUD/场景/旧Zone清理、角色列表与时装显示、反复进入同一/另一角色，及最后位置/库存保持。上述TCP通过本身不代表客户端画面已通过；后续用户汇总验收反馈见文末。3秒drain和10秒最低资格是本地策略。坐下动作仍无当前动作ID证据，不硬编码；原生移动取消全链、立即按钮、频道和返回登录鉴权均保留原缺口。

## 2026-10-10：总负责人运行更新快照，实机pending

总负责人随后部署上述精确私有构建，未改为其他模块重构建的产物。证据为 `work/tmp/session-exit-runtime-20261010-001227/deployment.json` 与 `ready.json`：旧PID15108替换为PID41952；ready时间 `2026-10-10T00:12:50.5879533+08:00`，6545–6548监听，DLL SHA-256与最终定向产物一致。stdout为 `work/logs/20261010/local-server-001227-267.out.log`，同批stderr为空；`before.json` / `after.json`与ready记录启动前后24张业务表digest一致、schema11。

该记录是总负责人执行的运行更新快照。本模块只读核对并同步文档，未再次改源码、操作服务或运行数据库。00:05定向manifest中的`deployed=false`和前文“未部署”保留为当时交接事实，00:12后状态为运行已更新；ready的`clientVerified=false`表示启动当时新退出链仍pending，后续用户验收反馈另行记录。选择列表时装的既有实机确认不作为新退出链验收依据。

## 2026-10-10：用户验收通过

00:26（Asia/Shanghai），用户在角色会话负责人聊天中直接反馈“验收无问题”。按本轮任务范围，菜单切换角色返回选人列表及再次进入角色的链路登记为用户实机验收通过，反馈已交总负责人及RMI负责人同步状态。证据是用户直接确认，与先前最终五组定向结果和精确部署快照分别记录；未覆盖或修改原始`ready.json`与定向manifest。

这是本轮链路的用户汇总验收，未提供逐项操作记录，因此不将各个战斗边界、异常取消、并发或故障注入场景单独标成用户实测。坐下动作、立即按钮、频道切换、返回登录/Native_Login/SDK重新鉴权及完整跨地图迁移不在该反馈的完成范围；当前10秒最低资格与3秒传输drain仍保留本地候选策略归属。本轮只更新本模块文档及协调状态，没有再次改源码、部署、服务操作、数据库写入或业务测试。
