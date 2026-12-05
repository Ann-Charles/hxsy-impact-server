# 狂怒霸气与玩家面板属性同步排查

日期：2026-10-10。用户反馈“狂怒霸气”期间基础伤害和高级“主武器的伤害提高”均未变化。本批补齐基础六轴比例同步合同；高级伤害提高与基础攻击是不同属性，不能直接共用 buff 的攻击比例。消息证据见[当前玩家面板比例协议](../../snapshots/20261016/protocols/player-panel-attribute-rates.18.0.1.58.md)。

## 样本与分析过程

当前客户端 `game.bin`，image base `0x140000000`，完整 SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。资料从规范库 `work/runtime/sqlite/impact_client_18_0_1_58.db` 通过现有合格只读 Catalog 获取；IDA 仅使用 13336 MCP，每个查询断言样本身份。本批不使用 V15 证明当前协议。

原始输出统一在 `work/exports/impact58_21b311448cd9/buff-panel-20261010/`。查询 `job-rate-references.json` 时曾出现 MCP 握手超时，当时停止依赖 IDA 的操作并通知用户。用户回复恢复后重新 `ida:check` 通过，记录在 `work/logs/20261010/buff-panel-ida-check-resumed.log`，随后重试查询。本记录不能把该历史中断描述为仍被阻塞。

`real-bridge.json` 返回曾被工具截断，使用 MCP 返回的官方 output URL 下载完整输出，保存为 `real-bridge-mcp-output-complete.json`；仍按其中函数窗口的范围解读，未直接读 IDA 数据库。错误候选抽象虚表的无结果不作为实际 bridge 证据。

## 已确认：服务器已计算，缺少正常面板比例通道

狂怒资料 51241..51244 的攻击比例档位为 1/2/3/5%，来自已有 2085 消费；51245 为另一子效果，不把其视为主攻击档位。服务器的装备加活动效果重建已能提升最终攻击缓存，并通过 S8825 编码。

对当时运行副本的固定 DLL 作只读探针，class4 角色 1 主攻击基线355、副值190；四档得到359/192、362/194、366/196、373/199，S8825 主攻击值一致。读取到的保存攻击366与3%重建相符。该证据只证明固定 DLL 的计算/编码与保存快照，不证明实际会话发包或画面刷新。

探针固定 DLL：`work/runtime/server/3d7f7346eaf54566947d509fa3f8442f/Impact.Server.dll`，SHA-256 `1ec699e76b0593491779da73f2b03c684c785dffa091b33ccfecd0e0c2f683d5`。完整只读 Catalog 初始化、单事务查询与回滚位于 `work/tmp/buff-panel-readonly-20261010/`，通过日志 `work/logs/20261010/buff-panel-readonly-result-r2.log`。首次探针因手写预期哈希漏字符被身份检查拒绝；修正为完整64位哈希后通过，没有为绕过检查放宽身份校验。

当前客户端基础面板在正常模式使用 `PlayerData+1624..1644` 六轴比例。S8825 只更新最终缓存，现有发送没有补这六项比例。MCP 已闭合 S57191 key 1337..1342 到自身字段及 EquipmentWnd 刷新的当前链。因此本批增加完整比例快照及独立编码，原 S8825 保留。

## 源码合同与协作范围

- 成长模块：新增 Profile 的 nullable typed `DerivedAttributePercentages`，新增 `PlayerPanelAttributePackets` 及独立原生解码定向测试。
- 装备强化模块：用同一 combined 比例写入合格 Profile，保存与重建保持永久装备加当前活动效果；避免重复累加或结束时误清永久比例。
- 战斗模块：以已提交 Profile 发送最终缓存加六条绝对比例，负责狂怒替档/撤销、初始化/重连、升级和装备重建等发布路径，并将比例纳入持久化及前置快照比较。线上及实机状态须以其验证/集成记录增补。

