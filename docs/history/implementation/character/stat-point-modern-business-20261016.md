# 五服务六轴加点保存入口修复（2026-10-16）

## 实际故障与范围

用户反馈角色面板攻击点数7、三轴LV0，加点无法保存。当前运行Map日志 `work/logs/20261016/services/map/0a0be6778a4a4a8b841c84084db5fb87/stderr.log:41` 明确记录 `character=191, message=2180: business handler is not migrated; no success was published.`。客户端请求已到达Map，现代Map业务消息集合没有C2180/C49976，Game业务分派也没有对应处理；旧SceneCompatibility存在处理器不代表现代五服务已接入。本轮未重新查询IDA，继续复用已核当前客户端线格式。

## 变更

- MapGameBusinessMessages纳入分配和重置两类消息，保留会冻结真实来源的普通共同完成入口；不放入AssetObservation。
- GameStatPointBusiness复用CharacterStatPointStore.PlanMemory，完整校验预算、六轴上限、重置费用并重建统一永久贡献；不引入直接SQL、额外连接或独立保存队列。
- GameMapBridge共同提案分派新增该规划器，LocalServer暴露已组合的点数服务。Game只提供永久贡献；Map通过既有InstallProfile、公共属性工厂和ReleaseActionAsync生成保留实时Buff/Fury/HP的面板输出。
- 成功回传两侧S59686；重置有实际费用时附公共金币余额通知。拒绝回传S1978、两侧当前状态和原有文字提示，避免客户端预览残留。
- 点数、费用和永久来源仍作为同一普通Game资产变更，后台经Archive保存关联前缀；Received/Queued不冒称Committed，未改保存时机、生命周期或数据库结构。

## 验证

实际故障仅执行新增最小复现组 `Modern Game stat point allocation source and snapshot reproduction`，未运行全量或旧模块回归。构建 `dotnet build tests/Impact.Server.Tests --no-restore --nologo -v quiet` 连同生产依赖通过，0警告/0错误。

新增组首次因夹具仅使用定义Catalog、缺少完整装备贡献Adapter而失败；夹具改为与生产相同的ClientMainWeaponStrengtheningAdapter后重新构建，复现组 `selected=1 passed=1 failed=0`。失败没有改成业务数值回退。

通过范围：8级7攻击点分配、攻击/防御六轴、原生Map消息准入、共同来源分类、点数来源进入Map投影、永久属性重建不重复累加、点数值跨Archive序列化边界、资料驱动重置费用、空侧重置不重复收费、余额不足/超预算/非法侧/包长/零增量拒绝并恢复两侧状态。规划全过程未创建业务数据库文件；未触碰实际角色数据。

4个生产修改文件的 `server:reuse:check --files ...` 通过；未确认新静态字段，因此没有执行数据库字段检查。最初uv默认缓存及TEMP权限错误后，采用进程级work/cache/uv与work/tmp目录完成检查，未修改系统设置。修改文件diff空白检查通过。

## 发布及待集中测试

本轮未更新、停止或重启运行服务，因此当前客户端仍不能使用新入口。用户授权更新后才能交付运行版本。

待集中测试：真实跨进程分配/重置与Archive Committed保存、退出重登恢复、Buff并存与HP上限变化、发送失败后的同源防重/共同完成恢复、真实原生UI。内存及序列化复现不等于PG落盘或实机通过。

修改前在用文档保留在 `docs/history/snapshots/20261016-stat-point-business/`。
