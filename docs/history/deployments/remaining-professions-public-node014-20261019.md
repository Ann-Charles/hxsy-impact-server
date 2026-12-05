# 十一职业公共修复 node014 开发运行更新

2026-10-19 10:46（Asia/Shanghai），必要production014增量构建0警告、0错误，107个选定server文件轻量复用与差异检查通过。冻结源码hash复核无漂移后，公共管理器按准确五进程dev-stop、实际退出/crash-retired、刷新pin、完整复制196文件、按依赖顺序启动。五服务认证Ready，47项目依赖和Gateway四监听一致，Pending/Unresolved均0。

本节点继承[node011](remaining-professions-public-node011-20261019.md)，新增：

- 当前完整typed普通条件证明公式中性，补3109整类遗漏，保留准确owner/caster、存在/缺席与层数语义，不对51954特判。
- 当前kind6三标量资源终端仅由真实1999与完整父图触发，在同一提案内按123/311/222原序推进FIFO，不授普通kind6玩家施放或伪造learned。原文“一组和弦”与部分序列不能对应现有释放选择的冲突保留，60001空参数来源仍明确诊断，见[生成终端记录](../../findings/remaining-resonance-generated-sequences-20261019.md)。
- 临时scope清理强制使用当前scene elapsed，正常结束与重试四调用一致，避免End子图沿旧runtime时间出生；准确实例及有期子根寿命不变。
- 完整当前空AI图的category6/type4 owned召唤取得IdleOwned能力，不伪造攻击/治疗；准确归属、parent实例寿命、同slot替换、owner死亡/离线与死亡回收继续沿公共机制。缺失/未知AI仍拒绝，见[idle记录](../../findings/idle-owned-summon-20261019.md)。

| 服务 | PID | 主DLL SHA-256 |
| --- | ---: | --- |
| Archive | 24388 | f9481983b94690b2f32f01369fd3f4d3e7f11dd23789b0b110567c5ddbd6010c |
| Login | 19728 | 3866a320a1e190dc573156dfadfb7580535ced796c656789b9f8ef0689df31a7 |
| Game | 32 | a0b1143c5f408760567442283be86b5a79d8663c8d660242dd064dc95c0470c1 |
| Map | 20672 | 3fa78c142e3a7123d38c17863b904c8b2ce93f27e11c86936695b06648dd4f55 |
| Gateway | 16472 | fb801f34dc0fb470605695a15994529d21f6d9328bae54af6cbbbccf4146bffe |

原件位于`work/tmp/`：`remaining-professions-production-build-014.log`、`remaining-professions-public-{source-files,reuse,diff}-014.*`、`remaining-professions-production014-{source-files,fixed-artifacts}.json`、`remaining-professions-before-development-stop-014.json`、`remaining-professions-development-stop-014.log`与`remaining-professions-published-014-{pins,copy,start,verify}.log`及`{fleet,ports,dependency-hashes}.json`。可审阅包装为`remaining-professions-deploy-014.ps1`，仅调用现行公共管理入口。

本次直接停止为terminationRequested=true/processExited=true/safelyStopped=false/crashRetired=true，没有按名字终止、杀进程树或接触GM/客户端/IDA，没有删除owner或伪造回执。没有PG结构变更、备份、全量测试、夹具或账号删除。真实node011结果见[分批记录](../validation/remaining-professions-native-node011-20261019.md)，新节点玩法复测另起批次；发布健康不证明全部职业或Boss完成。
