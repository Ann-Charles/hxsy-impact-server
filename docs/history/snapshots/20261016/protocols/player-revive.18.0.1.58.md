# 玩家附近复活与死亡角色重登

日期：2026-10-10；接续[死亡通知](player-death-state.18.0.1.58.md)。用户要求死亡链完整接入，死亡角色重登以1HP回安全点。

## 当前客户端已确认

Impact `18.0.1.58`、`game.bin`、base `0x140000000`、SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
MCP端点13336，开始执行`uv run --frozen task ida:check`成功，查询逐次校验模块/完整哈希。
原始输出：`work/exports/18.0.1.58_21b311448cd9/player-revive-20261010/`。

- `ReviveMenuUI`初始化`1406290D0`：NearbyBtn标识4，StayHereBtn标识3，ItemmallBtn标识5。
  点击`14062ADF0`对4/3分别调用`14038DC80(4/3)`，商城按钮只打开背包；1另有请求分支。
- `14038DC80`创建当前请求，DWORD参数写对象+8。编号writer`140397360`读取`word14174C17C`；
  body writer`140385064`写一个u32。当前Zone ordinal20、factory`1410C68E0`，注册
  `14114BE29`常数0x248C→9356，调用`14114BE38`，存入`14114BE42`。
- **C9356：u32 mode；附近按钮为4。** mode3是原地按钮，不能当成附近复活。
- **S57178：u32 actorId + u32 flags + u8 field4。** 当前Zone ordinal456、factory`1410E9BD0`；
  `141151BD5`常数0xDF5A、注册调用`141151BE4`、编号存入`141151BEE`。
  reader thunk`141133260`→`141133270`与S63709共用序列化布局。
- handler`14116D5A0`先`14108C630`清缓存dead mask1，再secondary+120→`140425600`，
  actor虚槽168→自身`1403CFA80`：重置目标/动作，`ReviveMenuUI1002`关闭窗口、恢复原生复活状态。
  flags与末字节在这条UI桥接中未完整解释；本地使用完整alive flags与已有独立字节4。
- `14062ABC0`只更新倒计时/按钮使能，不能误称其自动提交复活。`14062A9D0`检查当前地图复活区域使能Nearby。

r10误读整个注册函数导致MCP服务器截断；导出链接随后过期，保留原截断记录，**不使用截断注册正文作证据**。
r12/r16已在同MCP按准确注册地址补读完整小区间；C9356与S57178各自登记身份也与现有规范RMI映射一致。
本批没有以V15编号、旧布局或UI绕过MCP。

## 当前资料与本地策略

规范资料库`work/runtime/sqlite/impact_client_18_0_1_58.db`，资源索引SHA-256
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
通过已有`ClientResourceCatalog`读取map→scene、`revive_area`第二原字段→`position`原client_key，
坐标为position字段2/3。S002仅有复活区原行`1,11,13`，节点11的XY为466.198/437.207。
任务保存的`Profile.QuestRevivePoint`优先；没有合格同图记录时选当前图首个合格复活节点，是明确本地候选策略。
只在当前已加载场景消费目标，不把另一个地图的记录当成当前坐标。

用户要求的1HP作为本地安全点复活政策，不能称官服算法已确认。普通附近复活不扣费；原地/物品复活有独立资格，
不能借其请求免费在原地复活。活体登录不重置HP或位置；死亡登录在离线恢复处理后、S28745/S4038及场景注册之前准备。

## 已实现

- `ClientPlayerReviveCatalog`复用规范Catalog按原始map/node查询，不另建技能或位置数据源。
- `CharacterReviveStore`同一SQLite事务检查所属角色、HP0及当前MaxHp，保存HP1、alive flags与安全点，
  清本地持续恢复记录；仅JSON_SET已知字段，保留任务复活点及未知Profile字段，无新增schema。
