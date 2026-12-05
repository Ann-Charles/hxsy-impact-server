# Impact 普通技能结果

适用Impact `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`。正文偏移不含消息ID；多字节数值按已核codec解释，未知字段/枚举不扩大命名。

本页维护当前线格式和消费者边界。实现职责与成功范围见[模块说明](../modules/combat.md)，运行、测试和实机分别见[模块状态](../project/status.md)。新IDA查询使用[当前LAN端点](../project/ida-mcp-endpoints.md)，历史端点/样本不回填。

## 样本与验证

模块`game.bin`，Impact `18.0.1.58`，image base `0x140000000`，SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
原证据查询先执行`uv run --frozen task ida:check`，13336 MCP握手成功；identity匹配完整哈希。
复用同样本已有MCP导出，只新增identity及表现标志消费者的76条完整汇编。
不读取或修改IDB，不复制V15消息字段。

官服证据为自有抓包`official-initialization-222611-609`严格解密的Zone stream2477。
PCAP SHA-256为`7255a9f7664229ba540ac77b5f375a7c9ea2886763311dda8200917512aa0217`；
packet JSONL SHA-256为`ce2abe42db3bed5ce976f013470ece61ea801caa0baf9cb23f5e0a540ab7b777`。
新摘要只保留角色关系、技能、数值与索引，不公开账号、票据、密钥或完整载荷。

## S8941 格式与实例顺序更正

注册VA `0x1411516BC`、factory `0x1410EDBE0`、reader `0x14113E100`、handler `0x14116C7F0`。
所有下表偏移相对于body，不含2字节消息ID；总计body24／整包26字节。

| body偏移 | 对象偏移 | 类型 | 当前结论 |
| --- | --- | --- | --- |
| 0 | 32 | u16 | 技能ID，已确认 |
| 2 | 36 | u32 | **目标实例ID，已确认** |
| 6 | 40 | u32 | **来源实例ID，已确认** |
| 10 | 44 | 4字节 | reader保存原始位，结果消费者按signed int32使用；完整结果含义部分确认 |
| 14 | 48 | u32 | 结果／表现flags，部分确认 |
| 18 | 52 | u32 | 反应／动画参数，部分确认；不能称为通用时间或数值 |
| 22 | 56 | u8 | 未知，保留Field56 |
| 23 | 57 | u8 | 部分表现条件使用；完整生产规则未知 |

**更正旧记录**：原表把body+2叫来源、+6叫目标。22条跳跃结果均自指，无法区分这两个字段。
普通技能及实际转发链证明顺序相反；RMI表、跳跃文档和战斗边界文档同步纠正，旧raw保持原样。

1. `0x140438860`在`0x1404388A2`用对象+36查目标，在`0x1404388EA`用+40查来源。
2. `0x140438AA1`调用`0x140476050(source.component, skill, +40, +36, value, flags, Field52)`。
3. `0x1404760A9`把第三参数保存command+12，`0x1404760AC`把第四参数保存command+16。
   command虚表`0x1414C87C8`的+8为`0x14052C260`。
4. `0x14052C26E`取command+16查目标；`0x14052C2B7`以该目标actor调用
   `0x1404D7830(target, skill, command+12, value, flags, Field52)`。
   该函数第三参数再查来源actor并登记统计；目标和来源不能互换。
5. 来源对象缺失但目标存在时，bridge `0x140438AD4`直接使用+36对象为目标、+40为来源编号，
   与上述顺序一致，不是“目标缺失”的fallback。

独立离线复核同样支持上述链。官服28条51501／51502结果的+40均为自己的实例；
其中27条+36等于该技能最近一次C59811目标，1条不同。多目标技能可能有不同受击目标，
不能将“最近请求目标相同”升级为所有结果必须满足的规则。
58018／58076的方向相反：+36为自己、+40为其他实例，支持两个方向均有效。

## 当前表现标志与结果消费边界

`0x1404388C3`测试flags `0x100`，`0x1404388C8`同时置`0x2`，随后才转交结果。
`0x1404DD490`的76条完整汇编与已有反编译／颜色常量交叉验证下列**表现**分支：

