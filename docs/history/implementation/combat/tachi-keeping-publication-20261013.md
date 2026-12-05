# 我流持续动作的发送抖动修复

日期2026-10-13。用户反馈14:08版本后我流仍有顿感。实际运行已被其他模块完整更新至19:33 PID35452，程序集42EDEB3DA124B518E8C1325394E905A9D58544F5285EDC97A98BC9AC634BFA56。本轮读取该进程19:43的真实日志：cast11的16轮startedAt按约0.567秒稳定递增；前轮[保持排期修复](tachi-motion-cadence-20261013.md)仍在运行，不能仅看该日志便宣布客户端流畅。

## 已确认的问题

共享战斗事件原由100ms worker生成，连接的动作/命中通知由500ms场景刷新读取独立journal。服务端排期保持精确并不能使消息立即到达客户端；周期0.566711秒的动作会被传输刷新量化成500/1000ms。前轮最小复现只有scene排期与codec，遗漏了实际ZoneSceneRuntime发布路径。

只读复制19:33运行DLL到work/tmp/tachi-publication-baseline，使用同一个发包探针与当前规范我流52409/g2160资料：十轮、40个cut、一次资源接纳，动作帧间隔502.0/500.8/500.2/500.8/500.1/500.2/**1002.0**/499.9/500.3ms。日志baseline-probe.log复现了用户可见的发送层空档。没有连接用户角色、没有数据库写入。

## 实现

- SharedScene的保持族按下次起手或cut的具体期限计算下一次worker等待，上限仍是现有AutomaticCombatTickMilliseconds。无保持技能、资源发布被占用时回到原周期；最短等待1ms只用于事件期限边缘，不形成固定1ms轮询。
- SceneTickScheduler仍为每场景单worker、不重叠、不积累轮次；回调提交后再读取下一期限。其他普通战斗自身的现有资格与时间门保留。
- 保持journal提交后仅向连接的容量1 Channel发一个唤醒信号；回调不做网络/数据库IO，也不重入scene。按完整Source lease筛选本连接。ZoneSceneRuntime同时等周期tick与信号，始终通过既有RefreshAsync/updateGate、场景快照与各journal cursor发送动作、结果、HP及buff，不另建直接写包路径、不改变加密发送归属。
- 阻塞中的信号合并，pending的timer/channel读取不重复创建；取消、菜单退出、连接异常均沿既有停止流程，finally解除scene订阅。保持技能结束后无需另一个永久快速连接timer。
- 增加local keeping action sent日志，保留cast/cycle/scheduled/observed/lagMs，区分排期与连接快照观察的延迟。此日志不是客户端渲染耗时。

按KeepingInterval能力接线，没有52409白名单或定值周期。未修改技能消息格式/资源/伤害公式/暗牙突/居合，本轮无需新增协议或IDA语义研究。

## 最小故障复现与待测

必要生产增量编译0警告/错误；5个修改源码server:reuse:check通过。首次编译遇到在途CharacterAppearanceStore与资产记录接口尚未同步，后续核对该模块已补齐Appearance契约后重新编译通过；没有覆盖或自行删掉其改动。

work/tmp/tachi-publication-probe直接引用生产DLL，使用真实我流Motion、显式合格的合成目标/范围/碰撞、生产SceneTickScheduler和ZoneSceneRuntime。GameConnection正常执行RC4帧编码，探针通过私有字段注入固定非账号五字节测试会话key，不执行登录握手；捕获的是实际Stream.WriteAsync帧时间。保留500ms AOI刷新，以当前资料周期持续5.35秒并释放；十个S42606实际动作帧、40个已提交cut、一次资源接纳；间隔560.1/564.9/566.7/568.2/566.9/566.8/564.9/568.2/565.1ms。结束后精确订阅解除、worker停止、无保持时tick恢复100ms通过。详细日志work/exports/tachi-keeping-publication-20261013/probe.log；同一探针对旧运行DLL的比较见baseline-probe.log。

没有编译测试项目或跑模块/全量回归。此复现证明发送抖动修复，不能证明真实客户端模型动作已流畅。待实机/集中测试：g/b/l/s各体型、连续按住/松键、切目标/形态耗尽/死亡、网络拥塞、多人各自lease唤醒及退出；其他场景普通战斗调度、资源被占用时恢复。

部署：2026-10-13 20:00，复用本轮完整生产构建，停服→完整构建及依赖复制→启动→健康确认；PID1192，程序集SHA256 `1DC52586B85744D2524B53EE83C4D73F9D0B5EB1417503C00D5CFE42221AA279`，6545–6548及health ready，日志work/logs/20261013/local-server-200006-733.out.log。没有为部署重复编译、测试或数据库升级。画面流畅度待用户重连实机确认。
