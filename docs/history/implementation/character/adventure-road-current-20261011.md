# 冒险之路：当前客户端核对记录（2026-10-11）

## 范围与状态

用户实机发现源核炮角色的冒险之路所有节点仍上锁，剩余点数为 0。现已接入当前资料读取、点数校验、节点选择持久化、学习/重置与原生状态同步。完整中央被动及多种条件效果仍缺消费者；不把开启图标视为中央被动已生效。

当前协议、资料布局和 ID 只依据 Impact `18.0.1.58`。客户端 `game.bin` SHA-256 为
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，模块基址 `0x140000000`；packageindex SHA-256 为
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
不使用 V15 证据代替当前协议。

## 已确认：资料库来源

当前规范库 `work/runtime/sqlite/impact_client_18_0_1_58.db` 的
`source_tables/source_layouts/field_dictionary/source_payloads` 中：

- 来源 15：`data/db/C_AdventureRoad.ini`，资源键 `e34c3e71c09e6f79`。
- 来源 SHA-256：`24860021e2db17080c5f3bd6f1cae0ae377dadf8ff7b229846eca6feaaa212af`。
- 布局 29：`data_adventure_road`，版本 V.1，11 列、189 行；编码 utf-8-sig，归档 BLOB 长度 9697。
- 原始键在 `client_key` / `client_id`。`field_002` 出现 1–21 的分组，每组 9 行；每行 `field_003`–`field_011` 含 9 个单元格文本，部分以分号连接多个标识。
- 第 2 列的分组字段仍为 `unverified`。第 3–11 列已通过当前资源 reader 核对为每行九列定义 ID vector，语义名 `column_0_definition_ids_raw`–`column_8_definition_ids_raw`；保留原文、原序号与归档来源。

第 21 组中央单元格原文为 `52360;120700;62343`。规范技能资料中，52360 为 `主力武器．源核砲`、技能类型 1；62343 为类型 2 的关联技能。不能把单元格的所有标识都按普通技能注册处理，也不能以该样本 ID 增加成功特例。

## 初始定位：客户端调用链（后续确认见下节）

以下地址均为上述哈希的 VA，通过 13336 IDA MCP 取得：

| 地址 | 已确认行为 | 证据范围 |
| --- | --- | --- |
| `0x1401DB820` | 将字符串 `AdventureRoadWnd` 赋给全局 `0x141F4D4A0` | IDA 自动标签 `EquipmentWnd` 不代表真实窗口名 |
| `0x1406C1E70` | 角色窗口创建冒险之路子窗口，分配 `0x598` 字节，调用构造器 `0x140CA5FA0`，按窗口名称加载 layout | 子窗口位于父对象的第 39 个 QWORD 槽 |
| `0x140CA5FA0` | 构造该窗口，安装 vtable `0x14151D510`，初始化 9×9 个 QWORD 槽及多个容器 | 还未核对单元格内容、坐标方向和职业选择规则 |
| `0x140427DE0` | 清空当前 SelfData `+5568` 的 u32 vector，再从消息对象 `+40` 复制 vector；根据对象 `+32` 和长度选择窗口事件 | 消息对象布局已确认；线上的 RMI ID、数量前缀与整数语义待验证 |
| `0x14041DD80` | 将消息对象 `+32` / `+36` 两个 u32 传给冒险之路窗口事件 1073 | 不能在 UI 事件核对前命名为状态码、点数或节点 |
| `0x14041C550` | 安装桥接 vtable `0x1414C5CF0` | 状态消费者在 `+0x230`，事件消费者在 `+0x2A8` |
| `0x14040DC70` | 普通升级处理刷新冒险之路窗口 | 不能据此推导点数发放公式 |

窗口 vtable `0x14151D510` 的 `+0x10` 为 `0x140CA75A0`，`+0x20` 为 `0x140CAA120`。下一步需核对其初始化与事件处理，以及 outgoing 请求、原生 reader、注册 ID 和剩余点数计算。

原始 MCP 作业和结果保存在
`work/exports/18.0.1.58_21b311448cd9/adventure-road-20261011/`，检查与读取日志在
`work/logs/20261011/adventure-road-ida-*.log`。本轮起始 `ida:check` 成功并核对模块身份；作业 01–09 已取得证据。

## 恢复过程中的核对记录（历史阶段）

用户两次确认端点恢复，均重新执行 `ida:check` 后继续 MCP 分析。作业 10–22 的有效结果也保存在同一工作目录；作业 23 在初始化握手阶段再次超时，尚未执行该作业的反编译请求。

