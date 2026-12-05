# 当前角色等级六轴来源与候选基线资格

日期：2026-10-10。当前 Impact 的 C_Level 原列4..9 已接到真实人物面板的等级基础输入，
依次为伤害、暴击、速度、最大HP、防御、闪躲。加载及查询按等级键，不传职业。
这确认了当前资料字段的消费含义；完整服务端成长合成、职业额外贡献及官服最终数值仍未确认。
本模块提供统一只读等级来源，继续以明确的一级本地候选政策供非class4装备重建消费。

## 样本、资料与原件

- 当前客户端 `game.bin`，base `0x140000000`，完整 SHA-256
  `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- 默认 `uv run --frozen task ida:check` 成功；实际端点为
  `http://127.0.0.1:13336/mcp`，输入为 `work/database/gamebin/game.bin`。
  身份、base及完整hash在 `identity-strings.json`，后续分析均通过同端点并断言相同身份。
- 当前资料只读 `work/runtime/sqlite/impact_client_18_0_1_58.db`，dataset绑定上述客户端hash及
  packageindex SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- 本轮原件根目录：`work/exports/impact58_21b311448cd9/character-growth-20261010/`。
  `current-metadata.json`保留source/layout/dictionary、精确等级行及C_Class行；只是研究证据，
  不是运行时并行资料来源。`evidence-index.json`登记原件与覆盖范围。

| 来源 | 当前布局 | 原文SHA-256 |
| --- | --- | --- |
| C_Level.ini / data_level | source75，V.34，97列，150行 | `ff8edeff82850b386908d8ae7736b855a2728522c449d3739e0db806aaf6f0a5` |
| C_Class.ini / data_class | source26，V.2，54列，15行 | `e6632baa2b22ce9a208249bc87d443e72c4b860f0f31818ab0fc00da4ee26fad` |
| C_WeaponSkill.ini | source121，V.6，45列，21行 | `c223fa182b073cda37f437454981a7bad335c973a216673cb0bbc87a658aa122` |

初次查询时 C_Level/C_Class 除source_key外分别96/53列为unverified。随后“客户端数据库”负责人
在总负责人确认的窄窗口内完成六轴field_dictionary登记及重建语义映射：原4..9现均confirmed，
SQL列名、行、原ID、自增ID及归档字节保持原样，C_Class语义仍未确认。
登记、来源隔离和回滚验证见[当前等级表六轴字段登记](../../research/impact/client-level-field-registration-20261010.md)。
本聊天未修改规范库或运行账号库；字段已确认仍不等于完整服务器最终公式已恢复。

## 已确认：当前加载、字段布局与等级查询

有限明文字符串/资源hash检索未命中完整C_Level/C_Class加载者，不能据此证明不读取。
复核既有同hash资源名证据后，找到取反编码的C_Level前缀；此前“未定位消费者”的结果被以下正向链取代。

```text
GameData ctor 1411AA380 installs vptr 1415952E8
Load 1411D81E0:
    invert 16 bytes at 141595EC0 -> ".\\data\\db\\C_Leve"
    append "l.ini" -> current C_Level.ini
    141236F30(GameData+80, path) binds callback 1412356D0
    141234D70 reads source rows and builds byte-key map
GameData vslot704 -> 1411DBD40(level_byte):
    query map at GameData+136 == LevelQuery+56
    matched node -> stored row pointer at node+40
    no match -> default pointer at GameData+152
```

加载call位于 `0x1411D829C` / RVA `0x011D829C`；vptr写入位于
`0x1411AA3EA` / RVA `0x011AA3EA`。`game-data-query-level-r2.json`通过代码xref确认真正vptr
为`0x1415952E8`，slot704的目标为`0x1411DBD40` / RVA `0x011DBD40`。
早期有界反向扫描的`game-data-query-level.json`只得到table_start_candidate，偏了8字节，
不能用于slot确认；最终结论由constructor安装地址、实际target和same-map偏移闭合。
查询只接受等级byte，不传ClassMask、C_Class key或主武类型。默认指针是否为空另属边界，
C#读取缺行时明确拒绝，不复制原生默认指针行为或byte回绕。

当前reader `0x1412356D0` / RVA `0x012356D0`顺序消费源字段。
原键存byte并输出map键；列2经`141291B60`读入record+8的64位值；列3经整数reader存+16。
随后六次调用`1411E5680`各消费一列、向前推进流8字节并写一个DWORD；不足字段抛underflow。
这些流指针位置不等于原文、协议或C#对象布局。

