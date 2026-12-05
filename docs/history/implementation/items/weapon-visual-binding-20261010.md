# 主武器外观绑定：初始化与穿脱只读取证

2026-10-10。本轮处理技能模块转来的源核炮“用手触发竖琴特效”、双手斧“挥拳”反馈。
**尚未确认根因，也没有交付外观修复。** 服务端装备有效、显式动作正确、客户端实际模型绑定和实际执行动作是不同证据。
本轮处于基础暴伤运行更新的源码冻结窗口，仅读取当前资料、业务库和 IDA MCP；
没有修改服务端/测试源码、真实角色或运行副本，没有重启或全量检查。

## 样本与验证边界

Impact `game.bin` 18.0.1.58，base `0x140000000`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
PackageIndex SHA-256
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
本轮 MCP 端点 `http://127.0.0.1:13336/mcp`，前置检查日志
`work/logs/20261010/weapon-visual-binding-ida-check-r2.log`；每个新查询独立断言模块、base及完整输入哈希。
本页地址均为该样本 VA，RVA 为减去 base；没有使用 V15 证明当前协议或动作。

读取的是规范 `impact_client_18_0_1_58.db` 及业务 `impact.db`。
业务连接明确 `Mode=ReadOnly;Pooling=False`，通过现有 SELECT-only
`InventoryStore.ReadPersistedSnapshot` 读取，不调用迁移、初始化发放或写事务。
临时探针只编译自身，引用 09:35 运行版 DLL，其复制品 SHA-256
`2dfe70c7a1ac786b02965cdcb40fabf3a0e0f0a8c4fd5d37577da37fd021f654`。
不把该快照视为后续基础暴伤150/155更新版本。

## 已确认：真实库存与运行版装备编码

角色2普通装备容器 kind1/group0/slot5 为实例22、模板110196、耐久/最大耐久100/100；
时装 kind1/group1 只有槽1、2、4，没有槽5武器时装。物品归属没有落入时装组。
角色1/2外观QWORD的bits46..47均为0；当前实际客户端资源索引哈希与规范库一致。

使用上述 DLL 的 `InventoryPackets.EquipmentState` 对读取的角色2库存生成装备包，
并独立逐字段解析至 End，结果如下。这里的技能列表刻意为空以隔离装备编码，
**不是09:42实际网络包捕获，也不验证该次会话的缓存快照或技能列表。**

| 字段 | 解析结果 |
| --- | --- |
| 消息 / 长度 / 组数 | S4480 / 162 bytes / 3 |
| group0 bitmap | 0x20，即槽5 |
| group0 slot5 | 110196，耐久100/100，bind0 |
| 主武optional mask | 01 00 FC 4F 00 00 00 |
| 实例品质字段 | bit18..25四组u32/u8；bit26=4；bit27=131354854388085 |
| 默认字段 | bit0=0xFFFFFFFF；bit30=1 |
| group1 | bitmap0x16，42310/43215/41886，槽1/2/4 |
| group7 | bitmap0，已声明显示依赖组 |
| 尾部 | 六个u16为0，最后两byte为0，解析无剩余 |

证据：`work/logs/20261010/weapon-visual-binding-live-inventory.json`、
`weapon-visual-binding-live-appearance.json`、
`weapon-visual-runtime-char2-wire-r5.jsonl`、
`weapon-visual-runtime-char2-S4480.bin`。
临时程序 `work/tmp/weapon-visual-wire-probe/`，私有编译r5为0警告/0错误；
不把编码探针成功当作客户端实际加载成功。

## 已确认：模型资料及原始列

`1411E6360` 读取 C_Item 原列1到definition+160，列2字符串到+168，
列3字符串到+208并编码为+200模型键；type原列9到+376，part原列10到+384。
所以列2不能一律命名为“右手模型”，列3也不能命名为“左手模型”。

110196原列3=WL0101，type27/part9；10002原列3=W30101，type9/part9。
当前 Weapon.ini/Table 分别为 DB2821=WL0101,wl01,wl0101.dds…、
DB125=W30101,w301,w30101.dds…。
INI规范库的 client_key 是 DB2821/DB125；模型名字在 Fields[1]。
直接按 client_key=WL0101 查询为空不能认定资料缺失。
C_Item SHA-256 `908273c8e15d92cec1c472dfa61404400fde543d284a01a128dbfba55ad5987e`；
Weapon.ini SHA-256 `ad03e2c7069690fc3f9a0c9510a6be50b4322bd0a1c7b5a89de297dfeb436934`。

临时r5也按同一列核对全部原始type7..27/part9的模型键引用，保留原始缺项，
但该集合包含尚未资格化的物品，不能凭raw type/part授予穿戴或战斗资格；
本反馈涉及的110196与10002都有对应条目。早期r4把列2/3都当模型的试探
已被当前parser证据纠正，不作为缺模型结论。没有新增模型ID硬编码或并行运行资料。

## 已确认：当前客户端显示调用链

