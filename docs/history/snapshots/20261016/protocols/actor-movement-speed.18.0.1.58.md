# 场景生物速度更新：Impact 18.0.1.58

日期：2026-10-09。当前 S57191 的固定布局与普通生物属性键 2 的浮点速度消费链已确认。
出生 S36124 直接发送 `float(speed)`；动态更新 S57191 发送 `float(speed * 100)`，
客户端乘 `0.01` 后写入同一个 ActorData 速度字段。两条消息不能共用未经缩放的值。
末尾 byte 的业务含义仍未知。本地编码和普通巡逻发送已接入，真实客户端变速表现待验证。

## 样本和证据范围

| 项目 | 绑定样本 |
| --- | --- |
| 当前客户端 | `game.bin`，18.0.1.58，image base `0x140000000` |
| 当前完整 SHA-256 | `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| 当前 MCP | `http://127.0.0.1:13336/mcp` |
| V15 参考服务端 | `ZoneServer`，image base `0x400000` |
| V15 完整 SHA-256 | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` |
| V15 MCP | `http://127.0.0.1:13338/mcp` |

本批当前端和 V15 端开始分析时分别完成规定的 `ida:check` 和实际模块/完整输入哈希核对。
本文复核同批已保存的 MCP reader、虚表、汇编与完整消费者；没有重新读取 IDB 或修改客户端。
当前原始证据在 `work/exports/18.0.1.58_21b311448cd9/patrol-motion-runtime-20261009/`；
出生速度和秒量纲补证在同一版本的 `patrol-runtime-20261009/`。
下列地址均是对应样本 VA，不能跨版本使用。

## S57191 注册与固定线布局：已确认

身份为当前 `Zone` 注册 ordinal 431 / wire ID 57191（`0xDF67`），方向 S2C。
版本绑定的完整注册表记录 `0x141151685` 注册调用、`0x14115168F` ID 写回、
descriptor constructor `0x1410A2E00` 和 factory `0x1410F2250`。
工厂分配 88 字节消息对象，reader 调整接口位于主对象 `+56`。
reader thunk `0x14113FB54 → 0x14113FB60` 按下表读取全部固定字段。

| body offset | 主对象偏移 | 线类型 | 当前用途 |
| ---: | ---: | --- | --- |
| 0 | +32 | u32le | 运行时 actor 实例 ID；与 Biology 模板 ID、布置 key 分开 |
| 4 | +36 | u16le | 属性键；本次确认键 2 为绝对移动速度 |
| 6 | +40 | 原始四字节 | 键 2 按 IEEE-754 float32le 消费，值为 `speed * 100` |
| 10 | +44 | u8 | `Field44`，业务含义未知；本地策略填 0 |

body 为 11 字节，加 u16 消息编号后共 13 字节，不含外层帧头/加密。
reader 的四字节读取和缓存 DWORD 复制只证明位宽；它们不能证明该值是整数。
静态 ID global `word_141F5E9A4` 的初始 `0xFFFF` 也不是运行时消息号证据；
消息号采用完整注册初始化和碰撞复核所得的版本绑定表。

## 属性键 2 的实际消费链：已确认

```text
factory 1410F2250
  → reader 14113FB60
  → event dispatch 14116C710
  → biology cache 14107C8D0                 (signed actor ID <= 0)
  → main bridge virtual +616 = 140415A50
  → actor virtual +352 = 1403F2090         (第三参数 float)
  → ActorData+16 = rawFloat * 0.01
  → model speed setter 140458730
```

dispatcher 对普通键先更新数据缓存。当前本地普通生物实例采用 signed32 为负的独立编号，
进入 `0x14107C8D0`；键 2 把消息 `+40` 的原四字节复制到缓存 `+60`。
正实例编号进入另一缓存分支；本文没有据此把所有玩家属性分支也宣称已完成映射。

bridge `0x140415A50` 先按实例 ID 查找现有 actor，然后实际调用：

```asm
140415AD4  mov   r8, [rcx+160h]           ; actor virtual +352
140415ADB  movsx edx, word ptr [r13+24h]  ; message+36，属性键
140415AE0  movss xmm2, dword ptr [r13+28h]; message+40，float
140415AE6  mov   rcx, rbx                 ; actor
140415AE9  call  r8
```

这段同样本汇编明确第三参数使用 `XMM2`，排除了旧反编译原型省略浮点参数时的误判。
虚表槽 `+352` 解析为 `0x1403F2090`；其键 2 分支将输入 float 乘
`0.0099999998f` 写 ActorData `+16`，并调用 `0x140458730`。
该 model setter 保存 model `+44` 并更新移动/动画表现。
当前普通移动消费者按 `distance = logicalDeltaSeconds * speed` 推进，
所以这里的 speed 是当前场景坐标单位/逻辑秒。
秒量纲与到达夹取的独立证据见[巡逻运行字段报告](../../../research/impact/impact-patrol-runtime-fields-20261009.md)。

