# 当前Node玩家地图效果来源

本批以当前Impact规范库原值和同类说明接公共地图来源，停止V15研究。业务映射是显式本地候选；`data_node.field_043`及字段字典仍为unverified，没有为候选改名或升级confirmed。

## 资料与边界

规范库为`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`；Game SHA256为`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，PackageIndex SHA256为`f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。C_Node原43是一基序号，对应RawFields[42]；当前89列源SHA256为`802cabd7bcdbb6a980aa823b9e0249c17b08686d50b68057437e2202c1ad2149`。原42仅保留原文，不能当Boolean、等级或持续时间。

只读资料审计在990个Node中发现611个非空原43向量、528个不同正效果ID，均能关联当前C_Enchant。它们是引用覆盖统计，不是611张地图完整业务接通率。609/11074均为113181；711等天塔地图有113444、160786，128有单人竖琴伤害补正51753，1121等有59938“五人降单人”。同类说明支持把该向量作为玩家地图状态来源，但不能证明官服入场时机、等级/层数/持续算法。

本批候选策略`current-node43-player-map-source-candidate-v1`：以真实入场角色为self/caster，使用实际角色等级、一层、地图生命周期（公共duration=-2）。完整保留源行/向量/邻列/哈希与所有潜在后代的原始Flags，不赋予未知位新语义。

113181的7022引用113182，后者7002到期引用113183；原113183四宏/事件宏为空。113181和113182同为flags6240，不能凭113182描述推断0x1000等于免伤/禁动作。当前未实现这些未证旗标含义，也未找到11074/609的113183→失败演出308生产者，本批不构造该链。历史S622/event212给113181属于另一个已存在的脚本来源，不能证明现代Node入场来源原已接通。

## 公共实现

`ClientMapPlayerEffectCatalog`只从当前ClientResourceCatalog读取C_Node，严格解析分号向量并保留身份/布局/坏token诊断；`ClientSceneCatalog`把来源附到SceneMapData。准备按现有效果编译器及有界潜在子效果闭包检查完整当前根/后代Gaps、缺定义和事件依赖。未实现宏、错误源/引用、超出预算保留定位诊断，不能跳过失败根继续提交成功前缀。

非空地图源通过既有Map共同Admission处理：Prepare中建立准确token/incarnation的initializing actor，初始化普通属性/装备/职业元数据，再持有原始Map action reservation并一次准备持久Buff恢复与整张地图向量。Apply仅安装已经冻结的效果cut；两方Finalize/Confirm完成后Release解预约，Ready才开放业务可见性/时钟。重复Prepare/Release/Ready不重新授予。世界事件生产开关在现代SceneEntry构造时设置一次，该方法本身不生产事件；initializing角色仍受可见性、脚本参与者与时钟门保护。

合法HP0 seed使用不要求存活的元数据预约，不回血、不伪造复活；后续仍要真实C9356公共复活。准备失败的原始Abort只清理其准确initializing actor/运行时/职业资源；已经安装或结果未知的Commit不能转Abort删除演员。真实退休仍走原始共同完成/最终捕获，地图根及普通后代不标记PersistSelfEffect，不写持久Buff库；下一地图/新incarnation按其自身来源重新准备。

为避免现有“同效果同caster刷新”把地图来源合并进持久实例，本批明确拒绝地图潜在效果与入场持久Buff定义重叠，返回`durable source overlap`。需要额外参与者、存活依赖或没有完整消费者的同类图仍可在提交前明确拒绝。本批不声称所有611张地图都能运行，也没有改变未知旗标的资格。

## 验证记录

新增直接相关最小入口`--map-node-effects-proposal`：只读真实5537/2969的Closed/Confirmed检查点、HP0/11074位置与库存；在脱离服务的真实MapRuntime/共同参与者组件中验证根/完整后代、坏源/缺根/缺后代/Gaps拒绝、Prepare Abort、Commit不可Abort、HP0共同Finalize/Release、重复Ready一层和真实退休不持久化地图源。另对609、11074、711、128、1121原值分组记录资格或具体缺口，不隐去拒绝。

本批8个生产文件的`server:reuse:check`通过。私有测试编译保留全部原结果：`newbie-journey-build52.log`缺Protocol命名空间失败、52b编译通过；53编译通过；54因同批AoE最小组可空断言失败，54b增量编译0警告/0错误通过，均在`work/logs/20261018/`。未运行旧组或全量测试。

`work/logs/20261018/quest-holy-city-completion/map-node-effects-proposal1.log`保留正常Dispose拒绝覆盖原错的第一次失败；2在保留原异常后显出最小组错误地让新epoch的首个操作从sequence2开始，公共连续顺序门正确拒绝，场景无故障；只修最小组为新owner从1开始、退休2，没有放宽生产门。`map-node-effects-proposal3.log`及`map-node-player-effects.json`实际通过：

- 真实5537/2969离线检查点为HP0、11074/S11074、位置152.75/106.6875；未创建或改写持久账号、角色、库存、位置和奖励。
- 当前609、11074、711、128四类来源及潜在后代资格通过；1121的59938明确因`slot3: extended-single-value`未实现拒绝。四类资格不等于四张图的实际玩法通过。
- 原始共同Prepare→Abort清理准确未发布演员；正向Prepare→Apply→Finalize→两端Confirm→Release通过。Apply后113181已经安装，active仍0、预约持有，Abort被拒绝。
- HP始终0；重复Ready后113181仍一层；真实退休捕获0HP并Detach，地图根/后代未写入持久Buff。没有回血或伪造复活。

同批review还发现活人initializing角色可能被怪物已有范围技能收集。公共怪物目标资格已在primary、圆/线收集和逐victim执行共用就绪资格；已经发布但正在预约的次目标保留原切片，释放后继续。独立`--monster-initializing-victim-proposal`实际通过圆/线、旧/新cast成员边界、真实HP切片和预约续一次（`monster-initializing-victim-proposal1.log`）；该组为纯内存组件，不冒充持久角色实战。

本批源码与上述直接相关组件最小组通过，生产完整构建12由总负责方统一执行，本模块未独立部署或真实登录。真实入场113181、护血后的战斗/复活/正常通关与客户端表现仍待后续协议旅程及实机验证；113182未知旗标和308失败链边界保持不变。
