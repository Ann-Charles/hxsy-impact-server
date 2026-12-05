# 启源小帮手开启条件

日期：2026-10-11。范围：用户截图中的“启源小帮手启用中”按钮。
这是 StatusSupporterWnd / AutoSupport 路径，与 [源神小助手提示](../character/eudemon-little-helper.md) 的能力36不同。

## 样本与验证

- Impact 18.0.1.58，模块 `game.bin`，SHA-256：
  `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- 先执行 `uv run --frozen task ida:check`，通过 `http://127.0.0.1:13336/mcp`
  读取实际输入路径、完整哈希和反编译；原始输出：`work/exports/origin-helper-20261011/`。
- 先查询规范库 `work/runtime/sqlite/impact_client_18_0_1_58.db` 的
  source_tables、source_layouts、field_dictionary，再查 text_text_index_cn。
  `T_TextIndex_cn.ini` 来源 SHA-256：
  `7e41c82b67312bb3c1323c51c3745748c961cdba2f8f6d32ed43b514978dfef6`。
  原键10086为“启源小帮手”，10087与用户截图提示相符，10117为未启用提示。
  此处只核对具体文本，不新增整列语义结论；没有修改资料库。

## 已确认

| VA / RVA | 判断与动作 |
| --- | --- |
| `0x140827E50` / `0x827E50` | StatusSupporterWnd 创建 `/BG1/ActiveCheck` 与 `/BG1/ImgBtn`。查询全局能力156；为0时隐藏 `/BG1`，非0时隐藏旧 `/BG`。 |
| `0x140828A40` / `0x828A40` | 勾选变化首先查询156；为0直接返回。控件存在且选中时发UI事件1324，提示改为10087；取消时发1325，提示改为10117。 |
| `0x140828BD0` / `0x828BD0` | 点击图标发UI事件1001，打开设定窗口。 |
| `0x140B46DD0` / `0xB46DD0` | 1324在本地启用标志未置位时将 `byte_141F51754=1`，调用启动函数；1325清除标志并发送停用请求。 |
| `0x140B491A0` / `0xB491A0` | 输出10096“开始启用启源小帮手功能”，序列化当前设定并调用 `0x1403AB2F0`，继而调用 `0x1403A60C0` 发送启动请求。 |
| `0x14034CBB0` / `0x34CBB0` | 取得全局能力单例 `qword_141749668`。 |
| `0x14107A030` / `0x107A030`、`0x141079DD0` / `0x1079DD0` | 156为有效键；缺失时建立默认值0。 |
| `0x14040CDA0` / `0x40CDA0` | 服务端全局属性更新先清空再替换此单例，取每个键值数组首元素作为查询值。 |

直接入口可概括为：全局能力156非0 → 显示新帮手控件 → 用户勾选 →
设置本地启用状态、发送当前配置和启动请求。已检查的这条入口链没有等级或前置任务判断。
“启用中”文字在客户端勾选回调中更新，不是服务端成功回执证明。

检查时本地 `CharacterPackets.Complete()` 和 `GlobalPropertyPackets.InitialCapabilities()`
都只下发2、133，没有156，因而不满足该入口门控。若后续接入，需要在初始化和后续完整替换中
一致保留156，不能只在前一个包加值后又被后一个包清掉；现有2、133也应保留。
156=1满足已确认的非0检查，但不是本轮抓取的官服值。

## 推测与待验证

- 本地入口缺失首先可由未下发156解释；尚未修改运行服务或进行客户端实机验证。
- 不把入口无等级判断扩大为官服服务端绝无等级、地图或状态限制。
- 文本10097“当前状态无法使用启源小帮手功能”存在，但其触发路径尚未确认；不能从文案推定具体限制。
- 启动/停用请求线格式、服务端执行，以及自动用药、休息和丢弃等子功能的实际条件尚未在本轮验证。

本轮仅只读研究并新增此记录，没有修改客户端、服务端、配置或数据库，没有运行全量检查。

## 同日用户授权启用

用户随后要求启用此功能。本聊天临时负责入口开关接入与运行更新。
`GlobalPropertyPackets.OriginHelperCapability=156`，本地策略值为1；
`CharacterPackets.Complete()` 的S60647初始化和
`GlobalPropertyPackets.InitialCapabilities()` 的S63789完整替换均包含2、133、156，防止后包关闭入口。
没有自动勾选客户端控件，也未宣称自动用药等服务端子功能已实现。

修改既有 `GlobalPropertyProtocolTests` 字节夹具及 `Program.cs` 登录联测期望，
校验键数量、原有键和156，并验证前后两包的能力映射一致。
测试编译被已有 `QuestBuffObservationTests` 两处不存在的 `CharacterInitialProfile.Gold`
引用阻挡；必要交叉修复改为公共 `CharacterCurrencyStore.GetBalance(account, character.Id, 1)`，
保留原有奖励回滚断言。定向运行结果：

- World global capability update layout and required UI wrappers：通过。
- TCP owned scene entry, inventory ACK/update operations and ticket isolation：通过。
- Quest Buff authoritative comparators, expiry before gated delivery, rollback and canonical family scan：通过。
- 修改的两份服务端协议文件 `server:reuse:check --files ...`：通过；未涉及资源字段确认或迁移。
- `server:build` 编译通过，0警告/0错误；此Task现有定义构建解决方案，但未运行全量测试或check。

核对原运行PID25260及端口归属后，于2026-10-11 00:37（Asia/Shanghai）停止旧服务，
由 `scripts/dev/local_server.ps1 -Mode start` 创建新运行快照，PID35812。
启动日志：`work/logs/20261011/local-server-003713-437.out.log`。
用户需重新登录接收新初始化；按钮显示、勾选及子功能实际效果仍待客户端实机确认。
