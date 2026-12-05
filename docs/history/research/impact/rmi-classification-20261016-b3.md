# 待识别RMI业务归类：第三轮（2026-10-16）

## 范围与结果

仅做RMI汇总。以剩余708项为起点，重点追客户端请求的真实构造/发送封装、消息ID getter与界面/回调绑定；另复核第二轮同哈希MCP中已完整返回的通知消费者。只更新工作台业务分类及汇总文档，不修改业务源码、codec、语义注解、接入/实机标记或业务链。

| 统计口径 | 数量 |
| --- | ---: |
| 本轮起始待识别 | 708 |
| 新确认模块归属 | 142 |
| 其中客户端请求C→S | 120 |
| 其中服务端通知S→C | 22 |
| 当前剩余待识别 | 566 |
| 当前累计已分类 | 574 |
| 当前总登记 | 1140 |

World新增13项，Zone新增129项。前序[第一轮40项](rmi-classification-20261016.md)、[第二轮215项](rmi-classification-20261016-b2.md)和更早补归的背包整理2项保持原记录；本轮142项从第二轮结束时的708项中去重选出。原965项待识别快照还剩566项，不改旧快照。

本轮确认层级仍为**模块级业务归属**。窗口/控件绑定和实际调用链可确认职责，不能据此宣称完整消息正文、所有操作枚举、V15业务对应、费用/奖励、成功处理或实机完成。中性显示名保留“操作待核”“规则待核”；原有handling/codec/clientValidation和chains保持不变。

## 按业务模块

| 模块 | 本轮新增 |
| --- | ---: |
| 聊天与社交 | 14 |
| 房屋与庄园 | 11 |
| 背包与装备 | 11 |
| 公会 | 10 |
| 商店与商城 | 10 |
| 邮件 | 10 |
| 签到与运营活动 | 9 |
| 场景与初始化 | 6 |
| 源神 | 6 |
| 玩家交易 | 6 |
| 组队与招募 | 6 |
| 战场与竞技 | 5 |
| 副本与挑战 | 4 |
| 卡牌 | 4 |
| 货币兑换与转移 | 4 |
| 引导与演出 | 3 |
| 收藏 | 3 |
| 宠物扩展 | 2 |
| 强化与加工 | 2 |
| 战斗与目标 | 2 |
| 拍卖 | 2 |
| 排行榜 | 2 |
| 效果与Buff | 2 |
| 角色与属性 | 2 |
| NPC对话 | 1 |
| 场景事件 | 1 |
| 坐骑与共乘 | 1 |
| 生活技能 | 1 |
| 登录鉴权 | 1 |
| 验证码与安全校验 | 1 |

新增货币兑换与转移、验证码与安全校验、宠物扩展、引导与演出、收藏五个分类模块。分类粒度不代表相应玩法新增实现，也不批量改迁以前已分类项。

## 样本与原始证据

- 当前Impact 18.0.1.58，模块game.bin；端点`http://192.168.1.9:13336/mcp`，查询前执行`uv run --frozen task ida:check`成功。
- 实际输入`F:\AI\hxsy\work\database\gamebin\game.bin`，ImageBase `0x140000000`。
- SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；identity.json核同一实际端点，后续py_eval均断言完整哈希。下文VA仅适用于此样本，RVA=VA−ImageBase。
- 本轮原件与起始元数据/文档快照：`work/exports/18.0.1.58_21b311448cd9/rmi-classification-20261016-b3/`；较长结果按MCP明确返回的/output地址读取完整JSON，不直接读取或改写IDB。
- 未查V15，不凭V15名称、注册邻接、序号或消息号相同来赋予当前业务名。

## 请求归类路径与限制

1. 按当前注册通道/ordinal/factory/id_global定位工厂。扫描工厂实际引用的消息接口vtable，核其ID getter读取对应id_global；不把通用基类接口作为全部消息的业务证据。
2. 追该vtable的构造/发送引用与真实代码调用者，保留发送封装或请求构造器以及入发送队列的调用路径。构造器与发送器不是同一函数时分别记录，路径中须存在实际网络入队。
3. 追当前窗口/控件字面量、组件绑定或明确的窗口类型诊断，再核具体调用/回调路径。UI类型诊断是源码中窗口身份的证据，不代表运行时真的发生过该错误。
4. 大型共用菜单/输入分派器包含多个窗口，不能把函数内全部窗口名分给其中每个请求。缺少具体分支、只有`.layout`通用扩展名或只有ChannelWnd提示者继续待识别。
5. 只保存模块归属与证据，不在语义JSON补猜测字段，不把C++对象偏移当线格式，不为增加识别数提升处理状态。

网络接口引用与getter扫描完成387条剩余请求的身份核对线索，其中384条得到匹配接口，3条未闭合；这些数字是定位线索范围，不是已确认归属数量。本轮只采纳表内120条具有具体调用/界面依据的请求。

## 本轮异常与停止边界

- 初版request-links脚本出现Python执行作用域NameError，未产生可用归类结果；修正为显式循环后的request-links-v2使用新输出文件，原失败留存。
- UI RTTI试探没有形成可靠类型映射，未作为本轮归类依据；窗口身份采用实际代码字符串/布局/组件绑定和调用路径。
- 扩大上层反编译时出现`ida_mcp.sync.IDASyncError: Tool timed out after 60.00s`。发现后已通知用户并停止新增IDA查询；没有切换端口、UI或直接读取IDB。只采纳已经完整返回、可单独复核的函数及其路径；未闭合项保留待识别。
- 第二轮已有的完整通知原件按同一完整game哈希复用；不将本轮停止边界写成所有查询/业务均验证通过。

## 共用消息与暂缓事项

- C18750在FishingWnd分支与HouseFishCultivate等房屋养鱼链均有入口，本轮以已核钓鱼入口归生活技能并注明共用；未将其命名为完整鱼获结算或终止ACK。
- 验证码仅确认Captcha窗口，不限定成登录验证码或反挂机验证码。PetExtendFunction归独立宠物扩展分类，不直接当作源神；宠物种类/完整机制待核。
- World:47/C52494与World:48/C59017定位到商城/ConsumeFortuneBag界面，但操作差异与完整事务仍分别待核；不按相邻注册互相复制含义。
- Zone:332/C37277、Zone:397/C15897仅定位HolyCrystalAbilityReplace确认控件，尚不足以确定主业务边界，保持待识别。
- Zone:350/C63719、Zone:176/C51544等多界面共用请求仍需具体分支；不因某条控件祖先路径就归为圣结晶或源神。C15597仍不沿用此前“武器专精初始化候选”作为确认结论。
- 只含TargetInfoWnd、通用缓存复制或无载荷的项，不自动解释成攻击、心跳、AI或成功业务。

## 逐项归类

