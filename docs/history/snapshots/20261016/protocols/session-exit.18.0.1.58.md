# 当前菜单退出倒计时与回到角色选择

状态：Impact 的准备、倒计时通知、取消和确认消息已由 MCP 确认，宿主整合及最终五组定向验证已通过，包含正常菜单停发送和同 World gate 内的精确旧会话清理/返回。当前整链是 **C25499 → S41293 → C80(false) → Zone 清理 → 原 World S23181 → S60647 stage0/stage2**。总负责人已于2026-10-10 00:12:50将最终精确候选更新到运行副本，PID41952；用户于同日00:26直接反馈“验收无问题”，本轮切换角色返回选人及重入链登记为用户实机验收通过。S23181 的当前客户端清场分支已确认；旧版 C25499 立即清理并只发列表的失败保留为历史记录。

## 样本与证据

模块 `game.bin`，Impact `18.0.1.58`，image base `0x140000000`，SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
下文地址均为该样本 VA，RVA=VA−image base。分析前执行 `uv run --frozen task ida:check`，通过 `http://127.0.0.1:13336/mcp` 核对实际模块、完整哈希与基址。

原始输出分别位于 `work/exports/18.0.1.58_21b311448cd9/session-exit-rmi-20261009/` 与 `session-exit-return-ui-20261009/`。后者 phase13–27 闭合倒计时链，phase5–12 闭合连接身份、S23181 和 HUD 清理分支。详见[研究与纠正记录](../../../implementation/character/session-exit-rmi-20261009.md)。本协议没有用 V15 地址、消息编号或字段布局充当当前证据。

## 已确认：当前线格式

正文长度不包含两字节消息 ID；所有本地读取器检查 EOF。

| 注册身份 / 消息 | 正文 | 当前消费与范围 |
| --- | --- | --- |
| Zone ordinal29 / C25499 | u32 Field8 + u8 Operation + u32 Field16，9字节 | 两项菜单都发送自身资料 DWORD+152、1、FFFFFFFF；Type2 为频道选择，另有参数与流程 |
| Zone ordinal472 / S41293 | u16 Field32，2字节 | 回调忽略该字段，触发 OptionMenu event166，再触发 LogoutWnd 倒计时；本地发送0仅是候选值 |
| Zone ordinal33 / C45423 | 空正文 | 客户端取消退出准备；本地回复 S23117 恢复等待状态 |
| Zone ordinal471 / S23117 | 空正文 | 清 actor 本地等待位，隐藏 LogoutWnd |
| Zone ordinal34 / C80 | u16 归一化 bool，2字节 | false=菜单退出到期确认，true=频道切换；本地只接入 false |
| World ordinal95 / S23181 | u16 Field32 + u32 Field36 + u16 Field40 + u16 Field42 + u16 Field44，12字节 | Field42=0 进入场景/HUD/Zone清理分支；其余完整迁移语义未恢复 |
| World ordinal60 / S60647 | 既有角色列表及能力结构 | stage0 重建列表，stage2 完成及角色界面处理，见[角色列表协议](login-characters.md) |

C25499 的 Field8 生产来源已确认，但不扩大命名为通用角色ID或授权字段。菜单 `140610BE0` 写本地标志 `141F5DFBA=0`（选人），`140611410` 写1（登录界面）；两者网络正文相同。服务端不能从 Type1 正文区别这两项菜单。flag1 的 Native_Login、SDK、重新鉴权与续票仍在本轮范围外。

## 已确认：倒计时生产与取消链

```text
菜单按钮点击 1406104A0 → 140610BE0
  → 14038DF80 → C25499，actor 等待位=1
S41293 → 14116D880 → primary UI slot288 / 140412C20
  → OptionMenu event166 / 140610060
  → LogoutWnd event166 → event1001 / 14060F9E0
  → deadline = globalNow + 11.0
LogoutWnd tick 140610930
  → remaining=max(deadline-now,0)，界面显示 int(remaining)
  → remaining==0.0 时 14038FBC0 → C80(false)
取消 14038DD80 → C45423
S23117 → 14116D850 → primary slot280 / 140412B90
  → actor 等待位=0，LogoutWnd event1002
```

原生 deadline 在 `14060FF71` 加 **11.0**，界面按整数截断显示，因此可能从10开始显示；发送 C80 的判断是浮点剩余值等于0，不能写成“显示0便发送”。C80 对象 byte+8 经 `1403885E8 → 141022E40` 写为 **两字节**归一化 bool；不是单字节正文。C45423 的空正文读取器为 `140321CBC`。

客户端 tick 在 actor 状态虚调用非零时隐藏窗口并发送取消。规范资料库 `T_TextIndex_cn.ini` client_key297 明文为“进入战斗，无法登出”，299 为“倒数 %s1 秒”。本地在收到有效移动、攻击、目标技能或跳跃后取消准备；当前客户端完整的“移动→窗口隐藏→取消”路径尚未闭合，不能把本地策略写成原生代码已确认。

