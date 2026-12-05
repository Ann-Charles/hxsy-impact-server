# 快鞭乱舞自身血能生产链修复（2026-10-17）

## 本次实机与运行日志

用户报告动作、持续与收尾看着已无问题，但技能没有获得血能。Map实例`6b32712b-069b-44b3-b3f7-76cef975b816`的`stdout.log`记录11:55:11、11:55:26、11:55:45三次施放（cast2/4/6）；前两次均发布cycle0–4，第三次发布cycle0–3。周期1.133秒，动作发布延迟约0–2.8ms，没有此前`Continuous pursuit requires...`或`Cooldown`拒绝。当前日志未逐段打印HP/资源，不能仅据无打印证明每个目标死亡或血能前值；血能未获有用户UI观察和后述源码/旧快照最小复现支持。

## 当前数据纠正

此前[御神鞭接入](whip-skill-integration-20261014.md)把“加1只在说明、根无3032”记为生产入口缺失，该结论漏查了根效果的自身子链。本次直接核对规范库source_tables/source_layouts/field_dictionary、原始client_key和完整宏参数，找到：

```text
52555 / 52989
  -> root121005
     -> 槽4宏1084(100,121019,1,1,空,空)
        -> 自身子效果121019
           -> 槽1宏3032(+1,空,空,空,空,空)
```

根还保留1809起手位移、1813命中位移和2034受伤易伤。121019自身为kind1、flags4128、period1，编译有同一个3032的Once和Periodic副本；1084原P3=1/P4=1，概率100、施法者双端、等级0、保存自身的旧映射均有独立依据。原selector0/key0=50仍只是5秒保持期限，不能拿50当血能，更不应按说明硬写1。

来源仍是`work/runtime/sqlite/impact_client_18_0_1_58.db`，C_Spell SHA-256`aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`，C_Enchant`a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4`，对应当前game样本`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。当前说明也写“施展此技能可增加1點血能”，支持施放阶段候选。原数据与专精/其它3032原值在`work/exports/whip-blood-energy-20261017/current-data-utf8.json`；先前控制台输出编码错误的临时JSON保留为失败产物，不用它作为原文证据。

## 执行原因与修复

原有序执行器只在精确`hit`键且目标仍存在时执行整条敌对根；2190当前Motion前五键为`_hit1..5`，末键才是`hit`。源适配又将根资格与命中后目标HP>0绑定。目标被前面切片击杀、结束或重选时，自身1084→3032也随整个敌对根一起跳过；同一最小场景在旧运行快照确实不获得血能。这是生产链阶段归属缺失，不是血能通知缺一个数字。

新增公共`CandidateSkillCasterResources`按编译命令形状识别：有界保持、无额外准备、完整无条件根、明确AtCaster的单一自身子效果，其执行能力只含正向血能资源及同一短时周期副本。含控制/属性/事件/召唤/持续独立资源生产或其它能力的子效果不混入此阶段。没有技能/效果ID白名单、文本数值解析、静态数据副本或selector回退。

施放通过资产/资源准入后，在同一Map场景门内通过现有Runtime detached proposal和公共场景效果提交执行一次原1084/3032。短时纯资源包装采用公共direct duration=-1投影，保留原概率、参与者、等级开关、原增量及爆发跳过规则；不注册额外短时资源Clock，避免既有Clock在最终周期再次加值。这是明确的本地服务端候选阶段/生命周期策略，不声称官方算法或把原P3改为confirmed；原始行与编译程序均未修改，普通Clock/周期算法保持原路径。

敌对命中使用固定的阶段程序投影，仅移除已经在施放阶段消费的同一资源子命令；其它命中位移、易伤、根概率、目标资格和持续周期保留。投影保持原定义ID/原行并pin实际程序供刷新/到期，`IsEventProjection`与事件语义分开。持续重选和后续切片不再重复资源授予，新的合法cast才再执行一次。

血能仍归现有incarnation职业Owner，10上限、爆发中正获取跳过沿用3032，S8034掩码0x20000仍由公共场景职业快照发布。新增`skill caster resources committed`日志记录actor/skill/cast及bloodBefore/bloodAfter；拒绝输入不会进入该提交。没有独立资源账本、PG保存或新协议。

## V15参考边界

规定预检`ida:check -- --port13338`通过，实际`192.168.1.9:13338/mcp`为ZoneServer、base`0x400000`、SHA-256`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。原件在本批导出目录。

- `OnCast AA47D0`调用`GetBloodEnergy A9DC20`，后者只处理selector29/key0，不能直接解释当前快鞭selector0。
- `OnCast AA4CD1 → AddSelfKeepEffect AA0090`确认保持施放存在独立自身效果路径；AA0090反编译返回None后通过同一MCP读取完整函数汇编，检查旧flag、首根、施法者双端、引用等级/时长及公共EffectToLife调用。
- `Decode1084 8B705C..8B7121`及已有AF4F60证据保留P2/P1/P3/字面量1/P4重排、自身双端和等级开关。没有据旧端位号或字符串流偏移宣告当前所有1084都属于新施放阶段。

上述为旧端业务流程参考；本轮只对当前数据明确的纯资源自身子链建立候选，不将整条敌对根施加给自己，也不将未知C字段升级确认。

## 最小复现、检查和部署

`PlayerSkillCasterResourceTests`注册于既有效果工厂测试组，本轮仅由独立`work/tmp/whip-caster-resource-repro/`编译这一个测试文件，读取规范Catalog并使用生产PlayerSkillExecutionAdapter、共享场景、有序伤害、原根和资源发布；没有编译整个测试项目、写PG或运行模块/全量回归。合成角色/目标属性与两切片时序用于隔离资源，主副武/真实学习/所有体型不因此验收。

旧运行快照独立复现失败记录`work/logs/20261017/whip-caster-resource-before-final.log`。修复后基础/变体分别覆盖秒杀和存活目标，确认起手0→1、命中/第二周期仍1、敌对减益保留、pending输入和冷却拒绝不授予、新cast1→2，见`whip-caster-resource-repro-final.log`。

过程失败也保留：测试夹具最初缺来源Cache/目标属性core；阶段投影缺pin被原身份门拒绝；纯资源短包装若正常挂Clock会在最终周期重复3032。完成相应夹具和候选收紧后才取得最终通过记录，不将这些失败当作当前运行已修复证明。

生产增量构建0警告/0错误，最终`whip-caster-resource-production-build-final3.log`；修复过程必要重编译保留，不在部署重复构建。4个修改生产文件reuse通过，所选diff检查通过。一般失败/过期/被控、真实5秒、上限/爆发中跳过、不同主副武/体型/专精、显示与重连继续待实机/集中测试。

沿用本聊天技能修复复测的运行更新授权，五服务共同优雅停止（无强杀），刷新已停止host pins，复制完整构建及依赖并按顺序启动。检查五服务均Ready/认证健康，6545–6548正常监听；完整构建文件与运行快照哈希一致。Archive/Login/Game/Map/Gateway PID为32144/2804/17704/35680/27368，分别核对54/15/58/52/17个文件；共用Core hash`a2e1b8a98b0b36d34f3ec1bc77a2ac1ba41b8f74cc87b3bd3bf44e1cc067778a`。

运行流水`work/logs/20261017/whip-caster-resource-{stop,configure,deploy,start}.log`，健康/完整文件证据`whip-caster-resource-{fleet-after,deployment}.json`。未迁移数据库、未建备份，旧有效检查复用。当前血能UI的真实增加仍待用户重登复测；此前动作/收尾仅记录用户本次观察与日志对应范围。改写前正文在`docs/history/snapshots/20261017/whip-caster-resource/`。
