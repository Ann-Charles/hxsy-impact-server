# 当前Impact技能失败清理与非玩家HP增量路由

> 2026-10-09 文档校正：本批S1978只确认清除0x40000等待位；后续[B28技能失败UI](hostile-hover-and-skill-refusal-ui-b28-20261009.md)确认应使用S40994失败结构，本地路径已在[B28修复](combat-live-fixes-b28-20261009.md)调整。不继续把S1978(59811,0)推荐为完整技能失败回包；S53742增量与非玩家路由证据仍按原样本有效。

日期：2026-10-08。状态：C59811对应S1978的原生等待位清理，以及S53742对普通生物的缓存/actor路由已确认。
本分项只读研究，不修改服务端源码、资料库、业务库或IDA数据库；本地接入和实机验收由实现记录分别说明。

## 样本与验证

样本：Aura Kingdom Impact / 源神启动`18.0.1.58`，模块`game.bin`，基址`0x140000000`，
完整SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
本轮默认`uv run --frozen task ida:check`握手成功，经明确的13336项目MCP helper取得
`identity-and-property-slots.json`核对模块、完整输入哈希、基址及实际虚槽。
新MCP共6项，全部完成，无截断或分页缺口；未使用绑定到其他会话的工具或直接读IDB。
本报告的VA/RVA只属于当前Impact样本，不复制V15枚举、标志位或消息号。

新原始目录：`work/exports/18.0.1.58_21b311448cd9/combat-refusal-routing-20261008/`。
先复用同样本既有完整归档，再对缺失的非玩家虚槽/缓存消费者及关键汇编补证。
没有需要重新提取的静态定义；本分项研究协议消费者，不建立游戏运行资料副本。

## 已确认：C59811失败走短技能等待位清理

既有[战斗请求证据](combat-client-server-authority.md)确认C59811的编号变量为`word_14174C7E8`，
body是`u16 skillId + u32 targetActorId + u16 opaqueField`，共8字节；加消息号共10字节。
末尾字段保持未命名，不由本批推定为职业资源或V15请求标志。

S1978的当前线格式已由[玩家动作协议](../../snapshots/20261016/protocols/player-actions.md)确认：
body为`u32 requestId + u32 context`，共8字节；context不是统一错误码。
完整既有handler链为`14116F5E0 → 14107BC80 / bridge+328 → 140407D50 → self actor 1403CDE00`。

本轮`failure-cleanup-asm.json`覆盖`1403CDE00`全部54条指令：

1. `0x1403CDE0D`从消息对象`+0x20`读取32位requestId。
2. `0x1403CDE1D..0x1403CDE27`将它与零扩展的`word_14174C7E8`比较，匹配C59811跳到`1403CDEB1`。
3. `0x1403CDEB1`取自身actor`+0x50`的动作组件；`0x1403CDEBD`尾调用该组件虚槽`+0x1A0`（十进制416）。
4. 既有`jump-action-component-result-vtable-calls.json`确认该组件槽416指向`1404EC3B0`；
   `jump-action-function-0x1404EC3B0.json`完整消费者仅做`componentDWORD+1448 &= ~0x40000`。
5. 此分支没有读取消息`+0x24`的context，没有C51826分支的manager清理或`140477310`的idle调用。

反向设锁已有独立完整证据：`14052F990`的普通定目标技能发送路径调用动作组件槽408，
该槽由既有虚表归档指向`1404ED530`，其完整函数执行`componentDWORD+1448 |= 0x40000`。
随后构造并发送C59811。因此失败清除的是这条发送链对应的等待位，不是把跳跃结论直接套给普通技能。

本批曾采用`RequestFailurePackets.Failure(59811, 0)`，只能确认清除下述单个等待位，
后续完整技能失败回包已改用页首B28的S40994结构；原context0是此忽略context分支的本地策略，
不是给0命名为某个官服错误原因。不得下发S40994/S16863/S8941假装施法或伤害成功。

**边界：**静态证据只闭合`0x40000`等待位，不保证其他界面/状态锁都会解除；
没有读取完整技能资源、冷却或错误文本语义，也未新做实机验收。
不将此策略扩展为S1978能清理所有请求；物品使用的独立限制仍见[使用协议](../../snapshots/20261016/protocols/item-use.md)。

## 已确认：S53742按ID符号先更新缓存，再更新可见actor

当前S53742固定body：`u32 actorId + u16 propertyKey + int32 deltaBits`，共10字节；加消息号共12字节。
propertyKey0是当前HP增量，不是绝对HP。字段与玩家基线见[HUD更新证据](self-hud-refresh.md)。

`property-delta-handler-route.json`完整反编译确认`14116DC60`：

1. 网络对象`qword_141F5DF88+8`为空时直接返回，没有缓存或桥更新。
2. `14116DC85`将消息actorId按signed32比较，`<=0`调用`14107C3E0`，`>0`调用`14108C550`。
   这是路由条件，不等于编号0已经是有效生物；本地仍须校验真实已生成actor。
