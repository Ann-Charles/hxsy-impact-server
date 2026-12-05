# 手里剑无伤害与风遁无效果续修（2026-10-12）

用户实机反馈“枫落杀、刀风棘雨没伤害，风遁释放了没效果”。本次根据最新运行日志定位并修复实际拒绝链，未修改技能伤害数值、未部署。上一批见[手里剑实现记录](shuriken-skill-implementation-20261012.md)。

2026-10-13新增[持续风场高度修正](shuriken-ground-height-20261013.md)，已核对当前运行副本包含原生贴地出口；本文保留此前修复阶段状态。

## 实际运行证据

运行日志 `work/logs/20261012/local-server-220643-034.out.log`，角色18、85级。

- 22:48:58、22:49:01、22:49:17等枫落杀52702：出招后命中事务中断，`effect52991: slot1: command-2062-consumer-unavailable`。
- 22:49:11、22:49:30、22:50:30刀风棘雨52704：同样的52991/2062中断。蓄力/出招已通过，当前无伤害原因是命中效果事务拒绝，不是缺少伤害系数。
- 22:48:44及22:51:13..26风遁52707：`target-mode-needs-separate-cast-handler`。主技能本身当前mode4；原53关联52750$1$0，实际被拒绝的是关联风场52750的mode5。进一步当前资料定位还发现其原47=310351$120复合表现，以及根52750的2051 P2=70；这两处也会在放开第一道入口后继续拒绝。

## 统一实现

1. 接入2062目标属性增伤选择器族：1..6单元素，8六元素；P2为百分比值，其余参数必须为0。复用现有2046的六个 AgainstTargetRate 属性通道，不按52991加成功例外。规范Parameter440上限通过编译Program、Runtime属性回执、公共Buff投影传递，支持真实叠层、到期及移除。
2. 关联技能入口仅为 triggered + shape14 接入mode5；直接玩家mode5仍保持原资格边界。原53关联参数、引用等级、领域周期、寿命和根效果继续由现有公共关联链处理。
3. shape14原47解析单ID或ID$正整数控制，按ID从当前effect.ini查询合法特效，风场解析s310351。复合控制保留原始字段，当前S18972世界表现使用资源名和默认缩放；$120缩放消费者尚未映射，不伪称实际缩放已复原。
4. 2051 P2接入独立 movement.fixed-rate；公共属性聚合新增 Minimum（追加枚举值，不改变旧枚举编号）。同类实例取最小固定百分比，移除后公共属性快照自动恢复其他实例。公共移动公式固定分支绕过普通P1/P3加速；玩家核心、非核心玩家与biology移动同步使用同一分支。
5. 当前领域2051 `(0,70,0,0,0,0)`表示固定70%，不能当作额外+70%或直接忽略。当前适配固定域1..1000，与既有场景移动因子域匹配；其他固定域继续给诊断，不自行扩大AI范围。

## 数据与样本证据

继续使用 `work/runtime/sqlite/impact_client_18_0_1_58.db`、原始client_id、ClientResourceCatalog；未创建并行数值数据源，未修改规范字段命名或数据库结构。

Impact端点13336：game.bin imagebase0x140000000，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；PackageIndex `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。当前C_Spell/C_Enchant哈希及解析布局与[上一批](shuriken-skill-implementation-20261012.md)一致。现有S18972世界分支证据见[领域表现](holy-ground-field-presentation-20261012.md)；本次另读当前VA0x14041B050确认公共世界实体创建入口，没有把V15消息号当作当前协议。

V15端点13338第一次未开放，已告知用户并停止依赖操作；用户恢复后重新ida:check，并通过MCP实际输入路径/哈希核对：ZoneServer imagebase0x400000，SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。当前两个端点身份输出为`impact-identity.json`、`v15-identity.json`。

V15候选业务参考（不是当前Impact宏改号的直接证据）：

- 旧2046 decoder VA0x8B6627将六元素分别发DamageAddAttrRate；Execute0xAEB230/Init0xAEBBD0以单元素选择器更新对应signed WORD桶。当前2062选择器8/P2增伤及当前资料描述整类扩展参考已有[宏语义普查](../../research/v15/v15-impact-effect-macro-semantic-census-20261011.md)。不能把当前2062与旧端同号宏等同。
- AttrMovement Init0xAD6870：第1/第2/第3参数分别写对象+16/+24/+20；Execute0xAD6E80维护固定移动实例及最小非零值，Rollback走原实例清理。
- Movement0x97F9F0固定分支读取core+1056，按基础移动速度乘clamp(固定百分比,50,9999)/100，绕过普通Buff/装备移动分支。现有biology GetMovement0x94AE30转到同一Movement函数。

全部MCP原始输出与最小复现保留在 `work/exports/shuriken-damage-followup-20261012/`。

## 验证与状态

- 必要增量编译：`build2.log`，0警告/0错误。
- 13个修改生产文件 `server:reuse:check`通过，名单`changed-files.json`，输出`reuse.log`。没有语义列变更，未声称执行数据库语义检查。
- 实际故障最小复现：独立work/tmp探针仅引用完整服务端构建和读取规范资料；未编译测试项目、未访问PG。`minimal-repro.log`确认三个主技能可解析；风遁子技能mode5/shape14/s310351/周期5tenths/寿命45tenths可解析；52991编译及Runtime接纳、六元素+3及上限回执保留；固定速度10→7，另一个60%实例获胜，移除后恢复70%。这些结论不等于真实网络/客户端验收。
- `EffectCommandFactoryTests`补当前52991、52750资格和固定分支场景；未执行，待集中测试。未跑模块回归、全量测试或部署后重复测试。
- 实机待验：枫落杀/刀风棘雨伤害提交与叠层；风遁出招、地面风场、周期伤害与固定移速、到期恢复；分身风遁联动；默认特效缩放与原生多目标连斩继续保留前批边界。
- 当前运行副本尚未更新；未停服、重启、创建备份、PG迁移、提交或推送。
