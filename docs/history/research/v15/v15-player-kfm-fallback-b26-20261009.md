# V15 玩家普通攻击的空命中切片回退（B26）

日期：2026-10-09。状态：**V15 控制流程已确认；当前 Impact 资料映射与实机表现由战斗接入流程独立验证。**
本报告只补旧端动作选择和空切片处理，未修改生产代码、测试或运行数据库。

## 样本与证据

- MCP：`http://127.0.0.1:13338/mcp`，本轮 `ida:check -- --port 13338` 通过。
  通过同一端点读取并断言模块 `ZoneServer`、image base `0x400000`、输入 SHA-256
  `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
  下列地址均为该 V15 样本 VA，RVA=VA−`0x400000`。
- V15 ZIP SHA-256：`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
- 新响应：`work/exports/v15-server_ff7e039fe330/player-kfm-fallback-b26-20261009/`。
  `CCharKfm.Integration@56A510` 首次反编译页明确截断在901/2263行；其后按
  offset901、1501、2001读完，最终 cursor.done。另以6份只读 MCP `py_eval` 分页
  校验完整2263行，未通过直接读取 IDA 数据库补资料。
- 复用 B19 `character-kfm-attack-cuts.json` 的完整反编译和本轮139条完整汇编；
  复用 `ordinary-attack-runtime-20261009/base-kfm-attack-cut-asm.json` 的完整52条汇编。
  原始响应与新索引各自保存，未覆盖旧导出。

## 默认动作和武器动作的建立

`CCharKfm.Integration@56A510` 为全部已载入 motion 建立过滤后的 TextKey map。
`GetKeyTimeLike@568810` 在 `568899..5688AF` 对标签执行 substring `hit` 查找；
例如 `start/end` 不会成为命中切片。不存在匹配时，map 仍可以存在，但其 vector 为空。
`56889E` 实际字符串来自 `aFhit@F99244+2`，字节证据为 `_fhit\0bow\0gun\0staff\0`，
偏移2后的查找字符串确为 `hit`，不是整个 TextKey 都用于伤害。

| 装载职责 | 已确认地址 | 结果 |
| --- | --- | --- |
| 默认 attack vector | `56C0B4..56C106` | 仅 action1020 分支装入 `this+64` |
| 普通武器 family 第三项 | `56C11C..56C17A` | action1320 装入 family vector 偏移48 |
| type9→family vector | `56B22A..56B24D` | key9 指向上述偏移48 |

旧端普通攻击切片入口读取 family vector 的**第一项**，不是随机挑1320/1321，
也不是从1120、1220、1320中挑任一有hit的动作。完整 Integration 没有把1321装进
该武器 family。`GetAttackID@5675E0` 是另一条随机单命中入口；不能将它的
随机选择规则放进普通切片入口 `GetAttackIDCut`。

## 空 vector 确实回退，并改变展示动作

实际切片入口：`CCharKfm.GetAttackIDCut@56A2D0`。

1. `56A373` 读主武器槽5，`56A398` 按模板type查 family vector。
   family 非空时，`56A3C0` 把第一项action写回 `motion_id`，`56A3C4` 读取它的固有end。
2. `56A3D8..56A3F0` 按所选action复制过滤后的 TextKey vector。
3. `56A3F5..56A401` 比较输出 vector 的 begin/end。
   **回退条件是切片为空，既包括 map 缺失，也包括 map 存在但无hit。**
4. `56A490..56A4AC` 读默认 attack vector 第一项，明确写回新的 `motion_id` 与end。
   随后 `56A4B4..56A4DD` 按默认action重新查其 TextKey，并再次检查空vector。
5. 默认 vector 空、默认 key 缺失或空，以及选择后end为0时，进入基类
   `CKfm.GetAttackIDCut@56A060`。后者 `56A071` 强制action1020，
   `56A08B` 将传入 end_time 写入追加key的首时间字段，再追加一个key。
   该时间来自旧端控制流程，**不是当前资源里发现的真实hit**。
6. 正常取得有end的非空切片后，`56A410..56A424` 用
   `budget=max(5, incomingAttackSpeedTenths-4)`；仅budget小于固有end时按float32比例
   缩放key时间并向零截断。所用end已经属于最终选择的动作。

```text
keys = empty
end = 0
if mainWeapon exists:
    if its family vector is nonempty:
        motion, end = first family entry
    keys = hitMap[motion] if present  # family缺失时保留传入motion
if keys is empty:
    if default vector is empty: goto baseFallback
    motion, end = first default entry
    keys = hitMap[motion] if present
    if keys is empty: goto baseFallback
if end == 0: goto baseFallback
scale keys with selected end only when attack budget is shorter
return motion, keys
baseFallback:
    motion = 1020
    append legacy key whose time is the incoming AttackSpeedTenths
```

因此，用“保留1320展示，借1020切片结算”描述 V15 是错误的；旧端会把显示用
`motion_id` 一并改成默认action。也没有“只要动作具有start/end就算有命中”的规则。

## 当前适配边界

当前 Impact SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
本报告未分析其13336端点，不能把上述旧地址、结构偏移或base追加时间称为当前协议证据。
若当前同一个玩家模型的斧family1320只有start/end，且该模型默认1020拥有真实hit/end，
可以按已读清的 V15 回退业务选同模型1020，并连同展示action一起替换；当前资料与
客户端family/default映射需由当前研究确认。不可借另一性别或另一模型的hit时刻填充。
若当前默认动作也没有真实hit，保留该缺口；不将旧基类人工追加key冒称已确认的当前hit。

完整旧入口及本批未研究的 GetHurt 等边界仍见
[B19 玩家普通攻击还原](v15-player-ordinary-attack-reconstruction-b19-20261009.md)。