3. 缓存消费者返回后，`14116DCA5`调用primary bridge虚槽`+680`，即`1404100C0`。

### 生物缓存

`nonpositive-actor-property-cache.json`完整反编译确认`14107C3E0`：
从网络管理器`+16`树按signed actorId查找，只有对应节点和缓存对象存在时更新缓存出生消息。
属性0在`14107C474..14107C477`将增量32位位模式加到缓存消息`+68`的当前HP；
属性6加到`+72`最大HP，2/12走另外的float分支。本地本期只使用已闭合的key0，
不由这一函数推定所有属性或浮点字段的当前业务量纲。
**缓存key0路径没有负值夹零、最大HP夹取或溢出检查。**

### 可见生物actor

既有完整`hud-update-0x1404100C0.json`确认桥在`1404100EB`查当前场景actor登记表；
找不到actor或actor指针为空则不更新可见对象，不在这里创建新实体。
找到后在`14041011C`调用actor虚槽`+344`，携带属性编号和32位delta。

本轮同一MCP虚槽实际读取：

| actor虚表 | 槽344实际消费者 | 含义 |
| --- | --- | --- |
| 玩家`1414C27D0` | `1403CD660` | 玩家特有分派，普通编号会进入基础增量setter |
| 生物`1414C7AE8` | `1403ECF60` | 普通生物直接进入基础增量setter |

`nonplayer-property-delta-asm.json`覆盖`1403ECF60`全部46条指令：
key0在`1403ECF7D`对`actor+24`指向的数据`+8`执行32位加法；
`1403ECF8E..1403ECF9C`按signed结果比较，小于0则置0。
没有将正数结果夹到最大HP，也没有在此判断死亡、发起死亡动画或计算伤害。

同版本既有`scene-entities-biology-init-fields.json`将出生包当前HP`+68`
在`14045AE9E`复制到这个相同`actorData+8`；最大HP`+72`在`14045AEA9`复制到`actorData+32`。
这闭合了出生HP、缓存HP和增量HP的实际字段对应；不能只因玩家也用了同名消息就猜生物处理相同。

### UI路由与服务端使用边界

普通非自身actor完成虚槽更新后，桥通常转到`TargetInfoWnd`事件36（带actorId、子类型2）。
自身ID另发HUD事件1004；非自身仅当`1403CBDB0`的关联对象条件成立时走额外HUD分支。
本轮该谓词完整代码是自身byte`+1400`为真、manager`+2768`非空且其关联对象`+16`等于消息actorId；
保留“关联对象条件”称呼，没有恢复正式宠物/源神枚举或承诺所有生物更新自身HUD。
UI消息路由已确认，目标血条实际显示仍待实机测试。

服务端可以对已发送S36124出生、已存在的普通生物发送S53742 key0增量。
务必使用权威实际差`finalHp−oldHp`，而不是未夹取的理论伤害/治疗值：
缓存只做32位加法，而可见actor负数夹零，过量扣血会让缓存HP绕回大整数、actor显示却是0。
实际差还须可表示为int32；本批没有恢复超大HP或拆分多次更新的官服策略。
需要与当前可见性范围及既有连接顺序配合，不能对未出生actor发送增量并期待该消息创建它。
死亡、技能结果、绿色飘字、掉落、目标移除是独立消费者，不由S53742本身自动完成。

## 本轮原始结果与未验证项

所有新文件在`combat-refusal-routing-20261008/`：

- `identity-routing-job.json → identity-and-property-slots.json`：1项健康会话内身份/虚槽读取。
- `refusal-routing-job.json`：4项，分别为失败清理54条汇编、增量setter46条汇编、
  S53742 handler完整反编译、关联actor谓词完整反编译。
- `nonplayer-cache-job.json → nonpositive-actor-property-cache.json`：1项生物缓存消费者完整反编译。
- `validation-summary.json`：结论边界、执行数量、原始文件SHA及复用证据索引。

复用文件均来自`work/exports/18.0.1.58_21b311448cd9/`，包括：
`movement-stop-function-0x1403CDE00.json`、`control-requests-general-failure-network-consumer.json`、
`jump-action-component-result-vtable-calls.json`、`jump-action-function-0x1404ED530.json`、
`jump-action-function-0x1404EC3B0.json`、`hud-update-0x1404100C0.json`、
`scene-entities-biology-init-fields.json`及`combat-authority-20261008/`的请求/HP消费者。

未展开正编号玩家缓存`14108C550`、完整技能flags、错误文本、所有actor子类、
普通技能成功/伤害/死亡消息及目标UI的控件刷新消费者；本轮未做实机验证。
这些是后续边界，不影响本批已确认的C59811失败等待位清理和普通生物key0增量字段。
