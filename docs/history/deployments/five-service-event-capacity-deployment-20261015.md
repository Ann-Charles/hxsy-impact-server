# 极端事件积压容量与五服务发布

日期：2026-10-15。依据[五服务方案](../snapshots/20261016/project/multi-service-deployment-plan-20261014.md)，继续[跨图与复杂事件整合](../implementation/services/five-service-cross-map-event-integration-20261015.md)。本批修复事件来源容量、角色预算和共同完成的接纳关系，并按用户授权发布；功能与极端压力仍待集中测试。

## 公共容量链

未执行来源使用固定 typed 紧凑队列，第一次真实步骤才展开进度，运行窗口128。Game已有来源与Map积压统一计算，生产前预约queued/deferred/reserved额度；实际提交与Release消费原预约，不在提交之后争抢容量。跨图导出剩余额度，不能重新无条件增额。详见[紧凑来源与退休预算](../implementation/services/five-service-scene-event-capacity-20261015.md)和[Map实际生产](../implementation/services/five-service-map-scene-event-runtime-20261015.md)。

退休用真实共同根、actor lease、固定数量与hash记录明确SceneRetired；未执行动作不会被伪记为成功。Map停止新生产，并在同一短场景门内捕获来源、HP、效果与Detach；已有预约继续按原身份完成。未来地图来源保留，未确认来源及结果未知的根不被抛弃。

共同操作、双方参与者和Map适配分开计算普通数据、正向Completion及负向控制额度，普通接纳不能吃掉退休余量。RPC请求、回复和确认沿公共有界输出预留完成容量。明确尚未接纳的Completion保留原计划重投；业务根、固定ID和RNG不变，不转成Abort。

角色4MiB待保存压力只计语义增长和真实待写回执；32MiB绝对内存预算仍包含基线、冻结副本和恢复历史。公共Plan/RequireCapacity/PrepareFixed算法只运行一次；接纳前按实际固定候选预留，等待已提交保存时只裁剪真实ACK记账。等待保留本角色FIFO，异步让出线程，不持场景门、PG连接或逻辑分片，不阻塞无关角色。真实保存证据在捕获后固定，新批次覆盖latest不能使已验证旧前缀失效。没有添加功能专用Flush或扩大预算。

## 发布入口与实际故障修复

`services:config:applications`按五宿主实际构建准备忽略配置与成对密钥，保留选定PG开发库、已有密钥和部署身份；更新build pin必须先停服。完整构建由公共管理器复制为五份实际职责运行副本，非复制旧组合服务。发布选中后，登录器/GM使用的`local_server.ps1`转入公共五服务管理入口，避免再次启动旧组合宿主。配置、密钥、PID、快照和日志只留work。

首次实链启动发现并修复：RPC小frame的字符串预算超过payload；Game把远程Archive目标送入本地PG结构检查。公共RPC按实际frame限制字符串；PG资产结构由Archive准入统一检查，Game仅启用经过握手的远程资产实现。启动失败的日志只输出异常类型和调用栈，不输出配置或异常消息中的凭据。

首次失败Game从未开放业务入口、无角色接纳；认证原退休根已经Drained，pending/unresolved均为0。先停Map后，旧Game对已无损断开的RPC仍报输出失败，正常quiesce未完成。保留原身份、认证零工作drain、健康、异常退出和释放租约证据后，结束该失败实例并单独归档其原始未正常停服记录；未伪造SafelyStopped，也未丢弃未知业务。记录位于`work/runtime/services/recovery/startup-20261015/`。公共输出随后[区分已写完后闭链与真实输出损失](../implementation/services/five-service-transport-prefix-retirement-20261015.md)，真实丢失的输出仍保留失败。

## 结构、构建与运行证据

在现有选定开发库显式应用source schema25及Archive归属/回执结构；复用原事务，不建测试schema、备份或全库导出。仅生产依赖图增量编译与修改文件检查；部署启动故障修复后只补必要增量构建，不执行测试项目或功能探针。

生产依赖图编译通过，0警告、0错误；49个本批C#文件的公共复用检查通过。68个本批文件的严格UTF-8、冲突标记、末尾换行、Markdown围栏及本地链接检查通过；Taskfile与三个PowerShell入口语法、`git diff --check`通过。没有编译测试项目、运行模块回归、协议模拟或压力测试。

| 服务 | PID | Ready / 认证 | 完整运行文件一致 | 宿主SHA-256 |
| --- | --- | --- | --- | --- |
| archive | 16304 | Ready / true | 54 | `726ec5306e17bd55789914cdd4162a66ac505536d1ea6b9369f8c62ebf89073f` |
| login | 11176 | Ready / true | 15 | `2f95e2debf515bdc217780c8ca5083f15011d70855475b3ad41eda60c86da44f` |
| game | 7744 | Ready / true | 58 | `6b038ad5554246848cbd10d85cd25a0c110f3ef8b50af72f320e2936b8cdc556` |
| map | 26548 | Ready / true | 52 | `a2776548ac8f3a1549c2f21edab38fef74fdfedf14fe028492154e899ce35941` |
| gateway | 9168 | Ready / true | 17 | `f0a00bb39ba086b5c4694db9e0d267405264e0875fc74ededf80450df0073a66` |

运行观察UTC：`2026-10-15T03:01:45.1829392+00:00`。五宿主PID与启动时间/真实instance相符，完整构建文件逐一匹配；Gateway外部6545–6548，内部6590/6591、管理6601–6605与6622–6628监听完整，`GET /health`为`ready`。登录器公共status返回五服务运行与四个外部端口ready。PG由Archive统一执行，未启动旧组合实例，也未更新独立GM/登录器/客户端/IDA。

证据目录：`work/tmp/five-service-event-capacity-20261015/`，包含生产构建、静态检查、显式升级、发布、五宿主认证health、完整文件hash及launcher-status；运行路径/instance见忽略证据。上述健康与文件检查不表示玩法、停服故障或容量通过。

## 待集中测试

- 8192已有来源与4096Map积压交接；同图取消、全部未来图及混合来源，不能因预算拒绝卡住原退休根。
- 满载周期效果、死亡后清尸期限前退出、父操作未知与期限先到；真实来源顺序、ID、hash与RNG保持固定，无死锁或重复生产。
- 原角色满载时其他角色移动、施法、购买和保存独立推进；同角色不越序抢占原Map预约。
- Completion各层满载后恢复；真实Archive ACK、较新批次覆盖旧回执、丢回复与未知结果不触发错误Abort或重复奖励。
- 旧展开状态及固定存档升级、重新入场、正常离线与满载停服，Archive最后退出；真实输出失败保持Unknown，无损闭链能正常清理。
- 五服务原生登录/选人/Zone、任务及道具复杂事件跨图实机验收。PG历史终态保留策略另行维护，不按时间推断成功或删除恢复根。
