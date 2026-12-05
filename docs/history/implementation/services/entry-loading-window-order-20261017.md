# 入场加载期窗口请求的顺序与归属修复（2026-10-17）

## 真实故障与证据范围

用户报告“进游戏就无限断开”。15:40–15:41的实际Map日志记录角色2807三次重入，route generation为1、2、3，均在初始化准备和12帧初始化后、C15433 Ready之前收到C56951，原接收前缀均为15。旧代码按外层消息号直接转Game，随后在`ExecuteGameBusinessAsync`的active/ready门抛出`Game business arrived outside the original active ready actor.`，原生输入Session结束，Gateway关闭展示连接。三次原owner随后正常退休，未发现必须清库或强制回收的遗留归属。

原日志位于`work/logs/20261017/services/map/350491f71b2b4a9596445230d25bd69b/stderr.log`；入场与退休顺序见同目录stdout和原Game实例`0a5895f61e234f53b3d8584cb12b1fa0`。原运行采样在`work/tmp/entry-disconnect-20261017/runtime-before.json`及`runtime-predeploy.json`。

C56951是共享窗口信封，包含内部operation；它不是快捷栏。快捷栏更新为C28526，初始化为S32821。故障旧日志没有保存C56951的内部operation或原始包，不能据此外层号断言这次必为豪礼领取或时装请求。本次定位曾将其误称为快捷栏，已纠正。既有当前Impact codec/消费者说明表明时装使用15/17/26，豪礼领取使用41；仅41已迁入本次现代Game业务路径。

Game stderr另有启动阶段的`GameConfigurationRead`拒绝：旧实例最后写入15:34，早于上述三次重入；新实例启动时亦出现相同就绪前查询噪音，最终认证Ready且未决为0。本次没有将其当作15:40断开的根因，也没有修改PG、连接池或网络超时。没有新增IDA或旧端参考研究。

## 公共入口修复

1. Map原生业务入口先按完整信封和内部operation确定归属。公共`SharedWindowCommandPackets`校验消息、长度及4KiB负载上限；`NewbieBenefitPackets.IsClaim`仅认operation41。Map与Game使用同一判定，Game资格拒绝也不再把其它窗口请求包装成豪礼领取结果。有效但未迁入的窗口操作仍走未支持诊断，不伪造成功；畸形信封保留格式拒绝。
2. 尚未Ready且仍属原active actor的受支持Game业务，只进入该actor自己的有界加载FIFO。上限64帧/1MiB，复制原包，保留原binding与单调接收前缀。此时不分配业务序号、共同操作根、资产预留或持久化根，也不发送成功。FIFO满立即终止该异常输入，不等待Ready并堵住后续C15433。
3. C15433通过原初始化资格后，先完成原Ready流程，再在释放actor命令门后依次排空FIFO，每项复用普通Game资格/共同执行入口。通过本地`IMapPublicationContext.BindInputPrefix`恢复每项原接收前缀；不能借用Ready包的前缀发布迟到结果。此接口仅本地展示上下文，不改变内部RPC或原生包格式。
4. 新的后台恢复、场景业务与actor维护源在排空后才启动，避免后来来源抢到较早业务序号。Ready标志安装后即登记需排空，即使后续初始AOI输出失败也进入同一收尾流程。原生输入接收器仍按原顺序推进。
5. 未Ready就断线的actor，在原生Session结束后的公共StopObserver阶段清掉未开始的请求，逐条记录原前缀/外层号；它们没有已执行业务，不捏造共同Abort或成功。其它角色没有共享这条等待队列。已开始或已提交的普通业务继续由原恢复/退休机制负责，不重做钱物操作。
6. 未支持消息诊断增加原前缀，以及信封有效时的内部operation，便于下一次按实际业务定位；不记录账号秘密或完整原始负载。

修改范围为Map初始化/原生Game转发与展示上下文、公共窗口codec/归属、Game窗口分派，共11个生产文件。未按角色、地图、职业、物品或单一请求样本加例外。

## 最小复现与构建

本次为实际故障，仅执行两组直接相关验证，没有全量/百人压力或其它玩法回归：

| 验证 | 结果与范围 |
| --- | --- |
| `Shared window inner operation ownership and loading envelope rejection` | 通过；合法41、15/17/26及未知操作的归属，独立快捷栏，短包、长度不符、超限和尾随字节拒绝 |
| `Map loading native business deferred FIFO and retirement isolation` | 通过；两个实际Map fixture actor，Ready前不提交；Hotbar成功与合法豪礼请求的业务拒绝按FIFO处理，原包副本/SourceSequence/前缀保留；成功prefix15、拒绝prefix19；未Ready另一角色退休取消两条未开始请求且不干扰已Ready角色 |

生产方案增量编译一次通过（0警告/错误）；故障验证工程编译通过。11个指定生产文件的`server:reuse:check`通过，无字段语义变更，未执行数据库字段检查或迁移。首次reuse命令沿用系统TEMP遇权限错误，改为本进程`work/tmp`后通过；没有修改全局环境。日志、两组结构化结果在`work/tmp/entry-disconnect-20261017/`的`build-production.log`、`build-repro.log`、`reuse-check.log`、`repro.log`和`repro-results.json`。

64帧/1MiB容量边界、Ready初始输出故障的完整注入、跨进程连续重入/中断/退休，以及其它初始化消息排列留待集中测试；以上两组通过不能代替这些用例，也不能代替真实客户端画面验收。

## 本次发布与运行核对

15:52–15:53按现行流程复用本次完整构建：管理器正常`down all`，更新准确build pins，复制五服务完整依赖，再隐藏启动`up all`。旧五服务正常Drain/停止，未强杀、未走异常恢复助手、未删除业务数据，没有重新编译或重复回归。

| 服务 | PID | 运行入口SHA-256 | 完整文件 |
| --- | --- | --- | --- |
| Archive | 30624 | `a023965ee13d4a5d6fb9b95765c9285520da581defbd28ff32a9b0e3c61664c8` | 54 |
| Login | 34848 | `d7ac603e52a4155a154e8b598aba40001a58539ff9aad1a33d4b5f7108944762` | 15 |
| Game | 38204 | `9950985c34efa3bf916d729559f38671ef6c516ebccaf8e70f3be934e58ea4d8` | 58 |
| Map | 37176 | `047c0d73f360e89768556ac6cbdd1bcc44c8cab5e8ce3e3184f227b50145a6a8` | 52 |
| Gateway | 37864 | `fbf1270cb902b51e7cf1d2862aa3846596ddd589074c60f9e668b23b9a432276` | 17 |

196个运行文件逐一匹配当前完整构建，进程启动身份已核。五服务全部认证Ready，采样pending/unresolved均0；6545–6548由实际Gateway监听，6601–6605对应五个管理进程，`http://127.0.0.1:6545/health`返回200。日志和运行身份见同一work目录的`deploy-*.log`、`runtime-after.json`、`runtime-build-files.json`、`runtime-listeners.json`及`gateway-health.json`。

本次完整构建也包含此前已经完成的公共入场失败收尾等在途成果；原报告的测试结论按原范围复用，没有因此宣称所有新玩法均验证通过。实际客户端重新登录、加载结束和随后操作仍待用户确认；认证Ready不是画面通过。

当前账号正文与状态页改写前完整版本保存在`docs/history/snapshots/20261017/entry-loading-window-order-before/`，两份原文SHA见该目录`manifest.json`。
