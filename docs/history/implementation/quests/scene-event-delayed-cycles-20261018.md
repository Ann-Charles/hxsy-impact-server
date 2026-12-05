# 延时演出回环与显式传送模式54

2026-10-18，关联新持久账号从新手村至圣城的协议旅程。只使用当前Impact规范SQLite；未连接V15、未新增MCP分析。本批沿用父级已核对的当前game.bin输入SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` 与索引 `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。

## 原值和故障链

规范库 `S002.ini` SHA-256 `7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40`：

- `event32`，原source_row1578：`Event_If_MissionCheck 26 3277 13` 后播放 `Event_PlayEventCutScene NewcutsceneEV_002_09 13 0`，再 `Event_TriggerEvent 32 9 0`。这是有9秒间隔的自续排。3277的10秒效果113216通过宏1076(2,32)生产该来源。
- `gateway87` 引用geometry106，进入时生产 `event47`；该事件真实给予10977，再延时触发13→24。
- `event24`，原source_row1566：播放 `NewcutsceneEV_002_07` 后执行 `Event_Transport 2 32 0 54`。54是当前原值，未由本批证明其官服呈现语义。

修改前，整图校验拒绝所有回环，event32因此无图；Map接到真实效果事件后会保留故障并把该角色的SceneEventRuns标为Faulted，后续gateway生产也被停住。即使只解除回环，event47仍因24中的54模式不在旧准入集合内而整图失败。不能用注入10977或缩成对白子图替代这两条公共链。

## 公共处理

`ClientQuestSceneEventCatalog` 先收集完整、不可变的事件定义，再复用 `SceneEventGraphQualification` 做有界图资格。保留最多64定义、每定义64动作及1024回调预算。循环按强连通分量检查：每个定义在循环内恰好续排一条，整轮至少有一条严格正延迟，且不再向循环外派生回调；零延迟闭环、多重续排和外派生循环保留明确诊断。该保守策略不宣称覆盖任意官服脚本回环。

没有新增定时器或数据库轮询。现有 `MapSceneEventProgression` 按每次真实dispatch时刻计算下轮期限，条件和动作各自沿共同完成推进；条件不满足时不再续排。现有正常角色/场景退休清空Pending和Cursor并标记SceneRetired，不把取消的回调记成已执行。

`Event_Transport` 的正数map/normal-area/0家族新增原模式54准入，保留 `ScenePlayerTransport.SourceMode=54`。这是显式服务端本地候选路由，不证明54与0/53的官服表现相同。SourceMode没有其它生产消费者；实际迁移继续核对同一canonical地图、normal-area中心、实例、Map/world资格与共同完成，当前原生位置发布仍走既有S64633及S44113 mode110落地链。

同批新增的双参数NPCTalk目标也须成为原生任务快捷传送的合法活动目标。`ClientQuestNpcTransportCatalog` 复用同一 `QuestItemTransfers.IsTransfer` 家族映射，纳入明确Talk(5)，保留原生任务、NPC、当前阶段、同地图、等级阈值与请求上下文限制。不改普通追踪寻路、不把3244接取传送换成追踪传送，也不扩展本批终点后的3276任务链。

## 验证边界

新增 `SceneEventCycleQualificationTests.VerifyCanonical`，交父级公共链定向入口统一执行：当前event32三轮、按真实dispatch+9秒续排、条件拒绝不再排队、正常退休清空；零延迟/扩散/外派生循环拒绝与1024预算；当前gateway87→47/13/24完整闭包和真实10977生产来源；全部模式54原值及规范目的地资格汇总。它不写PG、不连接角色、不创建或清理夹具。

同一入口另覆盖3256/3257的六个实际双参Talk目标，以及非活动/无任务、等级、无关NPC/任务、额外上下文、无地图、畸形单参Talk拒绝。入口显示、原生快捷传送资格、实际跨服务位置变化与GUI仍分别记录。

修改文件轻静态检查已通过，最终记录`reuse-scene-cycle4.log`。前两次工具失败原文保留：本机TEMP访问失败，以及误把测试文件交给只接受服务端源码的检查入口，分别更正为工作区TEMP与仅选生产源码。初版组件把六个Talk目标均假定为Map2，`scene-cycle-replay2.log`保留NPC20247无同图落点失败；随后按真实唯一规范地图分别核Map609和2，保持生产同图门未放宽。正常依赖build14零警告零错误；最终`scene-cycle-replay3.log`通过正延时三轮/条件停止/退休、闭环负例、真实gateway87及原模式54：1045条同类原命令中821有规范目的地、9缺目的地、215非显式目标，缺口继续诊断。Talk六目标及阶段/等级/上下文等负例通过；不写PG、不连接角色。父级后续完整更新包含本批源码；实际3277飞行/进入目标、圣城到达与GUI表现仍分别验收，不以此组件或Ready冒称完成。
