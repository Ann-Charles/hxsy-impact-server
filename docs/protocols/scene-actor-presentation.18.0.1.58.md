# Impact18.0.1.58 场景实体特效呈现

适用Impact `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`。正文偏移不含消息ID；多字节数值按已核codec解释，未知字段/枚举不扩大命名。

本页维护当前线格式和消费者边界。实现职责与成功范围见[模块说明](../modules/combat.md)，运行、测试和实机分别见[模块状态](../project/status.md)。新IDA查询使用[当前LAN端点](../project/ida-mcp-endpoints.md)，历史端点/样本不回填。

样本game.bin SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
当前S18972 reader `0x141137F00` → callback `0x14116F0F0` → consumer `0x1404245D0`；本批经13336 MCP核对完整consumer。

## 固定位置地面表现分支（2026-10-12补核）

2026-10-13实机续查：以下S18972是普通world特效，直接使用XYZ，不会主动贴地；原圣焰Z=0候选失败，已由S35255的原生领域分支替换。

S35255：factory1410ED490/event vtable141570848 → callback14116D330/Session slot88 →1404372F0 →140473880。
reader14113DE10消息体为u32 UID、u16 skill、u32 source actor、6个float32（source XYZ、target XYZ）、u32 action、两个u16-count float32向量、bool。
领域发送独立UID、当前子技能/真实caster、固定target XY、action=FFFFFFFF、两个空向量、bool0；source/target wire Z不作为权威高度。
140473880/action=-1的shape14 case读取原47效果名，14033B900查询落点地形，14046FC30生成1025；原49×0.1给出原生寿命。
不重播周期伤害，也不为该原生事件发送S18972删除。该事件没有已确认的剩余寿命/提前删除key，晚连接补播和提前消失暂不支持。

同reader另有world分支，不能套用下表挂载模式的字段语义。actor DWORD+48和effectID DWORD+44
均为0时，非空string+56且bool+92为false：+32/+36/+40改作float32 XYZ，+88为实例key。
140424D11–D26组装位置，140424DE9–DFC转交名称与位置生成效果；同key只创建一次。
删除用空string、同key、bool=true，140424B30–B9E定位并销毁原实例。
6个DWORD仍须完整编码；地面模式+44/+48/+52为0。
名称须来自当前effect.ini精确引用，不能将DBn记录键当成效果名。
world创建分支客户端清理事件为600000ms；服务器领域有独立到期时必须显式删除。
当前圣焰适配见[领域表现记录](../history/implementation/combat/holy-ground-field-presentation-20261012.md)，
Z=0的本地场景高度策略待实机确认。原件work/exports/holy-ground-field-20261012/。

| 消息体字段 | 当前对象偏移 | 挂载模式语义 |
| --- | --- | --- |
| DWORD float bits | +32 | 十分秒时长；0用原生特效寿命 |
| DWORD float bits | +36 | 四舍五入动作ID；0不附加动作 |
| DWORD float bits | +40 | 模式；0挂载，1在实体位置产生世界表现 |
| DWORD int32 | +44 | 正整数特效ID，原生格式 `s%05d` |
| DWORD | +48 | 已登记actorID |
| DWORD float bits | +52 | 挂点，经short格式 `L%02hd`；0用L04 |
| 原有字符串编码 | +56 | 此挂载消息为空 |
| DWORD | +88 | 此挂载消息为0 |
| byte | +92 | 此挂载消息为0 |

第四个输入为特效ID，不能编码成float；actorID不使用模板ID。挂点输入来自1070的signed-short参数，编码float以保持当前消费者转换。
空名字/key0/remove0不进入另一套具名世界特效增删分支。时长0是有效原生语义，不能套用GM预览的1..30秒限制。

`ActorPresentationPackets.AttachedEffect` 为统一出口；GM包装器继续验证预览时长/动作，召唤以duration0/action0/mode0、当前FX引用和新生actor发送。
出生特效必须在S36124实体注册之后，按精确incarnation与当前视野发布；历史不重播。

V15 Zone `CEC_SummonMonsterEX@0xB39BA0/0xB39E80` 仅作为生成/状态流参考，样本与证据边界及同类验证见 [捕鸟与特殊召唤实现](../history/implementation/quests/quest-patrol-summon-presentation-20261011.md)。
既有GM呈现证据见 [GM协议](gm-presentation.18.0.1.58.md)。实际模型是否存在所选挂点、特效视觉与客户端text-key附带表现仍需实机观察。

## 证据与历史

字段、地址、原始导出及未确认语义保留在本页与[整理前完整记录](../history/snapshots/20261016/protocols/scene-actor-presentation.18.0.1.58.md)。原失败、旧验证、旧部署、历史实现与当前支持分开保存；本次整理没有重新执行IDA、业务测试或实机验收。
