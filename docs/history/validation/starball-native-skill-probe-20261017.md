# 星天球技能 47941 实机协议探测与修复（2026-10-17）

## 范围与结论

按用户要求，用模拟客户端协议（真实账号 HTTP 认证、RSA/RC4 Login/World/Zone、原生技能入包）对正在运行的五服务测试星天球全部 25 条主动定义，目标为 GM 生成的 47941「练习用木桩」。没有在测试中启停服务；后续因用户批准完成一次五服务完整部署。

**当前结论：未达到“25 条全部通过”。**

- 直接施放已通过：`53301–53309`（9 条，含命运选定准备/取消）、`53316`（branch0）、`53334`（branch1，含 53335 触发的本质地场/目标 Buff）。
- `53317` 在 branch1 已注册，但被 `original66..68` 附加根阶段拒绝；对应实现已完成并通过离线验证，尚未在新构建中实机复测。
- 12 种星曜解放（53310–53315、53318–53323）原无学习来源（关键阻断），已实现基础 selector35 注册；**新构建登录向量已出现 53310–53315**，但它们自身还带附加根 `11133`（条件自属性 rider），当前执行资格拒绝，尚未通过。
- `53335` 不是直接可学技能；它在 `53334` 施放时作为本质地场/目标 Buff 实际执行（见下）。
- `23075`「慈光‧神象星仪」的武器效果 76519 曾使永久属性投影抛异常，已修复空参数容错；其实机装备验证尚未在最终构建完成。

证据与构建身份见文末。本文只记录本次实际执行、源码状态和边界，不把编译/入口数当作玩法通过率。

## 环境与样本

| 项 | 值 |
| --- | --- |
| 客户端样本 | game.bin SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；资源索引 `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997` |
| 规范库 | `work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`（测试探针按 `ClientResourceIdentity` 读取；数据包另见 `work/exports/starball-live-20261017/`） |
| 木桩 | C_Biology 47941，HP 1999999999（服务端按原21读取，字段字典仍为 unverified） |
| 测试角色 | 临时 fixture 账号/角色，class mask 524288，level 85；推荐武器 23074 或 23075 |
| 场景 | map 1（避开其他会话在用的 map 3）；每技能单独 spawn/killtarget 47941 |
| 探针 | `tests/Impact.Server.Tests/FiveServiceLiveProtocolTests.Starball.cs`，入口 `--live-starball-dummy` / `task server:starball:wire` |

数据包 `work/exports/starball-live-20261017/data.json` + `notes.md` 记录 25 条定义字段、根效果宏链、预期 Buff/伤害、注册分类、武器候选、冒险之路与专精授予关系；其中“12 解放无学习来源、53334 仅 branch1 等级 60–89 替换、53335 无直接来源”是本次修复前结论。

## 修复前实机结果（旧构建）

| 技能 | 结果 | 关键证据 |
| --- | --- | --- |
| 53301–53307 | 全部 accepted、动作、伤害 | 每个技能目标侧 S8941 结果之和与 47941 S53742 HP 扣减逐点相等（例：53301 3 段 66646，53305 6 段 530682）；自身/目标 Buff 见 receipts |
| 53308 群星意志 | accepted、无伤害 | 自身 Buff 122609、122501；122609 约 17997 tenths（≈1800s） |
| 53309 命运选定 | accepted（准备/取消） | 两轮均 S40994 准备 accepted（约 21ms）→ 空包 C44639 → S63186 ClearPreparation；两次取消后 Move 存活，未断线 |
| 53316 宙光紊乱 | branch0 accepted、伤害 | 5 段结果和 102128 = HP 扣减 |
| 53334 巨神崩落 | branch1 accepted、伤害 | 9 段结果：4×53334 + 5×53335，合计 508746 = HP 扣减；目标 Buff 53304、53335、122604；同时创建 `skill=53335` 地面场 |
| 53335 星陨之地 | 直接施放 refused | `skill-learning-NotRegistered`；但由 53334 实际触发执行 |
| 53317 大秘仪境 | branch1 refused | `spell/53317: original66..68-additional-effect-stage-unqualified: raw66=122649, raw67=100, raw68=50` |
| 53310–53315 | refused | `skill-learning-NotRegistered`（无学习来源） |
| 53318–53323 | refused | 同上；需专精 branch0/1 的 2304 替换，而 base 未注册时替换被撤销 |
| 23075 武器 | 装备/属性重建失败 | `Transferred permanent attribute parameter is not finite numeric data: effect=76519; macro=2215; slot=3` |

注册向量（旧构建，level85、无专精）：53301–53309 + 62005/62006/62009/62029。  
证据目录：`work/logs/20261017/starball-native-104345`（baseline）、`starball-native-105006`（branch0）、`starball-native-104835`（branch1）、`starball-native-104239`（smoke）、`starball-native-104133`（23075 失败现场）。

## 本次源码修复

### A. 基础星曜解放 selector35 自动注册

- 文件：`src/server/Shared/Impact.Gameplay.Core/Persistence/ClientData/ClientSkillCatalog.cs`
- 规则：`kind==2 && C_Spell原32==35` 的当前职业定义纳入 initial/level 注册；不按技能 ID 列表。
- 依据：六个 base 解放均为 level1、bit37 被普通过滤排除；全库 68k C_Enchant 无任何 2301 授予，仅 expert 2304 以它们为“已学 base”做 53310→53318 等替换；客户端 wheel 需要六项已学。selector36 高级变体仍不自动注册，只由 expert 替换获得。
- 验证：源码逻辑离线 synthetic 用例通过；20:00 部署后的登录向量实际出现 53310–53315（见 `starball-native-115937` 的 registrations）。
- 边界：这是本地类别候选，未证明官服注册路径；原66..68 rider 仍需单独处理（见下）。

