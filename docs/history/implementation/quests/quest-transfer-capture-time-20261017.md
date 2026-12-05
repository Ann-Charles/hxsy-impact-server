# 任务传送原始时间丢失导致Map准备拒绝（2026-10-17）

## 运行故障与原因

用户报告全量部署后仍卡住。2026-10-17 16:29读取实际五服务认证inspect及当前实例日志，运行实例已经是16:26的一批，不能沿用15:36部署记录里的PID。当前角色2807（账号161）在S002连续三次GameBusiness传送准备被Map拒绝：

- `a3df8531d8b844449843a6a9a323967b`
- `7bdd4938e40244adb8e92b252b7436f0`
- `e83f405392254187860cd04a8e9be1d0`

原诊断：`Rejected before participant preparation: Transfer changed the canonical destination, instance, landing or original capture time.`。Map已加载S622、17个生成器、pendingHooks=0；此次实际阻断发生在进入共同准备阶段，不是首领护血或死亡根。原始实例及路径在`work/logs/20261017/quest-dungeon-stuck-inspect.json`；日志保留在对应Game/Map实例目录，没有修改真实任务状态或用GM传送绕过。

公共调用链为Map `CaptureBusinessFacts`固定CapturedUtcMs/OperationId → GameMapBridge构造GameQuestSceneFacts → GameQuestBusiness → NativeQuestStore.PlanOperationMemory → QuestMemoryEffectsContext → 注册的Transport内存handler → SceneTransferStore.PlanMemory → Map PrepareBusinessTransferDestination。

问题是中间任务事实/内存效果上下文未携带原时间和来源。PlanMemory重新读取UtcNow并生成Guid，Map用原始CapturedUtcMs校验同一提案，导致时间不一致而拒绝。

## 时间校验的目的及修复

时间属于服务端本次操作的固定输入；它和角色、目的地、实例、落点共同约束传送提案/位置checkpoint。它校验同一次操作的结果一致性，不是客户端校时、几毫秒内完成限制或当前时间新鲜度检查。合法排队/规划延迟不会改变原CapturedUtcMs。

修复：

- GameQuestSceneFacts.Capture统一从实际MapGameBusinessRequest提取原时间/OperationId、NPC权威、技能和经验事实；生产桥与故障复现共用该提取入口。
- GameQuestBusiness传给NativeQuestStore.PlanOperationMemory，再进入QuestMemoryEffectsContext的SourceIdentity/CapturedUtcMs，涵盖接取和交付的公共效果规划。
- SceneTransferStore.PlanMemory优先显式输入，其次上下文固定输入；现代任务不再重新采时/换根。无Map来源的既有兼容调用保留旧本地fallback，没有擅自将它们伪装成Map固定来源。
- Map原目的地、实例、落点、原始时间严格校验保持原样，未知目标资格也未放宽。生产代码无3243、2807等ID分支。

原组件测试只验证目的地资格/PlanMemory或正常战斗→领奖，没有通过现代任务接取的实际Map共同准备，因此漏检这条跨层事实传递。新复现补的是该缺失边界。

## 最小复现与检查

`MapRuntimeProductionRetirementTests.QuestTransferPreparation`使用当前规范资源身份、当前S002真实NPC10221、实际MapRuntime入场/原生初始化/可见性/来源捕获，GameQuestBusiness原3243接取规划，再进入实际Map参与者准备。复现结束用原共同Abort和角色退休收回夹具，不改变运行服务、PG或真实角色。

- `quest-transfer-capture-before-4.log/.err`：修前准确复现相同Map拒绝，最终selected=1 passed=0 failed=1；没有以目的地查询通过代替准备通过。
- `quest-transfer-capture-after-2.log/.err`：修后selected=1 passed=1 failed=0。原时间/root保持一致，Map共同准备及重放成立；时间+1ms、错误实例和落点仍被实际准备入口拒绝。
- 之前before/before-2/before-3是夹具入场view缺少精确快照/allowance而失败，after第一轮为夹具重复用直接view和increment准备导致replay不一致；原失败保留，已修夹具，没有为此修改Map生产校验。
- 必要测试工程/依赖增量编译与五服务一次必要完整生产依赖图增量构建均0警告/0错误。修改5个服务端文件reuse通过；未确认静态列语义，无DB字段迁移。
- Task入口`server:quest:transfer:capture:repro`只执行已有构建中的本故障组。没有全量测试/历史审计/全库探针，也没有因部署重跑已通过组。

该复现验证实际Map输入到参与者准备，夹具随后共同Abort；不冒充已测试跨进程传送票据、到达确认或后续整场战斗/客户端演出。

## 更新运行服务

沿用本聊天用户“全量部署一下吧”的明确授权，修复同一次部署后发现的阻断；没有新增权限请求。核对无并发manager操作后，执行一次生产依赖图增量构建 → `down all`五个stopped=true/forced=false → 停服后刷新build pins → `deploy all`完整依赖 → 隐藏管理器`up all`（退出码0） → 最终认证inspect/全文件hash/端口和HTTP健康。

完成时间：2026-10-17T16:37:59+08:00。无DDL、业务任务重置/补丁、GM/登录器/客户端/IDA更新或额外备份。

| 服务 | PID | 实例 | 宿主SHA-256 | 完整文件 |
| --- | --- | --- | --- | --- |
| archive | 6916 | `977587ee-9c86-4be2-a65e-5f8f018dab71` | `bb6f6572ba426097cf5f40acd203387f66c36a55d61a6d4d3eb6935afcd11023` | 54 |
| login | 39668 | `d5b023cc-352f-4807-b960-b5685bc48a02` | `d7ac603e52a4155a154e8b598aba40001a58539ff9aad1a33d4b5f7108944762` | 15 |
| game | 40740 | `56aae898-454a-40ee-868b-67ca9e29ab40` | `120e6aa5c64ddbef633275863522cbb7a382c1a52048bd9940ad0ad98d5b1e7a` | 58 |
| map | 33352 | `d9b206c4-cd20-4c09-8358-d6e6bc13aa9a` | `6f1ca40e1c6a52e987bcbb0aca5f266ef2866c5220f223a38354462b81eb6f0a` | 52 |
| gateway | 20780 | `ef85e8ab-63bc-4f08-a7d7-5330578716e2` | `fbf1270cb902b51e7cf1d2862aa3846596ddd589074c60f9e668b23b9a432276` | 17 |

五服务均running/ready/authenticated=true，UnresolvedOperations=0；196个完整文件与对应构建逐一hash一致，宿主hash与health/build pin一致。Gateway监听127.0.0.1:6545–6548；管理6601–6605按真实服务归属；6545/health返回ready。

Archive/Login/Map/Gateway stderr为空。Game冷启动存在与前批相同的GameConfigurationRead初始化重试（kernel/准确Map桥尚未就绪，原stderr24900字节），之后进入Ready；原异常保留，不冒称启动零错误。没有本次任务传送拒绝的新实机验收记录。

部署原件：`work/logs/20261017/quest-transfer-capture-{deploy-before,deploy-final,files,ports,http-health}.json`、`{fleet-build,down,pins,copy,up}.log/.err`，限定必要健康/文件检查。源码已运行更新；用户重新登录后的实际3243接取/进入、后续战斗/领奖/重登仍待实机。原故障发生在参与者准备前拒绝，无需为此重置/强制推进任务。

改前在用正文保存在`docs/history/snapshots/20261017/quest-transfer-capture/`。前批组件通过、发布与真实拒绝分别保留，不回填为旧版曾完整通关。
