# 一级角色属性快照

状态：字段读写结构、等级及 HP 含义已确认；同职业官服一级样本数值已核对。
属性模型与持久化测试通过不代表全部战斗属性已经实现。

样本为 Aura Kingdom Impact / 源神启动 `18.0.1.58`，模块 `game.bin`，
SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，
映像基址 `0x140000000`。本轮先执行 `uv run --frozen task ida:check`，
通过端口 13336 的 IDA MCP 复核输入哈希及函数；没有读写 IDA 数据库文件。

官服参考为 `work/captures/20261007/official-initialization-174922-552/game.pcapng`，
SHA-256 `7b22b264666e499c141fdf15f2ff1c015a43d001d33e5be0ba0fe7a8f9878bce`。
解密后的 Zone stream 4 中，4038 完整读器遍历到 536 字节 body 末尾，
职业数组与本地当前掩码的比较结果为相同。原始身份信息、密钥与明文只留在忽略的 `work/`。

## 已确认字段

下表偏移均为 4038 客户端消息对象偏移，不是线上的字节偏移。

| 对象偏移 | 格式 | 一级样本 | 含义与边界 |
| --- | --- | --- | --- |
| +136 | u32 | `0x4109999A` | 浮点位模式约 8.6，复制到 PlayerData +16；业务名称尚未确认 |
| +140 | u8 | 20 | 创建玩家时乘 0.1 写为 PlayerData +56 浮点；业务名称尚未确认 |
| +144 | raw 4 | `0x01010000` | 传入动作组件的控制标志；各位含义未确认 |
| +148 | u16 | 1 | 等级，写入 PlayerData +12 |
| +152 | u32 | 362 | 当前 HP，写入 PlayerData +8 |
| +156 | u32 | 351 | 最大 HP，写入 PlayerData +32 |
| +176 | u16 | `0xFFFF` | 正常官服 sentinel；写入 PlayerData +2188，业务未确认 |
| +178 | u16 | `0xFFFF` | SurvivalGhostMode，创建时日志明确命名，扩为 int -1 |
| +180 | u32 | 3060 | 写入 PlayerData +80，业务未确认 |
| +820 / +824 / +828 | 3 × u32 | 全 0 | 写入 PlayerData +100 / +104 / +108，业务名称未确认 |
| +832 | u16 | 0 | 写入 PlayerData +112，业务名称未确认 |
| +844 | u16 | 1 | HUD 面板资源 ID，写入 PlayerData +3210；C_Panel ID1是角色初始默认，ID0不存在 |

当前 HP 大于最大 HP 是本轮样本中的原始数值，本地快照保留这两个原值。
`0x140630960` 的 HP 显示路径夹取当前值，但不能泛称所有界面都执行此规则：
此前用户人物面板截图实际显示 `362/351`，当时左上角 HUD 停在占位值；后续补齐面板资源编号，
用户已确认HUD显示正常，未据此改变持久化当前HP或最大HP。
新旧两份 `.58` 官服捕获的后续 S8825 第三个 u32（消息对象 +44）都将最大 HP 更新为 502，
另有伤害/防御等派生状态变化；本地编码该位置使用 `profile.MaxHp`，未发现字段错位。
这些后续值尚未隔离装备/账号状态影响，不能把 502 复制为裸角色初始最大 HP，也不据此重置已保存
的当前 HP 或最大 HP。安全对照见 `alignment-hud-sequence-and-stats-safe.json`，
后期 HUD 通知的实际来源见 [自角色 HUD 刷新](../combat/self-hud-refresh.md)。
尚未借此规定服务端伤害、恢复或升级规则。
新增模式字段使用兼容默认值，早期已保存的 profile JSON 不需要重置等级或 HP；
HUD 资源字段也采用属性默认值1兼容早期 JSON，不重置进度或装备；详情见
[HUD 面板资源缺项](../combat/self-hud-panel-resource.md)。
这些正常值的对齐尚不能单独证明角色不能移动的根因。