null 表示旧档缺少合格生产者，不能凭空发零清理；重建后的六个显式零可清除旧活动效果。客户端接收的是完整当前比例，不是本次增量；永久装备与 buff 的叠加只发生在合格生产者里。

成长模块独立 build 0 warning / 0 error；`PlayerPanelAttributePacketTests` 通过，覆盖原生位宽、key 与自身偏移、无乘100缩放、显式零、JSON兼容与非法值。首次 `dotnet run -p:HxsyBuildRoot=...` 启动阶段仍寻找默认输出路径而失败；改为明确 build 与执行该输出 DLL 后通过。未运行全量检查，未修改公共测试入口，未直接更新业务库或重启运行服。

补充直接生产者到编码的只读验证：固定源码构建 DLL SHA-256 `1383fe59d68595bfe92841048fb96ac82d1bb79aec57924c2c58311fdfa1f3aa`，通过规范 Catalog 读取同一角色/装备，永久比例为0/3/0/2/0/0；狂怒四档完整比例分别为攻击1/2/3/5、其余永久比例保持，最终主攻击359/362/366/373。每份投影均解码出六条准确 actor/key/raw float，重复重建不累加，撤销恢复完整永久比例，HP保持；没有打开写连接或修改在线 Scene。源码探针 `work/tmp/player-panel-producer-probe-20261010/`，r2编译0 warning/error，结果 `work/logs/20261010/player-panel-producer-probe-result-r2.log`。初版辅助探针错误使用 record class 的 `.Value` 导致编译拒绝，修正后通过；该记录仍不等于线上发包或实机画面通过。

本模块对 Zone431 的单条注解及所引文件、六份正式MCP输出做定向JSON核查通过，清单 `work/exports/impact58_21b311448cd9/buff-panel-20261010/panel-rate-evidence-manifest.json` 保存输出大小/哈希、完整客户端身份与截断范围。没有运行全量RMI审计或改动注册身份统计。

## 高级面板与待验证

高级“主武器的伤害提高”读取 +512，基础攻击比例读取 +1624；不能因两项都未变化便把它们视为同一属性。MCP 汇编纠正了早期候选推断：参数1158是格式化另一参数，显示值仍是 +512。本批不向高级 key1072 写狂怒的2085攻击比例。

当前协议与基础六轴生产者已接入候选修复；全部高级行、通用技能效果宏的属性投影、每个 buff 的完整消费与实际画面仍未随此批完成。运行副本更新和用户重登/施放/撤销后的真实面板验证需单独记录，不以只读投影或 codec 测试宣布实机通过。

## 公共测试入口登记（2026-10-10）

总负责人直接在`tests/Impact.Server.Tests/Program.cs`的派生面板测试附近登记
`PlayerPanelAttributePacketTests.Run`，使用同步测试的Task包装；公共入口现为120个注册组。
通过公共runner按完整组名只执行
`Own-player basic attribute rate packets, native consumer offsets, zero clearing and profile compatibility`，
该一个注册组exit0；测试内PASS明细不另计组数。
独立构建目录为`work/build/player-panel-registration-20261010/`，编译0警告/0错误；
恢复、编译及定向日志在`work/logs/20261010/player-panel-registration/`。

此次只完成公共登记及该codec组验证，不运行全量、不重复其他模块验证、不更新运行副本。
已提交Profile的在线发布、狂怒档位替换/撤销、初始化/重连及装备/XP刷新仍须依据战斗模块实际结果记录；
不能用本次codec通过宣布发布闭环或客户端面板已修复。依照最新规则直接记录结果，不发送例行回执。

## 在线发布与运行更新（2026-10-10 13:15）

战斗模块已用 `PlayerDerivedStatsPublisher` 统一派生属性发送：先 S8825，再从同一完整已提交 Profile 编码的六条 S57191。初始化、装备/耐久、经验升级以及狂怒替档、死亡撤销、首次快照恢复和历史截断恢复均改用该入口；武器资源保存/回执资格比较包含新字段。协议及受影响复活路径的结果见[复活与派生发布记录](../../snapshots/20261016/protocols/player-revive.18.0.1.58.md)。

