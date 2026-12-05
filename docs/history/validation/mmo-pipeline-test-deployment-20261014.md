# MMO 入口、场景提交与连接流水测试部署

> 历史阶段快照（2026-10-14整理）：本文仅记录2026-10-14 14:32对应构建、PID、健康和测试结果；其“Archive仍为基础宿主”是该次部署事实，不能用后续源码覆盖，也不能作为当前进程状态确认。当前架构以 [五服务方案](../snapshots/20261016/project/multi-service-deployment-plan-20261014.md) 为准，架构参考为 [AzerothCore](../research/azerothcore/azerothcore-architecture-study-20261014.md)。本次整理没有部署、重新验证或追加容量结论。

日期：2026-10-14。用户授权“测试部署”，针对[本轮底层接线](../implementation/services/mmo-entry-scene-connection-20261014.md)执行相关验证并部署Game。**24个不同功能组最终全部通过；10人协议短测通过；百人短测完成但同图隔离窗口结论未确认，不能宣布百人性能验收通过。** 已启动服务端PID18796，6545—6548及health正常。

## 验证范围与结果

执行源码位于`tests/Impact.Server.Tests/`，原始报告位于`work/exports/mmo-pipeline-test-deploy-20261014/`。按同名组最后一次真实执行合并，`regression-summary.json`为24通过、0失败；没有运行全部历史回归。

- 新增3个基础组：角色调度6类场景，场景共同提交7类场景，连接流水8类场景。覆盖跨CPU/Storage保序、等待让出工作者、上下文/自排队拒绝、接纳/取消/真实关闭、一次性提交/lease/incarnation/HP Rebase、回调防重入、可靠FIFO/RC4/原子批次、半包取消、溢出隔离及物理排空。
- 既有21组：资产百角色内存购买、版本/归属/未知提交恢复、持续购买、药剂/死亡奖励/任务隔离、在线HP、场景资源等待和原子扣物、聊天与失败连接、退出/World切换、GM、货币/属性/通知公共出口及PG登录/商城/库存/重连。
- PostgreSQL验证使用现有开发库；成功组由既有fixture仅删除本组创建的账号及依赖。不复制全库、不创建测试schema，不迁运行schema或更换PG连接配置。

| 原始阶段 | 实际执行 | 通过 | 失败 | 报告 |
| --- | ---: | ---: | ---: | --- |
| 初轮在线HP及药剂 | 2 | 1 | 1 | focused-initial.json |
| 其余资产/场景相关组 | 10 | 7 | 3 | focused-rest.json |
| 新基础及运输/生命周期组 | 16 | 7 | 9 | pipeline.json |
| 失败项及受修复影响场景 | 12 | 7 | 5 | recheck.json |
| 剩余5项 | 5 | 3 | 2 | final-recheck.json |
| 最后登录及任务奖励 | 2 | 2 | 0 | last-integration.json |
| 按组名合并后的最终结果 | 24 | 24 | 0 | regression-summary.json |

初轮PowerShell将原生stderr当成终止错误，报告确实只执行2组；随后执行器保留stderr且依据进程退出码完成选择组。失败原始报告均保留，只定向复验有改动或失败的范围。最终必要增量编译0警告、0错误，见`build-last-integration.log`；本轮6个生产文件复用检查及最终库存出口1文件检查通过。测试项目锁文件仅补共享Contracts项目依赖，没有升级第三方包。

67个选定源码、测试、Task与文档的冲突/空白/换行及选定diff检查通过，1256个相对链接有效；`selected-files-check.json`保留文件清单、源码/测试程序集哈希与构建—运行DLL一致性。没有把全工作区其他模块改动纳入验收。

## 实际修复

1. 关闭超时后的真实头后来完成时，停止已闭合scheduler闲置workers并一次释放维护资源；原Dispose超时仍保留失败，不合成成功回执。
2. profile/Buff End内部资格预览被普通防重入guard误拒。公共executor授予实际owner/线程限定的内部preflight scope；资格callback仍不能调用公开场景入口移动B。Buff End致死后保持0HP的测试通过。
3. closing期间整类退出生命周期消息被新外层准入拒绝，破坏重复确认/取消的幂等性。按公共`IsLifecycleMessage`分类恢复准入；disposed输入及普通资产请求继续拒绝，World门外清理与SelectionReturn防重保留。
4. 换装先发布库存，再发布装备receipt时重复发送同批slot。沿用强化已有公共写法，将第二出口的Before/After设为已发布snapshot，保留属性出口；真实ACK/slot/重连验证通过。

