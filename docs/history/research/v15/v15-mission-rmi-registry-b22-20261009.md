# V15 MissionServer 网络注册表补全（B22）

## 结论与统计口径

**已确认：此 MissionServer 样本链接两张 `CNetCommandGenerator` 网络注册表定义，Mission 287项、Central 7项，共294项、294个不同工厂。** Mission287项与已归档ZoneServer的Mission表逐项同类名、同表内编号；Central7项此前不在ZoneServer五表中。两个已核样本按接口族及登记消息去重后为 **1219项**，不是1212+294=1506项。

1212只能继续称“该V15 ZoneServer样本的五张网络表登记项数”，1219称“已核ZoneServer及MissionServer两样本的已链接网络注册表定义去重数”。本轮没有枚举整个V15服务套件，不能将其中任何数作为整个V15服务端总数或业务完成率。RMI登记确认、业务链读清、当前Impact协议映射、C#候选接入和实机验证仍须分别计数。

本轮确认Mission正常单例创建及启动注册链。Central的初始化函数、网络表绑定、入站工厂与实际事件消费者已读清，但 `CCentralClient::Init@0x41AA00` 的本次IDA代码/数据xref查询为空，尚未闭合其实际主程序创建/调用路径。**两张已链接表定义不等于两张已观察到运行启用的表。** 不因xref为空判断该接口永远不用，也不预先声称服务启动一定启用了它。

| 样本/表 | 登记项 | 与Zone五表重复 | 对Zone五表新增 | 本端执行器分类 |
| --- | ---: | ---: | ---: | --- |
| MissionServer / Mission | 287 | 287 | 0 | 73个非空Execute、214个单指令空Execute |
| MissionServer / Central | 7 | 0 | 7 | 4个CNC→CNE转换执行器、3个空事件转换 |
| MissionServer合计 | 294 | 287 | 7 | 静态登记分类；不是业务完成数 |

Zone原后端349项由Mission287、ZoneWorld47、Ticket4、GMTool11组成。这里只重复其中Mission287；剩余62项没有在该MissionServer的两张网络表登记。原PC863项及当前Impact对照分母不受此次补表影响。

## 样本、端点与原件

