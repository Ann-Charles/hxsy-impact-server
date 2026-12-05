# 剑盾 CUT8 Road4 原生重置／学习及三输入独立审计

2026-10-18，只读复核 `work/logs/20261018/six-shield-road4-native-cut8-001/` 的准备、helper解码状态、原帧、技能回执、释放及释放后持久节点记录。审计者未重跑角色、查询新数据库探针、修改生产／测试／status或操作服务。

## 与CUT7原失败分开

CUT7同角色的共同结果发布曾被技能级codec阻断，原共同业务为`fd61c413157e4c13aaf8e36cfdb834f1`；其后真实私聊恢复使原epoch13/v211自然Confirmed释放，见[保留的故障／恢复审计](shield-common-release-whisper-cut7-001-audit-20261018.md)。那次恢复确认原根完成和归档，不替代新的原生重置、学习最终回包或道路效果验收。

本次为root正常更新后的 **CUT8新入场／新操作**：剑盾2962／账号5530／ClassMask2、85级、左分支0。入场前epoch13/v211无owner，实际获得epoch14；设定`ResetRoad=true`，每技能观察4500ms，仅51401、51407、51408三次输入。三个回执均接纳、各1个Action、0拒绝／Failure／Cancellation，观察未中断。Completed／覆盖3输入不等同于全职业或整套Road所有数值验收。

