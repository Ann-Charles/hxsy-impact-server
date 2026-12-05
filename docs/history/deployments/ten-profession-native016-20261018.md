# 十职业第十六次正常发布：普通攻击准确参与者预约等待

日期：2026-10-18。本记录仅独立核对已完成的C16构建、正常排空、完整复制、启动及部署核验，不重新执行verifier或查询业务PG。常规更新沿用户授权完成；本轮文档核对没有操作服务、构建、真实角色或当前战斗。

## 触发、源码与原失败边界

[B006原失败](../../../work/logs/20261018/boss-b45903-43460-cut15-006/failure-team-B.json)真实保留：双刀2959在候选距离内的C31053收到S1978，具体server拒绝原因未由当时原件确认。不能由源码存在预约缺口，反推它就是B006已证根因。

[实现记录](../implementation/combat/ordinary-admission-pending-cut16-20261018.md)补齐公共普通输入对真实参与者completion的区别：存在准确原root任务才释放owner Commands并等待实际闭环，随后重新核Entry/lease、目标可见性与incarnation、资料及参与者集合；仍走原公共预飞、成本与共同完成。无实际pending或资格/预飞拒绝仍按原C31053失败出口，并新增准确phase/reason诊断；不以sleep、任意重试、扩大范围、改HP/CD/RNG或单ID特例代替资格。

本轮唯一生产源文件 `src/server/Services/Impact.Map/Runtime/MapRuntime.Costs.cs`，SHA-256：

`A86E5F879F9B2B3B908286677470D67CF218C7A89B22C36C7A3BB76B3C3045BB`

作者原静态边界、ownership/incarnation/asset与共同完成约束详见实现正文。本发布审计实读该文件SHA与冻结值相等，没有扩大为重新验收全部代码或确定B006因果。

## 已完成的必要检查与正常发布

1. `ten-profession-native016-reuse.log`记录该单一修改文件PASS，`semantic fields checked=False`；没有字段升级或新数据库结构。
2. `services:build`单次必要增量构建成功，**7.26秒、0警告、0错误**。47项宿主输出及依赖已固定在 `ten-profession-native016-build-fixed.json`。
3. `normal-down.log`中的旧Gateway/Login/Game/Map/Archive五个准确instance全部 `Phase=Drained, PendingOperations=0, UnresolvedOperations=0`，随后各 `stopped=true, forced=false`。旧Map为C15 `29779e2c-493b-4923-bf9d-dd559bda6190`；没有异常kill或代替原owner释放。
4. 停服后执行 `services:config:applications -RefreshBuildPins`，五份现有配置均 `existing=true`，输出明确保留原keys及PG target；不把它写成新账号或新库。
5. `services:deploy all`将五个完整宿主构建及依赖复制至新的runtime快照，各 `deployed=true, started=false`，随后 `services:up`启动。部署脚本逐阶段核exit code，在正常down失败时不会继续复制。
6. 已保存部署核验为五服务 `running=true / ready=true / authenticated=true`，自身health均Ready、Active且可接新工作；全部Unresolved0。**Archive Pending1、RetainedBytes6163保留**，其他四队列Pending0，不声称所有Pending均0。Login的Archive依赖状态为Alive，指向准确新Archive instance；Login本身Ready。

### 固定生产产物

| 产物 | SHA-256 | 与C15比较 |
| --- | --- | --- |
| Gameplay.Core | `1F756C283704CF418E59C59FEA36D04583BE22476DECD081812C882DE6A69718` | 不变 |
| Game | `13F5B7738E8203A51242C7314562669BF33484A83E72A7208F863F5798D23A7A` | 不变 |
| Map | `2C1A324C50FA0B994739A4CB9BC652AE9F3568FCD3EEEDCFF81A80D44637C6ED` | 本次公共入口修复 |
| MapHost | `7A7EA1CD0E137F32C9C9C6D5E89000C45DD3BD97033470477665F43FD2C997D9` | 对应必要构建 |

对C15与C16的47项完整manifest按原路径逐项比较，只有Map、MapHost两项SHA变化；其余45项相同。本次独审另将47项逐宿主映射到build-fixed清单，逐项核已保存 `Match=true` 与SHA，并实读对应构建文件及新runtime快照文件，**47/47全部匹配**。角色计数为Archive11、Login6、Game13、Map10、Gateway7。这是各宿主自己的完整依赖集合匹配，不要求不同宿主下所有同名DLL必须跨宿主同SHA；既有Compatibility依赖差异没有被改写。

### 发布时运行身份