`0x1403ECF60` 是另一条整数增量属性路径，`0x1403F1E90` 是另一虚槽的整数绝对 setter；
它们不能替代 S57191 实际调用的浮点 setter。本文只闭合速度键 2，
没有把剩余属性键、UI 分支和 Field44 全部命名。

## S36124 初始速度与动态更新的区别

S36124 固定字段中，body offset 23 / 消息对象 `+60` 是原生 float32 速度。
构造生物的 `0x14045A9C0` 在 `0x14045AF22/0x14045AF26` 原位复制四字节至 ActorData `+16`，
随后 `0x14045B0A7` 用 `movss xmm1,[data+10h]`，`0x14045B0AF` 调 model setter。
这个出生路径没有 `*0.01`。完整新增布局见[场景实体协议](scene-entities.md)。

| 想要的客户端速率 | S36124 出生字段 | S57191 键 2 字段 |
| --- | --- | --- |
| 0 单位/秒 | float 0 | float 0 |
| 4 单位/秒 | float 4，bits `0x40800000` | float 400，bits `0x43C80000` |

synthetic actor `0xC0000001`、速度 4 的完整 S57191 明文消息为：

```text
67 DF | 01 00 00 C0 | 02 00 | 00 00 C8 43 | 00
 ID  | runtime ID |  key  | float 400   | Field44
```

这个例子来自当前 reader/消费链的独立合成 fixture，不是官服抓包。
浮点乘法及客户端 `0.01f` 存在通常的 float32 舍入；不能要求任意小数双向计算完全无误差。

## V15 业务对应及版本差异

旧 `CAI::ChangeSpeed@0xA74D90` 明确向可见观察者广播 `ClientFlagModify` 和
`CNC_CZ_ClientUpdateAttr`。后一消息在 `0xA74E82` 写属性键 **3**，
`0xA74E8F` 写 **int32 trunc(speed * 100)**。
其 serializer `0x5A5240` 独立写 actor u32、属性 short、value int32，旧 body 10 字节。
旧 PC 注册 ID 为 515、template direction `C` / index 17、factory `0x66E220`。

当前 S57191 则是键 **2**、**float32 speed * 100**，并多一个未命名尾 byte。
两边独立支持“为现有实例更新绝对速度属性”的业务职责，因此可以登记业务对应；
旧 ID、旧键 3、整数转换和旧 10 字节 body 均不能复制到当前编码器。
旧生产者/序列化 raw 在 `work/exports/v15-server_ff7e039fe330/patrol-runtime-20261009/`
的 `change-speed.json`、`update-attr-serialize.json` 与 `update-attr-serialize-asm.json`。
旧巡逻业务和当前参数缺口分别见
[V15 巡逻报告](../../../research/v15/v15-patrol-runtime-reconstruction-20261009.md)、
[当前全局参数简报](../../../research/impact/impact-patrol-runtime-parameters-20261009.md)。

## 本地实现、验证与剩余边界

`ActorStatePackets.MovementSpeed` 实现上述当前 13 字节编码，拒绝 actor ID 0、
负速、非有限值及乘 100 后溢出的值。`Field44=0` 是显式本地策略，不能称官方默认或 bool。
`ZoneSceneRuntime` 出生时发送原始 float 速度；每个已显示实例的普通巡逻 motion revision 更新后，
速度变化时先发 S57191，再发当前已映射的 S44113 目标移动，避免重复小步替换原生目标。
这些发送策略和候选 AI 控制由本地服务端业务负责，不从 RMI 名称推导完整 AI 状态机。

`ActorStateProtocolTests` 已有独立 4 单位/秒字节 fixture、零速及非法值验证。
统一编译/项目检查由主任务归档；合成消息和静态链不证明真实游戏已完成变速、停止和动画验证。
真实客户端仍需检查同一实例出生→走/跑变速→停止→离开/重进后的表现。

完整原始链索引：`absolute-property-factory.json`、`absolute-property-reader.json`、
`absolute-property-tables.json`、`absolute-property-dispatch.json`、
`absolute-property-biology-cache.json`、`absolute-property-bridge-slot.json`、
`absolute-property-live-bridge.json`、`absolute-property-live-tail.json`、
`absolute-speed-callsite.json`、`property-refresh-slot.json`、`absolute-property-long-consumer.json`。
bridge 首份反编译为 500/648 行，tail 从 490 补齐至 648；两份联合覆盖完整函数，
不把首份内部截断当作全部消费者已读。
