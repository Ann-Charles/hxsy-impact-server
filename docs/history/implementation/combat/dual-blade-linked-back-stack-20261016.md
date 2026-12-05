# 双刀额外技能、背击与散华雪层数续查

用户恢复 IDA 后继续接入源码；**未更新、复制、停止或重启运行服务，未编译或执行测试项目**。本记录补充[上一批](dual-blade-public-chain-20261016.md)，不删除上一批 TCP 失败及当时缺口。

## 样本与证据

- Impact MCP `http://192.168.1.9:13336/mcp`：重新执行 `uv run --frozen task ida:check`，再由同端点核对 game.bin、base `0x140000000`、完整 SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- V15 Zone MCP `http://192.168.1.9:13338/mcp`：重新执行带 `--port 13338` 的预检，同端点核对 ZoneServer、base `0x400000`、SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。V15 地址以下均为 VA，RVA=VA−`0x400000`；Impact RVA=VA−`0x140000000`。
- 规范库 `work/runtime/sqlite/impact_client_18_0_1_58.db` 按原始 client_id/client_key 只读查询；核对 dataset、source/字段字典。packageindex `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`，沿用上一批已复算的 C_Spell/C_Enchant/C_SpellFormula payload 哈希。
- 本轮原始记录：`work/exports/dual-blade-followup-20261016/`；`impact-identity-0.json`、`v15-identity-0.json` 保存当前身份。MCP 查询失败的 API 名称/超长输出没有作为结论，后续以分段汇编和正确 API 补读；未绕过 MCP 读 IDB。

## 瞬影杀产气和背后位移

当前资料确认：`C_Spell 51806` 原53为 `51816$1$0`，内部技能 `51816` 对当前目标、无攻击/公式系数，根效果 `120539`。该效果的 `1809(0,4,0,1,0,0)` 经既有公共解码得到移动施法者、动作110、背后偏移1；`1084(100,120509,1,1,0,0)` 在施法者执行120509，再由主武类型211条件进入51850蝶舞气息，当前上限6层、持续200个十分之一秒。产气不依赖51806紫电DOT根是否通过；主武条件仍由来源账本判断。

Impact `sub_1411EC750` 的原53 loader 按 `$` 分成1–3项，写 DWORD+728、WORD+732、WORD+734；单项后两项默认1/0。记录见 `impact-extra-load.json`。这仅确认当前布局和值；触发次数、阶段仍为下列候选消费者，未把 `field_053` 伪具名为已确认运行语义，也未修改规范库或导入器。

V15 `ISpell::OnHitLifeExtraSpell@0xA9B580` 读取额外技能指针与触发计数，最大次数未用完时调用 `CastExtraSpell@0xA9B1F0`，随后计数加一；其调用者是 `ISpell::OnHitLife@0xAA2350` 的 `0xAA3231`。`CastExtraSpell` 依实际目标形状进入公共 SpellFactory，并非某个双刀 ID 的专属入口。证据见 `v15-extra-asm.json`、`v15-hitlife.json`。

源码扩展既有 `PlayerSkillExecutionAdapter.Linked → SharedScenePlayerLinkedSkills`：用“target4、shape0、零攻击与公式系数、有根效果”的能力识别这类子技能，沿父技能已选定的注册公式等级、当前根效果和准确目标代次执行。保留现有公共命中 effect key 后的一次额外技能调度和次数上限，不新增技能 ID 分支，也不单独扣资源或重放父技能。

`CandidateCombatEffectExecution.ApplyMovement` 与 `PrepareMovement` 共用 `StageMovement`。子技能先准备自己的移动命令，再执行根效果；位移、产气及全部后代封入同一提案，场景统一验证后提交并使用既有位置/Buff 发布。失败不提前公布气息或部分位移；这不回滚已经提交的父技能伤害。人物退休、目标代次变化和预约忙继续走已有资格/延迟入口。当前110背后位置与1单位偏移取现有公共移动实现，不另造瞬影杀位置算法。

## 背击候选结算

V15 `CCharacter::IsTargetFaceBack@0x9C6CC0` 使用目标朝向和双方位置，后方角差严格在 `±1.256636` 弧度内。`OnHitLife@0xAA3432–0xAA34DA` 在正伤害的kind2分支检查背后，或由其旧 Spell 标志强制背击；`0xAA3481/0xAA34C7` 使用 double 常量 `qword_1121A00=1.5`，再 `cvttsd2si` 截断，已有背击不重复乘。当前客户端没有提供官服伤害计算消费者，不能把这个倍率写成 Impact 已实测事实。

