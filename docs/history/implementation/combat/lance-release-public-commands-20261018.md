# 魔枪释放公共子链与纯MaxHP周期持久门 2026-10-18

范围来自真实持久角色2966右60诊断002；原件`work/logs/20261018/six-lance-right60-002/`保留。52958/52973已有本人来源正伤；52957被`effect52957 slot1 command-7003-consumer-unavailable`拒绝，52972两次接纳后以`self-skill-effect-preparation: ordinary-buff-owner-qualification-unavailable`取消。52971附加根120842由公共owner图负责人处理，本次不增加魔枪ID放行或重复改该资格区。没有新增或运行夹具，没有运行角色、启停或部署。

## 当前资料与候选边界

规范SQLite为`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`，按原始client_id读取当前C_Spell/C_Enchant，先核source_tables与field_dictionary。C_Spell SHA-256 `23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`，C_Enchant `86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`；game/index身份继续使用公共ClientResourceIdentity。没有读取或移植V15资料，也没有把客户端C表冒称当前官方S表。

52957当前selector27、target1、属性7，原始根时长1（0.1秒），7003原向量为`100,1,1,0,52966,0`；52966有四个7002 End子效果52919/52920/52921/52922，分别60（6秒），当前说明描述减伤、魔枪伤害、全基础能力与技能伤害提高。7003还存在同形关系/半径/子ID/非零时长的其它当前行，因此按向量与能力解码，未按样本ID特判。

采用显式本地生命周期候选：7003与既有700x共享概率、目标关系、范围、实际参与者和子应用入口；显式正时长沿原参数，零时长仅继承实际有限父实例的剩余时长。该策略避免把零时长一律转成direct(-1)而丢弃子图的End；它不是已恢复的官方7003 decoder。父实例缺失、永久或已到期时准确拒绝`finite-parent-target-child-lifetime-*`，不猜永久子实例。原始字段与未知语义标签保留，未重命名字段或把此映射升级为confirmed。

52972当前2069护盾与1084自子52929；52929是kind1、周期1、时长1的纯3024目标MaxHP百分比，当前说明为“立即恢复最大生命值5%”，并有7002 End后续恢复/事件根。源码追踪1084保存自效果后会命中旧的“带SpellSource周期HP不得持久”门，拒绝提案随后又被Buff绑定入口的笼统owner错误遮住。这个当前3024完全不依赖技能攻击或公式，不应因携带施法来源而一并拒绝。

## 公共实现

- 新7003 decoder校验完整六参、概率、目标模式、友敌选择、半径、子定义与时长；接现有TargetChildCommand，增加有限父时长能力，保留来源与公共事务。
- 通用Runtime仅对`UsesTargetMaxHp`且攻击项均0、无吸血项的完整周期健康程序放开携带SpellSource的保存门；其它依赖技能攻击/公式的周期程序仍拒绝，不丢失未知上下文。
- Buff通知资格在提案已拒绝时保留原`Result.Reason`，报告`ordinary-buff-batch-rejected: ...`；不能通过忽略Rejected提案来制造Buff通知。
- 普通技能来源资格识别已经完整编译的7003子命令；不改变技能等级、当前根时长公式、伤害或仇恨算法。

## 检查与待测

使用隔离`HxsyBuildRoot=F:/AI/hxsy/work/build/eidolon-lance-20261018/`完成必要Map增量构建0 warning/0 error；修改6个生产文件`server:reuse:check`通过。首次构建命中另一个在途文件尚未落盘的`CandidateEffectEventCapabilities`缺定义，失败日志保留；该公共定义完成后仅必要重试。构建日志`work/tmp/eidolon-lance-20261018-build-retry.log`，reuse日志`work/tmp/eidolon-lance-20261018-reuse.log`。未编译测试项目、未运行夹具或角色、未部署。

真实复测仍须分别确认：当前实际marker组合选择52957、接纳/消费、准确源与父/子Buff时长、52966到期和四个6秒子根；52972接纳后不中途取消、真实恢复与HP账、护盾次数/减伤、破盾/自然到期后续根，以及断线/重入的来源与生命周期。不用窗口总HP代替该技能、该子效果的准确归属；编译和reuse不能说明这些效果已通过。
