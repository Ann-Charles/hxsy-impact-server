# 太刀057与撼魂弦058–060有限资源实测记录

本报告只读核对原始实测文件和旧Map日志前缀，不新增连接、业务PG查询或写入、构建或服务操作。原生批次仍属于node047/harness054；后续070/070b源码和构建不回填这些旧结果。所有角色、账号、库存和进度保留。

原始目录位于 `work/logs/20261019/remaining-tachi-held-short-left-057/`、`remaining-string-resource-111-left-058/`、`remaining-string-resource-111-left-059/`、`remaining-string-resource-wrong-left-060/`。逐输入、资源原帧、完整receipt、原件SHA及固定Map前缀摘录已保存为 `work/exports/18.0.1.58_21b311448cd9/remaining-professions-20261019/remaining-tachi-string-puppet-057-062-derived.json`，SHA256 `c877e0e2a833ee1ace080bfc84560960c2aa291f3dfce7ed9bcacbb6eebe7287`。它是派生审计证据，不是另一套静态配置。

Map实例为 `ccdb9dd7-cb66-430e-b039-19087333165b`，原stdout保存629–712行固定摘录及摘录UTF-8 SHA；未将不断增长的完整日志声明为冻结文件。下列prefix是Map presentation退休观察，不替代Archive Confirmed：057=32、058=26、059=55、060=54；各批原release另有真实Confirmed证据。

## 原生命名空间与HP核对规则

S8941的技能ID属于C_Spell，Value是结果展示，本包自身不重复扣HP；对应普通实际HP增量看S53742 property0。S45144的Field40属于C_Enchant，property0的RawValues本身是原生HP增量。本次receipt.HpFrames已合并S53742 property0及S45144 property0，因此不能把EffectResults再加到HpFrames，否则会重复计数。资源通知只证明实际资源状态，必须另核结果、HP、对象和命名空间。

所有表中伤害均限同一真实caster与该次实际目标。后续GM清理导致的biology kill capture与后续连接关闭不计作该技能伤害；全局Frames和每input.Frames可能累积以前的帧，逐输入归因以实际request timestamp和observation end为界。

## 057：短放为实际Miss，资源+20成立

2975左分支，52421实际正值登记88。原值orig37为`1.5`，当前原生S40994接受帧实际为1t，不能将字段原文改成整数或宣称官服蓄力公式。请求在04:45:29.9900349Z，18.5658ms后取得本角色的接受准备帧；显式请求hold1ms，实际keyup在接受准备后13.324ms，于04:45:30.0219245Z发送真实5FAE。S16863 Action1发生在keyup后约3.092ms。

Map原632行记录本地12:45:30.0228730，actor2975、skill52421、cast62、stage0。实际S8941为source2975→target3221226326、skill52421、Value0、Flags8（MissPresentation）；无正伤害、无S45144伤害、目标HP增量0，Failure0/Cancel0。结论是已接纳且实际短阶段释放的合法Miss，不能写成未发Action、释放故障、范围故障或短放正伤害通过。位置准备报告与051同为目标中心，不能据此编造“目标在基础范围外”。

真实S8034 mask1024：初始0（04:45:28.9983384Z），随后20（04:45:30.5034423Z；原帧`621F0004000014000000`），4秒观察窗内没有第二次正增。由此确认本次短放产生可见+20；没有120828可见Add/Remove不能否定该资源事实，也不据短载体可能早于发布切点生灭推定其准确内部实例时间。057未检验fullcharge额外+40、爆发End链、饱和和长时耗尽。

原release为Confirmed、epoch6/v160、OwnerPresent=false、Retained=true。满蓄051另见[独立有限报告](remaining-tachi-held-full-051-20261019.md)，两批不互相补足缺失的伤害/阶段/寿命验收。

## 058：旧键资格阻塞，未发送

2977左分支当前实际替换为52911→53181、52913→52925；source与NativeSwaps一致。计划使用旧52911组成111，但旧键实际登记0。首步骤记录 `blocked-input-prerequisite / actual-parent-registration-or-learning-NotRegistered`，CanSend=false，Receipt=null；后续依赖停止。实际S51698仅初始空队列，没有本序列施放、Action、伤害或释放。

这是驱动准确阻止已撤销旧键，不是服务端拒绝了一个已发送请求，也不是弦机制通过。诊断批Completed=true只代表记录完成；Requested4、Attempts1、Sent0、Blocked1。原release为Confirmed、epoch5/v183、OwnerPresent=false。

## 059：真实当前键111释放和HP闭合

改用实际登记88的53181三次，随后以实际登记88的controller52918完整选择图发送隐藏52919。52919自身没有被伪造成永久登记，输入仍是当前controller关系的protocol-driven candidate；图形客户端的按钮/热键表现没有因此验收。

