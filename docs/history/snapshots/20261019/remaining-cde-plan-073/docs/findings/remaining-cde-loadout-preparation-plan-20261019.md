# 余下C/D/E三队装备、饰品与源神准备计划（2026-10-19）

后续源码已按本只读计划接入[纯Catalog计划与分批准备](remaining-cde-loadout-plan-implementation-20261019.md)；以下保留当时缺入口/未准备的证据，不回填为已运行。新CLI与过滤尚待必要构建和集中执行。

本批只读核现有准备入口、当前规范表和不含密码的已存prepared原件，没有调用roster构造/LoadExisting，没有读凭据journal、访问业务PG、原生会话、构建、测试、部署或启停。C/D/E仍为4/4/3，不混入旧十职业。要求实际队内与队间配置有差异，不要求11个源神全局唯一；全部资格经公共Catalog，不加历史成功ID例外。

派生矩阵、源表身份、字段字典、原件hash、候选物品/奖励/源神原值与源码hash在`work/tmp/remaining-cde-loadout-readonly-plan.json`，静态读取脚本为`work/tmp/remaining-cde-loadout-readonly-plan.py`。矩阵只供审阅，不是运行时数据源，也不是已穿戴/已拥有证明。

## 实际已有路径

| 职责 | 当前真实入口 | 边界 |
| --- | --- | --- |
| 真实身份 | `FiveServiceLiveProtocolTests.RemainingPreparation.cs`动态21职业排除前10；`PersistentCombatRoster`及`work/runtime/remaining-professions-experts60.local.json` | journal保留原账号/角色；本批只从`work/logs/20261019/remaining-profession-preparation-001/prepared.json`读取公开身份，不读凭据文件 |
| 三队 | `FiveServiceLiveProtocolTests.RemainingTeams.cs:GetRemainingBossTeams` | 当前mask升序Chunk4，恰为C枪/炮/拳/弓、D刀/手里剑/弦/偶、E棍/球/核炮 |
| 实际准备 | `RemainingTeams.cs:PrepareRemainingProfessionLoadouts`→`TenProfessionLoadouts.cs:PrepareProfessionLoadouts`；Program `--prepare-remaining-profession-loadouts`；Task `server:remaining-professions:loadouts` | 此入口会LoadExisting认证PG和修改真实装备/源神，不能当纯资料预检运行。本批未执行 |
| 公共装备 | `PersistentCombatRoster.PrepareEquipment`→`ClientGmItemGrantCatalog/GmItemGrantStore`→`InventoryStore.EquipOwnedTemplates`→`ClientStrengtheningAttributeCatalog.Rebuild` | 正常发放单、原实例、公共移动/穿戴、完整属性图；PG操作由原Store/事务承接，无临时SQL造库存 |
| 公共源神 | `PersistentCombatRoster.PrepareEidolon`→公共发物、`EidolonStore.Acquire`、`SetTeam(slot0)` | 获取真实账号拥有并消耗钥匙；显式开发准备以GREATEST保留更高level，随后原编队。不是自然成长验收，不清其它拥有/槽位 |
| Boss | `RemainingTeams.cs:RemainingBossTeams`→共同`RunBossTeams`；Program `--live-remaining-boss-teams` | `HXSY_BOSS_TEAM=C/D/E`可限制实际队伍；期望人数4/4/3，源神从实际Owned/slot0反查，出生匹配准确owner/model/level/HP |
| 部分纯Catalog计划 | Program `--plan-ten-profession-boss-loadouts`→`FiveServiceLiveProtocolTests.BossPlanning.cs` | 确为只读Catalog，不构造roster；但还会扫描Boss且仅输出套装/发物/强化候选，不含源神或本11身份分派。本批没有运行这一广范围入口 |

没有找到覆盖C/D/E装备、饰品、源神全部内容的纯Catalog CLI。`--remaining-professions-sources`只管职业/专精/Road/资源图，不能替代该预检。`RemainingEquipmentTests.Run`仍使用旧index/SQLite业务夹具，不适用于本任务，也没有运行。

