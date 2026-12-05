# 当前目标技能定时适配（B23）

> 2026-10-11：通用多段预处理已接入。下文B23的“保留原始key”描述由末尾补充的
> `CheckMultiEffect`展开规则扩展；当前源核炮两招在定向TCP验证中均为四段。

新增 `ClientPlayerSkillTimingCatalog`，将当前已资格的技能、攻击缓存和真实模型关键帧
转换为共用 `ScenePlayerTargetSkillProfile`。本模块不授予技能、不选择武器、不伪造效果；
调用者仍须完成 learned/master、装备、怒气/效果与目标资格。

## 证据身份与来源

- 当前 Impact `.58` 模块 `game.bin`，基址 `0x140000000`，SHA-256
  `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- 当前资源索引 SHA-256
  `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- V15 独立参考模块 `ZoneServer`，基址 `0x400000`，SHA-256
  `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
- 当前数据只从规范库 `work/runtime/sqlite/impact_client_18_0_1_58.db`
  经 hash 校验的 `ClientResourceCatalog` 读取；没有另建运行时技能表。
- 本阶段复用已归档 MCP 原件，没有新增 IDA 访问。
  当前字段/动作及来源详见 [技能输入映射](targeted-skill-current-inputs-b23-20261009.md)；
  V15 冷却实际汇编详见 [冷却还原](../../research/v15/v15-cast-cooldown-reconstruction.md)。

当前 `C_Spell.ini` V.16/87 列 SHA-256
`aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`，
`C_SpellFormula.ini` V.4/22 列 SHA-256
`8147472d8618b78e6ed386c9137e53607fea5c9fe0757e74ec2ee7d28c856bdc`。
Factory 校验 definition 的两份来源与实际 catalog 一致，保留模型/动作/Motion 哈希于 provenance。

## 已确认：当前来源与本地适配边界

体型沿用普攻当前读取：appearance 原24..31字节的 u64 第36..37位，依次选择
`char/g.kfm`、`char/b.kfm`、`char/l.kfm`、`char/s.kfm`。
先确认 KFM 实际登记 definition 的 action，再读取该模型的完整 Motion timeline。
不能以动作编号存在于别的模型代替，不能补造缺失关键帧。

目前仅接受已存在 `Presentation` 的 type2 技能定义，原5/6、flags31、原35/36/37为0；
业务支持子集不靠技能 ID 写死。B23时仅51501 action2029符合；B28补齐51502 action2030
的逐键结果与范围，见[横扫斩完整链](sweep-skill-chain-b28-20261009.md)。

| 模型 | 2029唯一 `hit` 秒值 | 本地截断后首 hit |
| --- | --- | --- |
| g | .78 | 700ms |
| b | .78 | 700ms |
| l | .078 | 0ms，在下一次实际 dispatch 执行 |
| s | .687 | 600ms |

四种 `end` 都是1.5秒。本地换算明确采用 `(int)(floatSeconds * 10f)` 个100ms单位，
这是当前 float 秒资料到 V15 事件整数单位的候选适配，不声称恢复了原生 KFM reader。
技能保留原始命中时刻，不使用普攻 interval−4 的预算或缩放。
V15 `OnBlast@0xAA1129 → CEventSpellBlastingCut@0xD0E360/0xD0DF90`
支持原始 key 调度；后续切片期限以实际执行 now 加 key 差，由共用 planner 管理。

s2029还实际保留 `_hit1=.597`、`_hit2=.639`。B28补查V15
`Integration56A510→GetKeyTimeLike5685C0→OnHitLifeAA2350`，纠正B23只看D0DF90精确比较
的结论：所有hit-like键都消费目标伤害队列，精确比较bool只控制后续效果。
当前factory因此保留完整hit-like排序；已映射51502使用原9反应值，51501仍保留官服确认的
ReactionSelector0，不能按V15或模型原9改写其当前线字段。s2029为.5/.6/.6秒三个切片。
全部证据与当前2030三切片见[横扫斩完整链](sweep-skill-chain-b28-20261009.md)。

## V15 候选：冷却、施法间隔与射程

`PlayerSkillTimingInputs` 的冷却效果 E、group10 值 G、CastGateTenths 和 provenance
均必须由调用者明确提供。没有默认空效果、默认group值或从动画 end 推断的门槛。
当前无冷却效果/group10 的调用者明确传 `E=0,G=0`。

受支持当前缓存是 level1；V15低等级需求候选为 `demand=min(280,max(0,(level²+30)/20))`，
`R=clamp(currentSpeed/demand,0,50)`。冷却采用 `0x97EC00` 的实际顺序：

```text
effect = clamp(E / 10, -50, 9999)
normal = clamp(R + effect, 0, 50)
combined = normal - G
product = float(baseCooldownTenths) * (100 - combined)
result = max(0, lroundf(product / 100))
```

每步保留 float32；`0x97ECA6` 的乘法在 `0x97ECAA` 的除法之前，
不得改写成先算比例再乘，更不能为十进制数学预期改成整数百分比。
Factory 目前只接正数、signed-word 范围内的 UI/runtime 冷却，零冷却特殊分支待扩展。
速度4、level1、51501基础20tick、E/G为0时结果为19tick。

当前 parser `0x1411EC750` 在原9效果向量解析之后调用
`0x141291A30(a2,a4+28)`：原10进入 float `+112`，随后原11进入 `+116/+120`。
当前51501原10=8、51502=12。
V15 `CSpellQueryDeserialize@0xC1CD40` 原10进入 data `+44`，
`LoadAll` 的 `0x8C50AD` 窗口转入旧 `SSpellData+76`；
`OnCast@0xAA4DA2 → UpdateCastDownTime@0xAA5160` 使用 `lroundf` 成100ms单位。
这些独立证据支持当前51501的 **8tick（0.8秒）施法门槛候选**，不能设成0。
Factory 要求显式输入与当前 RawFields[9] 的 `lroundf` 结果一致；
原5/6为空和原35/36/37为0不代表这个独立门槛为0。
共用 planner 仍保留 V15 门槛严格 `now>expiry`，与技能冷却到期 `now>=expiry` 分开。

射程候选遵循 V15 `0xAB8980`：当前 definition 原40列 range6，加实际 source/target radius，
再加2.5。两方 radius=.4 时为9.3；不使用普攻的1.5 padding。
当前type2子集不把 `AttackTimingModifier` 的特殊 type8 修正套在2029 key上。

## 实现与验证

- 新文件：`src/server/Impact.Server/Persistence/ClientData/ClientPlayerSkillTimingCatalog.cs`。
- API：`TryCreateQualified(profile,appearance,definition,attacker,cache,playerRadius,targetRadius,inputs,out result,out reason)`。
- 独立定时短检使用合成缓存，不读取/修改真实账号；四体型、未缩放 key、EF/group 顺序、
  gate 不一致拒绝、未映射 Presentation 拒绝均通过。
- Server-only 编译0警告/0错误，新增文件 scoped `dotnet format --verify-no-changes` 通过。
- 日志：`work/logs/20261009/skill-timing-b23-check.log`。
- 规范资料原行、四模型 registry/keys 与规范库哈希归档于
  `work/exports/18.0.1.58_21b311448cd9/player-skill-timing-b23-20261009/canonical-skill-timing-inputs.json`。
- V15 原件：`player-axe-skill-chain-b20-20261009/v15-skill-timing-*.json`、
  `v15-skill-cast-gate-source-symbols.json` 与 `reconstruction/batch-01/cooldown-formula-asm.json`；
  当前 parser 原件为 `targeted-skill-chain-b23-20261009/current-spell-full-parser-full.json`。

本页只交付定时 factory。目标资格、资源提交、技能效果、原生消息与 Session 接入由共用链完成；
尚未进行客户端实机验收，不据此计整个目标技能家族已完成。

## 2026-10-11：源核炮多段与通用预处理

问题：用户确认寒霜冰弹52333、寒霜冰箭52334在官服均为多段；本地施法日志
action2364/2365均显示cuts=1。当前四体型Motion均只有一个`hit`，直接计数Motion不能完整覆盖技能执行。

本轮已分别执行13336/13338 MCP检查、核对模块及本页列出的完整样本哈希。
新原件位于`work/exports/18.0.1.58_21b311448cd9/skill-multi-hit-20261011/`。
当前规范库来源、布局、字段字典、原行与Motion保存在`current-probe.json`；没有复制为运行资料源。
当前Motion.ini SHA-256为`48de5bfde506e2d8e71bad588ac36e6fbd9f8218ffb5c96cf437ad778ea8fd2f`。

**当前布局已确认，业务语义仍是候选：** Impact `game.bin@0x1411EC750`
读取原39到DWORD+404，原42到+416 int向量首元素，原46到DWORD+452。
两招原39=8、原42=4、原46=2；原87=3进入DWORD+744，其业务仍未知，没有用作段数。
`impact-fields-sequence-final.json`保留字段连续读取证据。
这些列仍保留未确认字典状态及序号SQL列名，不把V15解释升级为Impact语义确认。

**V15已确认 / Impact候选：** ZoneServer
`CCharKfm.GetBlastIDCut@0x569FF0 → CKfm.CheckMultiEffect@0x569320 → CEventSpellBlastingCut.Execute@0xD0DF90`。
`CSpellQuery.Deserialize@0xC1CD40`、`CSpellDBO.LoadAllSpellData@0x8C4940`
将原39/native+204传入SSpellData+100，原42/native+216向量传入+104，
原46/native+252传入+96。`v15-vector-transfer.json`和`v15-exact-input-map.json`保留实际复制链。
CheckMultiEffect的反编译带局部变量恢复警告；关键float32除、乘、截断顺序另核对
`0x569582..0x5695A6`、`0x569AB6..0x569AD8`汇编，见`v15-time-math-narrow.json`。

```text
mode != 8 或 count <= 1 或 spread == 0：保留原切片
有精确 hit/hit_l/hit_r：选择首个精确键，生成count段
  首段=fhit，time=原时间；后续=_fhit，time=原时间+truncate(float32(i/count)*spread)
