# 时装能力与附魔协议（Impact 18.0.1.58）

样本：game.bin，基址`0x140000000`，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
证据仅适用于该样本。原始MCP输出在`work/exports/18.0.1.58_21b311448cd9/costume-integration-20261013/`。

## 时装洗炼的共用窗口消息

C56951的factory为`1410C1BB0`，byte-vector writer为`1403856D0`；S50873的factory为`1410E3B20`（Zone ordinal955），reader为`1411375F0`。两者外层均为`u32 byteLength + byte[byteLength]`。内部首项为`u32 operation`，没有内部message ID。

| 方向/operation | 后续布局 | 当前地址 |
| --- | --- | --- |
| C/15 抽取 | patternGroup u16, patternSlot u16, potionGroup u16, potionSlot u16 | `1403A0690`；调用者`140B71520` |
| C/17 选择 | part u16, tier u16, accept u8 | `1403A82B0` |
| C/26 切换方案 | preset u16 | `1403AE600` |
| S/18 候选更新 | part u32, tier u32, combo u32；0表示清除 | `1404D2C10` |
| S/20 正式能力更新 | part u32, tier u32, combo u32 | `1403D9430` |
| S/19 完整状态 | selectedPreset u16, presetCount u32；之后是方案集合 | `140509460`、`1404CC3B0` |

每个方案：`preset u16 + activeCount u16`，随后activeCount组`part u16 + tier u16 + combo u32 + effect u32`；再`pendingCount u16`，随后pendingCount组`part u16 + tier u16 + combo u16`。完整同步与增量候选消息的combo宽度不同。

`1404B2970`输出group、slot；`140B71520`按这一顺序传入`1403A0690`。该顺序不能照搬C54095的slot/group布局。

当前方案索引0..4，部位31武器/32头/33脸/34身体/35背，档位0橘、1紫、2金。type121服纹equipment_part映射9/1/2/4/8到这些部位。type122药水quality3/5/6映射tier0/1/2，材料数量来自P1331..1336。`140B71520@140B7171E`读取货币key1，费用取药水param0。

`140AAE930@140AAEDE9`在type122分支读取模板+688（原67）作为组合预览group，并遍历31..35；`140AAEF65`比较C_ItemCombo+180的group，`140AAF04C`按另一个物品模板的required level过滤，0跳过；`140AAF089`累加组合权重。服务端直接读取药水原67，不从档位拼接group。原67其他类型的语义仍未全部确认，因此保留原字段名及序号，不把该局部分支命名为整列通用含义。

## 状态及事务

`character_fashion_state`保存当前方案和一秒切换冷却；`character_fashion_abilities`按角色/方案/部位/档位保存正式combo和pending combo。pending不参加属性计算，抽取后断线保留。接受替换对应正式档，保留只清候选。未处理候选时禁止新的抽取及切换；选择时必须存在同方案/部位/档位候选。

业务流程：确认角色与实例→按当前资料资格选择候选→公共货币扣款/扣物→写角色状态→统一装备和角色属性重建→owner提交→公共库存、货币、属性及S50873出口。共用消息的其他operation由当前owner返回可定位拒绝，不假装支持。

五方案是否需额外解锁、服务器概率与官服是否完全一致、请求失败时窗口解锁，以及重复/迟到选择的实机行为待集中测试；当前消息没有客户端候选版本或事务ID，不声称具备无法从该报文辨别的跨候选重复请求防重。

## 附魔物品使用与实例记录

C21783仍使用原普通物品使用布局，source为kind/group/slot；在目标确认路径`140C51F40`、`140C6F280`中，尾部object+56/58/60分别是target kind/slot/group。转发`1404B8860`→`1403B1030`保留三个尾部值。

`140C69E30`当前资格：source type64；target type31..36，或target type64且target param0=1、source param0=2；角色等级满足来源卡片上下限，目标required level不低于来源卡片required level；来源part在1..21时必须与目标part相同。库存事务另外验证实际实例归属、来源背包、目标普通背包/时装装备组、单件目标及模板一致。

`DataItem 14031F470`bits6..15是**固定两组**附魔，每组五项：template u32, combo0 u32, ratio0 u8, combo1 u32, ratio1 u8。没有vector count。内存每组20字节、合计40字节。`1404BE550@1404BEDDE..1404BEF3B`按20字节步长读两组，加入卡片模板效果，并以ratio0→100%的规则计算两个组合属性及组合效果。

`InventoryItem.Enchantments`及`inventory_enchantments`保存该结构；PG和SQLite库存读取、入包/拆分、堆叠兼容、S17962/重登DataItem共用同一结构。关系表对instance/character复合外键，实例删除级联清附魔。新增角色状态及附魔表接现有资产租约/版本触发器，避免延期资产保存覆盖独立修改。

当前接入的**候选覆盖策略**：param0=2作为第二槽修饰卡，可附到param0=1卡片或对应时装，保留主槽并替换修饰槽；普通卡替换主槽，将卡片已有修饰槽一起带到时装；修饰卡param2作为卡片目标品质候选。固定两组的客户端布局已确认，但这些服务器覆盖/品质策略未取得官服服务端算法证据，须用当前实机调整。超过两组合或嵌套结构返回诊断，不截断。

卡片效果中的确定100%/自身/永久7004子效果复用现有子效果语义，进入统一装备属性来源；其他概率、目标、周期或未知宏保留诊断。事件效果走现有装备事件owner，未资格的消费者不能宣布全部已实现。同状态重附不再次扣卡；提交后发送失败不重做事务。

## 开发期验证

只执行生产项目及升级工具增量编译、本次修改文件server:reuse:check和规范库语义命名轻量检查；显式执行所需开发PG结构升级。没有编译测试项目或执行模块回归、联测、压力、恢复、全量检查；没有部署或实机验收。

待集中测试：五部位×三档、固定效果叠加、候选接受/保留/重登、方案切换与冷却、材料/费用不足、重复请求及未知operation、不同部位附魔、卡片→卡片→时装、旧附魔覆盖、绑定与期限、属性/tooltip/战斗一致、资产租约和延期保存冲突、扣物失败原子性及提交后断线恢复。
