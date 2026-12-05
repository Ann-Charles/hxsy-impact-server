# 发布220替身图的只读Catalog资格核对

在[七文件源码修复冻结](../../findings/remaining-decoy-fixed-emitter-D205-D209-20261019.md)之后，root完成220必要构建／发布。本次独立读取发布Map目录的实际Core：`work/runtime/services/map/snapshots/20261019-1000290002176-03dbcec0f82a/Impact.Gameplay.Core.dll`，SHA256=`48f056bbd140e2b9616adb67880e3cbb54127ce4edd17361bf06ec4baae7d1e2`。装载路径和文件哈希均与发布220全构建哈希记录相符，未继续使用旧h199 Core。

仅构造当前只读`ClientResourceCatalog`、定义／program Catalog以及既有纯目标属性工厂，没有构造`CandidateCombatEffectRuntime`、场景或actor，没有协议、业务PG、构建及服务操作。当前game／packageindex身份沿原修复记录。

| 实际已编译Catalog结果 | 结果 |
| --- | --- |
| 51000事件program | Gaps为空；一次30%盾，break52748、50t |
| 52748／52749／52916 | 全部Gaps为空，Start／End完整保留 |
| 52748编出的1070 | count1、原寿命50t、AtCaster=false、SourceEffect52748 |
| 固定模板39965 | category2、Lv60、HP110602、AI1、body0.964151；无Attacker、Actions0、BirthEffectEmitterOnly=true、Gaps为空 |
| birth52794 | Gaps为空；periodic mode4／friend0／radius10→52742／10t，mode6→52741／1t |
| birth59965 | Gaps为空；periodic mode1→59980／10t |
| 52742／52741／59980 | 全部Gaps为空 |
| 1124的P1=1：62062／62063 | 两者仍各有`attention-transfer-zero-selector-active-effect-unqualified`诊断 |
| 39965现有目标工厂 | TryCreate=true；Lv60、Def13613、Dodge908、body0.964151与完整TemplateAttributes |

逐项原件为`work/tmp/remaining-decoy-fixed-emitter220-current-catalog-proof.json`，SHA256=`6b7ee7c337f3e8ae04e818e2789ca3ba65c2667b6be90765b3f9fcf3cb950d8a`。只读脚本为`work/tmp/read-decoy-fixed-emitter220-catalog.ps1`。初次误用Windows PowerShell5.1，在第一份SQLitePCLRaw程序集装载时以HRESULT0x80131515拒绝，Catalog尚未构造；改用pwsh7读取同一发布目录后成功，未解锁或替换DLL。原失败与恢复阶段保存在`work/tmp/remaining-decoy-fixed-emitter220-catalog-preflight.json`，SHA256=`8a7e49710db401c1621f1b99f341ae733231d7ecb7402342470f05401c69a105`。

该证据证明当前完整图可以解析且未知selector没有被吞掉，**不能证明真实受击事件已经触发、盾已经减伤、替身已经出生、Boss已经转移目标／伤害杂物、杂物已经退场或主人已经恢复3%HP**。1124全零仍为显式本地候选；原D205／206／209拒绝不因本次静态资格而改写。后续真实保留角色复测应继续逐项记录上述实际效果。
