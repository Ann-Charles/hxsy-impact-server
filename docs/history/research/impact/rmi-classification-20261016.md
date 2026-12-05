# 待识别RMI业务归类汇总（2026-10-16）

## 本轮范围与结论

只汇总既有当前Impact证据并更新工作台分类，不修改业务源码、codec、语义注解、接入标记、实机标记或业务链。未新执行IDA、构建、功能回归、数据库操作及服务启停。

| 口径 | 数量 |
| --- | ---: |
| 原2026-10-13待识别快照 | 965 |
| 本轮之前已由其他模块补归类（背包整理请求/完成） | 2 |
| 本轮新增确认业务归类 | 40 |
| 当前仍待识别 | 923 |
| 当前1140项累计已归类 | 217 |

基线读取实际工作台JSON：本轮开始177项已归类、963项待识别。原965项中Zone:371/C498与Zone:752/S59616已归背包与装备，不计入本轮40项。原快照保持冻结。业务归类与成功处理/实机验收是独立维度，本轮不重算或升级实现结论。

## 本轮按主业务模块

| 模块 | 新增归类 |
| --- | ---: |
| 生活技能 | 13 |
| 角色与属性 | 5 |
| 强化与加工 | 5 |
| 成就 | 1 |
| 移动与跳跃 | 1 |
| 战斗与目标 | 2 |
| 网络分片 | 1 |
| 商店与商城 | 11 |
| 坐骑与共乘 | 1 |

一个注册身份仅属于一个主模块；共用职责记录在显示名称和分类依据。C48180烹饪/制造共用归生活技能，制造通知归强化与加工；S51556跨生产、装备与卡牌等级界面，S22751仅确认玩家17项状态复制，均归角色与属性。S38006跨外观、骑乘和共乘，亦归角色与属性，不将其整包重复计入坐骑。

## 样本与证据方式

