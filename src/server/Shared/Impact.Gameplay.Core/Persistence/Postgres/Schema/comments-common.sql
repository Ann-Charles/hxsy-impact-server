-- Shared PG migration metadata in both selected schemas.
COMMENT ON TABLE runtime_migration IS '当前schema的显式迁移状态与来源登记；游戏启动仅检查就绪状态，不自动建库或重新导入数据。';
COMMENT ON COLUMN runtime_migration.singleton IS '单例主键，固定为1；本schema只保留一份迁移状态。';
COMMENT ON COLUMN runtime_migration.schema_version IS '本项目PG原生结构版本；当前为1，不等于业务兼容来源schema版本。';
COMMENT ON COLUMN runtime_migration.source_schema_version IS '业务结构的兼容来源版本，当前角色关系化业务为23；商城此处为0，其结构版本另见mall_meta.schema_version。';
COMMENT ON COLUMN runtime_migration.status IS '迁移状态：empty为仅建好结构、尚未完成数据核对；ready为数据已核对提交、允许使用。';
COMMENT ON COLUMN runtime_migration.source_sha256 IS '首次导入所用原始SQLite数据库文件的完整SHA-256；新空目标可为空，后续结构升级不将其改称当前PG数据哈希。';
COMMENT ON COLUMN runtime_migration.migrated_at IS '显式数据迁移或结构升级的提交时间，PostgreSQL timestamptz存储绝对时间。';