| 服务 | PID | Instance | 管理端口 |
| --- | ---: | --- | ---: |
| Archive | 34580 | `bd162677-f2c5-4b9c-b00f-42c50ef6a91a` | 6605 |
| Login | 43740 | `aef60863-62dd-46b9-9d1a-814ba43eae2f` | 6602 |
| Game | 33400 | `a079dc5d-ccda-48d5-8197-8a4616172c2a` | 6603 |
| Map | 16564 | `fe789d09-b870-4d9d-bfae-5f17f51bf7a1` | 6604 |
| Gateway | 41008 | `187c2bbf-af1d-428d-b48f-e64bcaab962f` | 6601 |

新Map快照为 `work/runtime/services/map/snapshots/20261018-0028113528556-7a7ea1cd0e13/`，固定运行MapHost的实际SHA、health.BuildHash及上述manifest匹配。Map双日志路径为 `work/logs/20261018/services/map/fe789d09b8704d9dbfae5f17f51bf7a1/{stdout,stderr}.log`（以deployed-fleet.json记录为准）。Gateway6545–6548四个端口在已保存核验中均由**PID41008**监听。依赖表中的每个目标instance均与本表相应角色身份一致，不能只看同名服务或可变build目录存在。

## 发布与玩法验收分开

上述闭合的是当前源码/必要构建及正常发布证据。C16 B队`cut16-001`使用冻结022已启动；本记录**不读取在途原件、不纳入结果，不声称并发普通攻击、参与者等待、Boss胜利或稳定性已经通过**。后续必须按新批原生输入、准确Started/结果/本人HP、实际source/target incarnation及新日志裁定预约等待和具体拒绝原因。健康Ready与47项哈希一致不替代这些玩法门。

C15退出时仍活的受控NPC随原Map正常退休，不能记为击杀或新增Boss胜利。此前13次/三种Boss及A005四胜按原范围保留；B005真实死亡、B006明确拒绝与全部业务数据继续保留，不因本次部署回填成功。本次没有重跑旧已过专项、全量测试、业务PG审计或迁移，也没有清owner或伪造回执。

## 不变原始部署证据

下列固定文件在本次只读审计前后SHA相同；仅写本发布文档及实现文档的发布状态/链接，不改原件。所有路径均在 `work/tmp/`：

| 文件 | Bytes | SHA-256 |
| --- | ---: | --- |
| `ten-profession-native016-build.log` | 2564 | `DE87F0963B46ED8A7B5FE68AD606A08205BA9F6F93FD8C7748B76DB91F1BCB1A` |
| `ten-profession-native016-normal-down.log` | 5784 | `24442D0B9C0ADC3E88130A30CC2298F75F49A6302199B8B9277FA619CEC34DFB` |
| `ten-profession-native016-configure.log` | 908 | `36F5EC9598CE23C7AADCA1F11EDE69A99E0E86DB7F16AE4508B6B8B85385435E` |
| `ten-profession-native016-copy.log` | 1471 | `644CDCC6B95E897E95C5E7E6BEE1CBA3788572B4D8E545119E24DBEF99D7924B` |
| `ten-profession-native016-start.log` | 12929 | `14562CAC94E856573EE136B545DADF29C5B54F6FF06C7DF87833FC14BF5D929D` |
| `ten-profession-native016-deployed-verify.log` | 611 | `EB297B8E22B2AC15880DD6980D25C6B408A21E3AA445E356F2CC54CD8FFFBD67` |
| `ten-profession-native016-build-fixed.json` | 9370 | `8632C8CE77D5C02C27019A9297C3F8354AB01074AE6FDB208FD800B58D344F2A` |
| `ten-profession-native016-deployed-fleet.json` | 12798 | `9E7F6947FECCE4757B55BB8333D072857D271D1FF7DD55CBE9339948A69A788F` |
| `ten-profession-native016-deployed-dependency-hashes.json` | 8523 | `295B99B48D3E84E63F2955B3DCDB100B097D8ACC23ACC8F6D92F52D4A87086F0` |
| `ten-profession-native016-deployed-ports.json` | 293 | `EC766E3C3A7D1A137B3676879FC804884F9C2589DCD2DD1C977469C714E23FDC` |
| `ten-profession-native016-reuse.log` | 231 | `DE9A6BD4E3888BF5DBA103E2F6FA54ED0D67BCE203EAE1C0A0D782271C86F09B` |
| `ten-profession-native016-deploy.ps1` | 1779 | `8BE32A06D9B47D68E6CB846E844896727491E63CD9CF0CC2F3BCFE75E2C88F0A` |
