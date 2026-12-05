# GM经验、等级、召唤与目标死亡命令

2026-10-11：用户要求新增四类GM命令。已接入游戏聊天、本地HTTP和PowerShell入口，复用当前角色进度、资料Catalog、场景实体及死亡流程。此批只修改源码并定向验证，未更新或重启运行服，客户端画面待更新后实机验证。

## 用法与本地策略

| 游戏聊天 | 行为 |
| --- | --- |
| `/gm exp 543` | 给自己获得543点基础经验，使用已有普通奖励策略 |
| `/gm level 20` | 调整到20级；范围1–100，可升级或降级；当前经验清零、重算装备及战斗属性、满血 |
| `/gm spawn 40323 2` | 用原始C_Biology怪物ID在自己当前位置召唤2只；数量可省略，默认1，范围1–20 |
| `/gm killtarget` | 杀死当前选中的可见怪物 |
| `/gm killtarget 0xC0000000` | 指定场景实体ID杀死可见怪物，也接受十进制；必须用召唤回执或选中报告中的实体ID |
| `/gm help` | 查看帮助，包括已有生命、地图与表现命令 |

经验沿用已有V15业务候选：单笔普通奖励至多升一级，余量受下一等级阈值限制，普通等级上限100；被丢弃的经验不计入获得经验提示。大幅调级用`level`。阈值、属性及普通升级候选边界见[经验增长](../character/character-experience-growth-20261010.md)和[当前等级成长](../character/character-level-growth-current-20261010.md)。等级调整是本地管理策略，不是新的官服升级算法证据。

所有写命令要求角色在线、完成场景初始化并存活。已有`/gm kill`仍使自己死亡，`killtarget`处理可见且可攻击的怪物，不处理玩家/NPC。清除选择报告也清除GM目标；目标死亡、不可攻击、移动无敌、离开可见列表或超出场景范围均拒绝。

召唤后返回每只怪物独立的场景目标ID，区别于数据库自增`id`和原始`client_id`。怪物不受当前地图原有摆放列表限制；仍须具备当前版本合格类型、模型、生命、等级和死亡生命周期。缺少普通攻击或技能能力时继续沿公共能力门控报告缺口，不添加单ID成功例外。临时召唤不建立地图刷新器，死亡后按普通清理规则处理，重启不保留。

PowerShell：`uv run --frozen task gm -- exp 543`、`level 20`、`spawn 40323 -Count 2`、`killtarget 3221225472`。多角色在线时增加`-CharacterId 角色数据库ID`；目标怪物ID和角色ID参数互相独立。

现有POST `/api/gm/command`接受`{command,value,characterId,count}`，只有`spawn`允许非1的`count`。响应角色状态增加`experience`；召唤和击杀响应增加`actorIds`。继续使用已有本机HTTP、请求头及角色注册表验证。

## 来源与公共调用链

**已确认的当前资料和线格式**：Impact18.0.1.58，Game.bin SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，pkg.idx SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。

- `ClientSceneCatalog.GetBiologyDefinition`先查规范库`work/runtime/sqlite/impact_client_18_0_1_58.db`中的C_Biology、中文名称及已有AI、模型/动作、属性Catalog，核对来源版本、布局和哈希；与地图加载共用一个定义解析器。没有新增CSV/JSON资源副本，没有修改资源库结构或已确认字段语义。
- 经验：GM → `CommitPlayerProgressCoreAsync` → 同一SQLite事务里的`CharacterExperienceStore.ApplyRewardInTransaction` → 装备/实时怒气属性投影 → 提交前完整profile验证 → 场景缓存提交 → `PlayerProgressPublisher.PublishRewardAsync`。
- 等级：同一入口 → `SetLevelInTransaction` → 复用经验存储的资料投影、字段合并和来源校验 → 提交后绝对等级S9190、派生属性与绝对经验S19201。仅管理调用显式允许降级；普通奖励发布仍拒绝等级降低。同级设置的满血变化通过公共HP出口同步。
- 召唤：资料原始ID → 公共`CreateBiologyPlacement` → `SharedSceneInstance.SpawnTemporaryBiology` → 原有`AddBiology`实体ID分配与AI/技能/属性构造 → 普通场景兴趣视图S36124。场景共享怪物战斗资料与怒气目标资料，对既有在线观察者也适用。
- 选中目标：既有C18447解析后记住u32实体ID，0清除。击杀先核对当前连接的可见实体，再调用`TryDamage`/`CommitHealth`，保留死亡归属、清理延迟、任务和掉落消费者入口；不直接改SQL或另起死亡事件。

**候选**：AI、普通伤害、怒气、成长和死亡处理继续沿各公共模块标注的V15候选及本地策略。当前S9190读者`0x141134320`、回调`0x14116D060`和C18447发送者`0x1403AE8B0`为已有同样本证据，本批没有启动新的IDA分析。提交后的传输失败不重做已提交事务；重新入场从业务库恢复绝对状态。

## 定向验证与跨模块范围

`uv run --frozen task server:gm:gameplay:check`只编译并执行6组：新增GM成长/动态怪物/目标死亡，既有GM生命及HTTP/TCP，经验成长，场景资料解析，场景TCP视图，怒气范围伤害。覆盖上下调级/同级满血、清零经验、未知JSON字段保留、事务回滚、角色隔离、原始怪物ID、其他观察者看到召唤、目标选择清除/显式十六进制、死亡归属与延迟通知、非法数量/NPC拒绝及提交后断线恢复。

本批必要跨模块修改是GM服务注入、进度存储/发布、共享怪物定义解析、临时场景出生与公共战斗资料查询，测试入口和脚本由当前处理者直接登记；保留在途技能AI相关修改。没有创建其他聊天或要求聊天审批。指定服务端文件复用检查及格式检查通过；未运行全量检查。验证日志位于`work/logs/20261011/gm-gameplay/`，测试只使用独立合成业务库，没有修改真实角色或运行数据库。
