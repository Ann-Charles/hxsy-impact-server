# README 阶段与部署记录（截至2026-10-14整理前）

> 历史快照：保留整理前的功能交付、统计、部署身份与当时判断。正文中的“当前”“最新”“未部署”、PID与检查结论均限于原时点，不作为现行约定或运行查询结果。现行架构以[五服务方案](../snapshots/20261016/project/multi-service-deployment-plan-20261014.md)为准，最新支持边界见[模块状态](../snapshots/20261016/project/status.md)，本快照不继续追加新进展。

来源：[根README](../snapshots/20261016/workspace-README.md)，2026-10-14三层整理前全文；仅调整相对链接。

---

# 幻想神域：源神启动工作区

当前架构与部署统一以 [Gateway/Login/Game/Map/Archive 五服务方案](../snapshots/20261016/project/multi-service-deployment-plan-20261014.md) 为准，架构参考对象为 [AzerothCore](../research/azerothcore/azerothcore-architecture-study-20261014.md)。方案、源码成果和运行验收分别记录；五服务迁移与部署另行安排。旧单进程、底层初稿、两宿主及已完成迁库计划见 [历史方案目录](../README.md)，不再作为实施入口。

2026-10-14 14:32：[MMO接线测试部署](../validation/mmo-pipeline-test-deployment-20261014.md)已更新Game，PID18796，端口/health正常；24组相关验证通过，10人协议短测通过，百人200次退出终态一致但同图短窗口隔离未确认、延迟待优化。以下“未部署/待测”描述保留对应模块首次交付边界，不代表该模块实机验收；Archive业务尚未切换。

御神鞭：[技能公共链接入](../implementation/combat/whip-skill-integration-20261014.md)补1813命中追击/5秒保持、增强回血的同图最大HP、1999追加攻击及领域爆发传递；豪饮事件沿用已有工厂。生产编译通过，待集中测试与实机，未部署；快鞭血能生产及部分文字/参数差异保留缺口。

底层实施记录（历史批次）：[角色入口/场景提交/连接流水](../implementation/services/mmo-entry-scene-connection-20261014.md) 与 [首批公共基础](../implementation/services/mmo-foundation-first-batch-20261014.md) 保留对应代码及当时验证范围；后续 [Archive PG执行](../implementation/services/archive-pg-execution-20261014.md)、[角色存储边界](../implementation/services/archive-character-storage-boundary-20261014.md) 和 [IPC接入](../implementation/services/mmo-archive-ipc-client-20261014.md) 已有源码记录。历史“仅握手/PG未接入”不代表当前源码，也不能从源码存在推定运行已切换或五服务验收。

技能字段：[10月14日剩余27列续查](../implementation/combat/skill-fields-remaining27-20261014.md)新增原54文本宏12、原69扩大为客户端依赖ID并迁移旧名，最新60确认/1技能ID/26待确认；范围补模型impact阶段10/12契约、76追到实际Tooltip入参。此前超时定位为TCP3秒探测，现独立默认10秒并补分阶段耗时日志；本批MCP读取正常，未部署、待集中测试。

2026-10-13 23:00：[任务卡接取窗口修复](../validation/quest-card-native-close-regression-20261013.md)已更新PID38600：活动任务窗口不再被尾随NPC关闭回包重置，原资格／防重及无窗口NPC复位保留；开发PG内存入口单项最小复现／编译／检查通过，四端口及health正常，实际接取待重连核对。

星天球：[17种宏与职业公共链](../implementation/combat/starball-public-chain-20261013.md)、[2121/范围队友续补](../implementation/combat/starball-2121-party-followup-20261013.md)已接源码；固定仇恨候选、当前20/25队友范围与恢复复用Runtime和内存HP。生产编译与13文件检查通过，测试待集中，本次未部署；免控生产、原生组队/PVP及部分参数仍有缺口。

2026-10-13 21:16：[怪物Debuff客户端缓存修复](../implementation/combat/debuff-native-cache-refresh-20261013.md)已更新PID24028：同来源刷新及多来源存活索引按先删除再添加，防止换角色复现旧缓存；最小缓存模型/编译/检查通过，四端口及health正常。旧客户端需完全退出重开，实机画面待核对。

2026-10-13 19:33：[进场卡住与离场Debuff修复已更新重启](../deployments/inventory-entry-fix-deployment-20261013.md)，PID35452；完整构建及依赖一致，6545–6548与health正常。本次未追加测试，真实客户端需重连核对。

