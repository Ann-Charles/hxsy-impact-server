# 当前普通结果资源与起手责任：B17

> 2026-10-09 文档校正：S8941结果mask0x04的当前语义缺口仍保留；它不同于[B28](combat-live-fixes-b28-20261009.md)已接S63709死亡状态同步，不因另一路死亡通知已实现就给结果位补造含义。后续动作/攻击提交见[B18显式动作](ordinary-explicit-actions-b18-20261009.md)、[B18自动攻击](../scene/automatic-ordinary-combat-adaptation-b18-20261009.md)及[B26玩家动作回退](../../research/v15/v15-player-kfm-fallback-b26-20261009.md)。

日期：2026-10-09。**S45144 的 Field40 已确认查询当前 Enchant 定义容器；S219 普通起手的正常结束与强制表现责任已确认分离。** 当前布局和消费者可以直接复用；普通命中/暴击/闪躲的服务端 flags 生产算法、普通 amount 的服务端资格仍按独立 V15 候选处理。本批不修改生产代码、协议语义、RMI 归档、规范资料库，也没有启动游戏或重启服务。

## 样本、方法与来源

Impact 18.0.1.58，实际模块 `game.bin`，image base `0x140000000`，完整 SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。

开始前阅读 README、layout、参考政策、[B16 当前缓存](ordinary-attack-result-cache-b16-20261009.md)、[起手/模型命中](melee-action-presentation-20261009.md)与[普通技能结果](../../snapshots/20261016/protocols/ordinary-skill-results.md)。默认 `uv run --frozen task ida:check` 通过，再用独立 `task ida:read` job 经 13336 MCP 核实实际模块、基址与完整输入哈希。只沿已确认的 singleton、构造器、真实虚槽、成员容器与普通命令生命周期分析，未重新扫描 RMI 全表。

新证据目录：`work/exports/18.0.1.58_21b311448cd9/ordinary-result-resources-b17-20261009/`。
`evidence-index.json` 与 `manifest.json` 记录具体原始响应、复用路径、函数地址、失败查询排除项与 SHA-256。大函数只保存针对明确缺口的索引/窗口，不称全文读取。1042 行 Enchant parser 复用同哈希旧 MCP 原件，未重复整段提取。

规范 SQLite 库 `work/runtime/sqlite/impact_client_18_0_1_58.db` 前后 SHA-256 都是
`9908f98271133d27f19449c094d03af662a6610029b0166e162b80caf4c0e949`。资料只查询元数据、字典、小范围 key51245 前缀及主键聚合，不复制全表作为运行数据源。

## Field40 的真实容器是 Enchant

B16 已确认 cache producer `0x1404D4670` 在 raw flags 未设 `0x80000000` 时执行：
若 Field40 signed32 <= -1000 则以 32 位原始取负结果作 lookup key，否则用原值；调用
`qword_141F5F388.virtual864(key)`。本批闭合它的实际类型，未从 getter 序号猜名称。

| 实际链 | 当前证据 |
| --- | --- |
| singleton 创建 `0x1411D3A80` | 分配 0x3E18 字节，调用 `0x1411AA380`，`0x1411D3ADC` 保存到 `qword_141F5F388` |
| 实际 manager vptr | ctor `0x1411AA3E3/0x1411AA3EA` 写入 `0x1415952E8` |
| vslot +864 | 槽地址 `0x141595648`，函数 `0x1411DA420`，完整 26 行 |
| 成员 holder | manager+1528 (0x5F8)，构造 `0x1411A8AB0`，最终 vptr `0x141592798` |
| holder RB tree/default | holder+56/+72，对应 manager+1584/+1600 |
| 实际初始化 | manager slot+2392 → `0x1411D81E0`；`0x1411D8623` 与 `0x1411D8676` 对同一个 holder 调用 `0x14121CFB0` |
| 首次文件 | 位取反文件名常量解得 `.\\data\\db\\C_Enchant.ini`，r9b=0 |
| 第二次文件 | 同样解得 `.\\data\\db\\C_ItemMallEnchant.ini`，r9b=1 |
| row callback | `0x14121CFB0` 登记 `0x14121AFC0` 后调用 `0x14121A060` |
| 当前版本检查 | `0x141202280` 当前 V.3；`0x1411E5F60` 检查另一个头版本与之相等 |

文件名不仅来自字符串检索：原常量、反码字节、真实成员 `lea rcx,[rsi+5F8h]` 与实际 callsite 同时归档。holder 有真实构造器/vptr/loader，未用相邻泛型容器或无效 RTTI 指针代替。Field40 因此是 **当前 Enchant lookup 输入的原始 signed32**，不是 SkillID、单次 amount、动作编号或 wire sequence。

