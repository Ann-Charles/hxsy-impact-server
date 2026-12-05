# 重门001：真实换阵顺序与有限事件生命周期独立审计（2026-10-18）

本报告只读审计 `work/logs/20261018/shield-heavy-formation-cut15-001/`、对应 console/run 和已保存 post 记录。原 `complete.json` 为 `Completed=true / Passed=false`；`Formation.Status=observation-incomplete`，错误为 `Legal same-family replacement did not remove both exact positive heavy sources.`。本报告**不修改或回填原批通过状态**。

独立原帧已经证明：两次真实52358/52359均接纳、扣号角；双人的旧重门根真实先删、再加新疾蛇根；真实受击产生同一 opaque source545 的短期敌方重门投影；最后短期投影真实删除后，琴再次受击而没有新重门投影。原失败由旧观察门错误排除合法先删后加造成，不能记为生产删除失败。修正后的严格入口仍须在新批取得自己的通过记录。

## 固定版本与范围

- C15 Map PID23020、instance `29779e2c-493b-4923-bf9d-dd559bda6190`；wire020。只读取原固定 stdout `[7165128,7197626)`，32,498 bytes，SHA `94198E9A392087333F476D60BC01A1FF4C2E7322AE5B3ABF5016AB20DEBA97B4`；stderr `[0,0)`，0 bytes。原保存文件与当前服务文件对应固定字节完全一致；不读该边界以后的其他批次。
- 冻结 Test SHA `6FD07EE0BAC33864BB18690A9140A08F2FBA33A7F0EFCC7285A3D428FF3B86F1`；Core `1F756C283704CF418E59C59FEA36D04583BE22476DECD081812C882DE6A69718`；Game `13F5B7738E8203A51242C7314562669BF33484A83E72A7208F863F5798D23A7A`。三个冻结文件只读重新计算均匹配；未构建、未运行。
- captured current Game SHA `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，index SHA `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。C_Spell SHA `23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`；C_Enchant SHA `86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`。本审计复用批内 Catalog 导出，不建平行资料源。
- 1,106个原始原生帧，At范围 `781745210107..782035987878`，10 MHz。精简 JSON 保存逐帧序号、完整 Hex、库存对照、固定 Map 字节位置和全部原件审计前后 SHA。

## 实际输入、库存与提交释放

| 输入 | 请求At | 本人原生接纳 / action | 库存实例1119703 | 原生库存发布 |
|---|---:|---|---|---|
| 52358 重门阵 | 781822787859 | S40994 `781823871082` / S16863 cast258 `781823872851` | 88→87 | S17962 `781823858692`；S52719 `781823861252` |
| 52359 疾蛇阵 | 781866833190 | S40994 `781867893863` / S16863 cast260 `781867893969` | 87→86 | S17962 `781867881023`；S52719 `781867881110` |

两个输入均 `Accepted=true, Actions=1, Rejected=false, Failures=0, Cancellations=0`。上述四帧各自唯一匹配该次 `InventoryPackets.Updates` 预期 Hex，且位于该次实际请求之后；另一号角实例1119704始终100，总188→187→186。`release.json` 的真实最终库存总186、`PaidCasts=2, StockMatched=true`。资产持久核对与正常释放闭合，但原件未导出独立事务ID，本报告不虚构该ID或推断每个 asset-version增量仅来自某一次扣物。

Shield2962由38/v328→**39/v333**，Harp2963由38/v265→**39/v268**；双方 `OwnerPresent=false, LeaseUntilUtcMs=0, Confirmed=true`，Road原数组与最终保存数组相同，`Error=null / Cleanup=null`。未清owner、未删除角色或库存。末尾观察器 ChannelClosed 为正常 Close 后保存的终态；不能单凭此项称生产断链。

## 真实受击与 event4 源

当前批内 Catalog 的52358为 mode3/R10，正根120865原期限18000t；普通槽1 `2002(15)`、槽2 `2096(10)`，事件槽3为 `2034(10,10)`，event4/100%，其独立事件投影期限100t。源 `545` 是原生不透明 sourceKey，不是ActorId或运行时instance GUID；原生包也不导出 `IsEventProjection`。下面只按相同effect/source、真实持有者、短期限和实际受击上下文关联本批，不能升级为GUID证明或精确公式确认。

Harp本人旧根 Add：At **781830024799** /120865/source545/17998t；Shield本人旧根 Add：**781831033637** /17997t。Harp实际早 **100.8838ms**，因此用Shield `carrier.At`作为另一观察者的carrier下界会漏掉Harp已成立的正根。

首个正例是琴本人流：

| 事件 | At | 原Hex |
|---|---:|---|
| HP−4959 | 781840070302 | `EED1930B00000000A1ECFFFF` |
| Boss C000036F/120865/source545/100t Add | 781840082325 | `5D446F0300C021D8010064000000070100000000005500FFFF210200000000000000` |
| Boss58046→Harp4959/flags1 | 781840082451 | `ED22BEE2930B00006F0300C05F13000001000000000000000001` |

Shield同次58046为0/flags8真Miss，不能代替Harp正受击。随后琴普通最终2841/本人−2841也刷新敌方根。最后刷新晚于replacement请求、早于旧正根的实际删除，属于旧关系尚存时的真实在途受击，不能以请求发送瞬间判为非法续期。

