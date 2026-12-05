# 敌对鼠标与技能失败 UI：B28 当前客户端核验

日期：2026-10-09。状态：当前鼠标分类消费链、技能失败 UI 54 消费链已确认；
18:05 实机普通箭头的具体阻断分支尚未确认。本文没有通过改出生 flags 假定问题已解决。

样本为 Impact `18.0.1.58` 的 `game.bin`，SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
镜像基址 `0x140000000`，下文为该样本 VA，RVA 为 VA 减基址。
端口 13336 的 IDA MCP 连接、模块、输入哈希检查通过；未使用 V15 证明当前字段。

## 当次两个目标的资料与出生包

只读现行资料库 SHA-256：
`badc1511ad4c423ff57c6a68773c910ca254ed78c34ac3d52c0159ae1c9093a1`，
资源索引 SHA-256：
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
通过现有 `ClientSceneCatalog` / `ClientResourceCatalog`，使用地图 2、实际活动策略及
生产场景编译器重建启动时 275 个 actor 的分配：

| 日志目标 | 重建 placement client ID | Biology client ID | 名称 | 原列 10 | 原列 11 | 静态原列 12 |
| --- | --- | --- | --- | --- | --- | --- |
| `C0000032` | 60 | 40323 | 跳跳兔 | 空 | 5 | 0 |
| `C0000034` | 62 | 40324 | 捣蛋跳跳兔 | 空 | 5 | 0 |

两者当前 HP / MaxHP 都为 140。现行 `LocalSceneInteraction` 得到 type 5、
关系 DWORD `0x80000003`；现行 `SceneEntityPackets.Spawn` 序列化完整 91 字节，
可选字段 mask `0x93`，包含 HP、type、关系 DWORD。未复制自增 `biology.id`。
`C_Biology.ini` 资源 SHA-256：
`10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450`；
`S002.ini`：`7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40`。

重建不是实际发送载荷的抓包证据：B27 日志未记录每个发送 actor 的 Biology 和关系字段，
运行中活动策略变化也可能改变 actor 分配。本次读取的活动策略为关闭时窗的本地策略，
SHA-256 `f5eebf8bdb780ddf5f9c7c27ab9ebf0ab0e4b9b046bfe28009ca5644668efec0`。

## 当前客户端怎样选择鼠标

`GameControl 140317860` 进行射线选取，`1403175D0` 根据客户端实体映射取得实际 actor ID，
保存到 GameControl DWORD `+80`。这里使用完整 unsigned actor ID，不以其低字节定位布置。

`140317BE3` 的 UI 命中判断 `14054CAD0` 为假，或存在 GameControl `+160` 临时策略时，
非零 actor ID 交给鼠标管理器虚槽 `+24`。管理器 `14054FD20` 按策略遍历，
普通策略虚槽 `+16` 为 `14054E310`。UI 命中判断为真时执行另一虚槽，不进入普通敌对分类。
`14054C9F0` 的附加判定是原生窗口类 `Windows.UI.Core.CoreWindow`，
`14054CAD0` 另调用 CEGUI 的鼠标位置命中查找；不能直接把它解释为技能 pending 标志。

普通 Biology 的鼠标分类链为：

1. `1403E21D0` 按完整 actor ID 查实体。普通怪物 native type 为 19，普通 NPC 为 51。
2. 虚槽 `+552 = 14045DEE0` 读取 actor byte `+1046`；非零会阻止该分类。
3. 普通无所有者的虚槽 `+392 = 14045DF10` 读取 actor byte `+949 == 1`。
4. 攻击目标分支还要求静态 Biology QWORD `+160 & 0x100000400 == 0`。
5. 一般攻击目标选择 cursor ID 3；静态 Biology DWORD `+168 == 3` 时选择 ID 9。
   非攻击分支按静态 `+168` 的交互类别选择其他光标或普通箭头。

`+168` 为当前 `C_Biology` 原列 10，原列 11 则为定义 `+208` → 出生 packet `+100` →
actor 数据 `+64`。这两个源列不可混用。静态 QWORD `+160` 为原列 12，
也不可复制成 packet `+116` 的运行关系。

出生桥 `140425CE0` 的普通怪物分支调用 `14045FB30(actor, packet116 & 1)`，
`14045FB3C` 写 actor `+949`。另一个写入来源是显式关系更新桥 `140423BC0`；
在本轮扫描范围内没有发现 HP 更新或技能失败清除此 byte。
actor `+1046` 初始为 0；出生构造 `14045A9C0@14045B221` 会在当前地图定义
DWORD `+40 & 0x1000` 时设为 1。这是地图消费条件，没有 S36124 独立字段直接赋值。
本轮随后闭合了该字段来源：

- GameData 当前虚表 `1415952E8` 的 `+1040` 槽是 `1411DC0E0`，查 manager `+2304` 的节点表。
- `1411D81E0@1411D86DC` 调 `1411EB4C0(manager +2248)`；后者明确加载
  `.\data\db\C_Node.ini`，记录读取回调为 `1411E8D50`。当前来源登记中没有 `C_Map.ini`。
