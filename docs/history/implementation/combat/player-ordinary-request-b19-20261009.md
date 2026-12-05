# 当前玩家普通攻击请求：B19

> 2026-10-09 文档校正：本页实现/未接入清单限定标题所示批次；后续成功提交和请求闭环见[B18自动攻击](../scene/automatic-ordinary-combat-adaptation-b18-20261009.md)、[B23请求成功子链](four-request-chain-b23-20261009.md)及[B28战斗修复](combat-live-fixes-b28-20261009.md)。仅内部TryDamage测试、结果缓存或候选公式通过不等于所有玩家技能和实机画面完成；旧拒绝与测试结果保留原时点。

日期：2026-10-09。**当前普通敌对目标点击最终发送 C31053，正文为 u32 目标实例与 byte 模式，共5字节；它与 C59811 定目标技能请求分开。** 本轮闭合真实输入对象、动作组件、普通命令和消息写器，没有从怪物AI或V15反推当前玩家请求。模式0的普通点击来源与模式2的取消来源已确认；模式1保留当前原值和生产条件，不命名近战、远程或武器类型。

## 样本与方法

Impact `18.0.1.58`，实际模块 `game.bin`，基址 `0x140000000`，完整SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
下文地址均为此样本VA。

开始前重新阅读README、layout与[参考政策](../../snapshots/20261016/project/server-reference-policy.md)，执行默认
`uv run --frozen task ida:check`成功，再经13336 MCP的独立`task ida:read` job核对完整身份。
新原件位于 [player-normal-attack-request-b19-20261009](../../../../work/exports/18.0.1.58_21b311448cd9/player-normal-attack-request-b19-20261009)。
大函数只补精确缺口窗口；完整性、覆盖、复用证据与哈希见其中`evidence-index.json`和`manifest.json`。
没有重导RMI全表或规范资料表，没有修改生产源码、测试、数据库、运行副本或既有归档。

本轮没有查询新静态资料行。既有同版本字段证据和hash-checked catalog继续优先；
规范库终检SHA-256为`41ba1538a37999c8bde9571279b287083c1de7e41d459f8380a41eb80e73c0e6`，
与本批开始基线一致。早期B17报告的旧数据库哈希是KFM扩展导入前基线，不把它冒充本批现库哈希。

## C31053实际线格式与注册

| 正文偏移 | 当前类型 | 消息对象字段 | 已确认来源 |
| --- | --- | --- | --- |
| 0 | u32 LE | DWORD+8 | 普通命令保存的目标实例ID；取消也可为0 |
| 4 | byte | byte+12 | sender第二参数的原始byte模式 |

正文固定5字节，含u16消息号共7字节。没有SkillID、伤害、命中结果或动作编号。
目标是实例u32原始位模式，不能拒绝负数域的最高位，不能缩成生物模板u16。

- 实际sender `0x14038CC90` 分配消息，写DWORD+8与byte+12，传当前Zone连接 `0x14107EB40`。
- 真实消息虚表来自sender和factory共同构造：`0x1414B64E8/0x1414B6518/0x1414B6548`。
  vbtable `0x1414B6550` 的偏移为0/24/40；不是相邻地址猜出的类。
- frame writer `0x1403957B0` 写 `word_14174C14C` 后分派正文；body writer `0x140385160` 精确调用u32写器 `0x141022E70` 与byte写器 `0x141022E10`。
- factory `0x1410C0D90` 使用同一构造和字段初值，独立核对类身份。
- 当前注册 `0x14114BA82` 使用基础ID `0x794D`；`0x14114BA8C` 写入 `0x14174C14C`。
  既有完整注册模拟 [comparison-v9/impact-registry.csv](../../../../work/exports/v15-server_ff7e039fe330/rmi-comparison-20261009/comparison-v9/impact-registry.csv)
  的Zone ordinal5为c2s、实际wire31053、factory `0x1410C0D90`，与本次MCP链一致。

服务端strict parser可以只读取`TargetActorId:uint`、`Mode:byte`并检查EOF，保留所有byte模式。
协议解析成功不能自动赋予普通伤害资格。

## 普通敌对点击到发送的真实链

```text
GameControl实际vptr1414B3C98的slot72 → 140454050
  → 实际自身PlayerInput wrapper slot144 → 1404780E0
  → 1404E9D00(self.actionComponent, targetActorId)
  → component+976的实际命令vptr1414CC148
  → 资格/接近/状态推进 → 命令slot0 14052FC60
  → 14038CC90(targetActorId, mode)
  → C31053 / Zone14107EB40
```

