# 技能来源状态、无修正资格与根类型排除字段追踪

## 范围与样本

本批负责技能/战斗/buff，不替换装备属性 owner，不更新运行服务。
当前协议和资料取自 Impact 18.0.1.58 规范库 `work/runtime/sqlite/impact_client_18_0_1_58.db`：

- game.bin SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- 资源索引 SHA-256：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- C_Enchant SHA-256：`a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4`。
- V15 ZoneServer SHA-256：`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，样本基址 `0x400000`。

13336 当前客户端、13338 V15 的本批 MCP check 均通过，日志为
`work/tmp/skill-element-formal-20261010/formal-owner-{current,v15}-check-v7.log`。
以下 V15 地址只用于候选控制流程参考，不是当前协议/字段证据。

## 当前候选实现

正式 Session 原先要求场景施法者的 enchant 状态完全为空，才能选择注册公式。
这会把已经实现、且不产生等级修正的非空状态一并拒绝。
`CurrentSkillEffectCatalog.TryQualifyUnmodifiedSpellSource` 现在逐项读取同一哈希校验资源 owner 的程序：

1. 要求完整状态、有效客户端效果 ID，以及正 signed-WORD 范围内的层数。
2. 要求全部普通宏与事件宏都有语义；未知定义、事件消费和 AntiStun 子图缺口不能成为零修正。
3. 仅允许已实现的1082/7011/1823、3103/3104/3107、2050/2142/2055/2164。
   这些通道不产生 global/group14/kind0 等级、技能持续时间或 group3 持续时间修正。
4. 捕获只读状态副本，分别返回公式与持续时间的无修正资格。

此资格不意味着完整伤害、冷却、免疫或效果图已接线。
正式入口另外使用 `TryQualifyUnmodifiedPhysicalSpellSource` 检查编译后的 Start 伤害通道，
拒绝非零 against-target 加成和 physical0 的自伤/暴击通道。
当前2050/2142只写 element1..6，物理技能不会读取这些自伤/暴击通道；收到的伤害通道也不是施法者输出输入。
非零技能属性、AttrPlus、AttrPlusRate 的原有拒绝仍然存在，不能把本批资格用于开放冰属性技能。

外部 `knownSelfEffects` owner 仍须单独证明为空；场景状态在资源预留锁内比较 ID、层数和完整性。
未知命令拒绝发生在资源消耗前，后续登记值变化不能改写已预留公式。
控制状态继续由场景控制账本处理，属性覆写仍只影响其明确拥有的属性通道。

## V15 已确认的根门槛及未确认来源

`SEffectData::ExecuteEffectToLife@0xA99B00` 的完整汇编读取 **WORD +0x1A**，
与目标 virtual +0xB0 的返回 WORD 做按位 test。v7将其暂称根免疫；v8已追实际虚表并纠正：
这是 `GetMonsterType` 类型排除门槛，不是把该 WORD 传入虚函数，也不是系统 buff 免疫表。
此 WORD 与 DWORD flags +0x14 是两个字段，不能以 flags 高位替代。
`CEffectFactory::EffectToLife@0x45FA60` 完整294行伪代码另行读取 kind +0x10、flags +0x14，
处理静态目标类型、浮空、变身、NoBuff/NoDebuff，以及 duration=-1 的直接执行路径。

`LoadAllEffectData@0x8D19D0` 的3188项实际指令中，定位到 `0x8D1DF7`、`0x8D3224`
初始化 +0x1A 为0，以及 `0x8D1EAF` 从旧 CEnchantData +0x34 复制 flags 到 +0x14。
`DecodeEffectCommand@0x8B46C0` 的12911项指令没有直接 displacement +0x1A 命中。
498个具名 Init 的有限筛选仍未定位该根 WORD 的明确后续写入者；命令对象自身 +0x1A 命中不能当作效果头写入。
这些只是有限负向证据，**尚不能声明所有效果的类型排除恒为0**。

v8实际虚表 `CBiology@0x11212A0` / `CCharacter@0x112FC60` 的对象 vptr 起于表+0x10，
故 virtual +0xB0 的真实条目是表+0xC0：分别指向 `GetMonsterType@0x94AB60` 和 `0xA1FA90`。
完整 getter 分别返回 Biology模板对象+48 的 WORD，以及旧玩家常量8；这些偏移/旧枚举不用于当前字段读取。
v8还追了 DecodeEffectCommand 的全部22个效果参数栈槽加载窗口，已见的写入针对+0x2E4/+0x2F8/+0x2FA/+0x2FC等，
没有在这些窗口把类型排除字段写成系统免疫。
`AddSystemEffectData@0x8C64A0` 的7658项指令中，+0x1A直接命中为21处构造初始化0，
GenerateCommand@0x460970 的255项指令没有直接+0x1A命中；仍不把有限筛选作为全局无写入证明。
新增原件 `formal-effect-immune-{definition,virtual}-v8.json`、
`formal-effect-monster-mask-v8.json`、`formal-effect-monster-mask-writes-v8.json`，均来自已核对的13338端点。

`CheckImmuneBuff@0x460770`、`IsImmuneBuffType@0x460820` 消费另一个系统免疫注册表。
`NewInstance@0x465250` 初始化旧 type391..398 / Buff62037..62044 / 参数141..148；
其当前 ID/参数映射未完成，不向当前资料库复制这些旧常量。
`SSpellData::InitHurtType@0xA99670` 生成 Spell.HurtType，不能与效果头 +0x1A 混为一谈。

原件位于 `work/exports/v15-server_ff7e039fe330/skill-effects-20261010/`：
`formal-effect-admission-v7.json`、`formal-effect-immunity-parser-v7.json`、
`formal-effect-immunity-loader-asm-v7.json`、`formal-effect-immunity-header-writes-v7.json`、
`formal-effect-immunity-decoder-v7.json`、`formal-effect-immunity-init-writes-v7.json`、
`formal-effect-immunity-factory-v7.json`、`formal-effect-immunity-spell-init-v7.json`。
具名符号导出仅供定位；被 MCP 截断的命令符号列表另保存同端点完整版本 `formal-effect-immunity-command-symbols-v7-full.json`。
GenerateCommand 的局部变量分配警告和返回 None 的反编译不作为完整语义证据。

## 定向验证与边界

最终验证日志均位于 `work/tmp/skill-element-formal-20261010/`：

- `source-modifier-build-v7b.log`：私有编译0警告/0错误。
- `source-modifier-formula-v7b.log`：PASS；当前120679/120675非空状态仍选登记值7；状态副本不被调用方修改；未知/无效/事件/AntiStun状态拒绝。
- `source-modifier-session-v7b.log`：PASS PlayerTargetSkillSessionTests；正式 TCP Session 的登记值2用例加入场景未知事件拒绝、当前冰通道非空状态下物理技能施放与首击资源验证。

先前 v7 Session 组通过；增加非空场景状态用例后 v7b 定向复验通过。
新增来源状态使用隔离场景的测试注入，验证入口资格边界，不代表客户端已实际获得这些普通 buff。
未运行全量检查，未部署、重启或改真实账号；测试仅使用隔离业务数据库并校验规范库哈希不变。
通用根效果/元数据提供器、元素伤害资格、完整宏图及小兔子实机验收仍未完成。