2026-10-13 19:09：[换装、强化和任务内存入口已升级运行](../deployments/ordinary-module-memory-deployment-20261013.md)，PID24228；资产outbox身份及九表归属/版本保护已提交，完整构建和依赖已部署，运行哈希、6545–6548及health正常。本次未跑测试，玩法与多人压力仍待集中验证。

2026-10-13 14:00：[圣剑/影舞施放资格修复](../implementation/combat/holy-equipment-refusal-20261013.md)更新PID2676；装备事件3002固定恢复/伤害接入公共HP周期链，真实两角色装备资格与圣剑回血最小复现通过，端口/health正常，未跑全量回归，施放和地面画面待重连实机。

翔天术／急降：[通用效果层接入](../implementation/combat/player-glide-dive-effects-20261013.md)，主动飞行与被击浮空分离，复用冲刺、速度、疲惫及急降清理；任务授予与按键入口待接，未部署、待集中测试。

奖励提示：[分类频道与物品获得 UI 补接](../implementation/quests/reward-channel-pickup-ui-20261013.md)：公共入包统一发送物品文字/S31688，修正任务只读展示提前推进库存基线导致的漏通知；当前 Impact MCP 复核、生产编译和5文件检查通过，未部署、待集中测试与实机。

战斗计算：[重点漏算修复](../implementation/combat/combat-priority-fixes-20261013.md)已接普攻目标快照、技能额外闪躲/物理承伤、怪物Buff与健康效果、Fury和数值边界，直接物理技能复用有序执行；增量编译和18文件检查通过，未部署、待集中测试。[21职业技能审查](../validation/combat-calculation-skill-coverage-review-20261013.md)中的未映射宏、字段与副武器仍有缺口。

武器专精：[资料、协议及业务接线](../implementation/combat/weapon-expert-integration-20261013.md)由技能负责人维护；选择、加点、收费重置、PG/资产、普通击杀经验、属性快照、面板及重登恢复已接入公共链。支持通用技能授予/替换/命中增强；特殊宏仍有明确拒绝缺口，未部署，待集中测试。

2026-10-13 08:37圣剑[圣焰地面表现修正](../implementation/combat/holy-ground-field-presentation-20261012.md)更新PID8624：此前S18972/Z=0候选实机失败，现改为当前S35255原生领域贴地及资料寿命。编译、4文件reuse、单项故障复现和四端口／health通过，未跑全量回归，画面待实机；晚连接与提前取消仍有协议缺口。

21:04圣剑[V15流程适配](../implementation/combat/holy-v15-flow-adaptation-20261012.md)已更新PID24308：圣雷接力范围按V15流程／Impact参数布局改读原47=20，纠正误用原41=2，普通3／爆发6上限不变；圣裁动作及霜冰伤害／怪物特效已有用户确认。增量编译、限定文件reuse及四端口／health正常，未跑回归，接力待实机复测。

太刀/普攻：[我流循环与收尾复核](../implementation/combat/tachi-keeping-loop-evidence-20261013.md)：21:47免命中顿帧版本实机仍停顿；V15只续排命中，当前候选仍逐轮起手。保持动作44/45为空，动作KF默认CLAMP，运行时循环入口和bit40尚未闭合；本轮只读研究，无新部署，我流未修好。[暗牙突并行动作](../implementation/combat/tachi-dash-concurrent-action-20261013.md)获用户动作反馈正确，保留。

19:31圣剑[爆发动作、领域及接力续查](../implementation/combat/holy-presentation-followup-20261012.md)已更新PID40528；圣裁普通态保持原处理，爆发位移动作、范围怪物类别及接力独立出招已接入。增量编译及四端口／health正常，本次未跑回归，三个技能画面待实机。

19:13已[完整编译并部署当前服务端](../deployments/full-server-deployment-20261012-1913.md)，PID40584；0警告/0错误，6545–6548与health正常，本次未执行任何测试。

19:10周期Buff[显示刷新修复](../implementation/combat/periodic-buff-display-20261012.md)已更新PID38640：圣念激发两个效果不再因周期排期偏移每秒重发新增包，回血／真实续期／叠层／到期保留；2组定向及2文件reuse通过，端口和health正常。

商城限购：[账号永久/每周/每月额度](../implementation/items/item-mall-purchase-limits-20261012.md)、[非S1采集条目交易配置](../implementation/items/item-mall-display-only-limits-20261013.md)及[限购标记](../implementation/items/item-mall-limit-display-20261013.md)已补。新增[账号已购数刷新/达到上限停用购买](../implementation/items/item-mall-quota-refresh-20261013.md)源码，Impact S19611链已核对，生产编译与6文件检查通过；遵守此前不重启要求，未部署，待实机/集中测试。等待弹窗/客户端操作锁尚未接入。

