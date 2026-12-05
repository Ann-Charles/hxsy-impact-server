# Buff 生命周期与公共状态出口整合

日期：2026-10-10。范围：当前 C# 服务端已支持的物品持续恢复、普通战斗效果与 Fury 显示。
按用户要求自主解决交叉事项，直接维护文档，只做 Buff 和直接受影响链路的定向验证。

## 已确认：公共生命周期出口

新增 `Domain/BuffDisplayLifecycle.cs` 与 `Hosting/BuffStatePublisher.cs`。
每个观察连接共享一个 publisher，物品、战斗和 Fury 适配器提交完整来源快照，
统一生成新增、刷新、来源替换、移除及延迟 UI 清理；不再分别维护显示期限或清理队列。

| 共用描述 | 含义与约束 |
| --- | --- |
| `BuffSourceKind` | 来源类别，不按物品/技能 ID 选择成功分支 |
| `BuffSourceIdentity` | 类别、角色 incarnation/lease、业务实例 origin；持久行、效果实例、Fury 档位分别提供原始身份 |
| `EffectId / SourceKey` | 当前资源客户端效果 ID 与已资格化原生来源键；持久行 ID 不作为 sourceKey |
| `Clock / DeadlineTicks` | 持久恢复使用 UTC 期限，战斗使用场景期限；永久状态明确为 null |
| `Presentation` | 来源提供已确认的 stack/group/辅助元数据；战斗不借用药水/Fury 默认值 |
| `MultipleSources / Generation` | 消费已有具名当前效果定义和已提交实例变化，不另建白名单或数据副本 |

调用链：`已提交来源状态 → BuffDisplayState → BuffDisplayLifecycle.Prepare → BuffStatePublisher → BuffPackets → GameConnection`。
只有全批资格、身份、时长和来源冲突检查成功后才开始发送；发送全部成功后提交显示基线。
共同 publisher 的信号量串行化跨来源发布，不持有 SQLite/world 事务，不回调场景或重执行业务。
发送失败可以重新同步状态；不能再次扣物、回血或执行效果图。

到期由业务权威完成后传入缺失的实例，统一出口不会仅因图标 TTL 到零而跳过最终 tick、End 宏或属性回滚。
相同实例刷新比较期限、元数据和 generation，普通观察不会不断重置倒计时。
更换业务实例但复用同一原生槽位时只发新增/覆盖；原生 sourceKey 更换则先移除旧键，再新增新键。

## 已确认的原生边界与候选时序

