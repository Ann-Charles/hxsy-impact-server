# 触发 Buff 的当前原生显示分支

## 故障与证据

用户截图“兽牙之魂系列”为紫色占位图，并显示套装集满说明。真实角色2970的Map日志同时记录effect=40318的新增/刷新/移除，事件投影被当作普通正编号发布。

当前Impact18.0.1.58，game.bin SHA256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，base `0x140000000`。本批远程MCP `192.168.1.9:13336` 预检及完整输入哈希匹配；只读原件在 `work/exports/18.0.1.58_21b311448cd9/set-buff-icon-20261018/`。无V15新增研究。

- BuffWnd `0x1407481B0`：正编号读取普通string+8、kind+148、flags+152；有符号编号≤-1000按绝对值查询同一行，再读取事件string+264、kind+296、flags+300。隐藏位0x1000也按此分支选择。
- 周期 `0x14055CDF0`：同一符号门读取普通+184或事件+376。Hover `0x1407499B0`保留有符号编号传给提示入口。
- 存储 `0x1404CC4F0`、删除 `0x1404CCAC0`：保存/匹配同一有符号键，并按该分支flags识别多来源；表现桥 `0x1403EB810`也区分普通/事件kind及特效。
- 当前共享读取器 `0x14121AFC0`：原2→string+8、原47→string+264。两列登记为 `icon_reference_raw` / `event_icon_reference_raw`，覆盖C_Enchant和共用读取器的C_ItemMallEnchant。其它原始文字列保持现有证据状态，本次不扩大命名确认。

当前规范SQLite原client_key40318的普通图标为空，事件图标A30014；事件文字“時間內，提高防禦值6點。”、事件名“野獸之魂”。package_resource_index确认 `ui/itemicon/a30014.dds`存在。C_Enchant SHA256 `86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`，C_ItemMallEnchant SHA256 `d53c2e8d54ad5c394309c1c81ca0df9b994f9335c95b1d07c89f2fd2c3a311ea`，index SHA256 `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。这是显示协议证据，不推定官服触发算法。

## 公共实现

运行时/Catalog保留正的原始资源ID；公共通知按IsEventProjection选择显示键。事件40318编码为有符号-40318（DWORD4294926978），普通40318保持正数。编解码接受有效负事件键，拒绝-999..0和不可取绝对值的int.MinValue；Group仍为0。

新增、刷新、到期移除、延迟窗口刷新和场景重同步使用同一显示键；冲突分组也按显示键，使普通与事件部分各自管理。没有套装ID例外或空图标隐藏补丁。图标字段注册沿既有导入、语义迁移和按原序号重建的ClientResourceCatalog读取链；源payload、原值、hash和client_id/client_key保留。

## 检查与边界

必要生产增量构建0警告/0错误，4个修改文件reuse检查通过。直接加载本次生产协议DLL，对真实观察到的角色2970/效果40318生成封包而不发送：S17501新增及刷新、S28356移除、S28336延迟UI刷新均携带-40318；普通部分仍携带40318。没有创建账号、角色或夹具，没有运行测试项目或全量回归。日志：`work/tmp/set-buff-icon-production-build.log`。

两来源4列已通过公共semantic-names事务完成物理列及字段字典同步，修改文件与规范数据库reuse检查通过。已走公共dev-stop保存准确进程/原状态、退出及crash-retired证据，再复制完整构建和依赖、启动五服务；未伪造SafelyStopped/Committed/Confirmed或删除owner/未决回执。五服务均认证Ready，Gateway6545–6548四端口匹配，完整构建文件及依赖哈希匹配。原件见 `work/tmp/set-buff-icon-{dev-stop,semantic-migration,deploy,up,reuse}.log` 和 `set-buff-icon-services-after.json` / `set-buff-icon-dependency-check.json`。

最初观察Game/Map为Degraded、Map Pending/Unresolved1，原状态在 `work/tmp/set-buff-icon-services-before.json`。本次部署前发现其它更新已更换五实例并恢复Ready，因此重新核对准确实例并另存 `set-buff-icon-services-predeploy.json`，确认运行依赖仍未包含本补丁后才更新。不把中间恢复归因于本补丁。

待集中测试：真实持久角色攻击触发后的图标/事件名称/说明，同原ID普通与事件并存、重复刷新、多来源、自然到期、卸装、跨图、重登撤销。截图和旧正编号日志保留；构建及封包正确不等于图形客户端验收。