18:45圣剑[自身施法与弹跳目标链](../implementation/combat/holy-centered-chain-20261012.md)已更新PID35916：更正真实C41097入口，补S42606接力目标，4组功能定向及RMI注解验证通过；四端口与health正常，接力画面待实机核对。

角色位置：[仅在下线或断连后保存](../implementation/character/character-location-exit-only-20261012.md)，移除移动时5秒写库；多人视角继续使用共享场景内存，待集中测试、未部署。

死亡奖励：[内存接纳与后台保存](../implementation/quests/death-reward-memory-admission-20261012.md)，新死亡不写意图日志、不等待刷盘，保留公共资产顺序及防重；新增场景待集中测试，未部署。

数据库备注：[当前共用PG业务与商城库的中文表/字段说明](../implementation/tools/postgres-schema-comments-20261012.md)已直接补充：52表、2视图、334字段，备注缺失为0；建库与升级入口同步维护。

15:28圣剑[短按／松开与成功出招修复](../implementation/combat/holy-sword-held-release-20261012.md)已更新PID34524；短按保留圣能走普通，成功爆发不再误发中断，四组定向验证通过，剑击画面待实机核验。

15:13角色核心存储：[成长、生命、点数及集合关系化与旧数据迁移](../implementation/character/character-core-relational-storage-20261012.md)已升级当前共享PG业务schema23并迁移4角色，运行服PID33776，四端口及health正常。

开发角色准备：[21职业85级角色、三账号栏位分配与高等级装备公共计算](../implementation/character/development-profession-roster-20261012.md)。

14:21圣剑跃击已[接入玩家通用施法位移](../implementation/combat/player-skill-cast-movement-20261012.md)并更新运行副本PID31252；复用完整构建，四端口及health正常，4组定向验证通过。

14:37已[部署药剂内存恢复与战斗输入修复](../implementation/combat/combat-recovery-memory-20261012.md)：药剂/冷却/计划统一资产保存，未知消息绕过资产屏障，奖励快照门外重载，纯回血Buff不阻塞技能。七组定向与12文件reuse通过；服务端PID33540，四端口及health正常。

普通战斗资产：[技能耗材、耐久、经验、落地与拾取的有序内存处理及异步保存](../implementation/combat/combat-memory-assets-20261012.md)；13组定向验证和20生产文件reuse通过，PG WAL与应用恢复日志边界分别记录；运行更新见上。

圣剑蓄力：[动作、专用进度条与统一取消](../implementation/combat/holy-sword-preparation-20261012.md)，8组定向验证通过；10月12日01:17已更新本地运行副本，画面待重连核对。

死亡奖励：[异步资产交叉核对与修复](../implementation/quests/death-reward-async-overlap-20261012.md)；后台结算、固定掉落与防重接入同一资产入口，修复负责人更换重试及任务自动刷新持门等待，19组定向验证通过，未部署。前批[PG往返收敛](../implementation/quests/death-reward-pg-roundtrips-20261012.md)保留为实施记录。

数据库历史首批：[角色资产入口、分片、版本与普通购买异步保存](../implementation/services/character-assets-memory-shop-20261012.md)（仅对应批次验证与部署边界） · [历史设计](../architecture/single-server-memory-assets-plan-20261012.md) · [现行持久化分级](../snapshots/20261016/project/high-value-event-persistence-contract.md)。

PG登录与移动延迟：[合并初始化及场景掉落投影](../implementation/tools/postgres-login-ground-optimization-20261011.md)已完成源码及9组定向验证；后续运行更新包含该批改动，见[10月12日部署记录](../implementation/combat/combat-equipment-snapshot-20261012.md)，完整入城实机收益待测。

业务高频写入优化：[临时属性、死亡批次与掉落维护](../implementation/services/business-high-frequency-write-optimization-20261011.md)；该批交付时未更新运行副本。2026-10-12战斗装备缓存及当前工作区的运行更新见[装备内存快照](../implementation/combat/combat-equipment-snapshot-20261012.md)，本次仅验收对应战斗链。

业务持久化已切换PG：[迁移、定向验证和运行记录](../deployments/postgres-runtime-cutover-20261011.md)。

任务传送续批：[公共传送、源神阶段和体型事件](../implementation/quests/quest-transfer-eidolon-gender-20261011.md)已接线；3243实际场景仍有生成器事件缺口，能力验证与完整任务可玩分开登记。