| 掩码／条件 | 当前消费者效果 | 未确认部分 |
| --- | --- | --- |
| `0x200` | 优先选择绿色RGBA(0,1,0,1)，style5；再有bit2选style9；数值取绝对值 | 服务端治疗、暴击治疗的最终生产算法 |
| 非负值且`flags & 0x102` | 黄色数字，style1或8；S8941的0x100在bridge已带上bit2 | 服务端暴击率、临界倍率与其它组合语义 |
| `0x10` | style4分支 | 全部状态名及生产规则 |
| `0x1` | 普通数字；函数参数a2=false为红色、true为白色；0x400可覆盖为橙色 | 全部受击／方向／屏障规则 |
| `0x400` | 背击表现位：普通命中数字分支为橙色，bridge满足下述条件时取文本167“背击！” | 强制背击的C_Spell定义位、角度判定及伤害倍率 |
| `flags & 0x808`，且未先命中以上分支 | style2，无普通数字颜色更新 | 0x800与0x8的全部业务区别 |
| 负值或后续非正值fallback | 绿色style5，不能单凭数值符号定义完整技能类型 | 特殊技能生产规则 |

读取先后顺序有意义，不能简单按“任意包含8就是miss”处理所有组合。
原技能定义+360、来源是否存在、own／pet关系与客户端显示设置还会影响路径；
新encoder只命名已证实的表现mask，不据此实现服务端命中／暴击算法。

Field52为0时，`0x1404D7830`可以采用spell+180；随后连同flags流入
`0x1404D45C0`／`0x140471440`反应动画路径。
因此普通技能的值不可直接固定为跳跃的0。
Field57在bridge的`0x400`背击文字分支要求等于1；Field56未见本次路径使用，仍未知。
来源组件还清除该技能的使用状态，随后有统计、战斗文字及动作反应；
**本地HP提交必须由权威场景完成，不能把表现包当作扣血事务。**
S53742传递HP增量的依据仍见[战斗边界](../history/implementation/combat/combat-client-server-authority.md)。

官服30条非跳跃S8941：flags1有23条、8有2条、257有3条、1025／1281各1条；
28条非零数值为25–333，2条flags8／数值0。
Field56全0；Field57为1有19条、为0有11条。
51502有Field52=1012与201，二者都存在Field57=0；不能默认每个结果尾字节都1。

### 背击原生文字与数字（2026-10-16当前客户端确认）

当前13336 MCP重新预检并核完整样本哈希后，完整读取bridge及原生显示链，详见[背击确认与候选边界](../history/research/impact/dual-blade-back-client-boundaries-20261016.md)。`0x140438935`测试对象+48的`0x400`，`0x140438942`要求对象+57等于1，`0x140438956`取文本键167；同版规范`T_TextIndex_cn.ini`该键为**“背击！”**。还要求目标存在、目标虚函数+552返回false、对象+40来源为本机角色；该虚函数本批不擅自命名。

bridge把文字/颜色存入目标actor+688/+720，`1404D5D00`以及`1404D6350`的`_hit`/`_hit1`路径经actor虚表+128提交并清空。普通数字分支才用0x400覆盖橙色；暴击`0x100`先被bridge带上0x2，再优先选择黄色数字。`Field57=1`是这条文字分支的一个门，完整生产语义仍未恢复，不把该字段整体改名为背击开关。

既有同版官服安全摘要packet4569为51501/value333/flags0x401/Field57=1，packet5162为51502/value326/flags0x501/Field57=1，与该静态路径吻合。它们不是受控伤害对比，不证明1.5倍率。`140476050 → 14052C260`转发已有结果值；已读链没有按0x400再乘1.5，也不以此更新权威HP。

[当前消费者续查](../history/research/impact/dual-blade-back-consumers-20261016.md)已重新连接并核对同样本，排除client.ini设置打包与面板暴击属性换算的误命中。`14136E49E`虽有真实×1.5，但XMM2来源为显示基值1.0（可先按附着缩放调整），只在样式1/8乘1.5，再交`141373890`写图形缩放；待显示整数从描述+8另送`1413760E0`格式化及数字纹理构造。它不能证明背击伤害倍率；上批已读格式化分支选择的暴击样式恰为1/8。具体虚表派发绑定仍未完成，本批不宣称穷尽所有显示调用。

