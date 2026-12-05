# 当前普通动作家族：具体 manager 写入口与实时事件链

> 2026-10-09 文档校正：本页静态资源与动态默认动作家族的缺口仍按原证据保留；后续[B18显式动作](../combat/ordinary-explicit-actions-b18-20261009.md)、[B18自动攻击](automatic-ordinary-combat-adaptation-b18-20261009.md)及[B26玩家动作回退](../../research/v15/v15-player-kfm-fallback-b26-20261009.md)已另有可用动作子集。不能因动态默认家族未闭合而否定所有显式动作，也不能把显式1020/1120等支持推广为全部动态家族已证明。库文件SHA限定本批补库快照。

日期：2026-10-09，B17。本批只读当前 Impact 客户端的实际对象链，不修改生产、测试、协议、规范库、运行服务或公共进度文档。

## 结果与边界

普通 Biology 的 manager 实际虚表仍是 `0x1414CD578`。本批完整读取三个具体 byte `+304` MOV 写入口、该 manager 的实时/队列虚槽、两种实际排队事件的初始化方法，以及它们调用的 Biology 虚槽。已读写入口只改变 `0x04/0x02/0x01`；公共 reset 明确保留 `0x10`。**本批没有闭合 `0x10` 的置位 writer 或业务触发**。这是所列具体函数的读取结果，不证明 writer 不存在，也不把构造清零提升为普通怪全生命期固定使用 `1020/1120`。

[B16](model-ordinary-action-family-b16-20261009.md) 已确认选中 8 个 KFM 的真实 NIF 字段与 Motion 键。本批不重复提取资源或导入映射；B17 的规范资料导入另由根代理负责。静态模型关联、普通动作家族选择、实时实例能否播放三个条件分别保留证据；不采用另一家族缺项回退，也不开放自动攻击。

## 样本与访问

- 当前 Impact `game.bin`，image base `0x140000000`。
- 输入 SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- 分析前重读当前 README、layout、server-reference-policy、B16 与当前普通攻击表现报告；fresh `uv run --frozen task ida:check` 成功，随后 `input-identity.json` 实际核对模块、完整 hash 与基址。
- 全部新增查询仅通过指定 `http://127.0.0.1:13336/mcp` 的 `task ida:read`，没有更换端点、读取/切换 IDB 或访问 MissionServer。
- 新原件目录：`work/exports/18.0.1.58_21b311448cd9/model-ordinary-action-family-b17-20261009/`。
- 本批没有打开或查询规范 SQLite；根代理正在维护当前模型关联资料，因此不把 B16 的旧数据库整体 hash 声称为 B17 导入后的 hash。

以下地址只适用于这个当前样本。没有使用 V15 地址或结构作为当前 writer 证据。

## 1. 普通 manager 身份与实际写入口

复用当前完整构造 `0x140459D80 → 0x140517E80 → 0x14046FCB0`：普通 Biology `+80` 保存 manager，派生类安装 `0x1414CD578`，基类在 `0x14046FE2E` 把 DWORD `+304` 写 0。默认普通动作虚槽 `+184 = 0x140517FB0` 读取同一个 manager byte `+304 & 0x10`，由 `rand() & 3` 在两组当前 DWORD 数组中选择：

```text
mask0x10 == 0: [1020, 1020, 1120, 1020] at 0x14172CF00
mask0x10 != 0: [1220, 1220, 1320, 1220] at 0x14172CF10
```

新完整读取以前 bounded locator 给出的三个具体 MOV 写入口，沿实际调用者和普通 manager 虚表核对身份：

| 当前函数 / 新 raw | 完整行数 | 对同一 byte304 的实际作用 |
| --- | ---: | --- |
| `0x140471280`，`manager-death-state-byte-writer.json` | 26 | 原 mask `0x04` 未设时置 `0x04`，清动作队列，选死亡表现动作；没有置 `0x10` |
| `0x140471E20`，`manager-transition-byte-writer.json` | 167 | 普通 manager 虚槽 `+48`，接收新 DWORD 状态 flags；死亡转换中置/清 byte304 的 `0x04`；没有置 `0x10` |
| `0x1404732C0`，`manager-small-byte-writer.json` | 65 | 普通虚槽 `+24`，清 `0x02`，有临时运动量时再清 `0x01`；推进事件并调用事件 `Init`；没有置 `0x10` |
| `0x140476630`，`manager-base-live-update.json` | 58 | **实际为公共 reset / 虚槽 `+8`**。在 `0x140476713` 执行 `byte304 &= 0xF0`，随后清 `0x40`，所以保留原有 `0x10`；原件文件名不代表它是 live update |

`concrete-manager-writer-callers.json` 仅记录上述精确入口的 xref，包括实际普通 manager 的 `+24/+48` 槽；不会把其他派生类共享的函数指针等同于普通 Biology 业务。

