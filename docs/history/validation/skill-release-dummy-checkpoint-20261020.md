# 逐职业木桩技能验收与停止位点

## 本批结论

按用户2026-10-20最新策略，先逐个职业在木桩验收角色技能并逐项标记，本阶段不打Boss。本批完成双枪左右各9项已知普通输入，共18个分支×技能上下文；发现右寒霜陷阱的公共退休来源缺口，修复后以独立寿命和绑定父寿命各一场完整窗复验。旧失败与短窗边界保留，不能把18项通过写成全部双枪效果或全部职业通过。

当前表覆盖21职业：431个已知直接输入上下文，18已通过、0当前失败、413待验/复验；其它专项入口、选择入口、替换与来源待核另列。双枪还有8个左右分支专项上下文、37个来源待核上下文，不计入普通18项，也没有自动标绿。逐项记录的唯一账本为[验收JSON](../../modules/combat-skill-release-acceptance.json)，可读表和规则见[技能验收正文](../../modules/combat-skill-release-acceptance.md)。工作簿是账本与当前Catalog导出的视图，不是并行游戏定义。

保留真实角色2971及账号、库存、装备、专精、Road和其它业务进度；没有创建、删除夹具或角色。最后一次正常释放为epoch30/assetVersion308，Confirmed=true、OwnerPresent=false、LeaseUntilUtcMs=0。当前没有native批次运行，下一职业与Boss均未启动。本批后按用户先前要求记录位点，下次继续。

## 原件与逐批结果

所有native原件位于 `work/logs/20261020/skill-release-<Run>/`，保留输入、完整帧、真实登记/配置、原始回执、准确释放及Map完整追加段。独审文件位于 `work/tmp/skill-release-<Run>-independent-audit.json`；后三场另有同名 `-lifecycle-audit.json`。账本保存原件与独审SHA-256。

| Run | 输入与本次结果 | 准确释放 |
| --- | --- | --- |
| dual-pistol-left-001 | 左9项逐项接纳/动作/当前Motion完整End窗通过；原生正登记均88，无本次失败/取消 | epoch26/v283 Confirmed |
| dual-pistol-right-002 | 右9项均有动作/完整End，但52825实际陷阱C000034E的51212发生三次来源退休拒绝，故仅8项标通过，52825记录失败 | epoch27/v293 Confirmed |
| dual-pistol-right-frost-003 | 修复后52825同调用出生/命中退休；输入窗4次51208共25164，全会话另有第5次，缺自然结束，不能回填为完整六次 | epoch28/v298 Confirmed |
| dual-pistol-right-frost-004 | 新20秒窗，独立寿命陷阱六次51208各6291，共37746；三根自然移除，之后11864.2228ms无同源重加/新tick | epoch29/v303 Confirmed |
| dual-pistol-left-bound-trap-005 | 新20秒窗，左51904绑定父寿命路径六次51208各6291，共37746；三根自然移除，之后11833.3312ms无同源重加/新tick | epoch30/v308 Confirmed |

累计21次真实请求，仍只有18个不同分支×技能上下文；复验次数不增加覆盖分母。每场CLI均实际exit0，但标记依据是逐输入独审及完整Map段，不是退出码或顶层Completed。

左普通键：51901、51902、51903、51904、51905、51906、51908、51909、52822。右普通键：51901、51902、51903、51906、51907、51908、51910、52825、52828。本分支替换的原键未同时强授，面板别名也未强行登记。62005/62006/62009/62029分别属于跳跃、二段跳、追击、源神召收的专用原生入口，本批未冒用普通Spell请求发送。

## 发现的问题与公共修复

原002的52825请求09:01:15.9093618，实际出生C000034E/38088/owner2971，51211使用nativeSource482。三次51212拒绝均发生在52828请求之前；随后52828导致的替换/清理不能补成旧陷阱命中退休成功。精确归因原件：`work/tmp/skill-release-dual-pistol-right-002-frost-retirement-attribution.json`。

根因是独立寿命的当前位置召唤按公共规则不持有父效果SourceInstanceId，而旧退休检查统一要求该值非空且父实例仍有效。修复将出生调用证明与绑定寿命分开：

- Runtime私有签发者生成不可由原生包构造的出生调用凭据，固定本次GUID、实际caster/target/owner incarnation、原完整Program/command引用、宏slot、当前definition SHA/raw及实际选中召唤命令。
- 公共world preparation核凭据，实际出生后由Scene条目保存本次调用与BornAt。独立寿命仍保留SourceInstanceId=null，按同一次出生及准确有限截止时间资格化；绑定寿命继续要求同一个真实父GUID/effect有效。
- 既有当前模板、活体/租约/runtime、准确出生effect GUID、area slot/child、1999到反转1092及退休后有限周期来源门保留，没有技能/怪物ID成功例外，没有补造父Buff或放宽为同owner任意召唤。
- 通用出生与退休日志新增同Invocation、actor/incarnation、source/slot和寿命身份，以便核对实际执行链。

源码范围为 `CandidateCombatEffectProgram.cs`、`CandidateCombatEffectRuntime.cs`、新 `CandidateCombatEffectRuntime.OwnedSummonBirthSources.cs`、`SharedSceneOwnedSummons.cs`、`SharedSceneWorldEffects.cs`、`SharedSceneOwnedTrapRetirement.cs`，均位于 `src/server/Shared/Impact.Gameplay.Core/Domain/`。这是当前服务端的公共来源/生命周期修复，没有重新确认C表未知字段，也不声称官服算法。

