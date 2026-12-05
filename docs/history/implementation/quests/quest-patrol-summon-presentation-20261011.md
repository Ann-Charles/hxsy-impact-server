# 捕鸟模式2与1070特殊召唤呈现（2026-10-11）

本批按公共能力实现随机出生点、重复点人口计数、出生后特效及模型挂点，复用已有死亡/重生、事务后出生、场景journal与原生呈现出口。没有生产代码的物品/任务/biology ID成功例外。

## 样本与证据

开始前已阅读项目说明、布局、参考政策、复用约束及模块职责。各端执行对应 `ida:check` 后，通过项目 `ida:read` 核对实际模块和输入SHA-256：

| 样本 | MCP端口 | 输入SHA-256 |
| --- | --- | --- |
| Impact18.0.1.58 game.bin | 13336 | `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| V15 ZoneServer | 13338 | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` |
| V15 MissionServer | 13339 | `b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b` |

当前packageindex SHA-256为 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
当前资料仅取规范库 `work/runtime/sqlite/impact_client_18_0_1_58.db`；已核对 source_tables、source_layouts、field_dictionary、source_payloads。

| 当前来源 | 版本/布局 | 来源及归档payload一致SHA-256 |
| --- | --- | --- |
| C_Enchant.ini | V.3 / 63列 | `a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4` |
| S003.ini | scene / 原分段布局 | `4a6de65670a670f00b4ec800af549e9440d143bb4592fb044bfab2c518b29afa` |
| effect.ini | Table / 14列 | `6e5747a0a341e8b190102c9cd771ae5da6986bb04e67dad18df7d3712fac0849` |

保留原宏序号/通用参数语义列及effect.ini原DBn键；不把配置表自增ID或DBn键当特效ID，也没有为未知INI列新增语义猜测。
原始MCP任务、读取记录和范围内资料审计：`work/exports/18.0.1.58_21b311448cd9/quest-patrol-summon-presentation-20261011/`。
首次vtable导出脚本报TypeError，未作为证据；修正后的 `zone-presentation-vtable-fixed.json` 已核对无stderr。

## 已确认：两种“模式”职责不同

V15 Mission `CRebornMonster::Born@0x68F610` 完整254行：模式3初始可批量填充空点；模式2每次只出生一个，`0x68F90C→0x68F91B→0x68F935` 随机选压缩后的有效点索引，允许选已占用点，最大人口不受独立点数限制。`0x68F947` 选择点计数，公共预留/死亡释放使用同一索引。

候选伪代码：

```text
due && enabled && population < maximum:
  budget = initialBulk && mode == 3 ? maximum - population : 1
  slot = mode == 2 ? random(pointCount) : findFreePoint(cursor)
  reserve exact ticket + pointCount[slot] + population
  create actor; failure releases the same ticket
  below maximum: schedule from actual dispatch time, repeat delay >= 1 second
death: release exact ticket once; arm replenishment without postponing an existing timer
```

这是V15业务候选，当前点列和float32布局仍使用Impact已映射消费者。当前保留源点、重复XY、原source slot、非负RangeRaw；出生仍采用源中心，随机偏移/碰撞选择不在本批宣称恢复。
Zone巡逻控制器的模式2顺序移动保持已有实现。V15 `CAI::Init@0xA73A80` 的模式2/3不直接Wakeup；捕鸟type2/type3物件没有因此获得自主移动或玩家查路线权限。

`SceneGeneratorProfile.BirthPointMode` 和统一生成器支持2/3；模式2不初始批量填满，允许同点多实例，死亡、失败、暂停恢复、实际调度时间及零间隔重复下限均走公共状态机。其他已资格化模式的本地固定出生策略保留。

## 已确认：特殊召唤参数和当前协议

V15 `CEC_SummonMonsterEX::Init@0xB39BA0` 依次读取模板ID、数量、int32呈现ID、signed-short挂点、寿命、位置选择。
`Execute@0xB39E80` 的 `0xB3A165..0xB3A1FC` 将呈现ID、实际新生actorID及挂点float写入 `CNC_CZ_ClientPlayEffect`。
vtable `0xF2B578` RTTI为该类型，Serialize入口 `0x4DE490`。旧包不用于当前编码。

Impact当前S18972：reader `0x141137F00` → callback `0x14116F0F0` → consumer `0x1404245D0`。
完整consumer核对：+44为正整数特效ID，按 `s%05d` 查当前引用；+48为actor；+52 float经short挂点选择 `L%02hd`，0用L04；+32为十分秒时长，0选择原生特效寿命；+36为动作，+40为模式。本召唤消息这三项均为0。
第四参数不是等级、动作或施用时长，召唤实体寿命仍独立使用第五参数。
当前字段说明见 [场景实体呈现协议](../../snapshots/20261016/protocols/scene-actor-presentation.18.0.1.58.md)。

公共接线：

1. 编译1070产生 `PresentationEffectId/PresentationBone`，正特效ID必须在同一只读Catalog中找到精确原生格式引用；复用GM呈现目录，不新建静态副本。
2. 事务前验证原参与者、模板及容量；持久失败不出生也不产生特效journal。提交后每个新生实体记录自己的精确incarnation。
3. 场景视野先发送S36124注册实体，再消费特效journal发送S18972。判断新生owner视野及有效incarnation，不把它误判为位移，也不要求施用者可见。
4. 同一视野不重复播放；晚加入视野从journal边界开始，不重播历史出生；死亡退休后的旧incarnation不可发布。
5. `ActorPresentationPackets` 是共用编码器。GM预览继续使用原有限时长/动作约束；召唤允许时长0及signed-short挂点。
6. 动态biology读取改用同一Catalog的模型/动作/AI缓存；对可变读取器字典加独立锁。地图读取器的诊断范围保持各自独立，避免每个新模板重建昂贵缓存。

