# 十一职业公共修复 node009 开发运行更新

2026-10-19 09:56（Asia/Shanghai）核对，五服务已从完整 production009 构建发布并认证 Ready。本记录确认运行版本与健康，不确认新增职业全部玩法通过。剩余目标及验收矩阵仍见[目标工作账](../../findings/remaining-professions-three-teams-20261019.md)。

## 构建与范围

`work/tmp/remaining-professions-production-build-009.log`：必要生产增量构建通过，0警告、0错误。包括双枪弹匣及魅惑、撼魂弦与幻龙偶、升龙棍、2304来源替换、2165目标属性覆盖、7021活动子图、mode5随机单目标、7015技能封锁、事件16/暴击清层/活实例条件、2103命中上限和2062物理目标增伤的公共接线。既有源神成长六轴/星级/档位修复与已保留数据继续在同一当前源码中。

最终91个明确修改server源文件的`server:reuse:check`及差异检查通过；清单/源码hash与日志为`work/tmp/remaining-professions-public-source-files.json`、`remaining-professions-production009-source-files.json`、`remaining-professions-public-{reuse,diff}-003.log`。没有新增静态字段确认，本批未将数据库语义检查作为新成果。真实入场后再次只读检查五服务均Ready/authenticated、Pending=0/Unresolved=0，原件`work/tmp/remaining-professions-after-admission-fleet.json`。

production004、harness006及先前构建的失败日志保留；production005/008和harness007仅代表各自节点。009纳入后续SourceLifecycle避免event view双拥有、1999附加2142自体属性资格、raw0x4完整减伤能力、2103/2062消费者修复，不能用旧节点通过覆盖这些新改动。未运行全量检查或全量回归。

当前客户端为 game.bin `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，索引 `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`，规范SQLite路径保持原位。没有业务库结构升级、目标切换、备份、夹具创建或自动删除。

## 发布与核对

1. 实查五个旧实例均已退出，保存原状态；公共 `dev-stop all` 为准确旧实例登记 crash-retired，全部 `terminationRequested=false`。意图/原实例/原状态及持久回执保留，未写成 SafelyStopped，未清除角色owner。
2. 冻结五宿主完整196文件清单及SHA-256，使用现行公共配置入口刷新认证pin、管理器复制完整不可变快照并按依赖顺序启动。没有关闭GM、客户端或IDA。
3. 五服务均 running/Ready/authenticated；全部47个项目依赖副本与构建哈希一致，Gateway拥有6545/6546/6547/6548四个监听，五服务未决操作均为0。

| 服务 | 本次PID | 主DLL SHA-256 |
| --- | ---: | --- |
| Archive | 11040 | fb318879d25845e703063cdf2d0fa30e37d72356b7fdf736c92bb709e9335169 |
| Login | 14492 | 3866a320a1e190dc573156dfadfb7580535ced796c656789b9f8ef0689df31a7 |
| Game | 6760 | a8272c0468c520412563f0238db23e8afea9ee0dabd6901e0405afd1aacf23d1 |
| Map | 4688 | 0c1c14f5ef74800e48da7c1746eb22350e184d7fa3e40dc7565fe600eb400672 |
| Gateway | 21552 | fb801f34dc0fb470605695a15994529d21f6d9328bae54af6cbbbccf4146bffe |

原件：`work/tmp/remaining-professions-production009-fixed-artifacts.json`；`remaining-professions-development-stop-001.log`；`remaining-professions-published-001-{pins,copy,start,verify}.log`；`remaining-professions-published-001-{fleet,ports,dependency-hashes}.json`。发布使用的可审阅脚本为`work/tmp/remaining-professions-deploy-001.ps1`，完整文件清单在复制前重新核对。

## 验收边界

十一真实账号5539..5549、角色2971..2981及已有十职业数据均保留。首轮准备完成不等于技能/分支/Road/套装/源神/Boss通过；source-recheck002在009之前仍有明确失败，修复后的来源重查和真实验证另起批次，不能回填旧报告。原生成长验收、旧Boss胜场和新职业目标分别保留。FIFO、等权装填、资源容量/转换、事件位和命中扩展等本地候选不因部署升级为官服已确认公式。

发布后真实拳刃角色2973已使用原生协议完成选人/Zone入场/map3 Ready，并正常断开、Archive Confirmed释放（epoch1、AssetVersion9、OwnerPresent=false），账号和进度保留。证据`work/logs/20261019/remaining-profession-admission-001/`与对应控制台日志；运行的是harness007，只验入场，Casts=0，不将该结果当作009新增属性、技能、分支、Road或Boss验收。