**已确认的是当前表现语义。** 按[统一C/S证据边界](../project/server-reference-policy.md#客户端c表与服务端业务的证据边界)，bit45依当前原值和说明采用强制背击映射，1.5/截断沿V15候选；不再要求客户端存在服务端裁定消费者。V15内部0x20000000不能当成当前S8941背击位。公共`TargetedSkillEventPackets`现已将场景已结算的BackAttack结果映射到0x400，命中/暴击分别为0x401/0x501，未命中不带此位；不在codec重算伤害或重读定义位，逐段Field52/56/57保持原映射。原生文字仍须Field57=1和上述门；后续段不强行补1。详见[公共链续接](../history/implementation/combat/dual-blade-public-boundary-completion-20261016.md)。新增源码待集中测试，未更新运行服务。前次IDA派发绑定查询的TCP超时保留在原报告，本批未发起IDA查询，也不把该旁支作为实施前置。

### 当前51501普通目标技能的显式结果映射

同版stream2477的8条51501结果（packet4303/4569/5030/5200/5339/5471/5565/5656）
全部Field52=0、Field56=0、Field57=1，含普通Hit、Miss和flags1025条件文字结果。
`CurrentSkillResultPresentation(ReactionSelector,Field56,Field57)`保留这三个明确当前输入；
历史B23只给51501设`(0,0,1)`，51502当时仍null。
B28已将51502接入，时序factory从当前实际模型的每个hit-like键提供ReactionSelector，
首次Field57=1、后续0；g/b/l2030为1012/201/1012，s2030保留原资料的0/0/0。
这项明确映射见[横扫斩完整链](../history/implementation/combat/sweep-skill-chain-b28-20261009.md)，不作通用尾字段默认。
codec要求资料映射非null；当前空效果分支使用Hit=1、Miss=8、Critical=0x101，
仅已结算BackAttack的命中/暴击经公共结果标记添加0x400；不从技能ID或说明在codec推断条件文字，也不添加未知死亡位。

本轮经13336 MCP重新check并核module/hash，`140438860`确认Field57在自身来源且flags0x400条件下
才等于1触发条件文字；`1404D7891..899`确认Field52=0从当前C_Spell+180补默认反应。
Field56本次仍没有见到消费者，取0的依据是该当前子集全部官服观测，完整生产含义仍待验证。
新证据目录`work/exports/18.0.1.58_21b311448cd9/targeted-skill-transport-20261009/`。
`skill-result-target-consumer.json`初次工具结果500/562行，引用的默认反应分支在完整可见前缀；
没有用截断尾部证明其他路径。

`TargetedSkillEventPackets`即时Started顺序40994→16863，Cut为8941。

当前玩家关联 action−1/shape13 子族另走[放射端点分支](../findings/linked-player-radial-shape13-20261019.md)：Started 的 S16863 保留原固定字段，动作选择值为 `0xFFFFFFFF`，随后 `u16 countX + DWORD float-bits[countX] + u16 countY + DWORD float-bits[countY] + byte0 + byte0 + byte1`。两向量须同长且完整，末字节跳过子技能冷却重算。当前 `14113DC80→140318CD0` 读取向量，`140436E50→140473880` 配成 XY 并在 action−1/shape13 逐端点呈现；现 S47988 分支传空向量，不能替代这一消息。服务器实现保留普通 S16863 的两空向量格式。[075/076真实发送](../history/validation/remaining-shuriken-radial-and-proc-074-077-20261019.md)已分别捕获79-byte/双5端点、独立child CastId、右有效Miss与左正伤，结果及其他来源HP分开核；当前发布器只发准确施法者，图形客户端与旁观者AOI仍未验。
2026-10-12准备分支先S40994（主技能、正时间、准备动作开启），成功到期只S16863（执行技能），
原生bridge140436E50自动清圣剑UI226；真正取消才S63186。
C44639短按松开及成功路径中断修复见[最新记录](../history/implementation/combat/holy-sword-held-release-20261012.md)。
`ZoneSceneRuntime`从与HP同一snapshot读取独立技能journal，只发给原source lease、已出生的已知目标，
保留terminal/retired目标incarnation验证，在移除前发布最后结果；
HP只由已有S53742 final-minus-sent发布，不按S8941再次扣血。
连接新建从journal边界开始；历史被裁剪只同步当前HP，不能补放不完整动作。
这些是当前样本统计，不是所有技能和等级的通用参数。

## 原始证据

新目录`work/exports/18.0.1.58_21b311448cd9/combat-closure-20261008/skill-results/`：
`identity.json`、`result-flags-asm.json`、`official-skill-result-metadata-safe.json`及`evidence-index.json`。
复用根目录的`jump-flip-8941-skill-bridge.json`、`jump-flip-skill-result-consumer.json`、
`jump-flip-result-command-slots.json`、`jump-flip-result-command-consumer.json`、
`jump-flip-8941-reader.json`（adjuster）及`jump-flip-8941-fields.json`（实际body reader），均为原MCP响应。
复用`combat-authority-20261008/function-0x1404d7830.json`为已解码全文、
`healing-20261008/hp-result-consumers.json`及`healing-color-result-xrefs.json`为原MCP响应。
本批索引分别登记新查询、复用证据与安全摘要，不将离线派生文件重复计作MCP查询。

## 2026-10-12自身请求与接力目标续修

八字节自身输入为C41097，独立XY请求为C28196。shape9出招锁定有序目标ID／实例／XY，S16863后补S42606供客户端建立接力队列；伤害消费同一锁定链。协议证据与实机边界见[自身施法与弹跳目标链](../history/implementation/combat/holy-centered-chain-20261012.md)。

## 保持动作的显式标量入口与循环续播

当前Impact S16863携带显式动作选择器时，经`0x14052BFF0 → ACTOR224 → 0x1403C5730 → 0x1404D8380`启动完整动作和资源时间线，并从当前Spell flags bit41写actor+508。命中回调`0x1404D5D00/0x1404D6350`据此跳过普通玩家命中停顿`0x1403ED340`。S42606直接走`0x1404DC2D0`，没有这个保持状态赋值；不能对保持族仅按shape1无条件选择完整方向包。

保持族首次用S40994及S16863显式当前动作进入原生状态。当前bit36、有效动作的`1404D8380:1404D8805/1404D8FA8`设置actor+228/229并把循环控制传给`1404E2C20`，后者`1404E2C55`转换播放参数、`1404E2D05`保存循环状态。已接入的有界范围保持后续轮次不再重发S16863，重复保持输入也不重发S40994，以保留同一原生循环、避免重开读条；空范围只继续时间线，无伪造命中。普通冷却只在首轮登记。其它已有形态保持继续每轮动作/byte114=1跳过冷却重算，真实零冷却保留既有S3857清零。bit36正常松开/到期经Completed发送S63186/reason10：1404374B0先检查actor+229，活动时清待发/匹配模型/施法上下文；1404D8807保持起手写actor+228/229为0x0101。castingbar226→140642530对reason10仅清bar/功能栏，不走reason0的TextIndex155取消通知。真实中断仍Cancelled/reason0并保留诊断，未资格化旧保持维持原收尾；有界范围保持不以目标耗尽终止。当前原生证据、最小复现/发布与实机边界见[静默收尾](../history/implementation/combat/whip-keeping-quiet-end-20261017.md)。原生样本依据见[范围持续修正](../history/implementation/combat/whip-keeping-area-correction-20261017.md)；最新[首段资源锚点修复](../history/implementation/combat/whip-keeping-first-impact-anchor-fix-20261017.md)纠正资源回执后误取消，不改变包格式、输入敌人身份或一次资源接纳，源码/最小复现/发布与实机边界分别记录。此前停止路径见[持续阶段续修](../history/implementation/combat/whip-keeping-lifecycle-fix-20261017.md)。该包不产生伤害或重做资源提交；非保持方向技能、暗牙突并行位移及[我流命中停顿](../history/implementation/combat/tachi-keeping-native-hit-stop-20261013.md)各自边界保留。

## 证据与历史

字段、地址、原始导出及未确认语义保留在本页与[整理前完整记录](../history/snapshots/20261016/protocols/ordinary-skill-results.md)。原失败、旧验证、旧部署、历史实现与当前支持分开保存；本次整理没有重新执行IDA、业务测试或实机验收。

## 无独立角色动作的关联直线投射

当前S47988 reader14113DD50 →1404371B0 →140473880，对action=-1的shape1进入投射资源事件17分支，携带各终点与投射参数，不为每道波排完整角色动作。公共kind18关联直线能力仍只启动一次父S40994/S16863完整动作，在当前前段辅助键同时发各子S47988，后段正式命中键结算父本体伤害；两阶段共用一次首命中资源接纳。各波独立cast、target0/明确终点/动作FFFFFFFF；子Catalog无动作归一0与线上FFFFFFFF分开。S42606仍供其它已资格完整动作能力使用。

子伤害由Map按子长度/宽/速度与准确incarnation推进，结果仍用公共S8941，不以发波包宣告命中；父正式命中也使用原父定义和完整伤害预算，不能因关联发波而删掉本体。布局未变化，阶段划分/飞行/触发上限为公共服务端候选。当前Motion/最小复现、正常与失败证据、发布/实机边界见[父伤害与阶段修正](../history/implementation/combat/whip-wave-parent-damage-order-20261017.md)。
