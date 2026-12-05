# 御神兔入场卡住：面板元数据误判（2026-10-17）

后续：[本批更新重启已完成](../../deployments/scene-entry-panel-flat-20261017.md)，五服务Ready且完整运行文件一致；实际角色重入待验。以下未部署描述保留实现交付时边界。

## 本次现场

12:43:06日志选中账号161、角色2807（御神兔），随后Game在`PrepareMapSeedAsync`的`map-entry-qualification`抛`InvalidDataException`，Map尚未创建该角色actor。当前五服务进程存在，Game/Gateway因未决入场降级；Archive/Map健康。上次`work/runtime/archive-pending/game`旧记录已经没有，因此本次不再是商城pending scope占用。认证与选角成功不等于场景加载成功。

实际运行身份和日志路径保存在`work/tmp/scene-stuck-current-inspect-20261017.json`，Game实例`6ec35ffe204a49f7818a4c17c7853451`日志保留原位。运行Game/Core使用部署快照的准确依赖进行第一轮最小复现，不把后续源码构建当运行版本。

GM详情接口当时返回503，随后最小诊断程序只调用现有`GmManagementStore.Character`只读方法，读取选中开发PG中该角色；静态校正仍使用规范当前SQLite与哈希校验。没有修改角色、发物、重置专精/属性或申请第二个实际owner。

## 原因与公共修复

该角色专精、冒险之路、属性点和装备属性投影均合格。对同一库存/角色重算，`PersistentAttributesChanged=false`，但记录相等为false，唯一额外字段是`NativePanelFlatAdjustments`从null恢复为Attack152/Critical4/Speed27/MaxHp16/Defence2/Dodge5。

此字段是当前原生面板显示残差，标记`JsonIgnore`，同`AttributeBuildPlan`一样应由冷加载后重建。此前仅属性计划通过专门元数据包装排除持久相等比较；面板字段仍是记录自动属性，参加记录相等。因此`CharacterAssetCoordinator.Mutate`的持久no-op计划安装门误认为发生真实角色变化，抛出`A runtime attribute-plan installation changed durable role or equipment values.`，准确入场根和scheduler owner被保留。原始堆栈在协程重新throw时被截到包装层，故生产日志只有资格阶段位置，具体原因由准确依赖及角色数据复现确认。

修复不按角色/职业ID特判：

1. `CharacterInitialProfile`的同一个不可变元数据包装同时持有属性计划和面板残差，二者保持`JsonIgnore`、with克隆保留、排除持久相等/hash。持久属性、货币和库存字段不改变比较语义。
2. 公共no-op属性计划安装时，同时把经资格重建的面板残差装入实际Game角色内存。保留原角色/库存相等、非空来源等防护；不推进资产序号、不造保存任务。
3. 原冷重入测试增加非空面板残差、JSON缺失、相等/hash不变、真实MaxHp变化仍不等、安装/重复读取保留残差的断言。

## 验证与边界

- 修前只运行`Game permanent attribute baseline cold JSON reentry and metadata reuse`这一组，复现失败；异常后测试假owner在Dispose时因quarantine再次抛错，保留在`work/tmp/scene-entry-flat-before-20261017.log`。
- GameHost必要增量编译及故障测试工程编译通过（0警告/错误）；没有运行其他组或全量测试。修后同一组通过，覆盖两次真实内存冷重入/释放，无PG写入或实际在线owner修改。
- 当前角色只读数据在修复构建下再次投影：`persistentChanged=false; equal=true`，六项显示残差仍被重建。该结果证明修复原门；不等于实际客户端已入场。
- 日志：`work/tmp/scene-entry-flat-{game-build,repro-build,after}-20261017.log`、`work/tmp/scene-entry-qualification-{repro,after}-20261017.log`。临时最小程序保留在`work/tmp/scene-entry-qualification-repro/`；最初引用旧Compatibility导致重复类型、缺少原生SQLite依赖的诊断宿主问题均只在work修正，未修改运行服务。
- 两个修改生产文件的`server:reuse:check`通过；所选源码/测试/文档的`git diff --check`和本批正文/报告编码、冲突、相对链接检查通过。没有字段/结构迁移或直接删除任何未决根。
- 本记录写入时尚未部署/重启，已请求用户授权更新。原运行owner仍处于失败隔离；真实御神兔重入、多端画面和全部角色组合待验。

改前完整正文在`docs/history/snapshots/20261017/scene-entry-panel-flat-before/docs/`；原商城失败根问题和当时源码/未部署边界保留在[前批记录](session-failed-business-cleanup-20261017.md)。
