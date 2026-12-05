# AI分组剩余字段与公共效果、喊话接线（2026-10-16）

## 结果与边界

本批只继续C_Ai三组剩余12槽。经MCP确认当前布局，并读清V15消费者后，已更新规范SQLite的12条字段证据、新导入/迁移规则、Catalog与通用场景消费者，接入阶段喊话、阶段附加效果、战斗技能喊话、定时列表重填喊话。

这12槽是“当前布局已确认、V15业务已读清、当前业务待验证”，不是新增12个当前已确认语义列。当前客户端可见消费者不执行服务端阶段调度；未找到其直接业务消费者，保留原`field_NNN`和`unverified`。本批物理列重命名0，符合未知字段不得仅凭参考强行命名的规则。现有AI9个已确认技能引用继续具名；三组共30槽中，9槽当前确认、21槽参考映射已入库。AI组外17个非键未知槽不在本批范围，挥空引用的执行触发仍未闭合。

## 样本与MCP

开工先分别执行Impact与ZoneServer的`uv run --frozen task ida:check`（后者`--port 13338`），随后经同端点核模块、完整输入哈希及基址。

| 样本 | 实际端点 | SHA-256 / ImageBase |
| --- | --- | --- |
| Impact game.bin | 192.168.1.9:13336/mcp | 21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2 / 0x140000000 |
| V15 ZoneServer | 192.168.1.9:13338/mcp | 363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f / 0x400000 |

当前packageindex SHA-256为`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`；C_Ai V.3/48原文SHA-256为`bb8335f55d6cd727e25d8443d5498cefb1068d1efdecf4e4cb88a4a874e5525d`。规范库仍为`work/runtime/sqlite/impact_client_18_0_1_58.db`。

本批原件在`work/exports/impact58_21b311448cd9/ai-group-fields-20261016/`及`work/exports/v15-server_ff7e039fe330/ai-group-fields-20261016/`。前批相同样本解析器/定时与战斗选择原件在相邻`ai-scene-fields-20261016`、`ai-stage-spawn-20261016`；本批明确复用，不冒充重新读取。部分旧函数反编译返回None，已通过同一MCP补齐ASM，包括MonsterSay、CheckUseSpell及Update，未根据失败结果猜测逻辑。

## 逐槽映射与调用链

Impact `0x141238660`当前组基址32+64*i，原列11+10*i至20+10*i。V15组基址24+112*i，组内旧deque布局比当前vector大56字节；尾部偏移不能直接照抄。

| 当前原列 | 当前对象偏移 | V15组内偏移与实际业务 |
| --- | --- | --- |
| 12/22/32 | DWORD36+64*i | +4，阶段喊话文本原键；StageShout `0xA75DC0` |
| 13/23/33 | DWORD40+64*i | +8，阶段附加效果原键；StageExtraBuff `0xA72470` |
| 16/26/36 | DWORD80+64*i | +104，所选战斗技能喊话；CheckUseBattleSpell `0xA76180`写AI+208 |
| 19/29/39 | DWORD84+64*i | +108，定时列表重填喊话；CheckUseTimingSpell `0xA763A0` |

`DetermineAttackMode@0xA767A0`先确定阶段，再执行StageShout、StageExtraBuff，随后定时技能优先、战斗技能其次。因此阶段副作用不应由“有可执行伤害动作”这一条件一并屏蔽。

StageShout仅旧普通怪类型11执行，每阶段用独立标记（AI+52+12*i）保证一次。该旧类型号不作为当前Impact类型号；当前Catalog以已确认的interaction type5资格开启此分支。文本0也消耗本阶段喊话机会。本地状态归本次出生incarnation，观察者、换角色、AOI重入不会重启。

StageExtraBuff读取正signed32效果ID，已执行标记在AI+60+12*i；先`FindEnchant@0xA338A0(effect_id,0,0)`，已有同效果则不执行、也不置标记，消失后仍有机会尝试。否则走`CEffectFactory::EffectToLife@0x45FFB0`，施加者/目标均为自身，duration=-2，save=false。这里是C_Enchant效果，不是施放同号C_Spell。旧端调用返回即置标记；本地采用更严格的公共提交边界，在效果提交成功后才记为完成。

战斗选择下降到较早阶段时，喊话必须来自实际选中的组。`CheckUseSpell@0xA76AA0`经施法分支后，普通怪在`0xA76FAB`读取AI+0xD0，`0xA76FB4`调用MonsterSay，不能在每次概率尝试或命中时重复。`0xA7737E`的另一分支读取+0xCC，属于旧ElfPet类型1291特例，本批不混为普通怪分组文本。

定时选择只有“本次清空/重填队列，并选中有定义的队首”才更新阶段时钟和喊话；正常消费尾部不再喊话。后续冷却/距离/执行能力拒绝不会恢复队首，也不把重填喊话改成每次真正打中才发送。