| 原ordinal / SQL列 | 当前record偏移 | 精确read call VA / RVA | 当前业务输入 |
| --- | --- | --- | --- |
| 4 / field_004 | +20 / 0x14 | `141235739` / `01235739` | level base damage |
| 5 / field_005 | +24 / 0x18 | `141235745` / `01235745` | level base critical |
| 6 / field_006 | +28 / 0x1C | `141235751` / `01235751` | level base speed |
| 7 / field_007 | +32 / 0x20 | `14123575D` / `0123575D` | level base maxHP |
| 8 / field_008 | +36 / 0x24 | `141235769` / `01235769` | level base defence |
| 9 / field_009 | +40 / 0x28 | `141235775` / `01235775` | level base dodge |

精确汇编在`level-six-ui-proof.json`；reader头1..126行和加载汇编在`level-mapping.json`。
reader共861行，本轮仅有界读取头及前部，不宣称97列全部恢复。

## 已确认：六轴实际消费者与标签

复用同hash [B15真实EquipmentWnd/防御闪躲标签](player-combat-attributes-b15-20261009.md)、
[B19伤害/暴击/速度标签](player-offensive-attributes-b19-20261009.md)及
[初始HP/MaxHP字段](initial-character-profile.md)。本轮新读真实
`EquipmentWnd vslot288=0x140C7FE00` / RVA `0x00C7FE00`的case8..14，
再与上述已确认控件/中文原键及玩家源连接；不是只按六列次序或V15相同值命名。

| 真实面板case / 标签 | 本轮当前helper VA / RVA | 当前读取与资格 |
| --- | --- | --- |
| 8/9 / 两武器伤害 | `14053EEA0→140539BD0` / `0053EEA0→00539BD0` | mode3伤害预览使用Level+20，两个武器都复用同基础输入 |
| 10 / 暴击 | `140539F20` / `00539F20` | baseline读取Level+24，缺行回退PlayerData+24 |
| 11 / 速度 | `14053ACC0` / `0053ACC0` | baseline读取Level+28，缺行回退PlayerData+28；final preview `14053EEC0`也读+28 |
| 12 / HP（最大HP缓存） | `14053EB60` / `0053EB60` | preview读取Level+32，缺行回退已确认最大HP的PlayerData+32 |
| 13 / 防御 | `14053A390` / `0053A390` | baseline读取Level+36，缺行回退PlayerData+36 |
| 14 / 闪躲 | `14053A7A0` / `0053A7A0` | baseline读取Level+40，缺行回退PlayerData+40 |

各helper通过同一GameData slot704，使用PlayerData+12等级低byte取行。原列5/6即使全表数值相同，
也有独立reader偏移、独立helper及真实控件证据，语义不靠值匹配。六项均作为signed整数算术输入。
Critical/Speed/Defence/Dodge baseline还消费点数和参数；Damage/HP preview还消费装备、效果、
辅助数组和跨属性贡献。原值不能直接称为最终面板/服务器战斗输出，Speed也不是攻击时长。

`level-six-consumers.json`保留七个完整有界helper及xref；`level-six-ui-proof.json`保留panel1..180/287行、
damage wrapper、QueryLevel完整函数及精确汇编。搜索180处候选slot704 call、128函数只用于找入口，
不算全调用覆盖；大的`level-actual-consumers.json`被MCP截断后从同13336返回的`/output/`导出
保存为`level-actual-consumers-full.json`，再生成`level-consumers-summary.json`，未拿截断结果作完整证据。

## 已实现：统一只读来源和一级候选政策

`ClientCharacterGrowthCatalog.GetDefinition(level)`读取当前唯一规范库，核V.34、97列、资源hash
`9c7b02405e3eb335`和完整原文SHA；Catalog打开连接时仍校验dataset客户端及packageindex身份。
按原始client_id/client_key唯一取行，范围1..150，拒绝缺行、歧义、坏整数及无正最大HP。
输出不可变`CharacterLevelGrowthDefinition`，保留来源和当前consumer证据；没有C_Class查询或
按21职业复制资料，也没有另建CSV/JSON静态数据副本。

`ClientCandidateEquipmentBaselineCatalog`只消费level1来源：

```text
eligible = single ClassMask in 1..0x100000, excluding 4
           && Level==1 && Profile.Provenance==LocalFallbackUnverifiedClass
source = unique C_Level client_id1 original columns4..9
core = 58 / 4 / 4 / 351 / 25 / 8
secondary core = source.Attack
local policy: criticalDamage=150, hitRate=0, healing=100, unarmedInterval=10 tenths
```

采用这六项作为全部非class4一级角色的装备前核心，是技能/战斗主负责人选择的**本地候选政策**；
完整官服角色核心、职业差异、默认百分比和裸手间隔没有因此成为已确认。
class4保留既有观察及初始装备校准来源，不用同level1原值覆盖它，也不从已装备最终profile倒推裸核心。
[强化消费交接](../items/equipment-baseline-strengthening-consumption-20261010.md)负责六轴合成、首次HP初始化和metadata保存。

