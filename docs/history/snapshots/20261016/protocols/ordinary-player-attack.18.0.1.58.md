# 当前玩家普通攻击命令 C31053

状态：当前注册、普通点击生产链与5字节载荷已确认；命令模式只部分确认。
本地服务已接入 mode0 的无主武器初始角色→普通 type5 生物攻击，以及 mode2 取消；
按当前玩家模型动作切片提交 HP、仇恨与死亡，并发送 S219/S53742。完整武器、效果与奖励仍待移植。
它与技能请求C59811分开，任何客户端字段都不是服务端计算伤害。

样本`game.bin`，base`0x140000000`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
本批先检查13336，再通过MCP核对实际模块/完整哈希，原件和有界消费链见
[当前请求研究](../../../implementation/combat/player-ordinary-request-b19-20261009.md)。

Zone ordinal5，wire31053（0x794D），注册`14114BA82/14114BA8C`，ID global`14174C14C`，
factory`1410C0D90`。真实玩家输入vptr`1414CC6C8` slot144→`1404780E0`，
普通敌对点击调用`1404E9D00(self+80,target)`；实际action构造`1404E88D0`、embedded+976的vptr`1414CC148`，
普通执行slot0`14052FC60 → 14038CC90 → Zone14107EB40 → writer140385160`。

| Body偏移 | 类型 | 语义 |
| --- | --- | --- |
| 0 | u32le | 目标运行actor ID，负号路由的biology高位保持 |
| 4 | u8 | 原始Mode，不当作伤害、技能ID或成功标志 |

body必须精确5字节，包含消息ID共7字节；任何缺字节或尾随字节拒绝。
当前普通点击生产mode0；命令state1/5可生产mode1，业务含义尚未全部闭合；
清选／换选路径发target0、mode2，`14052E690`取消分支也能发非零目标、mode2。
因此mode2不限制目标为0。mode1及其他Mode原样保留，业务含义未映射时返回明确失败。

本地`CombatRequests.ParseOrdinary`保留u32目标及全部byte；`ZoneSession`要求scene-ready，
重新核对目标可见、租约、存活、incarnation、距离、当前进攻缓存和装备资格。
成功起手由实例调度器执行真实命中切片；mode2只取消本租约尚未结算的切片。
业务校验失败发送通用S1978(requestId31053,context0)，未获得成功资格时不扣血或消耗物品。
已完整核对的失败network`14107BC80`和自身`1403CDE00`没有C31053对应分支，
因此这条通用失败不证明普通动作清锁、专用错误文字、ACK或停止重试已完成。

V15旧PC template5/wire70的ZoneServerMeleeAttack真实Execute`764600`与当前同职责，可登记业务对应。
旧消息格式、模式、武器公式和地址不作为当前协议证据，玩家专用算法另见B19 V15报告与
[接入汇总](../../../implementation/combat/player-ordinary-attack-adaptation-b19-20261009.md)。

当前成功范围和完整剩余链见[玩家普攻接入](../../../implementation/combat/player-ordinary-combat-adaptation-b20-20261009.md)。
无主武器分支的耐久 no-op 由最新权威库存显式确认，缺失适配器不视为成功。
资源静态解析及传输短检查通过；真实客户端起手、飘字、连续攻击和死亡表现仍待验收。
