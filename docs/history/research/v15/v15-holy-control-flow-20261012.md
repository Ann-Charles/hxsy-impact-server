# V15圣剑、范围子效果与弹跳控制流复核（2026-10-12）

后续用户已授权实现及运行更新，见[当前Impact公共接线](../../implementation/combat/holy-v15-flow-adaptation-20261012.md)。
本文“只研究／待实现”描述本批研究时点，不代表后续交付状态。

## 样本、访问与边界

用户开启V15 MCP并授权核对三个技能的实现。本批通过
`uv run --frozen task ida:check -- --port 13338`检查独立ZoneServer端点，
同端点核对模块ZoneServer、ELF64 SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
下列V15地址为VA，RVA=VA−0x400000。

当前Impact另执行默认ida:check并通过13336核对game.bin SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
静态定义仍来自规范SQLite，资源索引SHA-256
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
V15状态机与顺序可作为业务参考；旧偏移、字段、消息编号不直接套入Impact。

原始MCP输出在`work/exports/v15-holy-followup-20261012/`。
部分函数反编译失败，后续通过同一13338端点读取汇编；没有改类型、修补分析或读IDA数据库绕过MCP。
初次符号查询因py_eval作用域失败；修正为循环后以identity-symbols2.json核对实际样本。
assembly-and-spell-symbols.json的大段stdout被显示截断，不用该缺尾输出作汇编证据；
随后按地址区间拆分到chain-next-a/b、chain-hit-a、selection-mode4、targets-asm等文件。

## 已确认：圣能准备不是普通出招的同一入口

`ISpell::OnCast@AA47D0`：selector8按当前角色圣能1000及输入标志决定准备，
`AA4C2A/AA50C4/AA50E0`构成该分支；准备阶段建立
`CEventSpellBurstCharging@AA50AF`，即时路径直接调用OnCastDown／OnBlast。

`CEventSpellBurstCharging::Execute@D0E830`：重新绑定参与者，核对死亡／施法状态，
在有效爆发路径ResetCharacterBurst，查主技能变量映射，通过
`ISpell::CastExtraSpell@D0EA36`产生子技能；不是仅把主技能动作数字换成子技能动作。
晚到／无效状态清掉原事件与角色当前施法对象。
原件：on-cast.json、burst-event-asm.json、blast-charge.json。

已确认的出招公共顺序：

```text
ISpell.OnBlast:
    绑定参与者并选取实际技能资料
    预检效果条件和位移命令
    ExecuteMoveCmds(caster, victim, coord, level)
    失败 -> 中断返回
    OnBlastLockMultiTarget / 确定动作与目标坐标
    NotifyBlastToSelf(action)
    NotifyBlastToOthers(action)
    登记KFM命中事件与技能冷却
```

位移调用`AA11AE`，成功跳回`AA0DE8`；自身／旁观出招通知在`AA0FB8/AA0FCB`。
CSpellToLife虚表`113A460`的地址点+88/+90分别是
NotifyBlastToSelf@AB93B0及NotifyBlastToOthers@AB8C10。
原件：move-notify-order.json、blast-move-order.json、move-command-executor.json。

`CEC_DistanceGoto::Init@AEF850`另读模型开始／结束动作到命令+32/+36，
`Execute@AF0B70`传入生命实体Goto；角色虚表+100调用
`CCharacter::Goto@A1E980`，再编码运动通知。
这些是V15内部展开后的参数，不能把它们直接当作Impact原始1802的P5/P6。

## 圣裁与当前实现的差异

当前资料确认：普通52603动作2125、准备动作451；子技能51166动作2136；
两者当前1802参数同为0,3,50，公共解码均为mode108。
用户已确认普通态动作正确，普通态必须保留。

当前ZoneSceneRuntime.RefreshAsync先遍历PlayerSkillEvents发送S16863／S42606，
后遍历WorldEffectEvents发送S44113。即使领域层调整入队顺序，发布器仍会重排。
这与V15“先位移通知、再剑技出招通知”的顺序相反，属于已确认实现差异；
它是否就是爆发画面的全部根因仍待实机。

上一批爆发位移明确2136的处理是候选补丁；本批证据不能让它自动升级为完整修复。
下一次适配应把爆发位移事件与cast身份关联，在同一连接上保持位移→出招顺序，
并核对准备主技能→真正子技能的对象切换。不能只调Domain入队顺序，不能改变普通态字段或顺序。

## 已确认：霜冰范围分发按目标筛选、逐个执行

`CZoneServer::GetEffect2Targets@61F500`的mode4/11入口为`61FE1C`：
按施法者坐标及命令半径搜索场景网格，检查生命对象类别、拒绝状态／特殊对象，
按FriendType调用关系谓词，再经CloseEnough核对距离后加入列表。
`61FEA7..61FEFF`是拒绝／关系分支，`61FF0F`为距离判断。
原件：mode4-address.json、selection-mode4.json。

