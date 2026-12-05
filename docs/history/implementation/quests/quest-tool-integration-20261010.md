# 任务工具统一接入（2026-10-10）

## 结果与范围

已接入当前 C21783 的生物目标工具子集：完整检查6024/1076/1092效果、目标模板与距离，复用物品事务、冷却与任务计数，提交后移除目标并即时发送任务状态。没有单个物品、任务或怪物ID成功分支。

当前3235的TCP链通过：接取发30297 → 错目标/超距拒绝 → 使用进入Ready、数量1及完整日志 → NPC10213交付 → 经验302与奖励保存。任务物品stack1、durability0现在复用普通物品工厂，不再误当装备要求品质。3234交付后仍由原有衔接逻辑打开3235接取窗口，等待玩家确认。

覆盖统计区分如下：此前[只读调查](../../validation/quest-tool-family-audit-20261010.md)的94种是单效果、type57、正技能参数核心候选；本轮扩大到使用目录内所有包含6024、且宏只属于6024/1076/1092的记录，共155种。完整静态工具计划通过15种：30019、30070、30071、30084、30216、30247、30267、30272、30297、30546、30571、30840、32689、32692、34950。此清单是验证输出，不是运行白名单。

15种仅表示完整静态道具能力通过；每次使用仍要求目标当前场景的生成器、清理和关联事件全部合格。已跑通的完整任务实例是3235，不能把15种称为15条实机任务，也不能把272种接取关联工具称为本批全部支持。

## 当前证据与V15来源

Impact18.0.1.58，模块game.bin、base `0x140000000`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；packageindex
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
使用唯一规范库 `work/runtime/sqlite/impact_client_18_0_1_58.db` 的只读Catalog，按原始client_id/client_key。工具字段34..37/39及场景10/13的布局与业务候选解释分开，未把V15业务名称提升为当前已确认数据库语义。本轮没有静态库迁移、字段改名或并行运行JSON资料源。

工具/技能/效果/任务来源哈希沿用前述调查并核对当前样本；新增消费者所用来源payload重新计算SHA-256与source_tables匹配：

| 来源 | SHA-256 |
| --- | --- |
| S002.ini | `7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40` |
| C_Dialogue.ini | `48740cd2f7869deeab0c09c0b4f42615a37d4bceacaa200bdf71bc1b2c4485cb` |
| T_Dialogue_cn.ini | `180f500979c8a33775fa1b20497a167997207a99936687991b1786109eace4dc` |
| C_TextIndex.ini | `d360d973d9d1dd82512c0a2941a4ab2ac0ab56183faa7028d28f55cbfe3fa45b` |
| T_TextIndex_cn.ini | `7e41c82b67312bb3c1323c51c3745748c961cdba2f8f6d32ed43b514978dfef6` |

以下只作为V15算法/流程证据，不作为Impact协议、布局或ID证据。研究前检查13338/13339，通过MCP核对实际模块/输入哈希；当前13336也已检查并匹配上述game.bin。

| V15样本 | SHA-256 / base | 已读调用链 |
| --- | --- | --- |
| ZoneServer | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` / `0x400000` | 6024分派 `0x8B4AFA` → MonsterCheck Init `0xB19F70` / Can `0xB19E60`；1076 `0x8B5FC7` → Init `0xB13BA0` / Execute `0xB13CE0`；1092 `0x8C075F` → Init `0xB25810` / Can `0xB255C0` / Execute `0xB25640` → `0xB2575B`目标生命周期结束调用 |
| MissionServer | `b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b` / `0x400000` | MissionCheck `0x54DD90`，ScreenMessage `0x55CCB0`；MonsterAction `0x55FE00` → CNode.MonsterActionByHandle `0x68C550` |
| ZoneServer | 同上 | 分派 `0x60D5D0` → CAI.SetEventAction `0xA75770` → Stop、指定时间、动作通知、MonsterSay `0xA750F0`；Say构造 `0xA75236` type9 |

原始MCP输出保存在 `work/exports/18.0.1.58_21b311448cd9/quest-tool-implementation-20261010/`，包括不能反编译函数的完整分段反汇编。新通知的当前reader/handler地址与布局见[协议记录](../../snapshots/20261016/protocols/scene-script-notifications.18.0.1.58.md)。

## 统一执行和原子性

```text
ClientItemUseCatalog完整计划（来源、参数、全部效果/场景脚本）
→ SharedScene.TryCommitTargetTool（当前lease、incarnation、类型、模板、距离、场景、生命周期）
→ ItemUseStore：同一SQLite事务
  所有者/格位/实例/等级职业/CD → 场景事件条件 → 公共扣物
  → NativeQuestStore.RecordEvent(调用者连接/事务) → incarnation收据/目标/Ready → CD → 捕获快照 → commit
