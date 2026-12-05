# 当前客户端背击消费者续查：bit45与1.5的排除证据

本批按用户“IDA已恢复”指令重新预检并继续当前Impact分析。**未找到可确认的bit45强制背击裁定消费者，也未找到当前背击伤害乘1.5的计算生产者。** 新证据读清了数处误命中，尤其确认数字表现链中的真实`×1.5`作用于显示缩放基值，不是伤害值。原生`0x400`、文本167及颜色优先级的已确认结论全部保留。

只修改研究和当前文档，不改服务端源码、候选算法、封包出口、静态库或运行服务；没有编译或执行功能测试。测试留到用户安排的集中阶段。

## 样本、连接与停止位置

- 开始执行`uv run --frozen task ida:check`成功；随后同一端点`http://192.168.1.9:13336/mcp`的`identity.json`确认模块`game.bin`、image base `0x140000000`、完整输入SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。本文地址均为该样本VA，RVA减去image base。
- 原始查询和只读摘要位于`work/exports/dual-blade-back-consumers-20261016/`，不移动或直接读取IDA数据库；只使用该端点MCP。
- 本批确实恢复并成功执行了多批查询，包括上一批未执行的误命中上下文；最后成功的`render-scale.json`查询耗时约0.241秒。
- 最后一批`number-style-link-job.json`再次在**TCP连接阶段超时10.00秒**，未进入MCP握手，未执行其中的py_eval。失败保存在`number-style-link.log`；`number-style-link.json`不存在，不算成功证据。已通知用户并停止所有依赖IDA的后续操作，未切端点、UI或直接读IDB绕过。
- [上批报告](dual-blade-back-client-boundaries-20261016.md)及其`falsehit-context.log`保留原历史失败。本次恢复不回填旧失败为成功；新的成功输出使用独立目录和文件名。

## 当前结论边界

| 项目 | 状态 | 本批增量 |
| --- | --- | --- |
| S8941 flags `0x400`、Field57=1门、文本167“背击！” | 已确认静态原生表现路径，沿用上批 | 未降级、未重定义；普通数字橙色，暴击数字黄色优先 |
| C_Spell原31 bit45 → 强制背击 | 候选 | 补查实际flags读取、位测试及近邻标量流；未闭合到背击裁定 |
| 背击伤害`×1.5`并截断 | 仍仅有V15候选证据 | 当前结果消费链及本批常量消费者不足以确认当前生产算法 |
| `sub_140620000`中的bit45立即数 | 已排除为本条技能消费者 | 来自配置单例、组装客户端设置，写`client.ini` |
| `sub_140539F20`中的`+1.5` | 已排除为背击倍率 | EquipmentWnd面板暴击属性/点数换算的等级平方回退项 |
| `sub_14136E400`中的`×1.5` | 已确认是数字表现构造中的显示缩放操作 | 输入为浮点1.0或其按场景缩放除法的结果；待显示整数从另一字段传入字形构造 |

没有消费者命中不等于全客户端不存在；也不能据此断言其必在服务端。当前证据只允许保留候选，不把显示位的确认升级为算法确认。

## bit45：从原字段读取追实际位测试

当前C_Spell原31的64位值进入对象+368（`0x170`）；原字段装载链与十条bit45资料关联沿用上批报告。原31整列`skill_flags_raw/confirmed`不表示各个位业务均已确认。

本批在`0x140300000..0x141350000`窗口检索+368..+375的直接测试，并补取QWORD+368标量读取及附近位运算。窗口中846条所选标量读取候选并非846个技能消费者，大量为容器容量、其它对象或布局相同的字段；逐处先认定来源，不能仅凭偏移重合给对象命名。

本批可定位的当前技能flags读点包括：

