# 实机购买武器导致普攻、狂斩共同失败（B26）

> 2026-10-09 文档校正：下文Field58=0是故障时库存快照，已由[B27](../../research/impact/client-entry-durability-crash-b27-20261009.md)修正为耐久实例模板最大值；不继续按0创建装备。斧family1320只有start/end的缺口后续通过[B26当前默认动作回退](../../research/v15/v15-player-kfm-fallback-b26-20261009.md)限定处理，不代表全部模型动作已可用。

日期：2026-10-09。此记录针对用户“选中敌对怪物不能普攻，技能点了也未释放”的实际请求；
静态物品及协议证据只来自当前Impact资料库与既有同样本MCP结果，V15控制流仅作业务参考。

## 已确认：共同阻断在已穿戴物品的品质组合消费

真实业务库只读检查：角色1为class4、level1；group0/slot5已穿戴实例7、模板110178，
数量1、耐久100、Field58=0、品质4。六项独立品质依次117/120/117/114/113/113；
四组合槽为2165/0、753/110、378/119、0/0。模板、等级和耐久不是本次失败原因。
保存Profile的CurrentHp/MaxHp为348/351，SurvivalGhostMode与PacketField176均65535，
ActorFlags=0x01010000；没有已死亡或幽灵输入状态的共同阻断。

实际原始日志`work/logs/20261009/local-server-143624-382.out.log`：

- 14:45:13–26收到C59811，skill51501、target0xC00000C4；每次拒绝原因明确为
  `Equipment quality combinations need their separate attribute/effect composition.`
- C31053实际mode0请求到达；mode2单独执行取消。mode0的真实武器资格同源失败，
  随后的旧空主武fallback把原因覆盖为`An equipped main weapon requires ... adapter`。
- 已经通过当前AOI、存活敌对biology、combat/AI资料的前置校验；
  日志没有证明本次发生OutOfRange、未知主武动作或未学习51501。
- C18447仅报告选中目标；C37008已由当前证据映射为朝向报告。
  不能把这两者当作实际攻击请求。本轮C31053/C59811都已真实收到。

原因是先前商店接通了生成、保存、穿戴及原生物品codec，但整套装备贡献尚未消费四词条槽。
移除拒绝而按零词条结算会丢失真实暴击/速度等贡献，因此需要接入资料驱动的组合消费。
该工作由既有强化聊天协作完成，独立模块使用当前`ClientEquipmentQualityComboCatalog`。
组合原21由当前客户端`1404BE6B3..1404BE6C0`写入实例+344，最终接口保留为
AttackAttribute；实际2165值为1。品质/组合贡献与当前字段证据见
[完整组合消费](quality-combo-combat-adaptation-b26-20261009.md)。
不将中间源码的暂名NameParameter当作字段语义证据。

## 已确认：真实body2还有空命中动作选择阻断

上述共同资格修复后，实际体型bits36..37=2选择`char/l.kfm`。
当前斧type9→family3→1320映射沿用当前`1403558D0/140356D40/1414CBCE0[3]`；
但规范Motion中`l/1320`的KEY_INFO为DB22654，声明2个key，实际只有
DB78044/start/0与DB78045/end/1.466660，没有支持的hit。
这使原严格切片构造仍拒绝；失败重现日志为
`work/logs/20261009/combat-live-b26-l-body-intermediate-r2.log`。

V15`CCharKfm.GetAttackIDCut@56A2D0`在命中vector为空时改用默认vector第一项，
同时改显示motion_id；`Integration@56A510`唯一默认项为1020。
[完整V15证据](../../research/v15/v15-player-kfm-fallback-b26-20261009.md)区分了此业务与旧基类人工追加key。
当前默认映射由`1404E6190/1404E6F20`写family0、`1404E6230`及
`1414CBCE0[0]=1020`闭合。规范`char/l.kfm`有真正action1020、attack01/sequence0，
`Motion(l,1020)`有hit=.627868、end=1.133335。