| MCP 地址 | RVA | 依据 |
| --- | --- | --- |
| `0x1411308B0` | `0x011308B0` | 4038 完整读器 |
| `0x141086DC0` | `0x01086DC0` | 消息字段复制到临时初始化状态 |
| `0x1403C3970` | `0x003C3970` | 临时状态写入自身玩家数据；等级及上述标量映射 |
| `0x14062B5E0` | `0x0062B5E0` | `HpValue/HpNum`、`MaxHp/HpNum` 分别绑定当前/最大 HP 显示对象 |
| `0x140630960` | `0x00630960` | 读取玩家组件虚表 +408/+416，夹取当前值并更新两个 HP 数字 |
| `0x140477D40` | `0x00477D40` | 虚表 +408 实现，读取 PlayerData +8 |
| `0x140477DC0` | `0x00477DC0` | 虚表 +416 实现，读取 PlayerData +32 |
| `0x140471E20` | `0x00471E20` | 动作组件虚表 +48 消费 +144 控制位 |

## 属性消息的边界

42300 是 `u16 count` 后接 `(u16,u16,u16)`；本轮官服 count 为 0。
57005 是 `u16 count` 后接 `(u16 key,u64 value)`，读器
`0x141130480` / RVA `0x01130480`。本轮有 26 个 key，值均为 0：
`1–14,16–23,25–27,101`。已恢复这些 key 及 64 位线格式，尚未确定各 key
对应哪些业务属性，不能据此声称攻击、防御等属性由这些零值定义。

36235 读器 `0x141137C20` / RVA `0x01137C20` 是
`u32 entityId,u32 mode,u16 count,(u16 key,u32 value)[]`。
桥接 `0x14042A980` / RVA `0x0042A980` 的 mode 0/2 更换 ChangePanel 的列表；
本轮两条自身消息分别为 mode 2、mode 0，均只有 `(1,0)`。
这不能当作常规 HP、攻击或防御属性列表使用。

当前资源索引中已定位 `C_Class.ini`、`C_Level.ini`、`C_Ability.ini`、`C_Parameter.ini`。
资源名称按小写 basename 与 `data/db` 拼接后计算哈希；前一轮错误使用路径前缀的探测已作废。
尚未建立客户端等级成长表的确切布局，也未证明全部战斗面板由客户端静态计算。
当前导出的 `C_Class.ini` 只有 15 条记录，其 ID 3/4 名称分别为猎人/神官，
不能把角色职业掩码 4 直接视为该表 ID 4。`C_Level.ini` 一级记录的一列值为 351，
与本轮最大 HP 相同，但在当前版本的活跃读表消费者确认之前，只记录这一数值关联。

## 本地模型与验证

`CharacterInitialProfile.Create(classMask)` 仅在已观察职业使用一级官服数值。
其他职业使用标记为 `LocalFallbackUnverifiedClass` 的本地占位值，不声称与官服相同。
未确认标量保留消息对象偏移命名；当前 HP 和最大 HP 不再被误称为 HP/MP。

`ZoneCharacterPackets.State(character, profile)` 从 SQLite 角色取得身份、名字和外观，
从独立 profile 取得等级与属性。`ExtendedProperties(profile)` 构造 57005。
`CharacterProgressStore` 首次为角色初始化快照，后续读回已保存的 JSON，重登不重新发放初值。

独立测试检查原始 wire 上的等级/HP/标志位置、57005 的 26 个 key 及精确末尾，
拒绝职业不匹配；直接更新 SQLite 后重开存储对象，检查等级、HP 和扩展值保持。
测试入口为 `tests/Impact.Server.Tests/CharacterProfileTests.cs`，全项目检查结果由主任务记录。
本轮原始证据保存在 `work/exports/18.0.1.58_21b311448cd9/initial-stats-*`。
