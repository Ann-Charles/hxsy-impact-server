# 十一职业公共机制 node040 开发运行更新

2026-10-19 12:17（Asia/Shanghai），production040 必要增量构建通过，32.00 秒、0 警告、0 错误；harness041 为本次必要测试驱动构建，23.00 秒、0 警告、0 错误。发布前冻结累计 139 项 server 源码、196 项构建产物；本次最终 040b 清单选取 29 个 server 文件，reuse/diff 轻检通过。初始 040 轻检把含 Path/Sha256 的 manifest 对象当成文件参数而失败，其 selected/reuse 原件保留；该参数错误不是 production040 构建失败。

本记录只读复核已保存原件，并核对五个准确运行 snapshot 主 DLL 与发布记录相符；没有新构建、部署、启停、PG 或原生测试。发布后的工作区已允许继续修改源码，139 项冻结清单代表 node040 构建输入，不代表此后所有工作区改动已进入当前运行。

## 发布范围和运行证据

本节点包括当前 `-3` 有限自体子图候选、仅场景内准确父子 GUID 依赖、NoBuff 下准确撤源、应付周期子项与父 End 的到期组顺序、2115 元素增益转移公共能力、属性/次数盾状态副本及事件命名空间等本批公共修复。源码和候选边界分别见[负持续时间与依赖组](../../findings/starball-past-due-child-lifetime-036-20261019.md)及本次 29 文件清单；登记、构建和发布不直接证明每条业务效果。

公共管理器保存旧五服务状态后，执行 dev-stop、准确进程退出与 crash-retired、刷新 pin、完整构建复制及启动。旧五服务均记 terminationRequested/processExited/drainSkipped/crashRetired=true、safelyStopped=false，没有将开发态直接退出改写为正常排空，也未删除 owner、未决根或持久回执。

| 服务 | PID | 准确 snapshot 主 DLL SHA-256 |
| --- | ---: | --- |
| Archive | 21616 | d9525ab01a7d4020a8216ac41e0fc8cbd232dbccf470d36fc87744f6cb6c2c77 |
| Login | 8408 | 3866a320a1e190dc573156dfadfb7580535ced796c656789b9f8ef0689df31a7 |
| Game | 25152 | a13ff3f0eb451e00d3161078d26bca11b2f294fed8269b3d80886252400e7079 |
| Map | 21036 | b6baf7d02442579108e0b6128bbd8310a932d151c7eb9d1e5a44b8138efc5467 |
| Gateway | 6092 | fb801f34dc0fb470605695a15994529d21f6d9328bae54af6cbbbccf4146bffe |

保存的发布核对为五服务 running/Ready/authenticated，所有队列 Pending/UnresolvedOperations=0；47 项依赖哈希 Match=true，6545..6548 四端口均由准确 Gateway PID6092 监听。这些是 node040 发布时证据，不冒充本记录写入时的新健康轮询或全场景稳定性验证。

原件均在 `work/tmp/`：`remaining-professions-production-build-040.log`、`remaining-professions-test-harness-build-041.log`、`remaining-professions-production040-{source-files,fixed-artifacts}.json`、`remaining-professions-harness041-source-files.json`、`remaining-public-mechanisms-{selected,reuse,diff}-040b.*`、初始失败 `selected/reuse-040.*`、`remaining-professions-before-development-stop-040.json`、`remaining-professions-development-stop-040.log`、`remaining-professions-deploy-040.ps1` 以及 `remaining-professions-published-040-{pins,copy,start,verify}.log` 和 `{fleet,ports,dependency-hashes}.json`。逐文件路径、长度、哈希与运行身份汇入 `work/tmp/remaining-node040-starball-042-derived.json`。

## 有限功能与剩余边界

[042 星天球有限复核](../validation/remaining-starball-buff-left-042-20261019.md)已确认原生动作、七个同源本人有限 Buff 加入，以及接纳前实际显示 2 点随后归零；观察未捕获撤除或 End，不宣称完整寿命、11133/11134、3036/3037 或周期尾支付通过。[036–038 原失败与有限实测](../validation/remaining-starball-source-cannon-native-036-038-20261019.md)继续保留，不能因本次发布回填为已通过。

源核炮模式、星天球完整期限/周期支付、元素转移数值因果、NoBuff 撤源、metadata 重叠和 generation 分支各按后续独立批次记录。账号、角色、库存与业务进度保留。全部职业/专精/Road效果、三队装备饰品源神、多机制 Boss 与稳定性目标尚未完成。