`MonsterSay@0xA750F0`普通分支经GameData vtable+0x2E0，实际`QueryDialogue@0xC24B60`查询CDialogueData并取文本；不是C_TextIndex。旧ElfPet另走+0x2D0，不套到当前普通怪。当前C_Dialogue/T_Dialogue_cn原键与文本布局已有当前消费者证据，原文及翻译SHA分别为`48740cd2f7869deeab0c09c0b4f42615a37d4bceacaa200bdf71bc1b2c4485cb`、`180f500979c8a33775fa1b20497a167997207a99936687991b1786109eace4dc`。

## 通用实现

- ClientAiRuntimeFieldEvidence从原行读入四类DWORD参数，同一个For入口同时服务新导入和现库证据刷新，完整标注CURRENT_BUSINESS_UNVERIFIED及两样本边界。
- ClientMonsterSkillCatalog在加载时解析/冻结阶段文本及效果能力；ClientSceneDialogue与既有生成器动作共用C_Dialogue/T_Dialogue_cn读取。场景Tick不查数据库，不建立JSON/CSV运行资料副本。缺失/重复文本、NUL、超长或含未实现百分号替换语法保留可定位诊断，不猜角色名。
- CandidateMonsterSkillSchedule保存每阶段喊话、效果排队/提交/永久失败状态；返回/清技能队列不清阶段一次性标记，新出生使用新实例。选择结果携带实际组号和重填标记，消除回退技能错喊当前HP组文本的歧义。
- SharedSceneMonsterStages为所有合格普通怪复用阶段入口，阶段副作用不依赖Actions.Count。附加效果复用现有场景效果owner及PendingAreaChild队列，正ID、kind1/2和无静态能力缺口才接纳；同效果活跃不重复排队。一次提交前保持pending，Busy保留原提案重试；成功才完成，永久失败记公共效果诊断并停止本次出生的无休止重试。伤害施放等本阶段效果提交/属性控制发布之后再选择。
- 效果走现有TryCommitCombatEffectStateCore，复用属性、控制、Buff发布、到期、End及移除。沿用-2公共时长语义，不另造永久Buff、不新增业务数据库保存路径。
- 阶段/技能文本进入既有有界场景动作journal，ActionId0是内部纯文本事件，出口只发已有S41006 MonsterSay，不发动画0。快照单独提供当前出生身份，不要求怪物有巡逻状态。已可见且仍可见、相同出生身份、仍存活的怪物才发布；新视图从journal边界开始，离开/重入不补播旧喊话。现代Map与旧组合宿主均走同一ZoneSceneRuntime表现出口，没有另建第二个发送者。

本批没有按怪物/技能/地图ID加例外，正常布置与跨图临时普通怪共用Catalog/场景入口。玩家所有的召唤物仍有独立调度，不能据此宣称其已完整采用普通怪阶段状态机；无合格AI/效果/文本的数据保留各自诊断。

## 实际入库与检查

使用已增量编译的资料工具执行现有`scene-ai-fields`命令，同一事务校验来源/样本并更新字典。输出物理语义列重命名0，12条目标字典evidence实际改变。迁移前后摘要在本批Impact原件目录的`db-before.json`/`db-after.json`：

- C_Ai行数5119；数据行及身份/原值整体摘要均为`455bf24f904b384748555d987fd95bae413fb5bb2de2b64f3f9c10f14770fa48`。
- data_ai物理表定义、来源记录、payload SHA保持一致。
- 字典仍为confirmed9、source_key1、unverified38；未把参考语义偷计为当前确认。
- 12槽非零配置数依原列顺序为6/90/48/49、12/76/38/46、15/145/36/25；附加效果引用均有唯一当前C_Enchant记录。喊话原29含缺失原文ID57814，交给Catalog诊断，未新增伪文本或同号其他表回退。

必要生产/资料工具增量编译通过，0警告0错误；仅本批生产修改文件的server:reuse:check（含规范库字段检查）及文件空白/冲突、文档引用检查完成。测试工程未编译、测试未执行，服务未更新重启，实机表现未验收。已有共用文件的其它在途改动保留，未按整份文件回退或覆盖。

已补到既有MonsterSkill测试入口、待集中测试：三阶段一次性/新出生重置、已有同效果跳过后可再次尝试、pending提交不重复、回退组号、重填有效头与后续尾部差异、站桩喊话身份、无伤害动作的独立阶段副作用、场景公共效果/Buff接线。另待覆盖Busy/永久失败、阶段效果正常到期与End、原29缺失文本、百分号替换诊断、多观察者/AOI重入、死亡重生和实际客户端显示。

更新前模块/协议/状态全文保存在`docs/history/snapshots/20261016/ai-group-runtime-before/`，逐文件SHA与路径在本批原件目录`document-snapshots.json`，本报告不改变旧阶段的验收范围。
