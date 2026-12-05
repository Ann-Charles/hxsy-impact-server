# 武器宝玉五服务完整更新（2026-10-17）

用户已明确授权更新。本批只研究当前Impact，不参考V15。实现与候选/实机边界见[公共接入](../implementation/combat/weapon-jade-integration-20261017.md)。

采用必要增量构建→正常停服→两项明确迁移→完整构建及依赖复制→启动→身份/端口/健康核对。GM和客户端文件未修改。真实角色奖励未重发；已交付角色在下次入场公共资格中只补功能。

- PG `inventory_containers.kind`扩展0/1/2，新增宝玉所有权类别；工具upgrade-weapon-gems成功一次。无普通玩法DDL。
- 当前规范SQLite C_Level原列81改为weapon_gem_slot_expert_level_requirement_raw，字典/导入/迁移/消费者同步；工具报告rename1，原来源字节与行身份不变。
- 实际PG保存重载最小组通过；初次检查暴露功能差量保存漏项，已补公共SaveProfile/Patch/容量估算并重编最终构建。原失败完整保留，未以登录补齐掩盖保存缺口。
- 46个修改服务端文件与规范库语义检查通过；未执行全量检查/回归。
- 五服务全部认证Ready、接纳新工作、未决操作0；196个运行文件逐一与build一致。

| 服务 | PID | 实例 | 文件数 |
| --- | --- | --- | --- |
| Archive | 31592 | 0705d935-8a84-4ddb-b946-7fd74021b6c7 | 54 |
| Login | 14608 | 8156133a-051f-44fb-a272-20bdc231b130 | 15 |
| Game | 7032 | a69956c3-0510-4cc0-b455-7bd7030f0a65 | 58 |
| Map | 6960 | a2e9f413-1e27-4d33-a9d8-b0da4bad43ce | 52 |
| Gateway | 33280 | 134a3aa6-d762-4f89-94d6-eeb6893d9253 | 17 |

Gateway监听6545–6548/6601，Login6602、Game6603、Map6604、Archive6605，PID与实际宿主对应。Core SHA256 `1390690b5c0b18a0b38ef8b709efdb44df8bac85361a9f7898134f20b8d3888e`；Game `93b21d94cd0c86824625da8cb255489231897f0d262b40d66c5e4e3dcbc7953f`；Map `274e4c83731abc0ec73aab6e7ea195a75efe60b6d3dc174f07486ad44c55b0d9`。测试携带Core/Game与最终生产/运行文件一致。

证据目录 `work/logs/20261017/`，前缀weapon-jade：before-inspect、fleet-down、pg-upgrade、field-migration、pg-reload-final、reuse-final、final-host-build、refresh-pins、fleet-deploy、fleet-up、fleet-after、after-inspect、ports与runtime-verification。up外壳等待继承输出时，管理器已退出、独立status/inspect均确认五服务Ready后，只关闭命令PowerShell外壳，未中断游戏宿主。

当前尚未进行真实客户端验收。用户需完全退出并重启客户端，复测原130101右键、根页面/宝玉页、装入/卸下/属性、已交付3242补功能与重登保持。真实队伍战斗触发、专精切换/学习/重置与槽位门待集中/实机；非零宝玉强化、期限、170注魂不在此次支持范围。
