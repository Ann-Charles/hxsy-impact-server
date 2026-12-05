# 法书与小竖琴真实批次故障修复、极意本地候选（2026-10-18，fix002）

本报告接续[首批实现与验证输入](book-harp-staff-public-mechanisms-20261018.md)。首批部署后的真实持久角色原生记录与本次源码修复分别列出；本次没有创建夹具、修改PG业务数据、清理身份或启停服务。源神、完整职业与两队Boss总验收继续由总批次记录负责。

## 实际故障与公共修复

| 真实输入与证据 | 已定位原因 | 本次源码处理及未验收边界 |
| --- | --- | --- |
| `work/logs/20261018/six-harp-right60-001/`，角色2963，51701/51702/51705/51707/51711先Started与本人音律Buff，再取消且没有伤害/恢复；51710有246565实际伤害，51708辅助根接纳 | `TryBeginPlayerTargetSkill`先构造计划，再提交caster资源/附加根；音律提案同步发布完整Buff属性帧并增加Actor revision。此时pending还未安装，公共Buff rebase找不到这个新cast，随后Prune比较旧revision而取消 | 完整预检、时间参数与能力/动作计划先冻结；同一场景turn提交原提案后，将该计划绑定精确的新revision再装pending。不放宽旧revision、不改缓存、不增加扣费后的新资格门。Prune分别记录lease、生命、效果资格、属性revision和目标incarnation等实际原因。修复后真实效果待新发布批复测 |
| 同一琴批51703/51706准入拒绝 | 当前bit41、正warning、preparation action与真实动作组合未进入普通读条能力 | 合作者已将整类当前普通读条接同一pending/preparation通知路径；修复随同一Map增量构建通过，真实读条/打断/恢复仍待复测 |
| `work/logs/20261018/six-book-right60-001/`，角色2965，52007接纳后以`skill-effect-proposal-stale-at-commit`终止 | Map实际拒绝为`effect-world-action-preparation-rejected`，包含AreaChild与Summon；1080把“定点出生于目标位置”误映射为“目标拥有召唤物”，使敌对biology成为OwnedOwner，公共world入口拒绝 | 1080同类定点图腾/陷阱使用caster拥有者与target出生位置，保留当前模板、技能组、来源、生命周期与完整出生资格，未增加技能ID成功例外。真实出生、攻击、清理与寿命待复测；现有P4秒数候选与梦魇文字6秒的差异没有借本次归属修复伪称已确认 |
| 同一书批52006/52014有本人根，4秒窗口无正恢复；52008/52016/52017均报`effect42586: source-basic-attribute-snapshot-unavailable` | 实际Map在02:01:35.054、42.141拒绝`periodic-health-source-snapshot-changed`：治疗数值读取同提案preview，却用live工厂引用校验该preview。失败令该owner clock fault；42586施法装备proc在02:01:33.770产生约8秒来源，工厂按deadline到期，但未提交的生命周期清理仍留known状态，后续属性来源门正确拒绝 | 合作者将staged数值帧与真正live SourceBaseline/TargetBaseline分开保存和校验，retained rebase重取完整底层fence及同提案preview。没有放宽42586属性来源门。周期恢复、期限后known/工厂一致及后续施法仍须真实复测 |

`Profile.SourceCache`是带来源与装备baseline的稳定登记缓存。音律、元素及临时增益由同一AttributeFactory持有；它们没有写入该基线。首命中DeferredWear重新投影装备并组合attacker；普通路径从实际source/target完整属性帧PrepareSpell，ordered路径从同提案`execution.ReadPlayerAttributes`计算。因此revision绑定不替代本次Buff属性消费。无/有资源同条件伤害、治疗和层数对照仍是待测项目。

## 极意生成：当前原值和明确本地候选

继续使用首报告列出的规范SQLite与相同game/package/C_Spell/C_Enchant哈希。此处没有新增V15查询、对照或算法移植；旧五族政策的原来源标签仅保留在`HistoricalGenerationPolicy`作追溯。

当前C_Spell原75按selector3、mask64、kind2、bit37、非空效果根归出六个逻辑生成家族。52018..52022共五条记录除原始ID外其余86列一致，同组52018、主根52018、附加根52021。记录数不等于生成权重。TextIndex5812当前文字提供50幽能阈值，当前UI提供三槽；没有恢复官服生成权重或额外进入条件。