当前资料身份：game SHA `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，index SHA `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`；C_Spell V.16／87列／SHA `23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`。本批属于诊断原生技能入口，包括现有harness的GMgod及恢复空间准备，不作为无GM条件的Boss实战。

## 重置／学习与最终18节点

选定节点顺序：

`40,31,22,13,4,5,30,29,28,27,41,42,43,44,49,58,67,76`

共18节点，含中心40和17个新增学习节点。入场前保留节点恰为同一集合，但本次明确重新发重置／学习，不因最终集合相同就把它当作没有操作：

| 阶段 | `road-native-2962.json`实际记录 |
| --- | --- |
| 原生重置 | `native-reset`后Current精确为`[40]` |
| 原生学习 | `native-learn`请求剩余17节点，返回Current为上述18节点 |
| 最终helper状态 | Before／Expected／Actual记录完整集合，最终Actual等于Expected |
| 正常释放后PG状态 | `road-persisted-2962.json` Expected／Actual均18节点且Matched=true |

现行 `ApplyNativeAdventureRoad` helper发送C5233／C56332，分别等待真实 **S52112**，检查包长为`8+count*4`，再检查解码节点集合精确等于本次所需集合后才返回。因此这不是把静态Project列表直接写作原生学习结果。

**原包保留边界必须注明：** 现有外层frames采集过滤未包含52112，本批`frames.json`里实际 **0条S52112**；helper返回的road-native结构没有保存这两次request／reply原hex。故本次证据级别是“执行helper等待／解码的真实S52112状态＋释放后PG18节点一致”，而不是可由第三方重解原hex的完整最终学习回包审计。缺失原包没有补写，也没有为此重跑。本批未独立保留并重算重置金币前后值，不由成功状态或v增量推导费用验收。

## 三次技能与准确HP

本次公共spawn目标为47941，准确actor **3221226288／0xC0000330**；所有下列正S8941结果的source均为2962、target均为该actor、flags257。目标HP按key0 S53742独立复算：

| 输入 | 请求UTC | 实际结果 | 真实HP | 本次可确认范围 |
| --- | --- | --- | --- | --- |
| 51401 盾刃重劈 | `20:33:27.1299971Z` | 四段`25915,25915,25915,25918`，合计103663 | 两帧`-25915,-77748`，合计**-103663** | 接纳／动作、准确四段结果与对应HP |
| 51407 破胆怒吼 | `20:33:31.6809284Z` | 单次88509 | **-88509** | 接纳／动作、准确来源结果与HP |
| 51408 备战示威 | `20:33:36.4982458Z` | 无本技能伤害／恢复结果 | 本人观察窗口**0** | 接纳／动作及本人Buff，不宣布治疗 |

51401首段单独对应HP25915，其余三段25915+25915+25918对应一次合并HP77748，不能把两帧误记为只有两击，也不能将四段总数乘算。51401期间实际出现目标53088／53089／53118、角色50594／54579等状态；它们的出现不单独证明对应道路数值或随机率。

51408当前来源原第54项为7（顶层SkillDefinition.Kind另为2），harness因此按其恢复类意图准备了空间，matrix中的`RecoveryRoomPrepared=true`并不是恢复成功。实际本人出现 **53108／sourceKey449／stack1／remainingTenths17999**；完整4500ms回执无本人HP帧、无51408正结果，`SharedTargetHpDelta=0`。只记录该Buff事实，不将它升级为直接治疗、周期治疗或HP比例效果通过。同窗目标53114／53115仍沿旧来源续发／过期，不能全部归给51408。

本批证明选定道路在实际重置／学习后不再阻断这三个输入及正常退出。它仍不隔离证明各被动属性、HP→攻击候选的精确增量、技能等级增量的独立伤害贡献、全部新增／替换技能、随机触发率或Boss机制。其它未请求技能在matrix中继续保留未测试／未注册分类。

## 释放与服务原件

角色正常退出后 **epoch14／AssetVersion216／OwnerPresent=false／Lease=0／Confirmed=true**，账号与业务数据保留；释放后的PG18节点匹配。此新终态与CUT7旧epoch13故障／恢复分别保留，不互相替代。

`work/tmp/six-shield-road4-native-cut8-001-after-{fleet,dependency-hashes,ports}.json`及`...-after-verify.log`实际确认五服务Ready／认证、47依赖全部Match、6545–6548四端口正常、Unresolved均0。Map为31352／`bfec34d2-2ff3-4040-866c-1ef2fd836cce`，Game4556／`bd4093ee-ab65-42a4-b305-0a4a24dd66a3`，Gateway33380／`46d75154-d60a-44c6-bc60-43c24dba0a61`。审计只读取现有快照，不重复执行健康或数据库操作，不把健康当道路数值通过。

## 原件SHA-256

| 原件 | SHA-256 |
| --- | --- |
| frames.json（无52112原帧） | `0FACE48FE8E5FA8B9DCA0BDC3A838444644A96135FD879950F9D8B7E9D46BD05` |
| receipts.json | `CEDA1C87FE714DDD084DA0A6B037E532AD2F1D8283384DBFDE347AABAAD4794E` |
| matrix.json | `47AEB027EBD834DA319177BBB64595C3C80B119A53D62E23F51D31B597D5039F` |
| road-native-2962.json | `FF5473A2953D007C5B92EA6AC5D481E696B7374D73EE4928D43C279613D07F1A` |
| road-persisted-2962.json | `71E18ECCA16238089867FFEB54CB46106129B7698295CD0F16D5526E9CC539F7` |
| release-2962.json | `4FBD2688F9D93F31D4CC986FC0919519353C6F17DDBB136047FE1A67A7DD5DF3` |
| admission-2962.json | `DD8D2BA8530D25B94D143846D192F19C2FFA6A9E387F52C3AB4BB3C51535807D` |
| complete.json | `90A9F9FC4A98F4F0169044BE2E83A70FEDC1C82C94BB7161803A7C3C387F09B1` |
| setup.json | `D673069E98DA3888DDE414504E5BFBE7BD33E718FA37257C9E3589645B74A1BB` |
| sources-2962.json | `9C4BAB5B4E04D6B27E755E543297DEDEFD0432621BA2986224F2E2292B8BCA3C` |
| after-fleet.json（work/tmp前述完整前缀） | `47CD6804544FE5649AB4B20AB48E8D20E8AAA19C0632225F3A17628D0C423738` |
| after-dependency-hashes.json | `0F9881534D51F725D3FF34307748A76EA125CC2EFB9EB62EA33DEE2B20AA5E36` |
| after-ports.json | `36E81BA63B30B55A44F800947171865CAF3572C752A478216605D9A2422D6285` |
| after-verify.log | `404D7B898523CA786F9DC486E80C942A5689EFDF7D226B065CC975941AB17D64` |

辅助只读重算：`work/tmp/audit-shield-road4-cut8.py`及`work/tmp/shield-road4-cut8-readonly-audit.txt`。原始JSON、历史失败与持久数据未修改。
