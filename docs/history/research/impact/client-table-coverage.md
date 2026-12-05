# 客户端资料提取与入库缺口

当前状态更新：本页保留盘点时的缺口记录；随后所有列出的 180 份游戏资料、11 份表现配置和
975 个关联场景已完成提取与入库，规范数据库为 `impact_client_18_0_1_58.db`。
完整结果见 [全量资料入库](client-reference-full-import.md)。下文“未入库”等状态均为当时盘点状态。

日期：2026-10-08。范围：Aura Kingdom Impact / 源神启动 18.0.1.58。
状态：下列资源位置、资源头、解压内容、已有导出和数据库来源已核实；未恢复的表名与未解析的字段含义仍待验证。

## 已确认：盘点范围与数量

本轮核实 **180 份主要游戏资料资源**：42 份已入库、5 份已提取但未入库、133 份尚未正式导出或入库。
133 份中 113 份已经确认文件名，20 份仅确认资源哈希、容器和表状内容，文件名仍待恢复。
另核实 11 份模型、动画、表现等配置，均未入库。`lic1.ini` 为授权文本，排除在数据表统计之外。

180 包含 C_ 前四字符分组命中的 131 份当前索引资源，以及中文更新清单的 49 份翻译资源。
本轮按当前客户端 .58 IDA MCP 中的路径、现有名称线索与索引逐一确认；不是对全部客户端哈希资源的完整命名承诺。
未命名资源只能按哈希引用，不能据容器前缀补造业务表名。空表资源也保留在清单中，存在不代表当前玩法开放。

本轮仅在内存中解压探查缺失资源，报告中的“未正式导出”指尚无绑定同版本、同源哈希的持久化原表导出；
未将探查得到的临时内容计作已完成入库。当前资料库仍为 42 张实体表、226,812 条记录。

## 来源与验证

- game.bin SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- packageindex SHA-256：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- 资料库：`work/runtime/sqlite/client-data.18.0.1.58_21b311448cd9.db`。
- 资料库 SHA-256：`197975dc995e6fb08f02e5c6909e195544f06a360533ad221c0b2c752e37e878`。
- 参考快照：`work/samples/18.0.1.58_21b311448cd9_skills-20261008/`，保持不变。
- 原始报告：`work/exports/18.0.1.58_21b311448cd9/table-coverage-20261008/coverage.json`、`coverage.tsv`。
- 辅助复核脚本：`work/tmp/client-table-coverage-20261008.py`。

开始 IDA 阶段前 `uv run --frozen task ida:check` 成功，全部新 IDA 读取通过 `http://127.0.0.1:13336/mcp`。
模块 `game.bin`，基址 `0x140000000`；MCP 检查输入完整 SHA-256 与上述 .58 样本一致。
读取 `.rdata`（本样本起始 VA `0x141440CD0`）中的明文路径和取反路径前缀，每条字符串的 VA 随原始报告保存。
取反前缀示例 `0x141595E20`（RVA `0x01595E20`）为 C_Drop 前缀；完整文件身份仍须当前索引与实际资源验证。
原始 MCP 证据为 `ida-table-name-strings.json`、`ida-table-name-evidence.json`；这些地址只适用于此 .58 样本。

当前安装目录的 game.bin/packageindex 在探查前后均与快照哈希一致；读取的 98 个容器逐个保存哈希，并在结束后重算确认未变。
每份资源核对 64 位资源哈希、实际头位置、zlib EOF、解压长度及内置 Adler-32；客户端自定义 checksum 算法尚未验证。
已提取状态要求导出 summary 同时绑定两个期望哈希，原表文件哈希与 summary、当前资源一致。
已入库状态通过只读 SQLite source_tables 核对源文件 SHA-256，全部 42 份来源匹配。

## 已提取但未入库：5 份

| 原表 | 源列数 | 记录数 | 内容分类（按文件名） |
| --- | ---: | ---: | --- |
| `C_Ability.ini` | 91 | 3,104 | 能力配置 |
| `C_Class.ini` | 54 | 15 | 职业配置 |
| `C_Level.ini` | 97 | 150 | 等级配置 |
| `C_Panel.ini` | 7 | 329 | 面板资源 |
| `C_Parameter.ini` | 3 | 976 | 全局参数 |

其中 C_Panel 的既有 HUD 证据见 [面板资源缺项](../../implementation/combat/self-hud-panel-resource.md)。
职业/等级/能力表存在不代表其所有字段及服务端职业掩码已完整对应，沿用 [初始属性证据](../../implementation/character/initial-character-profile.md) 的待验证边界。

## 尚未正式导出或入库：已知文件名的 113 份

