# B17 补充：普通动作家族的精确下游与表现组件身份

> 2026-10-09 文档校正：本页静态资源与动态默认动作家族的缺口仍按原证据保留；后续[B18显式动作](../combat/ordinary-explicit-actions-b18-20261009.md)、[B18自动攻击](automatic-ordinary-combat-adaptation-b18-20261009.md)及[B26玩家动作回退](../../research/v15/v15-player-kfm-fallback-b26-20261009.md)已另有可用动作子集。不能因动态默认家族未闭合而否定所有显式动作，也不能把显式1020/1120等支持推广为全部动态家族已证明。库文件SHA限定本批补库快照。

日期：2026-10-09。独立只读补充 [B17 主报告](model-ordinary-action-family-b17-20261009.md)，不修改已冻结主报告/索引、生产、测试、规范库、运行服务或公共状态文档。

## 结论

本批沿主报告列出的三个精确入口继续读取，确认技能实际入口对普通 manager byte304 设置/清除的是 **`0x80`**，不是 family 的 `0x10`。actor `+40` 的真实创建者、派生虚表及直接 setup 槽也已闭合；该对象保存 NIF 对象，与 actor `+80` 的普通动作 manager 不同。事件内部 callback 仍有实际生产者缺口。**本批未得到 family `0x10` 的正向置位 writer**，普通 type5 的动态动作家族继续保持未知。

读取到这些具体边界后停止扩展，不扫描全部 FX、全部同偏移 writer 或另一动作家族。没有据构造清 0、state=3 清 0x10、普通模型 timeline 存在而指定永久默认 family；没有增加 alternative fallback 或开启自动近战。

## 当前样本与新阶段预检

当前 Impact `game.bin`，image base `0x140000000`，输入 SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。

新阶段再次执行 fresh `uv run --frozen task ida:check`，然后从同一显式 `13336` MCP 核对真实 module/base/full SHA，均匹配。所有查询使用 `task ida:read`；没有切换 IDB/端点、访问 MissionServer 或使用 V15结构替代当前字段。主 B17 已读的当前 README、layout、reference-policy 约束继续适用。

新原件目录：`work/exports/18.0.1.58_21b311448cd9/model-ordinary-action-family-followup-b17-20261009/`。本批不读取规范 SQLite，也不参与根代理的当前模型映射导入。

## 1. 实际技能入口：读取 family，写入另一状态位

主报告实际 Biology 虚槽 `+224 → 0x14045C5D0` 最后调用 `0x1404D8380`。本批完整读取后者 903 行：初次 decompile 仅 816/903，保留但排除；四个 `biology-skill-result-ingress-page-0/300/600/900.json` 覆盖所有行。

原件文件名 `biology-skill-result-ingress` 是定位名；完整函数实际上处理技能资料、目标、表现参数与动作起手，不证明它是普通结果入队 producer。

已确认的实际对象/位写入：

| 当前 VA / 条件 | 实际作用 |
| --- | --- |
| `0x1404D8402`，技能记录与模型 wrapper 有效后 | `actor.manager(+80).byte304 &= ~0x80` |
| `0x1404D84D6`，目标 a4 非自身且查到目标，目标真实虚类型 **等于 15** | 同一 manager byte304 `|= 0x80` |
| `0x1404D8F1B`，action=-1 或 manager DWORD120 的 `0x20000/0x200` 已设 | 调 manager 虚槽 `+232` 选技能动作；普通 manager 的该槽仍是 B16 完整 `0x140518190`，它**消费** `0x10` |
| `0x1404D8F2D / 0x1404D8F44`，输入 action=602/603 | 调对应 `+256/+264`；不能把这些特例当默认普通动作家族 |

`0x80` 与主 B17 完整 `0x1404E0660` 对 manager304 的 signed 高位 gate 相连；本批不把它命名为 NoAttack、family、服务器状态或未知 enum。这个函数另会写 **actor 自身 `+304` 的字符串**（`0x1404D9223` 等），不能将该字符串写入认作 manager byte304 的 flag writer。

之后 `0x1404D8FD5` 调 `0x1404E2C20` 继续动作表现，特殊技能也写 manager `+160/+320`。这些调用没有在本批全部展开；不声称完整技能链或完整 family writer 集合已闭合。

## 2. 事件内部 callback：消费者已读，生产关系仍缺

复用冻结主 B17 的事件身份 `0x1414C8758` 和完成方法 `0x14052A9B0`（完整 69 行），新增：