| 输入 | 实际S8941正结果 | S53742 property0 | 接纳/动作 |
|---|---:|---:|---|
| 53181第1次 | 18393+18393=36786 | −36786 | Accepted / Action1 |
| 53181第2次 | 23630+23631=47261 | −47261 | Accepted / Action1 |
| 53181第3次 | 24312+24312=48624 | −48624 | Accepted / Action1 |
| 52919 | 50958+50958=101916 | −101916 | Accepted / Action1 |

caster2977、目标3221226328，四次Failure0/Cancel0，观察窗均无S45144。初始S51698空；04:48:34.2421497Z为`[1]`，04:48:37.1752162Z为`[1,1]`，04:48:40.0977420Z为`[1,1,1]`。释放请求04:48:42.3850518Z后，04:48:42.7960375Z真实清空，随后的Action及两段52919伤害/HP分别闭合。因此本批确认当前键产音、准确111资格、一次释放清队列及真实主技能伤害，不能只以S51698当作完成。

52919结果Flags1281含BackAttackPresentation；这是实际背击展示位，未由此独立证明位置变化、背击公式或同装备对照增伤。释放窗还观察到自身120174/source498、120423/source499以及目标120417/source498的Add；各自sourceKey保留，不把邻接Buff当成同一来源，也不把Add当作昏迷执行/完整根120150/结束撤销的全面验收。观察仅1800ms，原生duration不是已观察完整寿命。

原release为Confirmed、epoch6/v187、OwnerPresent=false。全部四输入的HP窗与本体C_Spell结果准确相符，未借其他技能或清理伤害补足。

## 060：123错序不释放、不消费

实际输入53181→52912→52925，三键均正值登记88。原生队列依序空→`[1]`→`[1,2]`→`[1,2,3]`；三次C_Spell正伤害分别38858、28071、52599，对应目标3221226329的S53742 HP增量分别−38858、−28071、−52599，均Accepted/Action1。

随后显式反例52919仍借controller52918=88发出；Plan保留 `planned-indirect-negative-input` 与 ResourcePrerequisiteObserved=false。实际Accepted=false、Rejected=true、Action0、正伤害0、HP0、Failure0/Cancel0；Map原686行准确为 `resonance-release-note-pattern-unavailable`。末端最新资源仍为`[1,2,3]`，没有清空通知。证明本次错序反例拒绝且不消费队列，不扩大为所有不足/顺序/所有和弦的验收。

反例窗唯一Buff Remove为此前52912产生的120149/source500，不能当作52919新根或伤害。原release为Confirmed、epoch7/v192、OwnerPresent=false。

## 幻龙偶061/062的关联有限边界

故障、063旧owner审计及后续恢复统一见[062公共故障与真实恢复边界](../../findings/remaining-puppet-062-retained-finalize-recovery-20261019.md)，本报告不重复建立恢复结论。这里只保存与本次资源审计相关的精确命名空间归因。

061的首52929 Accepted/Action1，但1800ms窗口内正伤害与HP均0；实际主伤害在04:50:29.6208893Z迟到，已超出首窗、早于第二请求04:50:29.9349519Z。全局S8941准确为52929/source2978→target3221226330、24751；同一旧首击的S45144/120322三次−12375另计，普通S53742为−24751。第二请求被Map原694行CastGate拒绝，Action0；其窗内−7388仅为旧120289两次−3694，不能称第二次52929伤害成功。S39648始终只到一翼`[1]`、粉/蓝0，第三依赖未发送。原release真实Confirmed epoch4/v142。

062延长单步观察至4500ms，两次正常52929均Accepted/Action1，准确caster2978、target3221226331：

| 输入 | C_Spell/S8941 | C_Enchant/S45144 HP增量 | 原始S53742 HP增量 | 合并HP窗 |
|---|---:|---:|---:|---:|
| 第1次52929 | 24560 | 120322：3×−12280；120289：3×−3694 | −24560 | −72482 |
| 第2次52929 | 24079 | 120322：3×−12039；120289：4×−3694 | −24079 | −74972 |
| 第3次请求→52941 | 0结果 | 0 | 0 | 0 |

第2窗前一个120289 tick在本次impact前出现，属于既有周期效果；整个HP窗不能只归为第二次本体伤害。原生S39648空→`[1]`→`[1,1]`、粉蓝始终0；自身120272/source504普通永久标记与15t事件投影分开，后者End产生120334/source504。第三预计增强52941，但没有Accepted、Rejected、Action或伤害，随后清理EOS；没有空翼或粉40实帧，不能宣称增强消费或能量转换完成。

062没有release/complete，不能由前两次正伤害推断整批正常终态。原063只读审计两读均epoch5/v143、OwnerPresent=true、ArchiveConfirmed=false；后续公共恢复只能记录其真实新epoch终态，不能把旧5改为Confirmed。当前Kind0能力修复、预检随机重放及新构建的待测边界另见上述故障正文与[候选实现记录](../../findings/current-kind-zero-owner-modifier-puppet-062-20261019.md)。
