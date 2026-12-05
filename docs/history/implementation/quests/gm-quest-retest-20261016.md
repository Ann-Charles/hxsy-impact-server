# 通用GM任务重测与角色191实际执行

日期：2026-10-16。用户授权实现通用GM重测并将当前角色重置到3234已交付、3235未接，清理相关后续，奖励保留。本轮没有进行IDA分析；任务定义和依赖使用现有当前Impact Catalog，不新增协议或将V15视为当前协议证据。

## 实现与事务

- `GmQuestRetestStore.cs`／`.Commit.cs`：独立重测计划、完整预览指纹、离线归属/版本校验及PG原子提交。当前Catalog的AcceptCondition `If_FMS` 递归后继闭包，包含OR列表及open条件；没有特定3235、锤子或其它生产ID例外。
- 选中根及实际已有记录的后继；撤回进度、目标、任务追踪，解除相关AcceptCloseMission禁用；清理任务/道具来源场景事件、图进度、可定位击杀/交谈回执、Buff、道具冷却和恢复来源。任务道具来自完成回收表、接取发物与物品目标引用，限定主包并使用 `InventoryConsumptionStore`。任务资产/档案复用公共保存，不直接重置整角色。
- 保留前置必须已经Completed，不伪造历史；未开始的未来任务不写入新状态。经验、等级、货币、既有奖励、源神、位置及其它档案不回退。回收模板与受影响任务奖励模板重叠且缺少实例来源时拒绝，不能通过模板假装区分奖励。
- 其它活动任务共享道具/Buff、未归属待执行场景来源、未完成传送、保留前置位于闭包等情况产生可定位阻断。任意脚本的隐式依赖、额外仓库和无法归属的历史来源没有声明自动覆盖。
- Apply锁角色资产行，重新计算预览hash，要求owner_token为空；同事务清理和保存，推进asset_version及owner_epoch，阻止旧异步前缀覆盖。Game另检查在线内存资产；在线角色必须正常离线，不强制踢出或绕过租约。
- 新表 `gm_quest_retests` 保存稳定request_id、账号/角色、正文指纹及提交结果；PG事务advisory锁防同单并发。同单同参回原提交结果，同单改参拒绝。此表已在选定开发PG显式安装，不由普通游戏启动DDL，也不是周期备份。
- Archive闭集typed Preview/Apply操作和Game Management接入；GM通过Management身份调用Game→Archive，不新增GM业务PG池、SQL接口、轮询或线上资产缓存白名单。

## 入口

GM：角色管理→角色详情→任务重测，起始ID、可选已交付前置、原因→预览→按此预览执行。展示撤回任务、解除禁用分支、回收道具、Buff和阻断；执行绑定原预览hash及稳定操作单号，超时重试原单。页面JS语法已检查，未做浏览器渲染/点击验收。

HTTP（复用本机GM管理门）：

```
POST /api/gm/quests/retest/preview
{ accountId, characterId, rootMissionId, preserveCompletedMissionId }
POST /api/gm/quests/retest/apply
{ requestId, selection, planHash, reason }
```

PostgresSetup补 `upgrade-quest-retests <workspace>`、`preview-quest-retest <workspace> <selection.json> [output.json]`、`apply-quest-retest <workspace> <request.json> [output.json]`；正常工作台使用五服务入口，CLI为显式维护入口。

## 最小验证和边界

定向Task `server:quest:retest:repro` 仅选 `GM quest retest dependency closure, offline fence and durable replay`，结果 **selected=1 passed=1 failed=0**。使用已选开发PG的一账号/一角色，结束清理；没有GUID测试schema、复制全库或全量测试。

覆盖当前3235后继与前置、合成另一任务族OR/open依赖、无关分支保留；在线拒绝、离线执行、失效hash、同单重放、同单改参；保存后真实Attach重载验证只留前置Completed、目标/来源/道具/Buff清除，无关奖励及经验保留、非相关回执/追踪保留、3235重新接取资格通过。初次夹具将1234误作无关任务，实际在闭包内导致断言失败；改用不在闭包内的49949后通过，没有据此修改业务闭包规则。

最终五服务宿主增量编译和GM增量编译均0警告/错误；最终8个生产文件reuse通过；GM JS语法检查通过。第一次最终reuse调用未设置临时目录遭Windows TEMP拒绝访问，改为工作区进程级TEMP/TMP后通过。没有全量回归、压力或故障注入；未知/复杂脚本、并发登录/异步保存竞争的组合故障、页面交互和真实客户端重登接取/动作/连续交付待集中测试或实机，不把PG通过当UI通过。

## 运行更新

必要构建后正常停止GM及五服务、Archive最后排空，刷新完整依赖pin并部署/启动，随后启动GM。五服务鉴权Ready，未解决操作数0；完整196文件与构建核对一致，Core/Game与定向验证依赖一致。GM `GET /api/gm/status` 为connected=true、storageProvider=archive/postgresql；角色详情与两个任务重测HTTP入口已实际成功。

| 服务 | PID | instance |
| --- | --- | --- |
| Archive | 27800 | 5623b6a8-e26f-48f8-a18e-9eb585816afa |
| Login | 18532 | f8d4ddb7-fcfd-4d8f-b6dd-6d3f11b30f46 |
| Game | 34952 | d899116e-ebfd-4807-b2f8-40b39475ae77 |
| Map | 5548 | 2016e500-836b-4386-ab19-cae82ce005d3 |
| Gateway | 21388 | fc2020c2-5868-449f-99dc-1af16e021383 |
| GM | 7792 | work/runtime/gm.local.json |

运行Core SHA256 `4cdd00aa3f90f26cba9f414230c4118bb80f42e2cd1a195b1a38c27b3787f3c7`；Game `5a3a88b1ca4bdcc9217e280c9e3bb515f6daf9056991025598ea6e513cad7c18`；Map `832474e044719f51438cbaeda8c80505106813c2cc5f8f5eeaec82b9beb9f3a2`。这些是本次检查时的运行事实，不是持续监控结果。

## 角色191实际重测

通过已部署GM新HTTP入口执行，账号161、角色191，保留3234、从3235重测。20:34:29 +08:00提交成功：

- request_id：`249d228e-0daf-4420-af3c-e05f714b5fcc`。
- 预览asset_version=181、owner_epoch=10，hash=`b8d85e800b269f036687aeed9e0b32f696dac515bde90c0d5c4ea2fcf2a66141`，无阻断。
- 撤回已有3235、3236；其它尚未接取后继不造状态。清理Buff45131、冷却2147513945，当前无需要回收的主包物品。
- 提交asset_version=188。定向持久化读取3234仍Completed（Status=1、Revision=4）；3235和3236的progress均null，即未接取。
- 前后等级5、经验4849均不变；货币extendedProperties、背包8条实例及数量完全相同。角色档案唯一变化属性为QuestTrackingSlots（清理3236追踪）；HP/其它属性亦未改。
- 角色尚未由用户在客户端重新登录验证。3235重新接取资格是在开发PG最小组验证，不把它冒充角色191实机已接成功。

## 证据与正文同步

原始输出均在 `work/logs/20261016/gm-quest-retest-*`：repro、最终reuse、build、fleet-build、gm-build、部署启停、fleet-after、runtime-verification、selected-preview/request/result、selected-character-before/after、selected-mission-3234/3235/3236及selected-retained-assets。没有将账号凭据或连接配置写入文档。

在用正文更新quests/gm及status两行；修改前完整版本保存在 `docs/history/snapshots/20261016/gm-quest-retest/`。本报告由findings定稿归档，源代码、定向PG验证、发布与实机范围分别记录；没有新增字段确认或协议结论。
