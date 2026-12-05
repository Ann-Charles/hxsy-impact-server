# Linked自体根公共生成器修正（2026-10-19）

当前真实源核炮左006在node009暴露52336→52353、52337→52354、52338→52355的 `linked-skill-generator-not-implemented/target1/shape0`。原失败与所属构建保留，不能把随后源码支持写成该批已经成功。

本批只读显式规范库 `impact_client_18_0_1_58_idx_f6ca849d0efe.db`。父技原53（源码RawFields[52]）为child/上限/控制三段，例如52336的 `52353$1$0`。当前三个child均kind2、mask0、selector0、target1、shape0，直接伤害输入为0，根依次120726、120690、120755。空element不等于恢复7，也不能据此造一个敌方范围伤害。

120726按真实主武52360条件产生120687；120690要求准确120835一层，产生120721并撤旧层；120755按120721条件产生自身120694。条件、7011、1082、1823以及后续根均保留现有公共生命周期。条件不成立是本次子图合法无效果，不能跳过条件硬发增幅。

修正范围仅 `PlayerSkillExecutionAdapter.Linked.cs` 与 `SharedScenePlayerLinkedSkills.cs`。新增typed `EffectOnlySelf`：ordinary selector0、kind2/18、target1/shape0、非恢复元素且零直接伤害、有真实effect根的完整能力，可按当前linked关系进入准确caster。附带尚未执行的nested-link或AdditionalRoot不归此能力，仍明确拒绝，避免静默丢字段或部分图。已有目标型效果、恢复、地带、方向弹道与orbit分支保持原入口。

挂接时复用CommandFactory已有完整Once/End/周期/event后代校验，缺来源、未知宏、循环与过深图明确诊断。实际selfRoots在接纳和每次执行时送公共参与者发现，防止友情范围子根漏掉owner。继承当前父技公式选择、准确角色incarnation、原MaximumTriggers与已命中cut；没有独立注册child或重掷父技命中。

执行选择caster为唯一自体受体，不对其结算伪攻击。根、条件、子根、召唤/控制命令和属性贡献共用原Runtime提案、提交、Buff source、Cleanup/End与时钟。真实召唤仍经现有准确source owner和spawn/death/退场清理能力；本次没有为某个child创建另一套召唤算法。若后代无完整公共能力，资格门继续拒绝整图。

两文件的 `server:reuse:check --files ...` 与 `git diff --check`通过；未独立build、测试、写PG、启停或部署。源清单 `work/tmp/remaining-mechanisms-files.json` 已加入这两文件（共46项）。

待集中真实验证：先准确正值52336产生主武增幅来源，再52337消费旧层并产生II，52338取得条件自身根；同时分别保存本体HP、子图准确sourceKey/层数、旧层撤销与最终到期。无主武/无前置、父技Miss、重复请求、来源取消/死亡/离场及owner退休不得生成迟到增幅。若父技已有独立拒绝或图缺口，不能把本次生成器支持当作父技整体通过。
