# 实机加载停滞：原生输入分发与异常会话退休

日期：2026-10-15。范围：当前五服务真实客户端故障；不恢复百人压测或扩大性能改造。

## 故障证据

- 本地 22:48:04，角色 191 的原入场根 `a94077a4822f4308beeabd3eb74b7729` 完成 Game/Map 共同入场；随后 Map 在 `MapRuntime.NativeInput` 的通用 Ready 检查抛出 `Map gameplay arrived before native scene-ready`。旧日志没有记录该帧消息号，具体触发消息仍须新日志确认。
- 该检查位于实际 Map 玩法分类之前：未知消息和应转发 Game 的消息同样先被判定为未 Ready 的 Map 玩法。初始化顺序、真正玩法资格和消息归属因此混在同一拒绝点。
- `OwnNativeSessionAsync` 只将任务置为故障；`CloseRouteCoreAsync` 与 `CaptureRetirementAsync` 直接等待该故障任务，每次关闭都重抛，无法进入原退休、最终保存和归属释放。
- 22:49:44 第二次入场根 `86be93952de24418bc2ae7302f0386bf` 被旧 Zone 租约拒绝。拒绝发生在取得新角色资源之前，却被保留为未知入场，Gateway 持续等待恢复。Archive 未见对应 PG 超时；不能将这次故障归因于数据库慢。

原运行身份、认证健康及故障排空证据位于 `work/tmp/five-service-real-client-loading-20261015/`；原日志位于当日五服务实例目录。角色 191 是真实开发角色，未作为测试夹具删除或重置。

## 公共入口修复

1. Map 完成初始化/玩家动作分类后，先识别实际 Map 玩法能力；其他消息返回原 Game 转发/未迁移诊断。仅真实 Map 玩法要求 Ready，初始化顺序、提前玩法拒绝和玩家自动偏好规则保持原约束。
2. 输入异常在等待已接纳工作排空前真实关闭该连接输出；原任务保留故障。两个退休入口复用同一等待函数，只有任务实际结束并故障、输出真实关闭时才继续原退休。待定和取消任务不能冒充完成；共同根、自然事件、最终 Archive Committed、两端栅栏均沿用原链。
3. 授权阶段的明确拒绝使用绑定真实 Game、连接代际、原入场根和有限原因的负回执。仅尚未授权的新连接结束，旧 Zone 租约不变；开始取得角色/Map 资源之后的未知结果仍不能改写为拒绝。
4. 记录故障消息号、输入前缀、角色和异常类型；不输出原票据或配置。负回执缓存有界，原根回放校验固定请求，不能因发送失败重做已提交业务。

## 最小验证

- 生产构建与必要测试构建：通过，零警告、零错误。
- `Game early Zone refusal exact receipts and active lease preservation`：通过；原回执回放、防篡改、旧租约保持、授权前拒绝不读角色存储。
- `Map runtime full source retirement with real admission and independent ticks`：通过；新增初始化间未知/Game 消息不推进状态、越序和提前玩法仍拒绝、Ready 后真实移动及 ACK；复用原真实退休断言。
- `Map gateway presentation loss preserves accepted input and retirement`：通过；真实输出关闭后故障 Session 可结束等待，未完成、取消或输出未关闭不能伪完成，原故障仍保留，公共服务链路可用。
- 修改生产文件的 `server:reuse:check`：9 文件通过；`git diff --check` 通过。不运行全量回归、百人压测或无关数据库检查。

## 运行与验收边界

修复前普通五服务排空实际失败，Login 单服务正常停止。角色 191 的最小只读 PG 核对显示 version 50、saved=confirmed=1，最后批次已 Committed/confirmed。旧 Game 仍每约 10 秒续 60 秒租约，不能在其存活时清归属或仅等待固定时长。

原故障批次已于 UTC 15:02:19 确认 Gateway/Game/Map 的准确实例、PID 与启动时间后结束；独占核对三角色进程锁及 Game authority 锁释放，原 `SafelyStopped=false` 状态和未决排空根完整归档在本批 `abnormal-generation-20261015-1502193774268/`。Login 和最后的 Archive 均实际正常排空停止，没有将异常批次伪记为正常退休，也没有清 PG token、回执或角色数据。

修复版于本地约 23:02:49 完成五服务启动，临时性能诊断关闭。认证健康均 Ready、pending/unresolved 为零，196 份完整运行构建及依赖与构建输出匹配，准确进程身份已核对；客户端 6545～6548 和管理 6601～6605 端口监听，`http://127.0.0.1:6545/health` 返回 ready。一次误向原生协议端口 6546 发 HTTP 的诊断请求超时，已改用正确 6545，不作为客户端入场证据。

角色 191 原租约于 UTC 15:03:15.059 自然过期；15:03:21.231 的最小只读核对仍为 version 50/epoch 2、saved=confirmed=1，未清 token、未改资产。下次新 Game 冷加载由原 PG 串行入口取得新 epoch，旧进程/epoch 的晚保存仍受归属栅栏约束。此次只能确认从最后真实存档恢复的条件，不宣称旧 Map 未入库 HP/坐标和近期内存结果均已最终保存。

客户端重新入场、重复进入、断线退休及实际触发消息号仍待实机复测；初始化和故障任务的最小验证通过，不把健康 Ready 当作实机加载验收。
