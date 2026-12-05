# 星天球命运选定施法断线修复（2026-10-16）

## 现场与确认范围

用户反馈第三个技能施放后直接断线。实际Map日志定位到C41097、inputPrefix74的未处理`FormatException: The input string '' was not in a correct format.`，随后连接退休；Gateway记录IOException。现场原件为`work/logs/20261015/services/map/d5c252ea86cb4d809dd9c65bd156adeb/`及对应Gateway日志，日志日期表示运行批次，不是本报告日期。

经既有GM只读Archive入口查询角色与HotbarRead，确认是星天球、等级2，第一栏第三格保存值`06000D03D000D03D`，技能编号0xD03D=53309，即「命运选定」。没有启动GM、直连业务PG、变更角色或写入快捷栏。现场旧异常日志未保留请求skillId和完整调用栈；快捷栏与以下实际资料复现共同确认本次修复目标，不将旧日志补写成原本已有堆栈。

## 根因与公共修复

当前规范库`work/runtime/sqlite/impact_client_18_0_1_58.db`经原有ClientResourceCatalog读取，客户端SHA-256为`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，资源索引SHA-256为`0431e1d50d560187623aab5d0661660fdc22cb6409193840025d43388`；定义按原始client_id查询。当前C_Spell原10已经映射为`client_cast_interval_tenths_raw`，本次不新增字段语义或迁移。

53309的原10为空，selector为34，准备时间原37为15。此前Map施法资格入口和旧组合兼容入口直接`float.Parse(definition.ClientCastIntervalTenthsRaw)`，在调用时间Catalog前就抛异常；Map原生输入最外层将异常沿FIFO传播并退休连接。星天球常规技能53303原10为8，因此仅检查普通伤害技能无法覆盖这个故障。

改动均按公共能力处理，没有53309/职业ID白名单：

- `ClientPlayerSkillTimingCatalog.TryReadCastGateTenths`统一读取原10。空值按既有Spell数值读取约定为0；非空坏值、NaN、Infinity、负值及超出signed WORD范围明确拒绝；有效数值保留原lroundf候选舍入规则。
- Map、旧组合兼容入口和时间Catalog自身共用该读取，不再提前Parse后绕过Catalog验证。不通过时返回技能拒绝，不构造执行/资源提案。
- 准备准入补齐已支持的selector34，与既有`TryCreatePreparation`保持一致；否则空字段修好后命运选定仍会因仅允许selector8的旧检查被拒绝。仍要求当前准备资料、动作和显式资格，不放宽其它未知selector。
- Map初次资格检查及真实参与者预约内的复核共用窄异常边界，只将FormatException/OverflowException转换为有skillId和完整堆栈的施法拒绝。没有捕获并伪造执行/提交后的成功，也不重放已提交资产。
- 原生输入最外层保留完整异常栈，原有连接/协议故障退休规则保持；今后不只记录类型和空字符串，避免再次丢失首个失败位置。

修改范围为公共Timing Catalog、Map TargetSkills、旧Game SceneCompatibility对应调用和Map原生输入诊断四个文件。工作区已有五服务与公共资格复核改动按区域保留，未覆盖整文件。

## 验证和运行边界

实际故障只做最小复现，没有运行全量/模块回归：

- 修前使用当前53309原10执行原Parse表达式，可复现同文FormatException。
- 修后使用实际53303/53309定义，隔离的明确属性缓存夹具验证公共时间入口：53303间隔8、53309间隔0；53309准备15个十分之一秒，根程序无编译缺口。夹具不授予职业/学习或武器资格，不冒充实际角色整条施法验收。
- 非空坏值、NaN、Infinity、负值和越界间隔均明确拒绝；四体型Motion键读取保留原数据，无数值回退。
- `Impact.MapHost`及`Impact.GameHost`必要增量编译均0警告/0错误；四个修改生产文件的`server:reuse:check`通过。未编译正式测试项目。

复现源码在`work/tmp/starball-skill-repro/`，最终结果在`work/exports/starball-cast-disconnect-20261016/repro.log`。准备修复为当前资料/现有公共流程一致性修复，没有使用V15同号推断，没有访问IDA或改变数据库。

**本次尚未部署、停服、复制运行构建或重启。** 原五服务运行副本不因源码编译自动更新。待运行更新后复测实际第三格：持续准备/短按取消、技能轮换、重复输入、普通伤害技能连续施放和连接存活；其余资源/Buff/队伍组合继续留集中测试。最小复现和编译不代表客户端断线已完成实机验收。

## 后续部署（2026-10-16）

用户随后授权部署。为使其余宿主的公共依赖与本批一致，执行一次 `services:build` 生产依赖图增量构建，0警告/0错误，未编译测试项目或重复运行回归。证据目录为 `work/exports/starball-deployment-20261016/`。

首次 `services:stop -- all` 未完成：Gateway、Login、Game、Map均沿原根报告Drained、PendingOperations=0、UnresolvedOperations=0；Map在Quiesce阶段返回 `Application quiesce did not complete: InvalidOperationException`，保留RecoveryRequired。认证复查中Login、Game、Gateway仍为Draining、准入关闭；Archive保留Ready。Map原进程27184仍存活，运行副本未替换，未刷新构建pin。原始 `stop.log`、`drain-status.log` 和摘要 `drain-summary.json` 保留失败现场。

源码检查发现，Map退出先执行原生命令调度器Dispose；该调度器会对隔离或未知提交的owner抛InvalidOperationException。先前施法异常与此候选相符，但旧生命周期诊断没有完整堆栈，不能将候选写成已确认故障位置。旧宿主保留失败的Stop任务，公共管理器没有把该任务重置为成功的恢复入口；不通过修改租约/排空记录或覆盖运行DLL伪造正常退出。已向用户申请单独授权异常终止旧Map后继续发布；授权前保持现场，不能宣称部署完成或最终保存已验收。

### 授权恢复与发布完成

用户明确回复“授权异常终止旧 Map，继续部署”。核对旧Map的PID27184、启动ticks639276763298562443、实例d5c252ea-86cb-4d80-9dd9-c65bd156adeb及原快照命令行均一致后，异常终止该进程并确认退出。Game、Login、Gateway分别沿首次排空的原操作根正常停止；确认旧Map进程退出且独占进程租约已释放后，将原Map状态及排空日志移至证据目录 `map-abnormal-retirement/retired.state.json`、`retired.drain.json`。原状态仍保留RecoveryRequired、SafelyStopped=false，不改写正常停服成功。随后Archive最后正常排空退出。本批包含一次经授权的异常终止，不能记为五服务全部正常停服或故障恢复验收。

复用前次已成功的生产图构建，没有再次编译。全部停服后刷新原配置的构建身份pin，保留PG目标、密钥和部署身份；`services:config:applications`最初使用Windows PowerShell时因Get-FileHash不可用失败，尚未写入应用pin。随后以PowerShell7调用同一 `configure_services.ps1 -RefreshBuildPins` 完成配置，未修改Taskfile或运行数据。执行 `services:deploy -- all` 复制完整五宿主及依赖，再执行 `services:up` 按依赖顺序启动。

发布后的认证状态为五服务Ready、AdmitsNewWork=true、UnresolvedOperations=0；Archive健康查询当时Pending=1，其余四个Pending=0，不将健康查询自身计数记为未决事务。当前进程与实例：

| 服务 | PID | 实例 |
| --- | --- | --- |
| Archive | 31576 | 1519b505-27e4-4591-918d-429a1ab92678 |
| Login | 28980 | 1b4a3013-0b22-466e-a007-68ca98a8cf1b |
| Game | 1892 | a3c26653-5087-4627-91cd-ace721526b55 |
| Map | 32092 | d52355eb-6af2-44b8-8d30-474b3ae7ccc4 |
| Gateway | 31552 | b2df78bf-8490-4fad-a170-ca23c4b54f94 |

已逐文件核对五个运行快照共196个文件与完整构建一致，并核对存活进程的启动身份和实际快照命令行。Archive、Game、Map的 `Impact.Gameplay.Core.dll` SHA-256均为 `a93305ff89327c17924177bb2f6fc870d265f1aef5f5ecafbb2dac2a50847904`；Map的 `Impact.Map.dll` 为 `3dc41ea1bb266925d5c48d11bb1446e1bbfd27549ec57b661970625742e14d68`。Gateway进程31552实际监听6545–6548，五服务各自配置的管理端口也与所属PID一致，`http://127.0.0.1:6545/health` 返回 `status=ready`。五个新实例stderr均为空。

证据包括 `config-pins-pwsh.log`、`deploy.log`、`start.log`、`status.log`、`ready-summary.json`、`runtime-files.json`、`runtime-identities.json`、`listeners.json`及 `http-health.json`。没有执行PG结构升级、数据库探针、数据修复或回归测试；本批只发布并检查运行身份、完整依赖、端口与健康。命运选定准备、取消及连续施法是否仍断线，仍待真实客户端重新连接后复测；本次健康结果不替代实机验收。
