# Impact .58 SceneData 的实际读取链与活动生成边界（B15）

> 2026-10-09 文档校正：本批未开放Mission或未读外部生成消费者是历史研究边界；后续13339样本已读[Mission场景事件](../../research/v15/v15-mission-scene-events-b21-20261009.md)、[数量/补刷](../../research/v15/v15-mission-spawn-population-b21-20261009.md)，并有[B21本地固定点接入](../scene/scene-generator-business-adaptation-b21-20261009.md)。不重复以Zone空Execute判定无外部业务；Mission旧算法仍非当前Impact协议证据，完整事件投递尚未接入。

本批从实际 GameData 场景虚表入口找到两处新的 EventMap 读取者。它们只提取
Transport 动作的目的地，用于坐标选择和地图资料列表；没有执行生成、注销、
活动条件或定时事件。没有足够新证据改变 S002 的391个初始 actor，或者让
411/432 按阶段切换。BornAreaMap 与 placement `+36/+40` 的运行消费者仍待闭合。

## 样本与范围

- 当前 `game.bin`，Impact / 源神启动 `18.0.1.58`，基址 `0x140000000`。
- 完整 SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- 实际 MCP：`http://127.0.0.1:13336/mcp`。本阶段先执行
  `uv run --frozen task ida:check`，再以 `task ida:read` 读取实际模块、完整哈希和基址；
  `input-identity.json` 中三个断言均通过。后续新 IDA 读取只使用该 MCP。
- 新原始响应与 jobs：
  `work/exports/18.0.1.58_21b311448cd9/scene-event-consumers-b15-20261009/`。
- 资料事实复用 [B13 生成资格](../scene/generator-eligibility-b13-20261009.md) 和
  [B14 场景事件解析](scene-event-consumers-b14-20261009.md)，没有再提取资料或建立运行平行表。
  原规范库来源：`impact_client_18_0_1_58.db`，B14 只读查询前后 SHA 均为
  `9908f98271133d27f19449c094d03af662a6610029b0166e162b80caf4c0e949`。
  S002 为 source193 / `data/scene/S002.ini`，原表 SHA
  `7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40`。

本批不读取 V15、MissionServer、IDA 数据库文件或其他端点，不修改生产、测试、
运行进程或数据库。全部地址是上述当前样本 VA。

## 实际 SceneData 入口（已确认）

`gamedata-scene-getter-adjacent-vtable.json` 读取实际虚表 `0x1415952E8`：

| 实际槽 | 函数 | 完整读取 | 行为 |
| --- | --- | ---: | --- |
| `+1096` | `0x1411DC9E0` | 8行 | 复制输入字符串资料，调用 GameData `+2680` 的 `0x141201220` |
| `+1104` | `0x1411DCA10` | 57行 | 按 map ID 查询 SceneQuery 的缓存 SceneData；空缓存按资源名调用 `0x1411FFE90` |
| 名称入口的实际下游 | `0x141201220` | 117行 | 名称转小写、查名称索引，已有对象直接返回，否则调用同一 scene loader |

`0x1411DCA10` 不是出生执行器。它先查 SceneQuery `+16` 的 map ID 索引；没有该 key
就返回0。已有 key 且对象非空直接返回；对象为空时再查 `+32` 的资源名索引，调用 loader。
上述 `+2680/+16/+32` 是当前原生内部定位，不能复制成服务端字段。

相邻槽不能按位置命名：`+1088→0x1411DBE80` 完整26行使用另一 GameData `+2632`
资料表；`+1112→0x1411C6780` 完整4行跳到 `+2472` 组件。两者排除出 Event/Born 语义。

本批从实际 GameData 全局 `0x141F5F388` 的 data xref 起，每个引用只检查同一函数随后
至多24条指令，匹配虚调用 `+0x450`。返回21个调用窗口、20个不同函数。
窗口保留接收者取全局、读取实际虚表与调用后对象使用，作为定位资料；不据窗口声称
完整调用覆盖。三处已有玩家邻域证据的入口不再全文重导。其余17个不同函数的反编译定位
跟踪 getter 返回变量、直接赋值别名及数组下标，随后只完整读取实际 EventMap/转发消费者。

这个方法补到了 `QWORD[44]` 表示 `+352` 的实际读取；只匹配十进制 `+352` 会漏读。
别名定位保留全部结果，遇到变量复用（如 `0x1406B26F0` 的 `n4`）不视为类型证明。

## EventMap 的两个实际消费者（已确认）

### `0x1403CDFC0`：提取 Transport 目的地坐标

完整356行，原始 `scene-eventmap-query-consumer-complete.json`。
实际输入是一组整数；从第1项开始取得 map ID，调用上述 GameData `+1104` getter。
在确实返回的 SceneData 上：

1. 遍历 `+96` 表中的记录，以记录 `+4` 查 SceneData `+128` 的区域记录。
2. 从前一记录 `+64..+72` 的8字节条目中，找第一项首整数为0的条目，取其第二整数作为 event key；
   没有找到时 key 保持0。此处没有给 `+96` 表的原分节命名。
3. 以该 key 查询 SceneData `QWORD[44]`，即已由 B14 loader 确认的 EventMap `+352`。
4. 遍历 eventRecord `+8..+16` 的 branch 指针，以及 branch `+24..+32` 的动作指针。
5. 只检查 action `+0 == 1`（B14 当前分类器已确认 Transport），再比较 action `+4`
   与输入整数序列的前一个 map ID。