- `SharedSceneInstance.TryRevivePlayer`保留准确租约及场景锁：先准备临时效果清除，存储失败不消费效果图，
  成功后清普通攻击/技能计划、怪物旧攻击和仇恨、死亡事件；抢在计时器之前的复活也执行狂怒死亡重置。
- `ZoneSession`消费mode4，重置跳跃、退出倒计时和NPC上下文；当前视图发布HP差、位置ACK/Stop、
  alive flags及S57178。死亡重登先按资料重建装备，再提交1HP安全点，随后才初始化和注册场景。
  `LocalServer`及正式Program已接入服务，公共测试入口已登记。
- 发布派生属性共用`PlayerDerivedStatsPublisher`：S8825与六条S57191使用同一完整合格Profile，
  入场、装备/耐久、升级、狂怒替档/撤销/恢复共用该入口，未知比例不伪造，显式零清旧值。
  六轴消费者证据见[人物面板比例](player-panel-attribute-rates.18.0.1.58.md)，不是将普通攻击比例冒充高级主武器专项key1072。

## 定向验证与实机缺口

`work/tmp/player-revive-20261010/`保留编译与公共/私有定向日志，构建输出在独立`work/build/player-revive-20261010/`。
`build-r6.log`0警告/0错误、`test-r6.log`exit0：死亡、复活、狂怒三组。
公共RMI与面板codec在`test-r8.log`分别PASS；该轮新加复活后施法用例因测试未等待既有AOI重入deadline而失败，
下一轮仅修测试时钟，不取消正常可见性门控。最终复活/面板发布回归及运行身份在下方登记。

复活定向覆盖原生加密TCP请求、拒绝原地模式、HP1/安全点同事务、包顺序、窗口关闭通知去重、
恢复移动/跳跃/技能伤害、未知字段保留、dead/alive重登；场景定向覆盖NoMove清除、写入失败保留死亡/效果、旧租约隔离。
狂怒发布覆盖完整永久+活动比例、死亡抢先复活重置、首次恢复、历史裁剪、旧耐久回执不覆盖新比例及本人隔离。
不执行全量check/测试，不改真实角色HP来模拟死亡。规范资料库只读，测试业务库独立。

原地/物品付费复活、跨地图安全点迁移仍未资格化，明确拒绝；当前普通附近完整链已实现。
原生倒地动画、复活窗口关闭及实机恢复操作尚待用户复测，不能把TCP和MCP通过视为实机验收。

## 最终定向与运行更新（2026-10-10 13:15）

`build-r10.log`0警告/0错误；`test-r10.log`exit0，复活与狂怒发布两个公共注册组PASS。
新增复活后当前51501实发/真实命中、未知JSON字段保留、六包入场断言均通过；
狂怒额外覆盖本人隔离、首次恢复与两次真实2048条历史裁剪、旧武器回执与最新完整比例同快照。
死亡组在`test-r6.log`PASS，RMI/面板codec在`test-r8.log`各PASS，直接受影响的成长派生组
`test-growth-publisher.log`exit0。合计六个对应/直接受影响公共组，无全量检查。

新运行PID **52820**，独立副本`work/runtime/server/23473de3695c4a7b8d72ac10ac397173/Impact.Server.dll`，
SHA-256 **cb7cfe6cf1c91b1a0adb6cf170aed31115916c3bbc5d9c2bfef8d8f47cfb52a4**，
与定向实际使用DLL一致。四端口6545/6546/6547/6548均由该PID监听，启动错误日志空；
输出`work/logs/20261010/local-server-131506-497.out.log`，身份状态保存在`work/runtime/local-server.json`。
业务库启动前SQLite一致备份、before/after schema12、27张表摘要完全一致，没有为验证改真实HP。
原PID51960身份核对后停止，未与其他运行更新并发；备份、前后摘要和`runtime-verified.json`在本批临时目录。
这次运行同时带入已资格化的完整面板比例生产者与发布入口，面板画面仍保留实机pending。
