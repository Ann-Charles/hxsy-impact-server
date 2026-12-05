# 本地背包与装备

适用Impact `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`。正文偏移不含消息ID；多字节数值按已核codec解释，未知字段/枚举不扩大命名。

本页维护当前线格式和消费者边界。实现职责与成功范围见[模块说明](../modules/inventory.md)，运行、测试和实机分别见[模块状态](../project/status.md)。新IDA查询使用[当前LAN端点](../project/ida-mcp-endpoints.md)，历史端点/样本不回填。

## 样本与依据

Impact / 源神启动 `18.0.1.58`，模块 `game.bin`，基址 `0x140000000`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
本文 VA 只对应此样本，开始分析前执行 `uv run --frozen task ida:check`。
原始 MCP 导出在 `work/exports/18.0.1.58_21b311448cd9/inventory-protocol-*`。
初始物品和静态字段依据见 [初始背包资料](../history/implementation/character/initial-inventory-data.md)。

## 容器与物品

线上的地址是 `(kind, group, slot)`，不是单一物品 ID。普通背包 kind 0，装备 kind 1。
业务库另分配内部 container ID，显式保存 kind/group，不用位运算猜容器含义。
初始普通背包 group 0 容量 30；装备 group 0 有 32 个隐式槽。
时装使用独立装备group1，现已幂等补到既有角色，不触碰一次性初始物品标记。
kind7/18的原观测初始化集合为空；辅助容器的实际操作权限由当前Game定义/能力决定，不能以空初始化推定整类没有业务。

DataItem 的首 DWORD 是静态模板 ID。0 表示空格并立即结束；非零后有两个 u16、
u16 长度字符串、mandatory byte 和七字节可选字段位图，后续按位图展开。
第一个u16在普通stack=0定义中复用为耐久，普通stack>=1家族保存数量；扩充背包type56在当前客户端移动成功后的独立分支中将它用作子包容量，不能按普通数量套用，见下文扩容研究。
第二个u16在当前耐久实例中为最大耐久，业务模型仍保留`Field58`名称；堆叠家族的完整语义待确认。
当前reader `0x14031F4B4`写DataItem+58，runtime copy `0x14048296C`原样复制，
MigrationDone `0x14040EFE6..0x14040EFEB`以signed16读取并计算当前耐久*100/最大耐久。
非零当前耐久不能配最大耐久0，否则客户端整数除零。原54/+628提供模板初始值，
`0x140481F40`在模板值0时返回1；新耐久实例按此默认最大值创建，不把品质码写入此字段。
已保存的旧无效最大值在归属校验的事务中补正，仅改Field58；合法既有最大值保留。
证据、崩溃转储与精确修复范围见[B27耐久入场崩溃](../history/research/impact/client-entry-durability-crash-b27-20261009.md)。
mandatory byte 作为本地 `BindFlags` 保留，不能错放进 optional bit 0。

DataItem可选bit5为u32绝对期限：reader14031F470读取到+60，runtime copy140482900复制到实例+60；481D50把1..10000视为未启动日数，其余非零值用于截止判断，tooltip7D1420减去3B31C0服务端时钟显示剩余时间。公共WriteItem按位序在bit0 DWORD之后、bit6..15附魔之前写截止；取得时间和存档范围见[期限/积分证据](../history/implementation/items/item-lp-dkp-20261016.md)。原生World时钟S23125见[World协议](world-zone.md)，不可拿CD剩余毫秒替代实例截止秒数。

内部实例 ID 是服务端自增标识，静态模板 ID 原样保存，两者不能混用。
目前已实现请求按槽定位，尚未证明必须把 内部实例 ID 编进 DataItem 的可选 u64 字段。

## 已确认消息

