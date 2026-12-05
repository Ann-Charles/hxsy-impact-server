# 自身任务道具施用与事件生产链（2026-10-11）

状态：MCP恢复后已补公共施用、2051普通玩家移速、场景删除Buff、事务事件回执及有限Buff重登恢复。
真实3237/30300资源TCP测试通过，包括交付后出现3238。客户端操作观感仍需实机验证。

## 日志根因与当前资料

角色2在10:53点击村医卡普10215，日志反复出现
`mission=3237, Objective/1/CheckBuff: Buff effect=45134 producer: slot1: command-2051-consumer-unavailable`。
阻断来自真实生产能力缺失，不能仅放行任务预检。

```text
C_Item30300(type57/useFlag/target2/cast15) → effect45138 → 1076(map2,event1)
S002/event1：任务3237进行中
  GiveBuff(13,0,45132,4)，GiveBuff(13,0,45134,36000)
  ScreenMessage20640，MonsterAction(10,823,20215,3,0,0)，TriggerEvent(12,2,0)
S002/event12：等级条件
  GiveBuff(13,0,45414,2)，ScreenMessage20702，DeleteBuff(13,45132,0)
CheckBuff45134 → Ready → 交付回收45134 → 后继3238
```

30300资料名为「醒腦藥劑(限定)」，沿用用户所称“止痛药剂”描述问题。
45134是2051(p1=1)，404是冲突组，不是事件号。CheckBuff参数20207不是施用目标。

生产数据仍从规范只读Catalog读取，没有道具ID白名单或并行资料副本。
清点212种type57/自身/直接1076道具，其中50种有非零施用、80种被67个任务直接发放。
**完整资格目前1/212**：其余有控制参数、技能上下文或事件图缺口，不能称为212种已接通。
纯单宏2051的其他合格定义1351条，另以10003、10015验证公共添加与到期回滚；不等于1351个完整任务可玩。

## MCP证据

恢复后执行各端点ida:check，核对模块和输入哈希。原件在
`work/exports/18.0.1.58_21b311448cd9/quest-self-item-20261011/`。

