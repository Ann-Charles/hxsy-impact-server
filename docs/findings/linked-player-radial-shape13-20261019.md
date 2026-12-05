# 当前玩家关联放射子技能：shape13

首源码节点完成当前资料/客户端几何与消息链核准及公共服务端候选，首节点当时未编译/发布。后续已随[node070b](../history/deployments/remaining-professions-public-node070-20261019.md)构建发布；[074–077新批](../history/validation/remaining-shuriken-radial-and-proc-074-077-20261019.md)另核完整双五端点、真实能量/来源、右52790有效Miss和左41362正伤/HP分账。052/053原拒绝保留，不回填为成功；多目标、障碍、死亡、数值和图形边界仍待验。

## 样本和原件

远程端点始终为 `192.168.1.9:13336`，开始前 `uv run --frozen task ida:check` 成功；实际模块 `game.bin`、base `0x140000000`、完整 SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。本批未切端点、未重启监听器、未用 UI 或直接读 IDB。

原件目录：`work/exports/18.0.1.58_21b311448cd9/remaining-shape13-20261019/`。`remote-preflight.log`、`remote-health-001.json`、`remote-identity-001.json` 保留预检和身份。job011 的 py_eval 因局部索引异常失败，`single-presentation-radial-shape13-011.json` 原样保留；job012 更正函数局部读取后成功，不把这次查询脚本失败写成 MCP 超时。全部请求/返回/日志和只读资料导出哈希见 `work/tmp/remaining-shape13-mcp-evidence-files.json`。

规范库仍为 `work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`，先核 `source_tables/source_layouts/field_dictionary`，再按原 `client_key` 查询 `data_spell`。C_Spell 的源 SHA-256 为 `23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`；只读派生 `canonical-shape13-source.json` 保留来源、字段字典子集、五行原值及全类关联计数，未另立运行数据源。

全库 22 条 shape13；original53 指向该形状的当前父共有三行：52789、52791 指向 52790；59723 指向 59724。后者 kind6/NPC，不进入本次玩家子族。52790 当前 kind2、武器 mask8192、target4、action−1、selector0、distance35、extent3、original42=5、original43=10、original47空、48=360、49=15、50..53空，根52706、概率原值100、时长100t。当前两条玩家父为 `52790$1$0`。这些样本用于审计，不是成功白名单。

## 当前客户端确认的局部语义

| 位置 | 这次可确认的内容 | 原件 |
| --- | --- | --- |
| `14045C7C0` shape13 → `140486900` | 指定/命中位置为中心，施法者至中心方向归一化；零长度用面对方向。original42/vector+416 item0 传射线数 | `warning-impact-shape13-cases-003.json` |
| `14048A300` | original47/vector+456 item0 非零时，用总角度居中分配 N 个方向，首尾含端点 | `warning-ray-rotation-asm-004.json` |
| 同函数 | original47=0、original48非零时为完整圆周 `2πi/N`；original48=0 时为 270°扇形 `1.5πi/(N−1)−0.75π` | 同上及 `ray-constants-execution-context-005.json` |
| `1404D8380` / `1404D9950` | 调用方提供端点向量，复制后逐端点发送 event17；该路径并不凭 shape13 自动补造端点 | `execution-endpoint-constructor-009.json`、`execution-shape13-endpoints-009.json` |
| `140473880` action−1 shape13 | 逐传入 XY 端点生成 event129 的投射物表现，消费当前原15资源、17速度和41 extent，不启动另一套完整 actor cast | `single-presentation-radial-shape13-012.json` |
| S16863 reader `14113DC80` / `140318CD0` / bridge `140436E50` | 固定字段后两段 `u16 count + count × DWORD`；bridge 将 DWORD 作为 X/Y float bits 配对，并传给上述表现入口 | `action-message-vector-reader-014.json`、`coordinate-vector-reader-015.json`、`ordinary-action-coordinate-bridge-013.json` |
| S47988 bridge `1404371B0` | 对此表现入口提供空端点向量；不能直接复用现有无端点的 TriggeredProjectile 包来证明放射表现 | `trigger-message-bridge-013.json` |

original48 的 360 在该分支是“非零分布门”，不是另一个 360°角度参数。original42 不是伤害次数；original43 不映射为服务器伤害间隔；本批没有确认 original49 在该形状是寿命。原42/47/48/49 在全表的条件语义仍不统一，保留 ordinal 和现有 unverified 字典状态；没有据这次局部分支证据全表改名或升级 confirmed，也没有物理字段迁移。

## 公共实现及候选边界

`CandidateLinkedRadialSpell.Read` 同时验证玩家 kind2/18、target4、非零且一致的武器 mask、相同当前 C_Spell hash、父的完整 `$` 子链接、子 action−1/selector0、有限正根时长、当前伤害属性/非零系数、正范围/宽度/速度、非空投射资源、无嵌套链接/附加根及有限射线/分布参数。整组 `MaximumTriggers × RayCount` 需不超过公共64个在途 field预算。每个子根及其 Once/End/event/periodic 后代先走既有完整图资格，未知图不能等父伤害/资源提交后才失败。

父真实命中后，公共调度器在准确命中位置建立放射组；每组只有一个新的 child CastId，一次 Started 事件带完整 XY 端点。动作呈现复用 S16863，action=−1、skipCooldown=1，不重开完整 actor 动作、资源或冷却。当前 S16863 出口仅向准确施法者发布，未新增或宣称其他观察者的 AOI 图形显示。

每条射线复用公共方向飞行：以当前 visual speed 扫至 range，走准确来源 lease、存活/退休/预留门、同一线性障碍与有效目标、共同 effect proposal/HP/Buff/threat/C_Spell S8941 出口。飞行寿命由扫至距离上限收口，未使用 original49 作 TTL。服务器采用原41为完整矩形宽度、每个准确目标 incarnation 在整个 child cast 只消费一次子伤害预算；相交射线不会乘伤害。几何布局有当前客户端依据，但“视觉速度作为服务器飞行速度、线性宽度/障碍、整组去重和伤害预算”均是显式本地候选，不冒称官服战斗算法。只在真实提交成功后更新共用命中账本；暂缓/拒绝不消耗账本。

源码冻结：`work/tmp/remaining-shape13-server-files.json`（8个服务器文件）；定向测试源码：`work/tmp/remaining-shape13-test-files.json`（2个文件）。新增纯几何/codec 测试覆盖完整圆周、270°扇形、显式 spread 与旋转、非法方向/未知控制/NPC类别拒绝、S16863 两向量和原普通标量包兼容；没有写入真实身份或运行替代夹具。复用检查8文件 PASS、`git diff --check` 10文件 exit0，原日志 `remaining-shape13-reuse.log`、`remaining-shape13-diff-check.log`。本批未执行构建或测试。

## 最小真实复测

后续使用保留手里剑角色及其实际左右专精正登记：通过合法输入生成52791或52789，不借未登记源或强写 partyLearned。需分别核父接纳/动作/本体结果、52790 child CastId 和 S16863 两组各5个有限端点、真实 S8941 源/技能/目标与 HP闭合；后窗分身/旧DOT单列。单目标重叠射线不得重复消费；多方向/距离、障碍后目标、来源死亡/退休和准确 incarnation 变化需分别验证。当前仅源码/静态检查完成，端点图形、真实伤害、复杂资源及两队/三队 Boss 集中稳定性均未因此通过。