本项目研究 **Aura Kingdom Impact / 源神启动**，维护当前客户端资料库及本地兼容服务端原型。
服务端使用 C# / .NET 8、Npgsql / PostgreSQL 保存业务和商城状态；静态资料及兼容夹具保留只读 Catalog / SQLite。本地登录器使用 WinForms，
SDK 回调桥接使用 Windows x64 C DLL，Python 只用于辅助工具。

## 阅读入口

任务最新接线：[采集、任务掉落自动入包与数量同步](../implementation/quests/quest-gather-inventory-progress-20261011.md)；内置交互、入包/满包落地和物品PMS公共链路已补，同类生命周期/TCP与实机边界分别记录。前批见[捕鸟模式2与1070特殊呈现](../implementation/quests/quest-patrol-summon-presentation-20261011.md)。

| 需要了解的内容 | 入口 |
| --- | --- |
| 文档按模块怎么查 | [文档导航](../snapshots/20261016/docs-README.md) · [完整目录](../snapshots/20261016/catalog.md) · [最新文档整理](project/documentation-review-20261012.md) |
| 当前支持范围、运行更新与实机缺口 | [当前状态](../snapshots/20261016/project/status.md) |
| 文件存放与记录规则 | [目录规划](../snapshots/20261016/project/layout.md) · [工作区约定](../snapshots/20261016/workspace-instructions.md) |
| V15 参考、Impact 适配及负责人协作 | [服务端参考与适配约定](../snapshots/20261016/project/server-reference-policy.md) |
| 模块边界与自主协作 | [模块分工与协作策略](../snapshots/20261016/project/module-ownership.md) |
| 数据驱动算法与公共出入口约束 | [服务端复用契约](../snapshots/20261016/project/server-reuse-contract.md) · [本轮整合](../implementation/tools/server-reuse-integration-20261010.md) |
| 运营参数与经验倍率怎么热调整 | [业务库统一配置与GM入口](../implementation/tools/server-runtime-configuration-20261011.md)；`server:runtime-config:check`只做对应定向验证 |
| GM怎样编译、部署、重启服务端 | [服务端管理界面](../implementation/tools/gm-server-management-20261012.md)；源码已补，功能待集中测试与GM运行更新 |
| Buff 生命周期公共出口 | [来源、刷新、到期、重入与清理整合](../implementation/combat/buff-lifecycle-integration-20261010.md) |
| 统一属性生产与快照出口 | [装备、等级、加点、Buff 与被动来源](../implementation/combat/unified-attribute-producers-20261011.md) |
| 属性家族计算规则 | [固定六轴、类别和武器属性解析及快照消费](../implementation/combat/attribute-families-20261011.md) |
| 当前静态资料从哪里查询 | [客户端资料库](../snapshots/20261016/project/client-reference-database.md) · [字段查询](../snapshots/20261016/project/client-data-query-schema.md) |
| 各批研究和验证的历史记录 | [分批还原进度](project/server-reconstruction-progress.md) · [入口历史归档](project/readme-history-20261009.md) |

当前研究版本为 `18.0.1.58`。静态资料优先读取
`work/runtime/sqlite/impact_client_18_0_1_58.db`，使用现有只读 Catalog，按原始
`client_id` / `client_key` 查询。字段字典与来源不足时再核对同版本资源或 IDA MCP。
V15 已读清的逻辑可作为 C# 候选实现参考；当前协议、字段布局和 ID 仍须依据 Impact 证据。

## 常用操作

前置工具：Git、uv、Python 3.12 或更高版本、.NET SDK 8.0.405；
本地桥接库使用 x64 MinGW GCC。Task、pre-commit、Ruff 由 `uv.lock` 固定。
在工作区 PowerShell 中运行：

```powershell
uv run --frozen task setup          # 恢复环境、创建本地目录、安装提交钩子
uv run --frozen task doctor         # 检查环境；包含默认 IDA MCP 连接检查
uv run --frozen task --list         # 查看 Taskfile.yml 中的任务
uv run --frozen task launcher:run   # 打开本地登录器
uv run --frozen task server:start   # 后台启动本地服务端
uv run --frozen task server:status
uv run --frozen task server:stop
uv run --frozen task gm:start       # 启动浏览器 GM 工作台
uv run --frozen task gm -- help     # 本地GM：生命、经验、等级、召唤、目标击杀
uv run --frozen task server:stat-points:check # 属性点及直接受影响链路定向验证
uv run --frozen task server:attribute-sources:check # 统一属性来源与战斗/面板定向验证
```