当前18.0.1.58原始 flags 的bit45在瞬影杀和影遁．暗雷灭杀术上均存在，中文资料均明确承诺“造成背击效果”；全表共有10条带此位，含内部/怪物技能。这是**候选映射，尚未确认其当前原生消费者**；V15用的是不同的bit54，源码不复制该旧位。只读检索当前 `data_parameter` 没有发现可识别的back/背击命名参数，因此没有用未知参数或说明文字臆造一个当前倍率。

公共 `CandidateBackAttack` 以当前 DefinitionFlags 和实时位置/朝向向量判断，普通背击使用既有朝向来源及后方圆锥本地策略，强制背击与位置判断分开。接入 `CombatDamageCalculator`，覆盖普通/有序玩家技能、公共1999触发技能和额外技能伤害；kind18、未命中和无直接伤害的效果子技能不获此加成，空 Spell 的效果伤害不借用它。倍率只在公共技能计算末尾应用一次，再由原伤害分片、护盾/HP提案与发布路径消费；保留 BackAttack 结果标记。

背击标志对应的**当前原生飘字/协议位仍待确认**，本批没有把 V15 的 `0x20000000` 写入当前 S8941。集中测试必须分别观察伤害、位置与客户端表现；源码候选不等于已恢复原生背击飘字。

## 散华雪二层封技

当前数据链：51803上限2层 → 120510的3103条件 `51803,1,2,0,0,0` → 120538，时长40个十分之一秒；120538的2055启用NoMagic。参数无需改成2，也不添加技能特殊处理。

续查证据修正了此前“Reset父实例完全不可见”的假设：

1. V15 `CEnchantMgr::Reset@0xB51930` 在Once前调用 `RemoveFromContainers@0xB4D6D0`；该函数移除type索引 `mgr+80` 及其它辅助容器，未移除主ID索引 `mgr+24`。
2. `CEC_EnchantStack::CanExecute@0xAFCA80` 经 `ILifeEntity::FindEnchant@0xA338A0 → CEnchantMgr::FindById@0xB4AC50` 查询该主ID索引，读取旧实例 `+72` 的层数。
3. `Reset` 的 `0xB51B27` 执行Once，`0xB51B54` 才给旧层数加本次增量；主ID项清理在 `0xB51C0D` 之后，最后重新加入type/time容器。原始证据为 `v15-stack-{0..3}.json` 和 `v15-find-asm.json`。

公共生命周期的刷新条件快照因此保留旧ID层数、排除其type；运行时递归Once期间也维护同样的、仅供条件求值的旧ID视图，并在finally撤销，不重新发布一份父Buff或属性来源。第一次添加仍看不到新父实例；第二次51803的Once看到旧stack1，满足当前1..2条件而触发4秒封技，随后父实例成为2层；封顶刷新看到旧stack2，沿公共NoMagic刷新与计数撤销走。控制到期和显式移除沿既有贡献账本，不重复增加封技计数。本批只补条件查询可见性，不声称完成所有递归同ID删除/重入语义。

## 修改与验证边界

- 必要生产增量编译：`dotnet build src/server/Hosts/Impact.GameHost/Impact.GameHost.csproj --no-restore`、MapHost同命令，均0警告/0错误。输出仅在 `work/build/`；没有复制进运行目录。
- `server:reuse:check -- --files` 对12个修改的服务端源文件通过；`git diff --check`通过。初次误把测试文件传入服务端检查被入口拒绝，随后按其接口仅传服务端文件通过，原日志保留。未运行全量检查，未修改已确认字段语义，因此不触发数据库字段迁移。
- `DualBladePublicChainTests` 新增当前链与分离机制场景：首层不封技、二层4秒封技、封顶不重复计数及撤销；额外技能移动与产气同时准备且不提前发布；前/后/侧方向、强制背击与101→151截断。散华雪内存用例隔离独立DOT/HP适配器，只核当前条件/控制链，完整DOT组合仍待场景验证。`CombatEffectExecutorScopeTests` 的旧“ID父缺席”缓存夹具改为type条件，保留它实际要检验的type子集缓存边界，另修正uint类型键断言。
- **上述测试源码未编译、未执行，均待集中测试**。集中阶段再执行公共效果/技能聚焦用例，并实机验证：紫电开/关和主副武对产气的影响、一次多段命中仅产气一次、六层上限/20秒到期、目标替换及子提案拒绝不部分发布、背后落点/朝向/后续动作不中断、普通/强制背击及暴击/未命中/护盾分片，散华雪首层/二层/封顶/到期/免疫/清除/多来源与DOT并行。

主武新增条款生产者、迅影印记消费/互斥等仍沿上一批缺口，不因本次三条链接入宣布双刀全技能完成。源码、生产编译、集中测试、部署和实机验收分别记录。