OptionMenu 的 `140470C90` 清理部分排队运动/动作状态，尚不足以证明坐下动作或动作ID；本轮没有猜测坐下编号。capability145 控制的立即返回/立即切换按钮走 `14038DE70`，并非 C80 到期分支；默认能力2/133未开放该按钮，本轮未实现其独立请求。S5945 的强制到期分支同样不作为正常倒计时回应。

## 已确认：清场前导与角色列表的职责

S23181 factory `1411849D0`，reader `141190670` 读取上述12字节，dispatch `1411A1380 → primary UI slot184 → 1404188A0`。Field42=0 时调用 `14054CEA0 → 1405849E0` 清理 HUD/UI，清理场景与自身演员，再通过 `14107DF90` 清理 manager+8 的 Zone 连接，清所选角色状态并转换界面阶段。

本地前导 codec 输出 `(worldId,0,mapId,0,0)`。Field32 有当前服务器标识消费者，Field40 与地图字段比较；Field36 在所用零分支未用于自动选人。Field44=0 是所用服务器状态更新分支。该编码是依据当前消费者选择的候选子集，尚无官服退出报文证实必需顺序或所有字段业务名。

S60647 factory `141186100`，reader `141192620`，dispatch `14119B5C0 → primary slot112 → 140418DF0`。stage0 清并存角色列表，stage2 应用能力及角色界面状态。**stage2 清的是 manager+16 的旧 Login 连接，不是 manager+8 的 Zone；角色列表自身没有完成上述 HUD/场景清理。** 所以本地候选在准确原 World 的同一发送序列中先发 S23181，再发 fresh stage0/stage2。

旧材料的 `140418D90` 不作为 S60647 wrapper：fresh MCP 实际归属 `140418C50`，为另一条 Login 错误文本消费。当前正确列表消费者是 `140418DF0`。

## 当前服务端两阶段候选

`SessionExitRequests` 严格解析准备、空取消及 U16 确认。Zone 在操作 gate 内执行：

1. 已入场、本人、Operation1/FFFFFFFF 且存活/无已识别战斗关系的 C25499，只记录准备时间并发 S41293；保留租约、恢复与场景连接。重复准备不重置时间、不重复通知。
2. C45423、有效移动、攻击/技能/跳跃输入，或250ms检查发现死亡、过期租约、战斗关系时清准备并发 S23117。重复取消及取消后的孤立确认不建立退出。
3. C80(false) 重新检查本人租约、存活、战斗及准备时长，达到本地 **10秒最低等待**才设置 `SessionExitRequested` 与 closing。10秒是对原生11.0 deadline的候选容差，不是已确认官服超时算法。提前确认取消本次准备；true频道分支仍未处理。
4. 宿主在 Zone 操作 gate 外、准确原 World gate 内等待幂等 Dispose：捕获最终权威 SourceXY、停止会话任务、保存位置、重置Fury，按精确 actor/token detach，再释放旧 Zone 业务登记并发送原 World 前导和角色列表。整个序列持有 World gate，确保并发选择同一角色只能在旧返回完成后执行。closing 阻止新动作、恢复和商城领取。

`TryGetPlayerMenuExitState` 复用场景锁及现有 `UpdateActors` 更新时钟/AI，再查询当前玩家普攻/目标技能计划、怪物攻击计划和有效 AI 目标/仇恨关系；它不是纯只读时钟接口，也不额外执行伤害切片或数据库操作。旧 Return/Hold/Dead 仇恨不会单独永久阻止退出。这仍是当前已实现关系上的本地资格，不声称已恢复完整 V15 战斗标志与脱战时间。

宿主必须核对准确原 World 的账号、选择角色及 Zone 身份，不能选择任意同账号连接。返回消息不能发送到 Zone；重复 final confirm、晚到 cancel 和 TCP finally 不重复发布或释放新租约。

## 验证、失败记录与剩余范围

旧立即退出候选曾通过六组 Zone 合成验证，随后实机失败：先显示“连线成功”，角色模型消失，城镇 HUD 仍在，未回选人。证据为 `work/captures/20261009/session-exit-user-failure-2253/manifest.json` 与 `work/logs/20261009/local-server-224025-749.out.log`。旧验证不作为当前整链验收。

新私有输出根 `work/build/session-exit-countdown-directed/` 编译0警告/0错误；`ZoneSessionExitTests`九组及`RmiCatalogTests`通过。覆盖严格正文/EOF、准备时租约及位置保留、重复准备不延长、提前确认、取消/孤立/重复确认、移动取消顺序、已有普攻/技能阻止准备与最终确认、精确detach与最终位置保存、关闭后不提交待执行伤害、故障收尾，以及 S23181 的12字节正文。日志为 `work/logs/20261009/session-exit-countdown-build.log` 与 `session-exit-countdown-tests.log`。

