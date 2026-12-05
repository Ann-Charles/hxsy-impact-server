# 乱舞正常结束误报取消：原生静默收尾（2026-10-17）

## 实机反馈与当前日志

用户截图显示结束后“技能 快鞭乱舞 取消”。先核对Map实例`c55da600-1bdb-4a0f-a993-296797e55c58`和日志：16:05:19的52555/cast9与16:05:39的cast11各续排到cycle4，间隔1.133秒，施放血能各增加一次，末尾没有异常取消故障；服务端正常结束后`RemovePlayerTargetSkill`仍发布`Cancelled`，codec统一发送S63186/reason0。客户端因此在清除保持动作时也显示取消文本。这是此前解决循环特效残留时复用异常终止消息留下的表现问题。

同一日志16:05:04另有cast2真实`skill-cancellation-cause-unclassified`，原记录保留；本次没有把它改判为正常到期，也未全局屏蔽取消消息。运行现场证据索引为`work/logs/20261017/whip-terminal-inspect.json`。

## 当前Impact原生证据

执行`ida:check`后，通过同一`192.168.1.9:13336/mcp`核对game.bin、base`0x140000000`、完整SHA-256`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，然后读取消/UI分支与保持起手状态。新增原件和job均在`work/exports/whip-terminal-20261017/`，未连接V15或改动客户端文件。

- S63186→`1404374B0`仍按actor/skill/reason处理。当前bit36技能reason10在`140437555..56B`检查actor+229，活动时继续`1404E0630`清保持/待发状态、`1404588C0`停匹配模型，并走`140475DB0→14052C040→ACTOR232`的技能上下文/资源清理；已非活动状态时提前返回，不改用reason0兜底。
- 当前起手`1404D8380:1404D8805..807`对bit36且有效动作写actor+228/229为`0x0101`。新增`keeping-start-guard.json`再次核对该门，不能只凭“无文本”选择任意reason字节。
- `castingbarwnd`事件226→`140642530:14064266C..698`先清bar，再按reason分支；reason0在`1406426F2`产生TextIndex155并走ChannelWnd通知。reason10走default→LABEL34，只保留功能栏收尾，不产生该取消文本。这补齐了此前只读S63186桥与reason10活动门、尚未证明静默UI的缺口。
- `140642CD0`是共同bar/移动位清理。`140475DB0`保留actor/skill/reason进入现有队列。没有新消息号、额外字段或客户端补丁；reason10作为正常保持结束的服务端映射依据为上述当前原生分支，实机仍单独验证。

## 公共实现

在既有事件枚举末尾追加`Completed`，仅原已启动的bit36保持动作正常移除时发布。真实`CancelPlayerTargetSkill`、故障、移动/控制及不同技能中断继续`Cancelled`和reason0。正常完成日志记录cast/cycle及deadline、release或cycle-ended来源，避免再靠没有故障日志推断结束原因。

`SkillCastPackets.KeepingEnd`校验原计划的保持能力、bit36和有效动作后，以原actor/skill发送S63186/reason10。其余取消codec与未资格化保持的旧收尾保持原行为。现代Map和兼容入口共用同一journal/codec，`ZoneSceneRuntime`让Completed与Cancelled同样不依赖旧选中目标仍可见，空范围、怪物死亡或退场后也能收到精确来源的终态。每个结束只发布一次，不产生伤害/血能/费用或刷新冷却。

## 检查与待验

独立最小复现引用实际生产依赖，只编译两个相关测试文件。原范围八例继续覆盖基础/变体、存活/空范围、期限/松开及晚入目标，并断言完成事件一次、无取消事件、终态reason10；生命周期五例覆盖期限、松开、目标耗尽、实际故障和真实移动中断，分别校验reason10与reason0、精确actor/skill、唯一终态及冷却/再次施放。输出`work/logs/20261017/whip-terminal-repro.log`，全部通过，既有首命中资源/血能一次检查仍通过。目标耗尽仅为旧非范围保持夹具，不重新引入乱舞空范围终止。

必要五宿主/管理器增量编译0警告/0错误，五个修改生产文件reuse通过，记录`whip-terminal-build.log`与`whip-terminal-reuse.log`；未编译整个测试项目或跑模块/全量回归。实际客户端reason10在到期、松开、已有本地清理后的门、再次施放及模型/资源收尾仍待用户实机复测，其它保持族与复杂中断组合待集中测试。

在用正文改前版本保留于`docs/history/snapshots/20261017/whip-quiet-end/`。本次无静态字段变更、数据库迁移/备份或新增客户端修改。

## 运行更新

沿用当前对话乱舞修复与运行更新授权，五服务优雅停止均`forced=false`，随后刷新停止构建pin、复制完整构建及依赖并按依赖启动。16:10认证健康和完整文件核对通过：Archive/Login/Game/Map/Gateway PID29948/34296/34536/26732/32612，文件54/15/58/52/17无差异，6545–6548原生端口完整。共用Core SHA-256`435dc4b16bca45c4cda513ff6b6748bcd99093cf222e9b574b940c33156f104a`。流水为`work/logs/20261017/whip-terminal-{prestop,stop,configure,deploy,start,fleet-after,deployment}.{json/log}`实际对应文件。未强杀或更新无关GM/客户端进程，健康确认不替代新的实机验收。