| 位置 | 实际操作 | 与bit45的关系 |
| --- | --- | --- |
| `140438254 → 140438262` | 原flags入RCX，`bt rcx,22h` | bit34，不是bit45 |
| `1404D8592 → 1404D8599`，`sub_1404D8380` | 原flags入RAX，`shr rax,29h`，取最低位写动作状态+508 | bit41，不是bit45；不额外臆测bit41业务名 |
| `1403DC02A` | mask `0x800000000` | bit35 |
| `14043609F`、`1404D5D5D`、`1404D87F8`等 | mask `0x1000000000` | bit36 |
| `1404747A9` | mask `0x801400000000` | bit34/36/47组合 |
| `14052C1E4`、`14052C421`，以及`1405C7D47`、`1405D0BEC`附近 | mask `0x800400000000`，部分后接`bt ...,24h` | bit34/47及bit36 |
| `14052F36E`、`14052F39A`、loader `1411EE86B` | bit34或bit47 mask | 不含bit45 |
| `1405CD7B0`、`140943866`、`140559BDB`、`140C94F9E` | mask `0x2000000000` | bit37 |

这批只确认上述取位或掩码的实际位数，不为其它位新建语义命名。bit45完整mask应为`0x200000000000`，不能把bit37的`0x2000000000`当作它。

两个额外误命中已读清：

- `sub_140620000`从`sub_1403023E0`取得配置单例，按设置字节组装flags后写`client.ini`。该getter创建0x6D0配置对象；没有C_Spell+368来源，不能作为强制背击消费者。
- `sub_140443BF0`内`140444545`附近的`shr 44`用于住房处理的压缩XYZ坐标，伴随`HouseControl`、`changehouse failed`，不能把同样的+368访问当作技能flags。

范围限制：近邻标量检查只追最多八条后续指令，遇调用或寄存器覆盖停止，不是跨分支/别名/函数的完整污点分析；全宽初始枚举曾截断，后续有界补取也不能替代全程序证明。恢复后仍需继续尚未闭合的间接/复制后消费者，不能把这批阴性结果写成“bit45无用”或“强制背击已确认”。

## 1.5：真实消费者与伤害值分开

### 数字表现中的乘法已定位到参数来源

常量`float 1.5 @ 0x1414B4628`共有101条IDA数据引用，其中直接`mulss`六处。最容易与战斗结果混淆的是数字表现对象的`sub_14136E400`：

```text
14136E47C  movss xmm2, [141445850]  ; 本批读取原字节0000803f，即1.0f
14136E484  test  r12b, r12b
14136E487  jz    14136E491
14136E489  divss xmm2, [rdi+8Ch]    ; 以附着对象的缩放作调整
14136E491  mov   eax, [rbp+4]       ; 数字样式
14136E494  cmp   eax, 1
14136E497  je    14136E49E
14136E499  cmp   eax, 8
14136E49C  jne   14136E4A6
14136E49E  mulss xmm2, [1414B4628]  ; 只把上述显示基值乘1.5
14136E4A6  mov   rdx, rbp
14136E4A9  mov   rcx, rbx
14136E4AC  call  sub_141373890
```

`sub_141373890`入口`movaps xmm6,xmm2`保留该浮点第三参数；成功反编译确认其用于图形对象+140的`fabs(a3)`。同函数从描述对象`a2+8`单独取得待显示整数，连同`a2+16`颜色交给`sub_1413760E0`。后者对该整数`itoa_s`/M单位格式化，再构造各数字纹理坐标与四边形，选择`algorism*.dds`；这条整数链没有接收前述`×1.5`结果。

因此这里可确认**乘的是显示缩放参数，而非服务器给定的伤害整数**。不要因反编译器在外层原型漏掉XMM2参数、或伪代码调用少参数而忽略实际乘法；本批以汇编和被调函数参数交叉核对，没有修改IDA类型或数据库。

上批已完整读出的`sub_1404DD490`在非负且flags含`0x102`时选择数字样式1或8；普通命中分支为样式0，`0x400`只覆盖该分支颜色。故此1.5所在分支与暴击数字样式相符，不能当作背击伤害倍率。`sub_141373890`另在样式1/8/9给图形对象+140写1.5，也属于该图形构造。**未完成的最后查询原拟补齐具体虚表绑定及上游调用核对，不能把缺失输出当作额外完成的调用链证据。** 已成功读取的参数来源和整数去向足以排除该乘法是伤害整数计算，但本批不宣称穷尽所有显示派发。

### 面板换算和其它常量命中

`sub_140539F20`的当前调用者是EquipmentWnd `sub_140C7FE00` case10。它读取C_Level原5（`base_critical_raw`，native+24）和原66（`stat_point_rating_demand_divisor_raw`，short+338），结合角色点数与C_Parameter原始key2的0.25。其等级需求项为：

