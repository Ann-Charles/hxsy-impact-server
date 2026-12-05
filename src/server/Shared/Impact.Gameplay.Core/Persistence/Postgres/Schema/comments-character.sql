-- Native PostgreSQL comments for current business schema23 character storage.
-- Run with the selected business schema in search_path; no data or field layout changes.

COMMENT ON TABLE accounts IS '账号主体；账号、角色及账号级资产的归属主键。登录凭据单独保存在 local_account_credentials。';
COMMENT ON COLUMN accounts.id IS '业务库生成的账号主键；不是客户端资料 ID。';
COMMENT ON COLUMN accounts.login IS '唯一内部登录标识；本地账号使用 local- 加登录名 SHA-256 前 16 个十六进制字符的兼容映射。';
COMMENT ON COLUMN accounts.created_utc IS '账号创建时间；UTC ISO 8601 文本，默认精度为毫秒。';

COMMENT ON TABLE local_account_credentials IS '本地登录凭据；与账号一一对应，保存口令派生值与验证参数。';
COMMENT ON COLUMN local_account_credentials.account_id IS '所属账号主键，引用 accounts.id。';
COMMENT ON COLUMN local_account_credentials.login_name IS '用户输入的本地登录名；按 C 排序规则唯一匹配，区分大小写。';
COMMENT ON COLUMN local_account_credentials.password_hash IS '口令派生校验值，固定 32 字节；当前算法为 PBKDF2-SHA256。';
COMMENT ON COLUMN local_account_credentials.password_salt IS '口令派生随机盐，固定 16 字节。';
COMMENT ON COLUMN local_account_credentials.password_iterations IS '口令派生迭代次数，必须大于 0；当前新建凭据使用 600000 次。';
COMMENT ON COLUMN local_account_credentials.password_scheme IS '口令派生算法标识；当前为 PBKDF2-SHA256，读取时按算法标识验证。';
COMMENT ON COLUMN local_account_credentials.created_utc IS '凭据创建时间；UTC ISO 8601 文本，默认精度为毫秒。';

COMMENT ON TABLE characters IS '角色主体及账号内选人槽位；主职业和原始外观保存在本表，成长及生命分别存放于角色业务子表。';
COMMENT ON COLUMN characters.id IS '业务库生成的角色主键；角色业务表的归属键，不是客户端资料 ID。';
COMMENT ON COLUMN characters.account_id IS '所属账号主键，引用 accounts.id。';
COMMENT ON COLUMN characters.slot IS '账号内角色槽位，从 0 开始；数据库允许 0 至 7，同账号槽位唯一，当前可用数量另受角色槽位策略限制。';
COMMENT ON COLUMN characters.name IS '全库唯一角色名；数据库约束长度为 1 至 16 个字符。';
COMMENT ON COLUMN characters.class_id IS '当前主武器职业位掩码，即 CharacterInitialProfile.ClassMask；当前业务要求 1 至 1048576 范围内的单一置位值，不是职业资料表自增主键。';
COMMENT ON COLUMN characters.appearance IS '角色原始外观二进制块，供当前角色创建/选人协议读写；不按文本或 JSON 解释。';

