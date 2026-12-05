# 阵法真实账号专项入口与待验边界

2026-10-18，C9 生产构建固定后的 test-only 工作。生产实现和资料依据见 [C9 实现](../implementation/combat/granted-common-kind18-formations-20261018.md)。本记录不表示已运行 live；没有服务启停、部署、PG写入、账号登录或战斗操作。

## 入口与冻结

新增 `tests/Impact.Server.Tests/FiveServiceLiveProtocolTests.GrantedFormations.cs`，入口 `GrantedFormations()`。Program/Task/SixProfessionBatch 由总负责人登记，本模块没有修改。最终源 SHA-256：`14f603e7eab1ebdc87fde13d9a327d4d57aade912b39e7f4d61430dcac1a950e`。

环境参数：

| 参数 | 必需 | 含义 |
| --- | --- | --- |
| `HXSY_GRANTED_FORMATIONS_MAP_LOG` | 是 | 本轮实际部署 Map stdout 路径；从当前文件长度起保留完整追加段，限制8MiB，不能换代或截断后当原件 |
| `HXSY_GRANTED_FORMATIONS_EVIDENCE` | 否 | 输出目录，默认 `work/logs/20261018/granted-formations-<UTC时分秒>` |
| `HXSY_GRANTED_FORMATIONS_GM_URL` | 否 | 已有本机 GM management 基址，默认 `http://127.0.0.1:6580`，只允许 loopback HTTP(S) |

GM 聊天 parser 没有 `item` 命令。本入口通过既有 `/api/gm/items/grant` 发放单进入 management→Game→Archive 公共入包，不发一个不存在的聊天命令，不直接写库存表。若此接口不可用、超时或返回未知结果，保存原 RequestId/响应并终止，不换单重发。

复用 `six-profession-party-experts60` journal 的既有剑盾/小竖琴两真实身份（当前2962/2963）。`readExistingOnly`，不创建账号或角色，不自动删除收尾。剑盾只通过真实专精切换选择已有左60；只取当前实际专精 grants 并等待对应正 native 注册。三阵法按需 Catalog，不加入面板、不临时登记隐藏技能。小竖琴使用实际51703；若当前左分支把它替换，则通过已有右60的正常 native 选择恢复原技能，记录并保留最终分支。

## 实际计划

1. 核准确 owner 下一代、本人原生HP/最大HP、map3与无自动攻击源神。两人通过现有 team 业务归属同队，小竖琴实际 native move 到剑盾旁约4米；每次输入前按两人当前坐标重验R10，不能只看预期坐标。
2. 入场前离线 PG 库存与本次原生 `S8383` 全背包逐字节核对。只有实际 container0 的11110为0时才发一次缺物输入，要求拒绝、无新阵根、无库存变化；若已有号角，明确记 `not-run-existing-real-stock`，不删除或耗尽物品制造条件。
3. 计划五次实际阵法：52357→52358→52359→范围外52357→回到范围内52359。只经正常 GM 发放单补足 `max(0,5-现有数量)` 个11110。记录 committed 发放单、真实库存实例及 native 更新；无差额时不发物。
4. 每个 accepted 阵法输入都用公共库存规划器的预期差量，对照本人原生 slot/quantity/remove 帧核真实扣1，再核本人根与受益者本人流的新根。新旧根以 effect/sourceKey配对，不以施法者单流推测队友状态。保留原生 Cast/动作、拒绝、取消和全部帧。
5. 第一阵之后插入实际已登记的51410（或合法51408家族输入），要求阵法仍在。再在实际普通技能期限内换重门阵，要求普通来源在两人本人流仍活跃；不能把自然到期当互斥结果。当前左60实际51410不需号角；若选中输入确有额外耗材则前置明确拒绝，不暗增扣物计划。
6. 重门阵记录两人真实最大HP变化与观测比例，只要求实际增加，不把聚合值强称精确15%官服公式。小竖琴仅以真实51703自疗，最多8次正常CD，必须有 source-qualified恢复与本人正HP，直至HP真实高于此前最大值；不使用GM HP/heal/damage。
7. 换疾蛇阵后核实际最大HP降低，当前HP等于 `min(换前实际HP,换后实际MaxHP)`，且存在本人负HP变化。这是公共 clamp，不算敌人伤害或施法治疗。
8. 小竖琴实际移出R10，再等待合法CD换阵：范围外不应新增阵法根。若旧根仍活跃，实际换阵应清理旧受益者；若在移动或CD等待阶段已自然移除，单列其实际移除时间，不冒充换阵清理。报告以 post-cooldown RequestSentTimestamp 区分两类。
9. 回到范围内再施一阵，建立本人/队友相同不透明sourceKey的真实有限根。剑盾正常 `Close` 并等待准确 `Confirmed`；小竖琴保持在线，要求收到原effect/sourceKey的实际移除。之后正常释放小竖琴。全过程不清owner、不删Buff、不修改概率或期限。

每次正常输入使用既有 PartyCast/current原生请求；阵法 target3走 centered target0/Field24=0。阵法 action2024 当前完整hit≈0.402s/end1.5s，观察2300ms且等实际原生CD，不把效果点当动作结束。正常好友恢复也使用既有 source/result/HP出口。

## 证据和判定

- `setup.json`：实际角色/owner前态、持久Profile、完整授予、三阵当前定义/宏图、离线库存与原始资源哈希。
- `horn-grant-request/response.json`：补差额的稳定单号、原始响应。严格GM committed前缀可核PG；普通在线异步状态不靠即时PG定真。
- `frames.json`、`receipts.json`、`observations.json`：两条本人流和实际位置、正注册、sourceKey、属性/HP、拒绝/取消/自然移除分类。
- `stock-ledger.json`：实际持久实例、每步预期/native库存差量和扣角记录。最终只在准确Confirmed后再读PG，要求 `初始+committed发放-已观察到扣物的accepted输入` 与最终11110数量一致；保留所有剩余物品。
- `map-observed.log`、`map-capture.json`：实际Map追加字节段、时间锚与SHA，包含拒绝和既有ambient诊断；排队不冒称committed。
- `release.json`、`persistent-after.json`：两角色准确代次Confirmed、最终库存/Profile、原始失败和清理失败。未释放不读作最终持久真值；失败不覆盖原件。

S17501/S28356只有原生不透明sourceKey，不含runtime GUID或完整lease incarnation。入口以当前施法本人根、同次实际输入、两人的相同sourceKey及准确owner代次保留关联，不编造wire没有的实例字段。

本专项仅验核心三阵、扣物、范围、互斥/普通技能共存、HP夹取与自然离场。重门阵 event4受击后对攻击者的承伤+10%/10秒、伤害各轴精确算法、真实Boss、peer外观、原生邀请与队伍面板仍另测。没有Boss、GM战斗恢复/伤害、强随机或任何注册/资源伪造。

## 必要检查

仅针对固定C9 DLL引用做 test-only 编译，`BuildProjectReferences=false`，未编译或改动生产。引用的 Core/Game/Map DLL均与 `work/tmp/ten-profession-native009-build-fixed.json` 哈希相符，详见 `work/tmp/granted-formations-wire-checkpoint.json`。

最终 `work/tmp/granted-formations-wire-build004.log`：0警告0错误，5.37秒。输出隔离在 `work/build/granted-formations-wire/`，`git diff --check` 通过。独立临时项目最初缺引用、误包含目录中旧 Compatibility DLL 的编译失败保留build001/002，之后排除非固定的旧Compatibility；共享编译捕获的两处ushort键推断错误已改为实际ushort。没有用失败编译或注册当玩法证据，没有执行任何测试入口。

