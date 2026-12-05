# 玩家目标缓存、怪物最终属性候选与当前结果协议接入（B16/I12）

> 2026-10-09 文档校正：本页实现/未接入清单限定标题所示批次；后续成功提交和请求闭环见[B18自动攻击](../scene/automatic-ordinary-combat-adaptation-b18-20261009.md)、[B23请求成功子链](four-request-chain-b23-20261009.md)及[B28战斗修复](combat-live-fixes-b28-20261009.md)。仅内部TryDamage测试、结果缓存或候选公式通过不等于所有玩家技能和实机画面完成；旧拒绝与测试结果保留原时点。

日期：2026-10-09。实际Zone注册现在携带玩家防御/闪躲的不可变、有来源缓存；已提交profile更新和HP更新共用场景gate。
缓存或等级改变会取消未结算攻击，HP单独变化及相同值的profile副本不取消。
本轮另补V15普通空战斗效果最终属性计算器，并实现当前S45144独立codec。
动作资格、普通起手/结果生产及每连接HP发布协同仍待闭合，没有开启自动普攻。

## 样本与证据

| 对象 | 身份 / 使用范围 |
| --- | --- |
| 当前Impact `game.bin` | 18.0.1.58，base `0x140000000`，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，MCP13336 |
| 当前资源索引 | SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |
| 规范SQLite | `work/runtime/sqlite/impact_client_18_0_1_58.db`，SHA-256 `9908f98271133d27f19449c094d03af662a6610029b0166e162b80caf4c0e949` |
| V15 `ZoneServer` | base `0x400000`，SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，MCP13338；仅业务候选 |
| V15 ZIP | SHA-256 `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d` |

两端本阶段分别执行规定的`ida:check`，实际查询断言模块、base和完整哈希。
新MCP原件由各研究报告登记，root只复用实际响应和当前源代码；没有切换数据库、绕过MCP或猜测Mission端口。
当前属性布局复用[B15实际面板证据](../character/player-combat-attributes-b15-20261009.md)：
S8825 handler `0x1404D08C0`分别把+36/+40复制到PlayerData+36/+40；实际EquipmentWnd标签和控件链
`0x140C706D0`→`0x140C84140`→`0x140C8B900`→`0x140C88F30`→`0x140C7FE00`
在cache branch +200启用时按signed int32读取防御/闪躲，精确读指令为`0x140C8014F`/`0x140C801B2`。
+200完整业务语义和动态装备/效果最终属性算法仍待验证，没有移植客户端点数预览作为服务端算法。

## 玩家快照与攻击失效

`PlayerCombatCacheSnapshot.TryCreate`复制`CharacterInitialProfile.DerivedField36/40`原始无符号值并提供nonnegative signed解释。
保留旧JSON属性名、旧缺省值和S8825 unsigned线格式。明确0是已知数值；高位造成signed-negative则拒绝snapshot，不夹0。
当前仅接受class mask4、level1和`Impact58ObservedLevelOneClass4`来源。58/49仍为现有本地baseline，
字段标签已确认不等于baseline数值、其他职业/等级或装备效果公式都已验证。
未知来源不妨碍已有登录，但不提供合格缓存。`ToCandidateTarget`的ValidLevel必须由调用方另行提供并校验1..100，
不从Level、FFFF哨兵或ActorFlags推断目标正常、免疫或觉醒资格。

实际调用链：

```text
ZoneSession reconciles persisted progress/recovery
  -> TryCreate(profile)
  -> SharedSceneInstance.RegisterPlayer(..., cache)
     新租约具有自己的cache和revision，不能继承旧连接

CommitRecovery -> TryCommitPlayerHealth
  -> SQLite Advance uses shared current HP
  -> 构造完整result -> transaction.Commit -> 返回带CommittedProfile的receipt
  -> 在同一gate校验HP/MaxHP/Level与receipt一致
  -> 更新Level/cache；值改变才提高revision
  -> CommitHealth -> UpdateActors
     当前target revision不同于plan捕获值时，取消未结算plan
```

`ScenePersistedHealth.CommittedProfile`是可选尾项，旧HP-only调用保持原cache。
资格失效时清空cache且提高revision；新值相同则不会因为新record实例或HP变化取消攻击。
计划仍绑定源incarnation、目标Guid租约、世界实例与有序deadline。
回调必须在SQLite提交前校验并构造完整receipt，提交后正常返回；commit-then-throw/无效返回仍需要独立协调，
不能宣称数据库一定回滚。恢复路径本轮把result构造移到commit前，存储校验本已拒绝level0/MaxHP0。
独立review发现伤害store此前未拒绝level0；本轮增加提交前校验和真实SQLite回归，
避免profile-bearing receipt在数据库提交后才因level0失败。
装备强化目前只改金币与装备状态，并未计算这些最终属性；未来完整属性变化必须走相同事务/缓存职责。