其 `ZoneFuryRuntimeTests` 已增加合格完整率 fixture，真实加密TCP验证永久2%加狂怒1%=3%、抢先复活恢复永久2%、六包紧随准确S8825、本人隔离、不重复发送；首次恢复、历史截断及旧耐久回执使用当前完整7%而非旧值。`work/tmp/player-revive-20261010/test-r10.log` 含该组与附近复活组PASS；`test-growth-publisher.log` 含经验/成长/活动属性/XP组PASS。独立codec先前按原生 reader/自身偏移的验证继续有效，这里验证的是实际发布组合与生命周期。

战斗模块已更新共享运行副本。本模块只读核对当时 PID52820、启动时间13:15:06、四端口6545..6548监听；运行 DLL `work/runtime/server/23473de3695c4a7b8d72ac10ac397173/Impact.Server.dll` SHA-256 `cb7cfe6cf1c91b1a0adb6cf170aed31115916c3bbc5d9c2bfef8d8f47cfb52a4`。反射元数据确认该实际 DLL 包含 Profile 比例属性、六轴编码和共用发布入口，记录 `work/exports/impact58_21b311448cd9/buff-panel-20261010/panel-rate-runtime-identity.json`。身份、监听与自动测试不等于真实客户端验收。

基础六轴比例修复已可重登复测；请在狂怒不同档位观察基础伤害，撤销后应恢复无狂怒值。高级主武器专项伤害提高仍按前述独立属性边界，不通过本批伪造数值；全部高级行与其它buff属性消费仍保留待验证。

## 2026-10-11：元素 Buff 面板接线与施法断线

用户先反馈Buff面板无变化，随后实机52334施法并普攻后断线。旧运行PID32472，
运行DLL `work/runtime/server/d592c960772942758a7931d125dd180a/Impact.Server.dll`，
SHA-256 `F29254CFD04C1D39BA28ED4DFD1DA1B587D783B39C745B2235B784DE017CDB24`。
13:02:58/13:04:21施法虽创建四段计划，但首段因
`combat-channel-formula-unavailable/combat.damage.physical.0/adventure-road/1048576/40:effect52360:slot2`
中止；其后31053普攻抛出`combat-branch-channel-unavailable`，异常越过请求边界导致连接结束。
不能把这次“无Buff面板”全归为发包遗漏：实际技能伤害和Buff提交也没有成功。
旧运行日志 `work/logs/20261011/local-server-125843-138.out.log`。

已确认源码另有独立面板接线缺口：元素运行账本已经经ApplyBatch进入属性快照，
但Buff元素定义没有NativeKey；ConditionalAttributes只在冒险之路同步调用，场景Buff变更没有调用；
原面板编码范围止于1243，遗漏承伤侧1262..1268。因此修复以下公共链：

- 已资格自身技能元素伤害绑定1101..1107，对目标元素伤害1094..1100，元素承伤1262..1268。
  元素暴击/暴伤暂无当前独立显示槽证据，保留无NativeKey，不向普通暴击行伪造值。
- PlayerPanelAttributePackets共用绝对值聚合入口，按已资格定义汇总相同NativeKey。
  场景刷新从同一权威快照发送本人变化值；首个视图发送活动非零值，删除、到期和死亡发送显式零，
  重连恢复当前活动值；同帧/同值不重复发，来源或定义消失仍清旧值。
- 不重新扫描Buff宏，也不将层数直接乘面板数值；读实际Start贡献账本。
  永久冒险之路来源与临时Buff共用出口，移除Buff不清掉永久贡献；不发到其他玩家的自身面板。
- 当前源码已经具备PhysicalDamageRate/SkillDamageRate被动通道的不同战斗消费；正式会话验证其
  与源核炮中央节点兼容后纳入新运行产物。新增统一普攻属性预检，在耐久/资源提交前拒绝无法消费的
  属性通道，并保留精确来源诊断，返回AttributeUnavailable，不让这类属性缺口异常直接断开连接。

