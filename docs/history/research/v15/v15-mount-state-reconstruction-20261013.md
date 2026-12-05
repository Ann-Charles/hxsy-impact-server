# V15 骑乘状态机参考

日期：2026-10-13。**本文只记录V15候选业务，当前Impact协议/资源/字段仍见[当前研究](../../implementation/scene/mount-system-research-20261013.md)。**
V15 ZoneServer ELF64，base `0x400000`，SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
分析前`uv run --frozen task ida:check -- --port 13338`通过；查询均经同端点MCP核对模块和哈希。
原始材料`work/exports/18.0.1.58_21b311448cd9/mount-research-20261013/v15-*.json`，包括失败的反编译和完整汇编。VA仅适用该样本，RVA=VA−0x400000。

## 调用链

| 函数 | VA | 已读范围 |
| --- | --- | --- |
| ZoneServerMountsEquipmentRide::Execute | 0x769920 | 请求资格、卸旧状态、装备来源与效果应用 |
| CEC_Ride::Init | 0xB27820 | 完整六参数解析 |
| CEC_Ride::CanExecute | 0xB275B0 | 玩家、死亡、形态与动作资格 |
| CEC_Ride::Execute / RollBack | 0xB287A0 / 0xB28790 | SetState(pic) / SetState(0) |
| CEC_Ride::SetState | 0xB27DB0 | 反编译在B280E2失败；完整汇编读清普通骑乘/解除/乘客清理主链 |
| CCharacter::CheckCanRide | 0x9CDE00 | 当前骑乘物品对目标地图类别的检查 |

## 请求流程（已确认V15）

```text
找到当前会话角色
功能开关84开启，距上次请求至少1秒
记录请求时刻
RemoveEnchantByState(9)
若请求为下骑：结束
若上骑：
  当前node存在且非水域，否则提示5331
  当前装备组0/4/5的槽16取得物品，否则提示1987
  取得物品完整参数1列表，依战斗和地图类别逐项校验
  用参数0解析效果，EffectToLife(..., -2, 1)
  保存骑乘装备实例引用和模板引用
```

旧端先卸掉状态9再做上骑资格，失败可能使原骑乘先结束；不得无证据称其为跨数据库原子事务。
参数1的3为战斗限制，4为副本/家族图谱，5为竞技/战场/家族场，6为城镇/野外，7个人空间，8天空塔，9家族副本。
这些是V15名称；当前Impact已单独读取对应数字消费者，其中新增地图类别不能按旧端名称推定。

## CEC_Ride 六参数（V15完整解析）

| 参数 | 旧对象位置 | 行为/确认边界 |
| --- | --- | --- |
| 1 | DWORD+16 | 非零骑乘PicID，零初始化失败 |
| 2 | BYTE+20/+21 | 允许0..3；3转模式1并设置额外bool。模式枚举完整命名待核 |
| 3 | float+36 | strtod解析，应用到角色ride_attack_range |
| 4 | BYTE+23 | 写角色+0x1350；更深业务含义待核 |
| 5 | BYTE+22 | 乘员向量容量；signed byte<=0时改1，首位填驾驶者ID |
| 6 | BYTE+24 | 原整数>0转bool，写角色+0x1351；更深含义待核 |

本轮当前物品引用中2134参数5有空/1/2，商城74条为2，适合作为双人容量候选；当前座位容量仍需客户端完整消费者/实机资格。
当前2134参数2的3与旧端mode3有资料对应，但不能把旧对象BYTE偏移或旧网络编码搬入Impact。

## 上骑/解除状态与发布（已确认V15）

CanExecute要求普通life args、玩家kind7、非死亡、存在效果，排除两种形态；未骑时检查CanDo(action9)，另有虚槽776拒绝提示1929。
上骑SetState调用LifeEntityDo(action9)，AddStateEnchant(9)，写rideId、若干模式/行为位、尺寸来源及攻击范围；建立容量个零成员并以自身ID占第0项。
关联的源神工作状态也会调整，本次没有将其扩为当前源神业务。

解除SetState调用LifeEntityRemoveDo(action9)，清rideId、实例/模板引用、模式/范围和共乘列表，调用Carrier.Clear。
驾驶者解除时逐项取得共乘角色并UnCoRide；乘客解除时从驾驶者Carrier移除、将其原座位置0并先发布驾驶者列表更新。
退出流程还包含特殊骑乘/源神分支，不能仅靠一个bool覆盖所有状态。

普通上/下骑最终构造ClientModelModify(mt=2)，先NotifyClient自身，再BroadCastToCanSee可见者；计数与完整成员向量由状态生产者提供。
部分mode分支另外以mt=0x4000同步模型修饰，再进入骑乘模型发布。当前线格式已独立映射S38006，旧mt参数不作为Impact裸包布局。

## 候选C#接入边界

状态放共享场景角色而非快捷栏或商城实例；复用公共Buff状态、属性移速、可见性与ActorId/Incarnation。
驾驶者/乘客关系需同一场景内一致更新，模型广播消费提交后的同一快照。物品穿戴/升华/洗炼仍走各自公共资产事务。
基础能力可先实现单人，无法解析的模式/特殊参数保持定位诊断，不按物品ID给成功例外。

升华、词条随机、选择替换、刻印和共乘邀请算法本次仅定位，未读清；状态移植和当前客户端显示均待后续实现/集中测试。
