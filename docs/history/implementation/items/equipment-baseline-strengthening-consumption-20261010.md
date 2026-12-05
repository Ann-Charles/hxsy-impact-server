# 显式属性基线与强化投影：源核炮暴击伤害消费

日期：2026-10-10。装备强化模块交接补充；基础属性来源/provider/Profile/攻防缓存
后续归“角色属性与成长负责人”，武器定义/动作/资源持久化归“武器、防具、饰品等装备负责人”，
技能与运行入口归“角色技能、buff、战斗修复主负责人”。本批只完成强化消费者、元数据保存及定向验证，
未重启服务、未写真实账号或规范资料库、未执行全量检查。

## 已实现范围

强化 Catalog/Adapter 从 `PlayerEquipmentAttributeBaseline` 捕获一次核心，合成当前装备、
实例六品质、四槽已映射词条、强化节点和显式外部六属性比例，不再以旧派生缓存作为新核心。
主攻击独立加当前主武，副攻击只取副核心和公共贡献；五项其他属性包含武器附加属性。
主武动作、距离、攻击间隔来自武器负责人的当前定义，无固定斧动作代入其他职业。

默认 class4/level1 保留既有初始观测校准。其他 20 个单职业位、level1、
`LocalFallbackUnverifiedClass` 使用经技能负责人明确授权的 `LocalCandidateLevelOneCoreV1`：
规范 `C_Level.ini` 原始 client_id=1、列4..9 的 58/4/4/351/25/8
按本地候选政策解释为攻击/暴击/速度/HP/防御/闪躲。
该表 SHA-256 为 `ff8edeff82850b386908d8ae7736b855a2728522c449d3739e0db806aaf6f0a5`。
副攻击58、命中0、治疗100、无武器间隔10沿用明确本地默认；基础暴伤经用户纠正为150，
**不是已确认的 Impact 官方成长算法或职业差异**；只改Level不自动放行。
后续已消费成长模块明确provenance下的普通2..100候选，见末节；101以上仍不在普通分支范围。
原始无元数据 fallback 仍不能取得合格攻防缓存。

基线及来源/hash 随派生属性保存在 `EquipmentAttributeBaseline`，成为缓存身份的一部分。
`StrengtheningAttributeStore.RecalculateInTransaction` 在调用方事务内保存这些字段，
通过 `json_set` 保留金币、进度和未知 JSON 属性。事务回滚同时撤销基线和 HP 初始化。
只有首次原始候选 fallback 的 1/1 HP 可初始化为候选最大 HP；已有元数据后1HP不再次补满，
伤者保持现有 HP，死亡0不复活，最大 HP 降低时钳制当前 HP。
武器资源 Store 的对应保存和陈旧回执资格由武器负责人独立完成。

此支持范围指属性来源和投影，不能表述为所有职业、所有装备效果已可实机战斗。
2044/2051/2121/2123 等未实现宏继续保留 `UnappliedEffects`。
Catalog 直接构造的主武能力现在也复制完整装备贡献和未消费清单，
避免直接调用者因默认空清单而误获双向战斗资格。

## 当前 Impact 证据：已确认

模块 `game.bin`，18.0.1.58，base `0x140000000`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
PackageIndex SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
当前规范资料只读经 `ClientResourceCatalog` / `ClientItemCatalog` 查询。

`C_Enchant.ini` 76934 原列10为2043、列11为5、列12..16为空，原列59
为“爆擊傷害提高5%”；`T_Enchant_cn.ini` 同ID为“学徒源核炮”“爆击伤害提高5%”。
两表 SHA-256 分别为
`a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4`、
`757a3c1debe9446e3e436b97df070b439e170594c20ef8ccd685db8300fda6f3`。
110196 的当前主武定义为 type27、职业位0x100000、攻击136、距离25、动作8301；
动作证据由武器负责人记录于[全职业战斗合同](../combat/all-profession-main-weapon-combat-contracts-20261009.md)。
当前 S8825 暴击伤害输出沿用既有 `DerivedField48` / offensive cache 对应字段证据，
不把2043误用为攻击比例或普通造成伤害比例。

