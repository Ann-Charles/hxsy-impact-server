# 公共直线接触：精确零方向的原点身体覆盖

## 原失败与定位

189 原件位于 `work/logs/20261019/cde-boss-C-43460-repeat1-189/`，外部批次实际退出码为 1，原失败保留。`failure-team-C.json` 拒绝原宠新 cast 在原 20 秒内没有准确 source/skill/hit/end 结果；不以旧 cast 或后来成功的 cast 补齐本次验收。`map-whole-append.log` 第 89 行记录原宠 actor `3221226338` 的 `linear-skill-geometry-unavailable`，第 78 行保留其真实自动技能 54010 的启用请求。该批次没有升级为 Boss 胜利。

根调用链为 `SharedSceneOwnedSummons` → `TryReadLinearBarrier` → `CandidateLinearSkillGeometry.TryContact(origin, aim, origin, width, range, 0, ...)`。原公共 helper 对长度 0 直接返回 false，而现有 `ScenePlayerTargetSkillAreaPolicy.ContainsLine` 对同一退化情形允许候选身体覆盖原点。选择与屏障资格不一致，导致合法近身零方向直线技能在提交前被整次拒绝。本批未重新分析客户端，没有新增 IDA、静态字段语义或官方公式确认。

## 公共修复与边界

仅修改 `CandidateLinearSkillGeometry.cs`：保留原有全部有限数、正 width/range、非负身体半径检查。在 double 差向量的精确长度为 0 时，仅当 `x²+y² <= bodyRadius²` 返回接触，输出距离保持 0。中心同点且身体半径 0 也属于合法接触。未添加误差容忍、朝向回退或半径回退；width/range 不能转成覆盖周围角色的圆。非零方向原矩形、身体圆角接触、正向距离与排序算法完全保留。

这是现行公共选择边界的一致性修复，仍为显式本地候选，不代表恢复官服射线或零方向算法。未按职业、源神、物品、技能或 Boss ID 增加例外。

公共影响范围为所有 `ContainsLine` 的非零方向委托，以及 `SharedSceneLinearSkillBlocks` 的资格、屏障接触和屏障后方判断；后者由普通玩家目标技能、玩家有序效果和关联投射物、怪物技能、玩家 owned summon 与友方脚本 NPC 的共同战斗路径复用。原精确来源、reservation、身体半径资格、7014 来源、距离/actor/instance 屏障排序、HP/护盾/分流/根效果和发布边界不变。零方向下合法接触距离均为 0，不会把未覆盖原点的屏障或目标拉入射线。

## 源码与验证状态

既有 `WhipMechanismRepairTests.cs` 补入共享边界断言：原点半径 0、准确身体边界、紧邻外侧拒绝、禁止 width/range 圆形扩张、非法输入拒绝，以及非零矩形内/外、后方、超距离与接触距离。只登记源码，未运行测试。

产品与测试路径分别固定于 `work/tmp/remaining-linear-zero-origin-189-public-files.json`、`remaining-linear-zero-origin-189-test-files.json`，完整 SHA/字节数与 189 原件 SHA 固定于 `remaining-linear-zero-origin-189-source-stable.json`。定向尾空白检查通过。一次轻量复用检查在默认 UV cache 的 ACL 错误处退出，未实际执行检查器；原失败保留于 `remaining-linear-zero-origin-189-reuse.log`，由总负责人使用项目内缓存执行同批 selected reuse / database 检查。

本实现子批未构建、未操作 PG、未启停服务、未运行 native 或回归。编译、运行更新、原失败 189 对应 source/cast 的真实复测及不同公共消费者的集中验证仍待后续证据；源码断言和后续构建不能回填 189 的失败结果。