以下数量来自本轮实际内容。特殊键表的数量为原始记录组数，包含布局形特殊行的情况必须按消费者再核实。
分类仅根据文件名与格式，不等于已破解该玩法、字段含义或执行规则。

| 文件名 | 源列数 | 记录 / 原始组数 | 格式备注 |
| --- | ---: | ---: | --- |
| `C_Achievement.ini` | 38 | 10,524 | 竖线表 |
| `C_Activity.ini` | 15 | 0 | 竖线表 |
| `C_AdventureRoad.ini` | 11 | 189 | 竖线表 |
| `C_Ai.ini` | 48 | 5,119 | 竖线表 |
| `C_Card.ini` | 32 | 908 | 竖线表 |
| `C_CardEnchant.ini` | 57 | 2,145 | 竖线表 |
| `C_CardFight.ini` | 47 | 1,519 | 竖线表 |
| `C_CardGrow.ini` | 41 | 150 | 竖线表 |
| `C_CardPVPFight.ini` | 29 | 6 | 竖线表 |
| `C_CardSpell.ini` | 41 | 956 | 竖线表 |
| `C_CardSpellFormula.ini` | 5 | 150 | 竖线表 |
| `C_CharColor.ini` | 5 | 84 | 竖线表 |
| `C_Collection.ini` | 7 | 9,160 | 竖线表 |
| `C_CollectScore.ini` | 11 | 504 | 竖线表 |
| `C_Combine.ini` | 30 | 5,470 | 竖线表 |
| `C_CoupleEvent.ini` | 14 | 139 | 竖线表 |
| `C_CoupleTitle.ini` | 8 | 10 | 竖线表 |
| `C_CustomEquip.ini` | 11 | 48 | 竖线表 |
| `C_CutScene.ini` | 12 | 107 | 竖线表 |
| `C_DiagramGroup.ini` | 19 | 2 | 竖线表 |
| `C_DiagramNode.ini` | 15 | 12 | 竖线表 |
| `C_Dialogue.ini` | 2 | 46,273 | 竖线表 |
| `C_Divination.ini` | 13 | 36 | 竖线表 |
| `C_DropItem.ini` | 149 | 10,370 | 竖线表 |
| `C_DyeingItems.ini` | 26 | 927 | 竖线表 |
| `C_ElfMemory.ini` | 25 | 665 | 竖线表 |
| `C_Emoji.ini` | 7 | 60 | 竖线表 |
| `C_EquipmentLevel.ini` | 41 | 200 | 竖线表 |
| `C_EquipSet.ini` | 24 | 591 | 竖线表 |
| `C_EventPost.ini` | 16 | 55 | 竖线表 |
| `C_Exchange.ini` | 36 | 3,964 | 竖线表 |
| `C_FamilyGame.ini` | 25 | 3 | 竖线表 |
| `C_FashionCloset.ini` | 9 | 6 | 竖线表 |
| `C_FateTower.ini` | 17 | 24 | 竖线表 |
| `C_FateTowerAbility.ini` | 14 | 827 | 竖线表 |
| `C_Festival.ini` | 33 | 318 | 竖线表 |
| `C_Fight.ini` | 34 | 62 | 竖线表 |
| `C_FightAddon.ini` | 7 | 63 | 竖线表 |
| `C_FightBalance.ini` | 30 | 21 | 竖线表 |
| `C_Furniture.ini` | 13 | 1,026 | 竖线表 |
| `C_FurnitureDisplay.ini` | 21 | 269 | 竖线表 |
| `C_Goods.ini` | 88 | 427 | 竖线表 |
| `C_GrowEquip.ini` | 16 | 3,116 | 竖线表 |
| `C_ItemCombo.ini` | 26 | 6,638 | 竖线表 |
| `C_ItemMall.ini` | 69 | 14,509 | 竖线表 |
| `C_ItemMallEnchant.ini` | 63 | 4,025 | 竖线表 |
| `C_LifePlan.ini` | 10 | 31 | 竖线表 |
| `C_Mask.ini` | 14 | 36 | 逗号表，需专用解析 |
| `C_MoneyTransfer.ini` | 4 | 1 | 竖线表 |
| `C_MonsterStep.ini` | 4 | 560 | 特殊键 / 重复键，需调整结构 |
| `C_NewbieBenefit.ini` | 15 | 24 | 竖线表 |
| `C_Produce.ini` | 28 | 694 | 竖线表 |
| `C_ProduceRank.ini` | 12 | 185 | 竖线表 |
| `C_PvP.ini` | 9 | 7 | 竖线表 |
| `C_Questions.ini` | 12 | 756 | 竖线表 |
| `C_Ranch.ini` | 52 | 81 | 竖线表 |
| `C_RankAward.ini` | 66 | 63 | 竖线表 |
| `C_RecommendActivity.ini` | 17 | 107 | 竖线表 |
| `C_RentObject.ini` | 12 | 28 | 竖线表 |
| `C_Reward.ini` | 65 | 25 | 竖线表 |
| `C_RideStep.ini` | 6 | 602 | 特殊键 / 重复键，需调整结构 |
| `C_Schedule.ini` | 6 | 72 | 竖线表 |
| `C_SeasonPass.ini` | 16 | 1 | 竖线表 |
| `C_SeasonPassLv.ini` | 6 | 20 | 竖线表 |
| `C_SeasonPassMission.ini` | 16 | 58 | 竖线表 |
| `C_SpellFormula.ini` | 22 | 180 | 竖线表 |
| `C_StateDependence.ini` | 21 | 27 | 特殊键 / 重复键，需调整结构 |
| `C_Stationary.ini` | 18 | 4 | 竖线表 |
| `C_Store.ini` | 123 | 515 | 竖线表 |
| `C_StrengthEnchant.ini` | 16 | 4,231 | 竖线表 |
| `C_SysSetup.ini` | 3 | 1 | 竖线表 |
| `C_TextIndex.ini` | 3 | 50,554 | 竖线表 |
| `C_TextLimit.ini` | 3 | 452 | 竖线表 |
| `C_Title.ini` | 18 | 6,637 | 竖线表 |
| `C_ToxicCircle.ini` | 6 | 8 | 竖线表 |
| `C_TreasureIndex.ini` | 22 | 6,093 | 竖线表 |
| `C_WeaponExpert.ini` | 18 | 66 | 竖线表 |
| `C_WeaponSkill.ini` | 45 | 21 | 竖线表 |
| `C_WorldBossIns.ini` | 16 | 2 | 竖线表 |
| `T_Achievement_cn.ini` | 6 | 10,596 | 竖线表 |
| `T_Card_cn.ini` | 3 | 913 | 竖线表 |
| `T_CardEnchant_cn.ini` | 5 | 2,152 | 竖线表 |
| `T_CardFight_cn.ini` | 2 | 1,519 | 竖线表 |
| `T_CardPVPFight_cn.ini` | 2 | 6 | 竖线表 |
| `T_CardSpell_cn.ini` | 4 | 960 | 竖线表 |
| `T_Combine_cn.ini` | 2 | 5,023 | 竖线表 |
| `T_CoupleEvent_cn.ini` | 4 | 139 | 竖线表 |
| `T_CoupleTitle_cn.ini` | 4 | 10 | 竖线表 |
| `T_CutScene_cn.ini` | 4 | 107 | 竖线表 |
| `T_DiagramGroup_cn.ini` | 2 | 2 | 竖线表 |
| `T_DiagramNode_cn.ini` | 3 | 12 | 竖线表 |
| `T_Dialogue_cn.ini` | 2 | 45,486 | 竖线表 |
| `T_Divination_cn.ini` | 2 | 0 | 竖线表 |
| `T_ElfMemory_cn.ini` | 4 | 775 | 竖线表 |
| `T_Emoji_cn.ini` | 2 | 60 | 竖线表 |
| `T_Enchant_cn.ini` | 6 | 67,286 | 特殊键 / 重复键，需调整结构 |
| `T_EquipSet_cn.ini` | 2 | 592 | 竖线表 |
| `T_FateTowerAbility_cn.ini` | 2 | 1,688 | 竖线表 |
| `T_Festival_cn.ini` | 2 | 316 | 竖线表 |
| `T_Fight_cn.ini` | 2 | 71 | 竖线表 |
| `T_ItemCombo_cn.ini` | 2 | 9,647 | 竖线表 |
| `T_ItemMall_cn.ini` | 3 | 15,470 | 竖线表 |
| `T_ItemMallEnchant_cn.ini` | 6 | 4,207 | 竖线表 |
| `T_LifePlan_cn.ini` | 3 | 31 | 竖线表 |
| `T_Panel_cn.ini` | 3 | 358 | 竖线表 |
| `T_ProduceRank_cn.ini` | 2 | 185 | 竖线表 |
| `T_Questions_cn.ini` | 4 | 756 | 竖线表 |
| `T_Ranch_cn.ini` | 2 | 81 | 竖线表 |
| `T_RecommendActivity_cn.ini` | 5 | 107 | 竖线表 |
| `T_Spell_cn.ini` | 6 | 17,948 | 竖线表 |
| `T_TextIndex_cn.ini` | 2 | 50,748 | 竖线表 |
| `T_Title_cn.ini` | 5 | 6,639 | 竖线表 |
| `T_TreasureIndex_cn.ini` | 3 | 6,859 | 竖线表 |

