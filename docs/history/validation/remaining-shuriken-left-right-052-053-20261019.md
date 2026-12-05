# 手里剑左右052/053：实际结果与公共拒绝边界

两批均运行node047/harness048，复用真实保留角色2976/account5544。052 session54023、053 session55226均由实际轮询确认Closed/exit0；分别Confirmed epoch8/v179、epoch9/v188，owner=false。正常释放与身份保留成立，但战斗窗口存在公共attack-macro故障，不能写成完整稳定通过。

原目录：`work/logs/20261019/remaining-shuriken-all-left-052/`、`remaining-shuriken-all-right-053/`。只读派生分别 `work/tmp/remaining-shuriken-052-derived.json`（SHA-256 `a10a8420470f80aed54adf65e1f0e326e1d9490f9c6bcae620657523fc863a92`）、`remaining-shuriken-053-derived.json`（`9d8c235205fafe2154ad94a914348210a61c56024f4df08546d162ecee31e054`）。逐输入来源/技能/通道、真实HP闭合、输入/回执/原件hash在派生中保留。本次未新建会话、读取业务PG/journal、构建或启停。

## 实际结果不能按窗口总额归本体

052普通52701..52709均实际accepted并有各自结果。52709窗口HP−304471由本人52709两条共44478、旧52733的S45144周期4073、准确新clone `0xC0000350` 的52864十四条255920组成。该clone的S36124于UTC04:38:15.7344493出生、biology39897/owner2976；首个52864为16.2360522，晚于出生。此前clone `0xC000034F` 的出生为04:37:49.0549882，两者结果身份分开记录。

052额外实际登记52791发送后被拒绝；该请求窗口HP−332594全部来自clone `0xC0000350` 的52864十八条（13×18563+5×18255），不是被拒技能的成功结果。

053普通52701..52708和52720均accepted。52702本人S8941为0/Flags8的Miss，receipt DamageResults0；同期HP−270956全部来自clone，不是52702本体伤害。52720为本人目标，receipt TargetHpDelta0，敌方实际HP−266140另由旧52706周期3752和clone262388组成。额外52789发送后被拒绝，窗口HP−285362仍全部为clone52864十四条。

053新clone `0xC0000352` 出生UTC04:39:14.4524482，首条52864为14.4524993；另一 `0xC0000353` 出生45.0631267，首条45.0631490。均有准确biology39897/owner2976及出生先于当前原生首结果的证据；没有将这些极短线序差推断为全部内部事务时钟或所有技能的首段均已验证。

## 两个不同公共缺口

第一类是暴击proc2144的已存在效果拒绝被提升为整个攻击提案故障。当前Road effect52779（原节点client125）为2144`(20,52800,70,0,0,0)`；52800 flags4608=0x1200，含不替换重复位0x200，经7004申请52793/40t。052实际52800 source483于UTC04:38:08.6951031加入，Map12:38:10.130921/11.686083发生seq26/27；053 source487于UTC04:39:34.0178491加入，Map12:39:38.415/38.934/39.454为seq28/29/30。原因均为`attack-macro effect-definition-rejects-repeat`。

后续源码只在2144消费者复用既有正常拒绝分类：重复、低等级、冲突等合法不替换视no-op，继续公共命中提案；原GUID/stack/期限保持，不强制refresh、不再抽RNG、不按52779/52800特判、不放宽Lifecycle0x200。未知/缺源仍拒绝。冻结清单 `work/tmp/remaining-critical-proc-refusal-files-052-053.json`、reuse/diff日志同前缀；本报告对应node047仍为修复前失败，不回填为已发布/真实复测成功。

第二类是原生正登记52791/52789的关联52790为action−1/shape13，旧Linked分类未支持；拒绝不能用后窗clone负HP冲销。后续[当前MCP核准与公共放射候选](../../findings/linked-player-radial-shape13-20261019.md)另列完整几何/协议/来源资格、静态检查和待真实复测边界。当前全技能矩阵包含这一拒绝，不能只统计普通行后宣称全覆盖。

Map取证使用 `work/tmp/remaining-node047-map-prefix-shuriken-050-052-053-audit.log` 的固定98552-byte前缀，SHA-256 `986fa3ece8301fd2ea262649a875715a73ebd9fff2870b165114b4cd0154701f`；按052/053各自时间/seq定位故障，不把共享前缀其它批次归入本次。装备/源神/队友/Boss、概率统计、后续所有分身生存和旁观者图形仍未验。
