# LP券期限与神域晶石累计接入

2026-10-16。源码已接五服务公共资产流程；Game/Map/Archive宿主和PG升级工具增量编译通过，修改文件reuse检查结果见末节。没有编译或执行测试项目，没有升级业务PG、更新运行副本或重启服务；客户端验收待集中测试。

## 当前支持与口径

对规范库按原始client_id、Mall覆盖优先、use bit0、效果含8006/2916/8028/8036盘点246种候选。最终编译DLL的只读Catalog资格结果为233种支持，其中163种符合C5016数量入口，其他按普通C21783及原施用/CD资格处理。这是资料资格，不是运行或玩法通过率。

- 24种LP券：宏8006、角色coin key3，上限取当前C_Parameter802=99999；单位6/值7按入包后7天处理。包括40205（LP10）、40274（LP500）、42138（LP50000），没有模板ID成功例外。
- 146种累计神域晶石：宏2916，普通128种、金色18种；13561/40313与17560/40577分别落余额key11/18。两种余额上限均从当前参数读取200000，累计进度共用一份角色状态。
- 额外6种同形取得期限荣耀战币券随同族接通。原57种固定货币路径保留；神域/金色兑换券宏8006继续不累计积分。
- 13种继续拒绝：8种原24/25效果期限输入未映射，2种特殊类型参数，2种固定奖励超过币种上限，1种宏8028账号钱包映射未完成。不是全部道具使用覆盖率。

完整资格结果：`work/exports/18.0.1.58_21b311448cd9/item-lp-dkp-20261016/currency-qualification.json`。只读盘点脚本只调用资料Inspect/Lookup，不创建角色、消费物品或改业务数据库。

## 期限：当前事实与V15候选

当前Impact的原26/27已经物理命名为`lifetime_unit_raw/lifetime_value_raw`。模板reader1411E6826..1411E6890将1/4乘60、2/5乘3600、3/6乘86400，单位/秒数进入模板+472/+476。当前DataItem reader14031F470的可选bit5读取DWORD+60，runtime copy140482900复制到实例+60；481D50把1..10000视为未激活日数，其余非零值作为已激活截止。7D1420从截止减去3B31C0服务端时钟作剩余时间展示。

启动时机来自已读V15候选，不冒充当前Impact服务端已观测规则：`CCloneItem::SetDueDate A87B30`中set_type2只启动模板单位4..6，set_type3只启动1..3，且仅在原截止为0时写`Timer.seconds + duration`。`PutIntoContainer 4AF580/4AFD9A`传2；`DoUseItemAfterCheck 48A607`传3，装备入口也传3。`CPlayerFactory::CheckItemDueDate 59CCD0`核非零截止<=当前Timer；ICurrentTime Timer的秒来自gettimeofday，旧证据仍保留。

本次只开放单位4..6、type57、可堆叠格式的非装备消耗品创建。1..3首次使用/装备计时仍返回`item-lifetime-activation-producer-unavailable`。不因读清期限启动就宣称全部限时装备/可重复Buff道具已实现。

公共`InventoryItemFactory`核创建能力，`InventoryDeliveryPlanner`在真正入包提案生成固定`ExpiresUtcSeconds`，不是Catalog加载或GM预制模板时启动。移动、拆分、整理保持原值，期限不同不合堆；礼包奖励、GM及其他已资格入包源复用同一生产者。普通初始库存的直插入口也调用同一Acquire。既有实例缺少取得时间时不在登录/点击时补7天，使用返回可定位缺口；需可靠原取得来源或重新发放，不能猜测历史期限。

同一实例期限经Archive固定JSON/库存事务保存至`inventory_item_lifetimes`，联合所有权外键绑定库存，删除级联，取得后不允许重写为新期限。同步/异步PG及GM旧库只读分支均保留期限；旧库只读检查在表不存在时明确没有期限元数据。

Map只收到最早背包到期秒数调度提示，不持普通背包。复用已有RecoveryTick唤醒Game，Game按实际库存清理已到期bag实例，公共InventoryStatePublisher输出，双方共同完成后才进入可保存前缀。离线后首次入场也通过真实Game入场视图取得同一提示。不加周期SQL，不重演已接纳入包。

## World时钟与背包线格式

当前World ordinal62/S23125：factory141187D20，reader thunk14119440C→141194420，四u32加byte。dispatch14119B630→World桥接+144/140419850，头两个DWORD进入1403B47C0，第四DWORD进入1403B4060，byte控制1403B3C80天气刷新。

