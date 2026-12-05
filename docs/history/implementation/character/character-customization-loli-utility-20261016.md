# 指定开发角色的萝莉体型、时装与功能资格（2026-10-16）

用户指定此前三个开发账号的全部角色：萝莉、不同高级时装、开启专精/源神入口、给予翔空/落地技能。账号/角色ID与具体物品清单仅保存在忽略的work请求和报告中，不写入Git。

## 已执行的数据修改

21个角色，原8/8/5分配、角色名/ID、职业、等级、货币、任务、密码不变。外观复用有效萝莉32字节资料，体型bit36..37=2。五个时装格从当前C_ItemMall依职业/体型/部位/等级/品质选择，合计105个不同模板；旧时装通过公共交换移入包内，原物品实例与数量全部保留，85级普通装备不动。

专精使用公共ClientWeaponExpertCatalog.Initialize，当前职业左右分支各初始1级、预算2点，不代选分支或加满。源神阶段由-1提升到0，已有更高阶段保留。翔空、落地由当前资料确认对应62048「翔天术」和62049「急降」，两者C_Spell均kind13、职业mask0；显式以登记值1习得，并填入空快捷栏，不覆盖已有快捷键。该值沿用现有公用登记候选策略，不声称官服等级算法。

## 公共实现与原子性

DevelopmentCharacterRoster.CustomizeAsync提供prepare/apply，账号列表与技能ID取忽略请求文件，无特定角色/物品成功例外。角色UtilityAbilities是独立技能模块持久事实，经Profile/Archive快照保存；ClientSkillCatalog读取kind13/mask0整类显式习得定义，并统一用于入场、成长刷新和学习资格。

五服务及GM停止后，一笔PG事务通过CharacterProfilePersistence.Patch、InventoryStore.AddItems/EquipOwnedTemplates、PlayerWeaponResourceStore完整属性重建与HotbarStore.Save执行。提交前逐角色断言等级、阶段、专精、习得、全部原物品实例/数量与新时装穿戴。离线判断使用五服务选择与进程启动代次，不因旧单进程PID被Windows复用而误判在线。

首轮报告发现一个资料原名「废弃可用」的可穿模板，随即增加整类废弃/未使用/测试名称过滤，后续准备保留已合格且互不重复的衣装，只替换不合格模板，避免重复创建整套。最终105个已穿模板无这类标记；首轮报告保留，不改写失败/修复前证据。

当前库缺少最新InventoryStore必读的inventory_item_lifetimes，已仅执行确需且尚未应用的显式upgrade-item-lifetimes。没有全库迁移/巡检、新测试schema或备份。

## 证据及验证边界

使用当前规范SQLite与公共Catalog，game.bin SHA256=`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`、packageindex SHA256=`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。来源布局为C_Spell87列、C_ItemMall69列；未新增IDA查询，未把C表当作准确S端定义或新确认服务端算法。

必要管理工具与五服务生产图编译0警告/错误，四个修改Core文件reuse通过。未编译/运行测试工程或回归。事务断言、最终报告核对确认21角色体型均2、105个不同已穿模板、阶段0、两项技能登记。uv缓存/TEMP权限错误通过当前调用进程指定work/cache/uv和work/tmp解决；脚本单次ExecutionPolicy Bypass，未改变系统策略。

最终报告`work/exports/character-customization-final-20261016.json`，保留prepare与首轮applied报告。完整构建`work/build/roster-customization/`，日志`work/exports/character-customization-host-build-final-20261016.log`。数据已提交，新增登记读取逻辑尚未发布。用户明确选择“保持停服，暂不更新运行版本”；本批不发布、不启动五服务，后续运行更新另按用户明确安排执行。

待集中测试：三账号选人/重登、萝莉头身与时装视觉，背包满时整笔回滚、旧物品/快捷栏保留，utility非法/重复/撤销状态、专精选择加点。源神成功召唤/跟随与翔天术/急降完整滑翔/急降物理仍未闭合，本次解锁和习得不宣称这些玩法可用或已验收。
