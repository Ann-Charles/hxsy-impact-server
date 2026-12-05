# 待识别RMI业务归类：第四轮（2026-10-16）

## 范围与结果

仅做RMI汇总，以第三轮结束时的566项待识别为起点。本轮沿当前Impact的请求发送链、通知消费者及真实窗口全局变量引用补归74项（24个C→S请求、50个S→C通知）。不修改业务源码、codec、语义注解、接入/实机标记或业务链。

| 统计口径 | 数量 |
| --- | ---: |
| 本轮起始待识别 | 566 |
| 本轮新确认模块归属 | 74 |
| 同期邮件负责人另外补归 | 4 |
| 当前累计已分类 | 652 |
| 当前剩余待识别 | 488 |
| 当前总登记 | 1140 |

同期邮件元数据新增Zone:75/C205、Zone:79/C38384、Zone:324/C26480、Zone:325/C38864，另更新已有邮件条目的名称和依据；本轮保留合并前读到的最新内容，不把这些更新计入本轮74项。统计为574+74+4=652，566−74−4=488。工作台现有656条显式元数据，其中4条仍为unknown；不能把656当作已分类量。

前序[第一轮40项](rmi-classification-20261016.md)、[第二轮215项](rmi-classification-20261016-b2.md)、[第三轮142项](rmi-classification-20261016-b3.md)与原965项快照保留，不覆盖历史统计。业务归类和成功接入、待实机、实机通过是独立维度，本批不升级任何处理状态。

## 本轮按业务模块

| 模块 | 新归类 |
| --- | ---: |
| 公会 | 14 |
| 房屋与庄园 | 10 |
| 强化与加工 | 9 |
| 商店与商城 | 8 |
| 源神 | 8 |
| 聊天与社交 | 6 |
| 宠物扩展 | 3 |
| 收藏 | 3 |
| 组队与招募 | 2 |
| 货币兑换与转移 | 2 |
| 物品使用 | 1 |
| 场景与初始化 | 1 |
| 引导与演出 | 1 |
| 任务 | 1 |
| 签到与运营活动 | 1 |
| 坐骑与共乘 | 1 |
| 角色与属性 | 1 |
| 战场与竞技 | 1 |
| 战斗与目标 | 1 |

## 样本与证据方法

- 当前Impact 18.0.1.58，实际模块game.bin，输入`F:\AI\hxsy\work\database\gamebin\game.bin`；ImageBase `0x140000000`。
- SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。本轮开始重新执行`uv run --frozen task ida:check`并核对`http://192.168.1.9:13336/mcp`实际identity，预检和查询使用同一端点。地址均为该样本VA，RVA=VA−ImageBase。
- 本轮原件位于`work/exports/18.0.1.58_21b311448cd9/rmi-classification-20261016-b4/`。identity、窗口初始化、真实函数数据引用、reviewed-plan与merge-baseline分别保存。较大原件仅按MCP明确提供的/output链接取回；不直接读取或修改IDB。
- 复用第二轮完整消费者、第三轮完整返回的工厂/接口/发送器/调用者函数。第三轮曾有祖先批量反编译60秒超时，其异常留在旧报告；本轮重新预检后用小批查询，新增查询未出现同类超时。不会把旧批次未返回的路径当作证据。
- 本轮核232个窗口名全局初始化，并读取2317个候选函数的实际数据引用。只采纳指令确实引用该全局地址的关系；反编译中的同名局部变量不算窗口身份证据。字面量明确的频道文本/可见演员分支另按完整消费者代码确认。
- 请求须从当前通道/ordinal/factory连接到消息vtable、ID getter与id_global，再到实际含网络入队的调用路径及窗口。通知须从dispatch连接到实际桥对象vtable/slot及consumer；同一slot不能跨桥对象混用。桥对象安装/构造证据沿用第二轮同哈希原件。
- 本轮未查V15。模块名来自当前Impact消费者和调用链；不按相同消息号、注册邻接、V15名称或窗口符号的英文别名推断当前协议。确认模块不等于确认字段、操作枚举、费用、奖励、成功回执或实机。

## 新闭合的边界与仍待核项

