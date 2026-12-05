# 十一职业公共修复 node011 开发运行更新

2026-10-19 10:31（Asia/Shanghai）完成五服务运行更新。production011必要增量构建0警告、0错误；103个明确修改的server文件轻量复用检查与差异检查通过。源码清单及冻结hash分别为`work/tmp/remaining-professions-public-source-files-011.json`、`remaining-professions-production011-source-files.json`，构建后确认无源码漂移。

## 本批范围

- 拳刃当前bit42/selector0完整三变量族，经公共scene lease和group窗口提供额外次数、短重入和完整CD；真实admission后才扣次数，来源变化、到期、重置及退休按共同入口处理。次数/窗口来自当前原值和说明，短重入及首轮锚点是本地候选，尚不能宣布真实窗口通过。
- 蓄力完整key0..3图按实际阶段与根kind区分自体/目标，stage0不丢key0；自体替代召唤只替换1999，保留共同1084。当前`-1`无释放动作根仍核实际准备动作；临时属性用准确scope清理，有期子效果继续原寿命。Current C/T数值冲突、不足半蓄、1.5t准备值等边界见[蓄力记录](../../findings/held-public-effects-20261019.md)。
- 幻龙偶CD阻断校验完整三载体族，升龙棍普通/隐藏变体共同CD归属基技；不按样本ID修复。
- 当前零直接伤害的linked自体child经完整公共图、准确caster及共有提案执行，保留条件、7011/1823/End；未知额外nested-link继续明确拒绝，见[派生自体图](../../findings/remaining-linked-self-roots-20261019.md)。
- 2164实际属性转换接入已有runtime资格及状态账本。准确参与者和单runtime incarnation拥有属性槽，以不可变template为基线；最近活跃贡献优先为明确本地策略，移除/到期沿原状态账本恢复，不把已有2165“攻击时视为属性”与实际转换混为一项。
- type3/shape0友方范围统一用同一数据策略：正常正extent继续原值；仅extent原格为空且有正distance的完整形状将distance映射为半径，属于显式本地候选，无硬编码半径、单技能特判或字段语义升级。零直接伤害、带实际动作的完整自体图走自体动作时序，仍须全根资格。

## 发布与实查

按公共管理器保存旧实例原状态、准确直接停止、确认退出及crash-retired，再刷新pin、复制完整构建依赖并按依赖顺序启动。本次确实结束五个准确旧服务进程，记录`terminationRequested=true/processExited=true/safelyStopped=false/crashRetired=true`；没有按名字杀进程或进程树，没有操作GM/客户端/IDA，没有删除角色owner、未决根或回执，也没有将直接停止记成正常安全停服。

冻结五宿主完整196个构建产物，公共复制入口逐文件核hash后发布；五服务均running/Ready/authenticated，47个项目依赖副本与构建一致，Gateway准确拥有6545..6548四监听。发布后Pending=0、Unresolved=0。

| 服务 | PID | 主DLL SHA-256 |
| --- | ---: | --- |
| Archive | 14556 | 43c9a21fb08eddc96df5c1c30b1c7af66787ffe3d82209b374eedd99c43fc167 |
| Login | 10476 | 3866a320a1e190dc573156dfadfb7580535ced796c656789b9f8ef0689df31a7 |
| Game | 7804 | 33776079963a7815452348d57bbfb795cce7990ffffdbacc785bdba39e903042 |
| Map | 2088 | 63ad3b2f9a1013390cb10ab90c2a6fb8167b61100fdf3ff4a1abdcf01b4b1a06 |
| Gateway | 7232 | fb801f34dc0fb470605695a15994529d21f6d9328bae54af6cbbbccf4146bffe |

原件均在`work/tmp/`：`remaining-professions-production-build-011.log`、`remaining-professions-public-{reuse,diff}-011.log`、`remaining-professions-before-development-stop-011.json`、`remaining-professions-development-stop-011.log`、`remaining-professions-production011-fixed-artifacts.json`、`remaining-professions-published-011-{pins,copy,start,verify}.log`及`remaining-professions-published-011-{fleet,ports,dependency-hashes}.json`。可审阅发布包装为`remaining-professions-deploy-011.ps1`，仍只调用现行配置与公共管理器。

没有新增数据库结构升级、全量检查、全量回归、备份、夹具或账号删除。源神成长六轴/星级/档位及旧十职业数据仍保留；旧胜场与原有限验收不为本目标补验。

## 验证边界

node009的[原生首批](../validation/remaining-professions-native-calibration-20261019.md)与源核炮失败均保持原证据，不能用新发布回填。harness012只编译相关验证驱动时发现三处作用域错误，失败日志保留，修正后另起构建；驱动构建与服务器发布分别记录。新窗口、蓄力、linked图、属性转换、队伍范围、资源、Road和Boss实际效果仍须原真实账号分批验证；本次健康/构建不构成玩法完成。