COMMENT ON TABLE character_progress IS '角色成长事实：等级、当前等级剩余经验、副职业及解锁状态、切换冷却、源神阶段与 HUD 面板；profile_json 仅保存尚未关系化的档案残留。';
COMMENT ON COLUMN character_progress.character_id IS '所属角色主键，引用 characters.id；每角色一行。';
COMMENT ON COLUMN character_progress.profile_json IS '角色档案残留 JSONB：保留未知/尚未独立建模的协议字段、派生属性快照、装备属性基线与来源元数据；等级、经验、职业、生命、加点、节点、复活点及货币已由独立列/表作为唯一权威，不再在此保存副本。';
COMMENT ON COLUMN character_progress.level IS '角色当前等级，取值 1 至 65535；客户端按无符号 16 位读取。';
COMMENT ON COLUMN character_progress.experience_low IS '当前等级剩余经验的低 32 位，取值 0 至 4294967295；完整无符号 64 位经验 = experience_high × 4294967296 + experience_low，不是累计终身经验。';
COMMENT ON COLUMN character_progress.experience_high IS '当前等级剩余经验的高 32 位，取值 0 至 4294967295；与 experience_low 组合，避免 PostgreSQL 有符号 BIGINT 无法表示全部 UInt64 范围。';
COMMENT ON COLUMN character_progress.secondary_class_mask IS '已选择副武器职业位掩码；0 表示未选择，非 0 为 1 至 1048576 内单一置位值，业务要求与主职业不同。';
COMMENT ON COLUMN character_progress.secondary_class_unlocked IS '副职业解锁状态：0 未解锁，1 已解锁；解锁与是否已选择副职业分开保存。';
COMMENT ON COLUMN character_progress.character_state_flags IS '人物状态标志，范围 0 至 4294967295；当前位 0 表示副职业解锁，其他位语义待确认。NULL 表示旧档案未提供独立映射，兼容读取会由副职业状态推导位 0。';
COMMENT ON COLUMN character_progress.weapon_class_change_ready_utc_ms IS '下一次允许武器职业切换的绝对时间，UTC Unix 毫秒；0 表示没有保存的等待期限。';
COMMENT ON COLUMN character_progress.eudemon_stage IS '角色源神阶段，取值 -1 至 4；-1 表示尚未解锁，线上 UInt16 表示为 65535。对应当前 S4038 +176 / 属性 1045。';
COMMENT ON COLUMN character_progress.hud_panel_id IS '角色 HUD 面板的原始 C_Panel.ini 客户端 ID，范围 0 至 65535；0 表示无面板，默认 1。';

COMMENT ON TABLE character_vitals IS '角色持久生命状态与控制标志；与成长分开保存。普通当前 HP 更新不推进资产版本。';
COMMENT ON COLUMN character_vitals.character_id IS '所属角色主键，引用 characters.id；每角色一行。';
COMMENT ON COLUMN character_vitals.current_hp IS '当前生命值，取值 0 至 4294967295；0 表示无生命值，死亡控制状态由 actor_flags 共同表达。';
COMMENT ON COLUMN character_vitals.max_hp IS '已保存的最大生命值快照，取值 0 至 4294967295；由统一属性来源构建，重建时可刷新。';
COMMENT ON COLUMN character_vitals.actor_flags IS '角色控制标志位掩码，范围 0 至 4294967295；当前 0x1 为死亡标志，0x10000 为加载期间输入阻塞，其他位语义待确认。';
COMMENT ON COLUMN character_vitals.survival_ghost_mode IS '当前客户端 SurvivalGhost Mode 原始 UInt16 值（S4038 +178），范围 0 至 65535；当前普通角色链要求 65535，其他取值的完整业务语义待确认。';

COMMENT ON TABLE character_stat_points IS '角色两组已获得属性点预算和六轴分配；剩余点由预算减去对应三轴分配之和计算。';
COMMENT ON COLUMN character_stat_points.character_id IS '所属角色主键，引用 characters.id；每角色一行。';
COMMENT ON COLUMN character_stat_points.earned_attack IS '已获得的攻击侧属性点总预算，范围 0 至 32767；damage、critical、speed 之和不得超过此值。';
COMMENT ON COLUMN character_stat_points.earned_defence IS '已获得的防御侧属性点总预算，范围 0 至 32767；hp、defence、dodge 之和不得超过此值。';
COMMENT ON COLUMN character_stat_points.damage IS '已分配至伤害轴的攻击侧属性点，范围 0 至 99；不是实际伤害数值。';
COMMENT ON COLUMN character_stat_points.critical IS '已分配至暴击轴的攻击侧属性点，范围 0 至 99；不是暴击率或暴击属性值。';
COMMENT ON COLUMN character_stat_points.speed IS '已分配至速度轴的攻击侧属性点，范围 0 至 99；不是移动速度或技能冷却时间。';
COMMENT ON COLUMN character_stat_points.hp IS '已分配至生命轴的防御侧属性点，范围 0 至 99；不是当前 HP。';
COMMENT ON COLUMN character_stat_points.defence IS '已分配至防御轴的防御侧属性点，范围 0 至 99；不是实际防御属性值。';
COMMENT ON COLUMN character_stat_points.dodge IS '已分配至闪避轴的防御侧属性点，范围 0 至 99；不是闪避率或闪避属性值。';

