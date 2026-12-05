# 定时技能向量先排完再重填：163公共队列修复

本批按[163真实失败边界](../history/validation/remaining-cannon-projectile-end-right-163-20261019.md)修复公共时序队列，原源码节点仅完成选定静态检查；后继node170已包含此修复。[174真实批](../history/validation/remaining-cannon-timed-vector-173-174-20261019.md)在合法选敌后实际执行两个完整向量及第三轮首项，两后缀各两次单结果并独立HP闭合。173缺选敌前置未检验队列；163旧0Action/0Result不回填。测试源码已补但未由本记录宣称Schedule测试已运行或所有phase/AI验收。

## 当前整类资料

按只读规范SQLite的来源、48字段布局及字典审计全部5120条C_Ai：1676个AI拥有2752个非空定时组，其中142组是多项向量。向量长度分布为1项2610组、2项88、3项36、4项7、5项6、6项3、8项1、9项1；8组含重复技能，全部按原位置保留，没有去重。当前非空向量没有0项、非法宽度或负的既有WORD截窄候选间隔。

审计`work/exports/18.0.1.58_21b311448cd9/remaining-professions-20261019/ai-timed-queue-current-163.json`，SHA-256 `2bd00a77c1549fe514175d62ad1881dcb1fbaf0b3701a164e9ea45e9e1380504`；脚本`work/tmp/audit-ai-timed-queue-current-163.py`。包含全部相关来源、字典及每个非空组完整48原字段。C_Ai SHA-256为`1abcdb0240161294c74823b67b230927cec4da09d4086670cb4b022cc1eb6597`。原15/25/35与18/28/38技能引用为当前已确认字段；阶段、时钟和队列仍是本地候选，未改字段字典、SQL、导入或Catalog，也没有新增V15研究或移植。

当前10019/group2的`52866;52867;52869`只是该完整多项类别的一个实际失败来源。其原间隔8，而163实际首项间隔约9.54秒。旧逻辑在再次选择时先清pending并重排全向量，故后两项持续被覆盖。当前C资料提供完整向量和顺序，但并不证明官服服务器应该如何重填；本次明确采用同phase完整消费策略。

## 公共调度变化

每个场景`Entry`已有独立readonly `CandidateMonsterSkillSchedule`，与其准确incarnation同生灭，不新增PG或持久身份。队列新绑定当前phase：同一phase且仍有pending时直接消费下一项，只有队列为空且原严格整秒条件`seconds > last[phase] + interval`成立才重填。不补偿积压轮次、不合并多次refill、不产生额外随机或额外施放；一次调用至多弹出一个原向量项。

阶段变化、无有效阶段、空定时组及原`ClearQueue`会取消旧尾；各phase时钟、已发stage shout和已完成stage effect状态保持原生命周期，Clear不把它们重置成新incarnation。普通怪物和脚本NPC原先可能在phase=-1时提前返回，现各加一次`ObservePhase`，使离开有效阶段后不能把旧尾带回。owned入口原本即把phase传给同一TakeTimed方法，不改其fallback。

队首仍在定义/冷却/距离/准入之前被消费。缺定义头返回空，不伪造施放或阻挡所有后续项；本批首个实际有定义的选择启动该批时钟，并返回一次`Refilled=true`供既有timed dialogue使用。后续尾项不重复启动时钟或dialogue，实际冷却/距离/公共提案拒绝也不把头重新塞回。全部缺定义时没有成功选择和时钟确认，每决策仍只消费一个项。原向量中的重复出现是两个独立队列位置，是否能施放仍由原冷却和准入决定。

没有修改普通NPC的battle机会选择、RNG归属或owned旧primary fallback，没有引入按技能/怪物ID的例外，也没有通过强制NPC技能、假模式、假元素或授予状态绕过合法入口。效果、HP、准确目标/incarnation、场景预约、动作恢复和源撤销路径未改。本次仅对当前不可变profile的同phase队列做候选调度；动态AI定义替换或跨重登恢复不在支持范围。

## 文件与检查

产品3文件：

- `Domain/CandidateMonsterSkillSchedule.cs`：phase绑定、完整向量消费、单次批次时钟/Refilled和Clear。
- `Domain/SharedSceneMonsterSkills.cs`：phase计算后仅新增ObservePhase。
- `Domain/SharedSceneScriptedNpcCombat.cs`：同样仅新增ObservePhase。

既有`tests/Impact.Server.Tests/SharedSceneMonsterSkillTests.Schedule.cs`同步原cross-phase和缺定义头的旧预期，并补长动作超过interval、完整队列后重填、无phase、Clear/新incarnation和重复向量项的断言。没有改Program或增加runner，也没有运行该测试或编译测试项目。

`server:reuse:check`选定3产品文件及database字段检查PASS，日志`work/tmp/remaining-ai-timed-queue-reuse-163.log`；限定四文件diff检查通过。初次把测试路径也传给server-only检查，被工具拒绝`Not a server source`，原件留在`work/tmp/remaining-ai-timed-queue-reuse-163-test-path-rejected-original.log`；随后只用3产品文件完成正确检查，未把该参数错误写成编译或功能失败。测试文件仅完成源码审阅与diff静态检查。

冻结清单`work/tmp/remaining-ai-timed-queue-source-stable.json`，产品路径数组`work/tmp/remaining-ai-timed-queue-files.json`，测试路径数组`work/tmp/remaining-ai-timed-queue-test-files.json`。每个文件SHA单独保存；相关源码已稳定，不在其它代理retired DOT区域修改。

## 待集中验证

已有Schedule边界测试仍待集中执行。174已复用2972右侧当前合法52101→52110及普通公共选敌，同一新39000实际顺序`52866→52867→52869→52866→52867→52869→52866`，后缀各2个实际Action/单结果，分离主人装备42620后HP闭合；没有NPC强制施放。此批仅确认同phase完整队列先消费再重填的实际有限结果。

阶段切换及无phase取消尾、来源过期/death/return/Clear后不再执行旧尾、真实缺定义/冷却拒绝不重插头、重复位置和新incarnation隔离仍需相应集中测试。资料整类覆盖、静态检查或测试源码存在均不是142个多项组、所有owned/NPC、物理投射旅行或官服AI算法验收。
