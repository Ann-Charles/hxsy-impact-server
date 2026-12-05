# 五服务商城领取返回99：入口仍依赖本地ZoneSession

## 已确认

2026-10-16用户截图连续出现 `item mall receive attempt error 99`。
现用五服务管理器inspect显示全部Ready；Game PID35896、Map PID1376、Archive PID10368。
Game运行目录 `work/runtime/services/game/snapshots/20261016-1414470637194-0a334093338a/`，
其中Impact.Game.dll SHA256为 `1FDF417A3D0C11701AFF1053C8B655EB576869AB4EAE20B1C92782A5149E2FC0`。

运行日志 `work/logs/20261016/services/game/f5d7e037a36641aca655a82d66c7a569/stdout.log`：
23:10:29至23:10:36，World连接1多次收到C43615后约0.04毫秒返回S46355/status99；
23:10:33及23:11:05重新请求暂存列表，S33356仍有1条待领取项。
本次定位没有读取账号明文配置、查询PG订单内容或修改订单。

对应源码：

- `Services/Impact.Game/Characters/GameCharacterLifecycle.cs` C43615分支依赖getOnline(characterId)，
  非空才调用旧Session.ClaimMallAsync；为空直接构造ItemMallClaimResult(99,deliveryId)。
- `Services/Impact.Game/Composition/LocalServer.cs` 将getOnline绑定到本地activeZones。
  唯一注册activeZones的路径创建本地ZoneSession，属于旧本地场景接入路径。
- `Services/Impact.Game/Composition/GameApplication.cs` 现代宿主使用ExternalListenersEnabled=false，
  场景、actor及实时会话归独立Map，不能为了领取填回一份本地场景或回退旧Zone。
- `Shared/Impact.Gameplay.Core/Persistence/ItemMallStore.cs`已有Archive ClaimPrepared事务适配，
  不代表现代World入口已调用它、Game在线资产已安装、Map/Gateway已正确发布。

因此当前故障是现代领取入口迁移漏接，非本次背包容量校验失败；请求在领取事务前返回99。
暂存列表仍有该条待领取项，不能把99解释成订单已发放。
截图顶部“角色等级30以上才可以使用邮件系统”属于另一提示，不构成本次商城领取的判断依据。

## 修复边界与本次范围

后续应将现代领取接入Game唯一在线资产权威和角色顺序，沿Archive严格领取/订单根一次提交，
Committed后安装固定库存结果并经现有Map/Gateway状态出口发布，再回World领取结果。
不得仅去掉getOnline检查、直接写Archive后遗漏Game在线库存，也不得创建本地ZoneSession补洞。
需要保留claim防重、归属/版本、未知提交解析和提交后发送失败不重做事务的公共契约。

本次仅定位原因并修正模块支持边界：未修改业务源码、未构建/执行测试、未变更开发数据、
未更新或重启任何服务；当前故障尚未修复。