COMMENT ON TABLE character_adventure_road_nodes IS '角色冒险之路已选节点集合；节点和保存顺序分别记录，不能把节点当作技能 ID。';
COMMENT ON COLUMN character_adventure_road_nodes.character_id IS '所属角色主键，引用 characters.id。';
COMMENT ON COLUMN character_adventure_road_nodes.node_id IS '当前冒险之路格子位置/节点键（S52112），范围 0 至 4294967295；不是技能模板 ID，同角色节点唯一。';
COMMENT ON COLUMN character_adventure_road_nodes.ordinal IS '节点在已保存有序集合中的顺序，从 0 开始；同角色顺序唯一。';

COMMENT ON TABLE character_quest_disabled_missions IS '角色被任务脚本关闭/禁用的任务集合；按原始任务 ID 保存，保留集合顺序。';
COMMENT ON COLUMN character_quest_disabled_missions.character_id IS '所属角色主键，引用 characters.id。';
COMMENT ON COLUMN character_quest_disabled_missions.mission_id IS '被关闭/禁用任务的原始客户端任务 ID，范围 0 至 4294967295；同角色任务唯一。';
COMMENT ON COLUMN character_quest_disabled_missions.ordinal IS '任务在已保存有序禁用集合中的顺序，从 0 开始；同角色顺序唯一。';

COMMENT ON TABLE character_quest_revive_points IS '任务脚本设置的角色复活点；未设置时没有记录。';
COMMENT ON COLUMN character_quest_revive_points.character_id IS '所属角色主键，引用 characters.id；每角色最多一行。';
COMMENT ON COLUMN character_quest_revive_points.map_client_id IS '任务复活点所属地图的原始客户端 ID，数据库范围 0 至 4294967295。';
COMMENT ON COLUMN character_quest_revive_points.node_id IS '地图内复活节点的原始客户端键，数据库范围 0 至 4294967295；与 map_client_id 一起定位复活点。';

COMMENT ON TABLE character_currency_balances IS '角色货币账本及公会成员余额快照；按账本类型与客户端货币键区分，UInt64 余额拆为低/高两个 32 位列。';
COMMENT ON COLUMN character_currency_balances.character_id IS '所属角色主键，引用 characters.id；删除角色时级联删除账本行。';
COMMENT ON COLUMN character_currency_balances.ledger_kind IS '账本来源：0 为角色扩展货币映射，1 为公会成员余额快照；类型 1 仅允许 currency_key=5。';
COMMENT ON COLUMN character_currency_balances.currency_key IS '当前客户端货币属性键，范围 0 至 65535；例如 1 一般金钱、2 荣耀战币、4 荣耀奖章、6 冒险硬币、7 守护徽章、14 决斗硬币，完整分类由 CurrentCurrencies 与当前规范资料库维护；经验独立存于 character_progress。';
COMMENT ON COLUMN character_currency_balances.balance IS '余额低 32 位，取值 0 至 4294967295；完整余额 = balance_high × 4294967296 + balance。';
COMMENT ON COLUMN character_currency_balances.balance_high IS '余额高 32 位，取值 0 至 4294967295；与 balance 组成无符号 64 位余额。';

