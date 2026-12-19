# World 与 Zone 协议

适用Impact `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`。正文偏移不含消息ID；多字节数值按已核codec解释，未知字段/枚举不扩大命名。

本页维护当前线格式和消费者边界。实现职责与成功范围见[模块说明](../modules/accounts.md)，运行、测试和实机分别见[模块状态](../project/status.md)。新IDA查询使用[当前LAN端点](../project/ida-mcp-endpoints.md)，历史端点/样本不回填。

## World 选角与转区：已确认静态路径

| `.58` 地址 | 已确认行为 |
| --- | --- |
| `0x1404518B0` | 构造选角消息：对象 `+8` u32 ID、`+16` string、`+48` byte；设置过渡队列标志与 UI 忙碌 |
| `0x140385530` | 5749 载荷序列化为 u32、u16 字节长度字符串、byte |
| `0x14108F780` | 56472 读取固定 22 字节资料 |
| `0x141087F50` | 复制 22 字节资料，按当前状态切换为 7 或 14，再调用连接状态机 |
| `0x14107E800` / `0x14107E3D0` | 状态 7/14 发起 ZoneConnect；使用资料偏移 8 的 IP 与偏移 12 的端口 |

56472 桥接路径没有检查下列 World 初始化消息是否先到，因此本地先实现
有效 5749 后直接签发 56472。此结论只覆盖转区发起，不保证场景渲染已具备全部状态。

| World 消息 | 静态处理及最小转区策略 |
| --- | --- |
| 12767 | World 分派 `0x14119B300` 对应 UI bridge `0x1414C4BD0 + 80` 为 noop；未见必要 ACK |
| 13856 | 两个 u16 写入客户端计数状态，桥接 `0x140413960`；不阻断ZoneConnect，但已有2普通角色后是创建控件前置，2026-10-11已接选人额度前导，见[控件修复](../history/implementation/character/character-selection-controls-20261011.md) |
| 1620 | 两个 u16 更新计数并发送 UI 事件 1202，桥接 `0x140416B30`；具体业务限额待确认，暂省略 |
| 48600 | 两个 u32，桥接 `0x140434BE0` 更新商城相关窗口事件 320；暂省略 |
| 13816 | 桥接 `0x140435350` 只发送 LimitedTimeWnd 事件 1401；属于限时商城路径，暂省略 |

World S23125（ordinal62）为时钟同步：reader14119440C→141194420读取四个u32和byte，dispatch14119B630调用World bridge+144/140419850；前两个DWORD为服务端秒/微秒，第四DWORD设置本地时间偏移，第三DWORD尚未命名，byte为天气刷新条件。当前本地World鉴权后、列表前发送UTC秒、微秒、0、同一UTC秒、false；两个零值为本地策略。实例期限tooltip依赖该服务端时钟，不能将Unix绝对截止同未同步的0基线相减。完整地址和原件见[时钟/期限证据](../history/implementation/items/item-lp-dkp-20261016.md)。该映射只覆盖World，不推定Zone同号消息。

选角错误消息 35754 的 u16 及 UI 错误路径已确认，成功 ACK 语义未确认；
不以 `35754 + 0` 替代 56472。相关导出为
`work/exports/18.0.1.58_21b311448cd9/local-world-*.json`、`select-enter58-*.json`。

## Zone 12767 与初始化请求：已确认静态路径

World 与 Zone 的 12767 使用不同注册类和处理器，不能把 World 的 noop 结论套到 Zone。
Zone 注册调用位于 `0x141153A9D`，消息号 `0x31DF`（12767），
构造器 `0x14109FA40` 使用独立工厂表 `0x14158C4D0`。

| `.58` 地址 | 已确认行为 |
| --- | --- |
| `0x14114B8F2` / `0x1410C5620` | Zone 56142 注册 / 工厂；客户端经 `0x14107EED0` → `0x14107F340` 发送 22 字节资料 |
| `0x1410DD850` | Zone 12767 工厂将对象两个 DWORD 默认字段设为 `0x3F800000` |
| `0x14037FE04` | 线读取器读取一个 DWORD，载荷为 4 字节 |
| `0x141168990` | Zone 12767 处理器调用 bridge `+224`，然后构造空消息，经 `0x14107EB40` 发送 |
| `0x14114C518` | 上述空消息注册为 C→S 43672 |

本地 Zone 鉴权成功后发送 `12767 + u32 0x3F800000`，
含消息号的明文字节为 `DF 31 00 00 80 3F`，继续使用当前 Zone 的 S→C RC4 状态。
字段的完整业务含义尚未确认；工厂默认值、线宽及触发 43672 已有静态和本地实机证据。
相关原始导出为 `local-zone-ready-registration-specific.json`、
`local-zone-ready-vbtable-offsets.json`、`local-zone-0x1410DD850.json`、
`local-zone-0x14037FE04.json`、`local-zone-0x141168990.json` 与
`local-zone-registration-candidates.json`，均在上述 `.58` 导出目录。


## 五服务票据与路由

Gateway统一持外部World/Zone通道和RC4状态；Login负责认证票据，Game复核准确账号/角色/选择版本/目标端点及owner，Map接受共同入场后的实时路由。票据种类、成功单次兑付、期限与错误端点不消费策略是本项目兼容策略，不能据旧本地字典证明官服算法。

Game不监听第二个外部World/Zone或构造实时场景。旧连接晚到不能释放新owner/scene lease，输入观察超时不能撤销已接纳业务，缺回执维持Unknown。重连/退出/跨图经共同退休与保存，不把任意断socket当成功退出。

初始化格式见[场景初始化](scene-initialization.md)，菜单/清场与传送分支见[会话退出](session-exit.18.0.1.58.md)，登录/列表见[角色协议](login-characters.md)。本页不再保留“地图初始化未实现”的旧待办和旧进程运行结论。

## 证据与历史

字段、地址、原始导出及未确认语义保留在本页与[整理前完整记录](../history/snapshots/20261016/protocols/world-zone.md)。原失败、旧验证、旧部署、历史实现与当前支持分开保存；本次整理没有重新执行IDA、业务测试或实机验收。

## .63公会通道补充（2026-12-14）

Family初始S51555属于World注册表141F74CA0，不能发到Zone注册表141F74CB8。命令页设置C23444同走World，14038C1C0→14035A840/word141763180：byte kind、u32 index、u32 value、string、string；本轮接kind10公告、27介绍、14权限。S51555成员后为职级名称string向量及u32权限向量，一级当前本地两职级/14权限，不能用两个空向量代替。详见[原生与实机跟进](../findings/newbie-guild-travel-20261214.md)。