本地`ServerClockPackets`在World鉴权后、角色列表前发一次：UTC Unix秒、微秒、不透明DWORD=0、同一UTC秒、天气刷新false。1403B47C0安装服务端秒并保留客户端运行时增量；第四DWORD等于首DWORD表示本地时间偏移0。这两个零值是明确本地策略，第三DWORD语义未命名，不能推成另一用途或Zone同号消息。

DataItem七字节LSB可选位图bit5编码绝对截止DWORD，紧随已有bit0 DWORD、先于bit6..15附魔；初始化、格子增量与其他公共WriteItem消费者共用。不能只增加服务端期限而漏掉客户端时钟，导致相对倒计时基线为0。

## 积分算法、周期和奖励

V15 `CEC_DKPGainValueOnce::Execute AE8210`读取第一参数正值时选普通余额11，只有第一参数非正才尝试第二参数金色余额18；四个额外参数仍须为0。不是同时无条件给两种余额。`GainCoins A000F0`在A008BE/A00917以**原请求数量**调用`AccumulateDKP 9DF5E0`，发生在余额截量前。8006的`CEC_GainCoin::Execute B02E30`对11/18设置blockDKPAccum，不触发累计。

`AccumulateDKP 9DF5E0..9DFDE1`确认一份共享累计值和已发档位。角色模式查Level1..5，封顶Level5阈值；每次逐档遍历，跨过多档逐档发奖，不将累计值当可消费余额。账号模式使用开关97、Level6、参数向量907的循环倍率及账号邮件，是另一归属/业务路径，本次不开放。当前参数907=1不证明当前开关97的模式。

MissionServer `CEventResetAccumulatedDKP::Execute 69E110`按本地日历每月计算下次日/时/分，来自V15 Formula向量槽468，日上限25；`CGlobalInfo::ResetAccumulatedDKP 457F60`重置在线缓存及角色或账号DB，再广播Zone清理。当前客户端资料不能确立该服务端配置，不复制旧槽号当作Impact参数ID。

用户本轮已明确选择：**每个角色独立累计，每月1日北京时间00:00重置**。这作为`ServerRuntimePolicy.DivinePoints`强类型本地策略默认，经现有配置revision、Archive读取、Game内存快照和GM runtime API接入，按操作捕获，不逐次读PG。账号模式显式拒绝；不声称这是官服重置日。

`CandidateDivinePointAccumulation`使用当前月期键，过界后下次实际使用先重置积分/已发档位，再累积本次请求量；不重置神域余额。迟到的已固定Archive批次只保存原月期/所得，不按保存时间重算，不重发奖励。旧月事实可延迟物理改写，但跨月资格从北京时间边界立即按新期处理。

当前规范C_Level原44/45/46映射为本候选的阈值/奖励模板/数量：

| 档 | 累计阈值 | 奖励模板 | 当前奖励 |
| --- | ---: | ---: | --- |
| 1 | 1000 | 40274 ×1 | LP500券 |
| 2 | 5000 | 40237 ×1 | LP1000券 |
| 3 | 10000 | 40235 ×1 | LP2000券 |
| 4 | 15000 | 40276 ×1 | LP3000券 |
| 5 | 30000 | 40261 ×1 | LP4000券 |

Catalog按Level原client_id1..5取实际定义，运行代码没有上述物品ID白名单或奖励数值副本。当前reader1412356D0把这三列分别读入DWORD+256/+260/+264，原布局保留；**业务语义目前由V15候选映射，尚未找到当前Impact累计界面消费者，因此field_044..046继续保留序号，没有伪装confirmed或只起查询别名**。

本地发奖方式与V15不同：V15在阈值处发系统/账号邮件；当前本地没有已闭合的同类邮件入口，本次复用公共入包，先模拟扣掉本次晶石后的完整奖励容量。任一档位入包失败则不接纳扣物、加余额或积分/档位变化；没有把应得奖励丢弃或部分发放。奖励LP券取得时间为这次共同提案的实际入包时刻，期限7天。背包容量可利用最后一颗晶石腾出的格子。

余额满仍可按请求量累计积分；2916余额按剩余容量截量，8006仍全额预检。两种余额及当期积分都满时本地拒绝无收益消耗，避免吞晶石；混合8006/2916的同物品定义暂拒绝，不混用两种限额政策。

