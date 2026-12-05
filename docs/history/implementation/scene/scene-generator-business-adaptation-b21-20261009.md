# 共享生成器数量、源槽与死亡补刷接入（B21）

日期：2026-10-09。V15已读清业务作为候选；资料和对外消息使用当前Impact18.0.1.58。
本批接入mode3固定生成点的共享数量和死亡补刷，没有复制旧端协议编号或内存结构。
用户随后将持续目标扩大为全量RMI分类、比对百分比和业务适配，本批生成器属于该目标的一部分。

## 证据与资格

当前game.bin完整SHA-256为`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，
base`0x140000000`；资源索引SHA为`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
唯一规范库`work/runtime/sqlite/impact_client_18_0_1_58.db`保持
`41ba1538a37999c8bde9571279b287083c1de7e41d459f8380a41eb80e73c0e6`。
当前场景／巡逻的原键、完整原字段及字典均来自现有只读Catalog，没有增加运行JSON资料源。

用户提供的独立13339 MCP已核为MissionServer，base`0x400000`、完整输入SHA
`b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b`，
与已登记V15参考包中的二进制一致。旧ZoneServer仍为13338、SHA
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
模块、VA/RVA、完整反编译／汇编覆盖和MCP原件分别见
[Mission生成器](../../research/v15/v15-mission-spawn-population-b21-20261009.md)、
[当前生成点适配](../../research/impact/impact-generator-adaptation-b21-20261009.md)和
[Mission场景事件](../../research/v15/v15-mission-scene-events-b21-20261009.md)。

Mission链为InitReborn→CRebornMonster.InitState`0x68FE10`→Event.Execute`0x69D800`
→Born`0x68F610`→Zone出生请求；死亡／失败报告→OneDie`0x68FB10`。
CurrentAmount包括已预约但尚未完成出生的数量。初始化bulk位允许mode3首次填到Max，
一槽同时一份预约；选择压缩槽从cursor+1开始、末尾后回0，原SourceSlot与压缩index分别保留。
重复XY不合并。满量或无空槽时取消事件；普通后续每次补一份，不追赶历史deadline。
零秒首次arm可立即执行，未取消的repeat事件采用至少1秒间隔；已有计时不被另一份死亡重置。

当前原场景列4/5/14提供数量／秒候选／初始许可；巡逻逐槽原列2/3/5是当前float32 XY／范围。
旧Mission的signed16范围转换不套到当前float字段，也不把原列7的event候选当范围。
首批工厂要求basic type5、mode3、Max不超过有效槽数、所有范围精确0、坐标合法，
且未支持的日历／条件／生死和其他事件副作用整体为空或0。
原23/24非零等未知副作用会拒绝整个生成器，不能省略后继续补刷。

S002共53处type5布置：42处mode3，仅201和436为全零范围。
201带原23/24列表副作用而暂缓；本批通用工厂实际只放行436，Max3/Reborn3/6槽。
该资格来自原字段，不是硬编码placement436。非零散点、地形高度、FakeBlock及碰撞仍未适配；
零范围在旧Zone也做地形检查。本批明确采用本地固定中心候选，不能称官服出生位置已恢复。

## 本地行为

`CandidateSceneGenerator`独立持有实例GUID、计数、源槽占用、cursor、bulk和deadline。
出生回调前预约数量；成功建立的共享实体持有单次ticket。
同步回调失败释放预约；回调须原子创建，不能创建实体后再抛异常。
跨生成器、篡改或重复ticket拒绝，避免网络式重复死亡计数。
Suspend取消计时并保留现有实体；Resume只在未满量时启用，满量暂停后调用Resume不会强行开启。
这些控制目前只有服务端业务入口，尚未绑定当前场景事件执行器或客户端请求。

`SharedSceneGenerators`在同一scene gate中生成新ID和新Entry，每份有独立HP、AI、威胁与incarnation。
出生点采用选定源槽；AI／巡逻使用`elapsed−BornAt`，新生不会补跑整个地图已经经过的时间。
巡逻cursor保留既有本地初始化0，没有拿生成点index替代当前AI字段。
表现定义仍按placement查，连接视野与已发状态按actorId查；同布置多个演员不会合并。

死亡HP0后仍占生成器数量；首次清理实际执行（候选500ms）才消费ticket。
这是旧Zone Eradicate→Mission OneDie报告时点，不是AOI退出或Boss尸体最终注销。
Boss报告后保留30秒尸体，槽位已可产生不同ID的新演员；第二阶段不再次减少数量。
死亡通知读取、重登和视野重入都不重置生成器。

长运行终态journal只保留最近2048份已删除记录，pending／Boss保留期记录独立保留。
每个连接的fade延期表按到期清理，旧ID永不返回也不会永久积累。
如果观察者落后超过终态保留窗口，旧演员会收到Remove，但最终HP／Stop的完整终态可能已不可恢复；
本批TCP验证覆盖保留窗口内的延迟视图，不声称任意滞后都有完整三包。

## 验证与继续移植范围

首轮`uv run --frozen task server:test`退出0，79个注册组通过；
首轮统一check也退出0，包含新增多出生TCP、延迟视图HP→Stop→Remove及新ID出生。
独立审查随后发现并修正fade延期表泄漏；修正后的最终检查与运行事实以本批验证清单为准。
纯模块回归覆盖数量预约、实际deadline、零秒、bulk、满量暂停、失败、重复ticket和不同实例；
共享回归覆盖500ms交接、Boss并存、新生时钟、2050次补刷和2048终态上限。

五分钟全图审计`scene-audit-v1.json`退出0：459份可解析源布置→391份编译定义、68份暂缓，
实际393演员；物件38／NPC300都静态，53怪物定义产生55演员，42处AI／32处自动攻击候选保持。
只有436使用数量3生成器；初末PointCounts都是`[0,1,1,1,0,0]`，满量无timer。
574是源Max候选容量总和，不能称本批已生成574演员。
当前RMI comparison-v11及107项语义注解保持；本批没有因Mission旧ID增加Impact客户端消息。

ServerStart只登记场景脚本，不执行所有结果支；825不是已完成的启动任务。
出生事件885/895及Trigger秒排期、共享节点变量等已找到消费者，仍需当前事件适配和完整副作用执行。
任务／活动生成、散点碰撞、玩家原生攻击、复杂交互和全量RMI移植仍未完成。
该批收尾时用户曾要求暂停并梳理思路；后续已恢复移植，本句仅记录当时交接，不构成当前暂停要求。
新百分比按全量登记、业务对应、本地处理子集和实机证据分别统计，候选不算完成移植。

最终证据根目录为
`work/exports/18.0.1.58_21b311448cd9/scene-generator-adaptation-b21-20261009/`，
以`batch-final-validation.json`及独立复核receipt为准。源码部署与实机验收分别记录，检查通过不替代实机验收。

最终`uv run --frozen task check`退出0，79个注册组全部通过，canonical未SKIP，
包括fade延期到期清理和RMI迁移台账自检；日志为
`work/logs/20261009/scene-generator-b21-check-final.log`。
确认旧测试客户端已退出且服务连接为0后，按既有任务入口更新运行副本。
本批最终部署观察PID28944、6545–6548监听、stderr为空，启动为391定义／393演员／1生成器／68暂缓。
运行与最终构建DLL SHA-256均为
`b59de5179c34b9305675cd2dad9f947aced00f3f4fdc2e672ddad76c5d5d2daa`；
运行事实保存于本批`runtime-observation-final.json`。尚未将这次部署视为客户端画面验收。