沿用既有 Impact .58 MCP 证据，不在本批声称新做二进制验证：
`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，base `0x140000000`。
S28356 删除器 `1404CCAC0` 同时删除 effect-wide secondary index；
S28336 链 `141130330 → 14116FB20 → 14040A2D0 → 1403EC1E0/1404CD0D0` 也按 effect 清次索引并发 event230。
BuffWnd `140746E10/140747EA0/140748DE0` 的 dirty/缓存关系，见[原证据与实机失败记录](buff-expiry-icon-20261010.md)。

因此所有接入来源采用同一算法：

1. S28356 立即删除准确 sourceKey，保存相同角色实例/effect/revision 的待清理记录。
2. 其他来源仍存活时，按其原期限和显式元数据重发 S17501，恢复被删除的次索引。
3. 同 effect 的任一活来源或新增来源都取消旧 S28336；来源迁移不再紧邻发送 effect-wide 清理。
4. 最后一来源移除后，场景计时器后续轮次最早250ms发送 S28336，沿用原 revision。
5. AOI 离开、原生实体未注册、角色租约更换时丢弃旧显示/清理；连接关闭清空全部延迟工作。

250ms 是本地候选展示策略，不是当前客户端协议字段或帧耗时保证；本批把已有药水候选时序统一应用到战斗/Fury/复活。
不启动新后台任务、不在发布锁中睡眠。真实客户端最后图标消失仍待实机确认，不能由 TCP PASS 推定。

同角色/effect 的多个来源必须全部通过 `MultipleSources` 资格且 native sourceKey 不重复；
跨来源不满足这一条件时返回含 actor/effect 的诊断，不臆测优先级、合并层数或静默选一个来源。

## 事务、死亡与重入

- 物品恢复保留 `ItemUseStore.Advance` 的持久调度、最终 HP 提交和场景健康桥接。
  死亡时不恢复 HP，但期限继续推进；保留既有策略，不凭展示重构臆测所有药水死亡即清空。
  同 effect 消费保持一条持久恢复行并刷新 schedule；离线结算及重登仅恢复剩余时长。
- 战斗保留 `CandidateCombatEffectLifecycle/Clock/Runtime` 的候选层数、互斥、周期、End/rollback，
  以及 `SharedSceneCombatBuffs` 的事务内元数据预检和提交绑定。
  出口只读取已提交实例，使用原 scene deadline；死亡/复活的权威清理经同一状态出口发布。
- Fury 保留当前资源定义、永久 -2 哨兵、档位算法、面板提交和 own-player 限制；仅移除自己的显示状态维护。
- `nativeCombatAttributeOwners` 的原生注册 incarnation 校验也用于 Buff，避免旧实体移除/新实体出生窗口发错角色。

本批没有迁移业务 schema、改动持久化语义或修改原生消息布局，也没有将 V15 算法宣称为当前 Impact 完整算法。

## 当前资源核对与字段缺口

只读核对规范库 `work/runtime/sqlite/impact_client_18_0_1_58.db` 的 source_tables、source_layouts 和 field_dictionary。
packageindex SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。

| 来源 | 原始列数 / 记录数 | SHA-256 |
| --- | --- | --- |
| C_Enchant.ini | 63 / 68061 | `a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4` |
| C_Item.ini | 69 / 26785 | `908273c8e15d92cec1c472dfa61404400fde543d284a01a128dbfba55ad5987e` |
| C_Spell.ini | 87 / 18135 | `aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04` |

本批通过现有只读 Catalog/具名业务定义消费，不新增匿名列 SQL、硬编码数值或平行 CSV/JSON 资料。
字典中 C_Enchant 原8/9/38..41/43/44仍为 unverified；已有 Catalog 的布局/候选解释不能自动提升为字典 confirmed。
登记此证据缺口，后续核验当前消费者后必须同批更新具名 SQL 列、字典、导入与定向验证，不能仅换查询别名。
本批没有新增字段语义确认或修改规范库，之前15个已确认语义列保持。

## 验证与运行记录

独立构建 `work/build/buff-lifecycle-20261010/`；最终0警告/0错误。
12组分批定向入口覆盖公共生命周期、原生 codec、恢复 Store/TCP、GM/复活、战斗层数/时钟、移动控制、AOI、效果伤害及普通/有序技能与 Fury。
不是全量服务端测试。新断言覆盖 effect-wide 索引恢复、跨来源重加取消清理、时钟隔离、永久期限、重复/失效发布、发送未成功不更新显示基线。
药水自然到期仍通过真实 TCP 收包时钟核对延迟；技能/Fury用独立可控发布时钟核对延迟边界，无测试 sleeps。

日志：`work/logs/20261010/buff-lifecycle/build.log`、`directed-batch.log`、`lifecycle-tests.log`、`test-summary.json`、`scoped-checks.log`。
最终12组逐组PASS记录在 test-summary.json；首轮公共生命周期的独立解包断言误用了sourceKey偏移26，
按现有原生34字节布局修正为25，增加最后多来源批次断言后只重跑该组通过。其余11组对应业务源码未再修改，不重复执行。
公共入口新增 `uv run --frozen task server:buff:check`，私有构建并只运行同12组；不触发 `server:test` 或全量 check。

## 已完成运行副本更新（17:00核查）

| 项目 | 核查结果 |
| --- | --- |
| 旧服务 | PID17172，16:25副本；更新前再次确认0在线角色及保存状态/PID身份未变 |
| 新服务 | PID29520，2026-10-10 16:59:38 +08启动，17:00:00监听完成 |
| 私有运行DLL | `work/runtime/server/324f1b549e8845d0a89573e8f1df547e/Impact.Server.dll` |
| DLL SHA-256 | `0c158b5532eafb7f8b28c01747e4414854a406c7cc7834830097604ddfc4e7dc` |
| 就绪 | `/health=ready`，同PID在回环监听6545/6546/6547/6548，stderr空 |
| 业务库 | schema15、30表；全部表结构与完整行摘要前后一致，quick_check/FK通过 |
| 一致备份 | `work/runtime/sqlite/backups/buff-lifecycle-20261010.impact.db` |
| 备份SHA-256 | `b181b1e0f1d09fcf3403ec9eae1a2f61c5da8537cd6e6e423456c1ea996887e1` |

运行前先核对旧进程和在线列表，使用已有 owned-server stop 入口停止，再备份、启动已验证的固定快照。
没有重发初始物品/金币、修改角色HP、任务或恢复行，也没有迁移/重新提取规范资源库。
stdout为 `work/logs/20261010/local-server-buff-lifecycle-165938-563.out.log`；对应err核查时0字节。
启动核查原件为 `work/logs/20261010/buff-lifecycle/runtime-ready.json`；
业务前后完整摘要和比较结果为 `work/tmp/buff-lifecycle-20261010/business-database-before.json`、
`business-database-after.json`、`business-verified.json`。

当前可以重登本地游戏复测药水自然到期、其他来源仍有效、技能到期/刷新与死亡复活。
启动/定向验证不等同实机验收，`clientVerified=false`保留；未作Git提交或推送。
