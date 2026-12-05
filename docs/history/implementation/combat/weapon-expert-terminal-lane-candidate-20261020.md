# 专精效果线有界末档延续候选（2026-10-20）

旧公共选档在90级同时撤掉21职业左右路线的第二、第三条效果线，虽然当前专精成长还能继续到99。镰刀真实085从60增长到90后，HP百分比35→20、MaxHP81634→72809，精确变化来源为`weapon-expert/2048/1/24`的50907/macro2085/HP15撤销。本批保留这些旧事实，改为明确的公共本地候选：只在完整路线的已知等级范围内延续各效果线末档。没有按职业、路线或技能ID恢复特例，也没有修改C表原89或把C表当作准确S端定义。

## 资料与调用事实

规范库为`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`，只读核验原client_id/client_key、source_tables、source_layouts、field_dictionary及source_payloads原字节哈希。Game为`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；Index为`f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。

| 来源 | 版本/完整性 | SHA256 |
|---|---|---|
| C_WeaponExpert.ini | V.1/18列/66行 | `9da40f7d0b24f1cd1a6bb689790d36cfad29f77b966c7d471c945b80658df4b3` |
| C_Level.ini | V.34/97列/150行 | `ff8edeff82850b386908d8ae7736b855a2728522c449d3739e0db806aaf6f0a5` |

当前字典确认原6..8为三张effect-ID组/等级上界映射。完整42路线均有三条线：第一线38条只含99，3条含59/99，1条含29/59/99；第二、第三线全部为29/59/89。因此现有严格末端规则在90撤空84条效果线，是全类结果。84条第一档说明全部明确30级变更，第二档83条明确60级，另1条复合效果文本同时含30/60；84条末档均没有后继等级变更提示。这支持保留30/60边界并选择末档延续候选，不能单凭缺少90行推定官服算法。

Route24原三列为`50901$99`、`50902$29;50903$59;50904$89`、`50905$29;50906$59;50907$89`。旧333BE实际Catalog在60/89选50901/50904/50907，在90/99仅50901；旧100返回空。本地保存等级为1基、线上状态包原样发送；当前UI既有导出以保存等级+1查C_Level下一阈值，不能把这项加一解释成所有效果查档都要减一。简单减一会把明确30/60变更推到31/61。

原52在C_Level行2..99为正，行100..150为空。现Threshold(level)读取row(level+1)，因此90仍有正阈值，99读row100为零终端。这是当前资料消费及已记录本地成长政策，不是官服上限或成长公式实测。本次效果上限API不依赖、更改或额外调用该阈值终点，而从完整效果线本身推导；两者在当前源中同为99。

本批SQLite MCP来源预核不符：其C_Spell、C_Biology哈希与规范库不同，不能因C_WeaponExpert恰同就混用实际字段值。全部实际值改由规范库及对应Core只读Catalog获得。旧20261013当前Impact原件的Game与Expert/Level payload相符，但当时Index不同，只复用既有布局/协议/阈值调用证据，没有把它作为本批全资源身份。没有新增V15研究或IDA查询；旧来源标签及旧失败原件保留。

## 最小公共实现

仅修改两份产品文件，原始上界及语义字段不变：

- `Domain/WeaponExpert.cs`：新增`GetEffectMaximumLevel()`，拒绝非左右分支、三线数量不符、空线、零/不递增上界、空/零/重复效果ID组。取各线末界最大值作为本定义来源范围。`EffectsAt`先拒绝0或超过该范围，再选择首个包含等级的原界；仅该线到end时延续同线末项。
- `Persistence/ClientData/ClientWeaponExpertCatalog.cs`：装载左右分支时立即验证完整结构；同一classMask/branch若有多个定义，整体上限须一致，否则诊断拒绝。另一条定义不能替不完整定义提高合法范围。旧`Advance(...out credited)`的既有变更完整保留，未改经验计入、终点、奖励或持久行为。

候选改变的是公共效果选择，现有`ClientWeaponExpertEffectCatalog.Project`、属性工厂、技能grants/swaps及公共已学状态出口继续复用；不增加单技能补偿、HP固定值、强授技能或数据回写。共通专精费用原路径不应用此末档政策。后续资源若改变整体边界，应按其完整来源及本候选资格重新核准，不能把本批99理解为无限最大等级。

| 冻结产品源码 | SHA256 |
|---|---|
| Domain/WeaponExpert.cs | `e648d96580af92aa228787fe95e2a002553efd8e5dd447865783f9d0fcdcb21c` |
| Persistence/ClientData/ClientWeaponExpertCatalog.cs | `f915de7cd3b3566cf04b0b7bd17ee647aeb72078e1720edf9d74b1f2d5b1b266` |

## 检查、构建与发布的实际范围

两文件Roslyn语法树0诊断，差异空白检查通过。`server:reuse:check`的Task外壳实际先因子uv读取全局缓存`.git`遭access5拒绝；随后直接运行相同`uv run --frozen python scripts/dev/check_server_reuse.py --files <两文件>`，实际PASS2。没有更改检查规则或用全量测试替代该检查，首次失败保留。