COMMENT ON TABLE character_hotbar_slots IS '角色快捷栏 UI 引用；每角色四条栏、每栏八格，保存引用不授予技能或物品使用权限。';
COMMENT ON COLUMN character_hotbar_slots.character_id IS '所属角色主键，引用 characters.id。';
COMMENT ON COLUMN character_hotbar_slots.bar IS '快捷栏索引，从 0 开始，范围 0 至 3。';
COMMENT ON COLUMN character_hotbar_slots.slot IS '栏内格子索引，从 0 开始，范围 0 至 7。';
COMMENT ON COLUMN character_hotbar_slots.value IS '快捷栏原始 UInt64 UI 引用的小端 8 字节值；全 FF 表示空格，内部引用编码语义按 HotbarPackets 保留，不直接当作技能 ID。';

COMMENT ON TABLE character_item_cooldowns IS '角色物品共用冷却组的持久期限；同组共享使用等待状态。';
COMMENT ON COLUMN character_item_cooldowns.character_id IS '所属角色主键，引用 characters.id。';
COMMENT ON COLUMN character_item_cooldowns.cooldown_group IS '物品定义解析出的原始客户端冷却分组键，范围 1 至 4294967295。';
COMMENT ON COLUMN character_item_cooldowns.ready_utc_ms IS '该组下一次可用的绝对时间，UTC Unix 毫秒，必须非负。';

COMMENT ON TABLE character_item_recoveries IS '角色物品产生的分次 HP 恢复计划；保存剩余次数和下一次期限以便重连继续。';
COMMENT ON COLUMN character_item_recoveries.id IS '业务库生成的恢复计划主键。';
COMMENT ON COLUMN character_item_recoveries.character_id IS '所属角色主键，引用 characters.id。';
COMMENT ON COLUMN character_item_recoveries.source_template_id IS '产生恢复计划的原始客户端物品模板 ID，范围 1 至 4294967295。';
COMMENT ON COLUMN character_item_recoveries.effect_id IS '恢复效果的原始客户端效果 ID，范围 1 至 4294967295；同角色同效果只保留一条计划。';
COMMENT ON COLUMN character_item_recoveries.hp_per_tick IS '每次恢复的 HP 数量，范围 1 至 4294967295。';
COMMENT ON COLUMN character_item_recoveries.remaining_ticks IS '尚未执行的恢复次数，范围 1 至 3600；计划耗尽后删除。';
COMMENT ON COLUMN character_item_recoveries.tick_interval_ms IS '两次恢复之间的间隔，单位毫秒，范围 1 至 60000。';
COMMENT ON COLUMN character_item_recoveries.next_tick_utc_ms IS '下一次恢复的绝对时间，UTC Unix 毫秒，必须非负。';

COMMENT ON TABLE character_item_scene_events IS '物品使用及公共效果产生的场景事件待发布记录；与产生它的业务事务一同提交，发布失败可继续读取。';
COMMENT ON COLUMN character_item_scene_events.id IS '业务库生成的场景事件回执主键；待处理记录按此顺序读取。';
COMMENT ON COLUMN character_item_scene_events.character_id IS '所属角色主键，引用 characters.id。';
COMMENT ON COLUMN character_item_scene_events.item_id IS '事件来源的原始客户端物品模板 ID；公共效果产生且没有物品来源时为 0。';
COMMENT ON COLUMN character_item_scene_events.map_id IS '事件所属地图的原始客户端 ID，用于限定当前场景读取。';
COMMENT ON COLUMN character_item_scene_events.event_id IS '待执行场景事件的原始客户端事件键，与地图一起解析当前事件资料。';
COMMENT ON COLUMN character_item_scene_events.completed IS '场景事件发布完成标记：0 待处理，1 已完成。';
COMMENT ON COLUMN character_item_scene_events.source_token IS '角色内存出站事件的稳定32位十六进制令牌；旧行为空并按数据库主键处理，非客户端ID。';

