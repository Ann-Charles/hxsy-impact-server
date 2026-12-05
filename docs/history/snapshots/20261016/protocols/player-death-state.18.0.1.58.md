# 玩家死亡状态与窗口通知

当前样本：Impact `18.0.1.58`，`game.bin`，base `0x140000000`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
本文地址仅适用此样本；通过 `127.0.0.1:13336` IDA MCP 核对，无 V15 协议推导。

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

## 本地接入与边界

`ZoneSceneRuntime` 只对已经注册的自身准确租约发布：实际 HP差和致死攻击结果 →
S44113 Stop(finalXY, mode101) → S63709(ready flags | mask1, byte4) →
S22629(dead actor, actual killer or0, byte0, word0)。byte0/word0 是普通死亡的本地适配政策，
依据上述已确认消费者，不宣称为官服抓包结果。

保留 ready flags 的其他位，不把玩家当负ID生物；重复刷新不重发。已死亡玩家重新建立自身
视图时补死亡状态和窗口，但不重放旧 HP伤害。过期租约不能给替换登录发布状态。
其他玩家尚无合格外观注册，因此不向未知玩家广播；玩家不会进入怪物500ms尸体清理。

共享 HP0 即权威死亡。玩家移动返回拒绝并保留原位置，依旧发送真实位置 ACK 与 Stop；
跳跃高度报告忽略，动作请求发送既有失败回包。普攻与技能先检查来源存活，拒绝不会重建
装备属性、扣耐久或开始动作。HP提交保留当前死亡事件与击杀者，显式恢复HP会清当前事件。

内部显式 HP恢复只清 S63709 mask1。后续已接入[普通附近复活与死亡重登](player-revive.18.0.1.58.md)：
C9356 mode4、当前资料安全点、1HP及位置同事务、S57178原生窗口关闭与输入恢复。
原地/物品复活和跨图迁移仍未资格化；真实动画及窗口仍需实机验收。
实现与验证见[玩家死亡修复](../../../implementation/combat/player-death-repair-20261010.md)。