## 原始主键与缺失默认返回

同样本 `0x14121AFC0` 的原件
`work/exports/18.0.1.58_21b311448cd9/item-use-data-enchant-parser-full.json`
完整 SHA-256 `4b132a68eaff5e43494b1c42fe88b62fc416cbfecdf76f400c541284afc6b823`：
第一列通过 `0x1411E5680` 读取为 record+0 的 int32，写给输出 key；这是原始 client key，不能用 SQLite 自增 id。generic loader `0x14121A060` 分配 0x200 字节 record，调用 parser 后把 key 写 node+32、record 指针写 node+40。

`0x1411DA420` 使用 signed32 比较搜索 manager+1584 树；命中返回 node+40。缺失时直接返回 manager+1600 的槽位。
holder ctor `0x1411A8B24` 明确写 holder+72=0；clear `0x1411C7EB0` 完整 60 行释放并清零此槽位。已核实的专用 loader/wrapper 没有直接写 holder+72；本轮没有对全程序所有间接写进行证明，因此结论是**缺失返回 fallback 槽、构造时该槽为 null**，不称为已经构造的零号默认 Enchant，也不以非 null 返回证明 key 存在。

两个文件装入同一树。重复 key 分支 `0x14121A060` 第325–342行记录 `DB Map ID Duplicate`，析构/释放后读记录，不覆盖先插入项。当前聚合实际没有跨来源重复；若未来资料存在重叠，业务查询需保留当前先装 C_Enchant 的 precedence 与来源诊断。

| 当前 canonical 来源 | 布局/记录 | 资料 SHA-256 |
| --- | --- | --- |
| source42 C_Enchant.ini | V.3 / 63列 / 68061记录 | a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4 |
| source74 C_ItemMallEnchant.ini | V.3 / 63列 / 4025记录 | 6fa01074acda2ecbfdf741b365c498b87b36eebd3d10fe4de4e437ce3b59c280 |

`canonical-enchant-key-aggregate.json`：两库合计 72086 个互不重叠的 signed32 正主键；前者范围451..167810，后者63001..67419；无非正/超 signed32/非法格式项。实际 loader 的宽松字符串转换与服务端严格 key 格式验证不是相同容错策略，这份聚合只描述当前资料。

安全样例51245确实存在于 C_Enchant source_row15981，原列2为 `E10372`，原列7与当前翻译名为“狂怒霸气LV4”。B16 的八条官服 S45144、Field40=51245因此有当前 Enchant 资料归属；这不能把八条 tick 改称八次普通攻击，也没有证明该效果的服务端算法。运行实现继续通过 hash-checked ClientResourceCatalog 按原始 key 查规范库，不读取本批聚合 JSON 作为定义来源。

## 普通 S219 起手、正常结束与 Force

复用当前真实起手链：
`141136600(reader) → 14116C580(dispatch) → 1404235E0(bridge) → 1404736B0(command)`。
40字节命令、真实 vptr `1414C8678`：
+8 source pointer、+16 target ID、+20 amount、+24 flags、+28 action、+32=-1；
wire flags/action 由 u16 原始位 signed16 扩展。本批不改其 body18 格式。

| 真实调用路径 | amount / flags / 生命周期责任 |
| --- | --- |
| vslot+8 Start `14052B790`，完整137行 | 没有读取 amount+20；动作/朝向/目标关系；flags &0x40 决定传给 `140471710` 的选项 |
| vslot+24 `14052C980` | manager+168 != -1 表示命令仍活动 |
| pump `140476D60` 正常结束 | `14047703D` 的 +24=false 后，`140477051` 调 +16；该普通命令 +16 是 no-op，再析构 |
| pump 待执行队列 >4 | `140476E41` 对丢弃项调 +32 Force，再析构；没有正常 Start |
| pump 优先队列冲突 | `140476F31` 清普通待执行队列时调 +32，再析构 |
| clear `140470B20` | active command 开头只析构；两个待执行队列 `140470BB1/140470C41` 调 +32 后析构 |
| vslot+32 Force `14052AB00`，完整37行 | command+20 amount 与 +24 flags 原样填本地 result；调 `1404D3C40` 反应与 `1404E1DD0` 显示，没有目标 HP 写入 |

因此“普通动画结束后自动把起手 amount 放入 hit 缓存”不成立于已确认的此命令链。Force 的原件名 `melee-action-command-finish.json` 仅是早期定位名称；正常完成不能按文件名改成 Force。S45144 是另一条目标属性增量与 cache 生产链，不能为了填普通起手缺口随意造 Field40=0 或默认 flags=0。