COMMENT ON TABLE character_locations IS '角色最后保存的位置检查点；按 updated_utc_ms 拒绝较旧检查点覆盖新位置。';
COMMENT ON COLUMN character_locations.character_id IS '所属角色主键，引用 characters.id；每角色一行。';
COMMENT ON COLUMN character_locations.map_client_id IS '地图的原始客户端 ID，范围 1 至 65535。';
COMMENT ON COLUMN character_locations.scene_key IS '运行场景键，长度 1 至 64 且不含首尾空格；用于与地图及实例定位运行场景。';
COMMENT ON COLUMN character_locations.instance_id IS '运行场景实例 ID，必须非负；与 scene_key 一起构成场景实例身份。';
COMMENT ON COLUMN character_locations.position_x IS '保存的场景 X 坐标，单位为客户端世界坐标单位。';
COMMENT ON COLUMN character_locations.position_y IS '保存的场景 Y 坐标，单位为客户端世界坐标单位。';
COMMENT ON COLUMN character_locations.updated_utc_ms IS '检查点采集时间，UTC Unix 毫秒，必须非负；仅相同或更新的时间可覆盖已有记录。';

COMMENT ON TABLE character_quests IS '角色任务状态及并发版本；任务目标计数保存在 character_quest_objectives。';
COMMENT ON COLUMN character_quests.character_id IS '所属角色主键，引用 characters.id。';
COMMENT ON COLUMN character_quests.mission_id IS '任务的原始客户端任务 ID，范围 1 至 4294967295。';
COMMENT ON COLUMN character_quests.status IS '当前 QuestStatus：1 已交付完成，3 进行中，4 已达成可交付；没有行表示未保存该任务进度。';
COMMENT ON COLUMN character_quests.revision IS '任务状态并发版本，必须大于 0；状态/目标推进时更新，用于检测过期操作。';

COMMENT ON TABLE character_quest_objectives IS '角色任务目标进度计数；以当前任务脚本原始槽位关联目标，不使用旧版打包 PMS 键。';
COMMENT ON COLUMN character_quest_objectives.character_id IS '所属角色主键；与 mission_id 一起引用 character_quests，删除任务进度时级联删除目标。';
COMMENT ON COLUMN character_quest_objectives.mission_id IS '所属任务的原始客户端任务 ID；与 character_id 一起引用 character_quests。';
COMMENT ON COLUMN character_quest_objectives.source_slot IS '目标在当前任务来源脚本中的原始指令槽位，必须非负；同任务同槽位唯一。';
COMMENT ON COLUMN character_quest_objectives.count IS '该任务目标已累计的进度数量，必须非负；目标所需数量由当前任务资料决定。';

COMMENT ON TABLE character_quest_event_receipts IS '角色任务目标事件的防重回执；避免同一怪物生命实例或已核实对话重复累计目标。';
COMMENT ON COLUMN character_quest_event_receipts.character_id IS '获得该事件任务进度的角色主键，引用 characters.id。';
COMMENT ON COLUMN character_quest_event_receipts.event_kind IS 'QuestObjectiveEventKind：0 怪物击杀，1 NPC 对话。';
COMMENT ON COLUMN character_quest_event_receipts.source_id IS '事件来源唯一标识，GUID 的 N 格式 32 个十六进制字符；击杀使用怪物生命实例 ID，对话使用核实的对话事件 ID。';
COMMENT ON COLUMN character_quest_event_receipts.template_id IS '事件对象的原始客户端模板 ID，范围 1 至 4294967295；击杀为 Biology ID，对话为 NPC ID。';

