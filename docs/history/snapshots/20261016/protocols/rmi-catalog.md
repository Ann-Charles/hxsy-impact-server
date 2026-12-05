# RMI 语义注解与完整标记表

当前注解绑定 Impact `18.0.1.58` 的 `game.bin`，SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
原注册映射为 `work/exports/18.0.1.58_21b311448cd9/rmi-function-map.json`，
SHA-256 `ddca9bbb72e143d8ae63eebdca81b0bf5c079d0629889d1a9d5374aa97b27c40`。
其 1140 项已映射到工厂；这只确认注册关系，不代表全部消息语义已恢复。
计数证据见 [RMI 注册计数](../../../research/impact/client-rmi-count.md)。

可提交注解位于 [rmi-semantics.18.0.1.58.json](../../../../protocols/rmi-semantics.18.0.1.58.json)，
截至2026-10-13，实读该 JSON 的 `annotations` 为 **179 项**，
1140项注册中其余 **961 项**尚无注解。按互斥消息子集统计：
**已接入待实机90、实机子集通过67、未接入983**；157项已有业务或实际发布路径。
未接入中18项已能按业务分类，965项业务待识别（含961无注解及4个用途未闭合项）。
最新全模块数量、未接入清单及口径见[10月13日汇总](../../../research/impact/rmi-migration-progress-20261013.md)，
工作台顶部三类统计和模块表按当前完整目录动态重算，点击数字可筛选对应消息。
仅解析、拒绝和codec-only不计业务接入；已有实机子集不代表全部字段或新增分支均已验收。

C25499/S41293/C80及S23181/S60647的正常菜单回选人及再次入场已按用户反馈验收，
C45423/S23117异常取消和战斗边界仍无逐项实机记录。
对应当前线格式与生命周期见[菜单退出协议](session-exit.18.0.1.58.md)。
后续计数以实际加载的版本绑定 JSON 为准。
`marked` 只表示已有独立注解，不能当作“全部字段确认”或“服务端已实现”。
历史 CSV、manifest 和分批台账按生成时输入冻结；其中96、100、114等注解计数
不因当前 JSON 增补而改写，也不代表当前注解总数。
原始映射、抓包、IDA 数据库及规范客户端资料库均不修改。

## 标记维度

| 字段 | 含义 |
| --- | --- |
| `wireStatus` | 当前样本的线格式确认程度：unknown / partial / confirmed |
| `semanticStatus` | 字段和业务消费者确认程度，独立于线格式 |
| `fields[].meaningStatus` | 单字段语义；未知字段保留 `Field<对象偏移>` 或 `OpaquePayload` |
| `implementation.codecImplemented` | 当前源码是否有对应编解码器，不代表完整业务 |
| `implementation.handling` | unimplemented / parsedOnly / rejectOnly / partial / implemented |
| `implementation.scope` | 实际处理边界，比如只接入单件 HP 持续恢复 |
| `implementation.localPolicies` | 显式本地策略；不能当作官服规则 |
| `clientValidation.status` | pending / packetObserved / confirmedSubset |
| `clientValidation.scope` | 日志或用户实机验证覆盖的具体范围 |

业务名称均为 `nameOrigin: analysis`，来自当前工程分析命名，并非恢复的客户端原始符号。
空白或未知的字段不因为本地编码写了零就获得业务名称。
`bodyOffset` 从消息 ID 后的正文起算，`objectOffset` 为当前样本读取器对象偏移。
结构包含条件字段或嵌套集合时以 `layout` 和协议文档为准，不能把偏移机械套到其他分支。