| 真实事件槽 / 新函数 | 完整行数 | 实际控制流 |
| --- | ---: | --- |
| `+24 → 0x14052CB30` | 17 | 事件 `+48..+56` 的内部对象 vector 非空且未消费时，逐个调用内部对象 `+8(object, manager)`；置事件 byte72；最后按 manager `+168 != -1` 判断活动 |
| `+32 → 0x14052ABB0` | 15 | 清 manager304 的 `0x01`，调用 owner `+232` 清理；若自己是当前活动事件再调自身 `+16` 完成；没有置 `0x10` |

完成方法 `0x14052A9B0` 同样可消费上述 vector；**以上都是实际 consumer**，没有由 vector 存在推定内部对象的类型或生产者。初始 producer `0x140473880` 将 vector 置空，后续实际填入者仍未闭合。

为核对从 `0x1404D8380` 明确可达的候选接口，本批完整读 `0x1404DAF60` 388 行，见 `skill-internal-callback-producer.json`。完整代码按目标/地点，构造当前表现命令 **9 或 17**，经 owner 虚槽 `+128` 进入主 B17 的实际 `0x1404E0660`。它没有直接填事件 `+48` 的 vector，也没有直接置 family `0x10`。**原件名中的 callback-producer 不构成生产关系证明**。

因此下次若研究内部 callback，应先找到该确切事件的 vector 填入者/具体虚表；不能把技能表现命令、事件完成与普通 S219 amount/cache 补成一条已确认生产链。

## 3. actor+40 的真实创建链

主 B17 连续 1118 行的 `0x1404E0660` 已给出精确创建分支：

```text
actor+40 == null
  → 0x14136C9E0(actor.model(+32).NiObject(+24))
  → operator new(0x88)
  → constructor 0x14136A870(newObject, actualNiObject)
  → returned object saved to actor+40
```

本批完整读取 factory `0x14136C9E0` 11 行、constructor `0x14136A870` 82 行：

- constructor 实际安装虚表 **`0x1415A2688`**，另有对象 `+8` 的独立子接口 `0x1415A2540`。
- 传入的实际 NiObject 保存在该组件 `+72`，增加引用计数。构造查精确 `L04` 节点，合适时放组件 `+64`；缺节点使用保存的 NiObject。
- 组件分配大小为 `0x88`，actor `+80` 普通 manager 仍是另一对象/虚表 `0x1414CD578`；不是因为两个对象曾使用同一调用参数就能互换字段。

主报告 `0x1404E0660` 创建后调用组件 `+152` 做 setup。新 `presentation-component-actual-gate-vslot.json` 按上述**真实已安装虚表**读取该槽为 `0x140114340`；完整 4 行的 `presentation-component-gate-method.json` 只执行：

```text
component.byte88 = suppliedBoolean
```

它不是 manager304 writer。其余命令 9/17 和其他表现操作调用该组件不同虚槽，完整派生运行效果仍未在本批全部还原。已闭合真实创建关系后不再枚举全部 FX 分支，也不把未读方法称为永远无 family 写入。

## 实施资格与停止边界

可用于诊断的当前事实增加了三个区分：manager304 `0x10` family、manager304 `0x80` 技能表现状态、组件 byte88 setup。均按真实 owner/vptr 分开，不依据偏移或 raw 文件名命名业务。默认 selector 两组、state3 清位、模型关联和实时 sequence gate 延续主 B17/B16 的确凿范围。

还缺：普通 manager `0x10` 的明确置位触发、实际事件 vector 的 producer/具体 callback，及动态模型实例的合法可播放条件。`0x1404E2C20` 是此次技能动作的精确后续接口；如果后续访问它，仍应先约束具体调用条件/对象，不用全部效果扩展扫描来宣称缺失 writer。

没有这一正向映射前，本批不能安全地让全部普通怪固定 first family，也不能让 missing `1220/1320` 回退到 `1020/1120`。保持现有动态资格 hold；当前普通多段伤害的服务端排期与直接结果通知证据不因此成为完整自动攻击资格。

## 完整性与冻结索引

新独立索引记录 **13 个新增 MCP 响应、12 个完整响应**：6 个完整函数、4 个连续函数页、1 个精确虚槽/构造 xref、1 个真实输入身份；另 1 个初次部分函数明确排除。连续页完整覆盖 `0x1404D8380` 的 903 行，另记录 8 个主 B17 复用原件/索引。

新索引 SHA-256：`d4077022266bed2a5e8441d86d4837158bb0a39b5f5fb3630e84757754e3a98d`。
构建时核对已冻结主索引仍为 `24a590f80a75c76555aee8adf011051f399707bdaa04954c9b4cedec1c23a421`，没有覆盖。

本批没有生产/测试/DB/运行变更，没有运行全量 check、部署或实机验收。这里的“完整”表示保存函数/窗口的实际覆盖，不表示每条动态下游的全部业务语义都已证明。
