# 采集、任务物品自动入包与数量同步（2026-10-11）

本批修复三个公共缺口：内置采集被职业学习资格拒绝、任务掉落始终落地、物品目标只刷新Ready而不发送中途数量。生产代码按当前资源控制字段、交互类型和宏类别接入，无任务/物品/生物ID成功例外。

后续实机暴露的距离、弯腰动作与准备状态未释放，已由[采集动作修复](quest-gather-motion-20261011.md)补齐。
本报告早期“开始确认即可播放采集动作”表述已被当前准备开关及完整终止动作链证据取代。

## 实际阻断

在用日志 `work/logs/20261011/local-server-140937-593.out.log` 的62033采集请求被拒绝为 `skill-learning-UnknownDefinition`。当前3238由两条原始 `MonsterTreasureGot` 组成：40325/30298需2件，40334/30299需1件。只读业务库表明角色主包已有2件30298，仍缺30299；不能把全部手动拾取判为未入包。剩余地面物品保留归属/3.6距离限制。

此前任务掉落直接创建地面物；`RefreshActive`只发送Active/Ready变化，物品数量变化没有PMS增量。背包槽通知不能代替任务计数通知。

## 样本与证据

已读README、布局、复用/参考政策与职责；各端通过项目MCP检查并核对实际输入身份，所有IDA证据经MCP取得。

| 样本 | MCP | SHA-256 |
| --- | --- | --- |
| Impact18.0.1.58 game.bin，基址140000000 | 13336 | `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| V15 ZoneServer | 13338 | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` |
| V15 MissionServer | 13339 | `b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b` |

当前packageindex为 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。规范库仍为 `work/runtime/sqlite/impact_client_18_0_1_58.db`，核对source_tables/source_layouts/field_dictionary/source_payloads后使用原始client_id和保留字段数组；无并行运行资料副本。

| 来源 | 当前布局 | SHA-256 |
| --- | --- | --- |
| C_Mission.ini | V.3/30 | `47c1e0726f7f0eabf9c2e0d33d10ada3a607edb650de24d7c6116191cf3696a0` |
| C_Spell.ini | V.16/87 | `aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04` |
| C_Biology.ini | V.11/71 | `10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450` |

原始MCP作业、结果及日志：`work/exports/18.0.1.58_21b311448cd9/quest-gather-loot-20261011/`。早期大输出和失败反编译不作完整证据，使用后续成功的窄函数/指令窗口。

### 已确认：当前入口与计数键

- `1404E8DE0`查62033加`1403CC040`的0/1，设置交互worker并进入`1404EB1A0`；内置交互不走职业学习。`1403CC040`查询当前武器类别定义+112是否5，不能解释为种族/性别。
- `1412061E0`的MonsterTreasureGot在`1412062E5`构造 `(mission<<48)|(2<<32)|monsterTemplate`。物品/数量另存定义集合，PMS低32位不是物品ID。
- `1412068F0`的ItemCollect在`141206A1C`构造 `(mission<<48)|(10<<32)|itemId`，物品ID保留uint32。
- `140417390`的S13039 kind1写目标计数表；`1406B1340`读u16数量。kind0只改任务状态。S18443的C集合沿用相同键恢复数量。
- S17962经`14116EED0→140431670→1404B74B0→140482900`更新库存及窗口，不能据此推定物品PMS已更新。

### 已读清：V15业务候选

MissionServer `MC555200→Gen445A60→TC55BE50→CGlobalInfo.MonsterDropQuestItem487320`检查任务/持有量后产生 `clone_quest_treasure`。487320属于MissionServer，Zone同地址SaveCloneItem不能替代该证据。

Zone `TC_CloneQuestTreasure91A480`反编译失败，MCP指令窗口确认：`91A70F`建物、`91A720`保存任务标识、`91A75B..91A774`调用PlayerPickUpTreasure（不测距离、通知接收）、`91A779/91A77B`成功返回，失败才散布并于`91A89B`落地。

```text
ownedDeath -> active drop goal -> held quantity/rate
  -> caller transaction + shared inventory insertion
  -> success: inventory receipt + receiving notice + PMS counts
  -> capacity failure: roll back partial insertion -> floor treasure
  -> commit receipt/inventory/floor together; transport never reruns transaction
```

Zone `ISpell.OnHitLifeAA2350`的`AA2BF7..AA2C02`识别两个内置采集动作，读取模板flags+58的bit18，`AA38F6`赋予目标HP+1伤害，再走公共死亡链。本地绑定当前资源uint64模板flags布局和type2，提交HP0后复用死亡/归属/生成器/奖励journal。

