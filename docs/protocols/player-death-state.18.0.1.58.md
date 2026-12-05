# 玩家死亡状态与窗口通知

适用Impact `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`。正文偏移不含消息ID；多字节数值按已核codec解释，未知字段/枚举不扩大命名。

本页维护当前线格式和消费者边界。实现职责与成功范围见[模块说明](../modules/combat.md)，运行、测试和实机分别见[模块状态](../project/status.md)。新IDA查询使用[当前LAN端点](../project/ida-mcp-endpoints.md)，历史端点/样本不回填。

## 已确认的两条消费链

HP key0 的 S53742 只更新 HP。玩家死亡动作依赖 S63709 的 ActorFlags mask1 上升沿：

```text
S63709 -> 14040CD40 -> own virtual144=1403C7760
 -> 1403491B0 -> 1403EC350 -> manager virtual48=140471E20
 -> byte304 |= 4; clear pending actions
 -> own manager virtual208=1404E64B0 -> native action201/202
 -> model 140457C30; register action mask2048
```

玩家 getter 与怪物 getter 不同：`1404E64B0` 在 manager+296 非零时返回202；flags 含
`0x200` / `0x20000` 时返回201，否则从 `1414CBD38=[201,202]` 随机选择。
服务端只发送死亡状态，不硬编码死亡动作。

另有 S22629 的死亡业务通知，不能用怪物尸体移除替代：

| Body偏移 | 类型 | 消费 |
| --- | --- | --- |
| 0 | u32 | 死者 actor ID，消息对象+32 |
| 4 | u32 | 击杀者 actor ID，消息对象+36；未知时本地发送0 |
| 8 | byte | 分支标志，消息对象+40 |
| 9 | u16 | 独立窗口参数，消息对象+42；非零转 ReviveMenuUI1074 |

含 u16 消息号共13字节，无额外对齐字节。证据：注册 `141151B9E` 参数`0x5865`，
返回编号写 `word_141F5E9F8`；descriptor `14109E1B0`、factory `1410D4250`、
reader thunk `14112D628 -> 14112D640` 按 DWORD/DWORD/BYTE/WORD 读取。
handler `14116D550` 更新正 actor 缓存 `14108BF10` 的 flags mask1，随后通过 secondary
vtable `1414C5CF0+112` 调用 `14041F640`。

桥接将现有 actor 的 manager flags OR mask1；自身分支由 virtual160 `1403C5470`
进入 `Player Die`，清攻击目标、施法栏等状态，并向 `ReviveMenuUI` 发1001。
map 类型11等客户端特殊路径可抑制普通窗口，不为其伪造额外消息。
byte 的 mask2 会设置自身+1672 mask8，从而抑制窗口；mask1选择直接 Die 分支；
mask0xC与击杀者存在相关的朝向/镜头分支关联。其他完整业务含义未命名。

## 证据与历史

字段、地址、原始导出及未确认语义保留在本页与[整理前完整记录](../history/snapshots/20261016/protocols/player-death-state.18.0.1.58.md)。原失败、旧验证、旧部署、历史实现与当前支持分开保存；本次整理没有重新执行IDA、业务测试或实机验收。