## 合法替换：原门方向错误

| 本人流 | 旧120865 Remove | 新120866 Add | 先删后加间隔 |
|---|---:|---:|---:|
| Harp2963 | **781875229122** | **781875229381** | 0.0259ms |
| Shield2962 | **781876234997** | **781876235313** | 0.0316ms |

四帧均source545。Harp原Remove Hex为 `C46E930B000021D801000A000000002102000000000000`，Shield为 `C46E920B000021D8010005000000002102000000000000`。它们都在真实replacement请求 `781866833190` 之后，而且都在新Shield Add之前。因此旧门 `Remove >= newShieldAdd` 会同时丢掉两个正确删除。当前源码已只读核到按 `carrierInputAt / replacementInputAt` fencing，保留旧Remove-before-Add；这不是把新源码当作旧wire020运行事实。run冻结了二进制SHA，但未单独冻结该Shield测试文件SHA，旧谓词来自root当时说明，错误的时序关系由原帧独立验证。

## 最后投影自然删除与删除后真实来击

| 观察流 | 最后NPC120865 Add/source545 | 原TTL | 最终Remove | Add至Remove |
|---|---:|---:|---:|---:|
| Harp | 781870218670 | 99t | **781970620178** | 10040.1508ms |
| Shield | 781871202992 | 98t | **781971686545** | 10048.3553ms |

这是约10秒短期敌方根的实际删除，不是父1800秒carrier自然expiry。显示TTL存在取整、观察者发布延迟；不能据它重建精确引擎deadline。固定 Map stdout 的publication记录与原生增删逐项对应。

双方敌方根均删后，原帧已经有两次新的琴本人真实受击：

| 伤害 | 本人HP帧At | exact Boss结果At | HP结果 |
|---|---:|---:|---|
| 58046/4094 | **781990710090** | **781990720798** | −4094，一致 |
| 普通最终3476/flags3/animationFFFF | **782015868223** | **782015880331** | −3476，一致 |

两次之后至原流末尾都没有新增NPC120865；source545的53112/53113是其他效果，不能误计为重门新投影。故本有限原始窗口确已观察“最后投影删除→再次实际来击→无新重门投影”，不是只等待一个预估TTL或只看没有包。

## HP、恢复、存活和Boss范围

- Shield初始S4038为61514/66331；唯一GM heal在Boss出生前发布+4817，之后真实受击−3581，逐点账 **61514+4817−3581=62750**，与最终保存62750相等。
- Harp初始S4038为51690/51690；自身真实正HP两点+8681/+4801，各自紧随且唯一对应source0/0x8200/FFFF的绿色S219；全部负HP合计26398，账 **51690+13482−26398=38774**，与最终保存38774相等。该次51703真实接纳/action1/0cancel，实际窗净+10809与正恢复13482不同，窗口同时有−2673；不把窗口净额当单技能纯值。原记录 `SourceQualifiedRecovery=false` 保留，绿色source0不能唯一拆分本体、子效应或其他恢复来源。
- 重门存在时panel Max分别66331→74908、51690→57893；真实换阵后恢复66331/51690。无额外key0夹限帧，也没有死亡标志。上述最终Max差量不是15%最终面板精确公式或爆伤上限10%的验收。
- 本场61103真实出生C000036F，canonical等级47/AI2266/HP13643906；wireLevel1与模板等级分列。两次琴普通真实伤害50210+38317，Boss尚活。最后 Map `UpdateActorsCore / Roam / returns=1` 的+88528是归巢恢复，不是反伤、重门恢复或自然死亡；`BossVictory=false`。本专项不计五人Boss胜利。

固定scope `[2962,2963,C000036F]` 的原双Map片段无clock/observer/native-collision故障，stderr0；不把该结论扩大到片段结束后的运行。已保存post记录为五服务Ready、未决0、47依赖哈希匹配、四端口监听；本审计只读已有记录，未重新查询运行状态。

## 验收边界与原件保留

已观察：两次公共付费接纳、两个原生扣物、双人同source正根、受击/本人HP与短期敌方根、真实先删后加替换、最后短期根自然删除、删后再受击无新增、双方真实保存与Confirmed释放。

仍不宣称：原批整体PASS、精确10%伤害倍率、正根最终HP/爆伤公式、1800秒父根自然到期、原生包导出runtimeGUID、Boss胜利。后续只需用修正的真实输入时刻观察门复跑此窄流程，得到新批自己的严格结果；原001 `Passed=false` 保留。未做live、构建、服务、PG或源码操作，未改central/status。

全部14份固定原件审计前后SHA一致。关键SHA：evidence `BF98D76EFAAB7417D42EDD3AC8BEF0C5406766F1A25FF77164CE5590AB10D21A`；complete `E5D1CD751B894AA85168B3A0C17EAFD014048D88BBB6EA425BC8A286FBC1B5D3`；release `9D0A48FBA5148504E105E844BEEF2DFE1997C0F7D9F9CA7AB4FA65E60E2FE879`。全表和逐帧证据见 [独立审计JSON](../../../work/tmp/shield-heavy-formation-cut15-001-ordering-audit-20261018.json)。
