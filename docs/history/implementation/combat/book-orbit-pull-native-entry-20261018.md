# 法书环绕／固定发射体拉拽专项入口 2026-10-18

本记录覆盖真实专项的源码准备，不表示已经完成新一轮实战。CUT6 原单目标施法的独立原件审计另行记录；该窗口没有出生效果入队，因此其自然寿命消失不能当作 1092 自退通过。

## 必要公共修复与发布边界

`SharedSceneWorldEffects.CommitWorldEffects` 在公共 1070 固定发射体正式绑定 `FixedEmitter` 后调用已有 `QueueScriptBirthEffects(born)`。此时原共同提案已完成 HP／效果提交，只入准确新 incarnation 的出生队列，不在共同提交前公开执行，也不直接调用一次性命令。已有队列按当前出生根整批提交，并保持预约、重试和精确来源检查。`AddBiology` 只安装 actor，不会自动替此路径入队；普通 generator 则原已显式入队。

该生产修复的独立 Map 编译为 0 警告／0 错误（6.43 秒），修改文件复用检查及 diff 检查通过。构建目录 `work/build/book-fixed-birth007/`，不覆盖默认生产输出，不由本专项启停或部署服务。源码冻结后由 root 统一发布 CUT7；旧 CUT6 证据保持原边界。

## 真实入口与资料前提

- 文件：`tests/Impact.Server.Tests/FiveServiceLiveProtocolTests.BookOrbitPull.cs`，入口 `BookOrbitPull()`，由 root 在既有 Program 登记。
- 账号：读取既有 `six-profession-party-experts60` 真实持久日志中的法书 2965。必须原 owner 已释放，入场 epoch 正常加一；不改分支、道路、经验、装备、源神或原生技能资格。
- 必填 `HXSY_BOOK_ORBIT_MAP_LOG`：实际运行 Map stdout。可选 `HXSY_BOOK_ORBIT_EVIDENCE`：完整证据目录。日志只读截取本次追加窗口，记录起止字节及窗口 SHA，不冒充整个持续增长日志的不可变 SHA。
- 当前资料由既有只读 `ClientResourceCatalog` 与 `ClientCombatEffectProgramCatalog` 读取，不增加 JSON 静态资料源。记录当前样本与资源索引 SHA、52015、120558／120569 出生根、120559 位移及 120570 严格 1092 自退定义。

## 操作及必要实际判据

角色先经当前原生移动确认到达量化点 A，使用现有公共 `gm spawn 47941 1` 出生 primary；再经真实移动到达可双向通行的 A±5m，出生 side，保留两者准确 actor、原生出生、初始 HP 与坐标。回到 A 后，复用普通 `PartyCast` 的真实施法位置准备，以 primary 为 52015 目标，只发一次原生输入，完整观察十秒，不因 Miss 重试。

Passed 同时要求以下真实结果：

1. 请求实际接纳并正常完成，无拒绝、取消或观察中断。
2. 39762 正式出生日志含准确非空 incarnation／原玩家来源／父效果实例，模板等级为 150；原生出生解析出的 WireLevel 单独记录，不把两者混为同字段。
3. 发射体实际出现 120558 和 120569 两出生根。side 从初始距 center 5m 出现 mode102 的 S44113 非零位移，并在多次周期后进入 center 0.25m 以内。
4. 两个准确目标均有法书来源的 52868 正结果和实际负 HP，逐目标的本窗口来源结果与 HP 账一致，当前 Map 环绕提交日志各保持一个准确 target incarnation。52015 本体与 52868 子技能分列，不用整个窗口总伤害替代环绕证据。
5. 同一 emitter incarnation 在六秒 deadline 之后有正式 `fixed effect emitter retired` 日志，随后实际 HP 归零并发布 Remove；仅自然寿命消失、不带提交日志或仅静态具备 1092 都不通过。角色须保持存活，避免退出／死亡导致的另一路退休误当周期自退。

S44113 当前确认前缀只有 actor、实际 XY 和 mode，不带 effectId／incarnation。因此 120559 归属采用本次新出生、单次施法、对应固定发射体出生根及受控时间窗口的关联，原始包全部保留，不编造协议字段。当前公共 1807 候选分步向中心收敛，0.25m 是此次观测容差，不宣称官服位移公式。环绕轨迹及圈速同样保持既有显式本地候选标签。

## 数据与失败保留

不发送 GM HP、伤害、击杀、资源／队列注入，不把工具击杀当 Boss 胜利，不调用 `ClearWhipDummies`。两个目标按父任务要求保留；角色正常 `Close`，继续核对 Archive Confirmed、owner 不存在及准确入场 epoch。失败、清理失败、全部原始帧、施法回执、位移、日志窗口及 release 都写入本次证据目录。root 仍负责每次实际服务健康／依赖／端口及未决业务核对。

## 本次检查

必要独立测试入口编译：`HxsyBuildRoot=work/build/book-orbit-pull-wire007/`，0 警告／0 错误，11.47 秒；日志 `work/tmp/book-orbit-pull-wire007-build.log`。没有执行套件、创建数据库夹具、操作真实账号或启停服务。新增测试文件 SHA-256：`A76CCB13FA864078A7319EB25E4C508E7ABB0AFB0EC14C550BAE1470A7847EE7`，diff 检查通过。此检查只证明源码可编译，所有实际拉拽／出生／1092 结果待 root 按发布版执行。

随后root按CUT7实际运行的完整结果已由[双目标原件审计](book-orbit-pull-cut7-001-independent-audit-20261018.md)单独确认：两出生根、非零拉拽、分目标HP及正式自退链通过，角色正常Confirmed；区域额外既有目标及剩余数值／Boss边界均保留。上述“待执行”是本入口准备时的阶段记录，不覆盖后续实际结果。