当前Impact 18.0.1.58，game.bin SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`。所有VA仅适用于该样本。复用下表对应文档及既有MCP导出/当前官服捕获，未将V15序号、名称相似或邻近注册作为当前确认依据。

注册身份分别与原`rmi-function-map.json`和页面实际输入`rmi-progress-b22-20261009-v2/progress.json`交叉核对。同wire跨World/Zone不自动等价。

## 逐项归类与当前证据

| 注册身份 / 当前消息 | 主模块 | 已确认职责与边界 | 既有证据 |
| --- | --- | --- | --- |
| Zone:234 / C57466 | 生活技能 | 钓鱼：目标开始请求。sender 0x1403A0C30 ← 接近目标回调 0x14052FBF0 | [记录](../../implementation/character/life-skills-rmi-static-survey-20261013.md) |
| Zone:235 / C19273 | 生活技能 | 钓鱼：界面无载荷请求A（动作待定）。FishingWnd 0x14095B8C0/0x14095CB90 → sender 0x1403A0E70；具体动作枚举待核 | [记录](../../implementation/character/life-skills-rmi-static-survey-20261013.md) |
| Zone:236 / C33064 | 生活技能 | 钓鱼：界面无载荷请求B（动作待定）。FishingWnd按钮/事件 → sender 0x1403A53E0；不按V15顺序命名每秒结果 | [记录](../../implementation/character/life-skills-rmi-static-survey-20261013.md) |
| Zone:238 / C22898 | 生活技能 | 钓鱼：过程上报。FishingWnd 0x14095BE00 → sender 0x1403A0D40；当前UI有3秒发送条件 | [记录](../../implementation/character/life-skills-rmi-static-survey-20261013.md) |
| Zone:237 / C43833 | 生活技能 | 钓鱼：两项结果量上报（终态待定）。FishingWnd 0x14095BE00 → sender 0x1403B0680；两项u16，终态语义待核 | [记录](../../implementation/character/life-skills-rmi-static-survey-20261013.md) |
| Zone:239 / C44003 | 生活技能 | 钓鱼：停止／关闭请求。FishingWnd 0x14095CB90 与 bridge 0x140421670 → sender 0x1403A0F60 | [记录](../../implementation/character/life-skills-rmi-static-survey-20261013.md) |
| Zone:766 / S45543 | 生活技能 | 钓鱼：自身状态与动作。dispatch 0x141174E00 → secondary slot656 → 0x140421670 → FishingWnd | [记录](../../implementation/character/life-skills-rmi-static-survey-20261013.md) |
| Zone:767 / S25748 | 生活技能 | 钓鱼：他人动作表现。dispatch 0x141174EC0 → secondary slot664 → 0x140426FC0 | [记录](../../implementation/character/life-skills-rmi-static-survey-20261013.md) |
| Zone:853 / S43774 | 生活技能 | 钓鱼：记录数据同步。dispatch 0x141175DB0 → secondary slot864 → 0x14042A120 → FishingRecordWnd | [记录](../../implementation/character/life-skills-rmi-static-survey-20261013.md) |
| Zone:270 / C48180 | 生活技能 | 烹饪／制造：共用操作请求。CookingWnd 0x1409F4850/0x1409F5560、制造UI 0x1407602A0 → sender 0x14039CCC0；跨生活技能与强化加工，仅计一次 | [记录](../../implementation/character/life-skills-rmi-static-survey-20261013.md) |
| Zone:809 / S52862 | 生活技能 | 烹饪：界面命令。dispatch 0x141175910 → secondary slot816 → 0x14041ED40 → CookingWnd event1130 | [记录](../../implementation/character/life-skills-rmi-static-survey-20261013.md) |
| Zone:787 / S7580 | 生活技能 | 考古：界面状态。dispatch 0x141175540 → secondary slot720 → 0x14041D800 → ArcheologyWnd event1086 | [记录](../../implementation/character/life-skills-rmi-static-survey-20261013.md) |
| Zone:250 / C1460 | 生活技能 | 考古／烹饪：共用操作请求。sender 0x14039A410，getter 0x1403808E8；开窗失败op0、接近目标回调0x14052FB10发op1，完整枚举待核 | [记录](../../implementation/character/life-skills-rmi-static-survey-20261013.md) |
| Zone:773 / S22751 | 角色与属性 | 玩家17项连续状态同步（字段标签待定）。dispatch 0x14116D380 → primary slot640 → 0x1404115A0 → 0x1403CEF20；17项DWORD复制至PlayerData，精确标签/单位未确认，不采用V15生活属性名 | [记录](../../implementation/character/life-skills-rmi-static-survey-20261013.md) |
| Zone:792 / S51556 | 角色与属性 | 共用等级映射与界面刷新。dispatch 0x141175880 → secondary slot728 → 0x14042ACF0；刷新ProduceRankList、EquipmentWnd、CardClassWnd，不专属于生活技能 | [记录](../../implementation/character/life-skills-rmi-static-survey-20261013.md) |
| Zone:645 / S1154 | 强化与加工 | 制造：等级类状态更新。dispatch 0x141170EB0 → primary slot1168 → 0x1404172F0；制造类型的两项等级/经验类值，精确单位待核 | [记录](../../implementation/character/life-skills-rmi-static-survey-20261013.md) |
| Zone:646 / S44209 | 强化与加工 | 制造：配方类型缓存／获得提示。dispatch 0x141170E50 → primary slot1176 → 0x140405D20 → UI450及获得配方提示 | [记录](../../implementation/character/life-skills-rmi-static-survey-20261013.md) |
| Zone:728 / S34308 | 强化与加工 | 制造：结果界面通知。dispatch 0x141170E80 → primary slot1184 → 0x14040EAB0 → UI2；成功/失败类型及库存事务待核 | [记录](../../implementation/character/life-skills-rmi-static-survey-20261013.md) |
| Zone:233 / C59265 | 成就 | 成就窗口：无载荷开窗请求。sender 0x1403A13A0 ← 0x140E47200 / AchievementWnd；已排除钓鱼记录请求，不因相邻注册归为钓鱼 | [记录](../../implementation/character/life-skills-rmi-static-survey-20261013.md) |
| Zone:96 / C37008 | 移动与跳跃 | 模型朝向报告。sender 0x14038EC50 序列化float32并断言isfinite(_fFaceDir)；注册0x14114CE8C，逐帧朝向定时器亦调用，非跳跃成功凭据 | [记录](../../../protocols/jumping.md) |
| Zone:575 / S38043 | 战斗与目标 | 既有生物攻击目标关系更新。reader 0x14037FE70 → dispatch 0x14116FA40 → bridge 0x140423BC0 → 0x14045FB30 写actor+949；不启动AI或移动 | [记录](../../../protocols/scene-attack-relation-update.18.0.1.58.md) |
| Zone:933 / S5945 | 角色与属性 | 退出窗口：强制到期分支。dispatch 0x141176E20 → primary slot272 / 0x140412BE0；LogoutWnd event165将deadline设为now，capability145相关，非正常倒计时回复 | [记录](../../implementation/character/session-exit-rmi-20261009.md) |
| Zone:989 / S26291 | 战斗与目标 | 定点战斗／伤害排行状态。注册0x141158E67，reader 0x14113E200 → handler 0x141178810 → secondary slot1200 / 0x14042B240；更新actor+3784..3808并通知StationaryFight/RankDamageWnd | [记录](../../implementation/combat/control-input-gate.md) |
| World:138 / S54475 | 网络分片 | 通用大消息分片。当前官服World分片group/stage/长度严格重组S362、S46230；此为共享传输包，非商城专属。未据同wire推定Zone:991的业务 | [记录](../../implementation/items/item-mall-capture-20261011.md) |
| Zone:244 / C63745 | 商店与商城 | 商城炼金：开窗请求。0x140724790/0x140727820 → sender 0x1403A41F0；仅u16消息ID，capability22门控 | [记录](../../implementation/items/item-mall-activities-capture-20261011.md) |
| Zone:636 / S13481 | 商店与商城 | 商城炼金／许愿池：目录同步。reader 0x141140E40 → dispatch 0x141170170 → 0x1404096B0 → 0x1405162E0；共享ItemMall与CheckInDaily消费者，不等于只用于单窗口 | [记录](../../implementation/items/item-mall-activities-capture-20261011.md) |
| Zone:582 / S51223 | 商店与商城 | 商城炼金：结果通知。dispatch 0x1411700E0 → 0x140422D90；消费者确认，本轮官服采集未出现，不代表本地炼金成功 | [记录](../../implementation/items/item-mall-activities-capture-20261011.md) |
| Zone:583 / S56795 | 商店与商城 | 商城炼金：清理通知。dispatch 0x141170110 → 0x140422D50；服务端通知S56795，非客户端请求；本轮官服采集未出现 | [记录](../../implementation/items/item-mall-activities-capture-20261011.md) |
| Zone:919 / S17886 | 商店与商城 | 商城流星花园：目录／状态A。dispatch 0x141176C10 → 0x1404181D0；selector61/62/63路由SkyFortuneBagWnd各变体 | [记录](../../implementation/items/item-mall-activities-capture-20261011.md) |
| Zone:921 / S51252 | 商店与商城 | 商城流星花园：目录／状态B。dispatch 0x141176C70 → 0x140418240；selector61/62/63路由SkyFortuneBagWnd各变体 | [记录](../../implementation/items/item-mall-activities-capture-20261011.md) |
| Zone:922 / S51664 | 商店与商城 | 商城流星花园：暂存／结果通知。dispatch 0x141176CA0 → 0x1404141A0；消费者确认，本轮官服采集未出现，完整事务待核 | [记录](../../implementation/items/item-mall-activities-capture-20261011.md) |
| Zone:273 / C59694 | 商店与商城 | 商城试衣间：开窗状态查询。ItemMallDressRoom开窗0x140D667E0 → sender 0x14038C280；writer 0x140394490，u16参数0 | [记录](../../implementation/items/item-mall-dressroom-capture-20261011.md) |
| Zone:271 / C28319 | 商店与商城 | 商城试衣间：目录版本查询。开窗0x140D667E0 → sender 0x14038B150；writer 0x1403929F0，窗口保存的u16版本 | [记录](../../implementation/items/item-mall-dressroom-capture-20261011.md) |
| Zone:812 / S64442 | 商店与商城 | 商城试衣间：目录分批同步。factory 0x1410F35C0，reader 0x140D60F80 → dispatch 0x141168780 → 0x140409680 → ItemMallDressRoom event1131；非普通商城目录 | [记录](../../implementation/items/item-mall-dressroom-capture-20261011.md) |
| Zone:813 / S33343 | 商店与商城 | 商城试衣间：原始状态同步。reader 0x1411376A0 → bridge 0x141175940 / 0x140418180 → ItemMallDressRoom event320；u64币种语义未定 | [记录](../../implementation/items/item-mall-dressroom-capture-20261011.md) |
| Zone:293 / C13726 | 角色与属性 | 角色面板造型更换请求。确认回调0x140893D20 → sender 0x1403A1050 → factory 0x1410BCDB0；capability65，八项造型字符串 | [记录](../../../protocols/character-appearance.18.0.1.58.md) |
| Zone:434 / S38006 | 角色与属性 | 演员模型／外观变化（含骑乘共乘）。reader 0x14041EF20 → handler 0x141168250 → bridge 0x140423CF0 → actor 0x14034DB30；mask共享骑乘、共乘、外观与装备，不归为坐骑专包 | [记录](../../../protocols/mounts.18.0.1.58.md) |
| Zone:317 / C29313 | 坐骑与共乘 | 装备坐骑：上骑／下骑请求。Zone ordinal317，factory RVA 0x10C18F0；sender 0x1403A5A00，经0x1403CD690读取已装备槽16；正文byte，0下骑/1上骑 | [记录](../../../protocols/mounts.18.0.1.58.md) |
| Zone:378 / C56951 | 强化与加工 | 时装能力：共用窗口操作请求。factory 0x1410C1BB0，writer 0x1403856D0；u32长度byte-vector，op15抽取/op17选择/op26方案切换；不扩大为所有操作已支持 | [记录](../../../protocols/costume-abilities.18.0.1.58.md) |
| Zone:955 / S50873 | 强化与加工 | 时装能力：共用窗口状态通知。factory 0x1410E3B20，reader 0x1411375F0；op18候选更新、op20正式能力、op19完整状态，各op与宽度分别保留 | [记录](../../../protocols/costume-abilities.18.0.1.58.md) |

## 保留待识别的边界

- Zone:991/S54475与World:138同wire，但本轮只有World通道重组证据，Zone不跟随归类。
- C15597只有武器专精初始化候选线索，完整调用目的未闭合，保留待识别。
- S2311的bridge对象不同，不能以相同虚槽或邻近制造消息判定为生活技能。
- World:0/C47547、World:2/C35305、World:45/C14285、World:56/S12767沿用未闭合用途，不命名为通用心跳或无业务消息。
- 钓鱼两项空请求、终态、17项玩家状态字段、试衣间u64币种及流星花园完整结果正文仍保留缺口；模块归属不等于完整语义。

## 更新与轻量核对

- 修改工作台元数据：新增4个模块、40项分类及可见分类依据，保留全部既有item和chains；语义注解文件SHA-256保持不变。
- 核对总登记1140、通道/ordinal/wire身份、分类主键唯一、模块引用、链路引用、样本哈希、证据文档存在、所改文档相对链接与归类计数闭合。未修改实现状态覆盖字段。
- 页面既有模块导航、模块矩阵、搜索与详情分类依据均由元数据生成；未修改HTML/JS/C#。现有读取器按文件长度/mtime刷新，无需为这批数据修改重启游戏服务。
- 读取`http://127.0.0.1:6580/api/gm/rmi`连接被拒绝，当前GM页面服务未运行，本轮未启动或重启它。文件已更新，在线页面展示未实测。
- 本轮是JSON/文档汇总，未执行服务端构建、业务静态检查或功能回归，不将离线资料校验表述为实机通过。