COMMENT ON TABLE character_quest_scene_events IS '任务事务产生的场景控制/表现/传送根事件待发布记录；未完成记录在重新连接后继续执行。';
COMMENT ON COLUMN character_quest_scene_events.id IS '业务库生成的任务场景事件主键；待处理事件按此顺序读取。';
COMMENT ON COLUMN character_quest_scene_events.character_id IS '所属角色主键，引用 characters.id。';
COMMENT ON COLUMN character_quest_scene_events.mission_id IS '产生事件的原始客户端任务 ID。';
COMMENT ON COLUMN character_quest_scene_events.phase IS '来源任务脚本阶段，按 QuestPhase 编码：0 接取条件、1 接取动作、2 目标、3 奖励动作；实际产生的事件阶段由任务规则决定。';
COMMENT ON COLUMN character_quest_scene_events.slot IS '来源任务阶段内的原始脚本指令槽位；与角色、任务、阶段一起防止重复登记根事件。';
COMMENT ON COLUMN character_quest_scene_events.start_npc IS '当前任务定义的起始 NPC 原始客户端 ID，用于解析相应场景事件资料。';
COMMENT ON COLUMN character_quest_scene_events.event_id IS '当前任务脚本 Event_TriggerEvent 的原始场景事件键。';
COMMENT ON COLUMN character_quest_scene_events.delay_seconds IS '任务根事件延迟，单位秒，范围 0 至 3600。';
COMMENT ON COLUMN character_quest_scene_events.completed IS '场景事件完成标记：0 待处理，1 已完成。';
COMMENT ON COLUMN character_quest_scene_events.source_token IS '本次任务阶段根的稳定来源令牌，区分放弃后重新接取的同一脚本槽位；旧行依据角色与原行主键生成稳定兼容身份，非客户端ID。';

COMMENT ON TABLE character_scene_buffs IS '角色需要在重连后恢复的自身 Buff 状态；保存实际叠层与绝对到期时间，避免重连重新获得完整时长。';
COMMENT ON COLUMN character_scene_buffs.character_id IS '所属角色主键，引用 characters.id。';
COMMENT ON COLUMN character_scene_buffs.effect_id IS '当前客户端效果模板 ID；同角色同效果保存一行。';
COMMENT ON COLUMN character_scene_buffs.level IS '已保存效果等级，当前读取为 UInt16；不是角色等级。';
COMMENT ON COLUMN character_scene_buffs.expires_utc_ms IS '效果绝对到期时间，UTC Unix 毫秒；9223372036854775807 表示无到期期限。';
COMMENT ON COLUMN character_scene_buffs.stack IS '公共 Buff 生命周期计算出的实际叠层数，当前读取为 UInt16，默认 1。';
COMMENT ON COLUMN character_scene_buffs.restore_without_once IS '重连恢复时跳过已执行的一次性效果动作：0 普通恢复意图，1 恢复已经过公共生命周期结算的状态；防止重复执行一次性效果。';

COMMENT ON TABLE character_scene_transfers IS '角色场景传送到达待发布回执；目的地检查点与回执同事务提交，发布失败不重复执行物品/货币业务。';
COMMENT ON COLUMN character_scene_transfers.id IS '业务库生成的传送回执主键；待到达发布记录按此顺序读取。';
COMMENT ON COLUMN character_scene_transfers.character_id IS '所属角色主键，引用 characters.id。';
COMMENT ON COLUMN character_scene_transfers.map_id IS '目标地图的原始客户端 ID，当前回执读取为 UInt16。';
COMMENT ON COLUMN character_scene_transfers.area_id IS '目标地图内区域的原始客户端键，当前回执读取为 UInt32；0 仅表示资料合格的地图默认入口且入口事件为0，不冒充资源区域键。';
COMMENT ON COLUMN character_scene_transfers.entry_event_id IS '到达目的地后触发的原始客户端入口事件键，当前回执读取为 UInt32。';
COMMENT ON COLUMN character_scene_transfers.instance_id IS '目标运行场景实例 ID，必须非负。';
COMMENT ON COLUMN character_scene_transfers.completed IS '到达事件发布完成标记：0 待处理，1 已完成。';
COMMENT ON COLUMN character_scene_transfers.source_token IS '角色内存传送到达回执的稳定32位十六进制令牌；旧行为空并按数据库主键处理，非客户端ID。';
COMMENT ON COLUMN character_scene_transfers.arrived IS '目标 Map 的真实入场共同提交完成标记：0 为源图已接受且尚未入场，1 为目的地真实入场；与completed区别，入口事件可能仍在执行，不能由网络确认代替。';

