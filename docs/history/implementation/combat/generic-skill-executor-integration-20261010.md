# 通用技能执行链集中验证与运行更新

2026-10-10，Asia/Shanghai。本轮将正式目标技能共用执行链、装备2043消费者及已有2055移动控制接入同一运行构建。集中自动验证通过，本地运行副本已更新；用户已确认此次小兔子测试有实际击杀和可见debuff，其余实机边界继续待验，不登记全部职业或全部技能完成。

## 集成范围

- `ZoneSession.HandleTargetedSkillAsync`消费`PlayerSkillExecutionAdapter`，使用共享有序元素伤害、效果Runtime和原生buff通知；`PlayerSkillProfessionHooks`提供已有selector1 Fury职业钩子。
- 装备完整`ClientMainWeaponStrengtheningAdapter`消费2043及其metadata，保持其它未知效果资格校验。旧构建的76934/2043拒绝证据保留，不删除效果或按源核炮ID绕过guard。
- 同一构建保留普通自身登记Formula选行、准确来源快照资格、2055移动停止/拒绝及自然到期恢复；切换角色、背包/商店、强化等既有链一并集中回归。

当前协议和资料绑定Impact `18.0.1.58`：客户端SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，资源索引SHA-256
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
技能公式和效果算法的V15候选来源、地址及当前映射见[技能模块正式接线](all-profession-skill-combat-repair-20261010.md#正式通用执行接线2026-10-10)、
[装备消费者与旧运行对照](all-profession-main-weapon-combat-contracts-20261009.md#2026-10-10-运行前置拒绝复核旧构建未包含消费者)和[移动控制](../scene/scene-state-no-move-adaptation-20261010.md)。本轮没有新增IDA分析。

## 集中检查

最终`uv run --frozen task check`退出0：各注册组全部通过（114条PASS日志记录含场景内部明细），无FAIL或canonical SKIP；包括真实TCP的52333/52334及连续52333→52334→52333、既有技能/重连、装备与控制链。Python 9项、登录器19组、桥接、GM、RMI辅助自测、密钥搜索、抓包解密及转储读取检查通过。运行构建另执行`task server:build`，0警告/0错误。

初次全量入口在pre-commit启动前遇到Windows命令行长度上限。总负责人修复`scripts/dev/check.py`，按UTF-16命令长度分批，保留跟踪/未跟踪文件覆盖，任一批失败仍返回失败；新增3项回归覆盖长路径/引号/非BMP字符、批次失败不漏后续文件及单路径超限。中间一次检查捕获新增测试的行宽格式问题，修正后才取得最终全量通过。原失败日志保留，不将中间失败改成成功。

本轮日志和清单位于`work/tmp/generic-executor-integration-20261010-1a988827/`：

| 文件 | 记录 |
| --- | --- |
| `check-first.log` | Windows命令长度失败 |
| `check-after-command-limit.log` | 分批运行及新增测试格式失败 |
| `check-final.log`、`check-summary.json` | 最终完整检查及114组逐项PASS核对 |
| `runtime-build.log`、`source-manifest.json` | 运行构建、394份源码/项目/依赖与公共入口哈希 |
| `runtime-ready.json`、`runtime-consistency.json` | 运行身份、监听、构建一致性及数据库/源码一致性 |

源码在检查至运行更新间保持冻结，394份清单文件哈希未变化。模块可以恢复后续源码编辑；后续构建不替换已启动的独立运行快照。

## 运行与数据库

09:35:58确认就绪，PID `37736`。运行DLL为
`work/runtime/server/88e52910339949119618212064363d13/Impact.Server.dll`，SHA-256
`2dfe70c7a1ac786b02965cdcb40fabf3a0e0f0a8c4fd5d37577da37fd021f654`，与准备构建一致。
账号/登录/World/Zone的6545–6548全部由该PID监听，stderr长度0。
日志为`work/logs/20261010/local-server-093535-025.out.log`及对应`.err.log`。
这些身份限定本次启动，不表示后续时刻一直存活或用户角色已施法成功。

旧PID41952已由任务脚本停止，旧运行目录和状态快照保留。停止后使用SQLite backup保存一致业务库备份：
`work/runtime/sqlite/backups/generic-executor-integration-20261010-1a988827.impact.db`。
备份哈希和表计数见`business-database-before.json`。启动后`quick_check=ok`、schema11、表计数与完整逻辑摘要一致：
`8e6dc16d7e35b327fb5ea466ab2112532e97c953db28e071995cd44cccdbfee9`。
摘要覆盖schema及所有表行，未在文档输出账号、凭据或行内容。

场景启动为273处布置、275个演员、53处巡逻、68处暂缓，受当前本地活动配置影响；不与canonical回归中的391处定义混为同一运行状态。

## 用户实机反馈与装备投影

2026-10-10，用户在“角色技能、buff、战斗修复主负责人”聊天明确反馈：“有实际死亡，也有debuff”。原始用户反馈所在turn为`01a12380-1f27-7f43-adfd-6cbc638cc328`，聊天ID为`01a120f0-f61d-72a2-815e-b8181c42ed44`；模块记录见[用户实机反馈](all-profession-skill-combat-repair-20261010.md#用户实机反馈击杀与debuff已可见)。**已确认此次客户端测试发生实际怪物死亡，并可见debuff**，证据为用户实机反馈。

同一固定运行DLL的日志中，角色2于09:42:59至09:43:24有4次普攻、52333一次和52334两次started，未见这些请求的施法拒绝。started记录只确认进入执行链；本次击杀与debuff可见的结论依据上述用户反馈，不由started或目标离开可见集推导。

技能负责人使用该固定DLL的只读业务库探针确认：角色2装备76934的2043已消费，无unapplied项，保存及重建暴击伤害均为105。证据为`work/tmp/skill-live-qualification-20261010/readonly-after-live-result.log`，探针记载的DLL哈希与本报告运行哈希一致。这是实际角色装备投影的只读验证，未扩大为所有装备或职业属性的实机验收。

用户未逐次区分普攻、52333和52334的击杀归属，也未提供debuff ID、数值或期限。三种攻击分别独立验收、52334自身buff、精确伤害及元素增幅、buff到期/叠层/重连仍待实机。启动时`runtime-ready.json`的`clientVerified=false`保留原始事实，本节追加后续有限范围反馈；本次只更新记录，没有源码或运行副本变更，未重跑检查或重启服务。

## 待实机与未完成范围

由技能负责人继续核对小兔子普攻与52333/52334各自的命中归属、精确HP/伤害与元素贡献、52334自身buff、连续施法效果、到期移除、一次首命中耐久及重连。本次击杀和debuff可见已获用户反馈，不能再笼统列为完全未实机；未覆盖的数值、时序及Runtime边界仍需独立证据。

其它职业钩子、未映射效果宏、AntiStun/2164、完整修正来源及未支持的目标/参数模式继续按模块记录。保留无资格/未知输入拒绝，不公告所有技能修复或客户端实机通过。

## 后续运行更新：基础暴击伤害150%（2026-10-10）

按用户在“角色属性与成长负责人”聊天的直接要求，将本地基础暴击伤害100%修正为150%；
装备2043仍增加5个百分点，源核炮重建后为155%。这是本地基础政策修正，不新增官服数值证据。
生产改动为`CharacterInitialProfile.BaseCriticalDamagePercent`、默认`DerivedField48`及
`ClientCandidateEquipmentBaselineCatalog`共用基础值，详见[角色属性修正](../character/character-level-growth-current-20261010.md#2026-10-10-基础暴击伤害纠正)。
本轮没有加入下一批技能宏或武器模型绑定修复。

成长模块已验证21职业位、S8825编码、旧metadata刷新、受伤/死亡HP保持与重建幂等；
强化模块已验证空装备150、2043后155、损坏/卸下150及非重复叠加；技能模块已验证源核炮普攻/重连、
52333/52334及连续施法。总负责人集中`task check`首次退出201，服务端115组中111组PASS、
4组在公共`Program.cs`同一旧100%入场断言失败，其余前置检查通过，原失败保留。
总负责人将该断言改为独立的150%期望值，并给公共runner增加按完整测试名选择组的能力，
`task server:test -- "<PASS/FAIL完整组名>" [...]`可定向执行；未知名字拒绝，不把零覆盖算通过。
失败的4组全部定向复跑PASS，登录器19组、密钥搜索、解密6项与转储自测等原先未运行的后续检查也完成。
本次为111组既有通过结果加4组修正后通过结果的115组覆盖，未将首次`task check`记成退出0，未重复跑111组。
日志另有一条canonical场景内部PASS明细；注册组数量按公共runner名称逐项核对，不把内部明细计作额外注册组。

证据目录：`work/tmp/critical-damage150-integration-20261010-e0c86453/`。
`check.log`、`check-exit.txt`保留首次失败；`entry-recheck.log`、`remaining-checks.log`及
`check-summary.json`登记补验覆盖。公共入口/Task定向pre-commit通过；运行构建0警告/0错误。
初始与最终源码清单各440份，期间仅总负责人有意修改`Program.cs`与`Taskfile.yml`；
生产源码未变，最终清单至运行更新后保持一致。

10:54启动PID`53828`，10:59:09独立复核就绪。固定运行DLL为
`work/runtime/server/3d7f7346eaf54566947d509fa3f8442f/Impact.Server.dll`，SHA-256
`1ec699e76b0593491779da73f2b03c684c785dffa091b33ccfecd0e0c2f683d5`，与准备构建一致；
6545–6548由该PID监听，stderr长度0。日志为`work/logs/20261010/local-server-105439-970.out.log`
及对应`.err.log`，就绪与一致性记录为`runtime-ready.json`、`runtime-consistency.json`。
启动管理包装进程在就绪记录前未返回，已核对并停止本轮管理进程48420，再独立完成PID、哈希、端口与数据库复核；服务进程继续正常运行。

旧PID37736及其09:35运行身份保留为历史记录。停止旧服务后，以SQLite backup保存
`work/runtime/sqlite/backups/critical-damage150-integration-20261010-e0c86453.impact.db`；
更新前后schema11、`quick_check=ok`、25表（含sqlite_sequence）及完整逻辑摘要一致：
`c0a2ee537aa5c48c99575997af58ef929a81bd02b7bfa32d6d1ad01cb4303601`。
没有批量修改真实角色或重置数据，备份与前后记录见`business-database-{before,after}.json`。

加载与固定运行DLL相同哈希的只读探针验证21种默认Profile均为150%，角色2现有源核炮装备重建为155%、
无未消费效果、当前HP保持，日志`runtime-projection.log`。探针所见保存值仍为105%，
这是旧存档尚未正常重登刷新时的状态；正常登录/装备重建会持久化新基线。连接为只读，事务回滚。
本次运行更新`clientVerified=false`，150%面板与伤害仍待新实机反馈；此前击杀/debuff反馈只覆盖09:35旧快照，
不自动升级为本次数值验收。
