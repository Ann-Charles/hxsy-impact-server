# 当前普通攻击表现：S219 与权威 HP

当前 Impact 18.0.1.58，`game.bin` base `0x140000000`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
当前 reader `0x141136600`；本批新消费者见
[动作注册](../../../implementation/scene/kfm-action-registry-b18-20261009.md)。
V15 ZoneServer base `0x400000`、SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，
其 A80974/943A70 起手与切片仅作为业务参考，见
[通知重建](../../../research/v15/v15-ordinary-attack-notification-reconstruction-b17-20261009.md)。

| Body offset | 当前线字段 | 本地候选使用 |
| --- | --- | --- |
| 0 | u32 source actor | 共享实例的负 signed biology ID |
| 4 | u32 target actor | 当前连接自己的完整玩家 ID |
| 8 | i32 amount | 起手总量；直接结果为该切片计算量，可能超过实际 HP 扣减 |
| 12 | u16 flags | Hit1、Critical3、Miss8是旧业务与当前表现子集的候选对应 |
| 14 | u16 action | 起手正 signed16、已登记 KFM action；每 cut FFFF直接结果 |
| 16 | u16 Field48 | 不透明，本地0 |

消息体18字节，含消息 ID 总20字节。正动作只接受1..32767，不能把 KF sequence index 当动作号。
当前 manager 构造 DWORD+120=0；`0x140471710` 通常直接接显式 action，只有 action=-1 或该 DWORD 的0x200位
才调用默认 selector。这个字段与 QWORD+112 的动作登记 mask、byte+304 的默认家族位分开。
静态 KFM→原生登记链已确认，live gate和实际KF加载仍依赖客户端实例，未做实机成功断言。

起手由当前命令 `0x1404736B0` 消费；正常结束的虚+16不显示 amount。
每个成功提交的服务端 cut 另送 FFFF，进入 `0x1404DD950` 直接表现。
S219不修改HP。当前生命值另由 S53742 的 actual final-minus-sent delta 同步，不能根据飘字重复扣血。
不合成 S45144 的 Enchant key 或效果向量；当前 raw4 死亡位未qualified，本地不下发该位。

共享实例的独立100ms timer调度，单次每演员最多一个cut；SQLite成功提交后追加cut journal。
多cut落在同一次500ms视野刷新时，连接先同步累计最终HP，再依序送已提交的S219，
并非每cut单独再扣一次HP。起手本身不提交HP。
其他玩家尚无当前连接的外观注册；广播只允许自身target lease与刷新前后均已知的biology source。
新连接从当前sequence开始；首次显示source不重播旧事件；journal截断导致落后时只补当前HP、推进游标。

算法与时间是明确本地低等级、空战斗效果、无flight候选；原生玩家普攻/技能、复杂效果及实机表现未验收。
实现与测试见[B18接入](../../../implementation/scene/automatic-ordinary-combat-adaptation-b18-20261009.md)。
