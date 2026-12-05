# RMI 相关业务函数名称示例

状态：已确认三处函数对应客户端日志保留的类／方法名；另有三处行为已确认，
给出建议的分析名称。建议名不称为原始源码名称，未据此重命名 IDA 数据库。
这些是消息发送或消费链中的业务函数，不是上一轮统计的 1,140 个消息工厂。

日期：2026-10-08。样本为 Aura Kingdom Impact / 源神启动 `18.0.1.58`，模块 `game.bin`，
SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
IDA 映像基址 `0x140000000`。下列 VA/RVA 仅对该样本有效。
本轮先执行 `uv run --frozen task ida:check`，仅通过 `http://127.0.0.1:13336/mcp`
读取字符串、交叉引用、虚表及反编译；IDA 输入哈希再次核对一致。

## 日志保留的类／方法名：已确认

| 名称 | VA | RVA | 已确认用途 |
| --- | --- | --- | --- |
| `CNetwork2GameBridge::LSGetWorldServers` | `0x14040D600` | `0x0040D600` | 登录连接的服务器列表接收与 UI 更新 |
| `CNetwork2GameBridge::WSGetWorldServers` | `0x140419430` | `0x00419430` | World 连接的服务器列表更新及相关 UI／连接状态处理 |
| `CNetwork2GameBridge::MigrationDone` | `0x14040EC40` | `0x0040EC40` | 转区／入场完成后的玩家与界面收尾 |

第一项：字符串 `0x1414C5500` 为
`CNetwork2GameBridge::LSGetWorldServers Native_EventLog_ShowServerList`，
代码引用位于 `0x14040D6B7`，属于函数 `0x14040D600`。
函数读取消息对象 `+32` 列表，经 `0x140331470` 存储，处理 `+48` 服务器 ID、`+50` 标志，
派发登录 UI 事件并调用显示服务器列表的 SDK 事件。
bridge 虚表 `0x1414C4BD0 + 0x10` 指向此函数，登录分派 `0x14108FF60` 调该槽。
结合现有 `.58` 消息工厂和读取器证据，对应 Login S5。

第二项：字符串 `0x1414C5550` 为
`CNetwork2GameBridge::WSGetWorldServers Native_EventLog_ShowServerList`，
代码引用位于 `0x140419603`，属于函数 `0x140419430`。
函数同样调用 `0x140331470`，但另读取消息对象 `+51` 并存在清理场景／返回服务器选择 UI 的分支。
bridge 虚表 `0x1414C4BD0 + 0x68` 指向此函数。
本轮未完整追溯它的 World wire ID，消息号明确留待验证。

第三项：字符串 `0x1414C5790` 为
`CNetwork2GameBridge::MigrationDone Native_EventLog_EnterMainScene`，
代码引用位于 `0x14040FC1B`，属于函数 `0x14040EC40`。
同一函数还引用 `MigrationDone Start` / `MigrationDone Finish`，处理自身玩家、
InventoryWndV2、RadarUI、QuestTraceWnd 等界面和入场事件。
bridge 虚表 `0x1414C4BD0 + 0x200` 指向此函数；S55735 分派 `0x14116F0B0`
清转区缓存后调用该槽，与 [场景初始化](../../snapshots/20261016/protocols/scene-initialization.md) 的既有证据一致。

这些日志能确认函数所用的类／方法标签，不能恢复完整 C++ 修饰符号、参数类型或调试信息。
不能将日志出现的 SDK 事件名误认成所在桥接函数的名称。

## 按已确认行为给出的分析名称

| 建议分析名 | VA | RVA | 已确认行为／消息 |
| --- | --- | --- | --- |
| `SendSelectCharacterRequest` | `0x1404518B0` | `0x004518B0` | 构造并发送 World C5749，携带角色 ID、字符串及 byte，并设置 UI 忙碌 |
| `SendMovementRequest` | `0x14038CFB0` | `0x0038CFB0` | 校验坐标／朝向、构造路径数据并发送 Zone C46982 |
| `ClearPendingActionFlags` | `0x1404E8DD0` | `0x004E8DD0` | 清动作组件 `+1448` 的 `0x30000`，用于原生动作失败恢复链 |

第一项反编译确认选角对象字段 `+8` ID、`+16` 字符串、`+48` byte，随后调用 World
发送 `0x14107EAC0`；构造的消息虚表 `0x1414C0F58 + 0x28` 对应 getter，
读 ID 全局变量 `0x14174C6F4`。该变量在已导出的 World 注册表中对应 5749。
格式及实机链另见 [World 与 Zone](../../snapshots/20261016/protocols/world-zone.md)。

第二项构造的消息虚表 `0x1414B62B8 + 0x28` 对应 getter，读取
`0x14174C138`，注册表映射为 Zone 46982；函数调用路径生成 `0x1404E93D0`，
最终经 Zone 发送 `0x14107EB40`。反编译器对此函数报告局部变量分配警告，
本轮只确认发送用途；精确字段宽度依据已有 writer 汇编与协议证据，见
[移动协议](../../snapshots/20261016/protocols/movement.md)，不据本轮伪代码声明精确 C++ 函数签名。

第三项函数仅执行 `*(u32 *)(this + 1448) &= 0xFFFCFFFF`，明确只清两位。
`0x140477BE0` 取得自身玩家组件后调用该函数；外围失败处理还会进入恢复 idle 的路径。
它是 S1978 / C51826 原生动作失败消费链的一部分，详见 [玩家动作](../../snapshots/20261016/protocols/player-actions.md)。
不将它命名为清除所有动作锁或通用移动解锁。

建议名的行为依据已确认；英文拼写与类归属属于分析命名，并非找回的原始函数名。

## 原始材料与边界

原始 MCP 返回及各函数完整反编译保存于
`work/exports/18.0.1.58_21b311448cd9/business-name-examples-20261008/`：

- `string-name-discovery.json`、`qualified-name-strings.json`：字符串及所在函数。
- `function-0x14040d600.json`、`function-0x140419430.json`、`function-0x14040ec40.json`：日志名称与业务代码。
- `function-0x1404518b0.json`、`function-0x14038cfb0.json`、`function-0x1404e8dd0.json`：建议名称对应行为。
- `bridge-name-xrefs.json`、`bridge-slots-dispatchers.json`：桥接虚表与分派路径。
- `send-message-identity.json`、`action-rejection-bridge.json`：消息 ID getter 与动作失败恢复。

上一轮的“0 个原始业务函数名”只针对 1,140 个工厂的 IDA 现有名称。
本轮找到三个下游业务桥接函数的日志名称，并不表示工厂已恢复原始符号。
其余消息的业务命名覆盖率、全部读取器／写入器／回调及 WSGetWorldServers 消息号仍待验证。