| 样本 | SHA-256 |
| --- | --- |
| Impact18.0.1.58 game.bin，13336 | `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| 当前packageindex | `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |
| V15 ZoneServer，13338 | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` |
| V15 MissionServer，13339 | `b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b` |

V15业务参考，不能替代当前协议证据：

- `64CA90 CEventUseItemTime`：原值/10秒，余数乘100000微秒，15对应1.5秒。
  `4C4A40 DoUseItem`建立施用控制与排期；`64C7E0 Execute`到期检查控制、槽位物品和使用条件，
  再调用`4A3100 DoUseItemToSpell`及`48A1F0 DoUseItemAfterCheck`。
- `B13CE0 CEC_ItemTriggerEvent`提供地图/事件路由参考。
- `AD6870/AD6E80/AD6BB0 AttrMovement`初始化/执行/回滚；`97F9F0 CCharFormula::Movement`普通未骑乘分支：
  主百分比限制50..9999，除100，未骑乘上限10；叠加二级率后限制50..5000。
  本批仅接p1；p2固定速度、p3二级率、装备移动与骑乘仍未接。
- MissionServer `55FFE0 TC_Event_DeleteBuff`：selector13向自身发送`remove_enchant effect 0`。
  复用已研究的Zone `91FE00→A3DF00`删除链及现有公共回收入口。

Impact当前映射：

- factories `1410F6F70/1410F7090`，读取器 `1411439D0/14112B7C0`；注册匹配34132和50777。
  34132 body=`u32 actor,u32 item,u32 durationTenths,u32 context,u16 container,u16 slot`；
  50777 body=`u32 actor,u32 item,u8 flag`。
- 分发 `14116F570/14116F590`，bridge `140434360/140434570`更新读条、背包施用态及UI标志31。
  `140476230/1404762B0→14052C460/14052C4A0`处理角色动作。
- `14108C810`正ID玩家S57191/key2写缓存+84，经bridge616及actor虚函数352，setter `1403F2090`乘0.01。
  复用现有MovementSpeed数据出口。
- 自身请求context取0、结束flag取0；移动/受伤/死亡/控制改变/其他主动动作中断为本地候选策略，
  未宣称复刻V15全部中断条件。

`client-cast-slots.json`一段vtable列表受MCP Python作用域影响无效，采用修正后的
`client-cast-slots-fixed.json`逐项读取。其他主要原件：`zone-cast-asm.json`、
`zone-speed-formulas-full.json`、`mission-delete-body.json`、`client-cast-action-state.json`。
来源字段/布局/哈希在`audit.json`，仅作为审计产物。

## 公共实现与事务边界

- ClientSelfEventItemCatalog按资源类别编译1076完整事件闭包，未知参数/跨地图/运输副作用拒绝。
  ZoneSession.SelfEventItems使用场景时钟；开始不扣物，到期复查实例、槽位、生命、地图、任务条件、CD。
  读条时拒绝重复和其他物品请求，取消既有普攻；移动等主动动作中断读条。
- UseSelfEventItem在同一SQLite事务内通过InventoryConsumptionStore扣物、登记CD及独立事件outbox。
  提交后使用InventoryStatePublisher，发送失败不重做扣物。
- 事件复用SceneEventSchedule/Executor、公共角色动作、Buff与属性出口；CheckBuff读取实际已提交事实。
  Event_DeleteBuff复用带删除授权的TryCommitPlayerHealth，与持久记录删除共享场景提交范围。
- 2051/p1进入PlayerAttributeMacroFactory的movement.rate，添加、叠加、到期、回收共同更新速度。
  玩家基础速度未知、非玩家2051生产者拒绝，避免只生成图标而漏算效果。
- schema18新增物品事件outbox，schema19新增character_scene_buffs有限自身Buff检查点。
  期间另一轮运行更新已使用schema18，所以新表独立迁移19。
  Buff通过公共提交回调保存绝对UTC到期时间，重登只恢复剩余时间；RecycleBuff在奖励原事务内删除检查点。
  未完成回执可重放控制/展示，尚未实现任意奖励事件的恰好一次执行。

## 定向验证与剩余边界

- 真实3237 TCP：接取30300、原生1.5秒读条、移动中断、重复点击隔离、到期扣物、event1/12、
  2051实际移速、CheckBuff Ready、用药后重登、交付回收及后继3238。
- 同类当前10003、10015通过公共添加和到期回滚；212道具逐项输出资格缺口。
- 直接回归包括任务Buff原子回收及TCP、普通道具路由、属性工厂、货币/业务迁移、原有剧情及任务锤。
  日志在work/logs/20261011：self-item-reentry-check.log、self-item-family-final.log、
  self-item-direct-final.log、self-item-regression-final.log。
  中间回归发现并修正场景Catalog过早初始化和新增属性通道测试计数两处问题。
- 未运行全量检查，TCP自动验证不等于用户实机验收。
- 尚缺带技能控制参数的自身道具、更多场景宏、2051固定/二级速度及骑乘等分支。
  受伤中断目前比较tick所见HP，未覆盖两tick之间受伤后恰好补满。

## 运行更新（11:15）

- 业务库在线备份：`work/runtime/sqlite/backups/impact-before-self-item-schema19-20261011-111512.db`，quick_check=ok。
- 新运行PID36612；DLL SHA-256 `FC47353236E543F6C275A93648F2D4E8196B6BC43A2F8503DADC33C65F712169`，与运行指针一致。
- 启动日志`work/logs/20261011/local-server-111526-003.out.log`，stderr空；6545..6548监听，实际schema19且新增表存在。
- 原角色任务与物品未人工修改。角色2尚未接取3237，没有已耗药的历史事件需要修复。
- 迁移定向用例补齐18→19、保留未完成事件及幂等；历史降级夹具同步移除新增表，最终通过。
- 21个本批服务端文件的server:reuse:check通过（未新增已确认字段，不运行数据库全量命名检查）。
- 服务停止后立即启动第一次命中旧PID尚未退出的保护检查；确认旧进程及监听消失后重新启动成功，未绕过PID校验。
