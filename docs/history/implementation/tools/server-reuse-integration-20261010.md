# 服务端公共出入口整合实施记录

2026-10-10，依据用户对[复用审查](../../validation/server-reuse-entry-exit-review-20261010.md)的直接授权实施。
本轮源码整合、字段迁移和运行更新已完成；验证只覆盖相关模块及直接影响链路，没有全量 check、全量测试或历史审计。
约束入口为[服务端复用契约](../../snapshots/20261016/project/server-reuse-contract.md)，已写入 AGENTS.md 与修改文件提交钩子。

## 已确认的实现

| 问题 | 本轮处理 |
| --- | --- |
| 旧审查仍描述金币保存在 Profile JSON | 核对当前已有 CharacterCurrencyStore 独立账本，不再造一个货币 Store；任务去掉冗余 JSON 解析及重复限额算法，继续复用 Credit；其他业务保留各自校验与错误转换 |
| 商城/商店/任务/掉落重复基础实例创建 | InventoryItemFactory.CreateBase 统一定义、耐久与默认实例；初始化也接入；原随机、固定与中性品质策略保留，不令掉落套用商店随机品质 |
| 业务直接扣物 SQL 分散 | InventoryConsumptionStore 统一 ConsumeInstance/ConsumeByTemplate 与消耗回执；物品单用/批用、强化、任务收集和源神消耗接入；比较所有权、实例、模板、槽位与预期数量，统一空堆删除 |
| 入包与快照接口挂具体业务名称 | 改为中立 AddItems/ReadSnapshot，相关持久化消费者同步修改；复用原有堆叠、寻槽及回滚实现 |
| 背包状态、成长和余额出口重复 | 9 处背包发布接入 InventoryStatePublisher；任务/怪物成长接入 PlayerProgressPublisher；CurrencyPackets 统一 S30580 编码，旧业务便利方法委托同一编码器；业务 ACK/窗口顺序保留 |
| 任务快捷栏重复 SQL/二进制处理 | HotbarStore 增加调用者事务内 Read/Save；任务复用，fillEmpty 显式保留“填满空位”语义，自定义槽位不覆盖 |
| 已确认字段仍匿名 | 3 份已映射来源的 15 个物理 SQL 列改名，字典同步；导入器当前样本直接生成具名列，等级/技能/根效果证据刷新同批命名；旧 schema5 可在迁移前核验 |
| 后续模块容易再造同类实现 | 新契约要求按类型/宏/能力算法处理整类、缺口诊断、事务内公共操作与提交后状态出口；server:reuse:check 与提交钩子检查指定源文件，数据库检查拒绝 confirmed 的 field_XXX |

本轮不是新的逆向分析；没有执行 IDA，也没有把 V15 地址或算法当成 Impact 字段证据。
字段证据复用规范库原有 confirmed 登记，游戏 SHA256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；packageindex SHA256：
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。

## 字段物理改名

| 来源 / 原列 | 新 SQL 名称 |
| --- | --- |
| C_Level 2 | normal_experience_threshold_raw |
| C_Level 4..9 | base_damage_raw / base_critical_raw / base_speed_raw / base_max_hp_raw / base_defence_raw / base_dodge_raw |
| C_Spell 29 / 31 / 34 | skill_kind_raw / skill_flags_raw / weapon_class_mask_raw |
| C_Spell 65 | effect_duration_tenths_raw |
| C_Spell 70 / 71 / 73 | main_required_level_raw / sub_required_level_raw / registration_ceiling_raw |
| T_Spell_cn 2 | name |

来源 SHA256 分别为：

- C_Level：`ff8edeff82850b386908d8ae7736b855a2728522c449d3739e0db806aaf6f0a5`。
- C_Spell：`aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`。
- T_Spell_cn：`47fe82202e0b5d35cef9e08c9591860ca2531e34de52b3c570f100fa580daaef`。

迁移在同一路径 `work/runtime/sqlite/impact_client_18_0_1_58.db` 执行，规范核心 schema 仍为5。
原始字段序号和 TEXT 值保留，通用 Catalog 按字典原顺序重建数组；没有建立平行静态资料来源。
源 BLOB、3 表全部行与原始 ID、字典确认状态/证据迁移前后 SHA 核对一致，confirmed 匿名列数量从15降为0。
全库一致备份为 `work/runtime/sqlite/backups/impact_client_18_0_1_58.semantic-names-20261010.db`，大小1,508,814,848字节。
原文快照与核对结果在 `work/logs/20261010/server-reuse/reference-before.json` / `reference-after.json`。