另一个 B16 保留的非栈同偏移候选 `0x1404523C0` 本批完整 57 行读取，见 `retained-generic-byte-writer.json`。它初始化不同虚表对象的连续字符串存储，`+304` 的清零伴随 `+320` 长度、`+328=15` capacity；**这不是普通 ActionManager 的 family writer**。不因地址邻近或偏移相同就接入。

## 2. 普通实时虚槽与选择器

实际 `0x1414CD578` 的以下槽完整读取：

| 槽 / 函数 | 完整行数 | 已确认内容 |
| --- | ---: | --- |
| `+16 → 0x1405184E0` | 78 | 普通 manager 的 live 方法；先调公共 `0x140476D60`，随后死亡位、当前动作、时间/随机 idle 动作分支；没有置 `0x10` |
| `+72 → 0x140518230` | 27 | 按 owner 条件、模板 byte、模型忙闲和模式挑选 idle 类动作；没有置 `0x10` |
| `+32 → 0x140518700` | 16 | 按 manager DWORD120 的 `0x100000` 或 byte446，写模型 wrapper `+52`，并非修改 family byte |
| `+112/+120/+128/+136 → 0x140518000` | 21 | 若 family `0x10` 已设返回 `102`，其余状态可返回 `101/3001`；是 consumer |
| `+224 → 0x140518210` | 9 | family `0x10` 已设返回 `321`，否则 `311`；是 consumer |
| `+280/+288 → 0x140471D00/0x140471D90` | 各 24 | 检查登记动作 mask、临时模式和 **byte305** 的 `0x10`，使用对应动作虚槽；这里的 byte305 不能替换 byte304 family bit |

`biology-state-live-selector-callers.json` 包含 `0x140518000/518210` 的完整短函数汇编及精确 xref。`0x140518700` 的本批 raw 是已有 B16 完整函数的重复复核，不构成新的模型关联来源。

## 3. 从 live 进入实际队列事件

`0x140476D60` 新完整 131 行，见 `manager-common-live-queue.json`：

```text
ordinary live +16
  → 0x140476D60
  → wrapper exists; update current sequence and manager work
  → active event absent: choose event from recorded queues
  → event.vtable+8(event, manager)        // actual Init
  → event.vtable+24(event, manager)       // actual Update predicate
  → if predicate false: event.vtable+16, destroy, clear active
```

积压事件的跳过分支会用虚槽 `+32`，与正常完成虚槽 `+16` 不同；这延续 [当前普通攻击表现](../combat/melee-action-presentation-20261009.md) 已记录的 amount/cache 边界。此函数直接只清 byte304 的 `0x01/0x08`，没有置 family `0x10`。

本批又完整读取实际技能事件生产入口 `0x140473880`。初次 `decompile` 仅返回 809/1699 行，留存但不用于完整语义；`manager-action-event-ingress-page-0/350/700/1050/1400.json` 五页实际覆盖全部 1699 行。入口最后构造两种明确事件对象，再调 `0x140473510` 排队：

| 事件虚表 | 实际初始化 / 已读范围 | 结论 |
| --- | --- | --- |
| `0x1414C8758`，104 字节对象 | `+8 → 0x14052BFF0`，13 行 | 先清传入 manager byte304 `0x01`，再经事件 owner 虚槽 `+224` 调技能业务；没有直接置 `0x10` |
| `0x1414C8720`，24 字节对象 | `+8 → 0x14052C040`，31 行 | 先清 manager `0x01`，经 owner `+232` 取消/清理动作状态；特定 owner 虚类型 15/275 有自身业务；没有直接置 `0x10` |

`queued-event-concrete-vslots.json` 是这两个**实际分配对象**的六个虚槽值；没有枚举全部模块事件。`0x140473510` 完整 60 行，处理已有事件类型和队列插入，没有 family 写入。`0x14052A9B0`（69 行）是第一种事件的结束方法，可调用其内部结果对象 `+8`，或登记技能状态；这批没有把内部结果 callback 全部还原。`0x14052AC20`（4 行）仅转调小事件自己的 `+8`。

这些技能事件的 producer 不等于普通 S219 的命令 producer。完整读取它们是为了核对实际 manager callback 入口，不能将其参数或完成时机移植成普通攻击结果。

## 4. 实际 Biology owner 虚槽与 state=3

在已确认 Biology 虚表 `0x1414C7AE8` 上，新查询实际值：

```text
owner +128 → 0x1404E0660
owner +224 → 0x14045C5D0
owner +232 → 0x1404E0360
owner +336 → 0x1403ED870
```

