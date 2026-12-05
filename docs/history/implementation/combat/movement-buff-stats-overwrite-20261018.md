# 提振精神仍在但移速突然下降

2026-10-18。用户截图提振精神仍有29天，明确补充“图标还在，速度变慢”。本次修复公共属性发布顺序，不更改113218定义或增加专用效果例外。

## 现场与根因

当前Impact规范库f6ca索引，game.bin完整SHA为21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2；C_Enchant113218为提振精神，2051参数100，投影movement.rate=100。当前Map原实例70c21c5cd6b349ba8e12555c49faaeb4的stdout第25行13:19:40已发布113218，剩余25877149十分之一秒，后续没有该效果移除事件。

只读开发库中真实账号161/角色2807，当前等级16，Quest资产SceneBuffs仍有113218、Level1/Stack1、ExpiresUtcMs1794889321463、RestoreWithoutOnce=true。使用真实保存的角色、库存、Buff和当前Catalog重建：基础移动8，最终快照16.24（还含其永久来源）；S8825原始字段仍为8，S57191/key2最终值16.24。只做只读数值与封包核对，未创建模拟账号/角色/Buff夹具，未更改角色或PG数据；该重建不冒充全部在线短期效果的现场快照。

S8825自身桥已核会写ActorData+16，故任一库存/成长/任务等共同提交发布基础属性后均可覆盖客户端速度。原ZoneSceneRuntime.sentOwnMovementSpeed仍是16.24，快照速度没有变化时不会再发key2，形成图标还在但变慢。不是Buff到期或服务端加成贡献被删除；实际是哪一次操作覆盖，现有日志没有逐包记录，不反推某一固定触发。

## 变更

- PlayerDerivedStatsPublisher.PublishAsync将最终快照MovementSpeed的S57191/key2附在属性批次末尾，与原S8825同组；缓存包含该结果，同值普通刷新不重复发送。基础字段、倍率和持久事实不改。
- ZoneSceneRuntime.EnqueueCommittedResultAsync在完整共同提交组含S8825或速度基线不同的时候，从已安装Map快照在组末恢复key2；enqueue成功才接受sentOwnMovementSpeed，失败保留旧基线。纯无关帧/同值不额外重发，Buff撤销后用新的实际速度，不永久锁定加速值。
- 两个生产文件reuse通过，完整五服务生产增量构建0警告/0错误；未编译/运行全量或旧测试项目。真实数据只读计算日志real-character-read.log，不记为真实客户端行为/战斗或PG保存测试通过。未执行新夹具、账号分配或清理。

## 发布与并发处理

流水在work/logs/20261018/movement-buff-publication/。本次prestop确认旧五实例与初始观测一致，down all正常返回，Archive完成实际输出前缀，无强杀。随后刷新build pins失败，提示仍有进程；复查发现另一项并发更新已复制并启动新五服务，遂停止重复启停，未再停新进程，也未代发其它聊天消息。

当前Game/Map运行Core与本次完整构建一致，SHA256为F744BF0A1068746336FB758A82A160615F557AD0141E200E44B3F1C6F7DD8F30。全部运行目录逐文件核对54/15/58/52/17个文件零差异；认证inspect五服务Ready，管理6601–6605与外部6545–6548均监听。新PID：Archive33104、Login44184、Game42568、Map33344、Gateway23320。不能将另一路复制/启动声称为本聊天独立完成；本聊天完成了包含修复的实际运行版本和完整依赖核对，无重复部署。

原失败configure.log、原正常stop.log、并发stopped-inspect.json、Core哈希、after.json和runtime-files.json均保留。新Game stderr有启动期间GameConfigurationRead在kernel/bridge未就绪前的保留拒绝，当前已Ready；其余四个stderr为空。健康采样Game/Map/Gateway/Login Pending0、全服务Unresolved0，Archive Pending1为瞬时请求，不宣称全程零队列或无启动错误。

## 待验证

用户重新登录后，使用真实持久角色观察升级、换装、任务提交、拾取及技能后的加速是否连续；验证再施加/覆盖、减速并存、效果到期/撤销、跨图及断线重登。后续需要自动化时复用真实持久账号、不同账号职业配置及业务进度，不创建/删除夹具，并正常核对权威释放与Committed/Confirmed。当前源码/构建/部署状态不代表这些实机场景通过。修改前正文保留docs/history/snapshots/20261018/movement-buff-publication/。
