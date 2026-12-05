# 快鞭乱舞施放前资源资格误拒绝修复（2026-10-17）

## 故障与原因

用户实机报告快鞭乱舞用不出来。当前五服务Map日志 `work/logs/20261017/services/map/571224ab8b654e3f85db0280951bfafb/stdout.log` 第143、145、172、173、175行记录52555多次被 `current-skill-resource-selector-unavailable` 拒绝，尚未进入Timing和持续追击执行器。

此前[御神鞭接入](whip-skill-integration-20261014.md)补了1813、保持时限和目标资格，但没有贯通施放前的公共资源门：PlayerSkillProfessionHooks仅接受selector0且变量为空，或注册的非零职业资源selector。52555/52989的selector0与key0=[50]是既有有时限保持映射，不能视为未知资源；缺少同一行flags元数据，使资格门无法区分它与未支持的带参selector0。同类52209狂莲华也受影响。

## 当前资料与修复

通过现有只读ClientResourceCatalog/ClientSpellVariableCatalog读取规范库 `work/runtime/sqlite/impact_client_18_0_1_58.db`，按原client_id查询，未复制静态资料作为并行运行来源。当前样本game SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`、packageindex `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`；原31整体flags及原32/80..83布局沿用已有Catalog映射。本轮未新增字段语义确认或IDA分析。

| 客户端原ID | 原31 flags | selector/key0 | 最小复现修复前/后 |
| --- | --- | --- | --- |
| 52555 快鞭乱舞 | 68719476736 | 0 / [50] | 拒绝 / 通过 |
| 52989 快鞭乱舞变体 | 206158430240 | 0 / [50] | 拒绝 / 通过 |
| 52209 狂莲华 | 2267742732320 | 0 / [80] | 拒绝 / 通过 |

ClientSpellVariableData增加同一规范行的DefinitionFlagsRaw，Catalog与selector/变量一起读取原31。公共资格门按整类能力接纳：selector0、当前bit36、主/副武器职业匹配、只有key0且恰好一个1..32767的正整数时限。返回的职业资源增量保持0，由后续Timing解释并执行时限。空变量的原selector0和已有职业hooks保持原路径。

未按52555/52989白名单放行，不把50解释成血能，不忽略其它变量，也不解除学习、武器、效果图、场景预约、冷却及控制门。bit36与key0时限为已采用的服务端业务候选，不因此升级为准确的当前S表定义或官服算法，也不要求新增客户端裁定消费者。

修改生产范围仅 `Shared/Impact.Gameplay.Core/Persistence/ClientData/ClientSpellVariableCatalog.cs`、`Shared/Impact.Gameplay.Core/Scenes/Skills/PlayerSkillProfessionHooks.cs`。现代Map和旧兼容调用共享此门，无需复制分支或改变五服务职责。

## 最小复现与验证边界

- 复现工具在 `work/tmp/whip-admission-repro/`，引用既有MapHost完整依赖并只读规范Catalog，直接执行实际公共资格门；不创建角色、场景、不写PG/静态库。修复前3条均重现日志拒绝（`whip-admission-repro-before.log`），修复后全部通过且职业资源增量为0（`whip-admission-repro-after.log`）。首次工具运行曾缺SQLite托管/原生依赖，完善独立复现装载后才取得上述有效结果，不将装载失败当业务复现。
- 新增 `PlayerSkillKeepingAdmissionTests`，纳入既有效果工厂测试组；本轮只由独立最小工具编译/执行该测试文件，覆盖三条当前记录、主/副武器、无bit36/未知selector/无职业、零/负/溢出/多值/额外key拒绝及普通空变量selector0保留。没有编译或运行整个测试项目、其它模块回归或全量检查。
- MapHost及其生产依赖必要增量编译0警告/0错误，`work/logs/20261017/whip-admission-map-build.log`；2个修改生产文件reuse检查PASS，所选文件diff检查通过。
- **未部署/重启服务**。当前运行服仍有原误拒绝；真实施放、动作/随机追击、松开/5秒上限、爆发连击、跨角色/跨图及其它职业组合待运行更新后的实机/集中测试。本次仅确认资源资格门修复，不宣布整技能验收。血能生产入口的原有缺口未被此修复消除。

修改前的在用正文完整保存在 `docs/history/snapshots/20261017/whip-keeping-admission/`。本轮没有更改部署配置、build pins或运行副本。
