# NPC打开后直入任务对白（2026-10-16）

## 故障与范围

用户截图为3240「丝卡蒂的委托」送物目标，安妮塔的NPC菜单显示
`#&7$安妮塔##br#`。用户明确期望「打开NPC后直接进入任务对白」，不涉及自动寻路抵达触发。
先检查当前Game/Map日志；现有日志没有解析后的本次C27827/3240转交记录，不声称抓到按钮的独立包。
源码确认GameQuestBusiness把ItemGiven/ItemGot的完整DialogueId当作普通菜单标签，
然后等待C58997再扣物/发物和进入对白。当前C_Dialogue32405/32406/32407本身包含
`#&7$…#`、`#br#`、`#npc$$821$1#`等合法对白标记，中文正常；本次不是编码或导入数据修复。

## 当前Impact证据

本轮执行`uv run --frozen task ida:check`，经同一`192.168.1.9:13336/mcp`读取：
game.bin，SHA256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，base `0x140000000`。
查询与输出保存于`work/exports/18.0.1.58_21b311448cd9/quest-npc-auto-dialogue-20261016/`。

- S19722消费者`140407FA0`向NpcTalkWnd发送UI206；`14091F260`将header放入窗口+544的对白向量，
  选项token/text/aux分别复制到+568/+592/+640。
- `140921E10`在`14092259E`按header查询C_Dialogue，再于`1409225AA`交给`140919D20`。
  后者执行角色替换与对白分段，`14091A433..14091A44D`把`#br#`转为换行。
- 普通菜单标签经`14091CB50→140918560→140920310`。正token按C_Dialogue直接取文字，
  不经过上述整段对白解析；因此把完整任务对白塞进菜单会显示原始标记。
- `140920310`的`(uint)(token+9)<=8`分支使用包内text，覆盖signed token -9..-1；
  -3另解析任务ID并取任务名。此次多个转交选项使用-1（wire FFFFFFFF）加当前Catalog任务名，
  不使用会参与客户端单选自动提交的-2/-3，不剥除或改写原对白标记。

静态资料来自规范只读库`work/runtime/sqlite/impact_client_18_0_1_58.db`；
资源索引SHA256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
C_Mission/C_Dialogue/C_Biology来源hash分别为：

- `47c1e0726f7f0eabf9c2e0d33d10ada3a607edb650de24d7c6116191cf3696a0`
- `48740cd2f7869deeab0c09c0b4f42615a37d4bceacaa200bdf71bc1b2c4485cb`
- `10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450`

## 公共实现

GameQuestBusiness.PlanInteract在原可信NPC资格、任务刷新及NpcTalk事件之后，
用同一内存角色源查询可执行ItemGiven/ItemGot。唯一候选直接进入共用PlanItemTransfer，
多个候选保留任务名选择及原普通菜单，避免按任务ID优先误交。
PlanSelect也复用相同入口，不复制扣物、发物或目标结算。

PlanItemTransfer继续使用NativeQuestStore.PlanItemTransferMemory的原任务状态/版本/slot/NPC/参数/计数校验、
公共库存消费或创建、目标置1与Ready判断。库存通知先于S13039/PMS3或4，
最后S19722以原DialogueId为header、零选项打开完整对白；全部仍是共同完成前的提案，
由原Game/Map契约完成后发布并交Archive异步保存，不新增SQL、轮询或单任务例外。
打开已完成该步骤的NPC恢复原普通任务/对话/商店入口。actor0任务卡关闭保护保持不变。

V15业务依据复用[原送收物家族记录](quest-npc-item-transfer-families-20261011.md)：
MissionServer `556AA0→441AF0`（Give）与`554FF0→442070`（Got），ZoneServer物品mode9/10。
参考样本MissionServer SHA256 `b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b`，
ZoneServer `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，base均为`0x400000`。
本轮未重新查询V15；V15原记录为选择后结算，唯一候选自动进入是此次用户要求的本地路由策略，
不能宣称V15或当前官服必然采用同一自动策略。原92个来源任务统计不升级为92条完整任务验收。

## 定向验证、构建与交付状态

实际故障只执行新增最小组`Quest NPC automatic rich dialogue and shared item transfer reproduction`：

- 完整原3240三个NPC/送物目标：10209、10210、10211；每次直接对白、准确扣物及PMS4，三步后Ready。
- 原1079收物目标10020：自动发物、PMS3、重复打开不重复发；满包拒绝且原目标/库存不变。
- 缺少可信NPC身份拒绝；已完成步骤恢复原菜单和商店选择。
- 当前真实1172/1709同在NPC10037：不自动选择，wire -1加各自任务名，显式选择仅结算选中的任务；旧版本重放拒绝。
- 库存通知在进度之前，不发S18443覆盖追踪；纯提案未打开业务库。

输入是当前Catalog及人工准备的Active角色内存，不是完整接取前置/奖励或跨进程实机验收。
测试和报告位于`work/logs/20261016/quest-npc-auto-dialogue-tests-final.{log,json}`，selected1/passed1。
必要增量构建通过（0警告/0错误）；第一次测试项目构建被已有CostumeRequirementTests的uint→int参数阻断，
保留原失败日志，并仅对该夹具加checked转换以适配现有CharacterStore.Create签名，未执行时装测试组。
最终构建日志为`quest-npc-auto-dialogue-build-final.log`。修改生产文件的reuse轻量检查通过。

用户随后明确授权「现在更新」，本批**五服务已更新**。复用上述最小组，完成五宿主的必要增量构建、
正常drain/停服、刷新构建身份、复制完整构建依赖及启动，没有重复测试或数据库迁移，未操作GM。
五服务均正常停止，forced=false；新服务全部authenticated/Ready/AdmitsNewWork且UnresolvedOperations=0。

| 服务 | PID | InstanceId | 核对构建文件数 |
| --- | --- | --- | --- |
| Archive | 33796 | a8831484-7624-42f3-aa06-bc020570c2f9 | 54 |
| Login | 36848 | 9d6d4d6e-ccd0-4acd-8ffd-6a33e98edad2 | 15 |
| Game | 20020 | 0cd5c605-3a57-4069-b474-bb6f04da504f | 58 |
| Map | 18480 | c282cd81-deb0-4662-a02a-79a325fb32fb | 52 |
| Gateway | 6500 | 415d048b-0f04-43c8-9007-428fa6576c2d | 17 |

196个运行文件逐个与宿主构建一致，Core/Game依赖与本次已验证测试构建相同。
Core SHA256 `c3e956210331cbc013d73f67ba766dcc133a07d98ea1e87f1fe14dd197b550cf`；
Game `e0c8dd705ea2979c1394b820fdd878f0470a6865f53e4ba17b51300417c7e5ec`；
Map `81de2f691900dbf6ceed56763075ae6d9fe06ebd80cd7fb82c4dfbc78fa177f6`。
6545–6548/6601属于Gateway，6602–6605分别为Login/Game/Map/Archive，均为预期进程。
证据为`work/logs/20261016/quest-npc-dialogue-{fleet-before.json,fleet-down.log,pins.log,fleet-deploy.log,fleet-up.log,fleet-after.json,runtime-verification.json}`。
Game启动仍有既存GameConfigurationRead InvalidDataException保留日志，未将本次健康检查描述为全日志无错。

真实NpcTalkWnd镜头/角色名/分段/翻页、任务完成后的原生窗口退出和跨进程共同完成仍待实机确认；其它任务家族待集中测试。
改写前正文保存在`docs/history/snapshots/20261016/quest-npc-auto-dialogue/`。
