# C/D/E三队装备、饰品、源神与Boss分批执行计划（2026-10-19）

073纯Catalog计划已实际成功：`Qualified=true`、70套装、16源神、3798条逐候选拒绝、11项分派均无Gaps，PlanId为`cf356918b655f389f125058a2543e5b2679ca40ccdea6b821dc40e0e4c3ecb85`。原件为`work/exports/18.0.1.58_21b311448cd9/remaining-professions-20261019/cde-loadout-plan-073.json`，见[064—073有限报告](../history/validation/remaining-cde-loadout-catalog-plan-064-073-20261019.md)及[接线说明](remaining-cde-loadout-plan-implementation-20261019.md)。

**164/165/166已完成这11人的实际离线装备、Owned及slot0准备，尚未C/D/E Boss验收。** 三批C4/D4/E3均exit0，合并`PreparedWholePlan=true`，99个真实装备实例逐模板/槽位与073匹配，11个选定Owned均80级1星；见[实际准备有限报告](../history/validation/remaining-cde-loadouts-actual-164-165-166-20261019.md)。这不是自然成长、原生入场或战斗证明，没有本批新epoch/Confirmed。本次仅独立只读审阅已保存原件，未重跑准备、查询PG/journal、native、构建或服务操作。此前静态前缀和缺入口判断保存在[073前像](../history/snapshots/20261019/remaining-cde-plan-073/docs/findings/remaining-cde-loadout-preparation-plan-20261019.md)，本次更新前全文另存[164—166前像](../history/snapshots/20261019/remaining-cde-before-actual-164-166/docs/findings/remaining-cde-loadout-preparation-plan-20261019.md)。

## 当前资料计划与真实身份

当前dataset为`18.0.1.58_21b311448cd9_idx_f6ca849d0efe_20261017`，来源完整SHA、各候选拒因、成员组与奖励图、六轴成长均保留073原件。只读规范库仍是`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`。资料通过不证明随机实物词条、累计属性、当前角色条件或已有更高源神level/star合格；这些由实际公共准备/Rebuild及Owned战斗图终判。

下表是073 C#公共资格分派，现已由164—166保存的11人实际装备/Owned/slot0快照逐项匹配；没有重新读取当前业务库。C/D/E保持4/4/3，不混入旧十职业，mask由当前Catalog取得。套装三列依次为头身、腰手脚、背/项链/戒指；不要求11源神全局唯一，实际073分派有队内和队间差异。

| 队 | 职业 角色/账号ID | 当前mask | 三组套装 | 主武器 | 源神原ID |
| --- | --- | --- | --- | --- | --- |
| C | 双枪 2971/5539 | 16 | 304/305/241 | 17390 | 亞當 2 |
| C | 火炮 2972/5540 | 32 | 306/307/242 | 17391 | 夏娃 3 |
| C | 拳刃 2973/5541 | 256 | 308/309/312 | 17394 | 燭龍 4 |
| C | 战弓 2974/5542 | 512 | 310/311/313 | 17395 | 貝卡薩斯 5 |
| D | 太刀 2975/5543 | 1024 | 369/370/314 | 17396 | 阿璃 6 |
| D | 手里剑 2976/5544 | 8192 | 371/372/315 | 17399 | 千玉 7 |
| D | 撼魂弦 2977/5545 | 32768 | 280/281/320 | 19917 | 阿基里斯 103 |
| D | 幻龙偶 2978/5546 | 65536 | 282/283/321 | 21489 | 基加美修 106 |
| E | 升龙棍 2979/5547 | 262144 | 284/285/329 | 36416 | 加百列 109 |
| E | 星天球 2980/5548 | 524288 | 286/287/336 | 23074 | 希瓦 112 |
| E | 源核炮 2981/5549 | 1048576 | 322/323/337 | 110098 | 迦樓羅 115 |

旧Python静态前缀与073不同：撼魂弦武器实际合格首项为19917；源核炮改由完整公共资格选得322/323/337与115迦楼罗。原113应龙技能54069→Enchant54069的2004缺口仍按类别记录拒绝，没有按ID放行或补成功数据。073的80级/1星本来只是参考；164—166的11个实际Owned快照现也均80/1。helper保留更高成长，但本轮没有高于80/1的选定案例，不能称该保留分支或自然成长已实测。

