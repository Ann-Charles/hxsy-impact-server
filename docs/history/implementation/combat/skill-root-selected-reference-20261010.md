# 技能根效果的施法公式记录与等级来源

## 范围与样本

已确认 V15 业务调用链：根效果等级来自本次选定的 `SSpellReference`，不是
`CSpellMaster` 对象本身。当前 Impact 已资格的注册公式选行可以提供对应的候选输入；
这不证明当前服务端算法与 V15 相同，也不替代根效果免疫、持续时间、来源键或元素属性资格。

- V15 `ZoneServer`，基址 `0x400000`，SHA-256
  `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
- 参考包 SHA-256 `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
- Impact `18.0.1.58 game.bin`，SHA-256
  `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- 当前规范资料库 `work/runtime/sqlite/impact_client_18_0_1_58.db`；C_Spell SHA-256
  `aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`，
  C_SpellFormula SHA-256 `8147472d8618b78e6ed386c9137e53607fea5c9fe0757e74ec2ee7d28c856bdc`。

本次分析使用指定 `13338` MCP，检查通过，查询内核对模块和完整输入哈希。
前一批当前字段证据见[注册公式输入](all-profession-skill-combat-repair-20261010.md)
及[当前公式行布局](targeted-skill-current-inputs-b23-20261009.md)，本批没有把旧内存偏移复制成当前布局。

## V15 已确认链路

| 函数 / 地址 | 本次完整消费者证据 |
| --- | --- |
| `CSpellDBO::LoadAllSpellReferences` `0x8C6330` | 完整75行伪代码；复制公式首 DWORD 到 SSpellReference 首 DWORD，并用其低 WORD 作有符号 short map 键，保存该指针 |
| `CSpellFactory::CheckCanCast` `0x5EE350` | 完整666条汇编；`0x5EE67F` 调 caster 虚函数取等级，`0x5EE694` 保存低 WORD，`0x5EE6A7` 按此键查 SSpellReference，`0x5EE6B9` 输出指针 |
| `CSpellFactory::CastToLife` `0x5EFE40` | 完整358条汇编；`0x5EFE97` 调 CheckCanCast；普通分支 `0x5F020A` 读取选定指针，`0x5F0230` 传入 Generate |
| `CSpellGenerator::Generate` `0x5ECCF0` | 完整59条汇编；将 spell_data / spell_reference 参数传给 generator 虚槽 `+0x10` |
| `CSpellGeneratorImpl<CSpellToLife>::operator()` `0x5F2FD0` | 实际虚表槽 `0xFB2E80` 指向该函数，完整49条；`0x5F305F` 保存 spell_data 到 ISpell+0x10，`0x5F306C` 保存 spell_reference 到 ISpell+0x18 |
| 根效果消费者 `0xA99B00` | 前批完整103条汇编；`0xA99BFD` 读 ISpell+0x18，`0xA99C0F` 符号扩展其首 WORD，`0xA99C3F` 写 effect_arg+0x30，后续 SpellDuration / EffectToLife 消费 |

伪代码：

```text
reference = spellReferences[qualifiedSpellLevel]
spell.reference = reference
effectArgument.level = signedWord(reference.formulaKey)
effectArgument.stack = 1
duration = SpellDuration(spell, capturedDurationModifiers)
EffectToLife(effectArgument, duration)
```

此前把 `ISpell+0x18` 描述为“master记录”不准确，本批修正为选定的公式引用。
`CCharacter::GetSpellLv@0x9C5D00` 和 `CSpellMaster::GetLevel@0xAA5B00`
说明旧端如何产生选行键；其组/附加等级组成不替代当前 Impact 的 global/group14/kind0 证据。

## 当前候选实现与验证

`CandidatePlayerSpellEffectRoots.CreateRegistered` 消费 `ClientTargetedSkillCatalog.GetRegistered`
已保存的 `RegisteredFormulaSelection`，校验技能身份、家族、选行键、当前来源和完整修正输入，
把选中 FormulaKey 作为候选根效果等级传给现有根构造器。
没有额外登记一个与当前公式选行平行的等级来源；低层 Create 保留显式等级参数供其他已资格适配器使用。
持续时间、前后概率资格继续由独立 owner 明确提供。
共享场景在根结果提交前额外比较注册选行键与实际根等级；第二目标适配器篡改等级时整批不提交。

- `CurrentPlayerSkillFormulaTests`：角色等级20、登记值7时根等级7；三项修正后为11；
  未注册 Get 预览、不同技能/家族/键、零键、缺来源和未知修正拒绝。
- `SharedScenePlayerOrderedEffectTests`：改用注册入口，明确合成登记 fixture；原13种整批失败路径及新增 wrong-level、
  两目标顺序、子效果、元数据和 TCP 通知验证保持通过。
- 最终私有编译 `registered-root-build-v6b.log`：0警告/0错误。
- `registered-root-formula-v6.log`：PASS CurrentPlayerSkillFormulaTests。
- `registered-root-shared-v6b.log`：PASS SharedScenePlayerTargetSkillTests，包括新增等级篡改整批拒绝。

日志目录 `work/tmp/skill-element-formal-20261010/`。没有全量检查、部署、重启或业务数据库写入。
正式 ZoneSession 尚未选择此执行适配器，不能将本批入口验证记作真实技能接线完成。

## 运行日志的独立前置拒绝

`work/logs/20261010/local-server-001227-267.out.log` 第491、505行等记录：
角色2普攻被 `instance14/effect76934/macro2043` 的装备效果资格拦住，技能52333被
`source-equipment-effects-not-qualified` 拦住。此时尚未进入根效果执行；本批等级修复不会消除这一拒绝。
已向“武器、防具、饰品等装备负责人”发送具体消费请求，装备属性范围由其处理。
其随后确认当前源码已有2043完整消费，运行副本为旧构建；独立只读对照中当前构建pending为空、
暴伤105且主手技能资格通过，旧运行副本pending仍有76934/2043。
其已向总负责人请求统一更新，详见[装备契约报告](all-profession-main-weapon-combat-contracts-20261009.md)。
本模块尚未独立实机验收更新后的角色。
小兔子普攻/技能的实机恢复仍待装备资格、正式根效果与元素伤害接入后的运行更新及验收。

## 原始证据

目录 `work/exports/v15-server_ff7e039fe330/skill-effects-20261010/`：

- `formal-spell-reference-cast-v5.json` 的两项 decompile 返回 None，不能用作语义证据。
- `formal-spell-reference-cast-asm-v6.json` 被 MCP 截断；已从相同13338端点下载
  `formal-spell-reference-cast-asm-v6-full.json`，检查 stderr 为空及 END，完整函数计数如上。
- `formal-spell-generator-v6.json`、`formal-spell-generator-life-v6.json`、
  `formal-spell-reference-loader-v6.json` 均无截断、isError=false、stderr为空且有END。
- `formal-spell-master-level-v5.json`、`formal-spell-formula-owner-v5.json`
  保存前批根汇编及旧端等级生成消费者。

符号筛选导出仅作为定位依据，不代替完整消费者。当前协议、当前等级算法同构及所有特殊技能分支仍待实机。