action 非 FFFF 才进入普通命令。bridge 的 actionFFFF 分支绕过 Start；虽然 `140471710` 有 action=-1 的默认动作选择，不能从这一内部 fallback 推出 wireFFFF等同普通默认起手。普通 manager `1414CD578` 的真实 +184 getter `140517FB0` 从两组四项数组随机选择，模型验证/资源资格仍须明确；不统一硬编码1020。

## 当前 FFFF 直接结果的消费者语义子集

这项基于实际代码路径，不使用 FFFF 自指跳跃包作普通证据。bridge `1404235E0` 的直接结果进入 `1404DD950(target, sourceID, amount, flags, Field48)`；它把 flags 原样填本地 result+8，amount 填+4、key=0。函数本身249行，本轮只读参数填充/flags/callee窗口。

`1404DD950` 第191行调用 `1404E1DD0` → `1404DD490` 数字表现；第196行在 own/source等资格下调用 `1404D3C40` 反应。还按 bit2、model状态、manager flags 选择反应动画。该直接结果不经普通 Start 命令，不作为 HP 权威提交。

在 **amount 非负且调用已进入数字 helper** 时：

| raw flags | 当前已确认表现 | 业务资格边界 |
| --- | --- | --- |
| 1 | bit1 普通数字，style0；方向参数选红/白 | 可以命名普通数字表现；不能证明所有普通攻击的生产 flags 固定1 |
| 3 | 优先命中 0x102，黄色 style1/8；反应 helper bit2 选另一资源/声音 | 与 V15 暴击语义可作为候选对应；当前生产算法未证明 |
| 5 | 数字 helper 仍走普通 bit1 分支 | 本轮未闭合当前 bit4 死亡语义，不把5直接命名“普通死亡” |
| 8 | 0x808分支 style2；`1404E2970` bit8 返回单独反应资源 | 与 V15 miss 可作为候选对应；当前所有组合/生产规则未证明 |

`1404E2970` 已完整105行：bit0x10/0x80先行特例、bit8独立返回、bit2另一反应/声音，再受模型、actor类型与显示条件约束；这不是服务端命中率函数。负 amount、0x200、0x10、0x400、0x800等组合的优先级仍见[已核当前结果表现](../../snapshots/20261016/protocols/ordinary-skill-results.md)，不能用此表替代全部组合逻辑。没有把“当前读到的颜色/style”升级为当前服务端暴击/闪躲算法。

## 可实现边界与剩余依赖

已确认当前输入：S219 起手/直接结果的来源目标、signed amount、flags/action/尾字段布局；S45144 向量属性增量/cache、显式 raw flags 转换；Field40 到当前 Enchant 主键的来源链。S45144 raw flags `0x80000000` 跳过该 lookup 是已有当前分支，但不能为绕开未知资源擅自把它设为默认普通 flags。

V15 普通流程独立见[旧端 B17 普通通知](../../research/v15/v15-ordinary-attack-notification-reconstruction-b17-20261009.md)：旧 AI 起手通知与到期 HP/本 cut 直接结果是不同责任，普通支路无需效果向量 Field40；旧效果报告的 body20+4N 相似性只是跨版本候选，不能替代当前 S45144 的 ID、布局或 flags 证据。

依据参考政策，可以在当前明确布局上接 V15 普通起手/切片/绝对HP/直接结果的候选模块，显式标明生产 flags 和最终公式为 V15候选。需要继续验证的精确边界是当前 bit4 死亡表现、普通合法动作及模型切片、最终伤害/命中与目标快照，以及旧候选 flags 在当前实机的组合表现；不是继续无界扫描所有 Enchant effect 或 RMI。

本批没有开启自动攻击/扣血，没有修改 B16 codec、semantics、comparison-v7、运行程序或数据库。S45144 codec count1..32767 与 GameConnection 单帧 u16 长度约束的区别保持 B16 已记录结论；资源主键确认不会扩大 codec 可发送帧上限。

## 完整性和排除项

`enchant-default-finalizer-and-duplicate-key-policy.json` 的 py_eval因“函数应小于120行”的有界断言失败：实际 `1411E49B0` 为588行，stdout为空、stderr为AssertionError；read_batch退出0不代表有效证据。该原件保留并在 manifest 中明确 excluded。随后只补索引与精确 duplicate 窗口。`1411E49B0` 实际是 translation 后处理，不能按 early job 名“defaultFinisher”说它构造 fallback对象。

本批 MCP 输出有效项逐个检查完整 stdout JSON 和空 stderr；复用 healing 原件的 stdout 含身份行后接 JSON，按既有格式独立解析，没有冒充本次新查询。规范库前后完整哈希一致。本批只读研究与文件完整性验证；没有运行生产全套 check 或服务端测试。