- V15压缩样本SHA-256：`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
- 实际分析模块：`MissionServer`，imagebase `0x400000`，完整输入SHA-256：`b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b`。
- 独立MCP：`http://127.0.0.1:13339/mcp`。本阶段先执行 `uv run --frozen task ida:check -- --port 13339`，实际握手退出0；随后MCP身份原件再次断言上述模块、基址与完整哈希。
- 对照ZoneServer输入SHA-256：`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。复用既有 `rmi-comparison-20261009/comparison-v11/v15-network-registry.json`，不改其原登记、索引或比较快照。
- 新原件：`work/exports/v15-server_ff7e039fe330/mission-rmi-registry-b22-20261009/`。可机读主目录为 `mission-rmi-catalog.json`，对端比较为 `zone-peer-comparison.json`，验证为 `registry-validation.json`；来源与完整性见 `evidence-index.json`、`manifest.json`。

长响应保留最初MCP响应及其 `_meta.ida_mcp.download_url` 指定的同端点完整输出文件；完整文件来自MCP生成的输出资源，不直接读取IDB。没有切换、打开或关闭IDA数据库，没有修改规范库、生产源码或运行服务。

## 实际注册与编号

### Mission表

`CMissionServer::NewInstance@0x4C0F80` 完整23行：分配单例后，原生对象+8/+16/+24的网络表vector三指针均置0。`CMissionServer::Init@0x4D2AA0` 完整7行在 `0x4D2AB8` 调 `InitMissionCommandTable@0x4C1920`，`0x4D2AC8` 将其generator绑定 `CMissionInterface::NetCommandGenerator`。`CGlobalInfo::InitMissionServer@0x46BE70` 完整132行包含 `0x46BFBC` 的实际Init调用；它又由Central资料结束消息的消费者调用，不能把中央资料尚未结束时的进程状态当完整场景启动。

MCP完整导出 `InitMissionCommandTable@0x4C1920` 的13200行Hex-Rays函数。完整函数项目查询覆盖其11773个IDA函数项，发现287个不同 `CNetCommand<CNC_...>::NCID` 写入、287个同名不同factory。每个写入均在追加相应工厂后计算 `(finish-start)/8-1` 并写ushort；294个两表写入窗口全部存在 `sar rax,3` 与 `sub eax,1` 的实际汇编。离线验证同时核对完整C++赋值顺序和实际写入地址，未仅按类名或地址排列猜编号。正常空vector一次初始化的Mission编号为0..286。

`CInterfaceImpl<CMissionInterface>::GenerateNetCommand@0x500C20` 完整24行：读取ushort编号、检查 `< NetCommandTable.size()`，按编号索引工厂虚槽+16，未知编号返回null并记录日志。这里登记的是后端消息族，不是PC客户端RMI，不能拿该编号当Impact客户端线编号。

### Central表

`CCentralClient::Init@0x41AA00` 完整5行，在 `0x41AA08` 调 `InitCentralCommandTable@0x700E10`，`0x41AA0D` 绑定 `CMissionCentralInterface::NetCommandGenerator`。表初始化完整320行、7个工厂；`GenerateNetCommand@0x41AB00` 同样读ushort并按vector索引。

原件确认“对一个初始空generator的登记ordinal为0..6”。由于上述实际创建/调用链尚未闭合，catalog对Central的 `wire_id` 保持null，以 `fresh_generator_wire_id` 记录0..6和精确状态说明。合并器不能将这7条的空值或限定编号误当Impact编号或已经观察到的运行流量。

| fresh ordinal | 登记类 | 工厂VA | 本端角色/转换 | 执行VA |
| ---: | --- | --- | --- | --- |
| 0 | `CNC_MC_ServerLogin` | `0x701B50` | 声明Mission→Central；Convert返回null | 无 |
| 1 | `CNC_MC_ServerLogout` | `0x701BA0` | 声明Mission→Central；Convert返回null | 无 |
| 2 | `CNC_MC_ServerTextCommand` | `0x701BF0` | 声明Mission→Central；Convert返回null | 无 |
| 3 | `CNC_MC_ClientServerReport` | `0x701B20` | Central→Mission，Convert创建CNE | `0x703BC0` |
| 4 | `CNC_MC_ClientLogin` | `0x701FC0` | Central→Mission，Convert创建CNE | `0x703A20` |
| 5 | `CNC_MC_ClientGameData` | `0x703010` | Central→Mission，Convert创建CNE | `0x703140` |
| 6 | `CNC_MC_ClientTextCommand` | `0x702080` | Central→Mission，Convert创建CNE | `0x703DA0` |

这里的“Client”是MissionServer作为Central客户端的角色，不能因此计为玩家客户端接口。

## 方向与消费者边界

Mission表采用共用CNC消息类，本端直接Execute查询确认287项均有执行符号：73项非空、214项仅 `rep retn`。这能确认本端执行器分类；空Execute本身不能证明唯一发送方向，非空Execute也不证明该完整业务已读清或已在当前C#中实现。因此catalog的主方向仍为 `interserver`，另存本端执行类别/地址，**不按类名中的ZoneServer、MonsterServer或Client字符串自动升级方向或业务语义**。

例如 `CNC_ZM_MonsterServerMonsterDieReport` 的factory `0x4E4BD0` 调实际Deserialize并生成带事件对象；本端Execute `0x5BC900` 已在[B21生成器报告](v15-mission-spawn-population-b21-20261009.md)闭合到OneDie。对应 `CNC_ZM_ZoneServerRebornMonster` factory `0x4EB6E0` 同样能解码共用消息，但其Mission本端Execute `0x58F100` 完整4行为空。登记共用解码器不能代替对端实际执行证据，也不能把两端分别登记为两个独立业务。

Central是另一种明确CNC→CNE桥。`IInterface::CreateCommandEvent@0x8757D0`、`CCommandEvent` ctor `0x883810` 和Execute `0x883970` 均完整：后者调用命令虚槽+40进行Convert，并设置接口上下文、PushImmediateEvent。四个Convert完整创建以下实际CNE vptr；本次校正后的独立虚表原件确认 **CNE的IsValid为+32、Execute为+40**：

| 事件 | Convert | CNE vptr | Execute |
| --- | --- | --- | --- |
| ClientGameData | `0x702B70` | `0xB437D0` | `0x703140` |
| ClientLogin | `0x701F40` | `0xB438D0` | `0x703A20` |
| ClientServerReport | `0x702140` | `0xB439F0` | `0x703BC0` |
| ClientTextCommand | `0x7029D0` | `0xB43B10` | `0x703DA0` |

四个Execute完整读取的范围为：ServerReport构造ServerLogin并ComposeOutput；ClientLogin验证返回码，未Go时发 `GetGameData` 文本；ClientGameData接资料块、名字 `over` 时调用 `CGlobalInfo::InitMissionServer`；ClientTextCommand只记录收到的文本日志。后者不是任意服务端文本命令执行器。本轮不导出真实账号、MAC或license值，只保留二进制符号引用。

三个Server侧Convert分别 `0x701480/0x7014E0/0x701530` 返回null；catalog标声明出站角色，并明确不是运行流量观察。ServerLogin、ServerText的实际构造/ComposeOutput由上面完整入站消费者证实；ServerLogout完整生产时机没有在本轮展开。未逐项确认294个payload字段布局，也未根据登记等价声称Zone和Mission的全部Serialize/Deserialize完全等价。

## 合并及业务进度使用

可机读目录保留每项完整样本身份、接口族、ordinal、限定wire编号、factory/登记/NCID全局地址、本端执行分类和Zone peer provenance。287个peer条目在旧Zone记录上附加Mission来源即可；7条Central新增接口单独加入。不能跨模块按VA去重，也不能把CNC→CNE桥的四个CNE再次计为四条线消息。

另发现已链接 `CNC_DBA_ClientPlayerRoomData::Execute`，但两张登记表没有该类。它不计入294，也不根据可搜到的函数符号增加分母。Zone表登记确认百分比可保持既有口径；全服务套件仍应列“尚未枚举完”，未核的其他模块/接口不被本次两个样本去重数覆盖。

### 查询更正与验证

保留一次错误地址窗口 `central-client-login-convert-candidate.json`，实际内容是Deserialize虚thunk，**不用于Convert语义**，后续实际 `0x701F40` 完整窗口替代。早期 `central-event-vtable-bindings.json` 的辅助字段 `possible_vptr/typeinfo` 用了错误的32字节倒推，不用于业务；其中原始slot地址/值仍是实际MCP资料，最终一律以 `central-event-vtable-exact-slots.json` 的+40执行槽为准。空xref/空查询只作查询结果，不作不存在证明。

离线归档断言通过：两表294个NCID完整赋值和汇编索引式一致；294工厂和294类唯一；Mission287项全部有本端Execute，214个空执行器全部单指令返回；与Zone Mission表类名、编号和顺序差异0；Central新增7项；已链接未登记类被排除。此验证不运行全量测试、不启动服务、不证明当前Impact业务或实机验收。
