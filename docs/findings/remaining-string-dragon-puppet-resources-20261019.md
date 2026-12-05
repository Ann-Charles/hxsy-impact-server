# 撼魂弦与幻龙偶资源公共入口（2026-10-19，进行中）

## 当前依据与修复范围

本批业务资料显式读取 `work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`，游戏与索引身份沿 `ClientResourceIdentity`。当前 C_Spell 87列/18135行 SHA-256 `23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`，C_Enchant 63列/68084行 SHA-256 `86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`，T_TextIndex_cn 50794行 SHA-256 `0b9d80d52566dfc34df58ccaf31f54960050b0ddfb8e6edebe720d95af5882bc`。早先只读 SQLite connector 返回旧来源摘要，未作为当前依据沿用；已对显式规范库重新核对本批49条职业记录、关键文字与资源关系，相关参数相同，来源身份以本段为准。

原先 `PlayerSkillProfessionHooks` 用 selector 单键分派，裸 selector10/27 会先进入魔枪入口。当前资料显示魔枪、撼魂弦和幻龙偶共享这些编号，但完整参数和职业不同。现改为同selector候选组，只有完整职业/参数形状匹配的一个hook可以通过；重复匹配明确诊断，不默认选第一个。魔枪学习与挂接也先要求当前定义的职业mask16384，保持其四标量双印规则，避免影响另两个资源家族。

新代码只读取当前资料，不更名未确认字段，不新增V15参考。C表原值/当前文字、业务映射候选、源码、运行验证分别裁定。

## 撼魂弦

当前C_Spell的class32768中，selector10的key0是1/2/3单个音符；18条普通/专精变体均读取同一完整规则。selector28的当前有序选择向量指向三条selector27释放，后者key0..2各一个所需音符。TextIndex6287和当前技能说明给出三色魔音与依序组合；蓝/金/紫原值由当前定义读取，不用技能ID映射。

`ClientResonanceStringCatalog`缓存完整产生/释放定义及controller关系。隐藏释放先核对当前三音顺序，再从唯一实际正值登记且资格成立的controller继承等级；不写永久学习状态。无参数的同组内部追击别名不自动成为玩家可学释放。`CandidateResonanceState`是原 `CandidateCombatEffectRuntime.Owner` 的不可变值，随Fork、相等比较、提案提交和准确incarnation共同维护。

当前本地候选：容量三个；成功施法接纳增添一音；已满时左移最旧音；完整释放消费全部三个；失败不产生/消费。队列版本和有序值随原技能计划捕获，二次资格/共同完成前严格比对，迟到输入不能消费后来产生的新队列。资源操作与原additional-root走同一提案，未给技能增加独立数据库连接或计时器。目标效果、真实HP、护盾与队伍受益沿公共有序执行器。

当前Impact MCP远程同批确认 S51698：factory1410F4490，reader141140CF0（adjuster141140CD8）读取u16条数及u16条目，consumer14042A540将msg+32向量复制至actor+3240并发GuitarWnd event1004；140A6DAC0仅显示三槽。自观测发布已按此接入，初始空队列与后续Revision变化都发送；该协议证据不能把FIFO和施法产生时点升级为官服公式。原件在`work/exports/18.0.1.58_21b311448cd9/remaining-professions-20261019/`的guitar-message-reader-body、guitar-notification-consumer、guitar-event-handler记录。

## 幻龙偶资料与待接线项

当前class65536的selector11..18与19..26可按原spell-group及相差8的selector配对，key0=1/2区分锤/炮。增强形态从当前组继承普通技能学习资格，不能把定义存在当作已学。selector27的key0为所需当前效果、key1为1；selector0的专精别名必须沿准确原group继承释放门，不能因空变量跳过。

TextIndex9207明确先两片天翼变色，下一次锤/炮技能才依组合转换充能；本批不会用每次施法简单+1替代这个机制。当前T_Enchant确认两个下一击增强marker、一般满能量判断、两种比例carrier与平衡判断。Catalog从当前一般释放根的子效果1823三项向量及同一释放技的完整2215/同flags家族提取六项关系；增强/比例顺序及文字依据属于显式当前本地映射，不宣称一般1823或2215字段语义升级。

当前Impact MCP140AA40A0确认actor+3288/+3296为byte天翼向量，1粉/2蓝；actor+3312为BlueEnergy byte、+3313为PinkEnergy byte；两者总和达到0x64才触发满能量闪光。140AA2980绑定四角WingBG、蓝粉ChargeBG、DragonAwakening及Text9207。量尺100是当前客户端显示事实，充能算法仍须单列候选；原件magic-doll-resource-ui-012.json。