`GameControl`真实构造器 `0x140315520` 把 `0x1414B3C98` 写在接口子对象+24。
自身Player构造器 `0x1403B9140` 实际分配action component并调用 `0x1404E88D0`，保存到actor+80；
另一个actor+2768 wrapper实际vptr `0x1414CC6C8` 的slot144为 `0x1404780E0`，取真实自身后转发。
这两个对象职责分开，未用UI推测虚槽代替构造锚点。

`0x140454050` 的已读敌对分支先查目标与自身，读取target.virtual392、自身动作状态，
排除当前生物模板flags `0x100000400`，特定 `0x40000` 分支另走slot376；其余调用slot144。
本轮不把slot376的特殊动作或该函数末尾非敌对交互分支当普通攻击证据。
target.virtual392作为此真实输入gate记录；既有[关系更新](../../snapshots/20261016/protocols/scene-attack-relation-update.18.0.1.58.md)
与本地交互策略负责当前可攻击状态，不能仅凭actor type5或资料名称推断敌对。

`0x1404E88D0`明确写component+976的vptr `0x1414CC148`。`0x1404E9D00`：

1. 经命令slot48 `0x1405305B0`重置owner、目标、坐标、时钟与局部flags。
2. 把target写component+1016，即command+40；把state写component+1048，即command+72，值4。
3. 设置command+76 mask `0x01`，经 `0x1404EB1A0`检查并登记为component+480当前命令。

generic dispatcher `0x1404EB1A0`和component的实际slot16 `0x1404ECCC0`，都在命令资格与状态检查通过后调用slot0。
**这里的slot0是执行 `0x14052FC60`，不是析构。** 先前按相邻表位置定位的未锚定虚表查询不作为此结论依据。

## 模式、状态与发送资格

| wire Mode | 当前已确认的生产条件 | 可以使用的边界 |
| --- | --- | --- |
| 0 | 普通点击把state初始化4；`0x14052E690`推进为6，包括启动接近的分支；`0x14052FC60`在state不是1/5时取0 | 本轮普通点击的正向请求证据；state6不等于已到射程，也不是全部武器分支证明 |
| 1 | `0x14052FC60`在command.state为1或5，且自身data DWORD+60非负时取1 | 当前确实存在此生产代码；进入state1/5的完整输入来源、业务意义未闭合 |
| 2 | 清选、换选或当前命令取消/收束；见下文 | 取消职责已确认，目标可为0或原命令非零目标 |

`0x140530C40`检查不是自身目标、目标存在、target byte72 mask5未设、target manager+120 mask `0x01`未设、
target.virtual392为真、若干当前特殊生物flags未设；还检查自身动作/区域状态。
`0x14052DF00`检查当前动作manager的实际状态条件。
`0x14052E690/0x1405315A0`处理状态推进、接近目标、模型移动与重新排命令；
`0x14052EF70/0x14052F0F0`取当前资料/动态分支输入并调用 `0x1403C1880`。
这些helper不是服务器最终伤害计算，未将它们的中间值命名为最终命中率或武器系数。

真正sender前的 `0x14052FC60` 另检查owner DWORD+120的 `0x8000`、目标有效、
当前clock达到self+1888以及wrapper `0x140477CF0` 返回对象float+56不大于1000。
其汇编 `0x14052FD1A..0x14052FD2B`明确将该float传给 `0x1403D0730`，
后者将self+1888更新为较大的 `clock+input`，再发C31053。
这里只确认本地时间门控和传值，未把float+56的全部来源/单位、实际各职业攻速公式闭合。
客户端的节流也不能代替服务端租约、冷却、距离和权威准入。

明确取消来源：

- `0x140315770/0x140315860`清选时，在manager条件成立时先发送`(target=0,mode=2)`，再发独立C18447清选。
- `0x140317410`更换非零选择时，在旧动作条件成立时发送`(0,2)`。
- `0x140316460`的实际输入取消分支同样发送`(0,2)`。
- `0x14052E690`收束分支在command+76 mask `0x04`未设及manager条件满足时发送`(command.TargetActorId,2)`，随后设置该mask。
  所以不能要求所有模式2的TargetActorId必须为0，也不能把切换C18447本身当成攻击。

## 快捷技能与普通命令的关系