也可使用 `.\task.ps1 <任务名>`。本地服务端端口：账号 6545、游戏登录 6546、
角色 / World 6547、Zone 6548。GM 位于 [127.0.0.1:6580](http://127.0.0.1:6580)，
RMI 查看页位于 [rmi.html](http://127.0.0.1:6580/rmi.html)。
GM[商城管理](http://127.0.0.1:6580/#mall)已支持独立商品、目录树和炼金/许愿池/英雄远征页签；
官服5835条商品及84/5/6活动奖励的初始采集记录见配置报告；目录后续已迁至PG商城schema，当前数据库边界见[切换记录](../deployments/postgres-runtime-cutover-20261011.md)，活动事务边界见[配置说明](../implementation/items/item-mall-configuration-20261011.md)。
光效、声音引用与人物动作目录位于[资源与动作](http://127.0.0.1:6580/#resources)，支持KF/原始ID检索、来源查看和在线客户端测试；声音包目录尚未全覆盖。
游戏聊天框输入 `/gm help` 查看测试命令；例如 `/gm hp 100` 设置当前生命值，`/gm heal` 满血。
`/gm god on` 开启无敌，`/gm god off` 关闭，`/gm god` 切换；重登后默认关闭，见[GM无敌模式](../implementation/tools/gm-god-mode-20261011.md)。
新增 `/gm exp 数量`、`/gm level 等级`、`/gm spawn 怪物ID [数量]`、`/gm killtarget [场景目标ID]`，
用法和定向验证见[GM成长与怪物命令](../implementation/tools/gm-gameplay-commands-20261011.md)；此批源码未更新运行服。
其他地图可用 `/gm map 3`（原始地图 ID）准备切换，返回选人后重新进入同一角色；
重登恢复保存的地图。接入范围与入口候选策略见[通用地图接入](../implementation/scene/scene-multi-map-admission-20261010.md)。
怪物技能AI按怪物自身资料接入，跨地图临时召唤也复用；通用跃击/击退碰撞见[地图截停](../implementation/scene/scene-collision-adaptation-20261011.md)；模型入库、定向验证和剩余效果缺口见[怪物技能AI](../implementation/scene/monster-skill-ai-adaptation-20261011.md)。
账号、运行副本与工作台分别见[本地账号](../snapshots/20261016/project/local-accounts.md)、
[本地登录器](../snapshots/20261016/project/local-launcher.md)和[GM 工作台](../snapshots/20261016/project/gm-console.md)。

功能交付后只做必要编译、对应模块定向验证及直接受影响模块的联测，总负责人同样遵守。
全量 `uv run --frozen task check`、全量服务端测试及全量格式检查仅在用户明确要求时运行；
阶段收口、集成、运行更新和提交不自动触发全量检查。
自动验证、运行副本更新与实机验收分别记录，具体协作方式见[执行约定](../snapshots/20261016/project/server-reference-policy.md)。

## IDA 与本地产物

2026-10-13用户指定IDA主机改为局域网 `192.168.1.9`。每次开始分析前，检查实际MCP端点并核对模块、输入完整SHA-256，详见[当前连接地址及脚本状态](../snapshots/20261016/project/ida-mcp-endpoints.md)。

| 样本 | 当前端点 | 端口选择 |
| --- | --- | --- |
| Impact 客户端 | `http://192.168.1.9:13336/mcp` | 默认13336 |
| V15 ZoneServer | `http://192.168.1.9:13338/mcp` | 显式13338 |
| V15 MissionServer | `http://192.168.1.9:13339/mcp` | 显式13339 |

`ida:check` / `ida:read` 和单次查询已适配：默认主机 `192.168.1.9`，支持 `--host` / `--port`，预检与实际读取使用同一端点；`doctor` 也继承此默认主机。

```powershell
uv run --frozen task ida:check
uv run --frozen task ida:check -- --port 13338
uv run --frozen task ida:read -- work/exports/<样本>/<批次>/job.json --port 13338
# 临时指定其他主机时，检查和读取都使用相同的 --host / --port
uv run --frozen task ida:check -- --host 192.168.1.9 --port 13339
```

当前连接验证结果及待集中测试点见[连接记录](../snapshots/20261016/project/ida-mcp-endpoints.md)。

端口或握手失败时通知用户并停止依赖 IDA 的操作；不绕过 MCP，不移动、覆盖或关闭正在打开的数据库。
二进制、IDA 数据库、抓包、原始导出、运行数据库、日志、凭据及本机配置只放忽略的 `work/` 对应子目录。
可提交路径、快照命名与现有数据库保护规则见[目录规划](../snapshots/20261016/project/layout.md)。
