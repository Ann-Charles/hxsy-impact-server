# 装备、强化与资产失效重载的公共读取入口

日期：2026-10-12。用户直接要求收敛重复查询，保留事务重验和防重；本批只做必要增量编译与所选文件轻量检查，业务场景全部登记待集中测试。

## 已实现（源码）

新增内部 `CharacterAssetReadContext`：绑定同一连接、事务、账号和角色，经公共所有权入口校验后，按需读取库存及带账本的Profile。同一上下文只读取一次；库存或Profile写入后由调用者显式替换输入。访问已提交/回滚的上下文拒绝，只读上下文不能登记写后状态。它不是跨事务缓存，读预览和写重验分别创建新上下文。

装备属性、强化属性和PG资产恢复共用该入口；其余武器资源事务的Profile读取复用同一解析/账本恢复方法。`CharacterCurrencyStore.Hydrate`一次读取个人账本和公会成员余额，个人key5与公会key5按ledger_kind区分，保留ulong高低位解码和缺少公会余额的null语义。
严格事务结束时同时撤销旧Loading引用，避免取消的恢复调用遗留旧任务并在后续写入后回灌其旧观察；后续ReadAsync仍走负责人最新重载，不采用旧事务的回执覆盖缓存。

| 路径 | 本批收敛方式 | 保留的边界 |
| --- | --- | --- |
| 原生穿戴、卸下、移动/拆分 | 在原写事务最新库存中解析kind/group/slot；回执附实际Before及装备属性回执，属性重建复用写后库存，不再另读相同库存 | 原有槽位/职业/外观/数量/合堆/交换资格与提交后ACK顺序 |
| 原生强化kind7 | 删除会话预读库存；材料与装备地址在写事务解析；复用已经恢复的金币余额，公共DebitKnownBalance扣款后更新运输快照；派生属性在同一事务保存 | 单次配置快照、随机/潜力/绑定/阶数与材料检查、公共预期实例消耗、审计及回滚 |
| 提交后的装备属性刷新 | 使用提交回执及当前Fury/场景HP做ProjectSnapshot内存投影，再走原公共库存/派生属性发布；不再开启第二轮属性预读/写重验事务 | 临时率不落库、实时HP投影、当前装备缓存及完整派生快照发布去重 |
| 资产失效恢复 | 新ReadAsync集中TryRead/Prepare，复用既有Strict/Loading任务，等待保持在原门外位置；PG Load共用事务读取上下文 | 所有者token/epoch/lease/version、实例与落地ID保留、恢复计划与保存水位 |

穿戴和强化附带属性Store时，先核对相同业务目标；实例与属性在一个外层事务提交，失败不发布。旧公开Store签名继续兼容；调用方未提供属性消费者时仍保留原刷新入口，不把整条工程链宣布零SQL。其他业务的真正扣物、耐久、奖励、初始化修复和错误后的权威读取未用缓存替代。

原生强化此路径已将实例/金币与派生属性从两次事务合为一次；旧API和其他未接调用者不自动等同于该完整接线。本批未引入新的客户端重试操作ID，不将现有强化审计冒充完善的跨重试幂等。资产批次回执先于版本校验、死亡奖励防重、消费预期数量/实例、严格资产保存屏障和版本重验均保持原实现。

## 修改范围

- Domain：`InventoryMoveResult`、`StrengtheningResult`增加可选提交回执；原位置参数与旧调用兼容。
- Persistence：新增`CharacterAssetReadContext`；调整`InventoryStore`、`PlayerWeaponResourceStore`、`StrengtheningStore`、`StrengtheningAttributeStore`及公共货币恢复。
- 资产恢复：`CharacterAssetCoordinator.ReadAsync`、`PostgresCharacterAssetPersistence.Load`。
- Hosting：`ZoneSession`装备/强化地址解析与提交回执刷新；原资产恢复请求/定时器及任务门外重载调用ReadAsync。

无新表或结构升级，没有修改当前PG开发数据、连接配置、资源定义或客户端字段证据；没有另建测试schema、数据库探针、全量备份、聊天协调或部署。

## 本次实际检查

执行 `dotnet build src/server/Impact.Server/Impact.Server.csproj --no-restore --nologo` 做生产增量编译；收口旧Loading失效处理后补一次同范围增量编译，最终0警告0错误，未编译测试项目。
`server:reuse:check -- --files`限定12个修改生产文件通过；未确认新静态资料字段，因此不扩成数据库字段检查。
修改文件`git diff --check`通过。本批没有运行功能回归、联测、故障注入、并发压测或全量检查，不能登记这些场景通过。

日志：`work/logs/20261012/equipment-asset-read-reuse-build.log`、`equipment-asset-read-reuse-check.log`；最终收口日志为同目录`equipment-asset-read-reuse-build-r2.log`、`equipment-asset-read-reuse-check-r2.log`。

## 待集中测试

1. 在当前选择的PG开发库按实际动态角色/实例准备穿戴、自动穿脱、拆分、背包移动；核对Before/After、实际ACK地址、group0装备属性与纯背包不额外读取Profile，保留满包/错误职业/错误槽位拒绝。
2. 强化成功、失败潜力、批量停止、绑定与品质词条保持；金币不足/材料不足及属性投影失败时整事务回滚。核对原生kind7提交后不再重复读取库存/Profile，不因发送失败重新扣款或强化。
3. Fury有效及到期期间穿脱/强化，核对永久属性同事务保存，完整临时率与实时受伤/死亡HP按场景投影；公共发布不重复发送库存变化，旧装备战斗资格在变更期间失效。
4. 读预览后发生并发写入时写阶段重新读取；跨事务上下文及只读写后登记拒绝；实例被换槽/数量改变/版本或所有者改变继续拒绝旧来源。
5. 个人key5与公会key5同时存在、无公会余额、ulong大值及未知Profile字段保持；强化金币复用不能覆盖同一事务的其他账本变化。
6. 资产缓存失效后的并发ReadAsync、取消/加载失败/重试、严格写入与重载交错、死亡奖励保存和过期租约；核对单一Loading复用、版本/回执防重与不回灌旧快照。恢复等待仍在会话/场景门外。

按最新开发约定，这些场景使用当前PG开发业务/商城选择；不创建GUID测试schema、不复制全库，不使用固定ID、全表空库计数或整schema删除夹具。执行时间由用户安排的集中测试阶段决定。