COMMENT ON TABLE account_eidolons IS '账号共享已拥有源神；角色队伍仅引用本表拥有记录。';
COMMENT ON COLUMN account_eidolons.account_id IS '所属账号主键，引用 accounts.id。';
COMMENT ON COLUMN account_eidolons.partner_client_id IS '源神伙伴定义的原始客户端 ID，范围 1 至 4294967295；同账号同伙伴唯一。';
COMMENT ON COLUMN account_eidolons.level IS '源神当前等级，范围 1 至 65535；本地候选获取策略初始为 1。';
COMMENT ON COLUMN account_eidolons.star IS '源神当前星级，范围 1 至 4；本地候选获取策略初始为 1。';
COMMENT ON COLUMN account_eidolons.source_key_id IS '获取源神时消耗的钥匙物品原始客户端模板 ID；0 表示非物品来源，例如任务奖励。';
COMMENT ON COLUMN account_eidolons.experience IS '账号下该源神的已保存经验值，范围为无符号 32 位。';
COMMENT ON COLUMN account_eidolons.growth_version IS '用于检验源神成长快照是否仍适用的非负版本号。';
COMMENT ON COLUMN account_eidolons.acquired_utc IS '源神获取时间；UTC ISO 8601 文本，默认精度为毫秒。';

COMMENT ON TABLE character_eidolon_team IS '角色源神队伍槽位；同源神在同一角色队伍内只能出现一次，成员必须归属本账号。';
COMMENT ON COLUMN character_eidolon_team.account_id IS '源神所属账号主键；与 partner_client_id 一起引用 account_eidolons。';
COMMENT ON COLUMN character_eidolon_team.character_id IS '队伍所属角色主键，引用 characters.id。';
COMMENT ON COLUMN character_eidolon_team.slot IS '源神队伍槽位，从 0 开始，范围 0 至 3；空槽没有记录。';
COMMENT ON COLUMN character_eidolon_team.partner_client_id IS '队伍成员的源神原始客户端伙伴 ID；与 account_id 一起引用已拥有源神。';

COMMENT ON TABLE eidolon_active_leases IS '源神召唤会话租约；同账号同源神和同角色只允许一个当前召唤，超时租约不再有效。';
COMMENT ON COLUMN eidolon_active_leases.account_id IS '源神所属账号主键；与 partner_client_id 一起引用 account_eidolons。';
COMMENT ON COLUMN eidolon_active_leases.partner_client_id IS '已召唤源神的原始客户端伙伴 ID。';
COMMENT ON COLUMN eidolon_active_leases.character_id IS '持有召唤租约的角色主键，引用 characters.id。';
COMMENT ON COLUMN eidolon_active_leases.team_slot IS '召唤来源的角色队伍槽位，范围 0 至 3。';
COMMENT ON COLUMN eidolon_active_leases.session_id IS '持有召唤租约的认证会话 GUID，N 格式 32 个十六进制字符；旧会话不得释放新会话的状态。';
COMMENT ON COLUMN eidolon_active_leases.expires_utc_ms IS '召唤租约绝对到期时间，UTC Unix 毫秒，必须非负；当前本地策略使用 60000 毫秒并按会话续租。';

COMMENT ON TABLE eidolon_guardians IS '源神各星级已接受的守护能力；洗炼候选被接受后覆盖相应星级能力。';
COMMENT ON COLUMN eidolon_guardians.account_id IS '源神所属账号主键；与 partner_client_id 一起引用 account_eidolons。';
COMMENT ON COLUMN eidolon_guardians.partner_client_id IS '源神的原始客户端伙伴 ID。';
COMMENT ON COLUMN eidolon_guardians.star IS '守护能力所属星级，范围 1 至 4；每账号、源神、星级保存一项能力。';
COMMENT ON COLUMN eidolon_guardians.ability_client_id IS '已接受守护能力的原始客户端能力 ID，范围 1 至 4294967295。';