→ 场景目标HP结束，清奖励归属，标IsToolRemoval
→ 公共库存出口、S40994、S13039数量/状态、S18443、合格屏幕文字、场景刷新
```

数据库失败时场景不移除，扣物/目标/冷却整体回滚；场景gate锁住目标身份和位置，SQLite提交后才修改目标。不在gate内发送网络包；发送失败不会重做已提交事务。重复incarnation、失效lease、错格位/物品、错模板和超距均拒绝。工具目标不进入普通NPC攻击许可，不产生普通掉落，不由后续死亡journal再次增加任务目标。

6024支持正模板区间，零端点归一及交换端点；1092只支持两参数零及一次移除；1076只接受当前图中完整合格事件。事件条件支持self13的MissionCheck26/27/28、普通等级范围；条件不满足只跳过该事件，不阻止独立的目标移除。其他宏、副作用、条件或额外脚本完整拒绝，并定位item/source/row/effect/slot/scene/event。

当前S002/event18仍检查mission1010；资料并未改成3235。测试明确验证3235完成时此条件不满足、没有屏幕文字，禁止按旧版任务号映射或无条件补提示。

## 工人生成器前置

原先仅移除目标仍不足以闭合本任务。当前睡着工人的布置44等在死亡事件603等中，检查本生成器数量归零并恢复醒来工人的生成器54等。醒来布置54初始禁用、寿命5秒、死亡事件703暂停/清理自身；mode4巡逻27的首点触发event503，驱动动作828与dialogue4310。

按资源类别接入NPC/物件的合格生成器子集，预检死亡事件、寿命、初始启用、mode3固定点与mode4单体出生路线，并迭代检查所有关联生成器形成完整依赖闭包；不把含未知尾事件的目标降级为只有消失/计数。事件支持Event_If_Monster比较1..4、Event_RebornMonster模式5/6与clear7/8，以及完整固定时间MonsterAction分支。

生成器人口ticket、0.5秒清理、死亡事件、醒来NPC临时止动/无敌、后续路线、5秒寿命及睡着工人的5秒刷新共用场景单调时钟。临时止动复用已有运动冻结入口，不改其他Buff控制的所有权。动作/台词journal有独立每视图游标、incarnation和2048项上限，先注册AOI实体后发当前S25361/S41006。

mode4单体从布置XY出生、脚本固定时间、寿命按本地`>=`截止、直线路线无地形寻路均是明确Impact候选策略。动作编号来自当前场景脚本，固定时间不要求服务端先取得KFM时长；当前NPC KFM尚未入库，实际客户端动画播放仍待实机，不以缺失模型偷偷改动作ID或伪造时间。

## 验证及交付状态

`uv run --frozen task server:quest-tools:check`：编译0警告/0错误，8组任务工具、物品路由、任务奖励/原生链、固定点生成器、共享场景、死亡及刷新定向检查通过；日志 `work/logs/20261010/quest-tools/tool-final-directed.log`。覆盖收据回滚、消耗失败回滚、可重复使用、错误所有者/模板/距离、NPC普通攻击隔离、工具移除无掉落、立即Ready/数量、刷新新身份、醒来台词与寿命，以及当前3235 TCP动作/台词通知和交付。并保留3234交付自动打开3235窗口的联测。

25个修改服务端文件的 `server:reuse:check` 通过（`tool-reuse-check.log`）；新增三个RMI通知及链路登记通过版本绑定RMI检查（`tool-rmi-directed-02.log`）。本批没有宣布全库预检新分母，没有跑全量检查或服务端测试。

源码与自动验证已完成；本地运行更新单独登记如下，实机仍待复测。剩余其他效果宏、带Buff/随机台词/复杂资格的场景事件、不同目标类型和副本交互没有随本子集外推支持。

## 本地运行更新20:14

更新前状态文件指向PID29520，但进程已退出、四个业务端口均未监听；没有停止其他进程。按已授权范围把本次独立构建复制到新的work运行副本并启动，20:14:59确认PID29816真实命令行匹配该DLL且工作区根路径正确，6545/6546/6547/6548均由同一进程监听，stderr为空。

运行副本 `work/runtime/server/a118320ecee24ec48b3016c8f96e50f8/Impact.Server.dll`，SHA-256 `baf6343f1ffe80c636235cb2124863c6094058e8a4e4e6d611637e8f70586fb2`。收据 `work/logs/20261010/quest-tools/tool-runtime-ready.json`，stdout `work/logs/20261010/local-server-quest-tools-201429-576.out.log`。日志确认135项RMI注解加载、S002场景生成器40个、四个端口启动。构建包含工作区当时已有有效改动，不替其他模块宣布验收；本批没有新业务库迁移或修改玩家任务数据。游戏需要重新登录后选中睡着的工人使用锤子，再到交付NPC验证；运行更新不等于实机通过。


## 使用无效后的修复与事件通用化

用户20:21实际点击布置49收到生命周期资格拒绝。此前TCP只覆盖布置44，漏掉后继路线差异：mode4巡逻25原列5的非零值被误用于mode3出生范围门槛。已按消费者修复整类mode4单体资格，并将道具、死亡、巡逻三条链统一到SceneEventCompiler/SceneEventExecutor，支持完整多脚本事件、短路AND、动作顺序和场景/能力预检。等级条件修正为V15候选比较1..4，第三参数不作为最高等级；前文“等级范围/额外脚本拒绝”为旧批次范围。

全部8个当前工人布置及44/49 TCP、共用事件、物品路由和共享生成器通过；完整根因、样本哈希/地址、验证与运行更新见[共用事件执行器记录](../scene/scene-events-common-executor-20261010.md)。复杂变量、延时、Buff等未随本次泛化，当前动画/任务效果仍待实机复测。