- `1411E8D50` 依次读 ID、名字、原列 3，在 `1411E8E7E` 调 `1411E5680`
  将原列 3 写到 definition DWORD `+40`。完整 1334 行的该指针引用扫描只出现这一次。
- 规范库 `C_Node.ini` / client ID 2 / source_row 1 的 `field_003 = "0"`，场景键为 S002。
  表 SHA-256 为 `918f251b96c97b69822732c644e1ffd1a4f71dedf352d7ed596694db27f4cbc7`。
  因此正常地图 2 的 `0 & 0x1000 == 0`，该静态条件不会把 actor 1046 置 1。

这是源码字段与同版本规范资料的静态核验；未读取正在运行客户端的当前 map ID 或 actor1046。

因此，重建的两个兔子在普通地图、未被其他策略或 UI 命中阻断时，应选择 cursor ID 3。
当前出生策略已满足该分支，不应添加猜测 ActorFlags、改普通 NPC 的关系位或
把箱子、土堆统一当怪物来补偿普通箭头。
此前 [场景目标关系](../scene/scene-target-relations.md) 已记录 10 月 8 日用户确认敌对光标出现；
本次回归仍需要实际客户端的选取结果、UI 命中或策略状态才能闭合。

## 光标资源与保持原鼠标的条件

当前 `140564A80` 创建 native cursor 对象，传入 `SystemCursors.dds`，
由 `1405E48C0` 解码图片并按 32 像素格、逐行向右向下创建 cursor handle 数组。
所以 cursor ID 3 对应数组第 4 项；在原生 32 像素格且每行至少 4 格时，是第 1 行第 4 格。
较大 UI 缩放会同比放大格子；不能仅从文件总长度推断实际图集尺寸。

`140563A10` / `1405E4F30` 将 desired mode 写入 lastApplied 后，只有数组数量大于 mode
才调用 renderer `+784`。当前 renderer 设置器 `140072F40` 又仅在 handle 非零时调用
Windows `SetCursor`。因此，数组越界或对应 handle 创建失败时，会保持先前鼠标；
它没有显式“选择 arrow 0”的回退分支。图片加载/转换失败也可能不构造完整数组。
`HardwareCursor : 32` 日志写在创建逐格 handle 之前，不能独立证明第 4 个 handle 创建成功。
未读取真实客户端的 handle 数组，未确认本次触发了上述任何条件。

规范库当前仅登记表/场景资源和 KFM model_resources，没有通用图片/纹理来源表，
其中没有 `SystemCursors.dds`，此处记录图片资料索引缺口。
只读同哈希 packageindex，做了 18 个有界目录候选查找；`ui` 候选命中：
resource hash `71cf8a08eb29921b`，容器 `nfs/5/5fa1846d`，offset 122240，
未压缩长度 131200。该命中只证明此资源索引项存在，尚未证明当前纹理路径解析器
最终选择 `ui` 路径；没有提取图片、解析尺寸或重新解包容器。

## 已定位的只读运行状态地址

以下为同样本静态地址映射，未执行 ReadProcessMemory 或其他实机内存读取。
若未来确有当前客户端进程，地址须按该进程实际模块基址加 RVA 转换。
本轮在用户要求鼠标问题暂缓后停止继续诊断。

| 全局 VA / RVA | 静态字段链 |
| --- | --- |
| `141749DB8` / `1749DB8` | GameControl 指针；DWORD `+80` 当前 hover actor ID；byte `+84` 是 native type67 标记；QWORD `+160` 临时策略；DWORD `+168 & 0x2` 才运行 hover 采样（bit 1） |
| `141F4EC00` / `1F4EC00` | CursorMgr 指针；`+8` 为策略 RB 树 header，`+16` 为 count；node `+40` 是 strategy 指针；strategy `+0` 虚表、byte `+8` active、DWORD `+12` priority、DWORD `+16` mode |
| `141F4EC88` / `1F4EC88` | NativeCursor 指针；DWORD `+0` desired，DWORD `+4` lastApplied；QWORD `+8` handles begin、`+16` end |
| `141F4EC70` / `1F4EC70` | 解全局指针后再读其 QWORD `+0`，得到 UI root；`140F54590(root, mouseXY, 0, 1)` 返回命中窗口或 0 |
| `141F541F0` / `1F541F0` | UI mouse state 指针；DWORD `+48` / `+52` 为 mouse X / Y |
| `14174BC90` / `174BC90` | Entity manager 指针；`+1480` 为 unordered/hash-list 容器，**不是 RB 树**；record DWORD `+16` 是 actor ID，record QWORD `+24` 直接是 actor 指针 |

默认普通 strategy 虚表为 `1414B3D80`，构造时 active 1、priority 3、mode 0。
Entity lookup `140316C30` 当前结构是 container QWORD `+8` sentinel、`+24` buckets、`+48` mask。
哈希以 `0xCBF29CE484222325` 开始，按 actor ID 的四个 little-endian byte 依次做
`(hash xor byte) * 0x100000001B3`，取 buckets `+16*(hash & mask)`。
bucket `+8` 是候选 record、`+0` 是遍历边界；record `+8` 是链指针。
这已更正协作过程中最初根据 picker 假定实体容器为 RB 树的描述；不能使用 node32/key40 链。

