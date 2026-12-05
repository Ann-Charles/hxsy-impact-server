# 十一职业公共召唤修复 node023 开发运行更新

2026-10-19 11:13（Asia/Shanghai），production023必要增量构建0警告、0错误，harness024必要构建亦0警告、0错误。本节点改动的5个server文件轻量复用/差异检查通过，沿用未变化的node014检查；109项累计源码冻结哈希在发布前复核无漂移。公共管理器保留准确旧状态后执行dev-stop、实际退出/crash-retired、刷新pin、完整复制196文件及启动；五服务认证Ready，47项目依赖、主DLL与完整构建、Gateway四监听一致，Pending/Unresolved均0。

## 本次公共修复

继承[node014](remaining-professions-public-node014-20261019.md)。[016召唤生命周期审计](../../findings/idle-owned-summon-20261019.md)确认，父实例绑定和300t原寿命正确，外层控制图后执行的清旧子根删掉刚创建的新父实例。修复没有改普通1823、准确owner/parent寿命、独立生命策略或共享退休机制。

Catalog仅为完整自体effect-only的1999、正寿命2077拥有者根、100%非随机AtCaster的纯1823清理子且删除集合与新根相交的当前完整图，建立`OwnedSummonControlPhases`。执行时先跑清旧，再按原序执行构造及其余Once；保留子图参数、级别、持续和相对次序。资格不足或部分构造投影继续明确拒绝，不按样本ID放行，不把未知字段命名为confirmed。此阶段次序是当前资料与实际故障支持的显式本地候选，不称官服算法。

最终提案发布前，非IndependentLifetime的staged召唤必须仍有本runtime、准确拥有者/寿命受体/SourceInstanceId与未到期来源；失效则整提案拒绝并记录诊断，不能先出生一帧再靠退场掩盖失效。

test驱动增加受限的实际保持时长与keyup后选敌，均为单角色、单regular-held技能。成功准备须匹配本人、技能和正准备时长的真实S40994；拒绝帧保持其actor0原生形状识别，不能误记为未观察。明确保持用独立标签，不按标签冒称full；remaining观察上限45秒用来覆盖300t完整寿命，其它旧入口仍30秒。实际输入、keyup与选敌的时间/原帧保留，不直接改场景、资源、技能登记或伤害。

## 实际运行

| 服务 | PID | 主DLL SHA-256 |
| --- | ---: | --- |
| Archive | 18944 | 2b04351e474cdeced26412b7fb601fabcbc09ee607fbafa34d6303a539516545 |
| Login | 5684 | 3866a320a1e190dc573156dfadfb7580535ced796c656789b9f8ef0689df31a7 |
| Game | 14856 | 09e06b47590d0e2b02284e43770324d1afa278f8bb7235e3538dd6d55892de7e |
| Map | 23356 | 01162769ebf13617087819fae697679cd4ec68f363cf547562ae103ae98eb929 |
| Gateway | 25456 | fb801f34dc0fb470605695a15994529d21f6d9328bae54af6cbbbccf4146bffe |

源码与原件：`work/tmp/remaining-owned-summon-control-files.json`、`remaining-professions-public-source-files-023.json`、`remaining-professions-production023-{source-files,fixed-artifacts}.json`、`remaining-professions-production-build-023.log`、`remaining-professions-test-harness-build-024.log`、`remaining-professions-before-development-stop-023.json`、`remaining-professions-development-stop-023.log`与`remaining-professions-published-023-{pins,copy,start,verify}.log`及`{fleet,ports,dependency-hashes}.json`。可审阅包装`remaining-professions-deploy-023.ps1`仅调用现行公共入口。

本次准确旧五进程均terminationRequested=true/processExited=true/safelyStopped=false/crashRetired=true；没有按名字杀进程、杀树或接触GM/客户端/IDA，没有删除owner/未决根/回执或伪造持久成功。没有PG结构变更、备份、全量测试或夹具/角色删除。

## 验收边界

发布健康仅证明实际版本与启动状态。[水晶019](../validation/remaining-cannon-held-clock-019-20261019.md)、[源核炮021/022](../validation/remaining-source-cannon-finite-recheck-20261019.md)和[道路018](../validation/remaining-professions-road-native-union-018-20261019.md)属于各自此前运行批次，不能补验本次新阶段，016失败和019有限观察保持原结论。

更新后的[025/026有限复测](../validation/remaining-cannon-owned-lifetime-025-026-20261019.md)已实际覆盖base先清旧后构造、有限父源跨短外层存活及到期撤源/载体自然退场。025炮塔17次AI cast的119条结果合计1461313，与敌方HP−1461313闭合；026本人+1711属于施法者图，idle水晶没有虚构攻击或队友恢复AI；两次正常Confirmed并保留业务数据。可见出生至退场29.6608988/30.6441868秒并非出生后精确30秒证明，内部GUID/起点/期限精度未由原帧直接暴露。同slot替换、owner死亡、自然离线时仍存活召唤的退休、其它召唤及未知/失效来源反例仍未验；025他源112837→45926的背景faulted保留，不能宣布共享场景全部稳定。全部职业、Road战斗效果、装备/源神和三队Boss稳定性目标保持进行中。