## 入口、身份与PlanId前置证明

| 职责 | 现有路径 | 真实边界 |
| --- | --- | --- |
| 纯计划 | `FiveServiceLiveProtocolTests.RemainingTeams.cs:PlanRemainingProfessionLoadouts`→`ProfessionLoadoutPlan.cs:BuildProfessionLoadoutPlan`；CLI `--plan-remaining-profession-loadouts`；Task `server:remaining-professions:loadouts:plan` | 不构造PersistentCombatRoster、不调用LoadExisting或业务PG。报告不是运行时静态资料源 |
| 分批准备 | `RemainingTeams.cs:PrepareRemainingProfessionLoadouts`→`TenProfessionLoadouts.cs:PrepareProfessionLoadouts`；CLI `--prepare-remaining-profession-loadouts`；Task `server:remaining-professions:loadouts` | 重算完整11项计划及固定GlobalIndex后才过滤；原journal必须存在，LoadExisting复用原账号/角色，没有PrepareAsync或夹具 |
| 公共装备 | `PersistentCombatRoster.PrepareEquipment`→公共GM发放单、`InventoryStore.EquipOwnedTemplates`、Strengthening.Rebuild | 真实实例、公共事务及全图重建；不另写PG/复制库存。仓库已有同模板但bag无可穿实例应走正常移动 |
| 公共源神 | `PersistentCombatRoster.PrepareEidolon`→公共发物、EidolonStore.Acquire/SetTeam(slot0) | 消耗真实钥匙并保留更高level/star，不清其它拥有；开发准备不等于自然成长验收 |
| Boss | `RemainingTeams.cs:RemainingBossTeams`→共同RunBossTeams；CLI `--live-remaining-boss-teams` | readExistingOnly，按原journal实际身份和实际Owned/slot0绑定；当前人数4/4/3，不使用旧五人门 |

实际准备参数：`HXSY_REMAINING_LOADOUT_TEAM=C/D/E`；可再设`HXSY_REMAINING_LOADOUT_PROFESSION`为当前职业名/rem key/mask，二者取交集。过滤时必须传`HXSY_REMAINING_LOADOUT_PLAN_ID`，计划不匹配在打开roster前拒绝。`HXSY_REMAINING_LOADOUT_EVIDENCE`指定同一证据目录，C→D→E依次累积；既有成员须相同PlanId和准确账号/角色身份，不能从索引0重分派或混入旧prepared。

```powershell
# 164—166使用的分批入口参数；本次文档审阅没有重跑。
$harness = 'F:/AI/hxsy/work/build/Impact.Server.Tests/bin/Debug/net8.0/Impact.Server.Tests.dll'
$env:HXSY_REMAINING_LOADOUT_PLAN_ID = 'cf356918b655f389f125058a2543e5b2679ca40ccdea6b821dc40e0e4c3ecb85'
$env:HXSY_REMAINING_LOADOUT_EVIDENCE = 'work/logs/20261019/cde-loadouts-073'
Remove-Item Env:HXSY_REMAINING_LOADOUT_PROFESSION -ErrorAction SilentlyContinue
foreach ($team in 'C','D','E') {
    $env:HXSY_REMAINING_LOADOUT_TEAM = $team
    dotnet $harness --prepare-remaining-profession-loadouts
    if ($LASTEXITCODE -ne 0) { throw "retained loadout preparation failed: $team" }
}
```

每次先原WaitReleased/Offline核既有准确释放及离线门，再按公共事务逐人准备；离线准备没有新的native入场/epoch/Confirmed。整批不是跨账号原子事务；已提交物品、源神成长和部分证据保留，失败用原身份复跑。164—166已另核`PreparedWholePlan=true`与11项成员，逐项有真实实例/slot、随机品质/词条、激活奖励源、主武器、实际Owned/slot0/level/star及身份。最终`SelectedGlobalIndices=[8,9,10]`及发放流水只描述末批E，Members才是三批合并快照；不是E结束后全11人的fresh PG读取。独立派生`work/tmp/remaining-cde-loadout-164-165-166-derived.json`保存99实例逐槽核对与原件哈希；本报告不推断PG中绝无其它人为准备。