| VA / RVA | 职责与本轮证据 |
| --- | --- |
| 141082B30 / 01082B30 | S4480 callback复制装备map到初始化状态+1048及六个尾字段，推进初始化 |
| 1404BC3D0 / 004BC3D0 | 遍历初始化+1048，按组号建装备runtime容器及240-byte DataItem对应实例 |
| 140480CB0 → 140482900 | DataItem构造及复制；原始template保持在runtime+0，耐久+56、品质字段分别复制 |
| 1403C3970 / 003C3970 | 先调用4BC3D0，随后3CABB0组合模型；较后将初始化+816复制到actor WORD+3206 |
| 1403B9140 / 003B9140 | 构造时 DWORD+3204=0，已包含WORD+3206=0；不存在先天未初始化为group0的问题 |
| 1403CABB0 / 003CABB0 | 读取当前组、group7、group1组合装备外观，调用4BF920 |
| 1404BF920 → 1403584E0 | 取得当前self，清actor+1352低两位避免同模式跳过，经virtual+528读取模式，调用virtual+760 |
| 14034A9F0 / 0034A9F0 | 显示模式来自PlayerData+504的bits46..47 |
| 1403BFD20 → 140346250 | self wrapper及通用显示切换；有actor+1400、PlayerData+192等运行状态门槛 |
| 1403CA840 / 003CA840 | virtual+656取显示装备：要求group7和当前组存在；group7槽有非0物品先用，否则回退当前组槽 |
| 140349780 / 00349780 | 原武器模板经481E30解析；没有合格武器时装覆盖时，返回definition+200模型键及+160原始模板 |
| 1403558D0 → 140356D40 | virtual+632绑定武器部件并设置native family；type27→21，type9→3 |

模式0走手持绑定，模式1清两手、manager+305武器位及+440 family；
**不能把模式改1来补显示。** 模式0找不到武器、加载失败或其他运行门槛仍可能清除/跳过绑定，
但现有资料不足以说明角色实机落入了哪一分支。
PlayerData构造重置 `14034FB50` 的+192=0，只证明默认值，不证明其后实机仍为0。
全局selfgetter `1403E1CE0` 优先查当前actor索引，后备 `qword_14174C830`；
构造中的+2768是另一组件，不能用它证明全局self索引内容。

## 已确认：成功穿脱会刷新；单格更新只复制

S45251 callback `1404335D0` 在成功时调用 `1404AD9C0` 本地交换。
新分页确认：源kind1且槽5/6，或目标kind1且槽5/6，交换后调用4BF920。
这条路径不是只覆盖武器时装；普通group0也走相同刷新。
现有服务端成功确认先于权威S17962更新的顺序符合该调用链。

S17962 `14116EED0 → 140431670 → 1404B74B0 → 140482900`
更新对应实例并刷新背包UI，没有再次调用武器绑定。
4B74B0的反编译误省了传给4B1C30的后两个参数；
本轮核对汇编确认 edx=packet+32(kind)、r8d=+34(group)、r9d=+36(slot)，
不因伪代码显示两个参数改坏已确认的三字段线格式。

## 推测、待验证与下一步接口边界

现有证据未发现本反馈武器的模板/槽号、模型条目、空group7或模式0缺口。
不能因此推导“装备外观没问题”，也不能认定模型加载或实际动作已有实机验收。
本轮未发现足以提出服务端接口改动的根因。

10:51检查无运行中的game.bin；客户端LoadFail.log为空，error.log没有对应Weapon Model失败记录。
缺少报错不证明绑定成功。本轮没有读取实际客户端actor内存、挂调试器或修改客户端代码。
后续重现先区分：进城站立时有无武器；卸下再穿回是否出现；站立有武器而攻击才像空手。
前两种继续本模块初始化/刷新排查，第三种需要结合技能模块实际动作选择，避免凭观感换动作ID。

如果可取得同一次客户端运行的合法调试记录，需要成对记录：
当前self identity、actor WORD+3206、3CA840(5,0)原始模板、显示模式；
3BFD20/346250门槛与349780返回的模板/模型键；
3558D0是否到达及manager DWORD+440/+444；
同一攻击的wrapper+209、manager DWORD+120、selector 471710输入/输出、
模型登记mask与最终实际动作。静态默认不能替代这些实值。
动作选择/时序归技能模块，本模块负责装备组、模板及绑定状态；没有要求预发8401。
技能已有当前移动8301→8401及显式动作登记证据见
[普攻动作复核](../../validation/ordinary-player-action-review-20261010.md)。

## MCP原件

统一目录 `work/exports/18.0.1.58_21b311448cd9/weapon-visual-binding-20261010/`：
model-compose-head/tail、weapon-model-refresh-head、weapon-binding-head、
self-weapon-key/self-weapon-bind-head、weapon-visibility-mode-head/tail/end、
weapon-visual-item/key、equipment-init-callback、self-equipment-constructor、
self-constructor-equipment-window、equipment-init-group-probe/tail-probe、
equipment-init-weapon-gates-probe、equipment-init-self-registration-probe、
equipment-model-action-gates-probe、equipment-move-visual-branches-probe、
equipment-move-slot-mutation-probe、equipment-slot-update-lookup-probe、
equipment-global-actor-binding-probe、equipment-definition-model-column-probe。

本轮新输出isError=false，未报告输出截断；大函数记录total_lines和分页offset。
标selection_only的窗口只证明列出的范围；尤其4BE550等未完整分页的函数不宣称全文已查。
早期costumes目录move-local-swap-full有截断，本页穿脱结论依据本轮重新查询。
