# 新资源修订适配与五服务切换（2026-10-17）

用户明确授权切换新资料库、处理哈希与字段适配，并更新重启服务。本批已完成；最终运行观察以`work/logs/20261017/client-resource-cutover/runtime-verification.json`为准。运行就绪不替代玩法或客户端验收。

## 选定资源与适配

- 当前唯一运行静态库：`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`。
- game.bin SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，与旧样本字节相同。
- packageindex SHA-256：`f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。原件提取、全量入库与完整性记录沿用[导入批次](../implementation/tools/client-resource-update-20261017.md)。
- 新增`ClientResourceIdentity`集中维护选定库名与完整身份；Game、Map、Archive、GM及开发辅助入口一致切换。示例配置和忽略的实际运行配置同步，严格原客户端/索引/来源校验继续有效。
- 现有来源的版本、列数与逐分节布局未变；新增地图带来15个新分节，未删除既有分节。42份既有来源字节变化，按新原件SHA更新实际限定，不以多数值相同猜测语义。比较与映射分别保存在`source-diff.json`、`layout-diff.json`、`hash-mappings.json`。
- 使用已有公共迁移顺序执行`semantic-names`、`scene-ai-fields`、`collision-fields`，分别完成667个资料字段、19个场景字段及碰撞/动态阻挡字段的字典与物理列适配；原始字节、行身份和客户端ID不改变。未知/参考映射仍保持原状态，C表不冒充准确的当前S定义或官服算法。
- 旧索引只在历史样本/证据中保留。C_Enchant、T_Enchant旧SHA仍可出现在原证据说明字符串中，属于原批次事实，不是运行资格门；本批17项实际来源SHA限定已在运行Core逐一核实为新值。

旧官服动态礼包抓包没有新版本重取，本批不把旧抓包冒充新包内静态定义；未覆盖的资料继续通过现有缺口诊断处理。静态库文件SHA随合法字段迁移改变，不把导入结束时的文件SHA冒称永久身份。

## 发布与实际运行

必要生产增量构建使用`Hxsy.ServiceFoundation.slnf --no-restore -p:UseSharedCompilation=false -nr:false`，0警告、0错误；未编译测试项目。迁移期间旧服务继续使用旧库，新库提交和字段检查通过后才停止消费者。

通过既有GM脚本确认旧GM已停止/无存活消费者，五服务管理器`down all`完成正常排空；各服务`forced=false`，Archive的pending/unresolved均为0。确认全部Stopped后更新实际资源配置，刷新认证build pin，依次`validate all`、`deploy all`、`up all`；完整构建及依赖复制到不可变运行快照，未另起兼容宿主回退。GM使用既有完整构建启动。业务PG连接目标与schema未改变，Archive观察仍为schema25，未执行PG迁移、全库备份或额外数据探针。

最终14:37观察：

| 服务 | PID | 认证/就绪 |
| --- | --- | --- |
| Archive | 30828 | authenticated / Ready |
| Login | 27800 | authenticated / Ready |
| Game | 29632 | authenticated / Ready |
| Map | 3376 | authenticated / Ready |
| Gateway | 33308 | authenticated / Ready |
| GM | 41064 | connected，archive/postgresql |

端口6545–6548、6580、6601–6605均监听。GM物品第一页单条只读查询返回HTTP200，新资源Catalog实际可读。PG业务发放、登录、战斗和场景玩法未因此宣称验收。

收尾期间工作区继续出现更新构建及新的服务运行快照；不以可变`work/build`反推已发布文件。最终实际Archive/Game/Map的Core SHA为`e308e349143970c557cd30b4b2e3ca362f0f35ffea6f015c15524d76b5696e85`，GM为`6ffa9ed35f752403aec38f6c55d3396bf0487f64b77a0d5f5ec296344b070036`。四个实际消费者均包含新库路径、新完整索引身份和全部17个新来源限定；五服务宿主build pin均通过现有认证健康检查。完整路径、宿主SHA及观察时间保存在`runtime-verification.json`，资源限定检查保存在`runtime-resource-bindings.json`。不同构建中的无关实现不升级为本批功能验收。

## 验证边界与原失败

指定31个修改服务端文件的`server:reuse:check --files ... --database <新库>`通过，所有confirmed字段均已具名；指定C# whitespace、产物guard、JSON解析与diff空白检查通过。未运行模块回归、全量检查、压力/故障注入或测试项目；登录、跨图、战斗、职业组合与新资源原生表现仍待集中测试和实机。

一次字段检查在最后迁移尚未提交时提前读库，收到database is locked；保留为`reuse-database-during-migration-locked.log`，提交后重跑通过。初次收尾探针把可变构建输出视为固定基准、将provider错误限定为postgresql、把历史证据中的旧SHA误当资格门，均属于探针条件问题；最终改为实际不可变快照、正确archive/postgresql标识及精确新来源限定核对，没有据此改写历史证据或重做已提交业务。

全部本批日志在`work/logs/20261017/client-resource-cutover/`。改写前的README、AGENTS及本模块正文完整保存在`docs/history/snapshots/20261017/client-resource-cutover/`；在用资料库说明与资源状态行已更新，其他模块的功能验收边界保持各自记录。