6. 匹配时复制区域记录 `+4/+8` 的两个 float bits；不是调用该 action，也不是读取 Reborn 参数。
7. 一个候选直接选择；多个候选在特定序列位置按到当前坐标的距离选择，否则 `rand()%count`。
   结果作为8字节 XY 内容写入全局链表 `0x14174C7F8`。

可执行 xref 为 `0x1403C699E/0x1403C6D60`，同属已归档的玩家导航入口
`0x1403C63E0`。本批只复用该入口定位，不把旧210行截断反编译当成948行全文。
该新函数内没有求 event 条件、写事件变量、实例化 actor、注销 actor 或设定调度截止时间。

### `0x140CDA950`：生成地图资料列表项

完整341行，原始 `scene-data-forward-ui-a-complete.json`。
SceneData 由实际 `0x140CDAED0/0x140CDBC50` 转发：两包装函数均完整50行，清理
四组既有88字节条目，随后传同一个 getter 结果到三处构建函数，再调用列表刷新函数。

`0x140CDA950` 再次沿 `SceneData[12]→[16]→[44]` 查询同一 event，并遍历其动作：
只处理 `opcode1/Transport` 且动作 `+64 != 54` 的记录；目的 map 参数为0时取玩家当前资料值。
它查地图定义/字符串，构建文字和区域 XY，在接收对象 `+320..+336` 的 vector 中追加
88字节条目，条目标志设置 `0x10000000000`。这里没有执行 Transport。

其余两个完整转发消费者分别为：

| 函数 | 完整行数 | 确认用途/限制 |
| --- | ---: | --- |
| `0x140CDB630` | 302 | 读 SceneData biology map `+240`、生物定义及任务/服务资料，构建88字节列表项 |
| `0x140CDAFC0` | 322 | 读同一 biology map，构建带 `L%02d` 名称和布置 XY 的88字节列表项 |
| `0x140CD97E0` | 419 | 前者调用的列表分类 helper；读当前生物文本脚本、Service/ReviveArea 文本与任务状态，写新列表条目标志 |

`0x140CD97E0` 的 source placement 输入是第3参数；该函数读取其 `+4` 的生物 key。
写入的 `+40` 属于第2参数的新列表条目标志，不能误作 source placement `+40` 事件触发字段。
文本中出现 `ReviveArea` 也不能当作 BornAreaMap 执行证据。

## BornAreaMap 与 placement 事件字段仍缺运行闭合

B14 已确认 sceneData `+80/+0x50` 保存 born_area，placement `+36/+40` 保存 biology
原列10/11。上述 getter 结果定位里出现的 SceneData `+128/+0x80` 是另一个区域表，
不能误认为十进制80；`0x1403C93A0` 完整38行实际遍历 SceneData `+96`，按记录 `+12`
匹配传入短整数，亦不是 BornAreaMap getter。

本次精确链未得到：

- 把 bornRecord `+8` 传入 event_area 索引、选择出生 XY、或消费 born 原列2资格的函数。
- 读取 source placement `+36/+40` 并注册/触发 scene event 的函数。
- 对 RebornMonster `(placementKey,5/6,7/8)` 的执行 switch，或 TriggerEvent 延迟180的时间单位。
- If_Monster/If_RebornMonster 的计数容器、变量作用域、初次触发及取消规则。

这是当前有限链的边界；不声称整个客户端不存在这些消费者。也不继续重复 B14 的
SceneQuery/玩家邻域位移扫描，或跨 Mission 的空 Execute 查找。

## 对活动 NPC 和本地生成的影响

S002 原列14=1 的411/source_row1090与432/source_row1111仍是初始 Basic 候选；
其原列11分别为885/895。反向阶段动作881/882与891/892、MonsterAction后续180，
来源与 tuple 继续使用 B13/B14 的规范库证据。新找到的两个 EventMap 消费者只读取
Transport，不能把这些行升级为“有已知关闭时机”，也不能因关联宏而永久禁生。

安全接入范围仍为中性资料模块：按原 source/client key 解析分支数和 AST，保存原 opcode、
参数、未知项、重复 key 与来源；未支持执行分支保留诊断。它不改变 actor 数量或可见性。

下一步最小所需运行证据仍是：placement 事件字段触发入口；Reborn 参数 switch 及真正
注册/注销/调度调用；计数/变量作用域；TriggerEvent 时间与取消规则；BornArea key/区域/XY
生产者。当前只读客户端这批没有提供这些契约。MissionServer 端点尚未提供时，不猜端口
或伪造事件枚举；本地继续保持现有初始资格与静态 NPC 策略。

## 完整性与排除项

新目录共20个 MCP 响应：13个完整反编译响应（其中两个相邻资料槽明确排除），
1个身份响应及6个定位/xref响应。13份全文均实际阅读。
所有用于语义的全文 `offset=0` 且 `len(lines)=total`，覆盖记录与每份 SHA 见
`evidence-index.json`。MCP全文本身完整与终端单次输出预算截断分别记录。

第一版 `actual-scene-getter-consumer-offset-locators.json` 的生成器把 Python字符串的
`\b` 转成退格，结果空窗口，明确不用于未找到/语义结论；保存原响应并用独立v2修正。
本批的定位摘要也不用于声明全部客户端消费者覆盖。复用 B14 的资料/loader字段证明，
未修改旧原始响应、字典或 RMI 注解。
