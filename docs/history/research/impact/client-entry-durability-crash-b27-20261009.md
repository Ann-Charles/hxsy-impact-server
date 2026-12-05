# 选人加载后崩溃：耐久实例最大值为零 B27

日期：2026-10-09。当前Impact 18.0.1.58，模块game.bin，preferred base `0x140000000`，
SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
状态：真实转储及MCP根因已确认；创建、持久化补正、资格和下发保护已修复，验证与运行更新收口如下。
真实客户端重登效果仍须复测，测试成功不等于实机验收。

## 已确认的根因

16:05:50的dump SHA-256：`5175696bb6437dbaebc0cf2a4690a421b66ffeaaf7d1bc615233a1bba2c0e9fe`。
异常为整数除零`0xC0000094`；ASLR base为`0x7FF653610000`，RIP为`0x7FF653A1EFEB`，
对应当前样本VA `0x14040EFEB` / RVA `0x0040EFEB`。
寄存器rax=0x2710、rcx=0、rdx=0、rbx=5。
日志已完成Load S002、Player ZoneIn、Game ZoneIn Finish，在MigrationDone Start之后崩溃。
这与昨日group7缺项在`0x1403CAC7B`产生的空指针异常不同。

本轮先执行`uv run --frozen task ida:check`，再通过13336 MCP的server_health和input SHA核对模块与完整哈希。
MCP证据和安全转储摘要放在
`work/exports/18.0.1.58_21b311448cd9/client-entry-crash-b27-20261009/`；
原件归档`work/captures/20261009/client-entry-crash-b27-160550/`。
未修改客户端、规范库或IDA数据库；没有从活动开关、保存位置或时间先后推定故障。

当前调用链与字段：

| 当前样本地址 | 已确认行为 |
| --- | --- |
| `14031F4A8` / `14031F4B4` | DataItem reader从两个mandatory u16读取+56/+58 |
| `1404BC627` | 入场装备从builder中每个DataItem构造runtime item，调用140480CB0 |
| `140480DE6` | runtime constructor调用140482900复制wire字段 |
| `140482964` / `14048296C` | +56/+58分别原样复制到runtime item，不用模板值替换收到的0 |
| `14040EC40` | MigrationDone遍历当前普通装备组，跳过槽4/10/1000，对有模板的记录检查耐久 |
| `14040EF9E..14040EFEB` | current(+56)非零时做signed16 current*100/max(+58)，不检查分母0 |
| `140481F40` / `140481F68` | 当前静态getter读取C_Item模板+628（原54），0时回退1 |

主手槽5存储的是模板110178、当前耐久100、Field58=0，故进入无保护的10000/0分支。
原54/+628为100，资料来源是当前只读规范库。
此前B24普通购买创建把该未命名字段设0，这一候选已被当前消费者和真实崩溃否定。
穿戴确认本身不经过MigrationDone耐久遍历，先前购买/穿戴子链和纯服务端会话检查未覆盖此客户端分母约束。

## 接入与边界

`ItemDurability.InitialMaximum`复用当前定义的InitialDurability，模板值0时采用当前getter的1。
创建路径同时覆盖初始库存、普通NPC购买、商城领取；耐久的current和maximum分别保存。
品质码、六品质和四词条仍使用原可选位图，不改它们的值，也不把最大耐久混入品质字段。
主武、强化属性和强化事务的资格同步从旧Field58=0改为已资格的当前最大值；非耐久家族既有1规则保留。

`InventoryStore.RepairDurabilityMaxima`在归属校验的事务内修复历史结构无效值：
maximum=0、signed16不合法或current超过maximum时，若当前模板支持且current不超过模板默认最大值，
只更新field58。合法既有最大值不覆盖；未知模板、不支持范围或current超模板值保留缺口，
不会通过补大分母掩盖非法current。入场EnsureInitial无论是否已发放，都执行幂等补正后取得同一快照。
旧商店100/0会变100/100；旧商城50/1会变50/50；磨损后的99/0只补成99/100。
当前耐久、数量、绑定、实例、位置、强化、六品质、四词条及profile不重置。

codec拒绝非零current搭配非法signed16 maximum或current>maximum，不再下发可导致已证消费异常的记录。
它不在输出时临时捏造最大值，因此数据库、合并资格、穿戴、重登与下发保持同一状态。
Field58对堆叠物品等其他家族的完整含义仍待确认，不全局重命名同名Buff/ItemUse字段。

活动和保存位置未回滚。活动gate只移除关闭的成员，不新增模型；已保存点的38个初始演员与服务器日志一致。
actor0交互及任务窗口请求也存在于此前成功登录，不能作为这次新崩溃的原因。
只读差集位于`work/exports/18.0.1.58_21b311448cd9/event-npc-b27-20261009/`。

## 验证与运行更新

9组针对性检查通过：新最大耐久/修复事务组，主武、强化组合、强化属性、装备店四组，
真实body2及原g体型的战斗TCP组，背包、原生物品协议、商城事务三组。
最终TCP独立解析收到的S4480，验证入场100/100、首hit磨损后的重登99/100，
实际执行当前signed除法可安全得到比例；普攻、狂斩、伤害结果、首次耐久及冷却检查保持通过。
新增商城领取也核对current100/max100。

日志为`work/logs/20261009/item-durability-b27-short-check.log`、
`combat-b27-field58-short-final.log`、`combat-b27-field58-tcp-final.log`、
`item-durability-b27-core-check-final.log`。
其中TCP all为1组，不将旧runner末尾通用PASS标签额外计数。
全测试项目编译通过、0警告/0错误；本轮源码/格式/JSON检查通过，未另跑整阶段task check。

16:27通过只读在线连接备份至
`work/runtime/sqlite/backups/impact-b27-before-20261009T082757021910Z.db`。
确认无在线游戏连接后停止任务所属游戏服和GM，通过C# `InventoryStore`及当前hash-checked catalog补正6件：
instance5/6的最大值1→50；instance7/8/9/10最大值0→100。
schema保持10、inventory条数保持10；逐行所有非field58字段、profile、位置及所有其他业务表哈希保持。
规范库SHA-256保持`badc1511ad4c423ff57c6a68773c910ca254ed78c34ac3d52c0159ae1c9093a1`。
前后元数据和精确列差集为导出目录`runtime-before.json`、`runtime-after.json`、`database-comparison.json`，
11项数据库及运行DLL一致性检查均通过；C#应用日志为`client-entry-crash-b27-durability-repair.log`。

16:30游戏服PID33076、GM PID46056已就绪，6545/6546/6547/6548/6580由新进程监听、stderr为空。
服务端DLL SHA-256：`dec2b3afc4be77918aeb86a326aaf2392a63c49dcb6a7079522c807fabdcf022`；
游戏服与GM私有DLL均等于各自构建输出，GM引用的服务端库也相同。
活动managed118/inactive118、现有演员/位置策略保留；GM只读角色接口与RMI页面正常。
RMI登记1140、connected97、注解114不增加：本轮修复已有物品消息语义及实例链。

用户重登须检查真实客户端MigrationDone Finish并实际可进入场景，随后验证穿戴、普攻与狂斩。
服务端或隔离TCP通过不能替代本次崩溃的真实客户端复测。
