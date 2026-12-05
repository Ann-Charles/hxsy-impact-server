# 攻击 / 防御点数与六轴分配（2026-10-11）

## 问题与处理范围

用户实机发现属性窗攻击/防御点数为0，六轴均LV0。原经验消费者尚未接入等级资料中的点数分档，
原生分配/重置消息及登录状态也缺消费者。本批补齐普通等级1..100的分档取得、旧角色对账、六轴分配、
金币重置及登录/成长/操作完整状态出口。小兔子4级、经验0时应有攻击3点、防御0点；防御第一次在9→10级取得。

`StatPoints`保存两种应得总额和六个分配等级；余额只计算不另存。旧JSON无此字段时默认为0，登录按当前等级和经验重建应得总额。
重登与重复发布不会追加点数。行政降级仅清空超出新预算的分配侧，保留合法分配侧；不收游戏重置费。

## 当前样本与原始证据

- Impact `game.bin` SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，base `0x140000000`。
- packageindex SHA-256：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- 规范库：`work/runtime/sqlite/impact_client_18_0_1_58.db`。
- 当前MCP13336 raw：`work/exports/18.0.1.58_21b311448cd9/player-points-20261011/`，job01..25。
- V15 ZoneServer SHA-256：`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，base `0x400000`。
  本批13338 identity/方法清单位于 `work/exports/v15-server_ff7e039fe330/player-points-20261011/`；
  算法复用[V15分档与PP消费者](../../research/v15/v15-experience-points-reconstruction.md)，不作为当前协议/字段证据。

IDA全过程使用规定端点，13336握手失败时明确停止依赖查询；用户恢复后重新检查并继续。
`point-codec-slot-details.json`含py_eval局部变量被旧global捕获的问题，作废；采用普通for循环生成的
`point-codec-slot-details-correct.json`。部分decompile导出返回相邻大函数，已用实际thunk跳转与寄存器/全局ID链重新定位，
不能将 `full-140395750.json` 当作C49976证据。

## 已确认：等级资料及当前消费者

`C_Level.ini`：source75，V.34，97列150行；资源hash `9c7b02405e3eb335`，
原文SHA-256 `ff8edeff82850b386908d8ae7736b855a2728522c449d3739e0db806aaf6f0a5`。
保留原序号、原文、BLOB、client_key和来源hash，同批更新语义SQL名、字典、导入/迁移、Catalog与消费者：

| 原列（1起） | 语义SQL名 | 当前证据 |
| --- | --- | --- |
| 10 | `attack_point_progress_raw` | reader `0x1412356D0`按分号构造LevelRecord+48整数vector；HUD `0x140780DA0`使用Level+1行的四分档标记+75..78 |
| 11 | `defence_point_progress_raw` | 同reader构造record+72 vector；同HUD使用标记+71..74 |
| 66 | `stat_point_rating_demand_divisor_raw` | 同reader原列66写signed short record+338；四种rating帮助函数读取它作为等级需求除数 |

reader按顺序从已确认列35/record+208前进到列66/record+338；完整MCP输出为 `level-reader-unpaged.json`。
原列10/11全表仅25/50/75/100，可为空或以分号组合，同一行不存在重复标记。原列35已登记的
`adventure_road_reset_gold_raw`也由当前PP重置UI `0x140C79070`使用，不另设硬编码费用表。
角色窗 `0x140C84140`读PlayerData+2036/+2040；六轴已分配等级位于+5544..+5564，见[原生消息说明](../../snapshots/20261016/protocols/player-stat-points.18.0.1.58.md)。

`C_Parameter.ini`：source85，V.1，3列976行，原文SHA-256
`d9dbcb6ee6a39fc888d191c113b9da02a8942288fa6af455abf2ef84ef8fd831`。
直接复用已确认的 `numeric_value_raw` / ClientParameterCatalog，不建参数副本。

| 分配轴 | 当前函数 | Parameter原键 | 贡献 |
| --- | --- | --- | --- |
| 伤害 | `0x140539BD0` | 1（0.35） | `roundf(points*parameter*100)`，百分之一百分点 |
| 暴击 | `0x14053C0B0` | 2（0.25） | `roundf(points*parameter*demand)`，固定rating |
| 速度 | `0x14053EEC0` | 3（0.3） | 同上 |
| HP | `0x14053EB60` | 4（0.58） | 百分之一百分点 |
| 防御 | `0x14053CCE0` | 8（0.2） | 固定rating |
| 闪避 | `0x14053DDC0` | 9（0.35） | 固定rating |

需求算法由当前 `0x14053D950` 及上述调用处确认：除数>0用 `(level²+30)/divisor`；否则 `level²*0.05+1.5`，
取不小于0，**没有280上限**。原键1..95除数10、96..100除数9；直接按原键查询，不能把fallback公式用于正常现存行。
伤害点倍率先于外层百分比；HP保持客户端的百分之一HP中间取整阶段。四种rating固定值先加，再应用外层百分比。
六种点数贡献在公共装备重建时编译，SkillAttackComposition保留伤害点系数，技能额外增伤在同一外层阶段计算。
战斗读取已编译缓存/属性快照，不在命中时查等级表或重新接入点数来源。

## 候选与待验证

分档发放采用V15 `GainExp/GetLevelPP/GainAtkPP/GainDefPP`控制流程（该样本VA见引用文档）：
f32经验比例×4截断，跨过分档时取得对应点。当前客户端已确认Level+1资料、标记及所有消息布局。
本地以已完成等级行的标记总数，加当前经验已到达的下一等级分档数进行对账。
现有普通经验政策仍为单次最多升一级并夹住下一等级余量，未扩为多级循环。

完整官方角色基础成长、转换属性宏、觉醒/变身模式尚未完整还原；本批是普通无转换范围的当前输入接入，
不宣称所有官方最终属性公式已还原。既有武器攻击间隔的V15候选需求公式是独立消费者，本批未扩大修改。
尚待真实客户端检查属性点图标提醒、推荐/确认/重置点击与面板视觉。

## 实现与事务

统一 `CharacterExperienceStore` 在每次经验奖励中更新点数，而非只在升级时更新；统一成长出口发送两侧完整状态。
登录先对账点数，再走公共武器重建。`CharacterStatPointStore`在单一owner事务内读档、校验增量、更新六轴、
调用公共货币Debit及武器RecalculateInTransaction；场景预检通过后才提交。拒绝不花点、不扣费，空侧重复重置不再次扣费。
JSON仅替换StatPoints及公共重建负责的字段，保留未来字段；HP增加不治疗，重置导致上限下降通过公共生命出口发布夹取差值。

成长联测还发现既有装备评分重建修改PacketField180，但经验保存遗漏该字段，造成重登不一致；同批将它纳入公共成长JSON合并。
未改其他来源的评分算法。共享文件在途语法/编译错误由原作者随后修正，本批保留其有效改动，没有覆盖整份文件。

## 验证入口

`uv run --frozen task server:stat-points:check`仅覆盖本模块及直接影响的成长、冒险被动、快照与Buff来源链路。
新增定向包括4级旧档对账、四分档取得、两预算、六轴、99上限、超额拒绝、原生编码、场景预检回滚、
金币不足/正常重置、重复空重置、未知JSON保留、100级除数、技能消费者及真实加密TCP重入/HP夹取。
交付记录在下方补充实际运行更新与检查结果。

## 交付结果（2026-10-11 12:22）

- 9组模块及直接受影响链路定向通过；规范库迁移后重跑两组点数验证通过，六轴实际重建验证通过。
  日志：`work/logs/20261011/player-stat-point-tests6.log`、`player-stat-point-affected-tests.log`、
  `player-stat-point-post-migration-tests.log`、`player-stat-point-six-axes-final.log`。
- server/client-data-tool/GM编译无警告无错误；20个修改服务端文件的reuse及`--database`字段检查通过。
  仅按选定文件执行diff格式检查；未运行全量测试、check、历史审计或pre-commit。
- 仅C_Level来源迁移3列；原文BLOB SHA-256和150行数量不变。迁移前备份：
  `work/runtime/sqlite/stat-point-backup-20261011-122026/`，同时保存业务库与规范库。
  规范库schema5，当前工作区业务库schema20；本批点数使用现有profile JSON，没有另建点数表。
- 本地服PID38368，运行DLL `work/runtime/server/d3d8b2ad3598435888efa2709879ae78/Impact.Server.dll`，
  SHA-256 `85b2b545aafaf0ea73f44dfae7dc7e0b136132b6cb78643c91ad2165db7b9ca0`。
  GM PID38136，GM副本的Impact.Server依赖hash与服务端相同。
  6545–6548四端口、6545/health=ready、6580/api/gm/status=local-resources正常，stderr为空。
  运行记录：`player-stat-point-server-health.json`、`player-stat-point-gm-health.json`（均在同日期logs目录）。
- 原生消息已登记语义overlay；当前冻结注册表join验证1140条，输出
  `work/exports/18.0.1.58_21b311448cd9/player-points-20261011/rmi-points-marked.csv`，未修改冻结map。
- 旧角色再次进入场景将自动对账；真实客户端分配/推荐/重置点击与显示仍待实机复测。
