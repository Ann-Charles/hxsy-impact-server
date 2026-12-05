# 幻龙偶062旧owner故障后的真实接纳恢复（070/071c）

2026-10-19，总负责人使用保留的角色2978/account5546完成显式expired-owner恢复。公开证据目录为`work/logs/20261019/remaining-puppet-owner-recovery-070/`；本次只读审计公开JSON、控制台及保存的发布记录，并重算五个准确snapshot主DLL哈希，没有读取私有plan或owner token、重新访问PG、发送原生输入、构建或操作服务。

结论仅为旧Game/Map确已crash-retired、旧租约自然到期后，同一真实角色取得新epoch6并正常释放Confirmed。原[062固定Finalize故障](../../findings/remaining-puppet-062-retained-finalize-recovery-20261019.md)的epoch5、route13/inputPrefix26和未知技能root仍是crash-lost/unknown，未被补写为Abort、Complete或旧5的Confirmed。

## 原失败完整保留

062真实请求52929→52941/cast84，Map的附加根提案拒绝在固定Install阶段暴露，随后Gateway connection39 IOException、清理GM读取EOF。063独立只读审计仍为epoch5/v143、OwnerPresent=true、ArchiveConfirmed=false；不能据断线或owner租约时间替代真实释放。

恢复驱动也保留两个独立失败：

| 原件 | 实际结果 | 修复及边界 |
| --- | --- | --- |
| `work/tmp/remaining-professions-test-harness-build-071.log` | 20.07秒，0警告/1错误；Ready只存在于另一入口局部 | 仅恢复partial补本地RequireRecoveryReady，复用实际Gateway `/health`并保存原HTTP响应；未绕过Ready |
| `work/tmp/remaining-puppet-owner-recovery-070-prepare-console.log` | harness071b已构建23.94秒、0警告/0错误，但首次prepare读取crash记录的`$.Target.Kind`抛JsonException | crash记录是枚举字符串、嵌套原state可为numeric；071c按公共JsonStringEnumConverter、allowIntegerValues=true修正。首次未生成plan、未接纳，不改写为成功 |

071c必要构建24.16秒、0警告/0错误。修复没有降低Kind、准确instance/PID/start、原state/hash、实际退出或运行租约释放比较；原071/071b失败文件保留。最终恢复partial冻结SHA为`83ceeeb0cc0eb27bfc8072c45cdf6887a6a1f99cce9c60ccaee851574679f03c`。

## 实际退休、准备和新接纳

总负责人先通过公共dev-stop准确停止旧五服务，真实intent为`work/runtime/services/.development-stops/df01366b51ec4713923696b36e2094a3.json`。原Game为`70509100-c9e7-4cd3-9fb8-7a59c27fe10a`，Map为`ccdb9dd7-cb66-430e-b039-19087333165b`；保存的五条停止结果均为processExited/terminationRequested/drainSkipped/crashRetired=true、safelyStopped=false，没有冒称正常排空。

在新服务部署/up之前，071c prepare从实际intent、Game/Map crash原件及排他运行租约核准退休身份，再复用原ReadRecoveryOwner保存同一真实角色的旧owner证据；原失败文件解析得到character2978/route13/message59811/inputPrefix26。prepare成功控制台保留在`work/tmp/remaining-puppet-owner-recovery-070-prepare-071c-console.log`。私有plan留在忽略的work，本报告和派生JSON未读取其内容或复制token。

随后完成[070b必要部署](../deployments/remaining-professions-public-node070-20261019.md)，run使用同一私有plan，以`--retained-expired-owner-recovery 2978 5`执行。公开before记录的旧租约截止为2026-10-19 05:16:02.630 UTC；fleet-ready于05:20:15.8097941 UTC取得HTTP200、`status=ready`，晚于旧截止。驱动还重核旧完整checkpoint未变、准确旧进程退出和原证据哈希，再执行无GM、无战斗的admission-only接纳。

| 观察 | epoch | owner | Game instance | 资产版本 | saved/confirmed sequence |
| --- | ---: | --- | --- | ---: | --- |
| 恢复前 | 5 | present | 70509100-c9e7-4cd3-9fb8-7a59c27fe10a | 143 | 1/1 |
| 实际新接纳 | 6 | present | 1e77737e-89ba-4c8f-9688-75d89354be14 | 143 | 0/0 |
| 正常关闭后 | 6 | absent，lease=0 | 1e77737e-89ba-4c8f-9688-75d89354be14 | 145 | 2/2 |

complete.json为Completed=true、NewEpochConfirmedRelease=true、GameplayInputs=0。该结论由正常Role.Close、WaitReleased和原HasConfirmedArchiveRelease的当前epoch/OwnerAbsent/真实Archive Confirmed门产生；没有通过新SQL或直接写PG释放旧owner。v143→145是新会话实际持久序列推进，不伪称完全无业务版本变化。

表内saved/confirmed sequence是该owner的资产保存前缀，不是ReleaseOwner的终态；旧5的1/1不能解释为旧5已经释放Confirmed。

frames.json仅两条：05:20:18.1128192的真实56142认证发送（ticket已遮蔽），以及05:20:28.9968034的S12767。驱动控制台另记录Zone admission acknowledged。admission-only捕获不提供完整技能注册、伤害或生命周期覆盖，不能把这两帧升级为Puppet玩法通过。

## 验收范围

本批确认同一真实身份在准确旧服务退休和自然租约到期后取得下一epoch并正常释放，库存、进度和角色保留；不证明旧内存HP全部保存，不恢复旧root的结果，不追认062第三次施法，不代表旧5已Confirmed。070b公共预检/RNG与Puppet详细提案诊断已发布，但Puppet技能复测、背景NPC周期链、三队装备/饰品/源神、Boss和全场景稳定性仍须独立实际批次。

原件另含`before.json`、`claimed.json`、`fleet-ready.json`、`complete.json`和execute控制台。公开派生汇总`work/tmp/remaining-puppet-recovery-node070-derived.json`，SHA-256 `fdcb21c731a999ce75f92a50819198e0367089e8d70472d3ce5d8ad6f007c77d`，保存各公开原件哈希、owner公开字段、发布快照和本次改前全文位置，不含私有plan内容或token。