- `0x14045C5D0` 完整 103 行：清理旧 owner 业务记录，按技能资料检查，然后转 `0x1404D8380`；没有直接给 manager byte304 置 `0x10`。`0x1404D8380` 本批未完整展开，仍是精确后续接口。
- `0x1404E0360` 完整 21 行：销毁旧缓存、校验动作 ID、清动作状态、通知 actor `+40` 的表现组件，重置相应缓存；没有 family 写入。它也在 B12 原件中已有完整读取；不能因本批原件叫 `actor-stop-event-dispatch` 就认定为服务器 Stop RMI。
- `0x1404E0660` 的第一次 decompile 只有 797/1118 行；`biology-render-event-dispatch-page-0/300/600/900.json` 四页覆盖全部 1118 行。它读取 manager byte304 的 signed 高位（`0x80`），并按具体表现命令分派 actor `+40` 的不同虚槽；没有直接写 family `0x10`。`+40` 的动态派生实现未在本批全部闭合，因此不声称这条下游永远不修改 family。
- `0x1403ED870` 完整 22 行：比较/更新 actor float `+600`，差异达到 `0.02` 或强制参数为 true 时通知实际模型虚槽 `+56`。这是已确认的 float setter；不能仅因为 state 消息也调用 `+336` 就把它命名为 enum state setter，或说它设置 family。

B16 的 `0x14045F120` 在 state=3 时仍有确凿清 `0x10` 分支。新 `biology-state-vslot-and-knock-callers.json` 对 `0x14047C360` 实际引用的精确 `KNOCK` literal 查 xref，结果只给该 helper 的那一个静态引用。这个查询只覆盖该 literal，不证明其他字符串、动态事件或 family writer 不存在。节点隐藏与 flag 清理已确认，完整业务 enum 仍未知。

## 5. 不把其他 actor / manager 当成普通怪或玩家

依据 B16 base-manager 的精确 caller，新完整读取：

| 实际构造函数 | 完整行数 | 实际对象关系 |
| --- | ---: | --- |
| `0x1404968E0` | 52 | actor 构造，安装最终 actor 虚表 `0x1414C9790`；actor `+80` 装 manager `0x1414C9A58` |
| `0x140496A20` | 48 | actor 构造，actor 虚表 `0x1414C9520`；`+80` 也装 `0x1414C9A58` |
| `0x140504A60` | 34 | actor 构造，actor 虚表 `0x1414CCDC0`；`+80` 也装 `0x1414C9A58` |
| `0x140523570` | 35 | 另一个派生 manager，实际虚表 `0x1414CDCA0`，含多个内部控制对象；调用共同基类不证明普通 family 相同 |

`0x1405233B0` 完整 86 行给出一种确切调用 `0x1404968E0` 的生产关系，但没有把该 actor 命名为真实玩家或普通 Biology。共享 base 构造、相同 `+80/+304` 或某些共享函数指针都不足以建立业务等价。

历史文件名中的 `player-action-manager-vtable` 本身也不能替代实际玩家 ctor→`+80` 的生产绑定链。本批没有通过一个已确认的玩家 writer 反推普通怪 family，也没有把仅截断读取过的玩家构造补成完整证明。

## 可实现结论与精确后续缺口

可直接使用的当前事实是：普通 manager 对象身份、两组 selector 的精确动作 ID、已设置位的 state=3 清理、模型实际路径和具体 loaded-sequence gate。它们可完善诊断；本批没有提供把普通 type5 自动指定 family 的新条件。

继续研究须先沿一个具体对象/调用入口，优先：

1. `0x14045C5D0 → 0x1404D8380` 的实际 owner 业务完成路径，或 `0x14052A9B0` 的实际内部 callback producer/派生虚表，寻找对同一普通 manager 的明确 mask `0x10` 写入。
2. `0x1404E0660` 所调用 actor `+40` 表现组件的**实际创建者与派生虚表**。不能根据虚槽编号或 `KNOCK` 名字扩展扫描为全部表现分支。
3. 如果从真实玩家 writer 取得正向入口，先闭合该 writer 的具体 manager 对象和 mask，再确认普通 `0x1414CD578` 是否可达。不同 manager 不能共享推定结果。
4. 模型表和 Motion hit/end 存在后，仍须满足 `0x140457A80` 等已读 live gate。不要把“时间轴资料完整”转换成“实例此刻可播放”。

没有精确置位证据前，普通 family 保持未知，不造默认家族或替代动作 fallback。生成、巡逻、返程、死亡清理等已接入模块不因本批资料研究而放开其他资格。

## 原件完整性

`evidence-index.json` 仅依据实际保存的 jobs/raw 构建：46 个新增 MCP 响应，44 个完整响应，其中 26 个完整函数响应、9 个连续函数页、7 个精确 locator、1 个精确 xref/短选择器完整汇编、1 个实际端点身份；另 2 个初次部分函数明确排除。26 是完整响应数，包含两处已有函数的重复复核，不声称 26 个此前未读函数。

两组连续页的完整覆盖为 `0x140473880` 1699 行与 `0x1404E0660` 1118 行，共 2817 行。14 个复用原件/索引记录各自 SHA；没有全模块扫描或全体 writer 缺失证明。

索引 SHA-256：`24a590f80a75c76555aee8adf011051f399707bdaa04954c9b4cedec1c23a421`。本批未运行全量测试、服务部署或实机游戏，也未修改任何代码和数据库。
