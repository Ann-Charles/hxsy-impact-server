# 破风横扫关联直线攻击修复（2026-10-17）

## 现场与当前资料

用户截图为破风横扫。先核对当前五服务与真实Map输出：实例`a6cae15e-92e0-453d-a146-448c27fc103b`在12:56、12:59两次拒绝52560，原因均为`linked-skill-generator-not-implemented`；尚未扣除资源或进入成功动作。五服务初始认证健康，原流水在`work/logs/20261017/whip-sweep-inspect.json`所列stdout。相同日志中快鞭乱舞52555已观察到血能0→1、4→5、6→7及10→10，这仅确认Map资源变化，不替代血能UI验收。

规范库`work/runtime/sqlite/impact_client_18_0_1_58.db`核对source_tables、source_layouts、field_dictionary与source_payloads。当前C_Spell SHA-256为`aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`，C_Enchant为`a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4`；game样本为`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。查询原件在`work/exports/whip-sweep-20261017/current-data.json`，不另建运行资料副本。

| 父技能 | 原53关联值 | 子技能 | 子形状/前向长度/宽 | 子根与持续 |
| --- | --- | --- | --- | --- |
| 52560 | `52563$3$0` | 52563 | shape1 / 20 / 8 | 121010 / 120tenths |
| 52992 | `52999$3$0` | 52999 | shape1 / 22 / 8 | 121010 / 120tenths |

父技能为target4/shape0、动作2194、E318821；子技能为target4/shape1、动作-1、投射视觉`s318831`、速度30。父/子均selector29，但只有父key0提供施放血能；52992父持续原值为空，子52999明确120。原字段、布局及当前ID确认与服务端几何、触发数量和调度候选分开；不把C表当作准确S表或官服算法。

## 公共实现

`PlayerSkillExecutionAdapter.Linked`按target4/shape1/伤害属性0..6资格化整类直线关联攻击，要求有限正长度与宽度，继续检查原关联控制、已登记Formula和完整效果程序。没有技能ID白名单、说明数值回退或绕过学习/主副武准入。

既有`SharedScenePlayerLinkedSkills`复用父效果命中键触发、原最大次数、租约/incarnation与延后准入。固定父命中时的来源位置与目标方向；重试不读取新的输入或来源移动。零方向仅使用已存在的角色朝向。公共shape1几何提取为`ScenePlayerTargetSkillAreaPolicy.ContainsLine`，前向长度、宽度/2与目标体半径来自同一规范定义；其它shape与关联地带保持原行为。

子攻击仍走既有关联执行器：独立子伤害请求、当前目标属性快照、元素/护盾、原根、血能爆发命中、共同效果提案、实际HP/死亡奖励/威胁与结果出口。父资源与资产费用只提交一次；子攻击不重复执行父Cast资源。父变体的零时长包装不被当成子技能缺失，也不拿父持续时间覆盖子技能120。

提交后增加内部`TriggeredAction`动作事件，复用当前S42606完整定向动作与显式终点，使用子技能ID/资源，省去第二次S40994输入起手，冷却为0；不是新增协议布局。子动作清理继承的保持/准备/移动/子链/施放资源呈现上下文，随后仍用公共命中结果包。日志新增`local linked directional committed`及skill/cast/victims/range/width。

方向、触发上限和立即命中沿本地关联技能候选；未实现按速度30推迟服务端冲击波伤害或逐个传播命中。现有S42606消费依据复用当前定向技能链，本轮没有开展新的IDA操作或将静态资源当作真实动作验收。

## 最小复现与检查

`LinkedDirectionalSkillTests`已登记到既有效果工厂测试组。本次只以`work/tmp/whip-sweep-repro-before/`、`whip-sweep-repro/`独立编译这个测试文件，读取规范Catalog、生产适配器和共享场景，使用合成角色/目标属性与两切片；不编译整个测试项目、不写PG、不运行模块或全量回归。

旧运行快照失败为`Linked directional admission failed: linked-skill-generator-not-implemented`，见`whip-sweep-repro-before.log`。最终`whip-sweep-repro-after-final.log`基础/变体分别命中2/3个前向目标；背后、侧外、超长排除，变体独有长度覆盖通过；核对子独立伤害/原根、目标获得持续伤害易伤6%、准确一个S42606无重复输入起手、父费用一次、血能1以及后续推进不重播。

过程记录保留：初次全构建遭本机TEMP拒绝；改为进程级work/tmp后，工作区在途Game接口尚未同步导致失败，随后原作者改动到位，未覆盖其有效修改。试验新增普通目标静态资格门会将变体父零时长121010视为属性缺失而漏掉主目标，该尝试已移除，最终复用既有关联执行器的完整运行快照链；未修改通用Buff零时长生命周期。各诊断日志保留，不能当作最终通过记录。

最终生产增量构建`whip-sweep-production-build-final3.log`为0警告/0错误；修复过程必要重编译不等于部署回归。5个战斗生产文件reuse通过，所选diff检查通过。新增组合/真实学习和模型、连续冷却、血能爆发、移动/断线/退场、PvP、完整职业行为待集中测试；客户端横扫、冲击波与UI待实机。

## 运行更新与管理入口修复

沿用本聊天职业技能修复复测的更新授权。第一次`down all`未触碰当前运行，因旧Gateway drain root`3607fbe4-a726-4047-b0c6-8a9f7160bbe7`仍指向旧实例`b67efd1d-778b-48d4-be78-a9651311d147`而被拒绝。此前其它部署已留下该准确实例的`crash-retired`原状态与故障退休记录，见`scene-entry-flat-deploy-crash-retired.log`，但未完成的drain指针未归档。

管理器新增公共归档步骤：仅在旧请求与当前实例不同、存在准确旧实例退休记录/原状态且旧进程已退出时，将原drain以`.crash-<instance>.json`保留后才建立当前实例新请求；已有档案必须完全相同，否则继续拒绝。未退休/仍存活的旧实例仍为硬门，原`Complete=false`和崩溃记录保留，不宣称旧请求正常保存。Manager必要增量编译通过；实际重试覆盖此故障路径。工具源码不在server:reuse:check接受目录内，调用被拒记录保留于`whip-sweep-manager-reuse.log`，不记为通过；diff检查单独执行。未强杀当前进程、未调用新故障退休、未更改PG。

本次五服务共同优雅停止，日志均`forced=false`；刷新停止host pins，复制完整构建及依赖后启动。13:11认证检查Archive/Login/Game/Map/Gateway为32628/36956/22828/36692/27804，均Ready且AdmitsNewWork，6545–6548由Gateway正常监听。Map全部52文件与构建一致，共用Core在Archive/Game/Map一致，SHA-256`18777a77c669599f4b82ff862d5c8e29bb7f38862a1297ac3b0969f8f6dea68e`。各宿主运行哈希与已部署身份/认证健康一致。

运行目录包含54/15/58/52/17个完整依赖文件。复制完成后13:10:54–59工作区另有并发构建更新Game/Gateway自身DLL/PDB各4文件，晚于本次13:10:29–30快照；它们未随本次技能修复再次部署，不能宣称当前整个build目录仍逐文件等同运行版本。差异、时间与哈希保存在`whip-sweep-deployment.json`，本次相关Map/Core无差异。

流水`work/logs/20261017/whip-sweep-{stop,stop-retry,configure,deploy,start}.log`、`whip-sweep-fleet-after.json`与`whip-sweep-deployment.json`。未执行数据库迁移、备份或额外全量测试。改写前正文保留于`docs/history/snapshots/20261017/whip-sweep/`。
