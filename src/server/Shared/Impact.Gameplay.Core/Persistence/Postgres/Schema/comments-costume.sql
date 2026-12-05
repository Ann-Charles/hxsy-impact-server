-- Shared definitions for the costume module and complete business comment coverage.
-- Meanings retain the existing PostgresCostumeSchema definitions.
COMMENT ON TABLE character_fashion_state IS '角色时装能力的当前方案及切换冷却';
COMMENT ON COLUMN character_fashion_state.character_id IS '所属角色';
COMMENT ON COLUMN character_fashion_state.selected_preset IS '当前方案编号0至4';
COMMENT ON COLUMN character_fashion_state.switch_ready_utc_ms IS '下一次允许切换的UTC毫秒';
COMMENT ON TABLE character_fashion_abilities IS '各方案与部位的正式能力和独立洗炼候选';
COMMENT ON COLUMN character_fashion_abilities.character_id IS '所属角色';
COMMENT ON COLUMN character_fashion_abilities.preset IS '方案编号0至4';
COMMENT ON COLUMN character_fashion_abilities.part IS '当前客户端时装类型31至35';
COMMENT ON COLUMN character_fashion_abilities.tier IS '能力档位0橘色1紫色2金色';
COMMENT ON COLUMN character_fashion_abilities.combo_id IS '正式C_ItemCombo原始ID，0为空';
COMMENT ON COLUMN character_fashion_abilities.pending_combo_id IS '待选择C_ItemCombo原始ID，0无候选';
COMMENT ON TABLE inventory_enchantments IS '物品实例附魔，当前Impact固定两组，每组卡片模板及两个组合';
COMMENT ON COLUMN inventory_enchantments.instance_id IS '所属物品实例，删除实例同步删除附魔';
COMMENT ON COLUMN inventory_enchantments.character_id IS '与物品实例共同外键约束的所属角色，用于统一资产版本及租约守卫';
COMMENT ON COLUMN inventory_enchantments.slot IS '当前实例附魔槽0或1';
COMMENT ON COLUMN inventory_enchantments.template_id IS '附魔来源卡片的原始client_id';
COMMENT ON COLUMN inventory_enchantments.combo0 IS '第一组合ID低32位及比例字节高位';
COMMENT ON COLUMN inventory_enchantments.combo1 IS '第二组合ID低32位及比例字节高位';