| 注册身份 / 当前消息 | 模块 | 显示名 | 当前证据与调用路径（VA） |
| --- | --- | --- | --- |
| World:9 / C23444 | 公会 | 公会信息／邀请／捐献界面请求（操作待核） | 0x140d9f480 → 0x140da34e0 → 0x140d9cd70 → 0x1403acc10；factory 0x141181170；vtable 0x1414c1190；getter 0x140380178 → 0x14174c708；窗口/控件依据：CUIFamilyInfoWnd Register Event Function Error |
| World:10 / C17311 | 公会 | 公会信息／邀请／捐献界面请求（操作待核） | 0x140d9d2d0 → 0x14038af40；factory 0x141182a90；vtable 0x1414c1208；getter 0x140380568 → 0x14174c70c；窗口/控件依据：ChannelWnd、FamilyDonateWnd |
| World:20 / C42071 | 登录鉴权 | 登录界面请求（操作待核） | 0x140450fd0；factory 0x1411805a0；vtable 0x1414c15d8；getter 0x14037ffc8 → 0x14174c72c；窗口/控件依据：Login |
| World:26 / C10583 | 验证码与安全校验 | 验证码窗口请求（不限定为登录验证码） | 0x140628250 → 0x14039b5c0；factory 0x1411804a0；vtable 0x1414c18b0；getter 0x14037ff98 → 0x14174c744；窗口/控件依据：CaptchaWnd |
| World:34 / C4128 | 公会 | 公会信息／邀请／捐献界面请求（操作待核） | 0x140dc46a0 → 0x140dc1630 → 0x140dc4160 → 0x14038e4b0；factory 0x141181380；vtable 0x1414c1a98；getter 0x1403801d8 → 0x14174c754；窗口/控件依据：FamilyInviteDlg.layout |
| World:36 / C25555 | 签到与运营活动 | 签到／推荐活动界面请求（操作待核） | 0x140d77910 → 0x140d7c3c0 → 0x140d7a960 → 0x1403a18d0；factory 0x141181660；vtable 0x1414c1c88；getter 0x140380268 → 0x14174c764；窗口/控件依据：RecommendActivityTreeItem.layout |
| World:41 / C10957 | 签到与运营活动 | 签到／推荐活动界面请求（操作待核） | 0x140a55fc0 → 0x140a5b6c0 → 0x140a5e180 → 0x1403a9140；factory 0x141182f40；vtable 0x1414c1e70；getter 0x140380628 → 0x14174c774；窗口/控件依据：.layout、CUICheckInDailyWnd failed assigning component pointers to object |
| World:47 / C52494 | 商店与商城 | 英雄远征界面请求（操作待核） | 0x140732390 → 0x1407427a0 → 0x140d74570 → 0x14039cab0；factory 0x141180990；vtable 0x1414c2240；getter 0x140380058 → 0x14174c794；窗口/控件依据：CUIItemMallWnd Register Event Function Failed |
| World:48 / C59017 | 商店与商城 | 英雄远征界面请求（操作待核） | 0x140d6f820 → 0x140d74180 → 0x140d72740 → 0x1403a94a0；factory 0x141183030；vtable 0x1414c22b8；getter 0x140380658 → 0x14174c798；窗口/控件依据：ConsumeFortuneBag1.layout |
| World:50 / C17947 | 商店与商城 | 商城界面请求（操作待核） | 0x140aeb620 → 0x14039cbc0；factory 0x141180a80；vtable 0x1414c23a8；getter 0x140380088 → 0x14174c7a0；窗口/控件依据：ItemMall |
| World:110 / C17802 | 公会 | 公会信息／邀请／捐献界面请求（操作待核） | 0x14043d9c0 → 0x1403a9f20；factory 0x1411834a0；vtable 0x1414c1d00；getter 0x1403806b8 → 0x14174c768；窗口/控件依据：FamilyInfoWnd、FamilyWnd |
| World:118 / C44109 | 签到与运营活动 | 签到／推荐活动界面请求（操作待核） | 0x140a55fc0 → 0x14039d530；factory 0x141180e90；vtable 0x1414c1ee8；getter 0x140380118 → 0x14174c778；窗口/控件依据：DropDlg、CUICheckInDailyWnd failed assigning component pointers to object |
| World:126 / C53112 | 货币兑换与转移 | 资金转移界面请求（具体币种待核） | 0x140ac84e0 → 0x14038d7c0；factory 0x141182d60；vtable 0x1414c2148；getter 0x1403805c8 → 0x14174c78c；窗口/控件依据：.layout、CUIMoneyTransferWnd failed assigning component pointers to object |
| Zone:15 / C22457 | 场景事件 | 区域触发窗口请求（操作待核） | 0x14053f650 → 0x14038f700；factory 0x1410b6e00；vtable 0x1414b6920；getter 0x140380e78 → 0x14174c170；窗口/控件依据：TriggerAreaWnd |
| Zone:35 / C40395 | 组队与招募 | 组队／招募界面请求（操作待核） | 0x140c44bc0 → 0x140c494c0 → 0x140c46f30 → 0x1403b1850；factory 0x1410b6a60；vtable 0x1414b6f00；getter 0x140380de8 → 0x14174c1a0；窗口/控件依据：TeamSearchSystemWnd.layout、.layout |
| Zone:37 / C6558 | 玩家交易 | 玩家交易界面请求（操作待核） | 0x140c4b7b0 → 0x1403afb90；factory 0x1410cafe0；vtable 0x1414b7078；getter 0x140384468 → 0x14174c1ac；窗口/控件依据：ChannelWnd、TradeWnd |
| Zone:38 / C64750 | 玩家交易 | 玩家交易界面请求（操作待核） | 0x140705540 → 0x1403afc90；factory 0x1410cb0d0；vtable 0x1414b70f0；getter 0x140384498 → 0x14174c1b0；窗口/控件依据：TradeWnd |
| Zone:39 / C51745 | 背包与装备 | 背包／容器／装备界面请求（操作待核） | 0x1407074d0 → 0x1403af5a0；factory 0x1410caa10；vtable 0x1414b7168；getter 0x140384348 → 0x14174c1b4；窗口/控件依据：InventoryWndV2、ChannelWnd |
| Zone:40 / C5938 | 背包与装备 | 背包／容器／装备界面请求（操作待核） | 0x140707b90 → 0x1403afa90；factory 0x1410caef0；vtable 0x1414b71e8；getter 0x140384438 → 0x14174c1b8；窗口/控件依据：InventoryWndV2 |
| Zone:41 / C5075 | 玩家交易 | 玩家交易界面请求（操作待核） | 0x140705c10 → 0x1407076d0 → 0x140708ad0 → 0x1403af8a0；factory 0x1410cad10；vtable 0x1414b7260；getter 0x1403843d8 → 0x14174c1bc；窗口/控件依据：CUITradeWnd failed assigning component pointers to object |
| Zone:43 / C51746 | 玩家交易 | 玩家交易界面请求（操作待核） | 0x140433fc0 → 0x1403af6d0；factory 0x1410cab00；vtable 0x1414b7360；getter 0x140384378 → 0x14174c1c4；窗口/控件依据：TradeWnd |
| Zone:47 / C38751 | 公会 | 公会邀请／留言界面请求（操作待核） | 0x1408a6d60 → 0x1408a6310 → 0x14038d380；factory 0x1410bb460；vtable 0x1414b7538；getter 0x140381948 → 0x14174c1d4；窗口/控件依据：FamilyCommentDlg.layout |
| Zone:56 / C20966 | 商店与商城 | 商城兑换码界面请求（操作待核） | 0x140742160 → 0x14038b5b0；factory 0x1410bad70；vtable 0x1414b77a8；getter 0x1403817f8 → 0x14174c1e8；窗口/控件依据：ItemMallSerial |
| Zone:58 / C21847 | 背包与装备 | 背包／容器／装备界面请求（操作待核） | 0x14089f0e0 → 0x14039a8b0；factory 0x1410ccc40；vtable 0x1414b78a0；getter 0x140384a08 → 0x14174c1f0；窗口/控件依据：InventoryWndV2 |
| Zone:68 / C42954 | 场景与初始化 | 传送窗口请求（NPC入口共用） | 0x140659750 → 0x14038fab0；factory 0x1410cb490；vtable 0x1414b7df0；getter 0x140384558 → 0x14174c21c；窗口/控件依据：TransportWnd |
| Zone:71 / C18404 | 玩家交易 | 玩家交易界面请求（操作待核） | 0x140705c10 → 0x1407076d0 → 0x140708cb0 → 0x1403af9a0；factory 0x1410cae00；vtable 0x1414b7f68；getter 0x140384408 → 0x14174c228；窗口/控件依据：CUITradeWnd failed assigning component pointers to object |
| Zone:72 / C47534 | 玩家交易 | 玩家交易界面请求（操作待核） | 0x140705c10 → 0x1407076d0 → 0x140708ad0 → 0x1403afd90；factory 0x1410cb1c0；vtable 0x1414b7fe0；getter 0x1403844c8 → 0x14174c22c；窗口/控件依据：CUITradeWnd failed assigning component pointers to object |
| Zone:76 / C19738 | 邮件 | 邮件界面请求（操作待核） | 0x1403a4df0 → 0x14035c120；factory 0x1410c0650；vtable 0x1414b8150；getter 0x140382878 → 0x14174c238；窗口/控件依据：NewMailListWnd、NewMailWnd |
| Zone:77 / C24686 | 邮件 | 邮件界面请求（操作待核） | 0x140d098e0 → 0x1403a4f30；factory 0x1410c0740；vtable 0x1414b81d0；getter 0x1403828a8 → 0x14174c23c；窗口/控件依据：NewMailListWnd |
| Zone:78 / C18671 | 邮件 | 邮件界面请求（操作待核） | 0x140ea2a70 → 0x1403a4820；factory 0x1410c0190；vtable 0x1414b8248；getter 0x140382788 → 0x14174c240；窗口/控件依据：NewMailListWnd |
| Zone:80 / C56511 | 邮件 | 邮件界面请求（操作待核） | 0x140d0b170 → 0x1403a4a30；factory 0x1410c0370；vtable 0x1414b8340；getter 0x1403827e8 → 0x14174c248；窗口/控件依据：MultiMailDelete |
| Zone:81 / C32868 | 邮件 | 邮件界面请求（操作待核） | 0x140d0b170 → 0x1403a4920；factory 0x1410c0280；vtable 0x1414b83b8；getter 0x1403827b8 → 0x14174c24c；窗口/控件依据：MultiMailDelete |
| Zone:82 / C49476 | 邮件 | 邮件界面请求（操作待核） | 0x140ea1ed0 → 0x140ea3590 → 0x140ea2e50 → 0x1403a5030；factory 0x1410c0830；vtable 0x1414b8430；getter 0x1403828d8 → 0x14174c250；窗口/控件依据：CeUINewMailDetailWnd failed assigning component pointers to object |
| Zone:84 / C46888 | 背包与装备 | 背包／容器／装备界面请求（操作待核） | 0x140c706d0 → 0x140c79fc0 → 0x14038e3b0；factory 0x1410b81e0；vtable 0x1414b8528；getter 0x140381258 → 0x14174c258；窗口/控件依据：CUIEquimentWnd failed assigning component pointers to object |
| Zone:90 / C37934 | 拍卖 | 拍卖界面请求（操作待核） | 0x14039ae80；factory 0x1410b59c0；vtable 0x1414b86f8；getter 0x140380aa8 → 0x14174c268；窗口/控件依据：AuctionSellWnd |
| Zone:92 / C42140 | 拍卖 | 拍卖界面请求（操作待核） | 0x140d83510 → 0x14039ac80；factory 0x1410b5800；vtable 0x1414b87d8；getter 0x140380a48 → 0x14174c270；窗口/控件依据：InventoryWndV2、AuctionWnd、ChannelWnd |
| Zone:99 / C30168 | 效果与Buff | Buff界面控制请求（操作待核） | 0x140747560 → 0x140749470 → 0x140746b70 → 0x14039e260；factory 0x1410b9020；vtable 0x1414b8b20；getter 0x140381498 → 0x14174c28c；窗口/控件依据：CUIBuffWnd Event Register Failed |
| Zone:100 / C35370 | 效果与Buff | Buff界面控制请求（操作待核） | 0x140747560 → 0x140749470 → 0x140746b70 → 0x14039e360；factory 0x1410b9110；vtable 0x1414b8b98；getter 0x1403814c8 → 0x14174c290；窗口/控件依据：CUIBuffWnd Event Register Failed |
| Zone:101 / C35900 | 商店与商城 | 商城界面请求（操作待核） | 0x140732390 → 0x1407427a0 → 0x1407393f0 → 0x1403ae010；factory 0x1410bd9d0；vtable 0x1414b8c10；getter 0x1403820c8 → 0x14174c294；窗口/控件依据：CUIItemMallWnd Register Event Function Failed |
| Zone:108 / C55903 | 战场与竞技 | 决斗／战场界面请求（操作待核） | 0x140420240 → 0x14039d8d0；factory 0x1410b8850；vtable 0x1414b8d80；getter 0x140381378 → 0x14174c2a0；窗口/控件依据：DuelWnd |
| Zone:111 / C21949 | 战场与竞技 | 决斗／战场界面请求（操作待核） | 0x140cdf600 → 0x14039afc0；factory 0x1410b5aa0；vtable 0x1414b8ee8；getter 0x140380ac8 → 0x14174c2ac；窗口/控件依据：BattleField、BattleWaitLine、ChannelWnd |
| Zone:114 / C28049 | 背包与装备 | 背包／容器／装备界面请求（操作待核） | 0x1406f3990 → 0x1403a15b0；factory 0x1410bd090；vtable 0x1414b9250；getter 0x140381ee8 → 0x14174c2c8；窗口/控件依据：DressRoomWnd |
| Zone:121 / C22613 | 聊天与社交 | 好友／社交小组界面请求（操作待核） | 0x140dc5270 → 0x140dc1d10 → 0x14038f270；factory 0x1410ccf80；vtable 0x1414b9150；getter 0x140384a98 → 0x14174c2c0；窗口/控件依据：CUIFriendInfoWnd Register Event Function Error |
| Zone:122 / C14278 | 公会 | 公会邀请／留言界面请求（操作待核） | 0x140daa490 → 0x140da99b0 → 0x14038b7f0；factory 0x1410bb660；vtable 0x1414b93b8；getter 0x1403819a8 → 0x14174c2d4；窗口/控件依据：FamilyInviteDlg.layout |
| Zone:123 / C44970 | 签到与运营活动 | 活动公告／季票界面请求（操作待核） | 0x140ae3b80 → 0x140ae2c90 → 0x1403a55d0；factory 0x1410c1400；vtable 0x1414b9430；getter 0x140382b38 → 0x14174c2d8；窗口/控件依据：SeasonPassMissionItem.layout |
| Zone:137 / C1007 | 公会 | 公会邀请／留言界面请求（操作待核） | 0x140d9f480 → 0x140da34e0 → 0x140d9cd70 → 0x1403a0590；factory 0x1410bc1a0；vtable 0x1414b9e28；getter 0x140381be8 → 0x14174c32c；窗口/控件依据：CUIFamilyInfoWnd Register Event Function Error |
| Zone:138 / C44364 | 背包与装备 | 背包／容器／装备界面请求（操作待核） | 0x140824c10 → 0x14038be70；factory 0x1410bbfc0；vtable 0x1414b9718；getter 0x140381b88 → 0x14174c2f0；窗口/控件依据：SlotType、BagSlotItem、InventoryWndV2、ChannelWnd |
| Zone:139 / C9939 | 背包与装备 | 背包／容器／装备界面请求（操作待核） | 0x140c4e920 → 0x140c5f170 → 0x14038bd40；factory 0x1410bbed0；vtable 0x1414b96a0；getter 0x140381b58 → 0x14174c2ec；窗口/控件依据：CUIInventoryWndV2::AddSlot fail |
| Zone:147 / C41931 | 宠物扩展 | Pet扩展功能窗口请求（操作待核） | 0x14083f730 → 0x14083e640 → 0x14083aba0 → 0x1403a6680；factory 0x1410c28c0；vtable 0x1414bace8；getter 0x140382f38 → 0x14174c3a8；窗口/控件依据：CUIPetExtendFunctionWnd Register Event Function Error |
| Zone:149 / C35825 | 组队与招募 | 组队／招募界面请求（操作待核） | 0x140e7ecc0 → 0x1403af1a0；factory 0x1410ca5c0；vtable 0x1414baed0；getter 0x140384288 → 0x14174c3b8；窗口/控件依据：ChannelWnd、RecruitWnd |
| Zone:150 / C18804 | 组队与招募 | 组队／招募界面请求（操作待核） | 0x140c46420 → 0x140c477b0 → 0x1403abed0；factory 0x1410c76f0；vtable 0x1414baf50；getter 0x140383a68 → 0x14174c3bc；窗口/控件依据：SearchTeamFilter.layout |
| Zone:151 / C52853 | 组队与招募 | 组队／招募界面请求（操作待核） | 0x14086d6a0 → 0x1403ab0a0；factory 0x1410c69d0；vtable 0x1414bae58；getter 0x1403837f8 → 0x14174c3b4；窗口/控件依据：TeamWnd |
| Zone:152 / C9247 | 排行榜 | 排行明细界面请求（操作待核） | 0x1408857b0 → 0x1408810a0 → 0x14087a280 → 0x1403a9000；factory 0x1410c5340；vtable 0x1414bb048；getter 0x1403833c8 → 0x14174c3c4；窗口/控件依据：RankInfoWnd.layout、TimerRank.layout |
| Zone:157 / C23502 | 房屋与庄园 | 房屋／权限／储物界面请求（操作待核） | 0x1408ae9d0 → 0x1408ae120 → 0x1403abd90；factory 0x1410c7550；vtable 0x1414b9f90；getter 0x140383a38 → 0x14174c338；窗口/控件依据：CUIHouseListWnd Register Event Function Error |
| Zone:158 / C19986 | 房屋与庄园 | 房屋／权限／储物界面请求（操作待核） | 0x1408bdcc0 → 0x1408bd360 → 0x1408bc840 → 0x14039e680；factory 0x1410b9f20；vtable 0x1414ba088；getter 0x140381528 → 0x14174c340；窗口/控件依据：CUIHouseControlWnd Register Event Function Error |
| Zone:159 / C15625 | 房屋与庄园 | 房屋／权限／储物界面请求（操作待核） | 0x1408b25e0 → 0x1408b2330 → 0x1403ad1c0；factory 0x1410c82e0；vtable 0x1414ba100；getter 0x140383c78 → 0x14174c344；窗口/控件依据：CUIHotelPrivilegeDlg Register Event Function Error |
| Zone:160 / C55933 | 背包与装备 | 背包／容器／装备界面请求（操作待核） | 0x1408bd2a0 → 0x1403ae6b0；factory 0x1410c9b20；vtable 0x1414ba180；getter 0x140384078 → 0x14174c348；窗口/控件依据：HouseStorage、InventoryWndV2 |
| Zone:162 / C29778 | 房屋与庄园 | 房屋／权限／储物界面请求（操作待核） | 0x1408c1020 → 0x1403b0140；factory 0x1410cbc20；vtable 0x1414ba270；getter 0x1403846d8 → 0x14174c350；窗口/控件依据：HouseColorWnd |
| Zone:165 / C3535 | 房屋与庄园 | 房屋／权限／储物界面请求（操作待核） | 0x1408ae9d0 → 0x1408ada90 → 0x1403a99b0；factory 0x1410c59e0；vtable 0x1414ba010；getter 0x1403834e8 → 0x14174c33c；窗口/控件依据：CUIHouseListWnd Register Event Function Error |
| Zone:186 / C37156 | 房屋与庄园 | 房屋／权限／储物界面请求（操作待核） | 0x1408b9cd0 → 0x1408b89e0 → 0x14039a5d0；factory 0x1410b5270；vtable 0x1414bb878；getter 0x140380928 → 0x14174c400；窗口/控件依据：CUIHotelStorageWnd Register Event Function Error |
| Zone:188 / C50724 | 聊天与社交 | 好友／社交小组界面请求（操作待核） | 0x140441a10 → 0x14038c370；factory 0x1410bdca0；vtable 0x1414bb968；getter 0x140382158 → 0x14174c408；窗口/控件依据：GroupusculeWnd |
| Zone:191 / C42603 | 引导与演出 | 新手指引界面请求（操作待核） | 0x14090dc10 → 0x14090e3b0 → 0x14090db90 → 0x14039b0b0；factory 0x1410b5e70；vtable 0x1414bba68；getter 0x140380b88 → 0x14174c410；窗口/控件依据：CUIBeginnerGuideWnd failed assigning component pointers to object |
| Zone:206 / C65197 | 强化与加工 | 制造配方学习控件请求（操作待核） | 0x1407fd4f0 → 0x1408004a0 → 0x1407fb880 → 0x1403a52d0；factory 0x1410c0ca0；vtable 0x1414bc0b8；getter 0x140382998 → 0x14174c448；窗口/控件依据：MakingItemWayLearnItem.layout |
| Zone:213 / C36392 | 组队与招募 | 组队／招募界面请求（操作待核） | 0x140e81230 → 0x1403b2160；factory 0x1410cb2b0；vtable 0x1414bc550；getter 0x1403844f8 → 0x14174c470；窗口/控件依据：DropDlg、ChannelWnd、RandomTeam |
| Zone:215 / C37065 | 副本与挑战 | 副本／挑战界面请求（操作待核） | 0x140b56dc0 → 0x1403aef60；factory 0x1410ca2d0；vtable 0x1414bc5c8；getter 0x1403841f8 → 0x14174c474；窗口/控件依据：DungeonGroupUINotifyType |
| Zone:216 / C5006 | 源神 | 源神进化／连结界面请求（操作待核） | 0x140849540 → 0x14039f660；factory 0x1410ba720；vtable 0x1414bc400；getter 0x1403816d8 → 0x14174c464；窗口/控件依据：ChannelWnd、Eudemon Evolove Item [%d] cannot be found ! |
| Zone:217 / C18045 | 源神 | 源神进化／连结界面请求（操作待核） | 0x140b8ee00 → 0x140b8dfc0 → 0x140b8d590 → 0x14039f8b0；factory 0x1410c25e0；vtable 0x1414bc730；getter 0x140382ea8 → 0x14174c480；窗口/控件依据：CUIEudemonLink2Wnd Register Event Function Error |
| Zone:218 / C15914 | 组队与招募 | 组队／招募界面请求（操作待核） | 0x14059c030 → 0x1403a8bf0；factory 0x1410c50e0；vtable 0x1414bafd0；getter 0x140383368 → 0x14174c3c0；窗口/控件依据：TeamApply、ChannelWnd |
| Zone:222 / C60275 | 强化与加工 | 装备染色控件请求（完整操作待核） | 0x140c80e60 → 0x140c7ccf0 → 0x14039d9e0；factory 0x1410cc8a0；vtable 0x1414bc890；getter 0x140384948 → 0x14174c48c；窗口/控件依据：SlotDyeing.layout |
| Zone:232 / C29756 | 副本与挑战 | 副本／挑战界面请求（操作待核） | 0x14094c850 → 0x1403ad910；factory 0x1410c8b30；vtable 0x1414bc9f0；getter 0x140383e28 → 0x14174c498；窗口/控件依据：ChannelWnd、SkyTower |
| Zone:245 / C8260 | 商店与商城 | 商城界面请求（操作待核） | 0x140714dc0 → 0x1407233f0 → 0x1403a40e0；factory 0x1410bfa70；vtable 0x1414bd1e8；getter 0x140382638 → 0x14174c4dc；窗口/控件依据：AlchemyItem.layout |
| Zone:259 / C2237 | 卡牌 | 卡牌升级／棋盘界面请求（操作待核） | 0x1409bf240 → 0x14039b9c0；factory 0x1410b66f0；vtable 0x1414bd4b8；getter 0x140380d28 → 0x14174c4f4；窗口/控件依据：CardUpgradeWnd |
| Zone:262 / C56584 | 卡牌 | 卡牌升级／棋盘界面请求（操作待核） | 0x1409d7370 → 0x14039b8a0；factory 0x1410b6500；vtable 0x1414bd628；getter 0x140380cc8 → 0x14174c500；窗口/控件依据：CardBoardWnd、ChannelWnd |
| Zone:263 / C8772 | 邮件 | 邮件界面请求（操作待核） | 0x140ea2a70 → 0x140399e60；factory 0x1410b4d40；vtable 0x1414bd810；getter 0x1403807f8 → 0x14174c510；窗口/控件依据：NewMailListWnd |
| Zone:264 / C16877 | 邮件 | 邮件界面请求（操作待核） | 0x140d0b170 → 0x140399f60；factory 0x1410b4e30；vtable 0x1414bd900；getter 0x140380828 → 0x14174c518；窗口/控件依据：MultiMailDelete |
| Zone:265 / C4470 | 邮件 | 邮件界面请求（操作待核） | 0x140d0b170 → 0x14039a070；factory 0x1410b4f20；vtable 0x1414bd888；getter 0x140380858 → 0x14174c514；窗口/控件依据：MultiMailDelete |
| Zone:266 / C25473 | 邮件 | 邮件界面请求（操作待核） | 0x140d098e0 → 0x14039a180；factory 0x1410b5010；vtable 0x1414bd798；getter 0x140380888 → 0x14174c50c；窗口/控件依据：NewMailListWnd |
| Zone:269 / C50067 | 签到与运营活动 | 活动公告／季票界面请求（操作待核） | 0x140d77910 → 0x140d7c3c0 → 0x140d7a720 → 0x1403a1db0；factory 0x1410bd520；vtable 0x1414bddf8；getter 0x140381fd8 → 0x14174c544；窗口/控件依据：RecommendActivityTreeItem.layout |
| Zone:281 / C37412 | 聊天与社交 | 情侣／通讯录／赠礼界面请求（操作待核） | 0x140a016d0 → 0x14039d030；factory 0x1410b7b50；vtable 0x1414be110；getter 0x140381108 → 0x14174c560；窗口/控件依据：CoupleGiftWnd |
| Zone:283 / C47733 | 聊天与社交 | 情侣／通讯录／赠礼界面请求（操作待核） | 0x140a00b40 → 0x140a017f0 → 0x1403ac700；factory 0x1410c6700；vtable 0x1414be208；getter 0x140383768 → 0x14174c568；窗口/控件依据：CUICoupleQuestWnd failed assigning component pointers to object |
| Zone:284 / C18875 | 公会 | 公会邀请／留言界面请求（操作待核） | 0x140dcf8f0 → 0x140dcd7a0 → 0x140dce1c0 → 0x1403ac600；factory 0x1410c5800；vtable 0x1414be288；getter 0x140383488 → 0x14174c56c；窗口/控件依据：FamilyInviteDlg.layout |
| Zone:285 / C47953 | 聊天与社交 | 情侣／通讯录／赠礼界面请求（操作待核） | 0x140dce2b0 → 0x1403a7bf0；factory 0x1410c3780；vtable 0x1414be300；getter 0x140383158 → 0x14174c570；窗口/控件依据：CoupleGiftWnd |
| Zone:286 / C26288 | 聊天与社交 | 情侣／通讯录／赠礼界面请求（操作待核） | 0x140a00b40 → 0x140a01750 → 0x1403ac4f0；factory 0x1410b7c40；vtable 0x1414be378；getter 0x140381138 → 0x14174c574；窗口/控件依据：CUICoupleQuestWnd failed assigning component pointers to object |
| Zone:287 / C33707 | 源神 | 源神战斗／变身／扩展储物请求（操作待核） | 0x140e0b4c0 → 0x140e065c0 → 0x140e02450 → 0x14039f450；factory 0x1410ba2a0；vtable 0x1414be3f0；getter 0x1403815e8 → 0x14174c578；窗口/控件依据：CUIEudemonBattleMap Register Event Function Error |
| Zone:288 / C1965 | 源神 | 源神战斗／变身／扩展储物请求（操作待核） | 0x140a21970 → 0x140a1a460 → 0x14039f370；factory 0x1410ba3a0；vtable 0x1414be460；getter 0x140381628 → 0x14174c57c；窗口/控件依据：CUIEudemonBattle Register Event Function Error |
| Zone:291 / C54914 | 聊天与社交 | 情侣／通讯录／赠礼界面请求（操作待核） | 0x140a2d420 → 0x1403ac0b0；factory 0x1410c7a90；vtable 0x1414be540；getter 0x140383b28 → 0x14174c584；窗口/控件依据：AddressBookWnd |
| Zone:294 / C7822 | 货币兑换与转移 | 货币兑换／转移界面请求（币种规则待核） | 0x1409fd870 → 0x14039c980；factory 0x1410b7410；vtable 0x1414bd2d8；getter 0x140380fb8 → 0x14174c4e4；窗口/控件依据：ChangeCoinWnd |
| Zone:301 / C32880 | 房屋与庄园 | 房屋／权限／储物界面请求（操作待核） | 0x1408ae9d0 → 0x1408add70 → 0x1408ac810 → 0x1403ab1b0；factory 0x1410c6bb0；vtable 0x1414ba750；getter 0x140383858 → 0x14174c378；窗口/控件依据：CUIHouseListWnd Register Event Function Error |
| Zone:304 / C32508 | 房屋与庄园 | 房屋／权限／储物界面请求（操作待核） | 0x1408de790 → 0x1408df1d0 → 0x1403a2df0；factory 0x1410bddc0；vtable 0x1414ba9f8；getter 0x140382188 → 0x14174c390；窗口/控件依据：CUIHouseTreasureReBase::Create failed assigning component pointers to object |
| Zone:308 / C18750 | 生活技能 | 钓鱼／房屋养鱼共用请求（具体模式待核） | 0x1409598b0 → 0x1403a3030；factory 0x1410be420；vtable 0x1414baaf0；getter 0x1403822a8 → 0x14174c398；窗口/控件依据：FishingWnd |
| Zone:310 / C54430 | 房屋与庄园 | 房屋／权限／储物界面请求（操作待核） | 0x1408eeeb0 → 0x1408ee140 → 0x1403a3150；factory 0x1410c80d0；vtable 0x1414bab68；getter 0x140383c18 → 0x14174c39c；窗口/控件依据：CUIHouseDisplayFishPondWnd Register Event Function Error |
| Zone:312 / C55896 | 聊天与社交 | 情侣／通讯录／赠礼界面请求（操作待核） | 0x140a39ae0 → 0x14039cd90；factory 0x1410b7940；vtable 0x1414be898；getter 0x1403810a8 → 0x14174c5a0；窗口/控件依据：CUICoupleContractWnd failed assigning component pointers to object |
| Zone:319 / C59155 | 背包与装备 | 背包／容器／装备界面请求（操作待核） | 0x140c706d0 → 0x140c7d890 → 0x1403aa600；factory 0x1410c9a30；vtable 0x1414bebe0；getter 0x140384048 → 0x14174c5bc；窗口/控件依据：CUIEquimentWnd failed assigning component pointers to object |
| Zone:322 / C5124 | 房屋与庄园 | 房屋／权限／储物界面请求（操作待核） | 0x1408f91d0 → 0x1403a2ee0；factory 0x1410be330；vtable 0x1414bed50；getter 0x140382278 → 0x14174c5c8；窗口/控件依据：HouseFarmWnd |
| Zone:326 / C20224 | 源神 | 源神战斗／变身／扩展储物请求（操作待核） | 0x140835740 → 0x140830a70 → 0x1403acaf0；factory 0x1410c7fe0；vtable 0x1414beec8；getter 0x140383be8 → 0x14174c5d4；窗口/控件依据：CUIEudemonExtendStorageWndV2 Register Event Function Error |
| Zone:327 / C42584 | 宠物扩展 | Pet扩展功能窗口请求（操作待核） | 0x14083f730 → 0x14083e530 → 0x1403a6560；factory 0x1410c27c0；vtable 0x1414bef40；getter 0x140382f08 → 0x14174c5d8；窗口/控件依据：CUIPetExtendFunctionWnd Register Event Function Error |
| Zone:330 / C27590 | 卡牌 | 卡牌升级／棋盘界面请求（操作待核） | 0x140a5f200 → 0x140a61e10 → 0x1403b0af0；factory 0x1410cc4e0；vtable 0x1414bd6a8；getter 0x140384888 → 0x14174c504；窗口/控件依据：CUICardUpgradeWnd failed assigning component pointers to object |
| Zone:331 / C7697 | 卡牌 | 卡牌升级／棋盘界面请求（操作待核） | 0x140a5f200 → 0x140a61e10 → 0x1403b0c10；factory 0x1410cc5d0；vtable 0x1414bd720；getter 0x1403848b8 → 0x14174c508；窗口/控件依据：CUICardUpgradeWnd failed assigning component pointers to object |
| Zone:334 / C58057 | 公会 | 公会抽奖界面请求（操作待核） | 0x140a66680 → 0x1403a00e0；factory 0x1410bbb00；vtable 0x1414bf1a0；getter 0x140381a98 → 0x14174c5ec；窗口/控件依据：FamilyGamble |
| Zone:335 / C55231 | 公会 | 公会抽奖界面请求（操作待核） | 0x140a66c30 → 0x140a66260 → 0x14039fff0；factory 0x1410bba10；vtable 0x1414bf218；getter 0x140381a68 → 0x14174c5f0；窗口/控件依据：CUIFamilyGamble Register Event Function Error |
| Zone:345 / C64087 | 战场与竞技 | 决斗／战场界面请求（操作待核） | 0x140ce3690 → 0x1403aee60；factory 0x1410ca1e0；vtable 0x1414bc640；getter 0x1403841c8 → 0x14174c478；窗口/控件依据：ChannelWnd、BattleTeamReady |
| Zone:346 / C59840 | 战场与竞技 | 决斗／战场界面请求（操作待核） | 0x14062e5b0 → 0x1403ac830；factory 0x1410b7f00；vtable 0x1414bf4d8；getter 0x1403811c8 → 0x14174c608；窗口/控件依据：BattlePointInfo |
| Zone:348 / C18206 | 签到与运营活动 | 活动公告／季票界面请求（操作待核） | 0x140a55fc0 → 0x140a5b6c0 → 0x140a5e600 → 0x1403afe80；factory 0x1410cb680；vtable 0x1414bf558；getter 0x1403845b8 → 0x14174c60c；窗口/控件依据：.layout、CUICheckInDailyWnd failed assigning component pointers to object |
| Zone:351 / C58736 | 房屋与庄园 | 房屋／权限／储物界面请求（操作待核） | 0x1409025d0 → 0x1403a2bd0；factory 0x1410be230；vtable 0x1414bf640；getter 0x140382248 → 0x14174c614；窗口/控件依据：HouseDesignWnd、HouseDesign |
| Zone:352 / C12297 | 商店与商城 | 商城界面请求（操作待核） | 0x140d51f50 → 0x1403ae110；factory 0x1410c2420；vtable 0x1414bf6c0；getter 0x140382e58 → 0x14174c618；窗口/控件依据：ItemMall |
| Zone:353 / C259 | 商店与商城 | 商城界面请求（操作待核） | 0x140ab4360 → 0x140ab40b0 → 0x1403ad710；factory 0x1410c8940；vtable 0x1414bf740；getter 0x140383dc8 → 0x14174c61c；窗口/控件依据：CUISkyFortuneBagWndType1 Register Event Function Error |
| Zone:358 / C8312 | 排行榜 | 排行明细界面请求（操作待核） | 0x1408857b0 → 0x140880690 → 0x14087a9f0 → 0x1403af480；factory 0x1410ca920；vtable 0x1414bf9a0；getter 0x140384318 → 0x14174c630；窗口/控件依据：RankInfoWnd.layout、TimerRank.layout |
| Zone:363 / C8040 | 源神 | 源神战斗／变身／扩展储物请求（操作待核） | 0x140e17ce0 → 0x140e157b0 → 0x140e163e0 → 0x14039f7a0；factory 0x1410ba900；vtable 0x1414bfb08；getter 0x140381738 → 0x14174c63c；窗口/控件依据：CUIEudemonTransformWnd Register Event Function Error |
| Zone:366 / C25589 | 商店与商城 | 商城兑换码界面请求（操作待核） | 0x140741e30 → 0x14039f9d0；factory 0x1410bab00；vtable 0x1414bfcc8；getter 0x140381798 → 0x14174c64c；窗口/控件依据：ItemMallSerial |
| Zone:368 / C54912 | 货币兑换与转移 | 货币兑换／转移界面请求（币种规则待核） | 0x140accc40 → 0x140acb970 → 0x140ac82d0 → 0x1403a58d0；factory 0x1410c1800；vtable 0x1414bfd40；getter 0x140382bf8 → 0x14174c650；窗口/控件依据：CUIMoneyTransferWnd Register Event Function Error |
| Zone:376 / C31942 | 签到与运营活动 | 活动公告／季票界面请求（操作待核） | 0x140ae36f0 → 0x140ae34e0 → 0x1403a2090；factory 0x1410c78b0；vtable 0x1414c0100；getter 0x140383ac8 → 0x14174c670；窗口/控件依据：SeasonPassLvItem.layout |
| Zone:377 / C46282 | 签到与运营活动 | 活动公告／季票界面请求（操作待核） | 0x140ae3b80 → 0x140ae3510 → 0x1403a1fa0；factory 0x1410c77e0；vtable 0x1414c0170；getter 0x140383aa8 → 0x14174c674；窗口/控件依据：SeasonPassMissionItem.layout |
| Zone:385 / C58458 | 背包与装备 | 背包／容器／装备界面请求（操作待核） | 0x140e99440 → 0x1403ad610；factory 0x1410c8690；vtable 0x1414c04e8；getter 0x140383d48 → 0x14174c694；窗口/控件依据：SlotType、BagSlotItem、InventoryWndV2、ChannelWnd |
| Zone:386 / C54599 | 背包与装备 | 背包／容器／装备界面请求（操作待核） | 0x140e992f0 → 0x14039c620；factory 0x1410b70b0；vtable 0x1414c0550；getter 0x140380f18 → 0x14174c698；窗口/控件依据：InventoryWndV2 |
| Zone:395 / C29559 | 收藏 | 收藏等级确认控件请求（完整操作待核） | 0x1406fb1b0 → 0x1406fa050 → 0x140d1b230 → 0x1403ab7e0；factory 0x1410c7270；vtable 0x1414c08a8；getter 0x1403839a8 → 0x14174c6b8；窗口/控件依据：CollectionRankCheck.layout |
| Zone:400 / C39755 | 副本与挑战 | 副本／挑战界面请求（操作待核） | 0x140babf90 → 0x1403b1ee0；factory 0x1410c8860；vtable 0x1414c0a68；getter 0x140383d98 → 0x14174c6c8；窗口/控件依据：DungeonSweepWnd、CheckSkipDlg、ItemMall |
| Zone:401 / C37742 | 收藏 | 收藏等级确认控件请求（完整操作待核） | 0x1406fb1b0 → 0x1406fa050 → 0x140d1b230 → 0x1403ab9d0；factory 0x1410c7350；vtable 0x1414c0ad8；getter 0x1403839d8 → 0x14174c6cc；窗口/控件依据：CollectionRankCheck.layout |
| Zone:403 / C40716 | 收藏 | 收藏等级确认控件请求（完整操作待核） | 0x1406fb1b0 → 0x1406fa050 → 0x1403a7760；factory 0x1410c3020；vtable 0x1414c0bc0；getter 0x1403830a8 → 0x14174c6d4；窗口/控件依据：CollectionRankCheck.layout |
| Zone:406 / C47257 | 战场与竞技 | 决斗／战场界面请求（操作待核） | 0x140ce7190 → 0x1403b1740；factory 0x1410cd770；vtable 0x1414bca70；getter 0x140384c08 → 0x14174c49c；窗口/控件依据：BossBattleField |
| Zone:409 / C53188 | 副本与挑战 | 副本／挑战界面请求（操作待核） | 0x140c08260 → 0x140c08f00 → 0x140c087d0 → 0x1403a0b40；factory 0x1410bc650；vtable 0x1414c0de8；getter 0x140381cd8 → 0x14174c6e8；窗口/控件依据：CUIFateTowerSelectWnd Assign Components pointers failed |
| Zone:466 / S54719 | 角色与属性 | 退出窗口状态通知（具体分支待核） | dispatch 0x14116d650 → vtable 0x1414c4bd0+240 → consumer 0x140406f10；窗口/控件依据：LogoutWnd |
| Zone:491 / S28798 | 战斗与目标 | 复活菜单通知（复活规则待核） | dispatch 0x14116df00 → vtable 0x1414c5cf0+144 → consumer 0x1404255c0；窗口/控件依据：ReviveMenuUI |
| Zone:605 / S34384 | 场景与初始化 | 地图／雷达界面通知（字段待核） | dispatch 0x14116fed0 → vtable 0x1414c6c78+544 → consumer 0x140442a10；窗口/控件依据：ZoneMapUI、FunctionWnd |
| Zone:609 / S28062 | 场景与初始化 | 地图／雷达界面通知（字段待核） | dispatch 0x141170200 → vtable 0x1414c6c78+280 → consumer 0x14044f640；窗口/控件依据：ZoneMapUI |
| Zone:610 / S57362 | 场景与初始化 | 地图／雷达界面通知（字段待核） | dispatch 0x141170230 → vtable 0x1414c6c78+288 → consumer 0x14044f4a0；窗口/控件依据：ZoneMapUI |
| Zone:611 / S15960 | 场景与初始化 | 地图／雷达界面通知（字段待核） | dispatch 0x141170260 → vtable 0x1414c6c78+296 → consumer 0x14044f8e0；窗口/控件依据：ZoneMapUI |
| Zone:671 / S57994 | 坐骑与共乘 | 共乘窗口通知（操作待核） | dispatch 0x1411711f0 → vtable 0x1414c5cf0+424 → consumer 0x14041e7b0；窗口/控件依据：ChannelWnd、CoRideWnd |
| Zone:674 / S25514 | 场景与初始化 | 地图／雷达界面通知（字段待核） | dispatch 0x141171280 → vtable 0x1414c5cf0+448 → consumer 0x14041e640；窗口/控件依据：ZoneMapUI、RadarUI |
| Zone:696 / S46039 | 聊天与社交 | 社交小组Groupuscule窗口通知（操作待核） | dispatch 0x141172140 → vtable 0x1414c6c78+440 → consumer 0x14043de50；窗口/控件依据：GroupusculeWnd、ChannelWnd |
| Zone:697 / S31077 | 聊天与社交 | 社交小组Groupuscule窗口通知（操作待核） | dispatch 0x141172980 → vtable 0x1414c6c78+464 → consumer 0x140449170；窗口/控件依据：GroupusculeWnd |
| Zone:698 / S39521 | 聊天与社交 | 社交小组Groupuscule窗口通知（操作待核） | dispatch 0x141172b70 → vtable 0x1414c6c78+424 → consumer 0x1404431a0；窗口/控件依据：GroupusculeWnd、ChannelWnd |
| Zone:699 / S65246 | 聊天与社交 | 社交小组Groupuscule窗口通知（操作待核） | dispatch 0x141172cc0 → vtable 0x1414c6c78+432 → consumer 0x140441880；窗口/控件依据：GroupusculeWnd、ChannelWnd |
| Zone:700 / S53148 | 聊天与社交 | 社交小组Groupuscule窗口通知（操作待核） | dispatch 0x141173070 → vtable 0x1414c6c78+448 → consumer 0x1404497f0；窗口/控件依据：GroupusculeWnd |
| Zone:702 / S36966 | 聊天与社交 | 社交小组Groupuscule窗口通知（操作待核） | dispatch 0x141173700 → vtable 0x1414c6c78+472 → consumer 0x140441a10；窗口/控件依据：GroupusculeWnd |
| Zone:710 / S1587 | NPC对话 | NPC对白／Mission DialogView通知（子类型待核） | dispatch 0x141173980 → vtable 0x1414c4bd0+592 → consumer 0x1404082f0；窗口/控件依据：ChannelWnd、NpcTalkWnd |
| Zone:748 / S1444 | 引导与演出 | 全屏演出窗口通知（播放控制待核） | dispatch 0x141174180 → vtable 0x1414c4bd0+1072 → consumer 0x140412b40；窗口/控件依据：FullScreenVideo |
| Zone:763 / S49812 | 战斗与目标 | 复活菜单通知（复活规则待核） | dispatch 0x141174e30 → vtable 0x1414c4bd0+1728 → consumer 0x140410640；窗口/控件依据：ReviveMenuUI |
| Zone:839 / S49734 | 货币兑换与转移 | 货币窗口通知（币种字段待核） | dispatch 0x141173c50 → vtable 0x1414c5cf0+544 → consumer 0x14042b940；窗口/控件依据：CoinWnd |
| Zone:878 / S48172 | 引导与演出 | 剧情回放窗口通知（播放控制待核） | dispatch 0x1411762e0 → vtable 0x1414c5cf0+912 → consumer 0x14042ab00；窗口/控件依据：CutSceneReplay |
| Zone:887 / S35530 | 商店与商城 | 物品兑换窗口通知（兑换规则待核） | dispatch 0x1411765c0 → vtable 0x1414c6588+880 → consumer 0x14042fd90；窗口/控件依据：ExchangeItemWnd |
| Zone:889 / S8633 | 签到与运营活动 | Jackpot活动窗口通知（规则待核） | dispatch 0x141176620 → vtable 0x1414c5cf0+936 → consumer 0x14042a590；窗口/控件依据：JackpotWnd |
| Zone:908 / S39648 | 角色与属性 | 角色扩展DragonWing窗口通知（字段待核） | dispatch 0x1411768f0 → vtable 0x1414c5cf0+944 → consumer 0x14042a750；窗口/控件依据：DragonWingWnd |

## 更新与轻量核对

- 工作台新增142项分类及5个模块；原436项工作台item与全部chains逐项保留。没有新增stageOverride/overrideReason，语义注解JSON的SHA-256与本轮起始值一致。
- 检查1140项登记身份、通道/ordinal/wire、方向、分类主键、模块与链路引用、142项均来自原待识别集合、计数和本轮文档相对链接。
- 不运行服务端构建、业务测试、数据库修改或全量审计；本轮资料校验不是业务/实机测试。
- 页面使用现有元数据模块导航、矩阵、搜索和分类依据展示，没有修改HTML/JS/C#。现有读取器按文件长度/mtime重新读取台账，本轮未启停GM或游戏服务。
- 当前`http://127.0.0.1:6580/api/gm/rmi`连接被拒绝，在线页面展示未验证；台账文件已更新，本轮未启停服务。