C59811的当前constructor `0x14052DAA0`、body writer `0x140531EC0`和实际sender
`0x14052F2F0/0x14052F990`继续使用u16技能/u32目标/u16 Field24，正文8字节；
这里没有把SkillId0当普通攻击sentinel。constructor实际xref只定位到上述两个sender，
这个有限集合不用于证明不存在其他间接构造路径。

当前技能输入 `0x1403DB050`从当前C_Spell资源查定义；已读窗口中，
`0x14054C960(0, skillId)`返回真且定义DWORD+380为4时，取当前选择再调用 `0x1404E9D00`。
`0x14054C960 → 0x140C434F0`查实际技能/共享键及三组树的活动记录；已保存完整helper，
不按此bool的值反向命名一个特定键盘键。当前+380与原列33规范化布局复用
[当前目标技能距离](ordinary-skill-target-distance-20261009.md)。

这证明技能输入可以回到同一普通命令，但**本轮没有确认独立普通攻击快捷键的绑定键码或零号技能定义**。
鼠标普通敌对点击的正向链已经完整；快捷键资料需要实际绑定/输入分支证据，不能由本轮窗口推广。
普通prepare还在已有非零选择时通过 `0x1403AC3F0`发送辅助请求，ASM证明参数是GameControl+112；
其消息global `0x14174C3B0`和实际sender已保存，本轮不为这个辅助请求补猜业务名或ACK。

## 当前失败与结果反馈边界

S1978正文仍为u32请求消息号/u32 context。已有完整当前消费者：

- network `0x14107BC80`只对 `word_14174C140` 的请求做特定缓存清理，没有C31053分支。
- primary bridge+328 → `0x140407D50` →自身 `0x1403CDE00`，完整35行；
  它匹配C51826、四个技能请求global和另外两个请求，没有 `0x14174C14C`。

因此可以按已确认通用格式发送`S1978(requestId=31053, context=0)`拒绝；
**不能承诺它为C31053清普通动作锁、显示专属错误文本、提供普通攻击ACK或停止客户端重试。**
本轮普通producer没有设置既有+1448技能等待锁；没有把其他技能的失败清锁效果套给普通攻击。
两个精确失败消费者的排除结论也不扩大成全客户端不存在任何其他错误表现。

实际动作/结果仍见 [S219起手与模型命中](melee-action-presentation-20261009.md)、
[B17当前结果职责](ordinary-result-resources-b17-20261009.md)及
[当前结果协议](../../snapshots/20261016/protocols/ordinary-skill-results.md)：来源/目标、amount、flags和action由服务器提供，
正常起手与FFFF直接结果职责不同，HP另走权威属性更新。
本轮没有新的成功ACK，也没有把C31053当成客户端已给出命中或伤害。

## V15业务对应与最小接入

独立V15样本`ZoneServer`，完整SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`：
旧PC ordinal/wire70、template5 `CNE_CZ_ZoneServerMeleeAttack`，factory `0x695E60`、
ctor `0x6FD330`、注册site `0x650D71`、entry `0x6509D0`、global `0x1686EF0`。
根分项本轮 [Execute764600原件](../../../../work/exports/v15-server_ff7e039fe330/player-ordinary-attack-b19-20261009/zone-melee-request-execute.json)
实际按请求目标/模式进入玩家普通MeleeAttack或取消职责。
当前普通输入和消息布局已经独立闭合，足以建议旧PC70→当前Zone5/C31053登记`confirmed_business`职责锚点；
旧mode1处理、旧wire格式、旧flag/武器分支不能随锚点升级成Impact协议事实。
RMI注解与新comparison由根代理单独归档，本轮未修改v9或旧manifest。

最小可接入流程是：严格解析C31053，保留target与mode；在场景认证/加载完成后按不支持请求返回通用拒绝，
不提交HP、伤害事件或伪成功起手。根代理已新增独立`ParseOrdinary`及全mode通用拒绝；
这是可复核的协议接入，构建/回归由根代理统一执行，不用本轮只读校验代替测试。

后续执行普通mode0仍需独立证明或明确候选策略：真实玩家进攻profile、目标最终Dodge、
权威敌对/AOI/存活/租约/距离/攻速、职业/武器动作与分段时间、持久化提交及HP/S219发送顺序。
模式1、辅助请求、独立普通攻击快捷键绑定保留缺口；当前Biology原23的Dodge业务名也没有因旧列对齐而确认。
这些缺口不阻断本批strict parser与原生拒绝，也不授权从已接入的怪→玩家自动战斗反向复制玩家伤害算法。