| 方向 / ID | 格式或用途 | MCP VA / RVA |
| --- | --- | --- |
| S 4480 | 装备组：byte group、u32 占用位图、32 个隐式槽；后接配对向量及固定数组 | `0x141168AF0` / `0x01168AF0` |
| S 8383 | 普通背包 map：u16 capacity、u16 group、u16 bitmap 字节数、MSB 槽占用位图；末尾附加集合和字符串 | `0x14116A0C0` / `0x0116A0C0` |
| C 54095 | 6 u16：sourceKind, sourceSlot, sourceGroup, targetKind, targetSlot, targetGroup | sender `0x14039EA50` / `0x0039EA50`；writer `0x140385770` / `0x00385770` |
| C 50553 | 6 u16：sourceSlot, sourceGroup, targetSlot, targetGroup, count, kind | sender `0x14039D3E0` / `0x0039D3E0`；writer `0x1403865C0` / `0x003865C0` |
| C 36629 | 4 u16：kind, slot, group, count | writer `0x140386680` / `0x00386680`；sender `0x14039D6B0` / `0x0039D6B0` |
| C 498 | u16 count，逐项sourceSlot/sourceGroup/targetSlot/targetGroup四u16，隐式bag0 | writer `0x140387C40`；sender `0x1403A5B00`；Zone ordinal371/factory `0x1410C1AD0` |
| S 59616 | u32 count，逐项目标slot/group、源slot/group四u16；u16 kind、u8 rejected | reader `0x1411742A0`；dispatch `0x141174390`；完成消费 `0x14042DCC0`；Zone ordinal752 |
| S 17962 | kind, group, slot 各 u16，后接一个 DataItem | reader `0x1411370D0` / `0x011370D0` |
| S 52719 | u16 kind、slot、raw56、raw58、group，u8 refresh | reader `0x141137060`；dispatch `0x14116D260` → bridge+56 → `0x1404310B0`；源码覆盖有效普通kind0各组 |
| S 8831 | u16 kind、slot、group，u8 refresh | reader `0x14112D7E0`；dispatch `0x14116C630` → bridge+32 → `0x14042F050`；源码覆盖有效普通kind0各组 |
| S 45251 | 与 C 54095 相同的六 u16，末尾 success byte | reader `0x14042EFE0` / `0x0042EFE0`；callback `0x1404335D0` / `0x004335D0` |

S4480 声明时装 `kind1/group1` 时还须声明 `kind1/group7`。当前样本模型合成
`0x1403CABB0` 不检查 group7 查找结果就读取其 `+8`；遗漏会在入城时空指针崩溃。
零位图也会创建32个原生空槽。编码器在没有显式 group7 时追加 `group7/bitmap0`，
已有 group7 则原样编码且不重复；这项展示依赖不新增业务容器，也不开放物品移动。
同版本官服 S4480 也声明空 group7；它与 S57168 的 runtime kind7 是不同集合。
完整链路、转储和验证边界见[入城闪退修正](../history/research/impact/client-town-crash-20261008.md)。

2026-10-11装备说明崩溃补查：当前样本套装查询0x1404B6CB0/0x1404B6D70固定扫描槽1–20，
而0x1404BC3D0为缺少group2创建的兜底仅11槽。S4480现在统一在真实组2缺失时追加
group2/bitmap0，触发32槽分配；已有真实组2保留。编码依赖不创建业务容器，
真实钓鱼组的权限仍由业务定义和权威库存决定。故障指令已确认，具体故障组因转储缺失堆页待验，
见[装备说明崩溃定位](../history/research/impact/client-tooltip-crash-20261011.md)。

S 17962 经 handler `0x14116EED0` → bridge +656 → `0x140431670` → `0x1404B74B0`
更新并刷新 InventoryWndV2。拖拽确认还会在客户端执行本地交换/合并，必须先确认再发权威格子更新，
否则会双重执行。初始化 S 8383 同时激活自身玩家，不能用它反复刷新运行中的背包。

任务追踪的物品行与PMS行是两种绑定。`QuestTraceWnd::ShowItemCondition 0x1406B8070`按客户端kind0+kind4库存持有量生成物品行，`0x1406B4AA0`把PMS键置0、物品ID放行+40；S13039 kind1经`0x1406C1140`只按PMS键匹配，因此不能替代物品追踪刷新。S17962的`0x140431670`只通知InventoryWndV2；S52719经`0x1404310B0`发送QuestTraceWnd事件93/物品ID，`0x1406B3870 → 0x1406B84E0`重算数量并刷新勾选/文字。raw56为DataItem同一绝对值（数量或耐久），raw58原值保留，不据此扩大字段语义。

