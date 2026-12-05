# 冒险之路中央被动属性接入

2026-10-11。用户报告源核炮中央被动开启后，4级技能仍显示4级，火焰和冰雷目标增伤面板仍为0。

## 原因与统一入口

已确认：`ClientAdventureRoadEffectCatalog.Project` 遇到任一未映射宏，会保留整组中央效果为待处理。
中央有2033、2046、2180、2114、2210、2057，原实现因此连命中2091也没有提交。
本批按宏族补充映射，继续使用 `IPlayerAttributeContributionSink.ApplyBatch`（由
`PlayerAttributeFactory` 实现）。来源仍为 `Passive/adventure-road/<职业掩码>/<格位>`，
提交完整当前贡献；重复通知不叠加，重置仅撤销手动节点，中央保留。

本批被动按来源汇总到不可变 `PlayerBattleAttributeSnapshot`，战斗只选择已编译通道；
技能附加等级、技能组效果替换也在此快照中，不另建持久化加成表。
基础技能等级仍等于人物等级，客户端S61419发布有效等级；人物4级＋被动3级显示7级。
成长出口先发基础等级后再恢复有效等级，避免同值缓存漏发造成覆盖。进场、学习、重置、
成长和换职业同步完整条件面板；零值也发布以清理旧贡献。

本批完成时统一的是工厂与快照出口，装备/等级仍先重建固定核心。
2026-10-11 后续已迁移为完整独立来源，与 Buff 和冒险之路共用批量替换逻辑；
当前入口以[装备与等级统一属性生产](../combat/unified-attribute-producers-20261011.md)为准。

## 当前Impact证据

样本 `game.bin` SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，base `0x140000000`。
资源索引：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
本批通过MCP13336检查并读取，未绕过MCP。

规范库 `work/runtime/sqlite/impact_client_18_0_1_58.db`：

| 资料 | SHA-256 | 用途 |
| --- | --- | --- |
| C_AdventureRoad.ini | `24860021e2db17080c5f3bd6f1cae0ae377dadf8ff7b229846eca6feaaa212af` | 21职业与格位定义 |
| C_Enchant.ini | `a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4` | 当前宏及六个十进制参数 |
| C_Spell.ini | `aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04` | 技能武器掩码及组标识 |
| C_Parameter.ini | `d9dbcb6ee6a39fc888d191c113b9da02a8942288fa6af455abf2ef84ef8fd831` | 439/440当前值均300 |

源核炮中央格40依赖52360、120700、62343。仅用于核对，无单个ID成功例外。

| 宏族 | 当前映射 |
| --- | --- |
| 2091 | 命中＋5，复用基础属性重建，最终核心消费一次 |
| 2033 | 物理／技能通道分别保留；参数3为类别，0全体、2头目；当前两种各＋5 |
| 2046 | 六参数依次风、火、雷、冰、光、暗目标；火与冰各＋25，独立于技能元素 |
| 2180 | 平坦穿透点数100，原样保留；不能转换成100%总增伤 |
| 2114 | 三对武器选择器／等级；1–21映射职业位，负加成同样可表达 |
| 2210 | 三对技能组／效果ID，按来源替换；不是冒险之路格位替换S3893 |
| 2057 | 全零参数的速度转普攻时钟标记，复用现有速度与攻击时钟消费者 |

已确认当前客户端消费者：

- S57191 `0x140415A50` 更新自身属性；键1078通用伤害、1082头目伤害，1096火目标、1098冰目标、1112穿透。
  1095–1100目标元素与1101–1107技能元素是不同数组，不混用。
- S61419 `0x140439570` 写SelfData+3808技能映射的value WORD+28，再刷新SkillMainWnd。
  `0x1407E14F0` 技能面板使用该值，加全局、组kind14、技能kind0修正，经WORD窄化和有符号下限。
- C_Spell解析 `0x1411EC750`，`0x1411EE582`读取当前字段，`0x1411EE587`写WORD+616。
  `0x1407E1835`使用定义word308作为技能组键。原始第75列确认命名为 `spell_group_key_raw`，
  同批更新导入证据、语义迁移和Catalog注释；原始序号和归档字节保留。

原始MCP输出：`work/exports/18.0.1.58_21b311448cd9/road-center-20261011/`，
包括 `skill-values-consumer09.json`、`skill-panel-level09.json`、`skill-group-parser10.json`。

## V15算法参考与候选适配