- `0x140CAB300` 的剩余点数计算为 `floor(min(level, Parameter337)/3) + 1 - selectedCount`，但 `selectedCount == 0` 时强制显示 0。规范库 `C_Parameter.ini` 原始 client_id 337 的值为 75。4 级角色仅登记中央节点时，客户端将显示 1 个剩余点数。中央 `3` 图形在 `0x140CA7F60` 被明确作为中央格的装饰创建，不能单独当作服务端开启等级的证据。
- `0x140CA9990` 按当前主武器掩码在 `0x141732C40` 的 21 项序列中查找职业位置；序列为 `1 << bit`（bit 0–20），起始资源键为 `bit*9+1`，随后连续读取 9 行。节点状态以 `row*9+column` 编号（0–80），中央为 40；仅上下左右相邻，未连接对角节点。
- `0x140CA90C0` 把选中的新增节点加入待确认列表，扣本地预览点数。`0x140CA66E0` 确认后只发送本批新增节点，调用 `0x1403A13A0`；不能把该请求当作全量替换、允许客户端撤销既有节点。
- 学习请求的注册表身份为 Zone ordinal 207 / wire_id 56332 / factory `0x1410BF2D0` / id_global `0x14174C44C`。writer 在后续作业确认，详见下节。
- 重置请求由 `0x140CA6920` 调用 `0x1403AA8A0`，注册表身份为 Zone ordinal 214 / wire_id 5233 / factory `0x1410B5100` / id_global `0x14174C47C`。确认对话框从当前等级资源读取重置费用，不得实现为未经核对的免费重置。
- 完整状态消息为 Zone ordinal 731 / wire_id 52112 / factory `0x1410F1FE0` / id_global `0x141F5EE7C`。原生 reader thunk `0x14112C064` → `0x14112C070`，先读 u32 未知 Field32，再由 `0x140492B50` 读 u16 数量和逐项 u32 节点编号，最后消费 `0x140427DE0` 的完整选择替换。
- Zone ordinal 772 / wire_id 3893 / factory `0x1410D1DC0` / id_global `0x141F5EF14`，reader `0x141129844` → `0x141129850` 读两个 u32。事件 1073 经 `0x140CA6930` 查找旧技能标识，并用新技能标识调用 `0x140CAA580` 替换对应格。**这是节点技能替换通知，不能仅因紧邻学习功能就当作通用学习 ACK。**
- 注册 ID 依据当前样本冻结注册表 `rmi-function-map.json` 和上述 MCP getter/调用链交叉核对；真实客户端交互尚未验收。

源核炮中央定义及额外效果包含 2091、2033、2046、2180、2114、2210 等宏；邻接攻速节点含 2086。既有属性工厂未全面接通这些宏。必须同时核对中央被动效果的来源和消费者，不能仅发送中央节点图标状态就宣布其被动属性已经生效。

## 历史握手失败（已恢复）

作业 10、19、23 分别遇到 `http://127.0.0.1:13336/mcp` 初始化握手超时（端口能连接），失败后按 AGENTS.md 停止了依赖 IDA 的操作。用户重新加载 MCP 后，重新预检与模块身份检查通过，已完成后续作业 30–42。没有使用 UI、直接 IDB 或其他会话绕过。握手超时发生在反编译请求之前，不能据此归因为目标函数过大。

## 当前已确认：后续 MCP 与资料字段

作业 30–42 记录在上述 Impact 原始目录；作业 42 再次核对实际端点模块和输入哈希。普通循环采集的原始结果为准，早期 py_eval 中引用局部变量的 comprehension 输出不用于结论。

- 学习 writer `14038749C` → `1403874B0` 为 u16 数量加逐项 u32 编号；重置空 reader 为 `140321CBC`。
- GameData `1411D3A80/1411AA380` 的级别、路线 query 分别位于对象 +80、+376；真实路线 vtable `1415924C8`。
- 当前路线 reader `141237870`：u32 原始键，ushort 第 2 列未知值，record+8 的九个 vector；逐列分号（59）分割成 u32 定义 ID。
- 当前等级 reader `1412356D0`：第 35 列进入 LevelRecord+208；重置 UI `140CAA950` 从当前等级的这一字段读取费用。`C_Level.ini` SHA-256 为 `ff8edeff82850b386908d8ae7736b855a2728522c449d3739e0db806aaf6f0a5`。
- 第 35 列语义名为 `adventure_road_reset_gold_raw`；按原始金币单位与公共账本 key1 扣款。4 级费用 1，不能追加未经核对的倍率。

## V15 候选流程（不证明当前协议）

13338 实际模块为 ZoneServer，SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`；下载样本 SHA-256 `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
原始作业在 `work/exports/v15-server_ff7e039fe330/adventure-road-20261011/`；预检按 13338 单独执行。