## 验证口径

- 当前S003438/439两类捕鸟物件：原模式2、原路线/事件不替换，实际TCP出生、击杀、event992、44585标记及重生。标记只给实际击杀者，同位置旁观玩家无标记；新生使用新actorID和当前源点。
- 原六种31175/31176/31177/31191/32555/32673道具：继续实际TCP施用、事务扣物、出生、伴随事件、寿命清理。
- 同类新增31373的当前60554→S026518..524图：三个原模式2、初始暂停生成器115/116/117，分别启用/出生、真实60553叠层1→2→3、5秒延迟暂停及回执完成。只提供原前置60317标记夹具，不改物品/图，不宣称相关1878任务已接已交。
- 当前1105完整接取、生成器死亡140/BuffCheck45320、任务地面拾取、Ready、NPC交付/奖励/回收及后续窗口回归；只将前置3289置为完成夹具。
- 当前1003处1070中，显式非零第三参数67处；31种数值特效ID有30种精确当前引用。67条相关来源编译出51条1070命令，36个根无编译gap；51条中12条通过实际场景出生资格，余39条保留AI/战斗等出生约束。这些数字不能当作可玩率。
- 实际当前宏43206（单召唤）和86560（十召唤）：原模板、原特效与bone11，通过真实场景/两个加密TCP视野验证先出生后特效、事务回滚无出口、提案防重、刷新不重播、晚入视野不重播及旧owner退休失效。这里隔离1070验证，未宣称它们的所有来源任务或技能完整通过。
- bone4使用当前原特效/挂点和一个已资格化当前模板做TCP编码边界夹具；原bone4模板的AI/战斗缺口未被替换为生产成功。signed-short负值、bone7及共用GM有限时长编码另有字段验证。
- 模式2状态机验证独立点数小于人口、重复点、非连续source slot、初始单出生、失败回滚、防重、暂停恢复、迟到实际时间、0秒重复下限；type2/type3资格边界一起覆盖。

季节任务8054当前 `If_CharLevel>=999`、AcceptInventoryItem零数量及RewardBuff缺口仍在。捕鸟测试使用“已接8054”夹具观察真实生产链，未放宽当前接取条件，不宣称该季节任务可接可交。
212种自身1076道具定义资格仍28/212；生成器预检由15→16/212（7.55%），新增31373来自统一模式2资格。该静态比例不是可玩率，也没有据此宣布剩余196种都同因阻断。
两处显式特效1（10857/10866）缺当前 `s00001` 引用，保留可定位诊断。另有复合参数、模板健康/模型、其他宏及AI/战斗消费者缺口，均保留原诊断。
V15显式呈现ID0会读 `CBiology::DefaultSummonEffect`（`0xB39EF0`；旧Formula+0x104初始化 `0x882FBF`）。当前默认特效参数未映射，基本召唤沿既有无默认FX策略；不拷贝旧参数值。施用者workslave/阵营与实际客户端视觉仍待验证。

## 定向结果及运行更新

15组精确注册的定向全部通过：本批两组TCP、模式2/3状态机与资格、地图读取、生成器人口、事件编译/延迟、效果寿命与移动控制、Buff回收、村医完整链、2727链以及共用GM呈现/目录。私有构建0警告0错误，12个修改服务端文件reuse检查通过，指定文件diff空白检查及Task入口解析通过。
复测入口 `uv run --frozen task server:quest:summons:check` 包含这15组，不运行全量check、全量服务端测试或历史审计。

过程失败保留到工作目录，不计入通过：规范库并行导入时占锁；旧构建的地图入口提前创建了限定当前版本的事件读取器（当前共享源码已延迟创建）；GM清空副职测试曾要求所有通知只有一条，现按消息类型要求该原生变更恰好一条。核对新增31373模式2资格后，将清单15更新16，并补了完整施用/暂停链，而不是删掉资格断言。

14:09停服前重新核对实际运行PID13916、命令行、DLL及SHA-256 `0A36D3D9C1400B4620C0E86C97F70D4ABBA55711FC49B5499EAB46D21114A5C7`；没有按早先PID30000操作。旧运行快照与新公共接口不同，直接DLL替换到新测试里产生MissingMethod，未作为通过证据；改为完整一致构建。必要共享源码改动保留，最终构建后无服务端源码更新。

- 测试、私有服务端及部署DLL一致SHA-256：`46326D92983C4FA5E1A79BCF00BD1D0B4BE3860F8AA1B89FC9AA310432A2B88E`。
- 备份：`work/runtime/sqlite/backups/impact-before-quest-patrol-presentation-20261011-140937.db`。
- 新PID39928，部署：`work/runtime/server/38b1c964d254407e8f9d6d8861c3e5c1/Impact.Server.dll`。
- 启动日志：`work/logs/20261011/local-server-140937-593.out.log`，错误日志同名err.log。
- 本批没有迁移规范库字段；共享新构建包含业务schema21的已有迁移，当前库版本/健康/端口在下面记录。

14:10核验：6545/6546/6547/6548监听均属PID39928，6545/health返回ready，stderr为0字节；运行DLL与已测试哈希一致，业务库user_version为21。结果保存 `runtime-verification.json`；Task15组与实际通过的精确注册名称逐项一致。

原始范围内证据：`validation-summary.json`（15组精确注册、测试/部署哈希）、`targeted-tests-current.txt`、`special-family.json`及`special-world-family.json`、`source-audit.json`、`runtime-update.json`。用户实际客户端画面仍待重登观察。
