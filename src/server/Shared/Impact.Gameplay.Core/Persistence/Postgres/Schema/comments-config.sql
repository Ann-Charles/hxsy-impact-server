-- 业务运行配置原生 PG 注释；在目标业务 schema 的 search_path 下执行。
-- 已确认语义依据 ServerRuntimeConfiguration、ServerRuntimePolicy 和配置版本触发器。

COMMENT ON TABLE server_config_audit IS '服务端运行运营策略修改审计，记录已提交的配置修订号、原因和策略快照；当前由运行配置管理入口写入。';
COMMENT ON COLUMN server_config_audit.id IS '运行配置审计记录的库内自增主键。';
COMMENT ON COLUMN server_config_audit.revision IS '本次运行配置更新后的统一配置修订号，由 server_runtime_settings 触发器推进，并从 server_config_revision 读取登记。';
COMMENT ON COLUMN server_config_audit.reason IS '操作人员填写的修改原因，管理入口要求 1 至 200 个字符，保存时去除首尾空白。';
COMMENT ON COLUMN server_config_audit.policy_json IS '修改后的 ServerRuntimePolicy 完整 JSON 审计快照；成员与 server_runtime_settings.policy_json 相同，用于历史追溯，运行读取以当前设置为准。';
COMMENT ON COLUMN server_config_audit.created_utc IS '配置审计创建时刻，UTC ISO 8601 文本，默认格式 YYYY-MM-DDTHH:mm:ss.SSSZ。';

COMMENT ON TABLE server_config_revision IS '服务端运营策略统一修订号单例，运行设置与强化设置/等级表的新增、修改和删除通过触发器推进；热重载据此发布一致快照。';
COMMENT ON COLUMN server_config_revision.id IS '单例主键，固定为 1。';
COMMENT ON COLUMN server_config_revision.revision IS '大于零的统一配置修订号；管理入口在事务内锁定并核对期望版本，运行端用于判断是否重新读取策略。';

COMMENT ON TABLE server_runtime_settings IS '服务端运行运营策略单例，以 ServerRuntimePolicy JSON 保存本地运营参数并热重载；不替代当前客户端物品、技能或怪物静态定义。';
COMMENT ON COLUMN server_runtime_settings.id IS '单例主键，固定为 1。';
COMMENT ON COLUMN server_runtime_settings.policy_json IS 'ServerRuntimePolicy 配置对象：时间以毫秒计（DropLifetimeMilliseconds、TickMilliseconds、ReentryDelayMilliseconds、AutomaticCombatTickMilliseconds、HealthCheckpointMilliseconds、GroundCleanupMilliseconds）；半径 DropVisibilityRadius/SpawnRadius/DespawnRadius 按场景坐标单位计；MaximumVisibleActors 为数量上限；HealthCheckpointBatchSize、DeathSettlementBatchSize、GroundCleanupBatchSize 为处理批次上限。QuestExperienceBasisPoints/MonsterExperienceBasisPoints 为经验倍率基点，10000=1 倍、0=停发该来源经验。MallInitialCredits 为账号首次赠送 AKP 数；MallUnitPrice/MallNewArrivalCount 保留兼容目录策略，不决定独立商城上架清单。RewardRetryMilliseconds 保留重试配置成员，当前死亡奖励链未使用该成员。HealthCheckpointMilliseconds=0 禁止在线周期 HP 保存。成员及范围由 ServerRuntimePolicy 校验。';
COMMENT ON COLUMN server_runtime_settings.legacy_mall_imported IS '旧商城运营 JSON 一次性导入标记：0=尚未处理，1=已处理；初次处理仅在未有 GM 审计且策略为默认值时吸收旧单价/新品数量，之后数据库修改保持权威。';