## V15 候选消费者：已读清，当前算法待实机验证

V15 ZoneServer，base `0x400000`，SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，
技能负责人通过独立端点 `http://127.0.0.1:13338/mcp` 查询。
原件在 `work/exports/v15-server_ff7e039fe330/skill-general-20261009/` 的
`critical-damage-init.json`、`critical-damage-execute.json`、`critical-damage-decoder-mode.json`。
该目录前缀是参考包标识；模块身份以以上 ZoneServer 哈希为准。

调用链：decoder2043 `0x8BB5B9` → `AttrCriticalDamage` 命令 →
Init `0xACD770` → Execute `0xACD190`。
decoder 将原始 p1/p2 拼为 `p1 0 p2`，中间0取自 literal `0x11090E0`。
Init 依次读取 value/negativeValue/mode；mode0 将 value 加入全部暴伤累积槽，
正值还同时累积 positive 与 total。这里的5是 **5个百分比点**，不是攻击乘1.05。

当前候选伪代码：

```text
要求宏2043的 p2..p6 均为0，否则拒绝这条尚未映射的类型/扩展分支
criticalDamage = capturedCore.CriticalDamagePercent
               + sum(activeEquipment.2043.p1)
要求结果为有限整数，且在当前战斗消费者支持的100..300范围内
DerivedField48 = criticalDamage
从完整投影的UnappliedEffects移除已消费的2043
攻防缓存与主武Attacker使用同一份重建Profile
```

损坏装备不进入 activeEquipment，故110196从155恢复核心150；重复重建仍为155。
单件、无玩家核心的旧 `TryCreateContribution` 合同没有暴伤输出，因此仍保留2043 pending；
完整 `IPlayerEquipmentContributionAdapter` 才能消费并授予当前完整战斗资格。
不将模式1..3的类型暴伤、其他非零参数或其他宏借2043一并处理。

## 定向验证与待验事项

私有 runner `work/tmp/equipment-baseline-check/Baseline.Check.csproj` 只运行
`StrengtheningAttributeTests` 和 `EquipmentAttributeBaselineTests`，使用独立 build/test SQLite。
生产与该 runner 编译0警告0错误；旧强化六品质/组合/实例持久化回归通过。
新短检覆盖21职业位空装备、来源/资格、HP初始化边界、基线保存/重开/回滚，
以及110196攻击194、暴伤155、动作8301、距离25；外部8%攻击后210且暴伤仍155。
强制暴击的纯候选伤害消费者输出301，移除5点暴伤后291。
10004 的未知2051继续保留，Catalog直接返回的战斗能力拒绝完整双向战斗资格。
限定5个强化消费者/测试文件的 `dotnet format --verify-no-changes --include` 通过。
日志：`work/logs/20261009/equipment-baseline-build-r5.log`、
`equipment-baseline-short-r5.log`、`equipment-baseline-format.log`。
上述r5日志是纠正基础暴伤前的历史结果（105/100、暴击204/194）；基础150策略生效后
当前值改为155/150、301/291，新的编译及定向日志另行记录，不改写历史日志。

2026-10-10基础150修正后，本模块重新执行上述两组定向测试并全部通过，
21职业位空装备暴伤均为150，源核炮缓存/Attacker155、损坏150、强制暴击301/291。
角色默认及provider现在复用成长模块的 `CharacterInitialProfile.BaseCriticalDamagePercent`；
本模块仅修正装备消费者测试断言及文档，未改伤害或宏叠加算法。
生产及私有runner编译0警告0错误，限定本测试文件格式检查通过。
日志为 `work/logs/20261010/strengthening-critical150-build.log`、
`strengthening-critical150-tests.log`、`strengthening-critical150-format.log`。
本批未执行全量测试、未更新运行副本，09:35旧运行快照中的105观测属于此前基础100策略。

