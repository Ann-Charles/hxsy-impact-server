# 过期旧归属下的入场初始化顺序修复

2026-10-18，用户截图“传说的乔”13级选角后不能进入场景。本批对所选开发PG与实际五服务做故障最小定位、修复和更新；无新建夹具/账号/角色，不删除库存或进度。

## 实际根因

22:59的日志证明账号5538/角色2970选角成功、发出Zone跳转；原GameZoneEntry根`f70b4379005844e49bc45222ed4d007e`在`CharacterSessionInitialization.Initialize`被Archive拒绝。Archive保存`SessionInitialize`原根`680ae514-a28c-4b94-8b23-74b066cdac0f`为Rejected/`PostgresDatabaseException`。Game和Gateway各保留一条未决，Map/Archive本身仍可Ready，不能把全服进程存活或MapReady当本角色入场成功。

角色资产原epoch4/token属于已退出的旧Game，lease已过期但记录仍保留；容器0..4存在，新增BagExpansion容器5缺失。旧流程先做SessionInitialize，再由冷加载Acquire新owner。补建容器的写入先碰到`advance_character_asset_version`保护：`Character asset owner lease is absent or expired`（SQLSTATE P0001）。这是归属与初始化顺序问题，不是缺少登录票据，也不在本次战斗通知发送阶段。

Game把AssetsStarted置位后尚无准确Owner；因此该异常不满足“已经持有并安全释放owner”或“尚未启动资产获取”的公共收尾证明，只能保留原路由，不能仅因异常类型就假称安全清理。原失败的真实边界保留，不因修复后能进入而改写旧结果。

现场原件：`work/tmp/entry-stuck-20261018-before.json`、`entry-stuck-20261018-pg-02.json`以及其中真实日志路径；所选PG配置和凭据仍只在忽略文件。

## 公共实现

- `ArchiveCharacterLoadRequest`增加可选固定`SessionInitialization`纯值，纳入原cold操作hash；不传SQL、委托或连接，也不新增按角色/职业/地图ID的成功例外。
- Game在清理可确定旧失败业务根后，保留同角色的固定初始化值；原始值变更/容量不足拒绝，不覆盖仍未完成的cold请求。初始化注册在实际cold快照安装/确认入口之后才退役，容量/安装失败重试仍使用原值。
- Archive在同一个原cold操作事务里，先按既有CharacterLoad规则检查旧owner并取得新token/epoch；有效其他owner仍拒绝。安装同一事务的写入能力后，执行既有SessionInitialize公开业务入口，再读取完整快照。补建容器导致的真实asset_version重新读取，不能把旧版本随新快照返回。
- 归属、初始化、快照及原操作持久回执同一次提交；重放先读原回执，不再Acquire或重发初装。修复不清旧owner行、不跳过PG触发器、不伪造Confirmed，也不另加第二套离线写权限。

## 最小验证与边界

生产增量编译0警告/0错误；在最后调整初始化注册退役时机后再次完成必要增量编译，日志`work/tmp/entry-owned-init-{build,final-build}-20261018.log`。7文件reuse通过（`entry-owned-init-reuse-20261018.log`），没有全量检查或全测试项目编译。

用实际角色2970做Archive生产executor/实际PG最小复现。原无归属的容器插入在事务中准确重现P0001并回滚；新cold取得epoch5、补建容器，资产版本440→441，原13件物品保留，快照包含扩充容器。同原操作重放得到同一语义结果，原Load实际Confirmed，新owner通过公共ReleaseOwner得到Released并Confirmed。事后窄查询确认owner_token为空/lease0；这是公共释放回执的结果，不是手工清库。账号、角色、库存、进度和旧Rejected回执保留。

临时复现工具只在`work/tmp/entry-owned-init-repro/`及`work/build/Repro/`，未成为运行数据来源。首次执行路径误指临时项目默认输出；第二次反射未包含public构造器标记；第三次已提交真实Load后，复现工具用原始JSON文字比较误判jsonb属性顺序。以上日志均保留，没有为复跑删除业务数据或重发新Load。最后从保存的原Load根Resolve/Execute接续，按规范JSON比较同一语义结果，再实际确认与释放；`entry-owned-init-repro-04-20261018.log`为最终输出，原根`c3da80b8-4f7c-4248-9f57-b8caf74ce87b`保留。

该最小组证明真实PG归属/初始化/版本/原根重放与释放路径，未覆盖服务身份认证、完整Gateway入场协议、并发登录或图形客户端。其它断链/容量/新角色/已有容器/活跃异owner拒绝/安装失败重试登记待集中测试，不能把本次有限结果扩大成全部入场情况通过。

## 运行更新

当前开发态直接停服默认授权下，先保存准确五实例/未决状态，再由管理器`dev-stop all`结束准确目标并登记crash-retired；不按进程名或进程树终止、不改写`safelyStopped=false`、不删除旧owner或回执。复用最终完整构建及依赖，刷新pins、部署和启动，没有为部署再次构建/测试或执行结构迁移。实际日志`work/tmp/entry-owned-init-{pre-deploy,dev-stop,pins,deploy,up}-20261018.*`。最终健康、完整文件及端口证据见`entry-owned-init-runtime-20261018.json`和`entry-owned-init-deployment-proof-20261018.json`。

角色本次原生重新入场等待用户实机重试；必要时返回登录重建票据，不将旧Zone连接重新发送成功包当验收。

启动第一轮时发生共享操作交叉：另一条development-direct-stop意图`42a48b1c-b635-4f56-9d17-fc36ef510b00`于23:12:21结束本批刚启动的Archive实例`9c05d517`，本批up报`Original service exited before real gameplay admission`。原日志和`work/logs/20261018/service-manager/failure-1512211672144-36a1f05b3abf44be829f54f1d968badd.json`保留。发现交叉后停止本批重复启停，等待另一轮启动完成，再按完整文件/hash核对其运行版本包含本批修复；没有以再次强杀掩盖启动失败。

最终核对五服务全部认证Ready，Pending/Unresolved均0；54/15/58/52/17共196运行文件与最新完整构建逐项一致，9个约定监听端口属于对应当前进程，Archive/Game/Map的Core与本次最小复现所用最终构建相符。修复已在当前运行版本中，无需再重复部署；图形客户端角色重入仍待用户重试。