独立样本 `ZoneServer` SHA-256：
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，base `0x400000`。
仅通过13338检查和查询。以下地址及结构仅为V15证据，不充当Impact协议或字段布局证据。

| 函数 | VA | 已读取逻辑 |
| --- | --- | --- |
| CEC_AttrDamageRate.Execute | `0xACF120` | 有符号WORD伤害率，伤害种类与目标类别独立 |
| ILifeEntity.OnEnhanceDamage | `0xA34BB0` | 类别WORD转float后加全体率，上限取P439；最终单精度倍率、lroundf、下限0 |
| CBiology.GetHurt | `0x9441F0`，调用`0x945009` | 普通／技能及暴击伤害算出后再调用OnEnhanceDamage |
| CalculatePhysicalAttributeDamage | `0x982760` | 目标元素率在保底／暴击前应用；没有技能P440上限，乘积保持int32语义 |
| CalculateMagicAttributeSkillDamage | `0x985E60` | 目标元素率独立于技能元素；P440仅限制该目标元素率 |
| WeaponSpellGroup.Init/Execute | `0xB32F40` / `0xB333B0` | 武器mask匹配后增减技能等级并通知客户端 |
| AttrSpellGroupChangeEffectID.Execute | `0xADB0E0` | 按技能组替换效果ID，不是冒险格位 |
| CalcutePenetrateNToughness | `0x989570` | 穿透与韧性差影响伤害，倍率不超过1 |

候选C#采用上述阶段；当前P439/P440从规范Catalog读取并随来源编译进快照。
新增取整测试：伤害11→目标元素14→暴击21→通用5%为22；若提前乘通用增伤则错误得到23。
来源撤销不修改已经捕获的旧快照；公共战斗入口不重建来源。

明确候选及缺口：Impact源核炮2114的选择器为0，而V15只接受1–18。
当前按被动来源的主职业mask绑定0选择器（仅Passive且有单一合法mask），依据当前资源与用户技能说明；
其它非Passive空选择器拒绝。2057复用既有速度时钟为本地候选，尚未声称还原官方独立转换公式。
穿透目前保留点数并准入现有普通生物零韧性分支；非零韧性／PVP换算尚未接通，不能据面板100声称已完成。
2210的替换元数据已接入释放入口，但替换后的效果仍必须通过通用效果宏资格，未知宏不会自动成功。
其它职业、手动节点或宏的未知选择器仍返回可定位缺口；本批不宣称上百种属性全部接通。

## 验证与交付

`server:adventure-road:check`扩展为16组本模块及直接受影响链路。
定向覆盖原生属性／有效等级发包、基础等级保留、来源幂等和撤销、重登、升级、重置保留中央、
两个当前源核炮四连击与同连接普攻、条件伤害阶段、快照及语义列原子迁移。
编译、最终定向检查、迁移、修改文件reuse及运行更新结果见本文后续记录。

### 最终记录（13:18）

- 16组定向全部通过，编译0警告／0错误：`work/logs/20261011/road-center-final-check02.log`。
- 修改的20个服务端文件reuse与规范库字典检查通过：`road-center-reuse-database.log`。
- 原始第75列物理迁移1列；18135行的客户端键、来源行及字段值摘要完全一致，原始BLOB SHA保持一致：
  `road-center-semantic-migration.log`、`road-center-semantic-verify.log`。
  迁移后语义列与中央宏定向再次通过：`road-center-post-migration.log`。
- 测试项目的一处在途任务召唤夹具用了不存在的成长构造器；改用现有公共CharacterExperienceStore和装备适配器，
  仅修复编译，不改变任务实现，不新增该模块全量测试。
- 备份：`work/runtime/sqlite/road-center-backup-20261011/`，包括静态库、业务库和字段摘要。
- 核对旧服务PID18360命令行、私有DLL哈希及GM PID38136创建时间后停止并等待退出。
  新服务PID19612，私有目录 `work/runtime/server/b67f039d76ac4153bf0acc238ae07d06/`；
  DLL SHA `284C86AFF9E24345BB3342E0111D77613F091538E28970B38A11ECCA6BF109B7`。
  GM PID28408，目录 `work/runtime/gm/0b6bea37b2b94608bf3c645bd30a5d20/`。
  6545–6548及6580由上述进程监听，6545/health返回ready，GM status connected=true。
  未以HTTP健康代替游戏客户端视觉验收；角色重登后复测有效技能等级和条件面板。
