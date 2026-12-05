# Impact 普通技能结果

> 2026-10-09 文档校正：前半是B07结果编码及当时拒绝阶段，末尾B23已接狂斩51501；后续[B28](../../../implementation/combat/combat-live-fixes-b28-20261009.md)扩横扫斩51502并修正技能失败响应与死亡同步。通用codec存在不等于全部技能、效果或实机完成；按具体成功子链登记。

日期：2026-10-08至2026-10-09，B07。状态：线格式、来源／目标顺序及部分表现标志已确认；
普通伤害计算、结果生产规则、完整施法流程和实机伤害验收仍待接入。

## 样本与验证

模块`game.bin`，Impact `18.0.1.58`，image base `0x140000000`，SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
本批先执行`uv run --frozen task ida:check`，13336 MCP握手成功；identity匹配完整哈希。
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
| `flags & 0x808`，且未先命中以上分支 | style2，无普通数字颜色更新 | 0x800与0x8的全部业务区别 |
| 负值或后续非正值fallback | 绿色style5，不能单凭数值符号定义完整技能类型 | 特殊技能生产规则 |

读取先后顺序有意义，不能简单按“任意包含8就是miss”处理所有组合。
原技能定义+360、来源是否存在、own／pet关系与客户端显示设置还会影响路径；
新encoder只命名已证实的表现mask，不据此实现服务端命中／暴击算法。

Field52为0时，`0x1404D7830`可以采用spell+180；随后连同flags流入
`0x1404D45C0`／`0x140471440`反应动画路径。
因此普通技能的值不可直接固定为跳跃的0。
Field57在bridge的`0x400`条件文字分支要求等于1；Field56未见本次路径使用，仍未知。
来源组件还清除该技能的使用状态，随后有统计、战斗文字及动作反应；
**本地HP提交必须由权威场景完成，不能把表现包当作扣血事务。**
S53742传递HP增量的依据仍见[战斗边界](../../../implementation/combat/combat-client-server-authority.md)。

官服30条非跳跃S8941：flags1有23条、8有2条、257有3条、1025／1281各1条；
28条非零数值为25–333，2条flags8／数值0。
Field56全0；Field57为1有19条、为0有11条。
51502有Field52=1012与201，二者都存在Field57=0；不能默认每个结果尾字节都1。

### 当前51501普通目标技能的显式结果映射

同版stream2477的8条51501结果（packet4303/4569/5030/5200/5339/5471/5565/5656）
全部Field52=0、Field56=0、Field57=1，含普通Hit、Miss和flags1025条件文字结果。
`CurrentSkillResultPresentation(ReactionSelector,Field56,Field57)`保留这三个明确当前输入；
历史B23只给51501设`(0,0,1)`，51502当时仍null。
B28已将51502接入，时序factory从当前实际模型的每个hit-like键提供ReactionSelector，
首次Field57=1、后续0；g/b/l2030为1012/201/1012，s2030保留原资料的0/0/0。
这项明确映射见[横扫斩完整链](../../../implementation/combat/sweep-skill-chain-b28-20261009.md)，不作通用尾字段默认。
codec要求资料映射非null；当前空效果分支使用Hit=1、Miss=8、Critical=0x101，
不添加未经该业务资格确认的0x400条件文字或死亡位。

本轮经13336 MCP重新check并核module/hash，`140438860`确认Field57在自身来源且flags0x400条件下
才等于1触发条件文字；`1404D7891..899`确认Field52=0从当前C_Spell+180补默认反应。
Field56本次仍没有见到消费者，取0的依据是该当前子集全部官服观测，完整生产含义仍待验证。
新证据目录`work/exports/18.0.1.58_21b311448cd9/targeted-skill-transport-20261009/`。
`skill-result-target-consumer.json`初次工具结果500/562行，引用的默认反应分支在完整可见前缀；
没有用截断尾部证明其他路径。