## 身份与可审阅静态候选

规范dataset仍为`18.0.1.58_21b311448cd9_idx_f6ca849d0efe_20261017`。C_EquipSet为24列/hash`798d74183d7095830306be5ec620f458bdf0bcac1e4ad0f5489c8d9061ab4df2`；C_Item为69列/hash`78eefdd70b8ee662358c1f1a0293469ff8d2993f028789526fa159b4f4c3255d`；C_Partner为137列/hash`f61900332c461dd0871d199da8dac43366638a8106dc1b92319479e5a36e2905`；C_PartnerGrow为61列/hash`95b5d3456ee91e0bf056a083da8dc7c6edcb21d700de112582d432251cee602c`。全部原source/layout/字段身份随JSON记录。

当前helper在70–85级、普通装备组、无职业限制及85级可用的组员中，按原组顺序选第一项；再按最低等级降序/套装ID选不同组。仅复现这一静态形状过滤，头身`[1,2]`有28套、腰手脚`[3,7,8]`有30套、背/项链/戒指`[4,9,10]`有31套。下表是未经CanGrantEquip、实际实例和全图投影的候选前缀；不能把本静态脚本称为执行了C# Catalog资格。

| 队 | 职业/角色/账号ID | 头身/腰手脚/饰品套装候选 | 主武器静态首项 | 源神原排序候选 |
| --- | --- | --- | --- | --- |
| C | 双枪2971/5539 | 304/305/241 | 17390 | 亚当2 |
| C | 火炮2972/5540 | 306/307/242 | 17391 | 夏娃3 |
| C | 拳刃2973/5541 | 308/309/312 | 17394 | 烛龙4 |
| C | 战弓2974/5542 | 310/311/313 | 17395 | 贝卡萨斯5 |
| D | 太刀2975/5543 | 369/370/314 | 17396 | 阿璃6 |
| D | 手里剑2976/5544 | 371/372/315 | 17399 | 千玉7 |
| D | 撼魂弦2977/5545 | 280/281/320 | 19913 | 阿基里斯103 |
| D | 幻龙偶2978/5546 | 282/283/321 | 21489 | 基加美修106 |
| E | 升龙棍2979/5547 | 284/285/329 | 36416 | 加百列109 |
| E | 星天球2980/5548 | 286/287/336 | 23074 | 希瓦112 |
| E | 源核炮2981/5549 | 292/293/337 | 110098 | 原排序113应龙不合格，继续公共过滤或合法循环 |

113的第三基础技能54069→Enchant54069含2004，而当前Factory无2004映射；完整GetCombatAppearance会拒绝它，不能把静态钥匙11167存在写成可实打。现helper本来就以CanUsePartner调用GetCombatAppearance后跳过，下一原排序114仅是待该公共门判定的候选。若只得到10个合法源神，第11个按原pool取模复用合法项也允许；在实际分派快照核同队及队间有不同搭配即可，不为11全唯一新增成功例外或借此缩小职业覆盖。

现helper取源神基础参考80级/1星，但实际已拥有的level/star不应降低；实际Boss读取Owned值重新调用GetCombatAppearance。当前六项成长按Partner对应星级六档位索引Grow80的十档列，矩阵记录每轴grade、column和值，不复用成长修复前出生HP。模型/基础技能向量仍保留各自候选字段边界；现行60–62基础技能取首项的熟练度策略没有因六轴确认升级为全部行为已确认。

前10行套装/饰品及源神曾在**旧**`work/logs/20261018/ten-profession-loadouts-001/prepared.json`完成实际准备，ID/当前原值可追溯；那是2958–2967等旧身份，不是2971–2981的新队验收。原成长修前数值、实际旧战斗与当前新角色拥有均不能互相替代。本批未发现默认`work/logs/20261019/remaining-profession-loadouts-*`完成原件，且没有fresh PG核查，因此只能说“新三队实际准备未被现有证据证明”，不能断言PG绝无人工准备。

## 最小预检及分批接线建议

