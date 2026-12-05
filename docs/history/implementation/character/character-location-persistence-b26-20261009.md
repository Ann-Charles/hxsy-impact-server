# 角色离线位置保存与重登恢复 B26

2026-10-12最新要求：[位置仅在会话退出时保存](character-location-exit-only-20261012.md)。当前源码已取消下文的5秒移动checkpoint，保留下线/断连保存及重登；本文通过记录为历史方案，新行为待集中测试、未部署。

状态：当前 Impact 协议与既有源码中的固定落点问题已确认；SQLite 位置存储、场景恢复、合并 checkpoint 和最终下线保存已接入，两组必要短检通过。实机恢复位置待用户复测。

## 当前样本与证据

Impact / 源神启动 18.0.1.58，模块 `game.bin`，基址 `0x140000000`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
本文没有执行新的 IDA 查询，复用已归档的当前客户端协议证据：

- [场景初始化](../../snapshots/20261016/protocols/scene-initialization.md)：S28745 reader `0x140407F00`，初始化 `0x1403C3970` → `0x1403D18B0` → `0x1403EEC40` 消费前两个 DWORD 的 float32 XY；地图原键2对应场景资源 S002。第三个 DWORD 是朝向，不能填写高度。
- [移动协议](../../snapshots/20261016/protocols/movement.md)：C46982 writer `0x140387B60` 给出 SourceXY、TargetXY；S65238 reader `0x1408DA3E0` 和 bridge `0x140423E80` 确认已观察的 SourceXY。现有官服捕获支持源位置确认，不能把尚未到达的 TargetXY 作为下线位置。

当前规范资料库为 `work/runtime/sqlite/impact_client_18_0_1_58.db`。位置存储是角色业务状态，不复制规范静态地图资料，不以 V15 协议或旧地址作为当前字段证据。

## 根因与接入

既有 `ZoneSession` 每次创建 shared scene player lease 时固定采用 `(466.198,437.207)`，入场 S28745 也重新发送同一坐标。移动 SourceXY 已经更新共享 actor 的位置，但没有保存到角色业务库，因此每次重登重置落点。

新增 `Domain/CharacterLocation.cs` 和 `Persistence/CharacterLocationStore.cs`，业务 SQLite schema10 的 `character_locations` 保存角色 ID、原始 `map_client_id`、场景资源键、共享实例 ID、float32 XY 与 UTC 毫秒。
读写均检查角色账号归属；非法地图、场景、负实例、非法时间和 NaN/Infinity 不写库。SQLite REAL 对有限 float32 值可准确往返。
旧时间 checkpoint 不覆盖较新的位置记录。迁移只新增角色位置表，不更新角色、账号、进度或装备数据；没有记录的已有角色和新角色继续使用既有本地测试落点。

会话恢复时必须同时匹配当前地图原键、场景资源与实例。恢复值统一用于入场 S28745、共享 player lease 与后续跳跃的本地 SourceXY，避免客户端模型位置和服务端 AOI/攻击位置分离。
当前服务端只启用单张 S002 场景：其他地图或私有实例的记录保留在库中，并按当前本地默认落点进入 S002；跨地图实例恢复需要相应的地图运行与迁移消费者。
仅进入默认落点再下线不会覆盖原有的不可用地图记录。当前场景实际接受一次 SourceXY 移动后，才解除保护并按新位置保存；这避免临时本地场景回退破坏已有下线位置。

运行中从当前有效 scene lease 的共享快照获取位置，并按5秒间隔合并 checkpoint；正常下线、TCP断开以及服务端有序释放会话均在注销 lease 前执行最终保存。移动请求的 TargetXY 不进入持久化路径。
这沿用当前服务端接受 SourceXY 的移动范围，尚未增加碰撞、地形、移动模拟、地图范围与速度校验。突然终止进程不能运行最终保存，最多退回最近一次已提交 checkpoint；运行时重启脚本的直接进程终止同样不能当作有序下线。

## 本轮短检

新增两组检查：

- `CharacterLocationTests`：账号隔离、角色隔离、重开 Store、float32精确往返、地图/场景/实例资格、非法值回滚、较旧 checkpoint 不覆盖、真实 schema9→10 迁移保存原角色与背包。
- `CharacterLocationSessionTests`：TCP初始化无记录落点、SourceXY 与 TargetXY 不同、5秒 checkpoint、间隔内合并、有序释放最终保存、关闭客户端后的最终保存、连续两次重登 S28745 与共享 actor 同点，以及拒绝恢复不同地图/资源/实例；回退进入后直接下线保留原记录，接受当前地图 SourceXY 后才能更新为当前地图位置。

2026-10-09 15:47 最终私有构建退出0、0警告，两组短检均 PASS，包含不可用地图记录保护与接受新 SourceXY 后解除保护；完整日志为
`work/logs/20261009/character-location-b26-final-check.log`，隔离 runner 为
`work/tmp/location-b26-20261009/`，构建放在 `work/build/location-b26-20261009/`。
测试未改真实角色业务库、规范资料库或正在运行的服务。
实机验收步骤是移动到明显不同的位置，正常退出，再重登观察人物位置与周围 NPC/怪物视野是否一致；另一次可断开客户端连接后重登。

## 2026-10-10：schema12源码下的降级夹具兼容

总负责人新增任务目标/事件回执的schema12源码后，本模块只调整 `CharacterLocationTests.VerifySchemaNineMigration`：打开独立夹具库后，先调用共享 `MigrationTestSupport.RemoveModulesAfterVersion11` 清除任务目标和事件回执表，再执行原来的位置/快捷栏表删除与 `user_version=9`。避免以新库伪装schema9时遗留新表，使后续迁移重复CREATE。该helper由总负责人维护，本模块未修改共享helper或生产迁移。

最终版本断言改为等于 `CharacterStore.SchemaVersion`，不继续写死11；本次测试源码为12。原角色身份/外观、背包保持、位置无伪造记录等断言保留，实际验证schema9重新迁移到当前schema12。

2026-10-10 11:28私有构建0警告/0错误，`CharacterLocationTests`与 `CharacterLocationSessionTests`均PASS，覆盖降级夹具迁移及既有位置持久化、TCP checkpoint/断开/重入行为。定向runner为 `work/tmp/location-schema12-20261010/`，构建为 `work/build/location-schema12-20261010/`；日志为 `work/logs/20261010/location-schema12-build.log`、`location-schema12-tests.log`。仅检查该测试与本文档，没有全量检查、公共入口修改、生产代码修改、服务操作或运行数据库迁移；运行schema12更新及集成核对由总负责人安排。