`TargetedSkillEventPackets`即时Started顺序40994→16863，Cut为8941。
2026-10-12准备分支先S40994（主技能、正时间、准备动作开启），成功到期只S16863（执行技能），
原生bridge140436E50自动清圣剑UI226；真正取消才S63186。
C44639短按松开及成功路径中断修复见[最新记录](../../../implementation/combat/holy-sword-held-release-20261012.md)。
`ZoneSceneRuntime`从与HP同一snapshot读取独立技能journal，只发给原source lease、已出生的已知目标，
保留terminal/retired目标incarnation验证，在移除前发布最后结果；
HP只由已有S53742 final-minus-sent发布，不按S8941再次扣血。
连接新建从journal边界开始；历史被裁剪只同步当前HP，不能补放不完整动作。
这些是当前样本统计，不是所有技能和等级的通用参数。

## I03 历史接入范围（2026-10-08）

新增`SkillResultPackets.Result(skillId, sourceActorId, targetActorId, resultValue, flags, Field52, Field56, Field57)`。
调用侧以来源／目标表达，编码严格按目标／来源顺序。
结果为int32，显式保留flags与尾字段；本地encoder要求技能正值与两个非零实例编号，
尚未覆盖空来源／空目标的生产策略。
`JumpPackets.SkillResult`复用此encoder，仍限制62005／62006且自指、零数值、flags1、尾0／1，
已有二段跳发送字节不变。

新增固定官服字段fixture，仅替换两个私人实例ID，验证异源／异目标顺序、signed位、
高位生物ID、次级结果尾0与旧跳跃完整字节。
RMI表细化到每个字段，并保持语义partial、普通成功施法未实现、实机普通伤害待验收。
**I03阶段C59811仍返回原生拒绝**：当时范围、当前攻击输入、CD和伤害公式未闭合，未发送虚假的成功战斗。
这一批接入的是可复用结果编码，不是普通技能战斗完成。

## B23 当前成功子链（2026-10-09）

当前 C59811 已接入双手斧一级角色已学习的狂斩51501。开始发布40994→16863，
实例定时器在首次命中前执行V15怒气攻击触发、双方存活检查和首次武器磨损，
再计算实际伤害、提交共享HP与仇恨并发布8941；HP通知仍由共享快照统一发布。
动作、冷却、施法间隔、怒气增长与四档效果使用当前资料映射后的V15流程。
耐久和完整装备属性通过SQLite存储适配；自身库存更新独立于目标的可见性。

第四档51245效果的S45144会由当前客户端消费并改HP，因此它使用独立的实际伤害journal，
发布前校正已发HP基线，发布后更新基线，不再重复发送相同HP增量。
SQL忙时首次命中保留阶段，已成功的怒气伤害不会随武器事务重试而重复。

本阶段不将51502横扫斩的范围施法、其他职业/等级、满足烙印条件的复杂子效果、
PVP、奖励和掉落计为已接入。狂斩与怒气的实机表现仍待验收。
全链支持范围见[四条请求链路](../../../implementation/combat/four-request-chain-b23-20261009.md)，
V15调用链与当前映射见[效果与怒气适配](../../../implementation/combat/player-skill-effects-fury-adaptation-b23-20261009.md)。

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

八字节自身输入为C41097，独立XY请求为C28196。shape9出招锁定有序目标ID／实例／XY，S16863后补S42606供客户端建立接力队列；伤害消费同一锁定链。协议证据与实机边界见[自身施法与弹跳目标链](../../../implementation/combat/holy-centered-chain-20261012.md)。

## 2026-10-13保持动作的显式标量入口

当前Impact S16863携带显式动作选择器时，经`0x14052BFF0 → ACTOR224 → 0x1403C5730 → 0x1404D8380`启动完整动作和资源时间线，并从当前Spell flags bit41写actor+508。命中回调`0x1404D5D00/0x1404D6350`据此跳过普通玩家命中停顿`0x1403ED340`。S42606直接走`0x1404DC2D0`，没有这个保持状态赋值；不能对保持族仅按shape1无条件选择完整方向包。

公共保持族每轮使用S16863显式当前动作与byte114冷却跳过位、公共S3857归零；输入起手只发一次。非保持方向技能和暗牙突并行位移分支维持原入口。该状态证据、样本哈希、发包最小复现与实机边界见[我流原生命中停顿](../../../implementation/combat/tachi-keeping-native-hit-stop-20261013.md)。