例如普通物品使用 C21783 已确认线格式，已接入资料库验证过的固定持续 HP 回复子集；
这不表示所有物品效果均已支持。
C5016 已部分接入 type57、零施法时间/零冷却、自用且控制参数为空/零的即时个人货币子链：
仅支持固定正数宏8006奖励，在同一 SQLite 事务内扣除完整请求数量并增加个人余额，
提交后发送 S17962/S30580。经验、熟练度、账号奖励、混合效果及type62/type104等家族
仍未接入，不能把成功子链写成全家族完成，也不能继续写成全拒绝。
数量选择、库存与余额界面的实机验证仍待完成，具体条件及证据见
[C5016即时个人货币子链](../../../implementation/items/item-batch-currency-chain-20261009.md)。
S17501/S28356 的 buff 线格式已确认，已接入有限时长HP回复buff及自身永久怒气档位51241～51244；
`Field58`/`Field60` 等仍为部分语义。已有同版本官服永久怒气图标观察，
本地药水图标/倒计时和怒气替档仍待实机验证，不能将报文观察提升为本地验收。
S219 已承担恢复数字和已资格普通战斗结果表现；绿色恢复数字不负责修改 HP，
实际 HP 更新仍走独立 S53742。
任务消息和通用技能消息即使已标记，也不代表任务流程或完整战斗已实现。

## 查询与输出

服务端只读加载可提交的注解，不依赖运行中的 IDA 或原始抓包：

```csharp
var catalog = RmiCatalog.Load("docs/protocols/rmi-semantics.18.0.1.58.json");
var message = catalog.Find(RmiChannel.Zone, 21783, RmiDirection.C2S);
var analysisName = message?.AnalysisName;
```

身份按协议层和注册序号保存；查找按协议层、消息号及可选方向执行。
World12767 与 Zone12767 是独立注册项，不能只按数字合并。
`Find` 返回 null 表示没有当前方向的注解，不能据此判断客户端没有该消息。
加载器校验版本、样本哈希、维度枚举、重复项、未知字段命名及证据路径。
生成完整 CSV 时另按原表逐项核验注册序号、实际 wire ID 和 factory RVA。

```powershell
uv run --frozen python scripts/dev/annotate_rmi_map.py --self-test
uv run --frozen python scripts/dev/annotate_rmi_map.py `
  --map work/exports/18.0.1.58_21b311448cd9/rmi-function-map.json `
  --catalog docs/protocols/rmi-semantics.18.0.1.58.json `
  --output work/exports/18.0.1.58_21b311448cd9/rmi-marked-20261008.csv