基线合同仍为`PlayerEquipmentAttributeBaseline`：ClassMask/Level、六轴装备前值、第二伤害核心、
暴伤/命中/治疗百分比、裸手间隔、接受的profile provenance、证据及local candidate标记。
Candidate另保留C_Level表名、client_id1、原4..9、精确source SHA。
本轮将cache的candidate来源校验从“任意64位hex”收紧为**相同当前source SHA**，并要求nonclass4、
level1和fallback provenance；独立显式noncandidate provider合同继续保留。
裸fallback没有metadata时仍不能创建攻防缓存。读取合法二级或150级资料不使角色获得候选cache资格。
首次fallbackHP1/1是否补成candidateHP由强化消费链在事务中执行；死亡、受伤和既有metadata不重复补满。

源码范围：

- `Domain/CharacterLevelGrowthDefinition.cs`与`Persistence/ClientData/ClientCharacterGrowthCatalog.cs`：新只读等级接口。
- `Persistence/ClientData/ClientCandidateEquipmentBaselineCatalog.cs`：既有provider改消费统一来源。
- `Domain/PlayerEquipmentAttributeBaseline.cs`：收紧candidate source/class/provenance资格。
- `Domain/CharacterInitialProfile.cs`：复用既有fallback provenance常量；原profile wire值不改。
- `PlayerCombatCacheSnapshot.cs` / `PlayerOffensiveCacheSnapshot.cs`：强化负责人已交接的metadata资格入口，本轮复用。
- `tests/Impact.Server.Tests/CharacterGrowthTests.cs`：本轮来源及资格边界定向检查。

## 定向验证与待实机

私有runner `work/tmp/character-growth-check/`，独立buildroot `work/build/character-growth/`。
生产代码及runner编译0警告/0错误，日志`work/logs/20261010/character-growth-build.log`。
直接执行生成DLL，`CharacterGrowthTests`和强化已交接的`EquipmentAttributeBaselineTests`两组PASS，
日志`work/logs/20261010/character-growth-short-r2.log`。其中canonical库存在并实际读取。
初次`dotnet run --no-build`未传递私有buildroot，启动路径错误，未执行测试；保留初始日志，
更正为执行私有输出DLL后成功。没有全量check/服务端测试或运行服务更新。
本次五个生产文件及新测试的定向whitespace检查PASS，日志
`work/logs/20261010/character-growth-source-format.log`和`character-growth-format-r2.log`。
首轮仅发现新测试的对象initializer换行，已修正；未借格式检查改其他负责人文件。

检查覆盖等级键与hash、source范围、JSON重开候选资格、不同但合法格式SHA拒绝、
候选重标class4拒绝、合法高等级源不扩cache资格、独立noncandidate契约兼容；关联装备组覆盖
21职业位、源核炮重建、pending效果门槛及基线/HP事务回滚和重开。
新的测试组登记交技能主负责人统一维护测试入口，避免同时修改共用Program。

### 2026-10-10 基础暴击伤害纠正

按用户本聊天直接指定，基础暴击伤害从100%改为150%。这是本地配置政策修正，
不将该数值写成新的官服抓包或IDA算法证据。`CharacterInitialProfile.BaseCriticalDamagePercent`
统一提供150，角色默认`DerivedField48`和非class4一级候选provider均复用；class4的装备前来源
由现有重建入口读取该默认值，因此21个职业一致。装备2043仍增加5个百分点，源核炮最终155%；
装备损坏/卸下回到150%，不改变治疗、命中、移动百分比或伤害公式中的100基数。

既有带100基线metadata的存档通过正常登录/装备属性重建刷新到150，随后事务仅写派生字段和
基线metadata，保留当前HP、货币及未知JSON字段。没有批量修改运行账号库或重置角色。
`InitialStatsPacketTests`更新默认暴伤的IEEE754编码为`0x43160000`，以及缺字段旧JSON的150默认断言；
显式保存的非默认暴伤仍按原值读取。

私有runner `work/tmp/character-growth-check/`、独立输出`work/build/character-growth-crit150/`：
编译0警告/0错误，`CharacterGrowthTests`、`InitialStatsPacketTests`及装备负责人更新的
`EquipmentAttributeBaselineTests`全部PASS。另在私有runner验证class4/候选旧metadata100→150、
死亡HP0和受伤HP125保持、持久化刷新及重开幂等、未知字段保留。
日志`work/logs/20261010/critical-damage150-build.log`、`critical-damage150-short.log`。
生产与测试定向whitespace、限定文件`git diff --check`通过，日志
`critical-damage150-source-format.log`和`critical-damage150-tests-format.log`。
未执行全量check或全量服务端测试。装备与技能各自更新消费断言；运行副本更新已向当前
“逆向总负责人”提出一条集成请求，运行更新前不能宣称在线服务已生效。