根负责人025必要产品增量构建实际退出0，1203份来源和196份工件冻结，Core为`067AB63749618390428DA0C44ACC76AA945C04FFFEA4A62439C203F561769AD6`。随后公共发布的196份运行工件逐项hash一致，五服务saved authenticated Ready；本稿只读取既有发布证据，不另操作服务。Map完整不可变运行目录为`work/runtime/services/map/snapshots/20261020-0949053553602-3bd208483f91/`。这些事实证明构建/发布范围，不证明真实技能效果。

根负责人从该完整Map目录实际执行新只读边界探针exit0，输出`work/tmp/weapon-expert-terminal-candidate-post025-probe-20261020.json`，SHA256 `5e8874680214b58d588f8234e501d3f0be710c3e6f3be57d23c980817076cb84`。独立复核probe源hash、实际Core前后hash及原始18字段；没有从work/build混载。全部21职业42路线，共588个实际边界样本：504个有效等级选择正确，84个0/100边界准确拒绝。另13个纯内存派生异常定义分别拒绝null effects、缺线、null/空线、null tier、零/重复/倒序上界、null/空/零/重复效果ID组和共通定义。它们没有写库或创建业务夹具。

当前Route24在60、89、90、98、99均为50901/50904/50907；0和100返回明确`weapon-expert-effect-level-out-of-range`。普通分档29/30与59/60保持，原三种额外首线结构也按原界换档。13个负例覆盖定义结构；Catalog同路线多定义上限不一致的分组诊断已编译，但本批没有通过修改规范库制造该组合反例，不能把它扩写为已实际跑过的场景。

## 真实验收与候选边界

静态探针证明新Core正确执行有界公共候选，不证明官服终端规则或当前GUI显示。根负责人随后实际087重新加载同一真实镰刀角色，选支前保存Profile仍右90/0、左1/0。原生S49406在序列32实际将52505替换为52513/raw85，独立当前公共Rebuild中的52513有效等级88，Route24为50901/50904/50907；右90旧持久冷值MaxHP72809与当前Rebuild81634分开记录，没有把重新投影冒充旧值未变。

087唯一真实C64683正文`ABFC0000`选择左支0，预算仍91，两个分支等级/经验/配置不变。后续原生S49406把52513换回左1合法52505，并把52507替换为52845；Profile与当前公共投影一致，实际currentHP57769未治疗。正常Confirmed为epoch46/version270、无owner/lease0。已落独审`work/tmp/retained-expert-selection-087-independent-review-002-20261020.json`，SHA256 `e7b36fc237a1f4a0ecae39f397c0a0de66f71facb28bfefcf809f357d467aee0`，全部自身检查通过、`Records=[]`；其独立当前Catalog来源为`retained-expert-selection-087-current-catalog-review-002-20261020.json`，SHA256 `0072ee289178a3d80c522ab75f3f7b456edf1c19b236c505fd80d0fd1ffd7dbf`。本稿只读取这两份已落输出，没有重跑会话或扩大审核。

这证明新90档的实际重载登记和真实选支公共路径，**没有执行右90新52513释放**。该档完整动作/End、护盾吸收及完整效果仍另验；088左经验和089左中档技能的真实后续结论不在本产品候选记录中代为新增通过或更新计数。

旧085经验增量和HP变化、086旧90上下文合法52505动作通过均按原Core保留，不回填或删除。新候选使90与60..89共享末档被动；应重新从保存Profile和当前公共Project建立合法技能来源，不能把旧52505登记直接当成新版本仍合法，也不能把实际替换后52513登记当作护盾吸收、完整Buff期限、官方数值或GUI已验收。本产品候选记录不新增技能通过；后续来源资格与逐项释放验收另记。

## 关键只读证据

- `work/tmp/weapon-expert-upper-bound-canonical-20261020.json`，SHA256 `cfc77e6edd2fcf13477d90d96b34f1bb2522664a92ef997c286bd99251149367`：全部66原行、字典/source/layout、全部126线、效果说明、150阈值。
- `work/tmp/weapon-expert-upper-bound-current-core-20261020.json`，SHA256 `6707c0816f2a91689ba81ece83804e9ac6f0498405905081626e795da5e00a68`：旧333BE的672个实际选择样本，原件不改。
- `work/tmp/weapon-expert-upper-bound-readonly-handoff-20261020.json`，SHA256 `a66702caa839d06a0b3931ff48d0f1dd3635589a470cd5d85afac14513813530`：原研究的完整事实、候选和证据身份。
- `work/tmp/weapon-expert-terminal-candidate-parse-20261020.json`：改变两份产品源的语法与冻结身份。
- `work/tmp/skill-release-expert-tail-fix025-product-build-proof-20261020.json`及同prefix source/artifact manifest：根负责人一次必要构建。
- `work/tmp/skill-release-expert-tail-fix025-published-20261020-fleet.json`及同prefix all-artifact-hashes：真实发布身份/完整196工件。
- `work/tmp/probe-weapon-expert-terminal-candidate-20261020.ps1`，SHA256 `80aec317f175f76c63c8679bea011b1678fe328eb8bea24d24f672890882851a`：新probe源码；旧probe不覆盖。
- `work/tmp/weapon-expert-terminal-candidate-post025-probe-20261020.json`：新Core实际边界核准，`Records=[]`，没有技能释放通过结论。