### B. C_Spell 原66..68 附加根阶段

- 文件：`CurrentTargetedSkillDefinition.cs`、`ClientTargetedSkillCatalog.cs`、`PlayerSkillExecutionAdapter.cs`、`SharedScenePlayerTargetSkill.cs`
- 现行为：
  - Catalog 只映射“单效果ID + 概率100 + 时长0..32767”形状；空/全零无附加根；其他形状/多值/非法继续在扣资源前拒绝。
  - 执行层只把“单条普通属性宏”program 认定为 caster→caster self root；在施法接纳的同一 plan 生成后、pending/冷却/主根效果之前提交，失败则整次施法拒绝。
  - linked/biology 路线继续拒绝，避免只执行主根的部分执行。
- 验证：in-process（真实 Catalog + 程序编译器）全绿；53317 AdditionalRootEffects=(122649,100,50)、主根 53317 program Gaps=0；122649 program 为单条 2180 属性、无其他通道；42 条非空原66统计：形状接纳41、拒绝1，执行放行3（53317/51205/52813，均为同一 `2180 50` 形状），其余38条执行层明确拒绝。
- 边界：11133 等条件/多属性 program 不属于“单属性”门；星曜解放 rider 因此仍被拒（见剩余缺口）。

### C. 武器效果 76519 属性投影空参数容错

- 文件：`src/server/Shared/Impact.Gameplay.Core/Domain/PlayerCombatEquipmentProjection.cs`
- 空参数按原生数值 0 处理，非空非法值仍明确拒绝；不再让 `effect=76519;macro=2215;slot=3` 的尾部空参数使整次永久属性投影抛异常。
- 验证：五宿主必要增量构建通过；实机装备 23075 的最终验证待完成。

## 构建与部署

- 修复后五宿主增量构建：`dotnet build Hxsy.ServiceFoundation.slnf --no-restore` → 0 警告 0 错误（多次，最终 20:0x 批次）。
- `server:reuse:check`（6 个被改生产文件）→ PASS。
- 用户批准后执行：停服（Archive 最后，正常 Drained/stopped，未强制终止）→ 刷新 build pins → 完整 deploy → up；五服务全部 Ready，6545–6548 监听，Gateway `/health` 200 ready。
- 部署快照/构建哈希见 `work/logs/20261017/starball-fix-build.json`、`starball-deploy-*.log`、`starball-deploy-status.json`。
- **注意**：部署期间另一会话恢复编辑同一批共享 Core 文件，最终源码状态出现对方在途改动和编译错误；本次未再构建/部署，避免与其冲突。

## 部署后部分复测（未完成）

20:00 部署构建（A+B+C）上重跑 baseline：53301–53309 仍全部 accepted；登录已注册 53310–53315；但 53310/53311 被 `additional-root-effect11133: original66..68-recipient-or-stage-unqualified` 拒绝。原因是六种解放自身都带附加根 11133（条件+属性，prob100、duration150），不属于 B 的单属性门。

针对该 rider 的后续补丁已写入工作区（selector35/36 的条件自属性 program 作为 caster self rider，条件不满足时按 no-op 允许主根执行），但**未构建、未部署、未实机验证**；随后因另一会话继续编辑共享文件而停止。证据目录 `work/logs/20261017/starball-native-115937`（baseline 前 10 项后中止）。

## 剩余缺口

1. 星曜解放 rider `11133` 的受体/阶段尚未定论；工作区补丁是本地候选，需构建+实机确认。
2. 53317 的新构建实机复测未执行（离线验证通过）。
3. 53318–53323 需在 expert branch0/1（等级 60–89）实机确认 2304 替换后施放；本次未在最终构建执行。
4. 53335 只通过 53334 触发验证，直接施放仍无学习来源。
5. 23075 实机装备/属性重建未完成最终验证。
6. 无图形客户端：动作/图标/特效、真实组队/PVP、连续施法手感不在本次通过范围。

## 证据索引

- 探针与入口：`tests/Impact.Server.Tests/FiveServiceLiveProtocolTests.Starball.cs`、`Program.cs` 的 `--live-starball-dummy`、`Taskfile.yml` 的 `server:starball:wire`。
- 数据包：`work/exports/starball-live-20261017/{data.json,notes.md}`。
- 离线验证：`work/build/starball-wire/extra-root-verify/`（53317 附加根/主根）、`work/logs/20261017/starball-offline-tests.log`（A 的 synthetic 断言已跑过，后续失败来自并发会话的其它模块）。
- 实机证据：`work/logs/20261017/starball-native-104345`、`104835`、`105006`、`104239`、`115937`。
- 构建/部署：`work/logs/20261017/starball-fix-build*.log`、`starball-test-build.log`、`starball-deploy-stop.log`、`starball-deploy-pins.log`、`starball-deploy-copy.log`、`starball-deploy-up.log`、`starball-deploy-status.json`、`starball-fix-build.json`。
- 修复前数据/学习来源：`work/exports/starball-live-20261017/notes.md` 第 3 节。
