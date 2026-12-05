# 当前模型动作与命中时间资料接口

> 2026-10-09 文档校正：本页静态资源与动态默认动作家族的缺口仍按原证据保留；后续[B18显式动作](../combat/ordinary-explicit-actions-b18-20261009.md)、[B18自动攻击](automatic-ordinary-combat-adaptation-b18-20261009.md)及[B26玩家动作回退](../../research/v15/v15-player-kfm-fallback-b26-20261009.md)已另有可用动作子集。不能因动态默认家族未闭合而否定所有显式动作，也不能把显式1020/1120等支持推广为全部动态家族已证明。库文件SHA限定本批补库快照。

日期：2026-10-09，B13/I09。当前读取链与规范库资料已确认；服务端攻击间隔和切片时序采用明确的V15候选。

## 样本与现有资料

Impact `game.bin` 18.0.1.58，base `0x140000000`，完整SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
资源索引SHA-256：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
开始分析前规定的13336 MCP预检通过，`input-identity.json`实际断言模块、基址与完整输入哈希。
原始查询只使用`task ida:read`，保持原IDA数据库打开且原位。

先查现有SQLite的来源、分节和字段字典。规范库已包含以下两份资料，因此没有重新提取KFM、
没有创建平行运行JSON/CSV，也没有改写原始资源或数据库。

| 来源 | 库内布局及范围 | 完整SHA-256 / resource hash |
| --- | --- | --- |
| `Motion.ini`，source 6 | ini/19列；INFO 2、KEY_INFO 29665、KEY_Table 100072，合计129739行；INFO Version=106 | `48de5bfde506e2d8e71bad588ac36e6fbd9f8218ffb5c96cf437ad778ea8fd2f` / `60288b9683de7baf` |
| `BiologyList.ini`，source 2 | ini/27列；INFO 1、Table 6073；INFO Version=104 | `397ef94ba4fd6f07bffd351fc9a379ebeca77403ac2deced659c831f18cc8ed3` / `02ef53ebe94a6dba` |

分节的`DBnn`是原始行键，可以跨分节重复，不能作为模型ID、动作ID或SQLite行ID。
库内第1字段保存`DBnn`，后面的原INI value才是模型/动作/时间输入；字段字典仍保留原序号。
首次按KFM/model词筛来源仅找到BoundInfo，随后沿当前生产者确认Motion已在库内；首次筛选不作为资源缺失证明。

## 当前实际调用链

新原件在`work/exports/18.0.1.58_21b311448cd9/model-combat-resources-b13-20261009/`。
关键函数均保存完整反编译结果，语义分析重点是下列生产和消费窗口；动画额外表现字段未因此全部命名。

| 当前VA | 已读职责 |
| --- | --- |
| `0x1411F1290` | 复用B11完整65行；在`0x1411F134C..135F`绑定`0x1411F2ED0`并读当前`Motion.ini` |
| `0x1411F2ED0` | 完整572行已保存；KEY_INFO为模型建立动作索引、读动作和声明数量；KEY_Table分配数组，写float时间与文本 |
| `0x140850560` | 完整96行；按原模型字符串查全局registry `+88`的text-key cache，未命中返回0 |
| `0x140EC37F0` | 完整310行；当前动画资源可用后，经NiKFMTool路径getter及splitpath取得文件基名，再调用text-key绑定 |
| `0x140044710` / `0x1400D6920` / `0x14020E9F4` | 当前路径getter36行、splitpath wrapper6行和CRT wrapper4行；输出filename缓冲区传入绑定 |
| `0x140EC4D60` | 完整267行；ASCII小写→cache查询→按动作ID关联实际Ni序列；非start/end key注册当前回调 |
| `0x140238E00` | 完整23行，仅ASCII A..Z转小写；没有Unicode/数值键归一化 |
| `0x1411F1490` | 完整327行；原BiologyList value第1项数字身份，n前缀另加1000000；第2项KFM文件存record+32 |

NiKFMTool返回实际资源路径，当前cache使用其文件基名。服务端用已选定picture的BiologyList KFM文件基名关联Motion，
是明确的资料关联候选；未把Motion缓存当作完整KFM动画注册表，也没有从中证明模型一定能播放该动作。
S002选中模型的KFM/NIF基名与Motion关联已独立复核；后续若遇到KFM内部链接到不同基名的模型，需要补实际链接消费者。