- AbilityReplaceWnd原先仅有HolyCrystalAbilityReplace控件线索。本轮真实全局身份加上0x140B6AC90中的公共库存槽位解析0x1404B2970、物品查询0x1404B2470，以及0x140B6C210的SlotType/BagSlotItem/InventoryWndV2调用，闭合到物品加工职责。因此Zone:332、333、397及相关4条通知归强化与加工；不宣称操作120或所有模式已读清。Zone:350仍有多系统共用入口，保持待识别。
- 符号ShopWnd_3的真实初始化字符串是StrengthenGroup_EquipEvoWnd，Zone:791按装备进化及库存更新归加工，不按符号别名当作NPC商店。NormalCultivationWnd虽有窗口身份，其具体养成对象仍不明确，保持待识别。
- 公会图谱/副本、房屋宝藏/回访、源神扩展、福袋暂存袋等共用窗口只确认模块和已追分支，不强行命名单一结果。
- World:68归共享社交成员状态；商店/公会等界面也消费，不限定为公会消息或金币变更。Zone:467有NPC/签到等特定索引分支，Zone:721有连接计时分支，均以已核频道文本主链归社交，不声称整个消息专用于这些附带分支。
- 大型共用菜单、输入分派器、缓存广播，KnightContract、Dormitory及StarScore等对象语义未闭合的窗口，仍保留待识别；C15597不沿用旧武器专精初始化候选。纯空处理函数不认作心跳或成功实现。

## 逐项归类