## S40994 失败分支的 UI 54 到底清什么

当前 bridge `140437D50` 对普通技能且 byte `+44 == 0` 的失败分支，
向 `FunctionWnd` 与全局对象 `141F4E740` 发送事件 54，参数为 skill ID，
随后调用 self component 虚槽 `+416` 清 `0x40000` 等待位。
`1401DD5C0` 已证实第二个窗口名称为 **ManualEnchantWnd**，不是第二套快捷栏。
该分支不执行成功起手的 `140475E20`。

`FunctionWnd` 构造器 `1405C20F0` 安装虚表 `1414D48B8`，事件槽 `+32` 为
`1405C7DF0`。通用窗口路由 `14056DDE0` 按窗口名查找后调用该槽。
`1405C7DF0` 的 case `(54 - 38) == 16`：

- 若 self component DWORD `+120 & 0x2000 == 0`，在 `1405C81A6` 将窗口 word `+1948` 清零。
- `1405CEEA0(skillId, 0xFFFF)` 重算全部 35 个快捷槽。
- `1405CEF20` 通过 `140585BF0 → 140C43750` 重读冷却表，刷新冷却遮罩和槽状态。
- `1405CF260` 重算可用状态；其条件包含 `slot.skillId == window.word1948`，
  再经 `14058D230` 更新槽的禁用显示。清 word 1948 消除了这一个待处理技能禁用原因。

UI 54 本身不删除冷却表，也不清所有客户端动作管理器状态。
word 1948 的设置入口是事件 218 / 参数 6 的 `1405C2730@1405C28CC`。
已确认来源 `140473880` 限制于技能 flags `+368 & 0x801400000000` 且当前玩家分支；
不能仅凭 UI 54 会清它，就断言横扫斩 51502 必定占用了该字段。
`1403C9AD0` 读取玩家 `+1920` 数组中的 skill ID，设置函数据此匹配快捷槽。

原 S1978 短失败通知仅清 component 等待位；原生 S40994 失败分支补充了上述 UI 刷新，
可以作为服务端拒绝技能的当前协议闭合依据。鼠标分类 `14054E310` 没有读取
FunctionWnd word 1948、冷却表或该技能等待位；**未证明技能失败通知改造会修复敌对鼠标**。

## 验证与原始证据

未修改出生业务、真实资料库、运行数据库、客户端或 IDA 数据库；未主动运行客户端。
只读场景审计辅助项目在独立 `work/build/hostile-cursor-b28-20261009/` 成功编译并执行。
没有为未改动的出生逻辑新增重复测试。

本轮 MCP 和审计文件在：
`work/exports/18.0.1.58_21b311448cd9/hostile-cursor-b28-20261009/`。
关键文件：

- `identity.json`；`runtime-actor-source-audit-node.json`。
- `strategy-e310.json`；`hover-actor-id-resolution.json`；`hover-offensive-check.json`。
- `spawn-relation-stage-context.json`；`hover-spawn-gate1046-context.json`。
- `game-control-input-cursor.json` 与 `game-control-input-cursor-tail.json` 共同覆盖完整 609 行。
- `game-control-actor-pick.json`；`hover-manager-actor-dispatch.json`；`cursor-ui-capture-gate.json`。
- `current-map-definition-getter-slot1040.json`；`current-map-definition-lookup.json`；
  `current-game-data-all-typed-table-loader.json`；`current-node-resource-load.json`；
  `current-node-row-reader.json`（前 500 行覆盖原列 1–3）；`current-node-flags40-reference-scan.json`；
  `map2-and-cursor-canonical-source-audit.json`。
- `current-native-cursor-atlas-full.json`；`current-native-cursor-tick-apply.json`；
  `current-native-cursor-create-atlas-cell.json`；`current-native-cursor-apply-windows-handle.json`；
  `systemcursors-index-bounded-probe.json`。
- `current-hover-manager-global-getter.json`；`current-gamecontrol-default-strategy-construction.json`；
  `current-ui-mouse-hit-test.json`；`current-hover-entity-tree-record-lookup.json`
  （文件名沿用查询时假设，内容已证实 hash-list）。
- `functionwnd-constructor.json`；`skill54-functionwnd-full-body.json`。
- `skill54-functionwnd-release-matchingslot.json`；`skill54-functionwnd-refresh-slot.json`；
  `skill54-functionwnd-refresh-aux-slots.json`；`functionwnd-disabled-mask-update.json`。
- `skill54-hotbar-name-init.json`（文件名沿用查询时假设，内容已证实 ManualEnchantWnd）。
- `functionwnd-pending-word1948-refs.json`；`functionwnd-pending-word1948-set-event218.json`；
  `functionwnd-event218-request-notification.json`。

失败 S40994 来源 bridge 的完整证据亦见 root 归档：
`work/exports/18.0.1.58_21b311448cd9/combat-live-b28-20261009/skill-start-bridge.json`。