仅有布局证据的 C_Spell 原64仍未改成概率字段；原65名称也不扩大负数或永久持续时间的确认范围。
其他模块尚未登记确认的字段，需要按契约补当前证据和命名，不能仅凭业务使用或数值猜测完成 confirmed 登记。

## 定向验证与运行

服务端及资料工具最终编译均成功，0 warning/error。合计17个注册定向组取得通过结果，分批执行，覆盖：
公共扣物、物品恢复、强化持久化/原生通知、商城原子性、任务奖励/升级、快捷栏、源神消耗、怪物掉落/原生 XP、
资源导入重建、职业技能、等级资料、Buff 到期、语义字段以及货币/业务库迁移。
Publisher 接入后的直接相关组另行验证；没有把整个服务端测试入口当作交付条件。

新增夹具初轮暴露重复背包 group、ATTACH URI 不受本机构建支持和遗漏 application_id 的问题；
修正测试数据/初始化后公共扣物与字段组均通过，生产算法没有通过放宽校验来迁就夹具。
字段夹具验证物理改名、原字段数组不变、重复执行0变更、未确认字段拒绝、后段失败整批 DDL/字典回滚及错误游戏哈希拒绝。
新增 SQLite 夹具使用 SqliteTestDirectory，成功现场自动清理，失败现场最多保留最近3个。

日志：`work/logs/20261010/server-reuse/` 下的 `build.log`、`directed-tests.log`、`integration-tests.log`、
`consumption-tests.log`、`semantic-tests.log`、`schema-tests.log` 和 `scoped-checks.log`。
早期组合日志包含已修正夹具的 FAIL，最终两组通过结果分别在 consumption/semantic 日志；不把早期进程退出码描述为成功。

16:25:46 更新私有运行副本，PID `17172`，DLL：
`work/runtime/server/a36b4003181f4b8d99f5fe5a8cbfe92a/Impact.Server.dll`，SHA256：
`85ef09c46fb563a7753bead4632506aae48af9790d04101e11eea7e09ec366a2`。
重启前实际旧 PID `54172` 且无在线角色，启动后四个回环端口6545..6548均由新 PID 监听，health=ready，stderr空。
运行日志 `work/logs/20261010/local-server-reuse-162546-816.out.log` 及对应 err。

由于当前已有独立货币账本代码，运行更新同时执行业务 schema13→15；备份为
`work/runtime/sqlite/backups/server-reuse-20261010.impact.db`。
核对2个 Profile 的所有非货币字段、27条原余额及现有账号/背包/任务等表一致；新货币表为唯一持久余额源。
quick_check/FK通过，核对记录在 `work/tmp/server-reuse-20261010/business-database-before.json`、
`business-database-after.json`、`business-migration-verified.json`。未重新发初始金币或商城余额。

## 待验证与后续范围

本轮没有新增游戏功能，原生展示与现有操作仍需实机回归；自动定向通过不替代游戏验收。
恢复效果与战斗效果仍保留各自持久调度/场景生命周期，观察初始 Profile 与职业4初装样本也仍是明确候选。
下一批按契约统一 Buff 显示来源/出口，并依据当前资源证据替换初始化样本；不能声称全库重复逻辑或全部硬编码已经消除。
静态检查只覆盖指定边界，类型算法正确性还要由资源证据、同类记录与事务验证支持。


2026-10-10 后续实施：物品恢复、普通战斗与 Fury 已统一来源快照和生命周期显示出口，
原生 sourceKey 移除后恢复其他存活来源的次索引；最后移除统一后续轮次250ms清理，同 effect 重加取消旧刷新。
持久 tick 和战斗事务保留，已撤销战斗/Fury 的紧邻清理接线。当前实现、定向验证和运行身份见
[Buff生命周期整合记录](../combat/buff-lifecycle-integration-20261010.md)。上述较早批次的通知时序和运行身份保留为历史；实机仍待验。