现loadout入口只支持`HXSY_REMAINING_LOADOUT_EVIDENCE`输出目录，**没有**单队/单职业选择；Boss用的`HXSY_BOSS_TEAM`不会过滤准备。因此不能直接调用现入口并宣称只准备C队。最小源码建议是将现共同helper里的套装/武器/CanGrantEquip/CanUsePartner选择抽成一个纯函数，提供单独`--plan-remaining-profession-loadouts`包装，调用前后均不得构造roster/LoadExisting、打开BusinessRuntimeSettings或PG。它应输出所有候选拒绝原由、最终合法pool、明确多样性与11职业分派，不只吞异常跳过。

实际准备再复用同一plan函数，增加可选队/职业过滤；先对全部11行固定GlobalIndex与来源身份，再过滤操作对象，避免分批后每队从index0重算出相同装备。真实身份仍由原journal LoadExisting核，不能再PrepareAsync创建/领养身份。若执行时源身份、账号/角色或plan变更，保留差异诊断，不能悄悄换一套并覆盖上一批验收记录。本批只提出建议，没有改测试或Program/Task。

按职业最小回归完成后的顺序执行：

1. 纯Catalog预检：当前完整套装奖励图、每个物品发放/强化定义、每职业武器、完整源神成长/模型/动作/基础技能图；记录已知113缺口但由公共筛选决定是否跳过。不会因预检自动写业务数据。
2. C队4人实际准备，逐人等待正常释放；D队4人、E队3人随后独立批次复用相同规则。原Offline在准确角色行锁下核owner为空，并对当前epoch核真实cold/ReleaseOwner=Confirmed；不是仅核空owner或旧回执。装备/钥匙发放单各自提交，整套准备并非一个全账号原子事务，失败后的已提交物品/成长/部分prepared原件保留供原身份复跑，不删除收尾。
3. 每行保存实际inventory实例/slot、随机品质/词条、激活套装与奖励源、主武器全图、实际Owned/slot0及level/star；正常入场核装备属性、准确源神出生身份，并在自然缺血/受击/攻击条件下分别触发恢复/护盾/控制/套装事件。学习、静态投影、MaxHP变化与action不能替代实际治疗或伤害。
4. 同队协作与Boss沿现共同执行器逐队/逐Boss分批，三类机制各至少2轮，C/D/E合计至少18场；`HXSY_BOSS_TEAM`、`HXSY_BOSS_IDS`、`HXSY_BOSS_ROUNDS=2`及各批独立evidence/map-log足够控制战斗范围。未实现的准备过滤先补最小接线，再开始此阶段。

恢复能力不能只看职业3/4治疗选择：静态C队夏娃54006、D队阿璃54676均为3001正端点周期恢复；千玉141930为5次盾、破盾141931另有恢复图。它们仍需实际触发和准确归属。E队静态源神前缀不等于有团队治疗，现有职业自疗/治疗晶体、套装恢复及药水应各按原能力核，不混入旧职业补覆盖。候选305有受击12%周期恢复、293有攻击8%恢复+防御，说明不同搭配确有可观测机制，尚未对新身份实测。

BossSustain只读取真实bag中尚未过期且ClientItemUseCatalog完整合格的药水，并以原生UseItem、实际扣物和最终Confirmed库存闭合，不会自动发药；当前loadout helper也不准备药水。需要补量时用已有ClientGmItemGrantCatalog/GmItemGrantStore或现代GM Management→Game→Archive公共发放单，记录真实请求号和库存，不在战斗中补血或直接改数量。PrepareEquipment不能拿来发药并假装穿戴。InventoryStore的批量穿戴只从bag找未装备模板，故若旧同模板在仓库，helper“库存任处存在就不再发”的结果应定位并走正常移动，不能复制新物覆盖。

纯治疗源神继续由共同执行器记录准确恢复贡献，不能伪造伤害来满足独立贡献门。背景三NPC的45926公共链故障仍使整场景稳定性未通过，见[只读审计与公共方案](npc-generated-kind6-effect-clock-45926-20261019.md)；装备计划或后续职业局部成功不能消除该边界。