同批S39648（Zone ordinal908）factory1410F4860，reader adjuster141135D54→body141135D60确认wire为u16翼数量、count个u8翼颜色、u8粉能量、u8蓝能量；dispatch1411768F0经1414C5CF0+944至consumer14042A750安装msg+40向量、msg+33粉与msg+32蓝，物件offset顺序不能直接当作wire顺序。已接self-only初始同步与Revision变化发布；原件magic-doll-reader-body-019、consumer016、factory/dispatch017。当前锤/炮分别对应粉/蓝、selector mode1/2的业务对应保持显式本地映射。

当前C_Parameter数值来源已确认布局3列与SHA-256`d9dbcb6ee6a39fc888d191c113b9da02a8942288fa6af455abf2ef84ef8fd831`；970=120272、971=120273、976=120291、977=120293与当前marker图闭合。978原始数值20用于本批显式每翼增量候选，978的业务语义仍未确认。Catalog从规范库读取而非硬编码20；缺失、来源不符或非正整数返回诊断。运行策略对象必须具有完整量尺、增量和provenance，允许服务构造方显式覆盖，不使用任意默认数值。

`CandidateDragonPuppetState`已纳入同一Runtime.Owner/Fork/Same及快照。当前本地算法：前两次锤/炮依序填翼，相同翼生成对应下一击增强来源；第三次施法按已存两翼转换，各翼量由明确策略给定，总量不超100，混色不足整组容量时按两翼比例裁剪；已满时仍保留施法，不超额加能。普通请求在准确自持下一击marker或解印carrier时自动使用当前配对增强定义，继承主技能公式来源与CD；直接请求隐藏增强只从准确正值登记主技借用学习资格。selector0专精释放别名同样经过当前group资源门。

增强marker移除、满量与锤/炮/均衡carrier安装均经过原Apply/Cleanup图；释放消费在同一提案核对旧Revision、准确自持所需marker和能量。解印自己的现有根图负责延迟清除比例判断、增强窗口及冷却，充能禁用读取实际carrier/冷却实例，未另写固定30秒计时器。当前120293经条件分支可为1t或300t，读取实际实例也保留这类修饰。候选采用施法接纳时点，后续动作取消与命中失败不退款，须在真实事件记录中明确区分。

## 7015指定技能禁用公共能力

幻龙偶解印的短暂无法移动自根120340同时含7015/62005。62005是当前地面跳跃；本批最初把它称作普通攻击属于错误推测，未按该推测修改普攻。显式规范库共有93个7015宏槽，当前10014文字明确禁止62047/62048，43452文字明确禁止59053。这些同类原值/说明支持“持有来源期间禁用所列技能”的本地映射，不需要V15补齐。

编译器输出完整typed技能列表，零/非法/缺当前定义整槽拒绝；直接duration-1因无寿命owner明确拒绝。运行时从准确存活effect实例及其实际RuntimeProgram读取禁用技能，重复来源、刷新、撤销、到期、死亡移除和退场沿原效果图，不另建计时器/普通攻击开关。正常技能门与内建跳跃入口共用同一owner读取；原技能ID与当前组别均核对。来源公式资格只承认Runtime实际持有的SkillBlock来源，不把外部声明当作已执行。纯属性、纯资源wrapper、有限事件与指令投影等类别增加该能力的排除门，避免新状态被旧“纯图”分类静默丢弃。

93槽是资料影响范围，不能写成93种玩法全部通过；纯被动、非玩家AI和其它业务专用技能生产/消费仍须按真实图与入口逐项核对。

## 攻击事件公共能力补齐

trigger16原已被当前event编译器与攻击宏执行器归为攻击后自身事件，但永久事件Catalog、跨进程来源反序列化和场景装备事件分派仍只接1/2。现统一纳入16并沿原自身目标出口，未新增第二次roll或事件owner。当前纯modifier carrier的完整事件类别门也同步包含16。

当前50686说明明确攻击增加暴击率、至多10层且暴击后清空，再由7002 End产生当前属性子根。其event原始flags为0x10；本批未放开该bit的所有形状，只为“有限、有界叠层、纯属性且具有完整100%自身End属性子图”的完整能力授予`ConsumeOnOutgoingCritical`。原flags、未知语义与来源身份保留，子图存在缺口、伤害/控制/范围/外部目标或未知附加phase仍拒绝。