冻结与根审：`work/tmp/owned-trap-independent-birth-source-freeze-20261020.json`、`work/tmp/skill-release-trap-fix003-root-source-review-20261020.json`。当前Core为 `2412127008F9997EB2C698E7B6DC0FC97B04B3411F6EB5F9B880E3E71553CF14`，native harness为 `06964A90C3A3179AD44C7175989E89694031A6E773D645D53AA29FBCFE005040`；旧两场使用的Core/harness仍在各自wrapper原件中保留，不改写。

## 实际效果与验收边界

004同一C000034D/incarnation0bd7d263…/Invocation73faeecc…从出生到命中退休一致，Independent=true、SourceInstance空。准确source481的六次51208均在原trap原生移除之后。当前本体153571、陷阱37746、魔弹51273另57243，合计248560与实际目标HP扣减闭合；魔弹不能改称陷阱伤害。

005同一C000034F/incarnation3c4dcbed…/Invocation1ea343fa…从出生到退休一致，Independent=false，父SourceInstance=f775730b126c4e4685cb730296239d32始终一致。逻辑self请求的Receipt.TargetHpDelta=0，实际敌方S53742/51208及ObservedHostileHpDeltas均为−37746；没有拿逻辑self回执否定敌方效果，也没有挪用其它目标HP。

51906的本体正结果不证明魅惑AI；51908观察到自身状态不证明所有属性、队友效果和耗材；黑炎/黑洞全部条件、六弹组合、Road事件、其它段位/概率/精确公式及图形客户端均不由这些有限窗补验。001/002为51908实际使用公共GM HP=1创造恢复观察条件，原fence保留；未用GM伪造登记、资源、冷却或技能结果。003/004/005未用此恢复准备。木桩清理由驱动收尾发生，不算自然击杀或自然到期证据；004/005自然移除和静默尾窗均取清理之前的原输入窗。

## 检查、构建与运行范围

- 本次release opt-in检测器先修正当前instant start的context0，以及持续技能的实际正常stop/最后Action结束计时；历史默认运行路径保持，未把未执行的keeping或held升级为通过。测试工具仅做必要增量编译，没有运行全量测试。
- 六个公共修复文件的 `server:reuse:check --files` 和定向空白检查通过；没有字段语义升级，故不伪称本批做过数据库字段确认。首次reuse因全局uv缓存拒绝访问而停止，原失败 `work/tmp/skill-release-trap-fix003-reuse-initial-cache-failure-20261020.log` 保留，改用工作区既有缓存后通过，失败时未开始生产编译。
- 必要生产增量编译32.67秒、测试引用重编23.05秒，均0警告/0错误。公共管理器保存原进程身份与状态，dev-stop直接停止、登记crash-retired、复制完整196构建与依赖、刷新pin并启动，认证健康、依赖和约定端口通过；没有伪写SafelyStopped或角色回执。
- 表格生成器对已存Facts、原件及独审hash重核，并拒绝未知context及同批重复。独立检查10类坏输入均拒绝，当前真实记录通过；检查只在内存深拷贝中执行，没有修改业务PG或正式账本。工作簿导出再核实际公式、分母/状态变更恢复及渲染。
- 最后 `work/tmp/skill-release-dummy-checkpoint-proof-20261020.json` 记录native=0、五服务认证Ready、Pending/Unresolved=0、219项产品/工具源码hash仍匹配及准确epoch30释放。健康事实不代替技能或图形客户端验收。

## 可继续位点

1. 先读当前验收JSON/正文，不重跑001已过普通项；原002失败仍是历史，当前52825取004新证据。当前class mask16、真实角色2971，最后保留左专精；不得假设旧PID或Map instance仍然有效。
2. 双枪还需专用通用入口与合法资源/条件来源；50400→51911/51912为五层魔弹条件链，50401→51913…51916为自然触发链，50402有事件效果，不能把“无Road直接授键”写成“无Road技能效果”。保持来源待核或另验，不能逐个强授别名凑通过。
3. 完成当前职业相应范围后再转火炮。已准备的只读计划为 `work/tmp/skill-release-next-profession-plan-20261020.json`/`.md`，列左右各9键、52107/52109蓄力、52882合法无动作效果及51205真实条件授键。计划没有运行；当前remaining入口仅对应2971…2981这11身份，表覆盖21职业不表示同入口已能运行旧十身份。
4. 原始凭据仍仅在忽略的 `work/runtime/remaining-professions-experts60.local.json`。旧十职业的真实journal及角色继续保留，后续按其公共入口接同一逐项门，不新建夹具。
5. 用现有 `work/tmp/run-skill-release-acceptance-20261020.ps1` 指定Profession/Branch/新Run/合法Skills、必要ObserveMilliseconds；BuildProof指定 `work/tmp/skill-release-trap-fix003-harness-build-proof-20261020.json`。继续前重新authenticated inspect核当前实例并提供新FleetEvidence，不能盲用本报告PID；工具同时核31源码、DLL、Core及准确进程路径。有新源码则先按实际变更冻结/必要编译，不复用失效证明。
6. 新结果经原件独审后，用 `scripts/dev/skill_release_acceptance.py record --inventory <当前冻结inventory> --review <新独审记录>` 追加，随后build与既有 `scripts/dev/export_skill_release_acceptance.mjs` 重导同一工作簿。不要改旧review或原件，避免破坏已有hash；重复批次记录会拒绝，不复制进度为新结果。

当前资源身份：game SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`、packageindex SHA-256 `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。规范库为 `work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`，只读导出为 `work/tmp/skill-acceptance-inventory-20261020.json`；原始client_id/client_key仍是定义身份，不使用库内自增id作为技能ID。

旧完整目标、Boss历史及原停点保留：[2026-10-19停点](remaining-professions-pause-checkpoint-20261019.md)、[策略改前快照](../snapshots/20261020/skill-release-strategy/README.md)。本阶段没有恢复Boss执行队列。