COMMENT ON TABLE eidolon_pending_washes IS '源神守护洗炼的待确认候选；卷轴已在产生候选的事务中扣除，取消/断线只放弃候选并保留旧能力。';
COMMENT ON COLUMN eidolon_pending_washes.account_id IS '源神所属账号主键；与 partner_client_id 一起引用 account_eidolons。';
COMMENT ON COLUMN eidolon_pending_washes.partner_client_id IS '洗炼源神的原始客户端伙伴 ID；同账号同源神最多一个未过期候选。';
COMMENT ON COLUMN eidolon_pending_washes.operation_id IS '洗炼操作唯一 GUID，N 格式 32 个十六进制字符；用于核对接受/放弃的具体候选。';
COMMENT ON COLUMN eidolon_pending_washes.star IS '本次洗炼目标星级，范围 1 至 4；业务要求不超过源神当前星级。';
COMMENT ON COLUMN eidolon_pending_washes.ability_client_id IS '本次产生的候选守护能力原始客户端 ID，范围 1 至 4294967295；接受后写入 eidolon_guardians。';
COMMENT ON COLUMN eidolon_pending_washes.character_id IS '发起洗炼的角色主键，引用 characters.id。';
COMMENT ON COLUMN eidolon_pending_washes.session_id IS '发起洗炼的认证会话 GUID，N 格式 32 个十六进制字符；只允许对应会话确认或释放。';
COMMENT ON COLUMN eidolon_pending_washes.expires_utc_ms IS '洗炼候选租约绝对到期时间，UTC Unix 毫秒，必须非负；当前本地策略使用 60000 毫秒并按会话续租。';

COMMENT ON TABLE character_asset_state IS '角色内存资产保存的持久版本与负责人租约；防止过期负责人或冻结旧批次覆盖已提交资产。';
COMMENT ON COLUMN character_asset_state.character_id IS '受保护角色主键，引用 characters.id；每角色一行。';
COMMENT ON COLUMN character_asset_state.asset_version IS '已提交资产版本，必须非负；受保护业务写入和批次保存推进此值，保存时必须匹配观察版本。';
COMMENT ON COLUMN character_asset_state.owner_epoch IS '资产负责人代次，必须非负；持有令牌变更时递增，阻止旧负责人批次写入。';
COMMENT ON COLUMN character_asset_state.owner_token IS '当前资产负责人不透明令牌；NULL 表示未持有租约，写入事务需提供匹配令牌。';
COMMENT ON COLUMN character_asset_state.owner_lease_until_utc_ms IS '资产负责人租约绝对到期时间，UTC Unix 毫秒；0 表示没有有效期限，当前加载/续租策略延长 60000 毫秒。';
COMMENT ON COLUMN character_asset_state.pending_client_trigger IS '待客户端电影结束回报的单槽任务事件来源：原登记共同根、图游标、回调事件、原token及电影；同角色资产事务写入/消费，重登同场景仅恢复该电影及登记，切图撤回。';

COMMENT ON TABLE character_asset_batches IS '已提交角色资产批次回执；在提交结果不确定的重试中防止重复扣物、发奖或推进资产。仅保留近期回执，不是完整历史流水。';
COMMENT ON COLUMN character_asset_batches.batch_id IS '冻结资产批次的不透明唯一标识；同一批次重试必须保持该标识。';
COMMENT ON COLUMN character_asset_batches.character_id IS '本批次所属角色主键，引用 characters.id。';
COMMENT ON COLUMN character_asset_batches.owner_epoch IS '本批次提交时的资产负责人代次，须与 character_asset_state.owner_epoch 对应。';
COMMENT ON COLUMN character_asset_batches.last_sequence IS '该批次包含的最后一项内存资产操作序号；用于核对同代次批次已提交范围。';
COMMENT ON COLUMN character_asset_batches.asset_version IS '该批次成功提交后取得的资产版本；重复保存直接返回此版本。';
COMMENT ON COLUMN character_asset_batches.saved_utc_ms IS '批次成功保存时间，UTC Unix 毫秒。';