当前协议证据沿用同样本S57191自身写入`PlayerData+4*key-3776`和UI一般/承伤数组。
13336 ida:check成功后MCP重新断言game.bin完整哈希及基址，补读
`0x140415A50`、`0x1406CB270`、`0x1406CD270`；原件在
`work/exports/impact58_21b311448cd9/buff-panel-sync-20261011/`。
当前中文标签与NativeKey对应沿用规范库生成的属性目录；不以V15证明当前UI布局。
没有确认新的资源原字段语义或修改规范库。此处“已确认”是源码、映射与定向验证，客户端显示仍待实机核对。

公共构建0警告/0错误，6个相关测试组分批通过：原生六轴编码、Buff来源生命周期、目标技能/面板TCP、
普攻预检、冒险之路正式会话及统一战斗入口。新增4级源核炮中央节点用例在同一连接先释放两招各四段，
再普攻并继续学习/重置操作；没有通过删除角色被动来源绕过问题。面板TCP覆盖永久来源、非线性初始叠层、
刷新到实际6、承伤/输出分离、新视图恢复、移除、到期及死亡清零。5文件reuse通过，未跑全量检查。
常用入口新增`server:buff-panel:check`；测试原件 `work/logs/20261011/buff-panel-sync-*.log`。
首次测试失败属于新增夹具的初始HP与Added转移元数据错误及旧Buff-only包数断言；修正后通过，未放宽生产验证。

范围边界：本轮修复已资格元素/承伤显示通道，以及实际施法断线链；未宣称全部高级属性或所有效果宏已经接入。
另核对到默认场景纯核心compiler尚未把普通2085/2043/2091临时来源重建成基础核心；
Fury已有自己的正式Profile重建。此独立基础属性来源缺口需保留，不能因本轮元素显示通过而宣布已完成。

### 本轮运行更新及实际产物验证

13:13:10按现有Task启动入口重新编译并更新独立运行副本，PID18360，
DLL `work/runtime/server/c7589a04c41f457aa2333e2c0147c50e/Impact.Server.dll`，
SHA-256 `7288D94EBCCC4B07ABC4A94EB878A3E78A78BE21DE9501175D7E4531C2BD8E40`。
实际进程命令行、状态记录、公共构建与独立副本哈希一致；6545..6548均归属该PID，场景ready，stderr为空。
启动日志 `work/logs/20261011/buff-panel-sync-start.log`。

另把该实际运行目录完整覆盖到隔离的测试运行目录，核对server DLL哈希后，
再次执行冒险之路正式会话、目标技能/面板TCP、普攻三个直接影响组，全部exit0。
含4级源核炮中央节点两招各四段再普攻、后续同连接学习/重置，以及叠层、恢复、到期和死亡清零。
记录 `work/logs/20261011/buff-panel-sync-exact-runtime.json`、
`work/logs/20261011/buff-panel-sync-exact-runtime.log`；隔离目录记录在JSON中。
本次没有跑全量检查、没有提交/推送；原客户端已断开，需重登验证画面和实机连续施放。

## 2026-10-11：普通基础 Buff 的核心、战斗与生命链

前节记录的2085/2043/2091基础核心缺口已接入现有`PlayerAttributeBuildPlan`。
等级、装备、加点、被动与临时Buff经同一工厂重建最终核心；战斗读取已编译主副手攻击、暴击、
速度、生命上限、防御、闪避、命中及暴伤，面板S8825与1337..1342读取同一帧。
添加、叠层、移除、到期、死亡及新lease恢复继续走已有完整来源替换、版本水位和孤儿对账入口。
缺少可编译的输入计划时拒绝基础效果，不能用固定缓存compiler假装成功。

