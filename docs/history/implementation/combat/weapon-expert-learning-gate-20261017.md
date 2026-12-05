# 专精变种提前登记：等级门槛修复（2026-10-17）

用户实机反馈未达到学习等级，升级却把血舞鞭放入技能栏。**已复现并修正源码，尚未重新部署或实机验收。**本轮未停服、改角色或修改用户快捷栏。

## 根因与当前资料

当前规范SQLite的C_Spell定义52558为主武器24级、副武器40级；变种52981/52982/52983同样保留24/40门槛。查询按原始client_id/client_key，来源为Impact18.0.1.58、game.bin SHA256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，没有修改静态字段或以V15数值代替当前资料。

专精初始化即使基础技能未学，也曾在内存登记表留下基础/变种raw0。成长、任务及GM入口将全部字典Keys交给GetLevelAbilities，零值被误当作“行政降级前已学历史”，因此6级成长就产生52558的S41655新登记。随后专精规划从同一普通基线取得6，发S49406替换为52981；当前原生登记/替换消费者会通知技能窗口与快捷栏。旧实现只在施法AssessLearning区分等级门，不能阻止提前登记/显示。

只读运行检查记录character2807入场及当前五服务身份，见`work/logs/20261017/weapon-expert-premature-inspect.json`及其中Game/Map日志路径。运行日志不含该升级全部输出帧，未冒充逐包确认；同一当前资料及生产规划的独立最小复现明确得到`level=6: freshBase=True, variantRaw=6, swaps=1`，负向断言失败见`weapon-expert-unlearned-focused-before.log`。

## 修复范围

- ClientSkillCatalog提供接受完整登记值的公共重载，仅正值构成已学历史。现代Game经验/任务/GM及兼容成长/任务/切职入口统一调用；真实正值历史的行政降级更新仍保留，AssessLearning继续单独拒绝未达门槛的施法。
- 专精替换继承基础技能的公共学习资格。未解锁时不增加基础/变种登记键、不发送S49406；已有不合格正值只沿S61419撤销为0。不会用raw0的替换消息创建原生已学键或推动快捷栏。显式2301授予的独立专精技能仍沿其既有来源资格，不混成普通技能等级门。
- 全部按资料与公共资格处理，没有按52558等样本ID写生产例外。没有重写用户保存的快捷栏；已误放的客户端图标并不意味着更新前会自行消失。

## 必要验证与边界

必要GameHost增量编译0警告/0错误；10个生产文件复用检查通过。实际输出独立小宿主`work/build/ExpertUnlearnedRepro/bin/Debug/net8.0/Impact.Server.Tests.dll`只调用正式测试文件的RunLearningGate：6/7/23级无新基础登记、无变种正值、无替换；24级首次解锁才发一次替换；23级降级、重复同步及未解锁撤销不创建原生键；零历史排除、真实正值行政降级历史保留。修复后正向日志为`weapon-expert-unlearned-focused-after.log`，对应编译及reuse日志同前缀。临时宿主Core与实际GameHost构建Core哈希一致。

正式回归用例保留在`tests/Impact.Server.Tests/WeaponExpertPresentationTests.cs`，既有Run入口包含该用例；本轮只执行RunLearningGate，不重跑三档面板组或全量套件。临时宿主已完成本轮用途，可清理，不作为正式实现或第二份业务数据源。

仍待集中/实机：更新后的实际升级、重新登录及已有错误快捷栏状态、主副武器切换和副武器40级边界。编译/独立模型不表示运行服务已更新。

## 误启动测试入口记录

首次运行命令漏核对输出目录，将独立宿主与总测试同名的Impact.Server.Tests.dll误指向`work/build/Impact.Server.Tests/bin/Debug/net8.0/`。这是执行路径错误，违反本批最小范围约定；发现后停止该dotnet进程，未将其算作本轮有效回归。原日志保留`weapon-expert-unlearned-repro-before.log`，不得覆盖成独立复现结果。

该旧入口已跑过专精、宝玉与NPC目标等组，并执行一次开发PG宝玉夹具；日志明确记录夹具账号/角色已清理（标记rge3a58d027044，角色2814）。停止时位于纯内存QuestNpcAutoDialogue组，没有继续启动后面的测试。没有声称本轮完全未触及开发PG，也没有把途中部分通过称为全套通过。后续执行前核对独立项目输出目录，使用完整绝对路径；有效负向与正向结果分别保存在focused-before/after日志。
