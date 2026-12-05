# 场景事件效果的公共施法公式资格（2026-10-18）

本批处理真实持久角色2969第20轮新手旅程的 `effect113298: source-spell-modifier-consumer-unavailable`。原Map日志为 `work/logs/20261018/services/map/9e26d936238c4529bf86699b3e78c4af/stdout.log`，原拒绝和正常Close/Confirmed记录保留。没有修改角色、任务或PG归属，没有用脚本击杀推进，也没有新增V15研究。

当前规范库为 `impact_client_18_0_1_58_idx_f6ca849d0efe.db`，game SHA `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，index SHA `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`，C_Enchant SHA `86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`。本批先查source_tables、source_layouts、field_dictionary，再按原client_id读取；原字段/布局/字典副本在 `work/logs/20261018/quest-holy-city-completion/scene-event-formula-canonical.json`。没有语义列确认或迁移。

113297当前7022原值为 `[1,51,113298,30,0,0]`，其原健康阈值消费者产生113298、时长30个十分之一秒。113298原宏为2055 `[1,1,1,0,1,1]` 与1076 `[11074,410,0,0,0,0]`。前者已编译NoMove、NoAttack、NoMagic、NoDebuff、NoItem和既有生成控制生命周期；后者已编译 `CandidateEffectSceneEventCommand`，由SharedSceneWorldEffects和MapSceneEventProduction原公共出口产生场景根410。旅程已观察1076对应49/1/3屏效，这不是本批新增的屏效消费者。

缺口在 `CurrentSkillEffectCatalog.HasFormulaNeutralSceneCommand`：Movement、Control等已编译命令被认可为不修改技能等级/根时长，但SceneEvent家族遗漏。公共修复按真实SourceSlot及精确typed输出匹配1076→SceneEvent、1077→ScreenMessage、1078→Say；只确认公式中性，不执行Once、触发事件或放宽控制门。Gaps、错槽、缺输出、错命令类型、未知宏及原生事件准入/共同完成仍拒绝。

当前四个真实宏槽的只读范围为C_Enchant中3537个效果，1076共2390个宏、1077共600个宏、1078共662个宏；一效果可能有多宏。C_ItemMallEnchant中这三类均为0。这个范围是原值覆盖数，不表示3537个完整效果图、任务、技能或实机均验证通过；混合宏和资源缺口仍保留其原诊断。

合法的3秒NoMagic不能施法。修复资格后，仍必须由真实控制门拒绝，资源回调不能运行；到期移除正式控制贡献后才可开始。当前候选的既有2055开关与生成子效果算法未在本批改成当前官服已确认；本批仅依据当前原值及已存在的实际typed消费者补公共资格分类，无新公式推断。

`--scene-event-formula-repro`已实际通过。它先核当前字典定位的四个宏槽，再为三类各取当前规范可编译代表，覆盖精确typed匹配及缺消费者、缺命令、错槽、错类型、未知宏15个负例。随后只读2969已Confirmed的真实保存profile/库存副本，经生产同一`PlayerCombatEquipmentProjection.QualifyTransferredIdentity→ComposeQualified`完整来源，在独立内存场景通过正式runtime/owner绑定安装113298：1076只产根410一次，重复资格读取不重放；3秒之前（含2999ms）`SourceControlled`且资源回调0次，原期限3000ms自然到期后同一共用起手接纳、回调1次。没有登录、PG写入、夹具身份、实际伤害或图形客户端验收。伤害provider明确不可用且本复现不dispatch，不能把起手证明扩大为伤害通过。

证据为`work/logs/20261018/quest-holy-city-completion/scene-event-formula3.log`及`scene-event-formula3/scene-event-formula.json`。原`formula1`未先绑定scene而被真实1076所有者门拒绝、`formula2`使用薄MainWeapon缺完整pre-percentage composition，均为最小复现装配失败，原记录保留；没有放宽生产所有者门或补假值来通过。最终必要Tests增量`newbie-journey-build50.log`为0警告/0错误；首次build46的商城Archive命名遮蔽及build47的本复现属性拼写失败也保留。生产单文件`server:reuse:check`、定向diff检查通过。本批未部署；运行更新由总负责人按同批完整五服务构建执行。后续真实正常战斗与图形客户端仍按旅程的独立证据记录，不由3537原值数量推算可用率。

后续第六批已用完整production-build11构建并正常更新五服务，196文件一致、全部authenticated/Ready，详见[运行记录](../../deployments/quest-holy-city-completion-20261018.md#第六批运营发布与公式资格更新按指令暂停)。用户要求本批收口后暂停，因此没有再登录原角色重打11074；真实战斗/GUI未验边界保持。
