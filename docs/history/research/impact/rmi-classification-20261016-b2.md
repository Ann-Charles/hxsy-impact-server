# 待识别RMI业务归类：第二轮（2026-10-16）

## 范围与结果

本轮只做RMI汇总：复核既有文档，并通过当前Impact的IDA MCP只读追消息分派、桥对象绑定、真实虚槽和UI消费者。只修改工作台分类元数据与汇总文档；不修改业务源码、codec、语义注解、接入覆盖、实机标记或业务链。

| 统计口径 | 数量 |
| --- | ---: |
| 本轮起始待识别 | 923 |
| 本轮确认模块归属 | 215 |
| 本轮结束待识别 | 708 |
| 累计已分类 | 432 |
| 当前客户端总登记 | 1140 |

原965项快照保持冻结：此前另有背包整理2项、[第一轮40项](rmi-classification-20261016.md)，本轮215项，合计257项从原待识别集合移出，剩708项。统计按注册通道/ordinal分别计数，一个消息共用多个UI也只计一次。

这里确认的是**模块级业务归属**。专属窗口事件可作为该消息归属模块的当前证据，不等于完整正文/操作枚举、扣费发奖、服务端成功处理或实机功能已经闭合。中性的“窗口通知（操作待核）”用于明确这一边界；没有据此新增成功占位或拒绝占位。

## 按业务模块

| 模块 | 本轮新增 |
| --- | ---: |
| 战场与竞技 | 27 |
| 公会 | 20 |
| 邮件 | 17 |
| 房屋与庄园 | 14 |
| 签到与运营活动 | 14 |
| 组队与招募 | 13 |
| 聊天与社交 | 13 |
| 商店与商城 | 12 |
| 玩家交易 | 12 |
| 副本与挑战 | 8 |
| 角色与属性 | 8 |
| 战斗与目标 | 7 |
| 卡牌 | 6 |
| 拍卖 | 6 |
| 背包与装备 | 6 |
| 任务 | 4 |
| 摆摊 | 4 |
| 登录鉴权 | 4 |
| NPC对话 | 3 |
| 成就 | 3 |
| 称号 | 3 |
| 排行榜 | 2 |
| 效果与Buff | 2 |
| 武器专精 | 2 |
| 源神 | 2 |
| 场景与初始化 | 1 |
| 场景事件 | 1 |
| 物品使用 | 1 |

## 当前样本与查询身份

- 端点：`http://192.168.1.9:13336/mcp`；查询前执行`uv run --frozen task ida:check`。首次被本机uv默认cache权限阻断，仅调整该进程的UV_CACHE_DIR/TEMP/TMP到work后，原预检通过。
- 模块：`game.bin`；实际输入`F:\AI\hxsy\work\database\gamebin\game.bin`；ImageBase `0x140000000`。
- SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；identity.json及每个py_eval内断言同一完整哈希，所有VA/RVA仅对该样本有效。
- 无新V15查询，不用V15序号、消息名称或顺序候选给当前Impact命名。

原件目录：`work/exports/18.0.1.58_21b311448cd9/rmi-classification-20261016-b2/`，包含起始baseline、identity、World/Zone dispatch与consumer、bridge constructors/installation、UI字符串初始化、reviewed plan及最终result。较长响应按MCP返回的明确/output地址下载完整JSON，未直接打开IDB或使用UI绕过MCP。原文件均保留。

## 真实桥绑定与归类判据

不能只看相同虚槽号。当前`0x140314FB0`安装以下对象，分别经构造器写入不同vtable：

| 全局对象 | 当前vtable | 构造器 |
| --- | --- | --- |
| xmmword_141F5DFF0.low | 0x1414C4BD0 | 0x140404360 |
| xmmword_141F5DFF0.high | 0x1414C5CF0 | 0x14041C550 |
| xmmword_141F5E000.high | 0x1414C6588 | 0x14042D250 |
| qword_141F5E010 | 0x1414C6C78 | 0x14043BC90 |

归类按当前注册身份→dispatch→上述实际对象/虚槽→consumer→窗口事件/状态消费闭合，不凭V15名称或邻近注册推断。窗口变量另核初始化：SelectCharacterWnd `0x1401DDC20`，FamilyMessageWnd `0x1401DCBA0`，FamilyRecruitWnd `0x1401DCBD0`，FamilyWarDeclareWnd `0x1401DCD80`，RecommendActivityWnd `0x1401DDAD0`，ConsumeFortuneBagWnd `0x1401DBFD0`。

S9636、S64622等同时修改未闭合共享缓存，不能因某分支刷新副本/专精窗口就把整个包归入该模块；本轮未登记这些项。纯no-op也不提升为心跳或无业务消息。

## 共用范围

- World/Zone同wire分开核对。例如World:91/S8831是服务器列表/连接阶段链，不沿用Zone:426的含义；C63028追踪选择也不与C498背包整理混淆。
- World:65/S37873的Login/ChannelWnd/CheckInDaily文本提示归聊天社交并保留共享范围；World:72的公会资料同时刷新通讯录、密语和商店，主模块公会，全表只计一次。
- World:135/S47484共享流包含Radar、GrowthFund、Payback等子类型，归运营活动；不把整包称为普通商城目录或英雄远征。
- 战场与竞技包括BattleField、BossBattleField、DuelWnd、CustomFightWnd与积分/结果界面；未把所有模式认作PvP。
- 新模块只表示分类粒度，不代表已经新增公会、交易、邮件、拍卖、房屋、卡牌等业务实现。

## 逐项归类

