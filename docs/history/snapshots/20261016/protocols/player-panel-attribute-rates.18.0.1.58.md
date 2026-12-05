# 玩家面板六轴比例同步：Impact 18.0.1.58

日期：2026-10-10。当前玩家的基础面板比例消费链已确认；编码与完整比例快照已接入源码，在线发布与实机状态见[排查记录](../../../implementation/combat/buff-player-panel-20261010.md)。本文不将所有 buff 宏或高级面板属性宣称完成。

## 样本与证据

- 当前模块 `game.bin`，image base `0x140000000`，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- 仅使用 `http://127.0.0.1:13336/mcp`。分析前完成 `ida:check`，每个查询任务断言模块、基址和完整输入哈希。
- 原件：`work/exports/impact58_21b311448cd9/buff-panel-20261010/` 中 `float-channel-identity.json`、`float-key-ranges.json`、`six-axis-rates.json`、`base-panel-cache.json`、`damage-formula.json`、`parameter.json`。
- 本文协议不使用 V15 作为当前布局或属性键证据；下列地址均为本样本 VA。

## 固定消息与玩家分支：已确认

复用当前 Zone ordinal 431 / S57191（`0xDF67`），与[生物速度协议](actor-movement-speed.18.0.1.58.md)相同 reader；玩家六轴值无需速度键 2 的乘 100 编码。

| body 偏移 | 类型 | 玩家比例用途 |
| ---: | --- | --- |
| 0 | u32le | 当前玩家运行时 actor ID |
| 4 | u16le | 1337..1342 |
| 6 | float32le | 绝对比例，1.0 表示 1%，不是 0.01 |
| 10 | u8 | 未命名 Field44，本地填 0 |

body 11 字节，含 u16 消息号共 13 字节。注册调用 `0x141151685`、ID 写回 `0x14115168F`、factory `0x1410F2250`、reader thunk `0x14113FB54 → 0x14113FB60`。

调用链：`0x14116C710` 对普通键先更新正 actor 缓存 `0x14108C810`，再调用实际 primary bridge 虚表 `0x1414C4BD0` 的 `+616` 槽 `0x140415A50`。该 bridge 比较消息 actor ID 与自身 `PlayerData+152`，只有自身分支写面板数据；它还调用 actor 的浮点虚槽 `+352`。原反编译调用原型省略第三参数，实际 `0x140415AE0` 使用 XMM2 传入消息 float，不能按两参数整数调用解释。

自身 key 1337..1348 分支将四字节写至 `PlayerData + 4*key - 3724`，并触发 EquipmentWnd event 1004。六轴消费者如下：

| key | PlayerData 偏移 | 基础属性 | 消费函数 |
| ---: | ---: | --- | --- |
| 1337 | +1624 | 伤害 / 攻击 | `0x14053EEA0 → 0x140539BD0` |
| 1338 | +1628 | 暴击 | `0x14053C0B0` |
| 1339 | +1632 | 速度 | `0x14053EEC0` |
| 1340 | +1636 | 生命上限 | `0x14053EB60` |
| 1341 | +1640 | 防御 | `0x14053CCE0` |
| 1342 | +1644 | 闪避 | `0x14053DDC0` |

例如 actor `0x12345678` 的攻击比例 1%：`67 DF 78 56 34 12 39 05 00 00 80 3F 00`，不含外层帧头或加密。

## 与派生缓存、高级面板的边界

S8825 经 `0x140406150 → 0x1403CEED0 → 0x1404D08C0` 更新最终整数缓存；没有写 `PlayerData+1624..1644`。EquipmentWnd `0x140C7FE00` 在 `PlayerData+200` 为 0 时使用上述正常计算链，单独发 S8825 不足以证明该路径拿到了比例。

高级“主武器的伤害提高”读 `PlayerData+512`：`0x1406CEE86` 汇编将该值载入 XMM7 作显示输入。对应自身比例数组 key 1072（`4*1072-3776=512`），与基础攻击比例 key 1337 是不同字段。参数 1158 载入 XMM6，参与格式化的另一参数，不能把它当作显示属性来源。key 1350..1356 写 +1676..1700，也不是这六轴比例。

本批只同步已有正式生产者给出的六轴比例，不发送 key 1072，不把 buff 的攻击比例伪装成高级伤害提高。高级各行的业务宏映射与完整消费仍需逐项确认。

## 本地合同与验证

`CharacterInitialProfile.DerivedAttributePercentages` 保存完整的装备永久比例加活动效果比例；`ClientMainWeaponStrengtheningAdapter` 使用计算最终数值时的同一份 combined 快照。重复重建不能把旧派生比例再累加。

`PlayerPanelAttributePackets.DerivedAttributeRates(actorId, profile)` 返回按上表排序的六条绝对消息。null 表示旧 Profile 没有合格生产者，返回空集；六项显式零表示清除旧比例，必须发送六条零值消息。编码先检查整组有限性，再生成消息；不接受 NaN、Infinity 或 actor 0。

`PlayerPanelAttributePacketTests` 独立按原生 reader 布局解码，再按原生自身 bridge 地址公式检查六个消费偏移，覆盖无缩放、零清理、旧 JSON 缺字段、完整 JSON 保存、非法浮点数及 S8825 布局保持。2026-10-10 模块单独编译 0 warning / 0 error，定向运行通过；日志为 `work/logs/20261010/player-panel-packet-build.log`、`player-panel-packet-directed.log`。线上提交后的发送、重连和真实窗口刷新不能由 codec 测试替代。

同日总负责人已将该测试登记公共Program，独立构建0警告/0错误，公共runner仅选该一个注册组执行，exit0；
日志`work/logs/20261010/player-panel-registration/build.log`、`directed-tests.log`。
未运行全量或更新运行副本，在线发布及实机状态不随codec登记变为通过。

## 2026-10-11 已资格元素 Buff 的高级绝对通道

沿用同样本S57191自身浮点数组：元素e=0..6的自身技能伤害key1101+e，
对目标元素伤害key1094+e，元素承伤key1262+e；单位为现有合格生产者的百分点，
不乘100，不与基础六轴1337..1342混用。冰雪e=4分别为1105、1098和1266，
对应当前目录文本9603、5679和9211；各属性由独立通道供给，不根据中文名称重解析效果。
当前运行宏2142/2050已准入元素1..6；登记数组0槽不代表新增物理分支支持。
各实例实际贡献由统一属性快照汇总，来源移除和到期发送当前完整绝对值（包含零）。
未知面板定义与暂无显示槽的元素暴击/暴伤不发送假零或借用普通暴击行。
映射、MCP原件、正式TCP及运行状态见[面板接线修复](../../../implementation/combat/buff-player-panel-20261010.md#2026-10-11元素-buff-面板接线与施法断线)。
