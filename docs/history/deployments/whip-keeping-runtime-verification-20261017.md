# 快鞭乱舞修复运行核对（2026-10-17）

用户授权更新运行服以复测快鞭乱舞。核对期间，另一轮百分比药水完整构建和五服务部署于11:41–11:42完成，已包含本次公共持续技能资格修复，因此本聊天复用该完整更新，没有重复编译、停服或覆盖运行副本。

## 运行证据

- 修复源码与最小复现见[施放门修复](../implementation/combat/whip-keeping-admission-fix-20261017.md)。该历史记录的“未部署”描述保留为当时事实，当前运行边界以本记录为准。
- 11:43通过Service.Manager检查五服务，全部running/ready/authenticated为true；Archive/Login/Game/Map/Gateway PID分别为9436/37540/32116/29492/33496，启动于11:41:59–11:42:14。Gateway监听6545–6548，管理端口6601–6605正常。
- 各宿主完整构建目录与实际运行快照逐文件SHA-256核对一致，检查文件数分别为54/15/58/52/17，含构建附带的依赖和原生运行库。
- Map实际快照为`work/runtime/services/map/snapshots/20261017-0341591481051-b93530dc66f2/`。其Core与Game、Archive及最新完整构建Core均为`48e6f0edadb117d7b187922661cb6586eb7fc50ee4d1904fd674da72a4745838`；Map宿主hash为`b93530dc66f217c9e08c437ac95313078b5878eaa77fd6b79840148ec606e1db`。
- 只读加载独立诊断进程中的Map快照程序集，确认存在新增`ClientSpellVariableData.DefinitionFlagsRaw`及实际`PlayerSkillProfessionHooks.TryPrepare`实现；没有改写服务文件或调用游戏业务。
- 原部署流水在`work/logs/20261017/hp-percent-potion-consistent-{build,stop,configure,deploy,start}.log`。本次现场检查为`whip-deploy-inspect-current.json`及`whip-runtime-verification.json`，同目录保留首次核对记录。

## 验证边界

本次复用已有增量构建与资源资格最小复现结果，没有执行模块回归、全量测试、数据库迁移或业务探针。部署身份和健康不等于客户端玩法验收；用户重新登录后复测快鞭乱舞施放、5秒保持/松开停止、追击及动作表现，其余组合仍待集中测试。

更新前在用正文保存在`docs/history/snapshots/20261017/whip-runtime-verification/`。