```

工具输出全部 1140 行原注册字段，并追加方向、分析名称、四类状态、字段注解、
本地策略与证据引用。未标记行明确保留 unknown，不填猜测的方向或业务名。
配套 `.manifest.json` 记录输入表、注解、输出 CSV 的 SHA-256 与行数。
以下是各阶段保留的历史导出，不作为当前 JSON 的完整标记表或实时支持计数：

2026-10-08时装阶段更新了4条既有消息的实现范围与证据，该阶段完整表为
`work/exports/18.0.1.58_21b311448cd9/rmi-marked-costumes-20261008.csv`及同名manifest，
仍为1140行、96项注解；旧buff阶段导出按当时注解保留，不覆盖。
B07在当时的100项注解上纠正S8941目标／来源顺序，分解结果flags和尾字段，并明确S36124+152的特殊模板边界。
该阶段完整表为`work/exports/18.0.1.58_21b311448cd9/rmi-marked-combat-b07-20261008.csv`
及同名manifest：1140行、100项注解、1040项未标记。该表不计作新增成功战斗或全面实机验证。
后续B24台账中的114项同样属于其生成时的冻结注解快照，见
[B24进度报告](../../../research/impact/rmi-migration-progress-20261009-b24.md)；
V15 Zone/Mission纳入范围按各报告当时的统计口径理解，不能将旧报告覆盖范围当作当前全量范围。
输出必须位于 `work/exports/`，已有文件拒绝覆盖；再次生成应使用新文件名。
终端仅输出数量和产物路径，不读取或打印账号、token、密钥与抓包明文。

## 后续维护

2026-10-10业务依赖交接：[全职业主武器共用契约](../../../implementation/combat/all-profession-main-weapon-combat-contracts-20261009.md)
覆盖21类当前武器family/mask/action、六轴及原始效果、强化节点、技能主手选择与基线原子保存。
这是C31053/C59811既有链路的业务依赖扩展，不新增RMI注册或完成数。
武器模块r5三组定向PASS；中间r6构建因技能模块`CandidatePlayerSkillElementDamage.cs:31`
的CS0675失败，由该负责人修复。随后r7必要编译0警告/0错误，仅重跑受影响的
`MainWeaponResourceTests`通过（旧starter适配器不得丢弃未消费效果）；
日志为`work/logs/20261009/all-weapon-combat-build-r7.log`与`all-weapon-combat-targeted-r7.log`。
r7不是重跑全部三组，且没有新增运行更新或实机结果。
模型时序/技能Runtime由技能战斗负责人收口，正式核心成长/cache由对应基础属性负责人承接，
效果消费由属性负责人负责；副武持久化与各职业真实战斗/实机仍单列待验。

同日补充[源核炮暴击伤害消费者](../../../implementation/items/equipment-baseline-strengthening-consumption-20261010.md)：
完整属性适配器已将76934/2043的5消费为暴击伤害百分点，重复重建不累加、损坏恢复核心；
旧无profile贡献接口仍保留该效果pending，2051/2121等宏也未消费。
属性负责人r5必要编译及两组定向验证通过，纯候选强制暴击对照204/194通过，
日志为`work/logs/20261009/equipment-baseline-build-r5.log`与`equipment-baseline-short-r5.log`。
这只补强属性消费者及普攻/技能依赖，不证明完整Runtime或实机结果；正式高等级成长仍待对应负责人，
kind7消耗提交与属性刷新分属两事务的缺口保持，不计作本批已修复。

同日分工确认：菜单退出、角色会话、场景退出与原World发送边界由
“角色会话与切换角色负责人”接管业务实现及定向验证；RMI负责人仅维护消息身份、
链路与进度汇总。该负责人最终编译0警告/0错误，原九组加四组暂停真实TCP加密写、
两阶段/重入及阻塞清理时并发同角色选择、时装预览、失败流与RMI目录定向验证均PASS；
原World gate已覆盖旧Zone清理/Release及S23181→S60647列表/完成整个序列。
证据manifest为`work/exports/18.0.1.58_21b311448cd9/session-exit-owner-validation-20261010/manifest.json`，
日志为`work/logs/20261009/session-exit-owner-tests-gate-final.log`。
工作台新增完整退出链路与六项消息分类，注解总数仍为121；
该模块最终定向验证时尚未部署；随后总负责人于2026-10-10部署相同DLL
`9e773ca3e09c5df5bce08f85e5d837bda2a0d719202d54ff032236a50cc8bd52`，PID41952，
四端口ready、stderr空，24业务表/schema11前后摘要一致。
运行证据`work/tmp/session-exit-runtime-20261010-001227/ready.json`，
stdout为`work/logs/20261010/local-server-001227-267.out.log`。
这份00:12启动记录只表示运行已更新，不覆盖原始clientVerified=false。
随后2026-10-10约00:26（Asia/Shanghai），用户在角色会话负责人聊天直接反馈“验收无问题”，
正常切换角色返回列表及再次入场子链登记confirmedSubset。
C25499/C80/S41293/S23181的正常链消费范围及S60647关联回选人子集据此更新；
C45423/S23117异常取消仍pending，不将用户汇总确认当作逐项战斗、并发或故障实测。
坐下、立即、频道、返回登录鉴权及完整迁移缺口保持，10秒/3秒仍为本地策略；
不提升其他技能/装备状态，原启动ready和最终定向manifest保持历史原件。
非class4正式核心、成长、profile/cache来源由“角色属性与成长负责人”协调承接。

新增注解先确认当前样本的注册身份，再引用对应协议文档和实现源码。
每个状态附具体范围；业务部分接入时保留 partial，不把单次成功提升为完整实机确认。
新客户端版本另建版本绑定注解，不能沿用当前 RVA。
读取器已知但业务未知的字段保留原始偏移；有消费者证据后再改名并补证据。
已映射工厂但未研究的消息继续留在完整表中为 unmarked。

`RmiCatalogTests` 覆盖跨协议层相同编号、方向过滤、四类状态分离、不可变集合、
版本及哈希绑定、重复项、数值枚举、路径和未知字段命名拒绝。
辅助工具自测覆盖完整行保留、跨层编号、工厂不匹配和样本不匹配。