## 已确认：不能直接套用现有主键/格式的资源

- `T_Spell_cn.ini`：6 列、17,948 条，普通技能中文资料尚未入库。
- `T_Enchant_cn.ini`：6 列、67,286 个原始数据组。ID `146983` 出现两次，六个字段完全相同；原记录均保留在源资源中。
  当前导入器要求 uint32 ID 唯一，会拒绝此表；不能未经消费规则验证直接丢弃重复行。
- `C_MonsterStep.ini`：4 列、560 组，使用 `M001` 等字符串键；`C_RideStep.ini`：6 列、602 组，使用 `R001` 等字符串键。
- `C_StateDependence.ini`：21 列、27 个原始组，其中首键 `-1` 为设置形记录，不能用现有 uint32 规则原样导入。
- `C_Mask.ini`：逗号格式，14 列、36 组；未知哈希 `f416ff5f7f3da8da`：逗号格式，9 列、280 组，首列可重复。
  未知表中同一首列包含不同第二列；复合键与列含义需要继续验证。

## 表名未恢复：20 份

这些资源的内容和哈希已经验证。列数与原始组数用于后续定位，不推定业务语义。

| 资源哈希 | 容器 | 源列数 | 记录 / 原始组数 |
| --- | --- | ---: | ---: |
| `03531618d12fc4c1` | `nfs/9/9f690d2c` | 93 | 1 |
| `2454711f0f4984cd` | `nfs/a/a8691b1b` | 22 | 100 |
| `2d41ca195a1dba09` | `nfs/9/9e690bd1` | 24 | 0 |
| `30c4720167adb011` | `nfs/8/8e68f2ef` | 22 | 100 |
| `3f0e0de64433b78f` | `nfs/9/9f690d2f` | 5 | 6 |
| `58b00f7da3c2d299` | `nfs/a/a2691195` | 11 | 19 |
| `7c2cd7209676cd2e` | `nfs/a/a2691195` | 22 | 100 |
| `8aab4dfc7e3eebc9` | `nfs/a/ad69232c` | 22 | 100 |
| `8b65a3dc500eec92` | `nfs/a/a2691193` | 10 | 81 |
| `8c5a2731f293c029` | `nfs/9/9f690d2c` | 44 | 1 |
| `baf0df29e528ece2` | `nfs/9/9f690d2f` | 7 | 6 |
| `bb123ec49d7c0cdd` | `nfs/a/a56916c0` | 13 | 0 |
| `c32606bfa79cb429` | `nfs/9/9368fa3e` | 22 | 100 |
| `d29050885ea19c7c` | `nfs/8/8e68f2e5` | 34 | 0 |
| `e8db369f3a6a9400` | `nfs/a/aa691efb` | 6 | 1,338 |
| `e968068a30275e0b` | `nfs/9/9068f5c7` | 16 | 2 |
| `eb20b1536994cfd6` | `nfs/9/9368fa36` | 22 | 100 |
| `ed8e9a39d1cc4949` | `nfs/8/8e68f2e1` | 4 | 1 |
| `f416ff5f7f3da8da` | `nfs/a/ac6921d5` | 9 | 280 |
| `f93d00368dff2ec2` | `nfs/8/8e68f2ef` | 4 | 484 |