`CEC_Effect2Target::Execute@AF7090`先选目标，再对列表中每个目标构造独立参数，
于`AF71F8`调用EffectToLife。返回空不会直接中断其他目标，继续`AF7218`循环；
目标模板／状态不允许的分支也跳至下一目标。原件：targets-asm.json。

伪代码：

```text
targets = SelectByModeFriendshipRange(caster, mode, friendship, range)
for target in targets:
    if target模板／状态禁止: continue
    child = EffectToLife(继承等级与施法者策略, target, effect, duration)
    if child存在且需标记: 标记child
return 正常分发结束
```

当前根51167通过1084挂自身51173；当前51173含7004首次范围子效果、
7001周期范围子效果，子效果52614走追加伤害。这仍是当前资料及已有候选阶段策略，
本批没有证明V15同ID资源与当前一致，也未把V15局部目标失败等同当前“可忽略资料缺口”。

运行中19:17:55的DamageOnce拒绝记录证明那次领域整批被当前目标资料资格拦截。
当前已部署的怪物类别过滤修正了交互物也带offensive位的问题；
仍需核对真实失格对象、领域首次／周期触发及状态发布。
不能用V15按对象拒绝的流程掩盖当前未实现宏或普通怪物资料缺口。

## 已确认：真正弹跳有逐跳通知，S42606不是该通知

V15 `CSpellToChain::GetNextVictim@AAB1F0`：
从上一目标坐标读取链范围参数并作CircularRangeSearch，过滤已命中对象、
场景物、关系／施法资格，计算距离，选最近合法目标。
`AAB340..AAB34C`排除前序目标，`AAB374`调用CanCastTarget，
`AAB3C9..AAB3DF`比较距离，`AAB513`检查IsSceneObj。
选到下一目标后，非预选路径于`AAB4A0`调用NotifyBlastByChain。
原件：chain-next-a.json、chain-next-b.json。

`CSpellToChain::HitTest@AAB690`不是一次对全链同时扣血：
保留当前目标、下一目标和链计数，并使用累计时间／行进距离判断是否到达下一处理时机。
`AAB790..AAB7BB`有时距门，`AAB81D..AAB843`递增并检查链次数。
完整后半段仍待续查，不能凭本批片段宣布其全部停止条件已经读清。

首次自身出招：`NotifyBlastToSelf@AAAE00`产生ClientSpellBlastOK。
后续每段：`NotifyBlastByChain@AAABD0`以上一目标为来源、下一目标为目标，
构造ClientSpellBlastToLife，对可见者广播并通知对应玩家。
原件：chain-start-self.json、chain-blast-notify.json、hop-serialize.json。

V15虚表身份已核对：

| 地址点 | 真实类 |
| --- | --- |
| FCDFF8 | ClientSpellBlastOK |
| FCE1B8 | ClientSpellBlastToLife |
| FE8F78 | ClientMultiSpellBlastOK |

ClientMultiSpellBlastOK由CSpellToLife.NotifyBlastToSelf@AB93B0的多目标分支使用，
不能因其载荷含演员数组便认定它是弹跳专用消息。

Impact独立确认：S47988 reader`14113DD50`按cast、skill、source、源XYZ、target、
目标XYZ、action、末字节读取；bridge`1404371B0`查source演员，并把target及目标XY
传给组件`140473880`。当前MonsterSkillEventPackets已经使用该同格式入口。
这是逐段来源→目标表现的当前候选映射，仍需验证其对怪物作为“上一跳来源”的渲染。
S42606的当前桥则进入MultiSpell完整出招，与V15MultiSpellBlastOK相似，
此前称其为“原生接力目标消息”应更正为“多目标出招候选”。

当前shape9提前锁定全链，各命中键批量处理全部目标；它与V15逐跳状态机存在明确差距。
需要以当前资料接入逐跳进度、上一目标／下一目标通知、计数与停止条件，
再复用现有伤害／Buff／资源入口。仅把多目标数组一次发出或补同刻的多段通知，
都不能视为完整弹跳适配。现有半径和追加次数仍为Impact候选，不能直接套V15旧偏移。

## 本批产出与状态

本批只复核MCP证据、当前源码和资料，未改业务源码、未编译、未运行测试、未重启服务。
当前运行PID40528不变；圣裁普通態保持原实现。
待实现／验证：爆发位移与出招的连接发送顺序、当前逐跳状态机与S47988分段发布、
霜冰领域首次／周期及目标资格的实机核对。新证据不覆盖已有实际验证记录，
也不宣布三个画面问题已修复。
