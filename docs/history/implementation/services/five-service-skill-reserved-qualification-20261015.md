# 技能预约内完整资格与实际参与者等待

## 现有实测证据

`work/tmp/five-service-mixed-combat-20261015/hundred-v6` 的 Map 实例为
`e60ea415-cd66-4996-85f2-b3b37d424d28`。对应
`work/logs/20261015/services/map/e60ea415cd66499685f2b3b37d424d28/stdout.log`
中，144 次技能拒绝与原生拒绝回包逐条对应：103 次 `SourceControlled`、25 次
`OutOfRange`、10 次 `SourceProfileChanged`、6 次预约 `participant-unavailable`。
三主窗口每角色实际移动和主伤害要求均已达到，但这些额外拒绝不能因此宣布完整通过。

10 次 ProfileChanged 对应日志行 4808、6378、7701、7710、7724、9859、10296、
11350、11359、11363。6 次预约拒绝对应 7246、7268、8394、10232、10503、11108，
角色均属于本次有购买/药剂的参与者；旧日志未记录预约持有者，不能进一步声称逐条证明
是药剂、目标生命预约还是另一项真实本角色来源。没有将它们放入合法拒绝白名单。

## 公共入口改动

- `MapRuntime.TargetSkills` 将现有整类技能资格提取为同一无 I/O 构建器。异步可见资格
  完成后再读取 Fury；首次构建用于发现实际参与者，预约成功后在该真实能力范围内
  完整重建 Fury、职业资源、属性、公式来源、时序、范围及执行器。
- `MapRuntime.Costs` 对重新得到的实际参与者集合与保留预约作精确比较。队友/宠物选择
  若变化，先取消尚未执行的预约再发现，最多四轮；不能把新参与者写入旧能力。原
  `SourceCache`、`FormulaSourceState`、控制、距离及原生准入检查均继续执行。
- `SharedSceneMapReservations` 在同一个世界短临界区内返回失败预约及实际参与者的
  原 root 完成任务。技能仅异步等待这些真实结果；等待前释放角色 `Commands`，完成后
  重新取得角色门并验证原角色仍活动、就绪且未退休/跨图，再重新取完整资格。
  不持有共享场景锁等待，不等待全场结果，不等待无关角色，不重算已接受的技能、
  扣物或随机结果。
- 死亡、替换 incarnation、资源故障或无法找到真实完成任务的占用仍保留拒绝。
  已安装结果未知时保留原依赖，不伪造成 Abort 或成功。

旧代码在实际预约前多次独立读取临时状态，确实存在完整描述与随后准入基线分离的窗口。
本次按真实预约收口这个窗口；不能仅凭旧日志把全部十次都归为某一种 Buff/Fury 更新。
没有改变 `OutOfRange` 的判断或把真实击退造成的失败算作移动/技能成功。

## 验证边界

总负责人后续验证：新增断言以独立 `Map skill reserved qualification, exact participant waits and unchanged guards` 组通过（`focused-reserved-qualification-final-report.json`），保留旧 cache / formula 守卫及四类无效身份的空等待反例。生产方案编译 0 警告 / 0 错误，修改文件复用检查通过。完整旧技能组在新增断言之前的 `Late dispatch caught up both hit keys or committed a cut twice` 失败，该历史问题已见 2026-10-13 记录，完整组不记通过；原断言未删改。百人实际结果由[集中测试记录](../../validation/five-service-mixed-combat-concentrated-test-20261015.md)维护。

新增断言挂入现有 `Player target skill capability, native transport and distinct timing gates`：
实际 root 的 Abort/完成任务、安装后未发布仍保留依赖、不同角色不相互等待、旧租约无
借用等待任务、旧属性描述拒绝、预约内重新读取后成功、预检无资源/发布以及一次实际
接受只产生一次开始事件。原公式来源变化的拒绝断言继续保留。

本次仅做源文件/差异轻量检查，未编译、未运行测试、未操作服务或数据库。
这些断言及百人混合窗口须由本批集中构建验证；需要对比重新资格新增 CPU 成本与真实
参与者等待时间。没有测得本次修改的性能收益，也未宣称百人全通过。