| 分节 | SQLite原字段 | 当前消费 |
| --- | --- | --- |
| KEY_INFO | 2 / 3 / 4 / 5 | 原模型key / int动作ID / 声明key数量 / 动画名原文 |
| KEY_Table | 2 / 3 / 4 / 5 | 原模型key / int动作ID / float模型时间 / key文本 |
| BiologyList Table | 2 / 3 | 原m/n picture键 / KFM文件原文 |

KEY_INFO模型key没有被loader小写；actor查询输入才ASCII小写，Catalog保持这个方向。
KEY_Table槽16字节：时间在+0、文本指针在+8。当前hit/hit_l/hit_r/fhit的实际回调与Ni客户端deadline已在
[普通攻击表现](../combat/melee-action-presentation-20261009.md)闭合；客户端模型时间不自动提交服务端HP。

本批MCP读取当前`0x14172CF00..CF1F`实际字节，结合B12 `0x140517FB0`：
两组默认动作数组分别为`1020,1020,1120,1020`与`1220,1220,1320,1220`，按`rand() & 3`取槽。
这是当前样本的动作依据；manager byte304 mask0x10的完整业务设置仍未映射，本地保留两组资料，不推定动作家族。

## C#接入与实际范围

`ClientResourceCatalog.GetSection`复用同一个只读、客户端与索引hash校验入口。
`ClientMotionCatalog`按原模型/动作建立查询索引，严格校验当前版本、声明数量、有限非负float时间和原行身份。
`GetBiology`只使用已经选好的picture，保留m/n百万位命名空间；重复或数值别名拒绝。
`SceneBiologyDefinition`给type5保留选定KFM来源及当前两组默认家族中存在的timeline；普通NPC/物件不因此获得AI。
资料缺失仅产生独立Motion诊断，不删除出生、HP、等级、移动或既有战斗输入。

独立规范库复核：Basic 53处type5、22生物定义、14 picture、8 model key。
53处均找到当前BiologyList模型；1020与1120各47处有合法cache声明，44处各有已知hit和end。
`m316`的352/353/354各有start/end却没有支持的hit；`n419`的361/363/365/367/369/371没有这些默认家族timeline。
1220/1320对这53处均缺，不能把1020当作另一家族的回退。

当前原数组可以在end行后附较早的表现key。例如兔子`m035/1020`的hit=0.439733、end=1.133331，
其后bow=0.423866。Catalog保留原序；候选切片只验证选中的hit时序与end范围，不能因无关表现key逆序拒绝合法hit。
等时hit保留两条原记录；当前Ni事件按deadline排序。V15后续cut的非正delta会结束事件，
允许当前等时cuts是单独标明的本地候选扩展，不宣称旧端原样支持。

本地`CandidateOrdinaryAttackTiming`只计算不可变候选结果，尚未接入共享时钟、发包或扣血。
当前float秒→V15整数0.1秒单位采用显式截断策略，随后按旧budget缩放；精度变化需实机调整。
普通兔子的raw35、Recover20、level3在空效果候选下得到31个tenths，即3.1秒；
当前hit0.439733按该候选变为0.4秒。公式顺序、signed低16位、未知高等级参数和拒绝边界见
[最小适配方案](../combat/ordinary-combat-adaptation-plan-20261009.md)。

## 验证与剩余工作

新增Catalog回归覆盖分节重复键、原行与hash来源、等时key、缺失/错版本、数量不符、NaN/Infinity、数值picture别名与只读身份校验。
候选计时回归覆盖float32计算顺序、lroundf中点、恢复上限、signed窄化、模型切片、尾部bow和等时cuts。
规范库审计继续保持391实体、68暂缓、338静态和42候选AI；详细本轮检查见
[B13接入记录](scene-ordinary-attack-inputs-adaptation-20261009.md)。

下一步仍需当前玩家Defence/Dodge输入、普通结果缓存生产、实际模型动作资格及共享事件事务提交。
本批没有以面板字段数值猜业务标签，没有给缺失hit填默认时间，没有把独立计算器称为已能自动攻击。
