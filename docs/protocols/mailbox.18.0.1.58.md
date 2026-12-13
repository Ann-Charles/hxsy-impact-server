# 邮箱协议：Impact 18.0.1.58

模块`game.bin`，base`0x140000000`，SHA256`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。本文为当前Impact MCP静态调用链；没有把V15编号/布局当作当前协议，未完成实际客户端验收。消息均为Zone，整数小端，string为u16 UTF-8字节长度。正文不含u16消息ID。

## 客户端请求

| ordinal / ID | 线格式 | 当前发送者/入口 | 本地处理 |
| --- | --- | --- | --- |
| 75 / C205 | u16 open token | 1403A4CB0 | 打开自己的系统收件箱，不据token授予付费权限 |
| 76 / C19738 | u16 category, u16 offset, u32 cache ID hint, u16 cached count hint | 1403A4DF0→14035C120→140387700 | category0普通、1付费、2账号；仅0开放。后两项不是服务器容量/归属 |
| 77 / C24686 | u32 mail ID | 1403A4F30 | 读本角色邮件并设已读 |
| 78 / C18671 | u32 mail ID | 140EA2A70/DeleteMailBtn→1403A4820 | 仅无附件邮件可删 |
| 79 / C38384 | 寄件原件完整字段尚未接收解析 | 1403A5130 | 玩家寄件拒绝，不视为已支持codec |
| 80 / C56511 | u32 mail ID, byte delete-after-claim | 140EA2F20→1403A4A30→140385160 | 单封物品附件 |
| 81 / C32868 | u32 mail ID, byte delete-after-claim | 140EA2F20→1403A4920→140385160 | 无金币附件生产者，拒绝 |
| 82 / C49476 | u32 mail ID | ReturnMailBtn→140EA2E50→1403A5030 | 退信拒绝，**不是删除消息** |
| 324 / C26480 | byte account, byte gold, u16 count, count×u32 ID, byte delete-after-claim | 140D0B5F0→1403A4B40→140387660 | account0/gold0批量物品领取 |
| 325 / C38864 | byte account, u16 count, count×u32 ID | 140D0B5F0→14039D2A0→140386530 | account0批量删除 |

当前bool只接受0/1，选择1..100个不同非零ID，超界/尾字节拒绝；删除旧ID幂等只在本角色已分配范围内。所有资格由Game角色真值核对，不从客户端模板/数量生成附件。发送者ID具体VA以原注册映射和本次JSON台账为准，未核字段保持中性。

## 服务端消息

| ordinal / ID | reader / consumer | 线格式与用途 |
| --- | --- | --- |
| 542 / S30347 | 14037FE70 / 1404308D0 | u32 count + byte reset；reset清本地查询缓存并触发普通列表读取 |
| 543 / S808 | 141136370 / 140430790 | u16 count；每条MailInfo，若item模板非零紧跟公共DataItem；尾3×u16转bool：reset、complete、payment-category |
| 544 / S64428 | 141136520 / 140430A30 | 单条MailInfo，item模板非零时跟DataItem；阅读窗口/缓存 |
| 545 / S35286 | 141129050 / 140430660 | u16 count + count×u32 ID + u16 error；error0才删除客户端缓存 |
| 547 / S9248 | 141136570 / 140430AD0 | 8×u16；word0未读提示，word1语义未闭合本地0；word2/3/4驱动普通/付费/账号tab可见，word5/6/7为对应页数计算总量 |
| 548 / S63471 | 141136320 / 140430710 | MailInfo + byte刷新方式；领取后header附件模板0，**本包不带DataItem** |

列表偏移从0起，原生UI按每页10条请求/预取。第一页先S808 count0/reset1清旧缓存，再正常数据块reset0/complete1/payment-category0；新增系统邮件仅发增量块（complete0）和数量，不发送打开窗口消息。单封和批量领取后经公共`InventoryStatePublisher`发入包变化，再用无附件MailInfo/删除确认收敛邮件缓存。准备帧由共同完成出口发送，发送失败不能重发资产。

## MailInfo和附件

`141092930`在232字节本机对象上的字段顺序如下，**对象偏移不是线上偏移**：

| 对象偏移 | 线上字段 | 当前语义/本地值 |
| --- | --- | --- |
| +0 | u32 | 邮件ID |
| +4 | u32 | Field4未核，本地0 |
| +8 | u32 | 按140EA3C70回复资格推定发送者角色ID；系统0，推定不标完全确认 |
| +16 | string | 发送者名 |
| +48 / +52 | u32/u32 | 创建/截止秒；140D0E3B0以服务端时钟对截止过滤 |
| +56 / +88 | string/string | 标题/正文 |
| +120 | u32 | 附件模板；决定后续是否读取DataItem |
| +128 | u64 | 金币附件，本生产者0 |
| +136 | byte bool | 付费分类标记，本地0；140552B00按此选普通/付费缓存，不能误标账号 |
| +137 | byte bool | 已读标记，阅读后设true |
| +138 / +139 | byte bool/byte bool | 禁退信/付费相关控制未全部核实；系统本地1/0，结合sender0阻止回复/退信 |
| +140 / +144 | u32 key + 若key非零则string vector | 发件者TextIndex及参数，本地key0无vector |
| +168 / +176 | 同上 | 标题TextIndex，本地0 |
| +200 / +208 | 同上 | 正文TextIndex，本地0 |

本地文案为明确系统字面文本。附件复用当前库存DataItem编码，保留数量、绑定、品质和已生成属性；未领取的取得计时LP原件截止0，成功入包才生成期限。永久信内部截止0；当前原生有符号截止要求使用2038上界展示，见[模块边界](../modules/mailbox.md)。没有声称本地0/1默认是官服完整策略。

分类和自动删除的最终控件证据为`category-final.json`及`category-controls.json`：140D06DE0分别将Normal/Account/PaymentMailBtn绑定a1[38]/[39]/[40]，140D0C390绑定140D0A870/140D09640/140D0A900，三个handler分别选0/2/1。140EA3490读取的checkbox字面量为`MailDetailDelete`，结合DeleteMailBtn有附件时转领取，确认领取bool是领取后删除。早期把缓存第二类称为account的猜测已纠正；账号走独立缓存/消息，未在本轮开放。

## 原件与实现边界

LAN `192.168.1.9:13336`预检及实际模块SHA断言通过。原件在`work/exports/18.0.1.58_21b311448cd9/mail-20261016/`：`consumers.json`、`factories.json`、`readers.json`、`read-bodies.json`、`header-ui.json`、`sender-discovery.json`、`request-identities.json`、`request-streams.json`、`request-writers.json`、`mail-fields.json`、`actual-delete.json`、`delete-senders.json`、`delete-identity.json`、`header-render.json`、`ui-capabilities.json`。早期查询包含错位函数地址/Hex-Rays失败，原件保留；以最终reader body和实际UI控件链为准，不从错位decompile猜操作。

当前源码支持角色系统邮件，不等于原生17条邮件通知全支持。账号/付费邮件、寄件、金币/退信另需权威和当前规则；没有使用它们的空成功回复。源码/编译、集中测试、运行发布和实机边界见[实现记录](../history/implementation/items/mailbox-system-rewards-20261016.md)。

## .63玩家附件与金币确认跟进（2026-12-14）

当前样本f4db40f6dd13eb4d3c366f7f0b1a52a4dca9c2e08f6f9ab1df89428e140bc7d2/base140000000重新核寄件：C38384为三string、u16背包group、u16槽slot、u64金币、byte付款，0/FFFF表示无附件；两个u16不是模板/数量。发送整堆实际实例。普通/付款category0/1及count付款页入口已启用，账号category2仍拒绝。批量account/gold按两个独立bool读取。

金币确认S32492（0x7EEC）正文u16 count、count×MailInfo、byte刷新方式，无DataItem。注册141165379→factory1410B1A00/1410F2C00→reader141148050；dispatch141181AA0→consumer140431EE0。当前金币与付款字段按真实邮件状态编码，付款成交后类别仍保持付款、余额及附件清空。寄件、领取和退回业务/限制/原失败及实机边界见[邮件资产记录](../findings/mail-assets-20261214.md)。旧参考中的S0x1BEA在当前样本属于BattlePointInfo，不用于金币邮件。