| 注册身份 / 当前消息 | 模块 | 显示名与边界 | 当前消费链（VA） |
| --- | --- | --- | --- |
| World:58 / S23855 | 聊天与社交 | 分类文本输出（World通道）；仅确认归属，完整操作/字段待核 | dispatch 0x14119b540 → vtable 0x1414c4bd0+528 → consumer 0x140419920；UI：ChannelWnd |
| World:65 / S37873 | 聊天与社交 | 共享索引文本提示（登录／聊天／签到）；仅确认归属，完整操作/字段待核 | dispatch 0x14119baf0 → vtable 0x1414c4bd0+536 → consumer 0x140419970；UI：Login、ChannelWnd、CheckInDaily |
| World:70 / S6656 | 公会 | 公会信息窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14119d0f0 → vtable 0x1414c6c78+208 → consumer 0x14044c460；UI：FamilyInfoWnd |
| World:71 / S31656 | 公会 | 公会信息／公会命令窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14119d320 → vtable 0x1414c6c78+216 → consumer 0x14044c590；UI：ChannelWnd、FamilyInfoWnd、FamilyOrderWnd、FamilyWnd、FunctionMenu、WhisperWnd |
| World:72 / S51555 | 公会 | 公会／公会信息窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14119b260 → vtable 0x1414c6c78+224 → consumer 0x14044d110；UI：ChannelWnd、FamilyWnd、FamilyInfoWnd、FamilyOrderWnd、FamilyRentWnd、FamilyGameWnd、ShopWnd、AddressBookWnd、FunctionMenu、WhisperWnd、FamilyMessageWnd |
| World:73 / S55578 | 公会 | 公会消息窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14119f190 → vtable 0x1414c6c78+232 → consumer 0x14044c7a0；UI：FamilyMessageWnd |
| World:74 / S32324 | 聊天与社交 | 好友信息／屏蔽名单窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14119d880 → vtable 0x1414c6c78+480 → consumer 0x14044eee0；UI：FriendInfoWnd、BlockInfoWnd、AddressBookWnd、TeamWnd、WhisperWnd |
| World:75 / S19908 | 聊天与社交 | 好友信息窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14119e7e0 → vtable 0x1414c6c78+488 → consumer 0x14044cf30；UI：FriendInfoWnd |
| World:76 / S15627 | 战场与竞技 | 战场窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411a3050 → vtable 0x1414c4bd0+1040 → consumer 0x1404147c0；UI：BattleField |
| World:77 / S50114 | 登录鉴权 | 登录窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14119eaa0 → vtable 0x1414c4bd0+160 → consumer 0x1404197b0；UI：Login |
| World:78 / S34512 | 登录鉴权 | 角色选择窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14119eac0 → vtable 0x1414c4bd0+168 → consumer 0x140418c50；UI：Login、SelectCharacterWnd |
| World:84 / S63007 | 公会 | 公会信息窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14119f110 → vtable 0x1414c6c78+496 → consumer 0x14044e3a0；UI：FamilyInfoWnd |
| World:86 / S46230 | 物品使用 | 运营箱包内部奖励资料同步；仅确认归属，完整操作/字段待核 | dispatch 0x1411a0590 → vtable 0x1414c6588+280 → consumer 0x140434c80；UI：NewbieWnd；World S46230完整官服分片重组及0x14051C960存储；外层原物品ID与内部奖励映射，不是商城普通上架目录；[既有证据](../../implementation/items/item-batch-fortune-source-20261009.md) |
| World:87 / S19611 | 商店与商城 | 商城账号已购额度刷新；仅确认归属，完整操作/字段待核 | dispatch 0x1411a2fb0 → vtable 0x1414c6588+304 → consumer 0x140434d90；UI：ItemMall；reader 0x141192FF0 → dispatch 0x1411A2FB0 → slot304 / 0x140434D90 → 0x140515BD0 → ItemMall event329；不是S362上限字段；[既有证据](../../implementation/items/item-mall-quota-refresh-20261013.md) |
| World:91 / S8831 | 登录鉴权 | 服务器列表与连接阶段通知；仅确认归属，完整操作/字段待核 | dispatch 0x1411a0b60 → vtable 0x1414c4bd0+104 → consumer 0x140419430；UI：Login、CharPasswordDlg、SelectCharacterWnd |
| World:92 / S31057 | 公会 | 公会信息窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411a0df0 → vtable 0x1414c6c78+240 → consumer 0x14044b8e0；UI：FamilyInfoWnd |
| World:93 / S44122 | 公会 | 公会命令窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411a1120 → vtable 0x1414c6c78+256 → consumer 0x14044c560；UI：FamilyOrderWnd |
| World:96 / S64363 | 公会 | 公会信息／排行榜窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411a13e0 → vtable 0x1414c6c78+504 → consumer 0x14044ea50；UI：FamilyInfoWnd、RankMainWnd、FamilyRecruitWnd |
| World:97 / S21962 | 角色与属性 | 角色选择窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411a2d80 → vtable 0x1414c4bd0+200 → consumer 0x140418810；UI：SelectCharacterWnd |
| World:98 / S51458 | 登录鉴权 | 二次密码／角色密码窗口状态；仅确认归属，完整操作/字段待核 | dispatch 0x1411a2d60 → vtable 0x1414c4bd0+208 → consumer 0x140418750；UI：Login、SecondPassDlg、CharPasswordDlg |
| World:99 / S10336 | 角色与属性 | 角色选择窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411a2d40 → vtable 0x1414c4bd0+216 → consumer 0x1404198b0；UI：SelectCharacterWnd |
| World:101 / S25427 | 公会 | 公会招募窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411a2b90 → vtable 0x1414c6c78+368 → consumer 0x14044c770；UI：FamilyRecruitWnd |
| World:105 / S21191 | 聊天与社交 | 好友信息窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411a17d0 → vtable 0x1414c6c78+400 → consumer 0x14044cf80；UI：FriendInfoWnd |
| World:106 / S13856 | 角色与属性 | 角色创建额度计数；仅确认归属，完整操作/字段待核 | dispatch 0x1411a1850 → vtable 0x1414c4bd0+1760 → consumer 0x140413960；reader 0x14037FDD0；dispatch 0x1411A1850 → primary slot1760 / 0x140413960 → 0x140330E90/0x140331250；不扩为官服购买或付费规则；[既有证据](../../implementation/character/character-selection-controls-20261011.md) |
| World:107 / S8563 | 签到与运营活动 | 登录奖励／七日活动窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411a28a0 → vtable 0x1414c4bd0+1768 → consumer 0x140413890；UI：LoginReward、SevenDaysWnd、RecommendActivityWnd |
| World:108 / S12082 | 商店与商城 | 商城窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411a2840 → vtable 0x1414c4bd0+1776 → consumer 0x140413910；UI：ItemMall |
| World:109 / S57432 | 公会 | 公会宣战窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411a1ab0 → vtable 0x1414c6c78+872 → consumer 0x140440e30；UI：FamilyWarDeclareWnd |
| World:111 / S44869 | 公会 | 公会宣战窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411a1b70 → vtable 0x1414c6c78+880 → consumer 0x140440630；UI：FamilyWarDeclareWnd |
| World:115 / S1620 | 角色与属性 | 角色选择窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411a2820 → vtable 0x1414c4bd0+1960 → consumer 0x140416b30；UI：SelectCharacterWnd |
| World:116 / S3970 | 签到与运营活动 | 签到窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411a1d00 → vtable 0x1414c4bd0+1968 → consumer 0x14040d170；UI：CheckInDaily |
| World:117 / S33185 | 签到与运营活动 | 签到窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411a1d20 → vtable 0x1414c4bd0+1976 → consumer 0x140417ff0；UI：CheckInDaily |
| World:119 / S37168 | 背包与装备 | 背包与装备窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411a1d40 → vtable 0x1414c6588+128 → consumer 0x14042e530；UI：CharBagPreview、CharBankPreview |
| World:120 / S45601 | 公会 | 公会游戏窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14119a940 → vtable 0x1414c6c78+408 → consumer 0x14044bc10；UI：FamilyGameWnd、PointNotifyWnd |
| World:121 / S17758 | 公会 | 公会游戏窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411a1f80 → vtable 0x1414c6c78+416 → consumer 0x14044c430；UI：FamilyGameWnd |
| World:122 / S26258 | 聊天与社交 | 位置密语通知；仅确认归属，完整操作/字段待核 | dispatch 0x1411a2210 → vtable 0x1414c6c78+72 → consumer 0x14044e030；UI：ChannelWnd；[既有证据](../../../protocols/chat-messages.18.0.1.58.md) |
| World:123 / S64839 | 聊天与社交 | 分类文本窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14119ac70 → vtable 0x1414c6c78+80 → consumer 0x14044b3c0；UI：ChannelWnd |
| World:125 / S60794 | 聊天与社交 | 向量文本输出／特殊日志分支；仅确认归属，完整操作/字段待核 | dispatch 0x1411a22e0 → vtable 0x1414c4bd0+544 → consumer 0x140419ba0；UI：ChannelWnd |
| World:130 / S46458 | 商店与商城 | 英雄远征奖励目录；仅确认归属，完整操作/字段待核 | dispatch 0x1411a31f0 → vtable 0x1414c4bd0+2064 → consumer 0x140416a60；UI：ConsumeFortuneBagWnd；[既有证据](../../implementation/items/item-mall-activities-capture-20261011.md) |
| World:131 / S38570 | 商店与商城 | 英雄远征查询缓存标量；仅确认归属，完整操作/字段待核 | dispatch 0x1411a3210 → vtable 0x1414c4bd0+2072 → consumer 0x140416a90；UI：ConsumeFortuneBagWnd；[既有证据](../../implementation/items/item-mall-activities-capture-20261011.md) |
| World:132 / S3391 | 商店与商城 | 英雄远征暂存通知；仅确认归属，完整操作/字段待核 | dispatch 0x1411a3230 → vtable 0x1414c4bd0+2080 → consumer 0x140416b00；UI：ConsumeFortuneBagStorageBag；[既有证据](../../implementation/items/item-mall-activities-capture-20261011.md) |
| World:133 / S56218 | 商店与商城 | 英雄远征演出序列；仅确认归属，完整操作/字段待核 | dispatch 0x1411a3250 → vtable 0x1414c4bd0+2088 → consumer 0x140416ad0；UI：ConsumeFortuneBagWnd；[既有证据](../../implementation/items/item-mall-activities-capture-20261011.md) |
| World:135 / S47484 | 签到与运营活动 | 共享活动流（Radar／成长基金／促销）；仅确认归属，完整操作/字段待核 | dispatch 0x1411a33f0 → vtable 0x1414c4bd0+2120 → consumer 0x1404198e0；[既有证据](../../implementation/items/item-mall-activities-capture-20261011.md) |
| World:137 / S13816 | 签到与运营活动 | 限时活动窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411a37f0 → vtable 0x1414c6588+952 → consumer 0x140435350；UI：LimitedTimeWnd |
| Zone:146 / C63028 | 任务 | 任务追踪选择保存；仅确认归属，完整操作/字段待核 | ；u32数量+逐项u32身份/u8类型；客户端追踪最多十项，类型1已接/2可接；不借背包整理同号推定；[既有证据](../../../protocols/quests.18.0.1.58.md) |
| Zone:451 / S61615 | 效果与Buff | Buff／自身效果时长窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411687b0 → vtable 0x1414c4bd0+728 → consumer 0x14040a430；UI：BuffWnd、TargetInfoWnd、BuffSelfTimeWnd、StaffTacticWnd |
| Zone:453 / S11905 | 背包与装备 | 背包窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116d500 → vtable 0x1414c6588+64 → consumer 0x1404300f0；UI：InventoryWndV2 |
| Zone:458 / S9327 | 商店与商城 | 商店窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116d620 → vtable 0x1414c6588+328 → consumer 0x140432760；UI：ShopWnd |
| Zone:468 / S10753 | 组队与招募 | 伤害统计／副本组队窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116d6b0 → vtable 0x1414c6c78+88 → consumer 0x140447d70；UI：ChannelWnd、DPSWnd、DungeonGroupWnd |
| Zone:469 / S25477 | 组队与招募 | 队伍窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116d6d0 → vtable 0x1414c6c78+96 → consumer 0x1404475a0；UI：TeamWnd |
| Zone:470 / S55834 | 组队与招募 | 队伍窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116d6f0 → vtable 0x1414c6c78+104 → consumer 0x1404476e0；UI：TeamWnd、ChannelWnd、NotifyWnd |
| Zone:474 / S45412 | 组队与招募 | 副本组队／队伍窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116d8e0 → vtable 0x1414c6c78+112 → consumer 0x140446cd0；UI：DungeonGroupWnd、TeamWnd、ChannelWnd、DPSWnd、BattleTeamReady |
| Zone:475 / S54750 | 战斗与目标 | 伤害统计窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116d900 → vtable 0x1414c6c78+120 → consumer 0x140448270；UI：DPSWnd |
| Zone:481 / S47852 | 玩家交易 | 交易窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116dd20 → vtable 0x1414c6588+136 → consumer 0x140433fc0；UI：TradeWnd |
| Zone:482 / S55907 | 玩家交易 | 交易窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116dd50 → vtable 0x1414c6588+144 → consumer 0x140434060；UI：TradeWnd |
| Zone:483 / S48927 | 玩家交易 | 交易窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116dd80 → vtable 0x1414c6588+152 → consumer 0x140433c70；UI：TradeWnd |
| Zone:484 / S56224 | 玩家交易 | 交易窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116ddb0 → vtable 0x1414c6588+160 → consumer 0x140433f40；UI：TradeWnd |
| Zone:485 / S62999 | 玩家交易 | 交易窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116dde0 → vtable 0x1414c6588+168 → consumer 0x140433d00；UI：TradeWnd |
| Zone:486 / S22693 | 玩家交易 | 交易窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116de10 → vtable 0x1414c6588+176 → consumer 0x140433ea0；UI：TradeWnd |
| Zone:487 / S6505 | 玩家交易 | 交易窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116de40 → vtable 0x1414c6588+184 → consumer 0x140433ed0；UI：TradeWnd |
| Zone:488 / S53439 | 玩家交易 | 交易窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116de70 → vtable 0x1414c6588+192 → consumer 0x140433e70；UI：TradeWnd |
| Zone:489 / S60655 | 玩家交易 | 交易窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116dea0 → vtable 0x1414c6588+208 → consumer 0x140433d50；UI：TradeWnd、InventoryWndV2 |
| Zone:490 / S56120 | 玩家交易 | 交易窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116ded0 → vtable 0x1414c6588+216 → consumer 0x140433de0；UI：InventoryWndV2、ChannelWnd、TradeWnd |
| Zone:496 / S49345 | 公会 | 公会信息／公会窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116dff0 → vtable 0x1414c6c78+168 → consumer 0x14043d9c0；UI：FamilyInfoWnd、FamilyWnd、FamilyRecruitWnd、FamilyWarDeclareWnd |
| Zone:497 / S40742 | 公会 | 公会信息／NPC对话窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116e050 → vtable 0x1414c6c78+176 → consumer 0x14043f950；UI：FamilyInfoWnd、NpcTalkWnd |
| Zone:506 / S52368 | 背包与装备 | 仓库／背包窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116e4a0 → vtable 0x1414c6588+368 → consumer 0x14042f880；UI：StorageUI、InventoryWndV2 |
| Zone:508 / S14422 | 背包与装备 | 仓库窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116e810 → vtable 0x1414c6588+392 → consumer 0x140432340；UI：StorageUI、FunctionWnd |
| Zone:519 / S51255 | 背包与装备 | 仓库窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116ef60 → vtable 0x1414c6588+408 → consumer 0x1404327e0；UI：StorageUI |
| Zone:520 / S27145 | 摆摊 | 摊位窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116ef90 → vtable 0x1414c6588+720 → consumer 0x140434650；UI：StallUI |
| Zone:521 / S11370 | 摆摊 | 摊位购买窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116efc0 → vtable 0x1414c6588+728 → consumer 0x1404346e0；UI：StallBuy |
| Zone:522 / S10845 | 摆摊 | 摊位窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116eff0 → vtable 0x1414c6588+736 → consumer 0x140434710；UI：ChannelWnd、StallUI |
| Zone:523 / S24215 | 摆摊 | 摊位／摊位购买窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116f020 → vtable 0x1414c6588+744 → consumer 0x140434930；UI：StallUI、StallBuy |
| Zone:535 / S15521 | 组队与招募 | 队伍窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116f240 → vtable 0x1414c6c78+152 → consumer 0x140448210；UI：TeamWnd |
| Zone:536 / S14600 | 场景与初始化 | 传送窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116f270 → vtable 0x1414c4bd0+520 → consumer 0x14040bd10；UI：TransportWnd |
| Zone:537 / S60438 | 玩家交易 | 交易窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116f2a0 → vtable 0x1414c6588+200 → consumer 0x140433f10；UI：TradeWnd |
| Zone:538 / S43068 | 玩家交易 | 交易窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116f2d0 → vtable 0x1414c6588+232 → consumer 0x1404340d0；UI：TradeWnd |
| Zone:540 / S13263 | 称号 | 称号窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116f360 → vtable 0x1414c5cf0+208 → consumer 0x140427ec0；UI：AppellationWnd、FastSwitchWnd |
| Zone:542 / S30347 | 邮件 | 邮件列表／邮件阅读窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116f3f0 → vtable 0x1414c6588+464 → consumer 0x1404308d0；UI：NewMailListWnd、NewMailWnd |
| Zone:543 / S808 | 邮件 | 邮件列表／邮件阅读窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116f420 → vtable 0x1414c6588+456 → consumer 0x140430790；UI：NewMailListWnd、NewMailWnd |
| Zone:544 / S64428 | 邮件 | 邮件列表窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116f450 → vtable 0x1414c6588+472 → consumer 0x140430a30；UI：NewMailListWnd |
| Zone:545 / S35286 | 邮件 | 邮件列表窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116f480 → vtable 0x1414c6588+432 → consumer 0x140430660；UI：NewMailListWnd |
| Zone:546 / S48429 | 邮件 | 邮件发送窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116f4b0 → vtable 0x1414c6588+504 → consumer 0x140430c50；UI：NewMailSendWnd |
| Zone:547 / S9248 | 邮件 | 邮件列表窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116f4e0 → vtable 0x1414c6588+480 → consumer 0x140430ad0；UI：NotifyWnd、NewMailListWnd |
| Zone:548 / S63471 | 邮件 | 邮件列表窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116f510 → vtable 0x1414c6588+448 → consumer 0x140430710；UI：NewMailListWnd |
| Zone:549 / S32492 | 邮件 | 邮件列表窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116f540 → vtable 0x1414c6588+440 → consumer 0x1404306c0；UI：NewMailListWnd |
| Zone:552 / S13093 | 邮件 | 邮件列表窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116f5b0 → vtable 0x1414c6588+512 → consumer 0x140430c10；UI：NewMailListWnd |
| Zone:556 / S62569 | 源神 | 源神对话窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116f650 → vtable 0x1414c4bd0+856 → consumer 0x140408430；UI：EudemonTalkWnd |
| Zone:561 / S53756 | 拍卖 | 拍卖买入窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116f7a0 → vtable 0x1414c6588+584 → consumer 0x14042e100；UI：AuctionBuyWnd |
| Zone:562 / S47698 | 拍卖 | 拍卖买入窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116f7d0 → vtable 0x1414c6588+592 → consumer 0x14042e270；UI：AuctionBuyWnd |
| Zone:563 / S15304 | 拍卖 | 拍卖卖出窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116f800 → vtable 0x1414c6588+600 → consumer 0x14042e2d0；UI：AuctionSellWnd |
| Zone:564 / S58264 | 拍卖 | 拍卖卖出窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116f830 → vtable 0x1414c6588+608 → consumer 0x14042e360；UI：AuctionSellWnd |
| Zone:565 / S6499 | 拍卖 | 拍卖卖出窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116f860 → vtable 0x1414c6588+616 → consumer 0x14042e4c0；UI：AuctionSellWnd |
| Zone:566 / S60160 | 拍卖 | 拍卖主窗口窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116f890 → vtable 0x1414c6588+624 → consumer 0x14042e310；UI：AuctionWnd |
| Zone:573 / S8483 | 角色与属性 | 当前职业／队伍窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116f9e0 → vtable 0x1414c5cf0+248 → consumer 0x1404276b0；UI：FunctionWnd、JobCurrentWnd、TeamWnd |
| Zone:579 / S43698 | 效果与Buff | Buff／自身效果时长窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116faf0 → vtable 0x1414c4bd0+736 → consumer 0x140409d10；UI：BuffWnd、BuffSelfTimeWnd、ChannelWnd |
| Zone:585 / S10526 | 战场与竞技 | 决斗窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116fb80 → vtable 0x1414c5cf0+280 → consumer 0x140420240；UI：DuelWnd |
| Zone:586 / S49 | 战场与竞技 | 决斗窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116fbb0 → vtable 0x1414c5cf0+288 → consumer 0x140420290；UI：ChannelWnd、DuelWnd |
| Zone:587 / S31106 | 战场与竞技 | 决斗窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116fbe0 → vtable 0x1414c5cf0+296 → consumer 0x140420120；UI：DuelWnd |
| Zone:588 / S15204 | 战场与竞技 | 决斗窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116fc10 → vtable 0x1414c5cf0+304 → consumer 0x1404205f0；UI：ReviveMenuUI、NotifyWnd、ChannelWnd、DuelWnd |
| Zone:589 / S58766 | 房屋与庄园 | 房屋消息窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116fc40 → vtable 0x1414c4bd0+960 → consumer 0x14040a620；UI：HouseMessageWnd |
| Zone:613 / S51169 | 角色与属性 | 职业列表窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411702c0 → vtable 0x1414c5cf0+360 → consumer 0x1404251f0；UI：JobListWnd |
| Zone:626 / S17971 | NPC对话 | NPC对话窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411704a0 → vtable 0x1414c6c78+248 → consumer 0x14040a5f0；UI：NpcTalkWnd |
| Zone:637 / S24346 | 商店与商城 | 商店窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141170d60 → vtable 0x1414c6588+336 → consumer 0x14042e7d0；UI：ShopWnd |
| Zone:641 / S45942 | 组队与招募 | 队伍窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141170df0 → vtable 0x1414c6c78+600 → consumer 0x14043d900；UI：TeamWnd |
| Zone:643 / S53423 | 组队与招募 | 招募／队伍通知窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141170dc0 → vtable 0x1414c6c78+592 → consumer 0x140448a90；UI：RecruitWnd、TeamTransNotify |
| Zone:644 / S10235 | 组队与招募 | 队伍窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141170e20 → vtable 0x1414c4bd0+768 → consumer 0x140412800；UI：TeamWnd |
| Zone:648 / S48599 | 排行榜 | 排行榜窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141170f10 → vtable 0x1414c4bd0+1192 → consumer 0x1404115f0；UI：RankMainWnd |
| Zone:649 / S32203 | 战斗与目标 | 伤害统计窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141170f40 → vtable 0x1414c5cf0+264 → consumer 0x140422680；UI：DPSWnd |
| Zone:654 / S57711 | 战场与竞技 | 战场／战场等待窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141171090 → vtable 0x1414c6c78+648 → consumer 0x1404417b0；UI：BattleField、BattleWaitLine |
| Zone:655 / S44045 | 战场与竞技 | 战场窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411710c0 → vtable 0x1414c4bd0+1296 → consumer 0x14040a5b0；UI：BattleField |
| Zone:656 / S40846 | 战场与竞技 | 战场窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411710f0 → vtable 0x1414c4bd0+1288 → consumer 0x140407c20；UI：BattleField |
| Zone:657 / S32230 | 战场与竞技 | 战场积分／战斗结果窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141168150 → vtable 0x1414c4bd0+1304 → consumer 0x140407c80；UI：BattlePointInfo、BattleResult |
| Zone:658 / S8393 | 战场与竞技 | 战场窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141171120 → vtable 0x1414c4bd0+1312 → consumer 0x140406300；UI：BattleField |
| Zone:660 / S52387 | 房屋与庄园 | 房屋列表窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411708b0 → vtable 0x1414c6c78+664 → consumer 0x140446a70；UI：HouseList |
| Zone:662 / S2841 | 房屋与庄园 | 房屋列表／房屋仓库窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141170930 → vtable 0x1414c6c78+680 → consumer 0x140442e00；UI：HouseList、HouseStorage |
| Zone:663 / S64745 | 房屋与庄园 | 房屋控制／房屋仓库窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141170960 → vtable 0x1414c6c78+688 → consumer 0x140446bc0；UI：HouseControl、HouseStorage |
| Zone:664 / S56632 | 房屋与庄园 | 房屋控制窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141170990 → vtable 0x1414c6c78+656 → consumer 0x140443bf0；UI：HouseControl、RadarUI、ChannelWnd |
| Zone:665 / S27194 | 房屋与庄园 | 房屋仓库窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411709c0 → vtable 0x1414c6c78+696 → consumer 0x14044abb0；UI：HouseStorage |
| Zone:683 / S23582 | NPC对话 | NPC对话窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141171760 → vtable 0x1414c4bd0+1480 → consumer 0x14040a5f0；UI：NpcTalkWnd |
| Zone:692 / S51344 | 组队与招募 | 随机组队窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141172090 → vtable 0x1414c6c78+632 → consumer 0x140443870；UI：RandomTeam |
| Zone:708 / S17902 | 组队与招募 | 寻找队伍窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141173900 → vtable 0x1414c5cf0+512 → consumer 0x14042a8f0；dispatch 0x141173900 → vtable 0x1414c5cf0+528 → consumer 0x14042a600；UI：SearchTeamWnd |
| Zone:709 / S57272 | 场景事件 | 区域触发窗口通知；仅确认归属，完整操作/字段待核 | dispatch 0x141173950 → vtable 0x1414c5cf0+520 → consumer 0x1404243e0；UI：TriggerAreaWnd |
| Zone:714 / S28991 | 公会 | 公会农场／公会作物窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141173a40 → vtable 0x1414c4bd0+1584 → consumer 0x14040ca40；UI：FamilyFarmWnd、FamilyCropWnd |
| Zone:715 / S41063 | 公会 | 公会作物／公会农场窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141173a70 → vtable 0x1414c4bd0+1592 → consumer 0x14040c180；UI：FamilyCropWnd、FamilyFarmWnd |
| Zone:723 / S1307 | 邮件 | 邮件列表窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141173cb0 → vtable 0x1414c6588+520 → consumer 0x140430c80；UI：NewMailListWnd |
| Zone:726 / S33570 | 聊天与社交 | 好友信息窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141173d70 → vtable 0x1414c6c78+824 → consumer 0x140441710；UI：FriendInfoWnd |
| Zone:732 / S3381 | 角色与属性 | 英雄技能窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141173e30 → vtable 0x1414c5cf0+568 → consumer 0x140427580；UI：SkillHeroWnd、FunctionWnd |
| Zone:737 / S27701 | 聊天与社交 | 通讯录窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141173ec0 → vtable 0x1414c6588+528 → consumer 0x140430cb0；UI：AddressBookWnd |
| Zone:740 / S15627 | 战场与竞技 | 战场窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141173f80 → vtable 0x1414c4bd0+1032 → consumer 0x1404170c0；UI：BattleField |
| Zone:749 / S50975 | 组队与招募 | 入队申请窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411741b0 → vtable 0x1414c6c78+640 → consumer 0x1404467d0；UI：ChannelWnd、TeamApply |
| Zone:762 / S45404 | 战场与竞技 | 战斗结果／战场积分窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141168670 → vtable 0x1414c4bd0+1696 → consumer 0x14040cbf0；UI：BattleResult、BattlePointInfo |
| Zone:764 / S6859 | 副本与挑战 | 天空塔窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141174e60 → vtable 0x1414c4bd0+1744 → consumer 0x1404145a0；UI：SkyTower |
| Zone:765 / S61618 | 成就 | 成就／徽章窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116ff90 → vtable 0x1414c6c78+560 → consumer 0x14043d320；UI：AchievementWnd、BadgeWnd |
| Zone:768 / S48303 | 成就 | 徽章窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141174ef0 → vtable 0x1414c5cf0+672 → consumer 0x140428380；UI：BadgeWnd |
| Zone:769 / S11821 | 成就 | 他人徽章窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141174f20 → vtable 0x1414c4bd0+1024 → consumer 0x14040e980；UI：OtherBadgeWnd |
| Zone:774 / S3777 | 战场与竞技 | 战斗结果窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141174f80 → vtable 0x1414c4bd0+1328 → consumer 0x140406460；UI：BattleResult |
| Zone:775 / S38890 | 战场与竞技 | 战场积分窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141174fb0 → vtable 0x1414c4bd0+1336 → consumer 0x140406290；UI：BattlePointInfo |
| Zone:778 / S54203 | 战场与竞技 | 战场积分窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141175090 → vtable 0x1414c4bd0+1368 → consumer 0x1404170f0；UI：BattlePointInfo |
| Zone:779 / S28549 | 商店与商城 | 商城窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411750c0 → vtable 0x1414c5cf0+416 → consumer 0x140423550；UI：ItemMall |
| Zone:780 / S48174 | 组队与招募 | 好友信息／队伍窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411750f0 → vtable 0x1414c6c78+832 → consumer 0x140448f70；UI：FriendInfoWnd、TeamWnd |
| Zone:783 / S37227 | 战斗与目标 | 法书战术窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141175150 → vtable 0x1414c5cf0+696 → consumer 0x14041e5d0；UI：BookTacticWnd |
| Zone:784 / S49261 | 战斗与目标 | 双枪战术窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141175180 → vtable 0x1414c5cf0+712 → consumer 0x1404235b0；UI：GunTacticWnd |
| Zone:795 / S4641 | 卡牌 | 卡牌／卡牌升级窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141175200 → vtable 0x1414c4bd0+1808 → consumer 0x1404183a0；dispatch 0x141175200 → vtable 0x1414c4bd0+1816 → consumer 0x140418420；dispatch 0x141175200 → vtable 0x1414c4bd0+1792 → consumer 0x140407490；dispatch 0x141175200 → vtable 0x1414c4bd0+1800 → consumer 0x140405c80；dispatch 0x141175200 → vtable 0x1414c4bd0+1824 → consumer 0x1404184d0；UI：CardWnd、CardUpgradeWnd、FunctionMenu |
| Zone:796 / S31659 | 卡牌 | 卡牌棋盘窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411752a0 → vtable 0x1414c4bd0+1840 → consumer 0x1404071b0；UI：CardBoardWnd |
| Zone:797 / S54637 | 卡牌 | 卡牌棋盘窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411752d0 → vtable 0x1414c4bd0+1832 → consumer 0x140407250；UI：CardBoardWnd |
| Zone:798 / S18344 | 卡牌 | 卡牌窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141175300 → vtable 0x1414c5cf0+792 → consumer 0x14041db30；dispatch 0x141175300 → vtable 0x1414c5cf0+784 → consumer 0x14041da90；dispatch 0x141175300 → vtable 0x1414c5cf0+768 → consumer 0x14041dac0；dispatch 0x141175300 → vtable 0x1414c5cf0+800 → consumer 0x14041dba0；dispatch 0x141175300 → vtable 0x1414c5cf0+776 → consumer 0x14041db60；dispatch 0x141175300 → vtable 0x1414c5cf0+808 → consumer 0x14041dbe0；UI：CardWnd |
| Zone:799 / S39012 | 卡牌 | 卡牌窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411753c0 → vtable 0x1414c4bd0+1848 → consumer 0x140407400；UI：CardWnd |
| Zone:800 / S32165 | 邮件 | 邮件列表窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141175480 → vtable 0x1414c6588+536 → consumer 0x14042d7c0；UI：NewMailListWnd |
| Zone:801 / S897 | 邮件 | 邮件列表窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411754e0 → vtable 0x1414c6588+544 → consumer 0x14042d820；UI：NewMailListWnd |
| Zone:802 / S46218 | 邮件 | 邮件列表窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411754b0 → vtable 0x1414c6588+552 → consumer 0x14042d870；UI：NewMailListWnd |
| Zone:803 / S59711 | 邮件 | 邮件列表／邮件阅读窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141175420 → vtable 0x1414c6588+560 → consumer 0x14042d8f0；UI：NewMailListWnd、NewMailWnd |
| Zone:804 / S34395 | 邮件 | 邮件列表窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141175450 → vtable 0x1414c6588+568 → consumer 0x14042db30；UI：NewMailListWnd |
| Zone:807 / S14981 | 卡牌 | 卡牌棋盘窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411753f0 → vtable 0x1414c4bd0+1856 → consumer 0x140407370；UI：CardBoardWnd |
| Zone:814 / S1109 | 源神 | 源神喂食窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141175a20 → vtable 0x1414c4bd0+896 → consumer 0x140408e30；UI：EudemonFeedWnd |
| Zone:824 / S63916 | 聊天与社交 | 情侣窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141175b40 → vtable 0x1414c6c78+864 → consumer 0x14043eac0；UI：CoupleWnd |
| Zone:825 / S11130 | 聊天与社交 | 好友信息／任务追踪窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141175b70 → vtable 0x1414c6c78+856 → consumer 0x14043eb10；UI：FriendInfoWnd、WhisperWnd、QuestTraceWnd、ChannelWnd、CoupleWnd |
| Zone:831 / S33080 | 聊天与社交 | 送花窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141175c90 → vtable 0x1414c5cf0+840 → consumer 0x14042a500；UI：GiftFlowerWnd |
| Zone:832 / S24743 | 战场与竞技 | 战场积分窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141174fe0 → vtable 0x1414c4bd0+1344 → consumer 0x140406180；UI：BattlePointInfo |
| Zone:833 / S52456 | 战场与竞技 | 战场积分窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141175010 → vtable 0x1414c4bd0+1352 → consumer 0x140406220；UI：ChannelWnd、BattlePointInfo |
| Zone:836 / S64447 | 战场与竞技 | 战场积分窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141174240 → vtable 0x1414c4bd0+1704 → consumer 0x14040cbb0；UI：BattlePointInfo |
| Zone:837 / S7146 | 战场与竞技 | 战场积分窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141174270 → vtable 0x1414c4bd0+1712 → consumer 0x14040cb70；UI：BattlePointInfo |
| Zone:838 / S30760 | 排行榜 | 排行榜窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141175cc0 → vtable 0x1414c4bd0+1200 → consumer 0x140412420；UI：RankMainWnd |
| Zone:841 / S37475 | 房屋与庄园 | 房屋列表窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141170a30 → vtable 0x1414c6c78+704 → consumer 0x140448bc0；UI：HouseList |
| Zone:842 / S19479 | 房屋与庄园 | 房屋列表窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141170a60 → vtable 0x1414c6c78+712 → consumer 0x140442dc0；UI：HouseList |
| Zone:849 / S31082 | 副本与挑战 | 天空塔窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141174e90 → vtable 0x1414c4bd0+1752 → consumer 0x140414550；UI：SkyTower |
| Zone:850 / S56939 | 房屋与庄园 | 房屋消息窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141170b20 → vtable 0x1414c6c78+744 → consumer 0x140441b70；UI：HouseMessageWnd |
| Zone:854 / S4446 | 称号 | 称号窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141175fa0 → vtable 0x1414c5cf0+872 → consumer 0x140425320；UI：AppellationWnd |
| Zone:858 / S15835 | 战场与竞技 | 自定义战斗窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141176010 → vtable 0x1414c4bd0+1048 → consumer 0x140416b90；UI：CustomFightWnd |
| Zone:859 / S55363 | 战场与竞技 | 战斗结果窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141176040 → vtable 0x1414c4bd0+1056 → consumer 0x140416bc0；UI：BattleResult |
| Zone:861 / S14828 | 战场与竞技 | 自定义战斗窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141176090 → vtable 0x1414c6c78+888 → consumer 0x14044f470；UI：CustomFightWnd |
| Zone:862 / S4504 | 公会 | 公会捐献窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411760b0 → vtable 0x1414c6c78+896 → consumer 0x140448b80；UI：FamilyDonateWnd |
| Zone:863 / S36075 | 房屋与庄园 | 房屋农场／房屋矿场窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141170bb0 → vtable 0x1414c6588+800 → consumer 0x14042f4c0；UI：HouseFarmWnd、HouseMineWnd |
| Zone:867 / S43732 | 任务 | 任务记录窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141176130 → vtable 0x1414c4bd0+1952 → consumer 0x140405900；UI：MissionLog、ChannelWnd |
| Zone:871 / S2932 | 房屋与庄园 | 房屋农场窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141170c10 → vtable 0x1414c6c78+768 → consumer 0x14044a880；UI：HouseFarmWnd |
| Zone:872 / S65316 | 战斗与目标 | 长枪战术窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411761f0 → vtable 0x1414c5cf0+880 → consumer 0x140429340；UI：LanceTacticWnd |
| Zone:873 / S8305 | 房屋与庄园 | 房屋矿场窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141170c40 → vtable 0x1414c6c78+912 → consumer 0x140442540；UI：HouseMineWnd |
| Zone:885 / S3102 | 公会 | 公会抽奖窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141176560 → vtable 0x1414c6588+840 → consumer 0x14042fe50；UI：FamilyGamble |
| Zone:886 / S54470 | 公会 | 公会抽奖窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141176590 → vtable 0x1414c4bd0+1984 → consumer 0x140417060；UI：FamilyGamble |
| Zone:888 / S51698 | 战斗与目标 | 竖琴战术窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411765f0 → vtable 0x1414c5cf0+928 → consumer 0x14042a540；UI：GuitarTacticWnd |
| Zone:900 / S51104 | 签到与运营活动 | 签到窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411767d0 → vtable 0x1414c4bd0+2040 → consumer 0x14040d1c0；UI：CheckInDaily |
| Zone:903 / S57506 | 战场与竞技 | 战场窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141176830 → vtable 0x1414c4bd0+1552 → consumer 0x1404062d0；UI：BattleField |
| Zone:904 / S3249 | 战场与竞技 | 战斗队伍准备窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141173f50 → vtable 0x1414c6c78+616 → consumer 0x1404487f0；UI：BattleTeamReady |
| Zone:905 / S54853 | 战场与竞技 | 战场窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141176860 → vtable 0x1414c4bd0+1560 → consumer 0x140406300；UI：BattleField |
| Zone:906 / S11562 | 战场与竞技 | 战场窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141176890 → vtable 0x1414c4bd0+1568 → consumer 0x1404063b0；UI：BattleField |
| Zone:914 / S49003 | 签到与运营活动 | 签到窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141176b10 → vtable 0x1414c5cf0+952 → consumer 0x14042b390；UI：CheckInDaily |
| Zone:915 / S20624 | 角色与属性 | 他人技能窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141176b40 → vtable 0x1414c4bd0+1016 → consumer 0x14040ea10；UI：OtherSkillWnd |
| Zone:917 / S33202 | 房屋与庄园 | 房屋设计窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141170c70 → vtable 0x1414c6c78+784 → consumer 0x140449c10；UI：HouseDesign |
| Zone:918 / S60944 | 房屋与庄园 | 房屋设计窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141170ca0 → vtable 0x1414c6c78+792 → consumer 0x140446ad0；UI：HouseDesignWnd |
| Zone:920 / S37132 | 商店与商城 | 商城窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141176c40 → vtable 0x1414c4bd0+1408 → consumer 0x140414460；UI：ItemMall |
| Zone:924 / S62969 | 战斗与目标 | 计时／伤害排行窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141176be0 → vtable 0x1414c4bd0+2048 → consumer 0x140414080；UI：Timer、RankDamageWnd |
| Zone:925 / S45454 | 副本与挑战 | 排行榜／命运塔窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141176d00 → vtable 0x1414c4bd0+1208 → consumer 0x140415310；UI：RankMainWnd、FateTowerWnd |
| Zone:926 / S3662 | 称号 | 称号窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x14116f3c0 → vtable 0x1414c5cf0+232 → consumer 0x14041ee50；UI：AppellationWnd |
| Zone:938 / S22778 | 背包与装备 | 背包窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141176ed0 → vtable 0x1414c6588+928 → consumer 0x1404319a0；UI：InventoryWndV2 |
| Zone:939 / S36959 | 邮件 | 邮件列表窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141176ef0 → vtable 0x1414c6588+488 → consumer 0x140431a70；UI：NewMailListWnd |
| Zone:940 / S29090 | 邮件 | 邮件列表窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141176f20 → vtable 0x1414c6588+496 → consumer 0x1404319d0；UI：NewMailListWnd |
| Zone:941 / S2738 | 组队与招募 | 队伍窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141176f50 → vtable 0x1414c6c78+624 → consumer 0x140447370；UI：TeamWnd |
| Zone:945 / S20659 | 任务 | 任务追踪刷新事件1304；仅确认归属，完整操作/字段待核 | dispatch 0x141176fe0 → vtable 0x1414c5cf0+1000 → consumer 0x14041d910；UI：QuestTraceWnd |
| Zone:947 / S45377 | 签到与运营活动 | 季票窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141177040 → vtable 0x1414c5cf0+1016 → consumer 0x140425750；UI：SeasonPassWnd |
| Zone:948 / S20174 | 签到与运营活动 | 季票窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141177070 → vtable 0x1414c5cf0+1024 → consumer 0x14042ab30；UI：SeasonPassWnd、FunctionMenu |
| Zone:952 / S49599 | 签到与运营活动 | 七日活动窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411773d0 → vtable 0x1414c4bd0+2096 → consumer 0x140417ed0；UI：SevenDaysWnd |
| Zone:953 / S35975 | 签到与运营活动 | 七日活动窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141177400 → vtable 0x1414c4bd0+2104 → consumer 0x140417f20；UI：SevenDaysWnd、RadarUI |
| Zone:954 / S44010 | 商店与商城 | 商城窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141177430 → vtable 0x1414c4bd0+1136 → consumer 0x140417f90；UI：ItemMall |
| Zone:961 / S63532 | 任务 | 任务追踪刷新事件1305；仅确认归属，完整操作/字段待核 | dispatch 0x141177560 → vtable 0x1414c5cf0+1080 → consumer 0x14041d940；UI：QuestTraceWnd |
| Zone:962 / S34466 | 武器专精 | 自身演员专精窗口状态集合；仅确认归属，完整操作/字段待核 | dispatch 0x141177590 → vtable 0x1414c5cf0+1088 → consumer 0x14042af50；UI：WeaponExpertWnd |
| Zone:963 / S7263 | 武器专精 | 自身演员专精窗口通知；仅确认归属，完整操作/字段待核 | dispatch 0x1411775c0 → vtable 0x1414c5cf0+1096 → consumer 0x14042b8a0；UI：WeaponExpertWnd |
| Zone:965 / S18015 | 签到与运营活动 | 通行证窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141177620 → vtable 0x1414c4bd0+2128 → consumer 0x140416bf0；UI：DaypassWnd |
| Zone:966 / S16098 | 签到与运营活动 | 通行证窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141177650 → vtable 0x1414c4bd0+2136 → consumer 0x140416c40；UI：DaypassWnd |
| Zone:969 / S14257 | NPC对话 | NPC对话窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411776e0 → vtable 0x1414c4bd0+2160 → consumer 0x140410970；UI：NpcTalkWnd |
| Zone:970 / S31483 | 副本与挑战 | 区域触发／副本组队窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141177700 → vtable 0x1414c5cf0+1120 → consumer 0x140424390；UI：TriggerAreaWnd、DungeonGroupWnd |
| Zone:971 / S14866 | 副本与挑战 | 副本组队／区域触发窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141173f20 → vtable 0x1414c6c78+928 → consumer 0x140448610；UI：DungeonGroupWnd、TriggerAreaWnd |
| Zone:973 / S29713 | 副本与挑战 | 区域触发／副本组队窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141177730 → vtable 0x1414c5cf0+1128 → consumer 0x140420be0；UI：TriggerAreaWnd、DungeonGroupWnd |
| Zone:977 / S18244 | 签到与运营活动 | 限时活动窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411784e0 → vtable 0x1414c4bd0+2168 → consumer 0x1404182e0；UI：LimitedTimeWnd |
| Zone:978 / S37565 | 副本与挑战 | 副本扫荡窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141178600 → vtable 0x1414c4bd0+2176 → consumer 0x140414140；UI：DungeonSweepWnd |
| Zone:983 / S28752 | 战场与竞技 | Boss战场窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x1411786f0 → vtable 0x1414c4bd0+1736 → consumer 0x14041a060；UI：BossBattleField |
| Zone:985 / S57442 | 商店与商城 | 商城窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141178750 → vtable 0x1414c5cf0+400 → consumer 0x14042a6a0；UI：ItemMall、ChannelWnd |
| Zone:986 / S47834 | 副本与挑战 | 命运塔计时／命运塔窗口通知（操作待核）；仅确认归属，完整操作/字段待核 | dispatch 0x141178780 → vtable 0x1414c5cf0+1176 → consumer 0x140421410；UI：FateTowerTimer、FateTowerWnd |