进度存`CharacterInitialProfile.DivinePoints`的独立残余模块字段，经公共SaveProfile局部补丁/Archive同批持久化，保留其他未知JSON，不写coin map假余额。当前Impact属性23已经用于武器专精预算，不发送V15的属性23通知。本次未映射原生累计积分面板，余额与LP奖励有各自已有公共展示，积分真值先保留服务端；原生积分UI待单独确认。

## 复用入口和部署边界

`ClientItemUseCatalog`完整解析8006/2916效果、来源、施用/CD和取得期限；`ClientDivinePointAccumulationCatalog`核当前C_Level与奖励模板；`ItemUseStore.PlanCurrencyUseCore`一次提案组合余额PreviewCredit、累计计划、公共PlanItemConsumption、InventoryDeliveryPlanner及CD。正常施用开始只预检，结束复核原实例/期限/上限/容量；中断沿公共Map施用流程。数量入口仍要求stack>1、cast0、CD0。

现代Game组合从现有runtime配置快照提供策略；Map只装真实共同结果，Archive复用保存者和货币/库存写入。旧SQL-only道具宿主没有新累计资产负责人时明确拒绝，不退回旧兼容处理。跨进程新增期限/累计值及调度提示，后续运行发布须复制完整构建和依赖，不能只替单个旧DLL。

显式结构升级入口为`uv run --frozen task server:item-lifetimes:upgrade`，使用已构建工具，在选定开发业务schema增加期限子表/索引/中文注释及已有owner/version触发器。业务/Archive启动只查就绪，不自动升级。**本轮未执行该命令，PG结构仍待下一次经授权更新时应用**；积分残余模块字段不另建第二份账本。

## 样本与原件

所有本轮IDA查询先通过LAN `192.168.1.9`的ida:check，再在MCP断言输入身份；未切换/修改IDB。

- Impact game.bin，base0x140000000，SHA256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；packageindex `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`，端口13336。
- V15 ZoneServer，base0x400000，SHA256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，端口13338。
- V15 MissionServer，base0x400000，SHA256 `b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b`，端口13339。
- 当前C_Level SHA256 `ff8edeff82850b386908d8ae7736b855a2728522c449d3739e0db806aaf6f0a5`；当前C_Item、Mall、Enchant、MallEnchant、Level、Parameter六份source_payloads原件SHA与source_tables一致，字段字典和布局见`source-identity-final.json`。

原件总目录：`work/exports/18.0.1.58_21b311448cd9/item-lp-dkp-20261016/`。主要文件为`v15-duedate.json`、`v15-deadline-sites.json`、`v15-expire-asm.json`、`v15-dkp-asm.json`、`v15-mission-dkp-reset.json`、`impact-lifetime-reader.json`、`impact-deadline-copy.json`、`impact-level-reader.json`、`impact-clock-fields.json`、`impact-clock-install.json`和`impact-clock-dispatch.json`。V15部分Hex-Rays返回None，保留原失败并用同MCP汇编读取，没有直接打开IDB绕过。

## 检查与待集中测试

四个生产目标GameHost、MapHost、PersistenceHost、Impact.PostgresSetup最终增量编译0警告0错误。日志`work/logs/20261016/item-lp-dkp-*-build-complete.log`；最终只读Catalog盘点日志为`item-lp-dkp-catalog-census-complete.log`，不是功能回归。41个选定源码文件的`server:reuse:check`通过，结果见同目录`item-lp-dkp-reuse.log`；本轮没有新确认的语义列名，不运行database字段审计或全量check。在用文档链接和修改文件冲突标记检查通过。

已更新CurrencyItemCatalogTests，新增DivinePointItemTests并登记Program，**本轮未编译/执行测试项目，均待集中测试**：七天绝对截止与到期相等、旧缺取得时间、不可合堆、原生bit5顺序、World时钟包、普通/金色与8006差异、余额满仍累计、同时跨档、重复操作不重发、满包完整回滚、跨北京时间月界、Archive JSON/PG保存和重登、Map到期清理及当前客户端倒计时/奖励显示。新取得期限子表、触发器、版本/归属和原生World时钟首次发布也须随集中阶段验证。

在用正文改前完整版本保留于`docs/history/snapshots/20261016-item-lp-dkp/`；既有20261013货币盘点保持历史原结论，不回填新支持数或旧实机状态。