## 怪物属性候选与当前结果

新`CandidateBiologyAttributeCalculator`只接当前八项typed资料与显式ordinary/low-level/empty-effects分支，
不读取RawFields，也不把未知效果当空。V15参数P10=130/P11=0按显式参考默认值传入。
四项base保留signed32→float32→乘1000→除1000→lroundf→最终clamp顺序；不能将空效果约掉成直接整数clamp。
例如8,589,973经过该链为8,589,974。原25/26任何parsed0都触发template缺省，不只原始空串。
最终CriticalDamage getter夹0..300，伤害模块另有100..300范围；Hit夹0..75。
超signed输入/round结果、高等级、特殊模板、未知分支及非有限参数明确拒绝。
完整调用链、地址与覆盖见[B16 V15最终属性研究](../scene/biology-final-attributes-candidate-b16-20261009.md)。

`SceneAuditReport`在显式空效果审计假设下展示最终候选属性，并用其FinalRecover计算间隔，替换此前raw直接clamp。
审计结果不授予实时空效果、目标状态或模型动作资格，也没有按这些数值周期扣血。

当前S45144已闭合实际reader/dispatcher/bridge/target虚槽/cache producer，键0先改变客户端HP，随后缓存显示量。
独立codec保留source/target、Field40、AttributeKey、signed增量数组及flags；不默认普通flags或插入wire sequence。
同一变化未来不能再经S53742重复发HP增量；当前每连接baseline更新与攻击结果发布仍需统一。
缓存同时存在hittextkey与本地deadline fallback，不能由显示时序推断全部普通攻击资格。
见[当前协议](../../snapshots/20261016/protocols/melee-attribute-result.18.0.1.58.md)与[B16结果研究](ordinary-attack-result-cache-b16-20261009.md)。

当前实际模型loader先读KFM中的NIF名称再加载NIF，Motion key应核实际NIF。
本批依当前parser证明读取S002选中的8个同版本KFM，实际NIF basename均与原KFM stem相同，覆盖53处普通怪；
这8项静态关联已确认，全集及实例动作资格不能因此升级。规范库尚无独立KFM/NIF映射来源，
下一接入需补充入库/接口；现有catalog仍保留同stem候选解释，不用raw JSON作为并行运行数据源。
manager+304默认清0及state3清0x10不等于置位writer或另一动作家族已确认。
见[B16实际模型加载与选中KFM证据](../scene/model-ordinary-action-family-b16-20261009.md)，保持动作资格缺口，不回退制造命中。

## RMI与验证

V15 Zone scoped注册1212项（PC863、Mission287、ZoneWorld47、Ticket4、GMTool11；CGI2不在网络范围）；
Impact scoped注册1140项（Login9、World139、Zone992；去作用域后1129个不同wire数字）。
PC对照保持11业务确认/46业务候选/769顺序结构候选/37未映射，覆盖全部863；新S45144当前语义不自动建立旧版业务锚点。
当前注解由105增至106并更新S8825两个标签。comparison-v7保存新覆盖及独立校验，comparison-v6原件保留。

本轮最终测试、scene audit、规范库哈希与运行副本观察由
`work/exports/18.0.1.58_21b311448cd9/ordinary-attack-cache-b16-20261009/batch-final-validation.json`登记。
修正level0提交前校验后，最终`uv run --frozen task check`退出0，70组注册回归全部PASS，canonical未SKIP。
日志`work/logs/20261009/ordinary-attack-b16-check-recheck.log`；root缓存失效、旧JSON及实际Zone恢复桥接回归已执行。
生产scene audit退出0，53处/22定义都有六项空效果候选Final，391/68/338静态/42AI、53模型/47基础timeline/44切片保持。
更新前最终preflight核B15 PID20804准确DLL、0个Established且无game；新PID21996已核ready、6545–6548监听、stderr空且0连接。
运行/构建DLL SHA-256同为`d7de5bd6a4de4decec4699dc16764d097590ca5548dfcd334ba36226f292537f`，规范DB保持；
comparison-v7导出及独立复核退出0，106项注解，旧v6未覆盖。运行观察没有替代客户端画面验收。
木箱土堆静止、出生条件基础修正、死亡清理与简单NPC对话/开窗回归继续保留；
任务/活动阶段、数量补刷、完整自动AI攻击、复杂NPC脚本及原生实机验收仍未完成，持续目标保持active。