| 注册身份 / 当前消息 | 模块 | 显示名 | 当前证据与调用路径（VA） |
| --- | --- | --- | --- |
| World:35 / C9892 | 聊天与社交 | 个人名片关联的社交请求（操作待核） | 当前Impact 18.0.1.58同哈希MCP；factory 0x141181840；vtable 0x1414c1c10；ID getter 0x1403802c8 → 0x14174c760；调用路径 0x140dc43a0 → 0x140dc7e80 → 0x140dc19b0 → 0x14038e6f0（含实际网络入队）；实际全局引用/初始化：0x141f4d7a0 ← 0x1401dd9e0 (PersonalCardViewWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| World:49 / C27414 | 商店与商城 | 天空福袋暂存袋请求（操作待核） | 当前Impact 18.0.1.58同哈希MCP；factory 0x1411800e0；vtable 0x1414c2330；ID getter 0x14037ff08 → 0x14174c79c；调用路径 0x14072c0a0 → 0x14072f640 → 0x14039a7b0（含实际网络入队）；实际全局引用/初始化：0x141f4e5a0 ← 0x1401ddc80 (SkyFortuneBagStorageBag)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| World:68 / S484 | 聊天与社交 | 社交成员状态共用通知（字段待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x14119c4a0 → bridge 0x1414c6c78 +192 → consumer 0x14044eb40；实际全局引用/初始化：0x141f4d560 ← 0x1401dcba0 (FamilyMessageWnd)；同时更新AddressBook、Family、Whisper及商店等社交展示，不限定为公会消息或货币结果。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| World:124 / C34838 | 物品使用 | 福袋明细／自选福袋窗口共用请求（操作待核） | 当前Impact 18.0.1.58同哈希MCP；factory 0x141181290；vtable 0x1414c20d0；ID getter 0x1403801a8 → 0x14174c788；调用路径 0x140930f70 → 0x14038c090（含实际网络入队）；实际全局引用/初始化：0x141f4e1a0 ← 0x1401dd500 (LuckyBagDetailWnd)；LuckyBagDetailWnd与OptionalLuckyBagWnd各有直接调用，不当作普通商城购买。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:140 / C23984 | 公会 | 公会仓库／日志窗口请求（操作待核） | 当前Impact 18.0.1.58同哈希MCP；factory 0x1410bc0b0；vtable 0x1414b9ea0；ID getter 0x140381bb8 → 0x14174c330；调用路径 0x140a43fb0 → 0x14038bfa0（含实际网络入队）；实际全局引用/初始化：0x141f4d680 ← 0x1401dcd20 (FamilyStorageWnd)、0x141f4d7e0 ← 0x1401dcc30 (FamilyStorageLogWndV2)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:148 / C33936 | 宠物扩展 | 宠物扩展窗口请求（操作待核） | 当前Impact 18.0.1.58同哈希MCP；factory 0x1410c7b90；vtable 0x1414bad60；ID getter 0x140383b58 → 0x14174c3ac；调用路径 0x1404f1760 → 0x1403ac2b0（含实际网络入队）；实际全局引用/初始化：0x141f4e080 ← 0x1401dda10 (PetExtendFunctionWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:163 / C48478 | 房屋与庄园 | 房屋权限窗口请求（操作待核） | 当前Impact 18.0.1.58同哈希MCP；factory 0x1410c26d0；vtable 0x1414ba2f0；ID getter 0x140382ed8 → 0x14174c354；调用路径 0x1408ae840 → 0x1408af430 → 0x1408ac910 → 0x1403a6470（含实际网络入队）；实际全局引用/初始化：0x141f4d920 ← 0x1401dcf60 (HousePrivilegeDlg)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:182 / C55039 | 宠物扩展 | 宠物改名窗口请求（费用及结果待核） | 当前Impact 18.0.1.58同哈希MCP；factory 0x1410b8b30；vtable 0x1414bb718；ID getter 0x1403813d8 → 0x14174c3f4；调用路径 0x140874a30 → 0x14038b2e0（含实际网络入队）；实际全局引用/初始化：0x141f4d900 ← 0x1401dbb80 (ChangePetNameWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:241 / C21875 | 源神 | 源神详情／收集／扩展仓库共用请求（操作待核） | 当前Impact 18.0.1.58同哈希MCP；factory 0x1410c7ef0；vtable 0x1414bd078；ID getter 0x140383bb8 → 0x14174c4d0；调用路径 0x140834110 → 0x140832d50 → 0x14082cd60 → 0x1403ac9d0（含实际网络入队）；实际全局引用/初始化：0x141f4e040 ← 0x1401dc780 (EudemonExtendStorageWndV2)、0x141f4e060 ← 0x1401dc840 (EudemonMissionAbility)、0x141f4e160 ← 0x1401dc690 (EudemonCollectWnd)、0x141f4e180 ← 0x1401dc6f0 (EudemonDetailInfo)；只确认源神界面分支，不把共享请求命名为单一任务能力。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:254 / C49721 | 商店与商城 | 天空福袋暂存袋关联请求（模式待核） | 当前Impact 18.0.1.58同哈希MCP；factory 0x1410c1eb0；vtable 0x1414bd440；ID getter 0x140382d48 → 0x14174c4f0；调用路径 0x14072c0a0 → 0x14056e960 → 0x1405d5240 → 0x1403a5d70（含实际网络入队）；实际全局引用/初始化：0x141f4e5a0 ← 0x1401ddc80 (SkyFortuneBagStorageBag)；另有公共状态入口0x1403CDD10，尚不宣称完整操作枚举。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:299 / C20273 | 房屋与庄园 | 房屋模型展示窗口请求（操作待核） | 当前Impact 18.0.1.58同哈希MCP；factory 0x1410cbf30；vtable 0x1414ba5d8；ID getter 0x140384768 → 0x14174c36c；调用路径 0x1408c87b0 → 0x1403b0530（含实际网络入队）；实际全局引用/初始化：0x141f4d940 ← 0x1401dd080 (HouseDisplayModelWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:300 / C20730 | 房屋与庄园 | 房屋物品展示窗口共用请求（操作待核） | 当前Impact 18.0.1.58同哈希MCP；factory 0x1410cbd30；vtable 0x1414ba658；ID getter 0x140384708 → 0x14174c370；调用路径 0x1408c7da0 → 0x1403b02c0（含实际网络入队）；实际全局引用/初始化：0x141f4d9a0 ← 0x1401dd050 (HouseDisplayItemWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:309 / C40944 | 房屋与庄园 | 房屋鱼类展示物品窗口请求（操作待核） | 当前Impact 18.0.1.58同哈希MCP；factory 0x1410cbe30；vtable 0x1414ba6d8；ID getter 0x140384738 → 0x14174c374；调用路径 0x1408cd610 → 0x1403b0400（含实际网络入队）；实际全局引用/初始化：0x141f4da80 ← 0x1401dcfc0 (HouseDisplayFishItemWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:313 / C31230 | 公会 | 公会捐献列表窗口请求（操作待核） | 当前Impact 18.0.1.58同哈希MCP；factory 0x1410bb570；vtable 0x1414be910；ID getter 0x140381978 → 0x14174c5a4；调用路径 0x140a3e9f0 → 0x140a3ef30 → 0x140a3e1c0 → 0x14039fec0（含实际网络入队）；实际全局引用/初始化：0x141f4d640 ← 0x1401dc9c0 (FamilyDonateListWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:315 / C41598 | 公会 | 公会仓库物品／日志窗口请求（操作待核） | 当前Impact 18.0.1.58同哈希MCP；factory 0x1410bafa0；vtable 0x1414bea00；ID getter 0x140381858 → 0x14174c5ac；调用路径 0x140824ed0 → 0x140824290 → 0x14039fdd0（含实际网络入队）；实际全局引用/初始化：0x141f4d680 ← 0x1401dcd20 (FamilyStorageWnd)、0x141f4d7e0 ← 0x1401dcc30 (FamilyStorageLogWndV2)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:332 / C37277 | 强化与加工 | 物品能力替换双物品确认请求（模式待核） | 当前Impact 18.0.1.58同哈希MCP；factory 0x1410c5520；vtable 0x1414bf0b0；ID getter 0x140383428 → 0x14174c5e4；调用路径 0x140b6ac90 → 0x1403a9260（含实际网络入队）；实际全局引用/初始化：0x141f4e960 ← 0x1401db730 (AbilityReplaceWnd)；0x140B6AC90经0x1404B2970解析两组库存槽位、0x1404B2470查询物品，再调用0x1403A9260；不提升操作120的完整语义。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:333 / C53828 | 强化与加工 | 物品能力替换窗口请求（操作待核） | 当前Impact 18.0.1.58同哈希MCP；factory 0x1410c5430；vtable 0x1414bf128；ID getter 0x1403833f8 → 0x14174c5e8；调用路径 0x140b6f1d0 → 0x1403a93a0（含实际网络入队）；实际全局引用/初始化：0x141f4e960 ← 0x1401db730 (AbilityReplaceWnd)；处理器0x140B6F1D0访问公共库存+3480及库存操作函数；业务边界为物品加工，模式仍待核。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:354 / C25307 | 商店与商城 | 天空福袋／暂存袋窗口请求（操作待核） | 当前Impact 18.0.1.58同哈希MCP；factory 0x1410c4e10；vtable 0x1414bf7b8；ID getter 0x1403832d8 → 0x14174c620；调用路径 0x14072c0a0 → 0x14050f7f0 → 0x1403a8920（含实际网络入队）；实际全局引用/初始化：0x141f4e5a0 ← 0x1401ddc80 (SkyFortuneBagStorageBag)；与默认/Type1福袋窗口共用，未推断购买次数、费用或领取结果。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:355 / C5579 | 商店与商城 | 天空福袋／暂存袋窗口请求（操作待核） | 当前Impact 18.0.1.58同哈希MCP；factory 0x1410c4f00；vtable 0x1414bf838；ID getter 0x140383308 → 0x14174c624；调用路径 0x14072c0a0 → 0x14050f7f0 → 0x1403a8a40（含实际网络入队）；实际全局引用/初始化：0x141f4e5a0 ← 0x1401ddc80 (SkyFortuneBagStorageBag)；与默认/Type1福袋窗口共用，未推断购买次数、费用或领取结果。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:356 / C26922 | 商店与商城 | 天空福袋／暂存袋窗口请求（操作待核） | 当前Impact 18.0.1.58同哈希MCP；factory 0x1410c8a40；vtable 0x1414bf8b0；ID getter 0x140383df8 → 0x14174c628；调用路径 0x14072c0a0 → 0x14072f640 → 0x140d4b020 → 0x1403ad820（含实际网络入队）；实际全局引用/初始化：0x141f4e5a0 ← 0x1401ddc80 (SkyFortuneBagStorageBag)；与默认/Type1福袋窗口共用，未推断购买次数、费用或领取结果。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:357 / C48440 | 商店与商城 | 天空福袋／暂存袋窗口请求（操作待核） | 当前Impact 18.0.1.58同哈希MCP；factory 0x1410c4ff0；vtable 0x1414bf928；ID getter 0x140383338 → 0x14174c62c；调用路径 0x14072c0a0 → 0x14072f640 → 0x1403b2370（含实际网络入队）；实际全局引用/初始化：0x141f4e5a0 ← 0x1401ddc80 (SkyFortuneBagStorageBag)；与默认/Type1福袋窗口共用，未推断购买次数、费用或领取结果。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:364 / C19416 | 源神 | 源神详细信息窗口请求（操作待核） | 当前Impact 18.0.1.58同哈希MCP；factory 0x1410ba650；vtable 0x1414bfb80；ID getter 0x1403816b8 → 0x14174c640；调用路径 0x140866800 → 0x1408632a0 → 0x14039f560（含实际网络入队）；实际全局引用/初始化：0x141f4e180 ← 0x1401dc6f0 (EudemonDetailInfo)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:384 / C58517 | 源神 | 源神灌注选择／提示窗口请求（规则待核） | 当前Impact 18.0.1.58同哈希MCP；factory 0x1410c83e0；vtable 0x1414c0478；ID getter 0x140383cb8 → 0x14174c690；调用路径 0x140b32360 → 0x1403ad2f0（含实际网络入队）；实际全局引用/初始化：0x141f4e8c0 ← 0x1401dc7e0 (EudemonInfusionChooseWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:390 / C29982 | 商店与商城 | Steam兑换窗口请求（兑换规则待核） | 当前Impact 18.0.1.58同哈希MCP；factory 0x1410bd430；vtable 0x1414c06f0；ID getter 0x140381fa8 → 0x14174c6a8；调用路径 0x140b1ce30 → 0x1403a19d0（含实际网络入队）；实际全局引用/初始化：0x141f4e280 ← 0x1401dde90 (SteamExchangeWnd)；只确认当前窗口及发送路径，不推断平台交易、价格或支付成功。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:397 / C15897 | 强化与加工 | 物品能力替换背包交互请求（模式待核） | 当前Impact 18.0.1.58同哈希MCP；factory 0x1410b4ba0；vtable 0x1414c0988；ID getter 0x1403807a8 → 0x14174c6c0；调用路径 0x140b6c210 → 0x140399c50（含实际网络入队）；实际全局引用/初始化：0x141f4e960 ← 0x1401db730 (AbilityReplaceWnd)；0x140B6C210明确读取SlotType/BagSlotItem、InventoryWndV2并映射库存槽位；含清空及拖放分支，操作枚举另核。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:414 / S30333 | 场景与初始化 | 可见演员创建／恢复通知（类型分支待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141167f90 → bridge 0x1414c5cf0 +24 → consumer 0x14041fae0；consumer按消息演员ID调用0x140316C30查询；缺失时经0x140344CE0构造、vfunc+32应用消息并经0x1403DE8B0插入场景；含CharacterMgr find for visible, create error诊断。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:467 / S37873 | 聊天与社交 | 频道索引文本及共用提示通知（分支待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x14116d680 → bridge 0x1414c4bd0 +576 → consumer 0x140414ce0；consumer将文本与索引送至ChannelWnd；部分文本索引还通知NpcTalkWnd/CheckInDaily及演出，不能据此宣布对话或签到完整接入。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:557 / S36408 | 宠物扩展 | 宠物扩展窗口状态通知（规则待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x14116f6b0 → bridge 0x1414c4bd0 +864 → consumer 0x140409040；实际全局引用/初始化：0x141f4e080 ← 0x1401dda10 (PetExtendFunctionWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:598 / S56458 | 收藏 | 收藏窗口数据通知（操作待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x14116ff00 → bridge 0x1414c5cf0 +344 → consumer 0x1404286f0；实际全局引用/初始化：0x141f4d1c0 ← 0x1401dbd00 (CollectionItemWnd)、0x141f4d1e0 ← 0x1401dbd30 (CollectionItemWndV2)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:616 / S24114 | 聊天与社交 | 个人名片窗口通知（操作待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141170380 → bridge 0x1414c6c78 +576 → consumer 0x1404436b0；实际全局引用/初始化：0x141f4d7a0 ← 0x1401dd9e0 (PersonalCardViewWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:629 / S36120 | 公会 | 公会仓库窗口通知（操作待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141170080 → bridge 0x1414c6c78 +352 → consumer 0x140440020；实际全局引用/初始化：0x141f4d680 ← 0x1401dcd20 (FamilyStorageWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:630 / S24794 | 公会 | 公会仓库窗口通知（操作待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141170050 → bridge 0x1414c6c78 +344 → consumer 0x140440330；实际全局引用/初始化：0x141f4d680 ← 0x1401dcd20 (FamilyStorageWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:631 / S61298 | 公会 | 公会仓库日志窗口通知（字段待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x1411700b0 → bridge 0x1414c6c78 +360 → consumer 0x140440150；实际全局引用/初始化：0x141f4d7e0 ← 0x1401dcc30 (FamilyStorageLogWndV2)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:632 / S26224 | 公会 | 公会仓库窗口通知（操作待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x14116fff0 → bridge 0x1414c6c78 +328 → consumer 0x14043f9c0；实际全局引用/初始化：0x141f4d680 ← 0x1401dcd20 (FamilyStorageWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:633 / S3812 | 公会 | 公会仓库窗口通知（操作待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141170020 → bridge 0x1414c6c78 +336 → consumer 0x14043faa0；实际全局引用/初始化：0x141f4d680 ← 0x1401dcd20 (FamilyStorageWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:642 / S38930 | 组队与招募 | 组队招募窗口通知（操作待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141170d90 → bridge 0x1414c6c78 +584 → consumer 0x140446aa0；实际全局引用/初始化：0x141f4d820 ← 0x1401ddbf0 (TeamSearchSystemWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:716 / S57047 | 公会 | 公会农场捐献窗口通知（规则待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141173aa0 → bridge 0x1414c4bd0 +1600 → consumer 0x14040c860；实际全局引用/初始化：0x141f4db40 ← 0x1401dca80 (FamilyFarmDonationWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:717 / S17583 | 公会 | 公会农场捐献窗口通知（规则待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141173ad0 → bridge 0x1414c4bd0 +1608 → consumer 0x14040c500；实际全局引用/初始化：0x141f4db40 ← 0x1401dca80 (FamilyFarmDonationWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:721 / S17698 | 聊天与社交 | 频道文本及连接计时提示通知（分支待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141173c70 → bridge 0x1414c6c78 +56 → consumer 0x14043e880；consumer将文本或资源格式化文本送至ChannelWnd事件30；TC_NetConnetTime仅其中一支，不能将整消息限定为连接计时或心跳。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:739 / S6849 | 组队与招募 | 组队招募窗口通知（操作待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141173ef0 → bridge 0x1414c6c78 +608 → consumer 0x140448540；实际全局引用/初始化：0x141f4d820 ← 0x1401ddbf0 (TeamSearchSystemWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:742 / S61226 | 引导与演出 | 新手引导窗口通知（步骤待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141174040 → bridge 0x1414c5cf0 +592 → consumer 0x1404284e0；实际全局引用/初始化：0x141f4dbc0 ← 0x1401db9d0 (BeginnerGuideWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:745 / S11148 | 任务 | 任务宝藏信息窗口通知（规则待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x1411740f0 → bridge 0x1414c5cf0 +632 → consumer 0x140427920；实际全局引用/初始化：0x141f4d0c0 ← 0x1401de040 (TreasureInfoUI_Mission)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:788 / S34198 | 公会 | 公会图谱／副本窗口共用通知（操作待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x1411757c0 → bridge 0x1414c6c78 +840 → consumer 0x140442f50；实际全局引用/初始化：0x141f4d5c0 ← 0x1401dc990 (FamilyDiagramWnd)、0x141f4d5e0 ← 0x1401dca50 (FamilyDungeonWnd)；FamilyDiagramWnd与FamilyDungeonWnd均消费，不限定为单一副本操作。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:789 / S20270 | 公会 | 公会图谱／副本窗口共用通知（操作待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141175830 → bridge 0x1414c6c78 +848 → consumer 0x14043e7a0；实际全局引用/初始化：0x141f4d5c0 ← 0x1401dc990 (FamilyDiagramWnd)、0x141f4d5e0 ← 0x1401dca50 (FamilyDungeonWnd)；FamilyDiagramWnd与FamilyDungeonWnd均消费，不限定为单一副本操作。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:791 / S43052 | 强化与加工 | 装备进化窗口及背包刷新通知（结果待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141175850 → bridge 0x1414c6588 +712 → consumer 0x14042fd40；实际全局引用/初始化：0x141f4eb00 ← 0x1401dc510 (StrengthenGroup_EquipEvoWnd)；consumer调用公共库存更新sub_1404B9B00，再向装备进化窗口发送事件1004；符号ShopWnd_3不是普通商店身份。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:806 / S37681 | 签到与运营活动 | 推荐活动窗口通知（规则待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x1411758b0 → bridge 0x1414c6c78 +568 → consumer 0x1404438a0；实际全局引用/初始化：0x141f4dca0 ← 0x1401ddad0 (RecommendActivityWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:827 / S40564 | 源神 | 源神战斗窗口通知（操作待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141175bd0 → bridge 0x1414c4bd0 +1880 → consumer 0x140416f10；实际全局引用/初始化：0x141f4e2e0 ← 0x1401dc540 (EudemonBattleFight)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:828 / S37243 | 源神 | 源神战斗窗口通知（操作待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141175c00 → bridge 0x1414c4bd0 +1888 → consumer 0x140416ec0；实际全局引用/初始化：0x141f4e2e0 ← 0x1401dc540 (EudemonBattleFight)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:834 / S7836 | 源神 | 源神战斗能力窗口通知（操作待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141175cf0 → bridge 0x1414c5cf0 +848 → consumer 0x140421e70；实际全局引用/初始化：0x141f4e340 ← 0x1401dc570 (EudemonBattleAbility)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:844 / S160 | 房屋与庄园 | 房屋宝藏共享／回访窗口通知（操作待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141170a90 → bridge 0x1414c6588 +792 → consumer 0x14042f5d0；实际全局引用/初始化：0x141f4da00 ← 0x1401dd230 (HouseTreasureReVisitor)、0x141f4d9e0 ← 0x1401dd290 (HouseTreasureSharingWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:845 / S29620 | 房屋与庄园 | 房屋宝藏共享／回访窗口通知（操作待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141170ac0 → bridge 0x1414c6c78 +720 → consumer 0x14044ab70；实际全局引用/初始化：0x141f4d9e0 ← 0x1401dd290 (HouseTreasureSharingWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:846 / S33065 | 房屋与庄园 | 房屋宝藏共享／回访窗口通知（操作待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x1411686d0 → bridge 0x1414c6c78 +728 → consumer 0x14044a080；实际全局引用/初始化：0x141f4da00 ← 0x1401dd230 (HouseTreasureReVisitor)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:847 / S32446 | 房屋与庄园 | 房屋宝藏共享／回访窗口通知（操作待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141170af0 → bridge 0x1414c6c78 +736 → consumer 0x140442c70；实际全局引用/初始化：0x141f4da00 ← 0x1401dd230 (HouseTreasureReVisitor)、0x141f4d9e0 ← 0x1401dd290 (HouseTreasureSharingWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:856 / S5935 | 房屋与庄园 | 房屋鱼池展示窗口通知（操作待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141170b80 → bridge 0x1414c6c78 +760 → consumer 0x140446b30；实际全局引用/初始化：0x141f4daa0 ← 0x1401dcff0 (HouseDisplayFishPondWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:860 / S34063 | 公会 | 公会捐献列表窗口通知（字段待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141176070 → bridge 0x1414c4bd0 +1928 → consumer 0x140417030；实际全局引用/初始化：0x141f4d640 ← 0x1401dc9c0 (FamilyDonateListWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:864 / S29672 | 房屋与庄园 | 房屋捕宠窗口通知（操作待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141170be0 → bridge 0x1414c6c78 +904 → consumer 0x140441b20；实际全局引用/初始化：0x141f4dae0 ← 0x1401dcf90 (HouseCatchPetWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:868 / S32554 | 坐骑与共乘 | 坐骑升阶窗口通知（规则待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141176160 → bridge 0x1414c6588 +816 → consumer 0x14042f6c0；实际全局引用/初始化：0x141f4e3c0 ← 0x1401ddb90 (RidePromotionWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:874 / S60794 | 聊天与社交 | 频道向量文本输出通知（日志分支待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141176220 → bridge 0x1414c4bd0 +560 → consumer 0x140418550；consumer拼接当前Zone消息文本向量送ChannelWnd，可选输出main.log；独立核对本通道消费者，不复制同号World消息的线格式。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:881 / S20797 | 强化与加工 | 物品能力替换窗口通知（模式及结果待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x1411764d0 → bridge 0x1414c6588 +856 → consumer 0x1404324f0；实际全局引用/初始化：0x141f4e960 ← 0x1401db730 (AbilityReplaceWnd)；同窗口当前请求处理0x140B6AC90调用公共背包槽位解析0x1404B2970与物品查询0x1404B2470；0x140B6C210明确处理BagSlotItem，不解释为角色技能替换。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:882 / S42328 | 强化与加工 | 物品能力替换窗口通知（模式及结果待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141176500 → bridge 0x1414c6588 +864 → consumer 0x140432520；实际全局引用/初始化：0x141f4e960 ← 0x1401db730 (AbilityReplaceWnd)；同窗口当前请求处理0x140B6AC90调用公共背包槽位解析0x1404B2970与物品查询0x1404B2470；0x140B6C210明确处理BagSlotItem，不解释为角色技能替换。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:884 / S10023 | 公会 | 公会战结果窗口通知（结算规则待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141176470 → bridge 0x1414c4bd0 +1536 → consumer 0x14040cb40；实际全局引用/初始化：0x141f4d0e0 ← 0x1401dc900 (FamilyBattleResult)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:897 / S34630 | 角色与属性 | 演员装备变换模型展示通知（规则待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141176740 → bridge 0x1414c4bd0 +2016 → consumer 0x140413b10；实际全局引用/初始化：0x141f4cfe0 ← 0x1401dd5f0 (MiniInfoCharacter)；consumer按演员ID查询并处理模型槽位，含ShowEquipTransform Load Weapon Model诊断；确认外观展示，不代表背包资产事务。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:907 / S12036 | 战场与竞技 | 吃鸡战场积分／结果窗口通知（规则待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x1411768c0 → bridge 0x1414c4bd0 +1576 → consumer 0x140406340；实际全局引用/初始化：0x141f4e500 ← 0x1401dc3f0 (EatChickenPointWnd)、0x141f4e520 ← 0x1401dc420 (EatChickenResultWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:916 / S10602 | 强化与加工 | 物品能力替换窗口通知（模式及结果待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141176b70 → bridge 0x1414c6588 +904 → consumer 0x1404326f0；实际全局引用/初始化：0x141f4e960 ← 0x1401db730 (AbilityReplaceWnd)；dispatch 0x141176b70 → bridge 0x1414c6588 +896 → consumer 0x14042ff60；实际全局引用/初始化：0x141f4e960 ← 0x1401db730 (AbilityReplaceWnd)；dispatch 0x141176b70 → bridge 0x1414c6588 +912 → consumer 0x14042ffd0；实际全局引用/初始化：0x141f4e960 ← 0x1401db730 (AbilityReplaceWnd)；同窗口当前请求处理0x140B6AC90调用公共背包槽位解析0x1404B2970与物品查询0x1404B2470；0x140B6C210明确处理BagSlotItem，不解释为角色技能替换。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:923 / S36164 | 商店与商城 | 天空福袋及暂存袋通知（操作待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141176cd0 → bridge 0x1414c4bd0 +1400 → consumer 0x140414490；实际全局引用/初始化：0x141f4e580 ← 0x1401ddce0 (SkyFortuneBagWnd_Type1)、0x141f4e5a0 ← 0x1401ddc80 (SkyFortuneBagStorageBag)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:927 / S53663 | 战斗与目标 | 龙之力战术窗口状态通知（字段待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141176d30 → bridge 0x1414c5cf0 +960 → consumer 0x140420050；实际全局引用/初始化：0x141f4dd00 ← 0x1401dc2a0 (DragonPowerTacticWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:934 / S19699 | 货币兑换与转移 | 资金转移窗口通知（操作待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141176e50 → bridge 0x1414c5cf0 +984 → consumer 0x1404278c0；实际全局引用/初始化：0x141f4e6c0 ← 0x1401dd680 (MoneyTransferWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:935 / S20702 | 货币兑换与转移 | 资金转移窗口通知（操作待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141176e80 → bridge 0x1414c4bd0 +2056 → consumer 0x1404109a0；实际全局引用/初始化：0x141f4e6c0 ← 0x1401dd680 (MoneyTransferWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:936 / S20963 | 强化与加工 | 手动附魔状态及窗口通知（规则待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141176ea0 → bridge 0x1414c5cf0 +992 → consumer 0x140422a50；实际全局引用/初始化：0x141f4e740 ← 0x1401dd5c0 (ManualEnchantWnd)；更新自身演员+3784缓存，向窗口发送事件1292；不将C++对象偏移当线格式。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:956 / S32614 | 源神 | 源神复合窗口状态通知（规则待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x1411774c0 → bridge 0x1414c5cf0 +1048 → consumer 0x1404273b0；实际全局引用/初始化：0x141f4e0c0 ← 0x1401dc6c0 (EudemonComplexWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:974 / S56265 | 收藏 | 游戏内收藏数据通知（规则待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141177760 → bridge 0x1414c5cf0 +1136 → consumer 0x140428ff0；实际全局引用/初始化：0x141f4d260 ← 0x1401dbca0 (CollectionItemInGameWnd)。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:976 / S54592 | 强化与加工 | 物品能力替换窗口通知（模式及结果待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x1411777c0 → bridge 0x1414c6588 +944 → consumer 0x1404326a0；实际全局引用/初始化：0x141f4e960 ← 0x1401db730 (AbilityReplaceWnd)；同窗口当前请求处理0x140B6AC90调用公共背包槽位解析0x1404B2970与物品查询0x1404B2470；0x140B6C210明确处理BagSlotItem，不解释为角色技能替换。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:979 / S51516 | 收藏 | 制作／魂晶／召唤／宠物／鱼王／宝藏收藏共用通知 | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141178630 → bridge 0x1414c5cf0 +1152 → consumer 0x140428b20；实际全局引用/初始化：0x141f4d3e0 ← 0x1401dbf40 (CollectionTreasureWnd)、0x141f4d360 ← 0x1401dbd60 (CollectionPetWnd)、0x141f4d320 ← 0x1401dbf10 (CollectionSummonWnd)、0x141f4d3a0 ← 0x1401dbc70 (CollectionFishKingWnd)、0x141f4d2e0 ← 0x1401dbc10 (CollectionCryStalSoulWnd)、0x141f4d2a0 ← 0x1401dbd90 (CollectionProduceEquipWnd)；多类收藏共同消费，子类枚举与字段另核。仅确认模块归属，字段/操作/完整规则及实机另核。 |
| Zone:990 / S45085 | 源神 | 源神复合及扩展仓库窗口通知（操作待核） | 当前Impact 18.0.1.58同哈希MCP；dispatch 0x141178840 → bridge 0x1414c5cf0 +1208 → consumer 0x140425660；实际全局引用/初始化：0x141f4e0c0 ← 0x1401dc6c0 (EudemonComplexWnd)、0x141f4e040 ← 0x1401dc780 (EudemonExtendStorageWndV2)。仅确认模块归属，字段/操作/完整规则及实机另核。 |

## 校验与页面生效边界

- 本轮74项均来自起始566项、身份与当前1140注册表一致，通道/ordinal无重复，模块引用有效；元数据合并前后既有条目、modules和chains逐值保留。同期邮件修改保留在合并基线，未被覆盖。
- 本轮不写semantics JSON；以合并前后文件SHA一致核验，不把同期邮件作者的语义更新回退成旧版本。不增加stageOverride，不改handling/codec/clientValidation。
- 当前页面从workbench JSON动态生成模块和明细，支持文件时间戳/长度刷新；本轮只更新数据及文档链接，不修改HTML/JS或服务源码，不运行编译、业务测试、部署或重启。
- 本次读取http://127.0.0.1:6580/api/gm/rmi返回WinError 10061（连接被拒绝），当前页面服务不可达；数据已写入页面使用的源文件，在线渲染未验证，未启动或重启服务。原始结果保存在本轮validation.json。