无精确键：保留按整数时间索引的原切片
  每键增加count-1个_fhit，delta=truncate(float32(i/(count-1))*spread)
  同时间冲突向后搜索五个位置；仍冲突则不插入
```

原生Execute按时间差/10秒、余数×100000微秒调度，因此上述整数单位为十分之一秒。
本地仍采用既有Motion秒→整数十分之一秒候选换算，故两招四段名义偏移为
300/300/400/400ms，实际后段以执行now加相邻差调度。原生KFM时间读取及官服精确节奏仍待验证。

实现：新增`CandidatePlayerSkillHitExpansion`，由`ClientPlayerSkillTimingCatalog`统一调用；
完全按模式和原行参数展开，没有技能ID白名单。每段保留原key反应值及来源，首段尾标记沿用原生展示入口。
已有统一战斗入口计算一次每目标总伤害并按段拆分，余数由最后一段承担；不将总伤害乘以段数。
后续`_fhit`不触发根Buff，耐久只在首次实际命中处理。死亡、失效目标、miss及提交重试复用现有planner。
本地4096切片/600秒工作预算超出时返回包含技能/formula和字段的诊断，不截断资料伪造成功。

定向结果：`server:skill-multi-hit:check`必要编译0警告/0错误，3组选定验证通过。
52333、52334正式TCP均发四个伤害结果，四段合计等于本次总伤害与实际扣血，Buff首段一次、耐久一次、
自然到期正常；连续52333→52334→52333仍读取同一场景最新攻防属性。
日志`work/logs/20261011/skill-multi-hit-check.log`；两个修改服务端文件reuse通过，
见`skill-multi-hit-reuse.log`。新增非ID、辅助键、异常参数断言通过
`skill-multi-hit-generic-final.log`（测试针对首轮成功生成的服务端产物，BuildProjectReferences=false）。
期间共享场景的在途怪物技能改动短暂缺失类型及成员，完整编译失败记录保留在
`skill-multi-hit-final-build.log`和`skill-multi-hit-final-build-r2.log`，没有删除或覆盖他人代码绕过。
该实现落盘后再次完整必要编译0警告/0错误，并针对当前产物补测本次TCP多段链通过，
日志`skill-multi-hit-current-build.log`、`skill-multi-hit-current-session.log`。
未进行全量检查，没有修改规范库或真实角色数据库，没有更新运行服。
交付时运行PID36880、运行副本`work/runtime/server/dbe8ed96af944b1c978e59a3f7230bae/`；
本次候选DLL位于`work/build/skill-multi-hit-check/Impact.Server/bin/Debug/net8.0/Impact.Server.dll`，
SHA-256 `1C2BA0B066D407DDB4F29CA37CE26E10B997B71192403E117B85AC59EF82510C`。
上述源码交付时运行服尚未加载本次修复，客户端视觉段数及精确节奏待更新后的实机核对。

### 2026-10-11 01:11：运行更新

用户随后要求更新。核对旧PID36880及运行DLL哈希
`6338668B1F5884F6308F74CC58AD7B630A8661FE98ECD29895F7F8D9B7E485F5`，确实未加载本次修复。
将上述已通过定向验证的DLL和依赖复制到新的独立运行目录，复制后再次核对SHA-256，
确认状态文件未被其它更新改写后，仅停止登记的本地服并以同一工作区配置启动。
新PID37420，运行目录`work/runtime/server/77a375ce27294ce48748c8a03f62537a/`，
DLL哈希为上述`1C2BA0B0...EF82510C`完整值。原状态备份位于
`work/tmp/skill-multi-hit-20261011/runtime-before-011100-069.json`。
操作记录`work/logs/20261011/skill-multi-hit-runtime-update-011100-069.json`，
运行日志`local-server-011100-069.out.log`、`.err.log`。客户端需重新连接；更新完成不等于实机验收。
启动核对：场景加载完成，6545/6546/6547/6548均由新PID37420监听，stderr为空；
进程实际命令行指向新运行目录，运行DLL完整哈希与已验证产物一致。

### 2026-10-11 01:20：实机仍单段的部署回退修正

用户截图显示每次寒霜冰箭只有一条战斗伤害。当前运行状态已经变为PID33084，
`work/runtime/server/2be0515c525d40fd8f4ddea4ad4a5e47/`，01:14启动；
DLL SHA-256重新变为修复前的`6338668B1F5884F6308F74CC58AD7B630A8661FE98ECD29895F7F8D9B7E485F5`。
该进程01:15..01:16的小兔子52333/52334施法日志均明确cuts=1。
因此本次反馈首先确认服务端版本回退，不据此修改当前结果包或声称客户端合并四包。
01:11更新独立运行副本时，没有同步公共构建目录，是上次交付遗漏。

根因：`scripts/dev/local_server.ps1`直接start只检查公共DLL是否存在，存在即复制，
公共`work/build/Impact.Server/bin/Debug/net8.0/Impact.Server.dll`仍为00:48旧产物。
现在start在新启动前统一restore/build服务端项目，Task `server:start`也走此入口，
移除其重复solution-build依赖；复制后核对构建与运行SHA-256，并写入状态文件。
旧PowerShell运行环境没有Get-FileHash命令，本轮首次启动失败后已改用.NET
SHA256.ComputeHash；失败日志保留`skill-multi-hit-public-start.log`，没有宣告成功。

公共构建期间场景临时生成消费者引用了尚缺的CreateBiologyPlacement，
将现有静态场景创建体提取为公共内部工厂并复用，保留原AI、怪物技能、半径、属性与生成器资格。
没有移除临时生成代码或另造简化怪物。范围：ZoneSceneRuntime.cs、启动脚本、Task入口。
新增任务测试的RequestFailurePackets.Message编译错误由在途修改自行修正，本模块没有覆盖该测试。
最终公共构建0警告/0错误，2组目标技能能力及正式源核炮TCP通过；
日志`skill-multi-hit-public-targeted-build-r2.log`、`skill-multi-hit-public-targeted.log`。
场景工厂指定文件reuse及PowerShell语法检查通过；没有执行全量检查或全量测试。

通过正常Task启动入口重新更新：新PID36992，
`work/runtime/server/ab5248e0e52a42efa2b117956f4e1504/`，
DLL完整SHA-256 `D2E335651208CBCF599D665D9E46D60C4CE51C9553DA7C8158D2D5D7AE725FB3`，
与公共构建一致。01:20:35核对场景就绪、四端口均由该PID监听、stderr为空。
日志`local-server-012022-292.out.log`、`skill-multi-hit-public-start-r2.log`。
另将实际运行副本的DLL及依赖复制到独立测试目录，保留相同哈希验证元数据于
`skill-multi-hit-exact-runtime-verification.json`，对应TCP结果见`.log`。
相同运行DLL的定向进程exit0，两招均四个实际伤害结果、总量守恒、首段Buff及一次耐久通过；
连续施法及自然到期通过，没有用未部署的测试产物代替当前运行DLL验收。
最终段数/飘字仍须用户重新进入后实机核对，不以测试包数替代视觉验收。

### 2026-10-11 01:34：四段伤害单位修正

用户反馈每段伤害过低，并提供寒霜冰箭面板485。只读核对当前小兔子等级4、主武器伤害220，
52334注册Formula行1的OnceDamage36，原56/59均190：命中前候选值为1.9×(220+36)=486.4，
与截图接近；485的精确客户端取整尚未确认。原52333系数180。旧实现将防御处理后的一百多
再次除以四，是本轮确认的实现错误；此前“总量守恒”验证只证明错误的整次伤害预算没有丢失，
不能据此说明多次命中伤害单位正确。本段替代此前源核炮整次伤害分摊策略。

统一入口增加显式PlayerSkillDamageAllocation：普通原始Motion切片保留WholeCastTotal，
Field39=8、原42/46驱动的多效果展开采用PerImpact，每次提交完整捕获伤害，目标逐段承伤仍生效。
有序效果和普通目标技能均复用AllocateSkillHits；首次命中Buff/耐久、死亡取消、快照和RNG捕获不变。
没有按技能ID加例外，也没有写死485或单段100。当前PerImpact属于依据用户实机反馈与当前
技能参数采用的候选业务策略，不宣称已确认原39/42/46/87的全部语义，没有修改规范库字段。

当前Impact game.bin SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
MCP补读面板0x1407B0240：0x1407B02D0/02E4及0x1407B02FA/030E系数乘法，
0x1407B071F组合，具体输入映射沿用当前已登记面板证据。
V15 ZoneServer SHA-256：
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
仅作为参考：HitMagicSkill@0xA99FC0调用CalculateMagicSkillDamage@0xA9A173；
ISpell.OnHitLife@0xAA2350在0xAA2DD9..0xAA2DF6读取this+0xC8附加倍率后，
0xAA2E20再按hit-like队列长度分配。该倍率来源尚未读清，不能把“除段数”单独当作当前
Impact完整公式，更不能宣称已证实V15 mode8每段倍率。
开始分析前两端口ida:check及模块/哈希核对通过；MCP原件在
`work/exports/18.0.1.58_21b311448cd9/skill-per-impact-damage-20261011/`，
当前资料只读核对日志`work/logs/20261011/skill-per-impact-probe.log`。

公共构建0警告/0错误；3组定向验证通过。正式TCP52333四段各104、实际扣血416，
52334四段各109、实际扣血436；连续施法、自然到期、Buff仅首段及一次耐久通过。
普通切片整次预算保留、低伤害不再除为零、非法输入拒绝及目标提前死亡取消通过。
5个指定服务端文件reuse通过；没有全量检查。日志`skill-per-impact-build.log`、
`skill-per-impact-targeted.log`；测试数值来自隔离的规范资料角色/目标，不代表小兔子每次固定伤害。

01:35已通过正常server:start入口更新。旧PID36992替换为34228，
运行目录`work/runtime/server/415af4b1ce51459da50e004be90517e9/`；
公共构建及运行DLL SHA-256均为
`74507024B8E7BA5F316F7E8832D2F8160E91017E0CFEF39316240FD487FF2EEF`。
旧状态备份`work/tmp/skill-multi-hit-20261011/runtime-before-per-impact.json`；
启动日志`skill-per-impact-start.log`，运行stdout`local-server-013455-917.out.log`。
6545..6548均由34228监听，进程命令行匹配独立副本，stderr为空。
正常启动再次构建的哈希与前一测试构建不同，因此将实际运行DLL及依赖复制到独立测试目录，
精确运行产物的源核炮TCP重测exit0：两招完整四段扣血、连续施法、到期及单次副作用均通过。
身份与验证目录记录`work/logs/20261011/skill-per-impact-exact-runtime.json`，对应`.log`保留原件。
需要重新连接客户端核对每段伤害/飘字；不以隔离TCP验证宣称用户实机验收。