后续统一运行更新已由总负责人完成：2026-10-10 10:54启动PID53828，固定DLL
`work/runtime/server/3d7f7346eaf54566947d509fa3f8442f/Impact.Server.dll`，SHA-256
`1ec699e76b0593491779da73f2b03c684c785dffa091b33ccfecd0e0c2f683d5`。
总负责人同哈希只读探针确认21默认150、角色2源核炮投影155且HP保持、无pending；
旧保存105通过正常重登刷新，无批量改库。本模块未重复执行集中检查或探针。
完整集中检查覆盖、固定运行身份与业务库前后摘要见
[统一更新记录](../combat/generic-skill-executor-integration-20261010.md#后续运行更新基础暴击伤害1502026-10-10)。
该项编辑冻结已解除；新的面板/伤害实机结果仍待用户反馈。

当前 C_Level 加载/字段消费者的新证据及成长资料接口由角色属性负责人继续独立记录，
见[当前角色等级成长资料与字段消费者](../character/character-level-growth-current-20261010.md)；
provider内部已改为复用 `ClientCharacterGrowthCatalog`，强化基线合同不变。
后续普通升级候选消费及边界见末节。
尚待：101以上特殊成长阶段、官服职业差异及完整服务端成长合成、其余宏生命周期及效果消费者、
新运行版本的源核炮实际装备/普攻/技能/损坏及重登画面和数值实机验证。
kind7消耗提交与属性刷新仍是两次事务，本批没有接改此入口；
详见[强化RMI与V15审计](../../validation/strengthening-rmi-v15-audit-20261009.md)。

## schema12 旧库测试夹具兼容（2026-10-10）

总负责人新增schema12源码迁移后，强化 `StrengtheningTests.CheckMigration` 的夹具
在构造schema7布局前调用 `MigrationTestSupport.DropModulesAfterVersion11Sql`，
先移除新版本目标/事件回执表，防止留下新表而在重新迁移时重复CREATE。
本批只新增这一行测试准备代码，不修改生产迁移或运行库。
私有runner只执行 `StrengtheningTests.Run`，包括schema7→当前schema12、重复初始化
不覆盖运营配置、原子批量/潜力/热加载/原生字段与规范来源验证，全部通过。
生产及runner编译0警告0错误，限定该文件格式检查及diffcheck通过。
日志：`work/logs/20261010/strengthening-schema12-build.log`、
`strengthening-schema12-tests.log`、`strengthening-schema12-format.log`。
本记录不表示schema12已经部署或迁移真实业务库，集成由总负责人处理。

## 普通升级的装备重建消费（2026-10-10）

成长模块请求接入经验升级后的装备投影，本模块将默认基线分支限定为
class4/level1观测校准，其余合格等级由独立provider决定，禁止沿用旧装备后缓存。
已提供接口的第一轮验证使用显式独立level2核心：攻击201、副攻击173、HP401、
防御22等；原实例+1/120攻击品质斧贡献174，升级后主攻击375、副攻击173，
原三件防具后防御60、MaxHP413，当前HP123保持；外部8%攻击后405。
原实例/强化/品质不变，重复重建不累计、死亡0保持；源超过装备required-level75
的品质增量原normalized basis仍未接入，明确拒绝此模板而不按角色等级放行。
日志 `work/logs/20261010/strengthening-level-core-build-r1.log`、
`strengthening-level-core-tests-r1.log`：0警告0错误，旧强化和新增显式跨级两组通过。

当前成长模块已交付的候选政策为普通2..100、明确
`LocalImpact58NormalLevelGrowthV1` provenance，SourceClientId=新等级及当前C_Level SHA。
class4核心按“独立观测一级装备前核心＋C_Level新等级六轴－C_Level一级六轴”构造，
副攻击使用同一攻击差值；其他职业使用原等级六轴。Catalog负责把独立一级锚点传给
provider，政策/资格及升级HP补满在成长模块，装备消费仍仅保留/钳HP；
首次原始fallback1/1补满明确限定level1。
真实provider联动已通过。固定当前表原1/2/50/100的六轴为
58/4/4/351/25/8、58/4/4/366/26/9、667/316/316/9901/431/633、
2495/1254/1254/34427/1650/2508；按独立class4核心差值政策，带原+1/120攻击品质斧
在等级2/50/100的主攻击为364/973/2801，副攻击190/799/2627。
来源等级与新缓存一致，旧level1 metadata被新的合格基线替换，原装备实例与HP123保持，
重复重建不累计。21职业位的普通level2候选空装备均通过；class4保留裸手间隔20，
其他位10。源核炮level2仍为攻击194/暴伤155/动作8301，原HP1保持且不再次补初始HP。
只改Level未改明确provenance的旧资料拒绝，level101及required-level76的未知品质basis拒绝。

最终生产及私有runner编译0警告0错误，旧强化回归与新增显式/真实跨级检查两组全部通过，
限定本模块Catalog/Adapter/测试文件格式检查及diffcheck通过。
日志 `work/logs/20261010/strengthening-level-core-build-r6.log`、
`strengthening-level-core-tests-r6.log`、`strengthening-level-core-format-r6.log`。
r2测试新增断言有nullability编译错误，r3真实等级断言曾误按固定一级六轴不变判断；
均已修正并保留原失败日志，最终期望按上述规范行核对。
本批没有更新运行副本，不以这些装备消费测试宣布经验事务、经验通知或升级实机已完成；
成长模块负责经验与普通升级候选HP补满的事务接线。

## 面板六轴率：装备与狂怒完整合计（2026-10-10）

角色属性模块通过当前同哈希MCP确认普通面板还消费S57191独立六轴率，
请求装备生产者提供统一的 `CharacterInitialProfile.DerivedAttributePercentages`。
Profile字段/协议codec及独立字节证据归成长模块，Runtime发布归战斗模块；
本模块只提供已经资格验证的完整比例，不复制协议键或另建狂怒等级表。

Catalog重建时写入所有有效装备2085的永久合计；完整Adapter用已经验证的
`combined = permanent + active`覆盖该Profile字段，最终数值、缓存与主武能力
引用同一份完整Profile。每次都从当前装备和显式active输入重建，不以该缓存作增量基数。
空装备/效果失效时输出合格的零/永久合计以清除旧率；未映射原始Profile保留null。
`StrengtheningAttributeStore`将该字段纳入变化判断，JSON保存与核心/最终属性同事务，
即使六项最终整数因取整没有变化，旧JSON缺失的完整比例仍会保存。
武器资源持久化路径的对应字段和旧回执检查交装备负责人单独接入。

当前规范40003是暴击3%、三件初始防具40009合计HP3%、词条40111为攻击2%/速度1%，
均按原宏不受词条ratio放大。同一真实词条斧及防具下，永久六轴为2/3/1/3/0/0，
加入显式active8/7/6/5/4/3后完整六轴为10/10/7/8/4/3，主攻击365。
定向确认Profile与主武Profile一致、重复重建不累加、active消失恢复永久六轴，
以及持久化/重开/事务回滚、旧JSON缺字段补齐、未知字段/金币保留。
r1新持久化断言漏计武器自带暴击3%，已按当前40003资料修正，原失败日志保留。

最终生产/私有runner编译0警告0错误，旧强化与基线/跨级两组回归全部通过；
限定Catalog/Adapter/Store/强化属性测试文件格式和diffcheck通过。
日志 `work/logs/20261010/strengthening-percent-profile-build-r2.log`、
`strengthening-percent-profile-tests-r2.log`、`strengthening-percent-profile-format-r2.log`。
S57191编码、入场/狂怒变化/到期/穿脱期间的完整快照发布与实机面板仍由对应负责人联测，
本批未更新运行副本，不能用此消费测试宣布面板症状已实机修复。