实际当前兔子58018的2091减命中保留-30来源，最终命中在既有0..75范围内截断；
不会因减到负值拒绝整次效果。生物自身基本属性宏尚无同等编译资格，仍在事务预检拒绝，不能算作已接通。
2043非默认选择器、未知宏和超出既有六轴/暴伤资格的参数仍返回可定位诊断。

生命模块保留当前HP所有权，场景Actor最大HP同步编译核心；增加上限不自动回血，
撤销、到期、死亡和换装只按新上限截断当前HP，死亡保持0。
`PlayerRuntimeHealth`携带场景HP、最终上限和永久上限；GM、药水与怪物/玩家伤害按最终上限处理，
SQLite仍校验永久属性缓存并只保存实际HP，不把Buff防御或临时最大HP覆盖进永久缓存。
装备/技能/普攻耐久事务在提交前预览现有Buff与拟提交计划，避免重新计算时把合法超永久上限HP截掉。
纯HP回执不重发旧属性计划，登录按当前资料重建永久来源并按精确新lease恢复应恢复的Buff。

基础Buff第一次命中会修改攻击快照版本，已捕获的同一技能后续段及普攻在永久来源未变时继续执行，
永久装备资格、工厂代际、目标租约和伤害事务校验仍保留。技能源资格要求存在对应已编译Buff来源，
不把未消费宏作为空状态，也不重复叠加已汇总比例。

新增两组验证分别覆盖实际场景核心/面板/战斗生命周期，以及真实加密TCP技能、回血、耐久和重登。
当前规范库实际10002、10256、10184分别验证2085、2043、2091源资格；源核炮TCP用真实10002生命Buff，
填至临时生命上限后52333四段和普攻均可执行，耐久只扣一次，永久上限不变，重登不残留非持久Buff。
可控叠层测试使用明确标记的合成效果，不进入生产资料。时钟夹具的UTC与单调时钟同步推进，避免真实时间偶发到期。
入口`uv run --frozen task server:buff-core:check`仅选择16组直接影响验证；本轮未重新研究IDA、
确认新资料字段或修改规范库/schema，沿用前节Impact哈希和已登记V15候选取整参考。

### 本批最终验证与运行登记

16组定向全部通过，随后补强在线伤害的持久HP一致性拒绝校验，重新编译及3组健康/普攻/怪物技能验证通过。
最终编译0警告/0错误；18个修改服务端文件通过指定文件reuse，修改文件diff空白检查通过。
日志`work/logs/20261011/buff-basic-core-final2.log`、`buff-basic-core-health-final.log`、
`buff-basic-core-final-build.log`及`buff-basic-core-reuse.log`。未运行全量检查、未提交/推送。
必要跨模块修复包括健康持久化接口、在线耐久预览、角色包ushort上限编译常量；
测试将已经有2051消费者的强化档与仍未消费的高强化宏区分，保留失败整批不发布断言。

14:38按已有Task编译并更新独立运行副本；业务库在线备份并校验integrity为ok：
`work/runtime/sqlite/backups/impact-before-buff-basic-core-20261011-143821.db`。
运行PID13096，DLL`work/runtime/server/018c769f264642a4a8beba8314113456/Impact.Server.dll`，
SHA-256`834AB347297F8C996A1E9287D9499AA7CCB9A38F1E825D0B8E442EA07AE8A7B7`。
进程命令行及状态文件哈希一致，6545..6548归属该PID，health ready，stderr为空。
`work/logs/20261011/buff-basic-core-start.log`记录编译及启动。

实际运行目录的DLL和依赖覆盖到隔离测试目录后，核对同一SHA，五组再次全部exit0：
基础Buff核心/面板/战斗生命周期、真实Buff+源核炮技能/普攻/重登、药水/GM/伤害持久化、
怪物技能和负命中、Fury面板/死亡/复活。记录
`work/logs/20261011/buff-basic-core-exact-runtime.json`及`buff-basic-core-exact-runtime.log`。
自动验证与监听正常不能替代客户端画面验收；需重新登录后观察Buff属性变化及连续施放。