**Boss入口目前不消费PlanId或prepared JSON。** 执行前须外部固定073原件与实际prepared，核相同PlanId、11身份、全计划准备标记与每行装备/源神证据；这是一道外部审阅门，不能宣称Boss内置验证了PlanId。Boss再从实际库存/拥有读当前状态、校验源神出生owner/model/level/HP。配装helper不强制当前左右分支，旋转只取该真实角色正登记且合格的技能；不能推定全员已切到同一分支。

## 三类机制与18场独立执行

当前C_Biology、完整AI、关联Spell/Enchant已只读复核，保持现行规范来源；下列机制依据实际AI/根，不以等级或HP大小区分。完整静态原件见`work/tmp/boss-current-candidate-execution-readiness.json`及`work/tmp/remaining-boss-three-team-readiness-20261019.json`，旧文档中关于控制/药水入口尚缺的早期判断不作为当前执行器事实。

| Boss原ID/AI | 机制和当前完整来源 | 每场不可省略的机制门 |
| --- | --- | --- |
| 43680 / 5154 | 100%段58040→90%段58046；直线形状1、宽2、距30，准备1.5秒；58040根3001(-20,-20)、period10、duration80 | 两HP阶段真实动作；每个配置AoE技能同一次动作关联至少两名队员各自准确结果及本人HP下降，不能以零伤或只有动作替代 |
| 43460 / 3257 | 100%段56174→95%段56175；每段Timing10秒56176，半径6、准备2秒；根3024(-3,-3)、period10、duration80，MaxHP周期伤害 | 两阶段及每阶段时间动作真实出现；开场仅5%即51858HP阈值，普通攻击/源神/已提交DOT可能过早越段，不能以停止普通输入假定DOT已停止或放宽时序门 |
| 45903 / 4696 | 100%59114→90%59115→70%59119；86582防御-10及周期伤害-30、86583周期伤害-50；86584宏1021(5,5)为实际伤害5%汲取候选 | 三段准确动作、真实受害者损血与Boss本人正HP、同次实际伤害预算完整闭合；满血无可观察恢复或只有Buff不能通过汲取门 |

每队每类至少2次，选择**18次独立CLI**：C/D/E×43680/43460/45903×外部repeat1/2。每次只设一个Boss且`HXSY_BOSS_ROUNDS=1`；因此执行器内部`Round`每场都是1，外部repeatOrdinal、独立目录、实际admission epoch及本次原源神绑定证明复跑。不得将内部Round1改写成Round2，也不宣称同次入场连续六场耐久通过。

当前RunBossTeams每次真实入场有既有一次开场GM heal固定起点，位于战斗之前；方案沿用它。战斗开始后只有实际技能/源神/库存药水恢复，没有GM场内补HP、无敌、强制威胁、GM伤害或自动复活。单Boss/内部一轮避开的是后述续场休息分支，不影响伤害、机制、贡献、生存、来源或正常释放门。

```powershell
# 后续执行参数，本文没有执行；Map实例变化时必须换为该实际实例stdout。
$harness = 'F:/AI/hxsy/work/build/Impact.Server.Tests/bin/Debug/net8.0/Impact.Server.Tests.dll'
$env:HXSY_BOSS_MAP_LOG = 'F:/AI/hxsy/work/logs/20261019/services/map/b788e0611c3e442d896305dd23123bee/stdout.log'
$env:HXSY_BOSS_ROUNDS = '1'
$env:HXSY_BOSS_SECONDS = '300'
$env:HXSY_BOSS_CAST_MS = '1500'
$env:HXSY_BOSS_PHASE_MAX_PULSES = '128'
$env:HXSY_BOSS_REST_SECONDS = '180'
Remove-Item Env:HXSY_BOSS_ASSEMBLY_X,Env:HXSY_BOSS_ASSEMBLY_Y -ErrorAction SilentlyContinue
foreach ($team in 'C','D','E') {
    foreach ($boss in 43680,43460,45903) {
        foreach ($repeatOrdinal in 1,2) {
            $env:HXSY_BOSS_TEAM = $team
            $env:HXSY_BOSS_IDS = "$boss"
            $env:HXSY_BOSS_EVIDENCE = "work/logs/20261019/cde-boss-$team-$boss-repeat$repeatOrdinal"
            dotnet $harness --live-remaining-boss-teams
            if ($LASTEXITCODE -ne 0) { throw "Boss batch failed: $team/$boss/repeat$repeatOrdinal" }
        }
    }
}
```

