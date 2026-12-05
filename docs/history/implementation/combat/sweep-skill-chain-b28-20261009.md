# 横扫斩的完整范围与动作链（B28）

2026-10-09。当前实机日志中两次 C59811/51502 在 18:05:19、18:05:33
均返回 `skill-result-or-area-consumer-unavailable`；此前只登记学习，没有成功施法消费者。
这解释了没有动作及伤害。客户端拒绝清理与统一冷却交互由本轮 Session 消费复核另记。

本轮已接入一级双手斧 51502 的真实主武资格、2030 动作、三次命中通知、目标范围、
逐目标独立伤害、HP／仇恨／死亡、首次耐久、怒气与独立冷却。
自动链路通过；当前游戏画面与冷却显示仍待用户复测，不登记实机验收。

## 样本、来源与证据

- Impact `game.bin` 18.0.1.58，base `0x140000000`，SHA-256
  `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- 当前资源索引 SHA-256
  `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- V15 `ZoneServer`，base `0x400000`，SHA-256
  `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
- 两个独立 MCP 端点分别执行 `ida:check`，随后 `ida:read` identity 校验模块、基址、完整哈希。
  本轮原件位于 `work/exports/18.0.1.58_21b311448cd9/sweep-skill-b28-20261009/`
  与 `work/exports/v15-server_ff7e039fe330/sweep-skill-b28-20261009/`。
- 当前定义继续只读规范 SQLite，通过 `ClientResourceCatalog` 与原始 client key 查询。
  `C_Spell.ini` SHA-256 `aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`；
  `C_SpellFormula.ini` SHA-256 `8147472d8618b78e6ed386c9137e53607fea5c9fe0757e74ec2ee7d28c856bdc`；
  `Motion.ini` SHA-256 `48de5bfde506e2d8e71bad588ac36e6fbd9f8218ffb5c96cf437ad778ea8fd2f`。

当前解析器 `1411EC750` 的原列4／33／38／40／41分别提供动作2030、目标模式4、
基础CD35 tenths、施法距离输入2、独立float字段5；原10提供cast gate12；
怒气变量key0=25。攻击175与Formula175的当前字段、Formula key与资源引用沿用
[已确认的当前技能输入](targeted-skill-current-inputs-b23-20261009.md)。

范围的业务解释明确采用 V15 `CSpellToLife::HitTest@AB9FE0` 候选：原列41的独立float
适配为正半径，围绕主目标命中时坐标，候选距离严格小于 `radius + target.BodyRadius`。
当前 Impact 模式与字段读法单独确认；不把 V15 地址、结构偏移或完整官服范围算法当作当前证据。
当前无group12修正，由 Session 显式资格提供0。未恢复网格加速，使用同实例演员筛选。

## 修正此前对辅助 hit 的解释

此前 B23 仅查看 `CEventSpellBlastingCut::Execute@D0DF90` 的精确字符串比较，
将 `_hit1/_hit2` 当作没有伤害的辅助键。该结论不完整：

```text
CCharKfm.Integration@56A510
  → SMotion.GetKeyTimeLike@5685C0：选 name 包含 hit，按时间排序，保留原 hurt_id
  → CCharKfm.GetBlastIDCut@569FF0：复制动作的完整选定键列表
  → CEventSpellBlastingCut.Execute@D0DF90：每个键都调用 OnHit
  → CSpellToLife.NotifyHitToOthers@AB9BC0：主目标先执行，再执行其他合格目标
  → ISpell.OnHitLife@AA2350：从每个目标的队列取该段伤害
```

`D0DF90` 的 exact-hit bool 控制后续效果；`AA2552..AA2565` 在此 bool 为false时
仍调用 `OnHitLfeDamage`，`AA256A..AA2574` 才根据bool跳过效果。
first bool 与 hitkey bool 独立，首次资源／攻击触发不等到最后 literal hit。
每个目标的总伤害独立计算，分配完整键数，最后一段补余数。
后续切片以实际执行时刻加原键间隔，迟到不一次补跑全部段数。

| 当前动作2030体型 | 原秒值 `_hit1 / _hit2 / hit` | 当前KEY_Table原9反应值 | 本地候选deadline |
| --- | --- | --- | --- |
| g / b | .466399 / .985599 / 1.517998 | 1012 / 201 / 1012 | .4 / .9 / 1.5秒 |
| l（实机角色body2） | .466403 / .981205 / 1.513608 | 1012 / 201 / 1012 | .4 / .9 / 1.5秒 |
| s | .466401 / .985602 / 1.518003 | 0 / 0 / 0 | .4 / .9 / 1.5秒 |

时间按原先明确的 float 秒→V15 tenths 截断适配；不借用51501的2029时间。
`s2029` 也按同一通用hit-like选择规则保留其完整三键，不复制某一体型的键表。
51501已确认的ReactionSelector0单独保留；当前51502原9与官服1012/201映射只适用于该子集，
不能由V15通用hurt_id转发推定所有当前技能都使用原9。

同版本自有官服 stream2477 的51502 packet5157／5162有两个不同目标，随后5175／5188
仍为主目标；均使用 S8941。反应字段1012／201／1012与当前动作键原9匹配。
首通知Field57=1，后续Field57=0；Field56=0。保存的安全摘要与PCAP/JSONL哈希见
[普通技能结果](../../snapshots/20261016/protocols/ordinary-skill-results.md)。
这些是技能的逐目标结果；Fury第四档51245的 S45144另走原有效果伤害journal。

## 本地执行与边界

`ScenePlayerTargetSkillAreaPolicy` 持有显式半径、当前生物最终目标属性表和完整效果资格函数。
SharedScene在首次命中建立独立目标队列，绑定incarnation，跳过友好NPC、无当前战斗输入、
移动无敌、未知效果集合或已满足尚未移植child条件的对象。
一次动作只提交一次首次武器磨损，之后每个目标各按其自己的命中／暴击结果分配伤害。
主目标先死时，已经建立队列的其他生物继续剩余切片；新演员不能继承旧目标队列。
装备／租约／来源存活变化保留取消，冷却仍按开始时唯一预留且到期允许新施法。

保留原有51501／Fury／品质词条／强化贡献；未知复杂child效果仍需要其真实消费者。
本轮不宣称其他职业、高等级、PVP、阵营完整矩阵、掉落奖励、特殊几何或全部技能已完成。

## 验证

- 私有server与短检runner编译0 warning／0 error。
- `SharedScenePlayerTargetSkillTests`：四体型2030三键与每键metadata、范围严格边界、
  NPC排除、主目标首cut死亡后邻怪继续、单次资源／耐久、逐目标HP总数与原生通知，均通过。
- `SharedSceneFuryIntegrationTests`：原有首次触发、SQL忙时重试、不重复效果和资源检查通过。
- 死亡通知断言与本轮 S63709＋延后移除联动更新，原目标技能TCP链通过。
- 日志 `work/logs/20261009/sweep-skill-b28-domain-check.log`。
  完整Session／运行更新与阶段检查由根任务记录；本报告不代替客户端实机观测。
