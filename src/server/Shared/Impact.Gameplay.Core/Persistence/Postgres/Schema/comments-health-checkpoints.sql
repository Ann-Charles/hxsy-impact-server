COMMENT ON TABLE character_health_checkpoint_receipts IS '角色HP检查点的提交回执，与HP同事务保存；每个角色会话世代保留最后一笔，用于提交结果未知后的精确确认，不按HP相等推断成功。';
COMMENT ON COLUMN character_health_checkpoint_receipts.character_id IS '角色ID，关联characters.id；回执查询与HP写入共用角色事务锁。';
COMMENT ON COLUMN character_health_checkpoint_receipts.checkpoint_incarnation IS 'HP检查点会话世代，32位GUID文本；旧世代回执不被新会话覆盖。';
COMMENT ON COLUMN character_health_checkpoint_receipts.operation_id IS '固定保存操作标识，32位GUID文本；结果未知重试沿用同一标识和载荷。';
COMMENT ON COLUMN character_health_checkpoint_receipts.persistence_epoch IS '已知严格HP提交后的本地世代，用于拒绝被更新提交替代的旧检查点。';
COMMENT ON COLUMN character_health_checkpoint_receipts.revision IS '当前HP检查点世代中的单调内存观察序号。';
COMMENT ON COLUMN character_health_checkpoint_receipts.fingerprint IS '操作归属、世代、序号、预期HP、目标HP和战斗资格快照的SHA256指纹。';
COMMENT ON COLUMN character_health_checkpoint_receipts.committed_hp IS '该检查点操作成功提交的HP，仅与完整操作身份一起用于确认。';