这些历史验证使用独立合成场景/临时业务库；当时尚未覆盖宿主前导发送、等待客户端关闭旧Zone和重新选人，也未覆盖 Dispose 对在途 RC4 写的取消竞态。后续角色会话负责人接管并补齐下面的定向验证。

追加候选新增 `ZoneSceneRuntime.StopForMenuExitAsync`：final menu退出先等待当前updateGate发送完成，标记停止，再取消/Join；等待3秒超时则记录日志并回退普通abort。`ZoneSession`仅在`SessionExitRequested`时调用它，普通peer/fault路径维持原取消顺序，`GameConnection`失败闭流语义不变。3秒是本地传输容差，不能当作当前官服退出计时。该追加在RMI负责人交接时未验证，现已由角色会话负责人完成以下验证。

2026-10-10接管收口：私有根 `work/build/session-exit-owner-20261009/` 编译0警告/0错误；`ZoneSessionExitTests`原九组加四组暂停真实TCP加密写用例通过。覆盖会话正常final等待在途写、runtime stopper之前已经排队的刷新停止、普通abort立即取消、正常菜单等待3秒超时后取消。释放写入后由真实peer解密核对HP包及后续barrier，验证RC4连续；超时和普通abort则确认流已关闭、精确旧lease已detach。

`SessionTransitionTests`通过准备/取消/确认、准确原World前导与List/Complete顺序、同一及另一角色重入、账号与票据隔离、旧Zone迟到帧不写业务/不清新lease、最后SourceXY和库存保持，以及清理阻塞期间并发选择同一角色。接管时修正宿主gate范围：旧Zone Dispose/Release曾在原World gate外，现连同前导及列表发送纳入同一gate，避免旧返回清掉并发新选择。普通列表请求与退出并发仍保持每个List/Complete完整。

`CharacterPreviewTests`、`GameConnectionFailureTests`、`RmiCatalogTests`也通过；选择列表时装编码未改。最终日志为 `work/logs/20261009/session-exit-owner-build-gate-final.log`、`session-exit-owner-tests-gate-final.log`、`session-exit-owner-precommit-final.log`；最终服务端DLL SHA-256为 `9e773ca3e09c5df5bce08f85e5d837bda2a0d719202d54ff032236a50cc8bd52`。这些是私有合成验证，未修改规范/运行数据库、未重启或部署、未运行全量检查。该DLL包含当时其他模块共享源码的构建快照，不能将本模块定向结果扩成所有技能或装备功能验收。

本轮菜单切换角色返回选人及重入链已按用户反馈登记实机验收通过。坐下动作、原生移动取消路径、立即按钮、频道切换、返回登录再鉴权及完整跨地图迁移继续单列缺口。

2026-10-10运行更新依据：`work/tmp/session-exit-runtime-20261010-001227/deployment.json` / `ready.json`登记PID41952、ready时间 `2026-10-10T00:12:50.5879533+08:00`、四端口监听，以及与最终定向产物一致的完整DLL哈希。ready的 `databaseDigestUnchanged=true`、`clientVerified=false`分别表示启动前后业务digest保持、启动快照当时尚未实机确认；stdout为 `work/logs/20261010/local-server-001227-267.out.log`。部署由总负责人执行，本模块只同步文档；上面的“未部署”是定向交接当时状态。详情见[运行更新快照](../../../implementation/character/session-exit-rmi-20261009.md#2026-10-10总负责人运行更新快照实机pending)。

2026-10-10 00:26（Asia/Shanghai）用户在角色会话负责聊天中直接反馈“验收无问题”，作为本轮菜单切换角色返回列表及再次入场的用户验收证据。该反馈登记在启动快照之后，不覆盖原始ready或定向manifest的历史状态。用户未给出逐项操作记录，未将该汇总反馈扩大为坐下动作、立即按钮、频道切换、返回登录鉴权或完整跨地图迁移验收，也不据此将本地10秒/3秒策略改称官服算法。

## 2026-10-11 自动任务传送分支

S23181采用u16 world/u32 character/u16 map/u16 mode/u16 reserved；mode1（对象+42非零）
进入1404188A0迁移分支。140330C80设置自动选择标志，S60647完成140418DF0读取它并
选择保留角色，申请新Zone票据。服务端仍先完成原World所属的旧Zone清理和新列表，
定向TCP验证无客户端帧的信号唤醒及新票据重进场；原生客户端自动跳转画面待实机。
样本、字段176/1045与当前证据见[任务传送续批](../../../implementation/quests/quest-transfer-eidolon-gender-20261011.md)。