用户本批明确采用的政策为`local-equal-logical-family-single-draw`：每次阈值事件在去重的逻辑家族中等权抽一次，以每组最小当前client_id为规范代表；原alias完整保留但不会多占抽样权重，临时输入仍只能使用S37227实际队尾。一次生成、溢出丢弃、满三项淘汰最旧和准确队尾弹出沿现有公共资源链。它是本地候选，不宣称官服概率。

| 原75组 | 队列规范代表 | 保留alias | 当前主根/附加根 |
| --- | --- | --- | --- |
| 52010 | 52010 | 52010 | 52010/空 |
| 52011 | 52011 | 52011 | 52011/空 |
| 52012 | 52012 | 52012 | 52012/空 |
| 52013 | 52013 | 52013 | 52013/空 |
| 52014 | 52014 | 52014 | 52014/空 |
| 52018 | 52018 | 52018..52022 | 52018/52021 |

极意主根52018有当前period1，以及敌方/友方7001 mode4、radius20，分别短期施加52019与52020；前者为暗/火承伤5%，后者为全元素技能10%。附加根52021完整执行50372条件、伤害3%、主武技能5%与1082→52022；52022提供穿透500并继续1082→120582，后者检查原52021并给予移速10%、最大5层。当前文字表明主武法书附加与“已处于极意”再施放移动叠层；公共条件执行保留这些门，不按ID特批条件或固定补属性。

左60的120566以2215为组52018附加120567。120567是有实际持续期、最大2层的攻击事件根，event slots1/2为两个2217组向量，不能当作没有consumer的空marker。原62是当前本地化文本`虛空禁術`，原63也只见文本而没有数值行；旧event header将这些未知原列强制解析整数导致拒绝。本批删除该误判，保留原列、原文与未确认状态，不作语义列改名。

领域参与者由完整当前命令图发现：新自体根与已有实例中的友方mode3/4范围命令按真实caster、中心、半径登记当下队友，再由每个实际cut重新选择目标。周期同一入口会发现原施放后才进入领域的队友。登记不产生应用、临时技能或持久身份，也不放宽实际条件、范围和incarnation检查。

## 左右效果消费者审计边界

fix002只读报告实际加载上述生成定义并保留全部家族、alias与政策；六职业selector/变量形状仍在同一报告。法书、小竖琴、双手杖左右60各2/2来源Project可用，道路各57/57合法最短路径来源Project可用。这些数字不证明运行效果或任意道路组合。

已接来源的技能授予/替换2301/2304、技能修正2202/2204/2208/2216、命中图2215、普通属性/条件属性、2100期限、右书52047及左右琴50844/50851事件均有生产消费者。120566需要真实生成52018、左60激活、实际攻击事件后才算验证；51747/51748的零时长自体命中图、杖1999/内部场、切分支撤源和范围队友动态加入也仍待真实验证。尚未观察不等于已确认缺consumer。

首checkpoint还定位到琴road50396的运行消费者缺口：来源compiler已能生成command-only kind0事件投影，但普通scene runtime的kind门仅允许1/2，实际道路proc会拒绝`ordinary-spell-effect-kind-unavailable`。总批次随后明确要求本次补齐，现已接公共能力判定：必须为完整event decoder产出的同原ID/原字段/原宏投影，Gaps为0、至少一个Once命令，所有属性、Start/End、时钟、事件图、护盾、控制、形态、技能命中、移动及其它生命周期通道均为空；scene仅接此能力，runtime同时强制duration=-1。任意非事件kind0、未知payload与有限载体仍保留拒绝。原rearm、概率、条件、实际目标及子图消费者保持完整。50396实际proc次数、目标HP/属性、重入和冷却待真实复测，不能从57/57来源Project推成已验收。

## 检查与交付

- 隔离构建根：`work/build/book-harp-staff-fix002/`。MapHost与ClientData必要增量编译0警告/0错误。ClientData初次指定`--no-restore`时隔离目录无该tool的assets文件，正常还原后增量构建成功；没有影响默认构建或运行服务。
- 八个修改生产文件的`server:reuse:check -- --files ...`通过；没有新增字段确认，不运行database语义检查。
- 补齐kind0事件消费者后同隔离MapHost增量编译0警告/0错误，四个相关生产文件再执行reuse通过；事件能力输出只作静态资格证据。
- 只读来源产物：`work/exports/20261018/six-profession-capabilities-fix002.json`；包含BookVoidGeneration与六职业同样的来源/selector/专家/道路资料。
- `BookVoidResourceTests.cs`已更新六逻辑族、alias不能额外加权与原附加根不丢失的待测断言；未编译或运行测试项目，没有夹具运行。真实回执由总批次生成，未把本次源码修复标记为游戏验收通过。