玩家catalog因此仅对已资格、确有当前registry/timeline但无支持hit的所选动作，
按V15流程重新选同体型的默认1020及整份时间线；武器数值、攻速与射程保持已资格结果。
显示S219也使用1020，不保留1320借用他动作hit；g/1320有hit仍选择1320。
未知action或缺timeline仍报告原action身份，默认也无hit仍拒绝，generic AI未增加回退。

## 已确认：保存字段的确定性TCP成功链

`PlayerTargetSkillSessionTests`新增实际投诉复现：使用当前store514/native index2真实购买事务，
在隔离测试数据库中将生成字段固定为上述已保存实例值，避免随机词条掩盖问题。
不会修改真实角色、规范资料库或生产随机规则。

实际ZoneSession及加密TCP测试覆盖：

1. bag→group0/slot5，原生move ACK先于权威格位及S8825属性。
2. C31053 mode0→当前l/斧1320空hit→同l默认1020→S219起手，
   用该当前hit截断为6tenths，按共享时钟派发真实命中及HP下降、S219结果；
   一次普通资源提交使耐久100→99，保存的六品质与四组合槽保持不变。
3. 独立同负载角色C59811/51501→S40994与S16863、动作2029；
   实际角色body2选择l模型，当前literal hit=.078秒，V15整数tenths适配为0，在下一次dispatch执行；
   既有g模型检查仍独立保留700ms，不能跨体型套用时刻。
   起手时不扣耐久，首hit才扣一次耐久并发送HP、S8941及库存。
4. 立即重复技能失败原因为真实Cooldown，未改变资源或重复伤害。
5. 重登下发保存的原生装备最终状态；保持耐久及品质组合，Fury使用新租约初值。

首份成功日志`work/logs/20261009/combat-live-b26-before.log`的文件名含before，
但其编译已包含同步中的新组合消费者，**不能当作旧实现基线**。
中间g体型会话日志为`work/logs/20261009/combat-live-b26-full-session.log`，
不能作为真实body2最终资格依据。最终同步源码会话短检日志为
`work/logs/20261009/combat-live-b26-l-body-final.log`。
独立runner位于`work/tmp/combat-live-b26-20261009/`，构建隔离至同名work/build目录。

## 范围与待验证

最终检查覆盖当前一级class4、真实购买及保存组合的body2普攻、狂斩起手、hit、伤害、HP、耐久、通知及重登链。
运行结果见上述最终日志；阶段统一check仍由主流程收口。
新服务端实际客户端模型动作、飘字和技能按钮反馈仍需用户重登观察。
横扫斩51502及其他已登记技能的完整行为属于既有缺口，不因51501成功一并认定完成。
本次未追C25209的完整语义，也未把它归为共同阻断。

原21攻击属性保留在组合贡献及主武能力中。V15值1..6产生的AttackType为32位0x08000001，
当前S219字段是16位，不能直接截断或套位。当前MCP只读补查`1404DD950`、
`1404D3C40`、`1404E1DD0`、`1404DD490`、`1404E2970`完整消费者，
尚未找到该旧32位表现输入到当前16位flags的明确映射。
普攻继续已有已证的命中/暴击/未命中结果位；元素专属表现映射作为准确缺口，
不因此阻止已资格的真实数值与成功回包。51501当前skill元素0没有武器元素匹配加成。
新结果消费者响应保存在
`work/exports/18.0.1.58_21b311448cd9/combat-live-b26-20261009/`，全部核对13336实际模块及完整hash。

当前Impact模块`game.bin` SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；
资源索引：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
规范库`work/runtime/sqlite/impact_client_18_0_1_58.db`只读使用，未补新的协议猜测或并行数据源。
当前动作及回包沿用[完整请求链B23](four-request-chain-b23-20261009.md)、
[主武与原子耐久](../items/main-weapon-combat-adaptation-b23-20261009.md)和
[当前技能输入](targeted-skill-current-inputs-b23-20261009.md)的地址/样本证据。
