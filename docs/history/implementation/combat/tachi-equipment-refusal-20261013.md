# 太刀与普攻被装备资格阻断：事件头读取及2148受物理暴击触发

2026-10-13。用户反馈“放不了技能了”。本轮直接以最新运行日志定位，而非继续修改太刀出招通知。

## 运行故障及最小复现

运行PID7344，程序集49B47BCD1938B40FC35B052FDB93D1D352EC2B6A8F40A10AB60DAED17222AC9D，日志work/logs/20261013/local-server-122541-609.out.log。12:28:51起角色15的52401/52402/52404/52406/52407和普攻均被source-equipment-effects-not-qualified拒绝，尚未进入施法计划/动作通知。源码的CombatEquipmentIsCurrent共用同一装备完整资格，没有技能ID例外。

通过生产Catalog和只读PG查询读取真实角色15的现有profile/库存并重建：装备投影UnappliedEffects=2，分别是套装309三件奖励37374→效果42623事件槽2/2044，以及套装337三件奖励37396→效果42835普通槽2/2148。本工具只查询当前开发库/资料，未修改角色装备或测试数据。

- 前者的属性宏2044已支持，缺口来自ClientEquipmentEventCatalog把原59当数字上限读取，而当前63列的原59含文字；报错实际包含套装说明。原55/56的布局与描述支持当前内冷却/窄控制候选，修正读取为55/56，并保留未知字段控制检查。
- 后者2148尚未作为装备运行事件消费，落入普通属性宏检查，因而整个装备快照无法资格通过。这不是太刀动画或目标请求的拒绝。

## 当前资料、MCP与边界

先SQLite MCP list_tables/describe_table(data_enchant)，再field_dictionary核对C_Enchant.ini/source布局，再按client_key查42623/42835/42837；资料库保持work/runtime/sqlite/impact_client_18_0_1_58.db，原始ID不是自增ID。

分别ida:check端点13336/13338并在对应MCP核对身份：Impact game.bin SHA256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`、base0x140000000；V15 ZoneServer SHA256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`、base0x400000。原始输出work/exports/tachi-equipment-refusal-20261013/。

当前reader14121AFC0后续头确认字符串/数值布局，原55为DWORD，随后窄控制，59以后为字符串输入。字段55/56的具体业务仍是V15与当前说明关联的候选，不将本轮布局证据升级为正式语义SQL列；原序号/原文及字典unverified保留。本轮没有SQL结构迁移或另建资料副本。

V15 Decode2148@0x8BFD75输出OnAttackBuffBePhyCritical；Init@0xB1E4C0读取概率、效果、寿命、第四控制并校验。Execute@0xB1D040反编译失败后通过同MCP汇编补证：__random、SEffectToLifeArg::GetEffectLv、CEffectFactory::EffectToLife@调用0xB1D15E。仅作为受物理暴击触发的业务参考，不直接当Impact结构/算法证据。当前42835参数100/42837/80/0，42837的事件头3/100/80及原55=200，与自身减伤及20秒内冷却描述关联；资料80与说明7秒不擅自改值，精确寿命实机/集中测试待确认。

## 公共修复

- 修正完整事件头的读取。仍校验触发、概率、寿命、周期、flags及未知控制，不因报错就略过事件。
- 装备/套装来源将已资格确认的2148分离到同一EquipmentEffectEvent消费，保留常驻HP等普通属性。概率、子效果、寿命及内冷却取当前资料；仅开放完整的自身、零额外控制及可编译子事件族，其他参数返回可定位诊断。不按上述具体物品/效果ID添加成功分支。
- 事件描述保留父效果身份用于内冷却，实际运行/通知使用子效果身份及固定程序；不混淆永久套装父宏与临时效果宏。
- 玩家/生物普攻、直接物理技能的真实暴击结算后进入共用队列；普通受击不会触发2148，元素技能也不会当作物理暴击。伤害提交后再处理新效果，当前命中数值不回算；事件伤害不递归触发，死亡/lease/owner约束保留。
- RememberCombatEquipment对未消费效果增加现有通用详细诊断，便于后续定位具体instance/set/effect/macro；资格门没有变成无条件成功。

## 验证与部署

必要生产增量编译0警告/错误；9个修改文件server:reuse:check通过。最小工具引用生产DLL：真实角色15装备未消费数2→0，MainWeapon.CanResolveOutgoingCombat为true；在独立内存场景使用该实际装备投影，普通受击过滤、物理暴击子效果激活、到期清理、20秒冷却限制/重新开放通过。场景队列最小复现显式注入已结算事件，不等同完整TCP/实机战斗验收。未编译测试项目或执行模块/全量回归，关联测试待集中测试。

12:51部署复用最新完整构建，停服→复制完整构建及依赖→启动→确认6545–6548及health ready。PID13180，运行SHA256 6A1AEE766F4CC51AA47BED1D0DEA960398E443BE0205C02539B0D0446AED7CD3；日志work/logs/20261013/local-server-125133-005.out.log。没有数据库升级/数据修改、重复构建或测试。太刀出招/位移通知保留此前版本，技能与普攻实际可用性、套装战斗表现仍待用户实机及集中测试。