## 表现与模型配置：11 份

这些不是现有 uint32/竖线资料表，后续应按各自格式解析；多数使用 INI 区段、DB0 等键或模型字符串。

`4PHouse.ini`, `BiologyList.ini`, `BoundInfo.ini`, `color.ini`, `Decorate.ini`, `dynEffect.ini`, `effect.ini`, `Equip.ini`, `Motion.ini`, `RideList.ini`, `Weapon.ini`。

## 场景缺口

地图节点已有 989 条，关联 975 个不同场景键；地图总表入库不等于场景配置已经入库。
当前绑定 .58 哈希并核对原文件 SHA-256 的场景导出为 S001、S002、S003、S101、S201，共 5 份。
其余 970 个关联场景尚未正式导出；当前资料库没有场景/出生点实体表，975 个场景配置均未入库。
已完成的地图—生物关联分析见 [场景与地图资料](client-world-data.md)。
出生区、复活区、传送区域、生物布置、巡逻、事件等区段的字段确认与关系化导入仍需分别处理。

## 后续优先级（建议）

1. 先补 5 张已有导出表，以及普通技能/效果中文资料，解决基础查询缺项。
2. 再处理 C_DropItem、C_Store、C_Goods、C_ItemMall 等掉落和商店资料；表存在不代表官服商品目录或掉落规则已经复刻。
3. 接着补配方、强化、套装、成就等独立资料表，以及有实际场景验证的布置/传送数据。
4. 对重复键、字符串键、逗号格式和未命名资源分别建立解析/主键规则；所有资料仍归入同版本固定资料库。