```text
divisor > 0 ? (level² + 30) / divisor : level² * 0.05 + 1.5
```

这是面板暴击属性点数换算，1.5为加法回退常量。现有[属性点记录](../../implementation/character/player-stat-points-current-20261011.md)和[等级成长记录](../../implementation/character/character-level-growth-current-20261010.md)已确认该字段，本批没有重复迁移或另起字段别名。

其余五处直接`mulss [1414B4628]`分别位于`1405E3137`的三次插值多项式、`140661FE3`及`140AE2A96`的向量/模型几何、`1406A46C8`和`1406A4E6D`的矩形缩放计算，未建立与背击裁定的连接。double 1.5常量`14145B688`的两条引用位于`atanf`，也不是背击算法。20条先加载float常量的引用及其它加法/比较命中没有全做跨函数数据流证明，不能据此宣称全客户端不存在其它倍率计算。

### 规范资料与原始值

先读取当前规范库`work/runtime/sqlite/impact_client_18_0_1_58.db`的来源、布局、字段字典和payload，按原始client_key核对；连接为只读。`static-sources.json`复算payload与登记SHA一致：

| source | 文件 | SHA-256 |
| --- | --- | --- |
| 75 | C_Level.ini | `ff8edeff82850b386908d8ae7736b855a2728522c449d3739e0db806aaf6f0a5` |
| 85 | C_Parameter.ini | `d9dbcb6ee6a39fc888d191c113b9da02a8942288fa6af455abf2ef84ef8fd831` |
| 107 | C_Spell.ini | `aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04` |

## 保留原生飘字与候选实现边界

沿用[上批静态显示链和同版官服安全摘要](dual-blade-back-client-boundaries-20261016.md)：S8941 `0x400`、Field57=1及其它来源/目标门取文本167“背击！”，写actor+688/+720，再由`1404D5D00`或`1404D6350`的`_hit/_hit1`路径消费；普通命中数字橙色，暴击黄色优先。仍未做当前实机画面或时序验收。

`140438860 → 140476050 → 14052C260 → 1404D7830 → 1404E1DD0/1404DD490`消费服务端已有数值，不能反推数值生产公式。V15的独立样本`qword_1121A00=1.5`、`cvttsd2si`以及强制位bit54，仅沿用[候选实现记录](../../implementation/combat/dual-blade-linked-back-stack-20261016.md)，本批未查询V15。V15内部`0x20000000`、当前定义bit45和当前结果`0x400`继续严格分开。

候选源码`CandidateBackAttack`及公共调用链保持不变；当前服务端结果出口仍未发送背击0x400。本批不按技能ID加成功例外，不把未证的bit45直接接原生表现，不修改倍率或当前运行服务。

## 原始输出与交付检查

本批成功原始输出可按问题定位：

- 身份：`identity.json`。
- 设置/面板误命中：`mask-context.json`、`formula-full.json`、`spell-lookup-formula-xrefs.json`、`formula-caller-and-skill-tests.json`。
- 位测试：`spell-flag-tests.json`、`flag-mask-context-0.json`、`flag-mask-context-1.json`、`flag-gameplay-loads.json`、`flag-load-consumers.json`、`flag-value-bit-use.json`、`indirect-field-access.json`。
- 常量和真实显示消费者：`factor-multiply-census.json`、`factor-loads.json`、`multiply-consumers-0.json`、`factor-accessor-and-arguments.json`、`render-arguments.json`、`render-scale.json`。
- 连接失败：`number-style-link.log`；对应成功JSON缺失。最后查询不列入已完成分析。

当前正文修改前完整快照保存在`docs/history/snapshots/20261016-dual-blade-back-consumers/`，原路径与SHA清单为本批`docs-before-manifest.json`。只做本批文档格式、链接、快照哈希及差异检查；没有生产源码变动，不触发构建、server:reuse检查、数据库升级、测试或服务操作。

集中测试继续保留：强制位与自然方位分别验证、候选1.5及截断受控取证、普通/暴击背击颜色与文字、首段/后续Field57、多段动画消费和来源/目标门。全部待集中执行。IDA恢复后必须先重新预检并核对实际样本，再继续未完成的间接消费者和最后派发绑定查询。