不设assembly X/Y时取真实队长当前位置，不杜撰坐标。执行器会拒绝场景中其它存活Boss或不唯一匹配目标；失败后留下的真实Boss/owner/未决根不能为下一场删除或假收尾。实际配装准备已完成，当前职业最小回归及必要失败恢复仍分别核准，再按独立窗口推进；以上不是可以忽略前置状态的一键实打证明。

## 每场成功、生存与补给边界

1. Boss实际HP0并有原生死亡；有本人来源Boss动作/伤害结果与玩家本人HP下降，全部HP阶段、时间动作、每技能同次多人AoE、适用汲取门均通过，作用范围内Map fault为零。
2. 每队员至少一个被接受的原生技能或普通攻击输入，并有本来源正伤害+Boss真实HP下降，或来源合格恢复。局部失败、Miss/action-only仍逐项保留，不把整场通过写成全技能通过。HP帧缺source/castId，窗口关联的限制保留；恢复窗口累计正HP不是精确本技能治疗总量。
3. 每个原绑定源神需独立动作、准确source正伤害及Boss损血。仅完整静态全图合格的纯治疗源神可走准确本人恢复结果+收件人同值正HP的现有严格门；混合攻击/治疗源神仍须伤害贡献，不伪造伤害。原源神死亡、替换或移除不能借新源神顶替。
4. 排空本场原输入后全员存活，随后每人正常Close/准确epoch真实Confirmed；涉及药水还需原生消费与最终持久库存数量闭合。`EncounterBatchPassed=true`仍明确`FullProfessionAcceptance=false`、`FullEidolonSkillAcceptance=false`。

BossSustain只读真实bag内未过期且公共ClientItemUseCatalog完整合格的固定HP或有限百分比HP自体Buff药水。实际HP严格低于75%、本次仍有至少1750ms、共享CD已到且来源仍当前时才发送原生UseItem，消费一件；等待不明即停止再发，不乐观扣数量。CD取恢复持续与共享CD较大值再加500ms。当前loadout不发药，也不自动补量；若确需补量，只能在场外走既有现代GM→Game→Archive公共发放单并留真实回执，不能把PrepareEquipment当作药水穿戴或直接改库存。

同一CLI多Boss或`ROUNDS=2`会在续场要求全员存活且HP至少90%，休息30–300秒、默认180秒。药水只在75%以下调度，75%–90%之间必须有真实自疗/友方/源神恢复；静态治疗图、MaxHP变化或开场满血不能证明这一步。C队自疗/治疗晶体、D队撼魂弦恢复、E队星天球/源核炮恢复及套装/饰品事件均有各自原生资格与分支/资源条件，未在本11身份逐项触发前不保证续场自持。18次独立CLI每场只一个Boss、内部一轮，不会进入该续场门，也不因此宣称90%连续耐久验收。

## 背景稳定性独立验收

Boss的Healthy/FaultLines按本队角色、原绑定源神、本Boss及已发现其它Boss scope过滤；无关普通NPC fault可能不在该scope。五服务Ready也不能证明场景effect-clock无故障。旧023/040/047三NPC45926故障原件保留，见[公共类别方案](npc-generated-kind6-effect-clock-45926-20261019.md)；070b已有相应源码发布记录，但不能把发布当作故障自然重现验证通过。每场和最终稳定性须另审实际Map新增完整日志，单独记录背景NPC正常推进或故障；Boss局部exit0不覆盖此项。

本次文档审阅确认164—166已完成实际11人准备，但未重跑业务准备、未运行18场Boss、没有fresh PG复查或native入场，也没有宣称当前全场景稳定性通过。