来源暴击回执现可独立于受击者的装备Runtime排队。处理次序为公共attack宏、该命中的普通equipment event、对应critical回执；消费时读取当时实际持有的准确event实例，统一RemoveInstance/Cleanup撤销全部层、属性和时钟，并执行同一个End图。未在命中前捕获待清层ID，避免本次暴击刚生成的一层残留；未把永久被动登记一并删除。受击暴击2148与已有物理暴击目标事件保留原分工。该时序及包含本次暴击新增层的清空规则为显式本地候选，须以真实非暴击→暴击、无层首暴击、连续暴击、叠至上限、到期/撤装等事件验证。

当前50458/50460的普通3104(P1=自身effect key、其余为0)与单层有限event构成防重来源。完整类条件现与event宏一起投影，并从永久属性投影扣除准确源slot；运行时仅该已获能力的条件检查准确活event实例，不把永久PassiveMarker或外部声明当作活Buff。其它3103/3104的caster/owner/type/stack语义未改变。待实际观察首次proc、窗口内重复受阻、窗口结束重新proc，以及其它subject条件仍按原目标裁定。

### source-recheck002 后的公共生命周期修正

真实执行的source-recheck002（harness007）仍在50686返回`effect-event-critical-stack-lifecycle-unqualified/raw0x10`，该失败保留。最小只读定位发现：`Compile(view)`已经是IsEventProjection的有限实例，却因7002再生成`PassiveSourceLifecycle`，导致完整纯属性body门正确拒绝第二个生命周期owner。现修正永久来源投影器先排除IsEventProjection；没有删除typed门，也未把同一个End交给两个来源。真实回执的清层/End行为仍待后续验证。

同批火炮route1继续暴露50823 event flags0x1004的未知0x4。当前规范库完整同bit事件家族共7条（含普通装备/套装与专精三档），均为event3受击、自身kind1、单层有限2034伤害减免，普通源另提供永久HP/防御。已核原值及当前中文说明，仅为这一完整能力授予既有`FiniteAttributeEventLifecycle`：实际实例拥有刷新、属性贡献、到期撤销；rawbit用途仍unverified，控制、外部目标、其它宏、周期或永久图不因此获得许可，不倒改已提交伤害。原始资料证据位于`work/exports/18.0.1.58_21b311448cd9/remaining-professions-20261019/event-capability-source-recheck-003.json`。

这次SourceLifecycle/Extended两文件轻量复用与diff检查通过，源清单增至43个。改动属于production008之后的下一构建节点，未回填008或旧source通过范围，未独立执行构建、实打、PG或服务操作。

## 待真实账号集中验证

本批后续已修幻龙偶lazy Catalog的完整比例carrier撤销集合门，并补四族typed getter源预检、升龙棍隐藏/基技公共CD及独立原生资源驱动。输入序列、当前六种魔弹效果消费者、接线选项与未运行边界见[资源矩阵准备](remaining-resource-native-matrix-20261019.md)。新变化不回填node009或旧来源通过范围。

source-recheck004明确暴露kind6三音终端与60001空释放别名不同于普通音符族；当前来源图、严格保留123/311/222的1999公共FIFO候选和仍拒60001的边界见[生成序列续查](remaining-resonance-generated-sequences-20261019.md)。该后续源码不回填011/013已部署或已验。

- 正常技能逐次产生音符，三条释放的准确顺序、不同组合拒绝、旧队列版本拒绝；非法目标/资源/CD/未登记请求不改变队列。
- 左右专精切换/成长/撤销时，controller、独立授予技和变体使用当前登记与完整图；不借旧键或零级项恢复能力。
- 幻龙偶两翼顺序、锤/炮增强、组合转换、满能量/平衡释放与耗尽，必须同时核对实际来源marker、准确动作/技能结果及目标HP。
- 死亡/正常跨图/退选重进、准确owner退休与重登的资源、临时来源和增强态边界分别记录；真实账号、库存与进度保留。
- 原生资源包、GUI/动作/图标、最终精确公式是独立验收面；源码存在、编译成功和木桩单次结果不替代三队Boss和稳定性复测。

截至本文：撼魂弦接线与当前S51698发布已写，幻龙偶Catalog/typed公共算法/学习/选型/施法接纳/S39648发布已写；7015及event公共能力补齐已写。38个原修改文件与9个后续event文件的轻量`server:reuse:check`及`git diff --check`通过；首轮uv默认缓存拒绝访问后，使用工作区缓存重试成功。根代理首轮002构建通过，后续能力尚待下一批增量构建，未据此宣称新机制玩法通过。业务PG、服务启停、构建与测试执行由根代理统一处理，本子任务未执行。