## 保留待识别的本轮边界

- Zone:425/S9636：更新共享缓存，只在type17分支刷新DungeonGroupWnd，整体类型职责未闭合。
- Zone:875/S64622：更新共用键值状态并刷新多个窗口，不能只因WeaponExpertWnd出现在末尾就归为专精。
- Zone:541/S21451：动态窗口分支及CardWnd分支并存，整体获得/解锁类型尚待核。
- Zone:638/S554：共享缓存与多界面/技能副作用未闭合，不据EquipmentWnd/SkillMainWnd命名为职业切换。
- Zone:771/S63860：HouseColorWnd与EquipmentWnd分流，染色/模型对象及主职责尚待核，不仅按House前缀归房屋。
- World:56/S12767、其余no-op和仅复制无名缓存的项继续待识别，不把空实现视为成功业务。
- 其余仅有通用FunctionWnd、TargetInfoWnd、ChannelWnd或不明确对象缓存的项，没有足够模块依据则继续待识别。

## 更新与验证

- 工作台增加215条classification-only记录与13个业务模块，旧221条item和全部chains逐项保持。没有新增stageOverride/overrideReason。
- 语义注解JSON与本轮起始SHA-256相同；接入、实机、codec、handling、既有业务链逐项保持。模块分类轴独立于这些轴。
- 只进行JSON身份/主键/引用、计数、样本、文档路径/链接和差异检查，不运行服务端构建、业务测试或全量检查。
- 页面使用原有元数据模块导航、矩阵、搜索和分类依据展示，不改HTML/JS/C#。当前GM读取器会按文件长度/mtime重载；本轮不启动或重启GM或游戏服务。
- 当前`http://127.0.0.1:6580/api/gm/rmi`连接被拒绝；在线页面展示未验证，数据文件已更新，本轮未启停服务。
