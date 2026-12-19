# 玩家邮件物品、金币与付款

用户要求开放物品、金币附件及付款邮件。本轮不提交或推送GitHub，客户端仍需用户验证。

## 流程与权威

寄件、领取与退回接入现有角色顺序、StrictInventoryAsync、Archive关闭业务词汇和真实owner/version fence。PlayerMailSend及PlayerMailClaim均属于ChangesRoleAssets；沿原严格回执与必要的冷恢复安装邮箱/钱包/库存，不使用只装库存的typed patch覆盖邮箱。Map状态输出只发生在实际提交后，发送失败不能重寄或再次扣款。

玩家寄件的两u16实际为背包group与slot，**不是模板号、数量**；空附件0/FFFF。Game固定真实完整实例，Archive再次核原位置及全部实例字段，整堆移入待收队列，需拆分时先在背包拆堆。复用公共ConsumeInstance、PlanItemConsumption与InventoryDeliveryPlanner/AddItems，保留绑定、品质、强化、附魔及既有截止；不重置有效期。已绑定bit0x10、静态禁止交易0x8和禁止邮寄0x10000拒绝；实例0xC0作为本地保守限制，当前feature70尚未完整映射，未宣称官服无条件限制。

普通金币附件在寄出时实际扣款；普通物品和金币可分别领取，领取后删除只删除已经全部清空的信。删除尚有任一资产的信仍拒绝。金币本地沿现有钱包上限int.MaxValue最小货币单位，单封亦限制于该范围；免邮费不等于免附件金额。

付款邮件必须有物品、价格大于0，寄件人只寄存物品，不先扣售价。收件人领取物品时同一PG事务预检背包、扣实际货款、交付完整实例、清原附件和价格，并向原发件人待收队列追加普通金币结算邮件。不直接修改另一个在线Game角色的钱包。卖方刷新/打开邮箱后领取货款。原付款类别保持不变，避免客户端普通/付款缓存串页；已付款信无剩余资产且不可退回。

退回普通玩家信时只退剩余物品和普通金币；退回尚未付款的信不把标价当金币。退回信和结算信不可再退，系统奖励不可退。队列满、收件角色缺失、满包、余额不足、资产不符等失败整笔回滚。原命令重放沿既有Archive回执；再次领取已清空或已删除的本角色ID不再次发物/扣款。批量领取按原生account/gold bool分开，不把gold误当支付类别。

收件仍由收件人自己登录、打开或刷新邮箱时严格导入；入箱和删队列同事务。没有实时新邮件推送。账号邮箱不在本批范围。

## 当前原生依据

同一.63 game.bin SHA256 f4db40f6dd13eb4d3c366f7f0b1a52a4dca9c2e08f6f9ab1df89428e140bc7d2，base140000000，沿本地MCP会话b1d9e072，前置远端故障与本地预检见work/mail-assets-ida-remote.log、mail-assets-ida-local.log。未新增V15研究。

- 140D02950取word+520/+522，经1404B6AF0定位完整背包实例；140D007E0复位为0/FFFF。1404BBA40及发送校验分别检查实例绑定/状态与静态禁止交易/邮寄。
- 140EB4610普通领取分别发送物品和金币请求，delete-after-claim来自MailDetailDelete；付款使用MoneyConfirmItem.layout，确认后走物品领取。
- 新金币确认是**S32492/0x7EEC**：注册141165379、factory1410B1A00/1410F2C00、reader141148050，正文u16数量、逐条MailInfo、byte刷新方式，无DataItem。141181AA0→140431EE0→1405590D0更新原缓存并发UI239/1004。旧参考端的S0x1BEA不是本客户端金币邮件确认；当前14040E580证实它属于BattlePointInfo，未使用。
- 列表付款标志、MailInfo金币与支付bool恢复原字段。发送完成沿原S808 complete事件通知NewMailWnd，失败保留寄件输入。

## 数据、验证及运行

旧库显式upgrade-player-mail增加attachment_json/gold/payment/returnable列，既有文字待收行默认无附件、0金币、普通可退。新库business-v1同步包含，不因登录自动迁移。公会本轮另有metadata_json升级及权限保存，见[实机跟进](newbie-guild-travel-20261214.md)。

真实角色1/模板10077/实际堆1，在同一外层回滚事务检查：原生group/slot、物品/金币寄存与导入、分开领取与不提前删信、重复领取不增发、付款扣钱/入包/单次结算、卖方领取货款、未付款退回不产生标价金币、余额不足回滚原物品、绑定限制、S32492及严格基线。没有创建账号、fixture或实际发送/转移资产。首轮暴露公共参数层将bool编码bigint，保留失败work/mail-assets-repro.log；SQL显式以<>0映射后通过work/mail-assets-repro-fixed.log。

必要五服务生产构建0警告/0错误，11文件reuse及修正文件复检通过；未跑全量回归。显式DDL安装后完整管理器部署，五服务Ready/认证正常、6545–6548监听，构建1,378,187,204字节，低于5GB。日志work/mail-assets-final-build.log、mail-assets-reuse.log、mail-assets-schema.log、mail-assets-deploy.log、mail-assets-after.json。Git索引未暂存，未提交或推送。

上述为部署时记录。服务恢复后，用户按本轮要求测试公会权限、普通物品/金币附件及付款邮件，回复“没有异常，推送更新”，随后指定公共仓库。退回、满包/不足款等未明确实机覆盖项仍待集中测试，PG回滚检查不替代客户端图形与交互验证。发布范围见[清单](release-guild-mail-travel-20261214.md)。