**候选/待实机**：模板bit18业务含义、施用/受伤中断策略和original37施用时长解释不作为Impact独立确认。原值20/80按已有施用候选解释为2/8秒，original40按目标范围候选取2。original3仅作结构资格，不新增已确认动作语义列或服务器动画数值。布局或候选字段保留原序号，不为命名臆测确认。

## 公共实现

1. `ClientGatherSkillCatalog`验证当前哈希/87列源，按内置控制组合识别同类，排除根伤害/效果；当前恰为两种动作。启动预热，不向已学习集合授予采集。
2. `SceneGathering`保存玩家lease、目标incarnation及截止时间。检查活体/可见/范围、动作控制和死亡/生成器资格，禁止重复及战斗/施用重叠。移动、受伤、权威传送、目标失效中断；移回或回血不抹掉中断。断线释放旧lease，菜单退出视为忙。
3. `InventoryRewardDelivery`在调用方事务中统一入包/满包落地，回滚部分合并后落完整件。普通怪物和任务掉落共用；未知定义/数据库错误不伪造成功。
4. `NativeQuestStore`同事务返回前后库存及成功物品/地面回执，Host提交后复用库存和S31688接收出口，再刷新PMS。重复死亡不再次掷骰、入包或通知。
5. `QuestClientInventoryGoal`从主包group0真实持有量生成type2/type10，发送部分数量和S18443恢复；状态未变也能更新。周期观察会话库存快照变化，覆盖公共库存消费者；仓库/辅助组不擅自计入。
6. 同怪物映射多个不同物品、同物品冲突数量保留定位诊断，不猜重复PMS键。采集type2不进入type5普通经验结算。

必要跨模块处理：共享在途测试引用了无武器能力缺失的 `CanResolveIncomingCombat`，补与普通武器一致的未处理效果资格并定向验证。普通怪物奖励TCP夹具补当前合格属性基线，保留生产提交一致性检查。AOI夹具等待实际出生包后点击，消除400ms固定睡眠依赖。

## 验证与运行

定向入口：`uv run --frozen task server:quest:gather:check`，仅9组直接相关测试，无全量检查。

- 当前S002的36个采集生成器×两种动作，共72例：截止前无效、等时完成一次、死亡归属、原生成器重生；另测移动往返、受伤回血、竞争采集、断线、普通怪物拒绝。
- 当前3238→3239 TCP：两件血自动入包、部分type2数量、原野菇生成器采集、Ready、回收/奖励、后续开窗、NPCItem接取及重登交付。
- 同一3238满包→落地→腾位手动拾取，未Ready时发送数量1；持久化与原生完整快照恢复type2/type10部分数量。
- 掷骰边界、旧/外部/重复死亡、防重、满包及奖励回滚；382个MonsterTreasureGot引用静态检查仍保留27条参数/后端诊断，不能宣称382条全部可玩。
- 联测1105生成器玩家上下文/任务交付、普通怪物入包/满包拾取、生成器人口、任务库存货币生命周期及无武器资格。

构建、定向结果、运行DLL/备份/端口及health核查见追加记录。客户端实际呈现和追踪UI仍待重登实机反馈；未修改玩家任务状态或凭空补发野菇。

### 最终定向结果

`server:quest:gather:check`最后一轮9个登记组全部通过（`tests-final2.log`），编译0警告/0错误。
初轮失败分别为ItemCollect夹具错误地传10件、普通怪物旧属性基线、预热后采集夹具未等待AOI出生；均修正并在最后一轮重验，未移除生产检查。
23个本批实现文件 `server:reuse:check -- --files ...`通过（`reuse-final.log`）；没有新确认资料列，未作数据库语义迁移。

2026-10-11 14:49更新独立运行副本，PID25516，DLL SHA-256
`FC2AFA4A9E577F433FF94585AE050A21C40B86D43D53C6E78FD3E53A316F51BB`，与私有构建及测试目录中的服务器DLL一致。
更新前重新核对公共运行指针：期间Buff模块已更新PID13096/834AB347，替换该实际在用版本，保留同一工作区有效源码改动，未覆盖为早期PID39928版本。
备份 `work/runtime/sqlite/backups/impact-before-quest-gather-loot-20261011-144921.db`；具体新旧命令、hash和备份见 `runtime-update.json`。
运行端口、health和stderr核查随后追加，启动准备期的暂时拒绝连接不作为ready证据。

最终运行核查通过：6545/6546/6547/6548均由PID25516监听，`/health`返回ready，stderr为空；运行DLL哈希和实际进程命令一致。
证据保存 `runtime-health.json`。本批修改文件的格式差异检查通过，未执行全量测试/历史审计，未提交或推送。