公共库存更新先在旧模板仍存在时发S8831清理已移除/替换的主包槽，再安装全部S17962格子，最后发保留物品的S52719绝对值通知；整叠删除不能在模板已清空后才推断旧物品ID，也不能用数量0冒充删除不可堆叠物品。该顺序覆盖新增/叠加/替换/扣物，不新增业务SQL、轮询或任务ID例外。证据、定向验证及发布/实机范围见[追踪物品通知记录](../history/implementation/quests/quest-trace-item-notifications-20261016.md)。
45251 的失败 byte 0 只清 pending，不执行交换；没有伪造错误码。
已核实的拆分/丢弃发送路径不设置拖拽 pending；拆分 UI `0x140C5F170` / RVA `0x00C5F170`
会立即清 drag-split 标志，当前下发单格更新，不为这两种操作伪发移动确认。
普通丢弃 UI `0x140C51D70` / RVA `0x00C51D70` 实际传 count 0；本地据此将 0 解释为整叠，
这一语义是基于调用路径的推断，仍需实机丢弃确认。拆分 count 0 拒绝。

## 装备实例品质与组合词条（2026-10-09，B24）

当前 Impact 样本 SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`：
DataItem reader `0x14031F470` 与实例转换 `0x140482900` 确认以下独立可选字段。
字段依 bitmap 位序编码，不带词条数量前缀；`Field58` 不是品质码。

| optional bit | 类型 | DataItem offset | 实例含义 |
| --- | --- | --- | --- |
| 18 / 19 | u32 / u8 | +68 / +72 | 组合槽0引用 / 比例 |
| 20 / 21 | u32 / u8 | +76 / +80 | 组合槽1引用 / 比例 |
| 22 / 23 | u32 / u8 | +84 / +88 | 组合槽2引用 / 比例 |
| 24 / 25 | u32 / u8 | +92 / +96 | 组合槽3引用 / 比例 |
| 26 | u16 | +100 | 品质码，转换到 runtime+128 |
| 27 | u64 | +104 | 低六字节依序为攻击、暴击、速度、HP、防御、闪避品质百分比；高两字节零 |

生成算法的 V15 证据、当前资料字段适配和实机验证边界另见
[商店原生索引 B24](../history/implementation/items/npc-shop-native-indices-b24-20261009.md)。

2026-10-10普通装备生成已抽为公共入口：白0、绿2、蓝4、紫5、金6采用V15候选算法并读取当前参数/组合资料，橙3保留独立精铸。词条去重并按唯一key降序写四槽，空槽补零；模板固定效果不占组合槽。当前线字段与持久化不变，详见[生成规则与支持边界](../history/implementation/items/equipment-generation-rules-20261010.md)。

2026-10-11图标品质补充：当前DataItem+100默认0，runtime copy写+128；文字品质getter可回退模板，而槽位itemicon输入0直接取白色，仅-1才回退模板。公共WriteItem对NULL实例补当前模板非零品质，显式实例值（包括0）优先；三条库存出口统一。新基础实例继承非白色模板品质，旧NULL持久化和随机生成状态不改写；公共叠堆按有效品质比较，避免旧NULL与新模板品质表示差异阻止合并。MCP地址、回归与运行更新见[图标品质修复](../history/implementation/items/item-icon-quality-20261011.md)。


## 库存与实例合同

模板ID来自当前client_id，实例ID由资产系统分配，kind/group/slot是原生容器地址。Game唯一核真实owner、实例、数量、容量、堆叠/品质/绑定/耐久兼容与穿戴资格；普通库存先完整内存接纳，经Archive异步保存，影响在线Map的变化共同完成后发布。旧SQLite业务schema2/5/9、逐操作备份及每次事务入库不再是当前执行指引。

当前耐久字段Field58是模板最大耐久，不能写0或用品质码代替；stack家族按各自语义处理。S4480的group2/group7展示分配依赖不能当作业务授权。普通group0、时装group1和钓具group2按当前Catalog映射；副武/防具/饰品资格及额外效果不可由21种主武器定义验证推定完成。

type31武器时装parameter1非0时，当前客户端`0x1404ACD60`在`0x1404ACFE4`跳过parameter0武器家族穿戴门。服务端相应跳过该模式下的通用职业掩码穿戴/属性门，保留原69掩码，不修改包体或按战斗状态卸下时装；parameter1为0、其他家族、等级和体型继续各自校验。界面说明中的战斗展示范围不等于穿戴范围，原69的渲染用途不因布局已确认而升级为confirmed。完整样本与范围见[纠正记录](../history/implementation/items/costume-display-equip-correction-20261016.md)。

拖拽确认会触发客户端本地移动，必须按已核ACK顺序发布权威格位，不能先更新后让客户端再交换一次。普通整理C498/S59616、快捷栏联动、品质/词条和物品使用见各自协议/模块，不在本页复制消费算法或运行批次。

## 普通扩充背包的当前客户端链（源码已接入）

type56的双击使用分派`0x1404BFD30 → 0x1404B0E30`从slot1起寻找空扩充槽，通过现有C54095请求普通kind0源→kind5/group0目标；`0x14081FFA0`拖入和kind5槽间移动复用同一发送器。`0x14081F640`卸下请求kind5源→kind0、目标slot/group=65535，服务端需解析真实目标后ACK。当前官服旧采集packet3705/3706也包含`[0,1,0,5,1,0]`的请求/成功确认，原始包身份和本次MCP证据见[完整研究](../history/research/impact/bag-expansion-current-20261018.md)。

kind5扩充槽中的背包本身与它提供的kind0子包是两种容器地址。客户端`0x1404AD9C0`在成功移动/交换后，从原实例+56取u16传入`0x1404AA4D0`创建/调整对应group子包，`0x140532960`执行格位增减；扩充槽移位还会迁移/交换子包内容。S45251必须先于依赖该新容器的权威格位更新。不能先改数量为容量再让通用扣物误认为多件，也不能对非空子包盲目缩容/删除。

`0x14081F240`按`max(6, C_Parameter890+1)`建立槽域，只显示1..末槽；当前参数890=20，实际20个扩充槽。S8383普通段支持各kind0子组容量；尾部按u8组数、每组u8组号/u16槽域编码，非空记录是u32模板ID、String、u16容量、u8绑定标志，空记录只写u32零。2026-10-18补查确认`0x141086650 → 0x1404BBAA0`传递模板/容量/字符串/标志向量，容量写runtime+56、标志写runtime+4，最终装入inventory+96的kind5缓存；原研究中的最终消费缺口在本批关闭，证据另存实现记录。

源码已按该映射编码非空扩充栏，并保留真实业务Quantity=1；运行中的装卸/换包依旧先S45251，再走公共权威增量，不重发会激活玩家的S8383。ACK已删除/缩小的子包不再接收失效组或越界尾槽更新。卸包自动目标65535解析为实际地址后确认，失败保持原权威快照。限时实例不装入此紧凑表示，未推定字符串或额外元数据的新语义。多包整理仍复用C498/S59616，跨包合堆先发布，各包分别压紧后依序确认。以上仅完成源码，未编译/迁移/部署及实机验收，见[实现边界](../history/implementation/items/bag-expansion-20261018.md)。

## 证据与历史

字段、地址、原始导出及未确认语义保留在本页与[整理前完整记录](../history/snapshots/20261016/protocols/inventory.md)。原失败、旧验证、旧部署、历史实现与当前支持分开保存。2026-10-18扩容研究与实现重新执行了当前Impact MCP及只读资料查询，完成修改文件轻量静态检查，没有编译、迁移、业务测试、部署或实机验收；其余历史功能不因本文更新而取得新的验证结论。