旧测试同时适配真实契约：SendAsync入队后用Flush验证物理写入；GM显示queued/“已排入发送队列”；退出场景先退休、连接独立排空；已有capability65使两处旧6项断言变为7项。TestLogin显式零属性装备夹具接公共属性计划，退出目标夹具补完整CandidateCombat，均不放宽生产资格。恢复/奖励验证改为内存接纳继续运行、持锁PG保存前缀未完成、单次耐久扣减和独立观察入口核对已保存任务；不依赖私有deferred数组长度。脏年龄用一致status快照，等待跨过系统时钟粒度后检查。

一次失败的测试只读命令被当作未知失败隔离，fixture关闭保留了当时角色323的归属，未执行该账号清理；原错误与隔离记录保留于`final-recheck.log`。最终测试已改用独立PG只读观察入口并正常清理。不得把“测试最后通过”误写成所有早期故障数据已经清理；该故障夹具残留单独待清理，不释放尚未确认的运行归属。

## 多人协议短测

真实loopback TCP/RSA/RC4及ZoneSession，接收泵和接收序号已与线上一致接线。10/100人分别同图与分到10图，每布局1轮；初始已认证角色，不是百人完整Login票据风暴，无怪物攻击AI、真实画面、公网或长时稳定性验收。

| 人数 | 样本 | 操作/阶段异常或超时 | 退出资产/货币/HP核对 | A行锁时B组 |
| --- | ---: | --- | --- | --- |
| 10 | 482 | 无 | 20/20一致 | 同图281ms、分图267ms，在解锁前完成 |
| 100 | 4802 | 无 | 200/200一致 | 分图完成；同图1759ms观察结束时仍有B未完成 |

原始报告为`protocol-10/`、`protocol-100/`；百人Assessment为`inconclusive`，压力组退出码1，未改成PASS。资格/冷却拒绝单列，不能算全部玩法成功。百人同图B的9个顺序操作锁期总耗时p50=2384ms、p95=2449ms、max=2466ms，只有11/99在1750ms内完成；无锁normal相同9项p95=2889ms。短窗口未完成不能证明A的PG锁拖住B。

百人锁期同图购买p95约947ms，分图约48ms；分图锁期战斗全部拒绝，同图全部成功，二者不是等成本对照。PG每250ms采样未见池Queued或持续LockWaiting，但不能排除短暂等待，且phase标签在解锁后仍保留到B完成。优先继续量化共享场景资格/提交、观察者投影与广播、角色排队和输出排空；不要据此增大PG池或放松归属/顺序。

压力运行早于本轮生产修复；后续按约定只复验受改动功能，没有重复完整百人矩阵。因此这些压力数据不是最终部署DLL的百人验收，也不覆盖长期泄漏、断电恢复、完整Archive业务或所有职业效果。

## 部署

2026-10-14 14:32，复用已经编译的`work/build/mmo-foundation/Impact.Server/bin/Debug/net8.0/`，执行公共部署脚本的deploy/UseBuildDirectory。未因部署再次编译、跑测试、备份或全库探针；Game及完整依赖复制到独立运行目录，逐文件哈希一致后启动。Archive仍是基础宿主，没有PG/IPC业务切换，也未启动其他进程。

- PID：18796。
- 构建/运行DLL SHA-256：`04072A383A4170469A8FDCF3582F68477DC6B57F6B71CAB0BF7F5D8BAF0BFA37`。
- 运行目录：`work/runtime/server/1e403310adbf4843a9429382b86262a8/`。
- 6545、6546、6547、6548由该PID监听，`http://127.0.0.1:6545/health`为ready；公共脚本记录于`deployment.log`。
- 日志：`work/logs/20261014/local-server-143232-946.out.log`及对应err.log。

可复用验证入口为`uv run --frozen task server:mmo-foundation:check`（只3个基础组，必须明确安排时运行）。实际客户端登录、连续购买、喝药/技能、菜单退出重入和表现仍需本次部署后的实机测试；同图延迟继续优化，P5/P6存档迁出与恢复机制保持未完成状态。