技能/战斗负责人随后确认：`PlayerTargetSkillSessionTests`三处默认断言已同步150/155/155，
独立构建0警告/0错误；源核炮普攻、装备、重连以及52333/52334独立和连续技能全部定向PASS，
进程exit0，日志`work/tmp/skill-critical-baseline-20261010/build.log`及`session.log`。
显式100合成输入和伤害百分比基数保留。按总负责人的集成窗口要求，本次角色默认值、
候选基线及对应测试源码冻结至运行更新完成；此处只记录收到的消费验证结果。

总负责人已确认本次统一运行更新完成并解除编辑冻结：新PID53828，固定运行DLL
`work/runtime/server/3d7f7346eaf54566947d509fa3f8442f/Impact.Server.dll`，SHA-256
`1ec699e76b0593491779da73f2b03c684c785dffa091b33ccfecd0e0c2f683d5`。
其同哈希只读探针确认21职业默认150、角色2装备投影155且HP保持/无pending；
现有保存105通过正常重登刷新，没有批量改库。总负责人反馈schema11备份及更新前后完整
业务摘要一致，四端口正常。集中回归初次公共入场旧100断言引发4组失败，修正公共Program
后定向复跑通过；本模块没有重复执行全量检查。集成记录见
[通用技能执行器集成](../combat/generic-skill-executor-integration-20261010.md)的
“后续运行更新：基础暴击伤害150%”。新面板及伤害实机表现仍待用户反馈。

### 任务RewardExp事务接口缺口（2026-10-10）

以下保留首次接口核查时的缺口。用户随后要求实现消费与升级，现已提供当前阈值/玩家字段映射、
事务消费者及明确高等级候选资格，见[后续实现](character-experience-growth-20261010.md)。
不能用本节的历史“尚无接口”描述后续源码，也不由源码完成推定网络/实机验收通过。

“研究 V15 任务接取与交付”请求提供`quest.reward-exp`消费者：正整数基础经验量，
执行器复用传入`SqliteConnection`/`SqliteTransaction`和characterId，不发送网络消息。
本模块核查当前源码及规范库后确认**尚无稳定经验提交接口可供接入**：
`CharacterProgressStore`只有profile创建/读取；`ClientCharacterGrowthCatalog`只输出等级六轴，
不提供经验阈值、经验奖励资格或升级提交。当前规范库C_Level原列2/3仍为unverified，
原4..9为confirmed；只读查询及完整dataset/source身份保存在
`work/exports/impact58_21b311448cd9/character-growth-20261010/quest-xp-interface-preflight.json`。

同hash[B07](../scene/biology-attributes-and-level.md)已记录普通生物槽360
`0x1403F2200`对key1048写数据+144的64位值，但该证据不能单独闭合玩家经验持久化、
经验条阈值及奖励/升级状态机。V15[成长参考](../../research/v15/v15-base-growth-reconstruction.md)可提供
GainExp/ChangeLevel流程候选，不以旧阈值向量、属性键或偏移替代当前映射。
高等级资料可查询，但当前候选缓存资格仍仅level1，不能只改Level就宣布升级后战斗可用。

任务模块继续保留缺消费者时整项任务接取前诊断拒绝；不登记吞掉经验或只累加未知字段的空消费者。
最小接入前置为当前玩家经验字段/同步路径、当前阈值列与等级键关系、跨阈值升级后的基础属性重建
及缓存资格；本轮接口核查未修改业务源码、规范库或运行库，也未进行新的IDA分析/运行更新。
此实质集成缺口直接反馈任务负责人及总负责人，由总负责人登记后续集成范围。

待验证：完整角色成长/点数/职业贡献、升级和经验通知、当前参数及特殊高等级分支、
源核炮及其他20族实机面板/伤害/受击/重登。C_Class的15行仍无当前职业属性映射证据；
本轮不得把它的ID4当ClassMask4或宣称全部字段恢复。运行副本更新与实机窗口由总负责人安排。

V15仅引用[基础成长业务参考](../../research/v15/v15-base-growth-reconstruction.md)：ZoneServer
SHA `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，base`0x400000`，
`QueryLevel@0xC243D0`、初始化调用`0xA143A5`、复制`0xA258F0`及升级调用`0xA05BB2`。
这些旧地址/布局没有进入本轮当前字段语义证明；当前六轴映射来自上述独立13336链。