| V15 地址 | 可复用的候选算法 |
| --- | --- |
| `9E2AD0` InitAdventureEnchants | 恢复保存节点；未选中央且等级 >2 时学习中央。当前暂采用 3 级开启，仍待实机验证 |
| `9E2560` LearnCenterAdventureEnchant | 中央位置 40；单元格所有分号定义均创建永久效果，不能都登记成普通技能 |
| `9E1E80` AdvEnchantsAvailable | 资料中存在、此前未学、上下左右连通；同批节点乱序可重排连接 |
| `9E9500` LearnAdventureEnchant | min(level,P337)/3+1 为总预算；持久化完整选择并通知 |
| `9E2990` ResetAdventureEnchants | 同一操作检查等级费用、扣款、撤销旧效果并恢复中央 |

大函数未整段输出；采用 MCP 内有界伪代码/反汇编片段，未改 IDA 数据库、自动分析或类型。

## 实现与边界

- `ClientAdventureRoadCatalog` 使用原始 client_id 读取 21 职业 ×9 行和九列 vector；P337 为资料入口，等级费用查询 C_Level。字段确认同步更新 importer、语义列迁移、字典证据与 Catalog。
- 选择存入现有 `CharacterInitialProfile.AdventureRoadNodes`；不另建 ID 白名单、CSV/JSON 静态副本或每项属性列。业务 schema 仍为 19。
- `CharacterAdventureRoadStore` 持有一个 SQLite 事务，复用公共货币扣款和装备/属性重建；场景预检在提交前完成。失败回滚节点、费用和派生属性；全批重复请求幂等。
- `CharacterExperienceStore` 在原有成长事务中开启中央并保存选择，不在提交后另外开连接补开启。GM 降级至开启等级以下会清空选择；新预算不足时重置为中央，属于行政操作，不额外扣玩法重置费。正常升级保留选择。
- 学习/重置用公共场景属性提交，随后一次批量替换自己的 Passive 来源，复用派生属性、金币、HP 和完整路线状态出口。HP 上限增加不治疗；重置夹紧当前 HP 后由公共场景 HP 出口同步。
- 已具备六轴比例、限定 2043 暴伤/2091 命中消费者的手动节点可学习；移动、条件属性或任一未知宏使整个手动节点拒绝，返回包含 position/effect/slot/macro 的诊断，不扣点。不存在按单个节点放行。
- **中央属性后续接入**：源核炮的2033、2046、2180、2114、2210、2057已按宏族生成完整来源，条件面板和有效技能等级同步；[中央属性记录](adventure-road-central-attributes-20261011.md)区分已确认、候选及穿透／替换效果的剩余边界。其它未知宏仍阻止对应整组贡献，2086不能误当六轴速度值百分比。
- S3893仍仅codec；2210是技能组效果替换，不能用来替换冒险格位。技能基础等级按人物等级，附加等级从属性快照读取。

验证入口 `uv run --frozen task server:adventure-road:check` 只运行十组当前模块与直接受影响链路。涵盖 21 职业读取、协议宽度、点数、连通性、重复/越界、回滚、扣费、升级事务开启、六轴被动重建、加密 TCP 拒绝/学习/重置/重连和 HP 夹紧；任务与怪物经验奖励链路也已联测。真实客户端仍需重登查看及点击复测。

## 运行更新（2026-10-11 11:48）

十组定向全部通过，编译 0 警告/0 错误；19 个修改服务端文件 reuse 检查和迁移后字典检查通过，未运行全量检查。
验证日志 `work/logs/20261011/adventure-road-final-check.log`、`adventure-road-reward-integration.log`，迁移日志 `adventure-road-semantic-migration.log`。
真实规范库按 `C_AdventureRoad.ini,C_Level.ini` 范围完成十列物理重命名及字典证据更新；原始行/资料 ID/归档 BLOB 未变。
迁移前 SQLite 在线备份含 WAL 的业务库及静态库，位置 `work/runtime/sqlite/adventure-road-backup-20261011-114703/`。

停止前核对实际 PID/命令行/运行 DLL 哈希及 GM 创建时间，并等待进程退出。新本地服 PID37792，运行目录
`work/runtime/server/678dd23e530845db92a18fbd87a3c8e8/`，公共/运行 DLL SHA-256 均为
`45CAE1CBF46DCA69EAEABC056722FECFFA732ACBF6614505DBA29D9FCDCDE5BA`。
GM PID29064，运行目录 `work/runtime/gm/bc7f3042a3a84e60aaefd79c91b39c38/`。
6545–6548 均由新本地服监听，6580 由新 GM 监听；6545/health=ready，GM status connected=true，表现资源查询返回4715条总量。
未预先修改玩家选择；已有4级角色重新登录时由 Reconcile 初始化中央并同步1个可用点。
