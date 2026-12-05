# 完整空 AI 的拥有者召唤生命周期

本批由运行011真实火炮010触发。`work/logs/20261019/remaining-cannon-held-010/input-2972-52107-0.json`记录角色2972、52107已接受，输入完成全蓄和keyup，但没有以此宣布召唤或治疗通过；总目标同批Map原日志10:36:57定位到`effect-world-action-preparation-rejected: CandidateEffectSummonCommand(2972->2972)`，随后`self-skill-effect-commit-rejected`。原失败不覆盖、不回填。52109同批伤害、控制和scope结果由该批总记录维护，不借用它证明52107。

## 当前规范来源与根因

只读规范库仍为`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`，当前Game SHA-256为`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`、index为`f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。已核source_tables/source_layouts/field_dictionary：C_Biology V.11/71列/27008行，SHA-256 `75e1bcb532d425b0120c242ba8b58f352a1259629d69ecc21709f95b27a23b06`；C_Ai V.3/48列/5120行，SHA-256 `1abcdb0240161294c74823b67b230927cec4da09d4086670cb4b022cc1eb6597`。原列30..32和64仍保留编号及候选业务标签，没有新增confirmed语义或数据库写入。

按原client_id/原组字段读取：组38401共有150个等级定义，全部category6、interaction type4、AI10005，出生候选原30..32全空。AI10005是完整当前定义，其walk/run原值18/18，不能描述成“零速AI缺失”；完整三阶段battle/timed skill、stage effect、全部对话和whiff引用均空。第1/60/88/100级模板分别38401/38460/38488/38500，101级起其它ID仍按原组选择。等级100以上继续受既有普通属性算法资格限制，本批没有以低档模板回退代替高档。

52115根的2077选择组38401，另有1084→51393及1084→51217；这些是施法者图。38401的AI和出生图中不存在自动队友恢复技能。源原件为`work/exports/18.0.1.58_21b311448cd9/idle-owned-summon-20261019/current-sources.json`，SHA-256 `c7c284017b62dea1afc388b69dc4de39625dd39fbea29b7feb9def57e872f28a`，仅为研究证据，运行仍只读Catalog。

准确拒绝门位于`ZoneSceneDefinition.PrepareEffectSummon`的owned分支：`Actions.Count==0 && CandidateBirthEffects.Count==0`直接返回null。它把完整空闲图与没有AI执行能力混在一起。独立FixedEmitterProfile要求非空birth的门没有命中本次2077路径，也不应为修水晶而放宽发射器图资格。

## 公共修复

`SceneMonsterSkillProfile.IdleOwned`只由当前Catalog完整形状授予：type4/category6、当前AI和生物定义身份一致、48列和Runtime三threshold完整、全部三phase存在、Gaps为空、actions/birth/knownSkill/whiff全空，且所有stage效果/对话和战斗/定时技能引用均为0。缺失、未知、部分AI或有未映射行为的图不能借该能力变成成功；不完整空AI额外保留`owned-idle-ai-runtime-source-unqualified`诊断。

Scene仍核模型、HP、等级、攻击/防御属性和body等既有资格；只在精确`IdleOwned`、同biology/AI、空原birth、无gap时允许无action/birth的owned图。拒绝时输出模板、AI、actions、birth和gap，保留可定位原因。

Owned dispatcher显式处理idle：默认选技返回空，不因拥有者选中敌人而制造攻击、追击或恢复动作。现有category6静止策略继续使用，本批没有把原18/18改成0，也没有引入移动速度回退。

拥有者、LifetimeOwner、SourceInstanceId、源根有效期、同slot替换、owner死亡/离线退场、召唤体死亡与尸体回收继续原公共路径。空闲能力不绕过任一身份或寿命门。普通出生effect queue为空时正常不排入虚构effect；没有制造一个无动作技能来满足非空检查，也没有增加固定周期治疗。

原有召唤属性候选算法及来源标签保持，不新增V15下载、分析或算法参考。该源码节点不修改CurrentSkillEffectCatalog、kind6、测试入口、PG或服务状态。

## 必须取得的真实证据

1. 复用2972和现有专精/装备，以真实全蓄52107产生一个正确组/选定等级的水晶actor，记录模板、actor/incarnation、owner lease、parent instance和寿命；接纳或无动作结束帧不能代替出生证据。
2. 水晶无自动攻击/队友恢复图；选中敌方目标并观察完整窗口，不能出现编造的自动技能或重复错误。其外观或AOI存在不证明治疗。
3. 为owner留真实恢复空间，单独核52115的1084→51217实际HP delta、对应图和有效期。满血delta0应记为受上限限制，不能借出生、buff或说明文字宣布恢复通过；不向队友自动治疗作承诺。
4. 实际寿命到期、同slot重召替换、owner死亡/正常离线，逐项核旧actor退场、精确源实例失效、owner/lease未串用和正常回收；真实账号/库存/进度保留，最后Confirmed释放。
5. 复用一条已有攻击或birth-only拥有者召唤，核其真实原图仍执行；未知AI和非空未资格图仍留下拒绝矩阵，不能把它们计为空闲覆盖。

四文件轻量`server:reuse:check`通过、选定diff检查通过，清单`work/tmp/remaining-idle-owned-summon-files.json`。未构建、部署或运行；本修复晚于运行011，真实重新验收由总目标安排。

## 016后只读生命周期审计

运行014、harness015的`work/logs/20261019/remaining-cannon-crystal-016/`保留原件。其请求标签虽为full，实际S40994准备确认晚于输入976.9904ms，松键只晚于确认473.7468ms；Map原日志`work/logs/20261019/services/map/4b85e66b51054d08a37a91589b37b3a8/stdout.log:74`明确`stage=0`，随后读取biology38388炮塔。该批属于请求端持有时钟误计，不能证明满蓄水晶、恢复或全蓄根选图。修后计时的019由总目标另批验证，本节不预先写其结果。

016的base召唤还存在独立生命周期问题：10:49:21.48出生后很快退场，C0000333的HP−142118是召唤清理，不能计为敌方伤害或恢复，30秒寿命尚未通过。只读追踪确认，2077已绑定**正确的内层52114实例**，寿命取该实例的ExpiresAt；1999调用的C_Spell52114/52115的根持续300t，未被改用外层C_Spell52107的10t。不能通过改为无parent、独立30秒来掩盖问题。

当前链为：外层52107先1999→52114；内层52114运行2077构造world action，再1084→51393，此时内层新父实例在Once阶段暂时detached，1823只清到已有其它根，之后52114 Attach；外层再执行1084→51393，refresh再次运行1823，将已经Attach的**新52114**删除。world action仍已排入，因而会出生；下一次`OwnedSummonSourceAlive`准确发现parent不在而退场。1823是Once删除，不应归因为51393到期才删除。准确parent退休契约本身在工作，缺口是“清旧”阶段和“建新”阶段的顺序。

同版本全库68084条C_Enchant只读原宏图审计发现48个2077根。其中6个根51187/51218/52114/52115/52116/52118调用纯1823子51393且清理集合含自身；直接内层执行时自身detached，不应据此全局改变删除语义。现有C_Spell自体根52114/52115/52116/52117分别指向52114/52115/52116/52118，持续均300t；51187/51218没有同ID的直接C_Spell根，寿命须继续读实际调用方，不能统一写死300t。完整直接形状“控制根1999→自体拥有者召唤，再1084纯删除子覆盖新根”当前只见52107一条；这是资料盘点，不是以一个ID授予功能。

拟议公共typed阶段为`OwnedSummonControlPhases`：资格要求完整自体effect-only触发技能、正根寿命、已资格2077拥有者根，以及同一控制图中概率100、无随机、AtCaster的纯1823清理子，删除集合与被构造的拥有者根相交。只将这一个已资格控制图的清理子提前到Construct之前，保留该子的所有参数、级别、寿命和其它Once相对顺序；未知、混合副作用或未资格图继续诊断。普通1823仍对当时完整staged state删除，绝不全局限制为Before快照，也不按52107/51393白名单改次序。

另建议发布前验证所有非IndependentLifetime的staged召唤：准确Runtime/LifetimeOwner/SourceInstanceId须在最终detached state仍有效，否则整批拒绝并给源实例诊断，防止同图删掉parent后仍出生一帧。此防线不把parent寿命复制为独立计时，不放宽owner死亡、换装/替换或离线退休。

满蓄当前Common投影已先执行base共有清理，再执行选中的52111→52115，次序可能已避免本问题，但必须以修后计时的真实full帧、实际parent和存活期限验证；不能从base016或外观推断。以上仅审计和拟方案，未修改服务器源码或运行版本。

## 清旧阶段与最终来源防线源码节点

后续已按授权实现公共`CandidateOwnedSummonControlPhases`，作为晚于运行014的独立源码节点。Catalog从完整当前控制图识别1999自体零伤害技能、100%正持续根、已编译无gap且含2077的非独立拥有者召唤根，以及删除集合与这些根相交的后置1084子。前移的子必须100%、非随机、AtCaster、不交换参与者、单一原子根，且该根只有1823、无事件/周期/堆叠/冲突属性；当前可用raw flags限0或0x1000，不为这些位补未经确认的名称。完整候选形状缺一则保留`owned-summon-control-phase/...`诊断，不按任何技能、效果或生物ID授予成功。

typed阶段保存原始完整Once序列、准确构造命令与根集合、前置清理命令及候选来源。Runtime只在完整序列一致、caster=target、实际选定等级仍为相同自体正寿命100%根时执行PreCleanup，然后执行其余Once，后者相对顺序保持。清理仍运行原Child命令，保留原时长、级别开关、概率入口和普通1823对当时完整staged state的删除；没有全局Before快照过滤。此顺序来自当前原图和替换说明的本地候选，不宣称官服执行器已恢复。

蓄力Common投影移除全部1999构造后，携带的旧phase元数据不激活，原清理照常运行；只保留部分构造而修改原序列时明确拒绝，不能借旧metadata放宽。selected/full根仍走各自完整图，内层2077维持准确parent instance和其实际ExpiresAt，外层10t不替代内层300t。没有改为无parent或独立寿命。

`CreateProposal`在所有staged根、移除及健康后续完成后，检查每个非IndependentLifetime的owned或fixed-emitter召唤：OwnerRuntime必须是当前runtime，OwnedOwner和LifetimeOwner准确代次存在，SourceInstanceId仍在最终detached状态、SourceEffectId一致、源实例未到期。缺失返回`owned-summon-final-source-owner-unavailable`或`owned-summon-final-source-retired`并拒绝整批，阻止先出生一帧后才发现parent已删；普通非拥有者显式时长1070和明确IndependentLifetime路径不改。重基与健康后续重新建提案也复用同一防线。

修改文件清单为`work/tmp/remaining-owned-summon-control-files.json`：Program typed元数据、Factory收口、Runtime三个接点及两个独立partial，共5个服务端文件。选定文件reuse检查和diff检查通过。首次reuse调用因系统uv cache拒绝访问而未执行，改用工作区cache后通过；没有构建、部署、PG操作或测试运行，运行014不包含此修复。

修后真实最小复现需从实际S40994确认计时，以明确小于half门的base输入观察原炮塔准确出生、父根持续和完整30秒退场，再用full输入独立核水晶同项；同slot重召、owner死亡/离线及普通攻击召唤各有独立边界。混合副作用清理、概率不足100%、非自体/无正根寿命、已退休parent应拒绝，普通同事务1823仍应能删除当时新增根，不能为召唤修复改变其含义。019已在[独立记录](../history/validation/remaining-cannon-held-clock-019-20261019.md)取得实际准备后1450.0171ms持有、水晶10秒存活和本人+1711；这些是旧014的满蓄证据，不补base清旧修复、完整30秒寿命或自动队友治疗验收。
