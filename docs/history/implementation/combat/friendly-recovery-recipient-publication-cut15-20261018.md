# C15候选：受益者本人发布已提交友疗恢复

当前C14真实AdmissionHealth001已接纳51703并使剑盾本人HP61305→66331，但两端原帧均无S219；[公共来源链独审](../../validation/shield-admission-health-cut14-001-source-chain-audit-20261018.md)保留原件。问题是effect journal native视图选择范围，HP实际提交有效，高HP退休/再入场分支未开始。

## 改动与不变量

生产只改 `ZoneSceneRuntime.cs` effectJournal选择门：新增 `IsOwnCommittedRecovery(observer,item)`，条件为target actor+incarnation准确等于当前observer lease，且ActualHealing>0。该事件已经由共同HP提案提交并写journal；顶层技能的CreateTopLevelRecovery同样经PrepareRecoveryBatch、PreparePeriodicHealth和CommitPeriodicHealth进入此journal，保留实际skill/source及受益者身份。

现有Source/Target incarnation fence、历史截断处理、BeforeHp纠正、sentPlayerHp推进与sequence cursor完全沿用。准确受益者只收到实际正恢复S53742和source0 S219，之后最终同步不会再次应用；不依赖caster在native AOI中，也不把business player interest伪造成生物出生。负伤害、NPC/PVP伤害、其它玩家目标不通过此新增入口。若原source actor编号已被新代占用仍被现有OwnsPlayerEffectDamageSource拒绝；已合法退役source沿既有捕获身份契约，不改业务所有权或提交算法。

没有改变治疗数值、HP/MaxHP提交、技能准备/冷却、场景源资格、持久化或资料定义。

## 定向专项与冻结

新增 `ZoneEffectDamageRuntimeTests.VerifyFriendlyRecoveryPublication()`，复用原测试Transport与内存scene；无PG/账号/持久库夹具写入。只读当前Catalog提供实际正恢复类别，10HP是该算法专项的固定输入，不声称是51703实际战斗数值。用真实PrepareRecoveryBatch→TryCommitCombatEffectState确认进入journal，再检查：

- 另一玩家→本人正恢复恰一次S53742+S219，S219 source0/准确目标/实际amount/flags0x8200/FFFF；caster不取得未知peer的HP帧。
- 再次Refresh不重发；当前target被新代替换时旧view失效，新view不重放历史。
- source被新代替换时source fence拒绝旧呈现，只同步真实最终HP。
- 同一纯分类入口拒绝incoming damage与错误target/incarnation；这是值层拒绝测试，不冒充PVP战斗实现或验收。

生产文件SHA `476AA152A066FD0254679B4C761C5EE4D1DF85847232ACF2312352DC1CD85343`；现有测试文件只将class改partial，SHA `8B29AC281ABDEDEE0ECB95A031D92F5C1981240B7723B495163A5070D73FD3F8`；新增 `.FriendlyRecovery.cs` SHA `4CDCF8479A2902313A8187425AD54A25971A1D63382BBEF9611A05F29E1600E0`。未修改Program/Task。

作者按本次分工未build、未运行专项/协议、未部署或启停；root随后实际完成一次必要生产增量7.66秒、测试增量7.06秒，均0警告/0错误；修改的唯一生产文件reuse PASS。原日志为 `work/tmp/ten-profession-native015-production-build.log`、`ten-profession-native015-harness015-build.log`、`ten-profession-native015-reuse.log`。

root实际定向运行本方法exit0，`work/tmp/friendly-recovery-presentation-cut15-wire015-repro.log` 共256字节，SHA `8B1F26073378E5CC73270358ABDB4F80C4ED05BD66CBBD8EDE06C6AF58E0EFC2`，记录 `PASS committed recovery recipient presentation, no replay and exact incarnation fences (memory/loopback only).`。这实际覆盖共同顶层恢复journal、受益者一次HP+绿色恢复数字、不重放以及双方换代门；非真实持久角色或完整高HP退休/再次入场验收。

该专项另有 `recovery notification unavailable: effect=51703, source=T_Enchant_cn.ini, reason=missing-or-ambiguous-name`。它是附加本地化文本名称不可用，未妨碍HP/绿色数字，不将文本通知/UI名称宣布通过，也不为此新增并行资料或ID例外。

冻结输出 `work/build/ten-profession-cut15-wire015`：Core `1F756C283704CF418E59C59FEA36D04583BE22476DECD081812C882DE6A69718`，Game `13F5B7738E8203A51242C7314562669BF33484A83E72A7208F863F5798D23A7A`，测试DLL `A7A40E3CAE2656D30FEBB76970D1AED9944E2ED844033641FAF262BD23032B74`。完整47输出固定于 `work/tmp/ten-profession-native015-build-fixed.json`；单次构建/源码及专项记录与后续正常发布、真实原持久身份高HP重放分别登记。当前记录**编译/reuse及最小内存专项通过，发布/真实高HP重放待root记录**，不倒填C14旧失败。没有改中央/status。
