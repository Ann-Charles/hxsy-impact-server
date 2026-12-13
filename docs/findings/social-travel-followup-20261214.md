# 趣事存档、公会状态、文字寄信与地图传送石

用户反馈彼得/山姆对话后无成就、称号，公会创建只提示重试，寄信提示不清楚，传送石仍不能用。本轮不提交或推送GitHub。

## 原因与改动

- 公共CharacterExperienceStore.SaveProfile按具名字段保存差量，漏了Achievements和Gathering。此前纯提案、JSON往返检查未覆盖实际PG差量，不能作为存档通过的证据。本轮补入同一公共存档、字段验证及角色容量核算。
- 角色1已经属于公会1、名称「1」，成员zod/rank1。重复创建被Archive正确拒绝，但原回包丢掉领域原因。现用GuildError保留原因，明确提示已有成员、等级、金币或重名限制；已有成员时重发真实快照，不扣费、不重建或改名。公会GUI恢复及新角色创建仍待实机。
- C44970原只接零上下文任务目标；地图NPC/怪物寻路发mode2/node/floatXY，原codec拒绝。现接入同一传送石消费、实际Buff免费资格和共同移动/跨图到达。客户端XY只选择原生物布置，不允许任意落点；地图等级限制保留。50级门槛与实际新手Buff规则不变。mode3/4等未核目的地仍拒绝。
- 传送石右键返回使用说明，不消耗道具；应从任务目标或地图NPC/怪物寻路确认传送，不冒充传送阵使用卡的打开列表行为。

## 趣事历史补发

CharacterQuestAssetStore从现有场景进度表投影Runtime来源、completed1、termination0的正数map/root/step，数量有界，不另存完成真值。ClientAchievementCatalog只推断闭合、无循环的受限静态图；按MapSceneEventProgression累计条件、动作及TriggerEvent子图的最大步数。持久步数等于所有动作分支执行的最大值，才补其中成就。动态回调、巡逻、传送、循环、提前结束及少一步不推断。补发不重放原剧情或Buff。

当前角色S002/root204的37步记录足以补成就104；Completed任务另补主线成就1，共13点、称号1「启源使者」。该趣事104本身未配置独立称号，不能按“每段对话一个称号”发放。新补时间记实际补发时间，重复恢复不重复计分。称号佩戴和属性贡献仍待接入。

## 玩家文字寄信

PlayerMailStore复用Archive关闭词汇、严格角色顺序、真实owner fence及回执恢复。发送向player_mail_queue写固定收件人/发件身份/标题/正文，不直接改其他在线角色资产。唯一recipient/queue_slot将每人待收队列限制1000封，不增加角色锁或轮询。收件人登录、打开或刷新邮箱时用自己的严格命令导入原CharacterMailbox；入箱与删除队列行同一PG事务，避免重复投递和删信后重生。

本地普通文字政策免邮费，沿永久邮件保留规则；标题256字节、正文4096字节。支持离线收件，在线角色打开/刷新列表可收，尚无实时新邮件推送。SenderCharacterId供原生回复使用。发件角色删除不阻塞或删掉已排队邮件，保留历史sender ID/name；收件角色删除则级联清除自身队列。

玩家物品/金币附件、付款、账号分页和退信仍未接通，给明确原因且不扣物/钱。当前原生空附件为source0/quantityFFFF，不能误当65535件物品。显式upgrade-player-mail安装队列；fresh business-v1包含公会和邮件表，登录不建表。

## 原生依据

当前game.bin SHA256 f4db40f6dd13eb4d3c366f7f0b1a52a4dca9c2e08f6f9ab1df89428e140bc7d2，base 0x140000000。本轮远端192.168.1.5:13336超时，无远程重启通道；随后本地127.0.0.1:13336预检/survey匹配数据库b1d9e072、work/database/ida-bank-tabs-18_0_1_63/game.bin.i64，未移动或关闭IDB，未新增V15来源。

- 传送sender1403A6230为5×u16/2×u32；vtable1414CE370/getter140383048引用word141762D48，注册14115F785使用44970。任务确认140C98780为零上下文；地图确认140794370为mission0/life-type/biology/mode2/node/floatXY。
- 寄信sender1403A5CC0、UI140D02130：三字符串、两u16、u64、byte；reset140D007E0为空附件0/FFFF、gold0/payment0。38384注册/getterword141762CB4一致。
- 成就14043EBB0/reader14113B9F0重新核对；公会reader14118B450/dispatch1411AD7F0/consumer14044EEA0的头、58字节标量和成员行再次核对。静态消费者不代替GUI验收。

有界原生摘要work/tmp/social-travel-native-evidence.json，预检work/social-travel-ida-*.log。参考端仅用于查找模块形态，未移植其未核模板号或非原子扣款。

## 检查和部署

真实角色1/库存/历史最小复现：补1、104/称号1，少一步不补，重复幂等；地图mode2解析到NPC10206配置点(529.58,345.207)，输入(1000,1000)不会成为任意落点，真实持有传送石的纯提案扣1。公共SaveProfile/PG读取确认成就、称号和采集进度保留；文字邮件空附件解析、排队、准确发件人/正文导入及重复导入0，已有公会的类型化拒绝和提示通过。PG玩法检查在同一外层事务回滚，未实际投递、发奖、建会或清owner；队列DDL保留。日志work/social-travel-repro.log。

生产必要增量构建0警告/0错误、25个修改服务端文件reuse轻检通过；未跑全量回归。日志work/social-travel-build.log、work/social-travel-reuse.log、work/social-travel-schema.log。沿公共管理器dev-stop/完整复制/build pins/启动部署，五服务Ready且认证、Pending/Unresolved均0、6545–6548监听。日志work/social-travel-deploy.log和work/social-travel-after.json。构建1,377,636,327字节，低于5GB；Git索引未改，未提交或推送。

待用户：完全退出旧客户端重开，核成就104/总积分与启源使者、重登保持；打开公会「1」、重复创建提示已有公会且金额不变；无附件文字寄信，收件人打开/刷新、阅读、删除、重登；任务和地图NPC/怪物确认传送、同图/跨图、缺石/受限状态拒绝。新角色成功建会、GUI完整性、邮件附件和传送mode3/4不能据此宣称通过。

发布范围：本记录保留本地运行批次事实。首个公共提交排除了采集修复；用户随后明确授权追加上传，本PR已接入这些采集改动，详见[发布清单](release-guild-mail-travel-20261214.md)与[采集追加说明](release-gathering-20261214.md)。
