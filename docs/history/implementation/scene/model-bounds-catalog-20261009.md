# 当前 Impact 模型边界资料接口

日期：2026-10-09。已确认的是当前原始键、读取顺序、字段布局以及模型 getter 来源；将第 8 列用于服务端 Hunt 攻击范围仍按 V15 业务候选记录。

B12补充当前消费者：实际普通目标动作 `1404EBA60→1403C1950` 的二维距离检查
调用目标virtual200，按已绑定的biology vptr取得模型+52，扣除这个尺寸；
原列39为0时另扣自身virtual200。由此新增模型尺寸参与**当前客户端目标距离**的直接证据，
不是服务端Hunt公式或官服接受规则的证明。实际构造器、虚槽、汇编和条件边界见
[当前目标距离](../combat/ordinary-skill-target-distance-20261009.md)。

## 样本与只读资料来源

当前 Impact `game.bin` SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；资源索引 SHA-256：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。本轮复核同样本 MCP 原始导出，不重新提取资源或改写规范库。

规范库 `work/runtime/sqlite/impact_client_18_0_1_58.db` 已有 source 3 `BoundInfo.ini`，虚拟路径 `data/db/BoundInfo.ini`，`ini` / 9 列 / 6554 行，资源 hash `b503a8798e5bef29`，原文件 SHA-256 `de22c2a1e9cab8e05c2b8b5673e92a2995e6d31ee0447ac6abbc7b68e2088a20`。真实原键在 `ClientResourceRow.ClientKey` / `Fields[0]`；这些平面 CSV 行的 `entry_key` 与 `client_id` 为 NULL，不使用 SQLite 自增 ID 查询模型。

只读整表复核：`m` 5315、`n` 704、`r` 535；全部行宽为 9，七个数值均有限，第 8 列均非负，未发现不支持的原键、零模型 ID 或归一化键重复。审计结果保存在同样本 `ai-runtime-parameters-20261009/current-boundinfo-canonical-catalog-audit.json`。这些统计是诊断证据，运行时只查询现有规范库。

## 当前读取链与序号纠正

原始证据位于 `work/exports/18.0.1.58_21b311448cd9/ai-runtime-parameters-20261009/`。已实际读取以下完整窗口：

| 原始文件 | 当前地址 | 完整范围 |
| --- | --- | --- |
| `current-boundinfo-loader.json` | `0x1411F1290` | 65 行；`0x1411F137A` 读真实 BoundInfo.ini |
| `current-boundinfo-file-dispatch.json` | `0x141211AF0` | 201 行 |
| `current-boundinfo-token-advance.json` | `0x141211E70` | 46 行 |
| `current-boundinfo-model-lookup.json` | `0x1411F1C20` | 144 行 |
| `current-model-bounds-actor-bind.json` | `0x1403ED8E0` | 141 行 |
| `current-model-radius-getter.json` | `0x1403EC3A0` | 10 行 |

dispatcher 在 `0x141211E1E` 预读原第 2 列模型文件，随后 `0x141211E26` 调用模型 callback。因此 callback 首次推进 token 取得第 3 列，不能把七个 float 起算为第 2 列。

| 原始列 | 内容 / 当前 record 偏移 | 写入地址 |
| --- | --- | --- |
| 1 | 模型原键 | callback 判断首字节 |
| 2 | 模型文件 | dispatcher `0x141211E1E` |
| 3 | float +0 | `0x1411F1D88` |
| 4 | float +4 | `0x1411F1DB3` |
| 5 | float +8 | `0x1411F1DE2` |
| 6 | float +12 | `0x1411F1E12` |
| 7 | float +16 | `0x1411F1E38` |
| 8 | float +20 | `0x1411F1E5E` |
| 9 | float +24 | `0x1411F1E86` |

callback 只比较 ASCII 小写 `m` / `n` / `r`，未见转小写。`m` 与 `n` 使用数字后缀，`n` 加 1,000,000，进入共享 biology 模型树；`r` 进入独立树。原拼写的前导零需保留，而数字模型别名发生碰撞时不能静默选一条。

actor-bind 在 `0x1403ED944` 读 record+20，在 `0x1403ED94F` 写 actor.model+52。当前 getter `0x1403EC3A0` 返回 model+52，无模型时返回 1.0；`current-model-radius-vslots.json` 确认 biology 虚表 `0x1414C7AE8` 的 +200 槽指向该 getter。当前槽偏移与 V15 不同，不能复制旧偏移。

## 业务候选与接口

V15 ZoneServer SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` 的 `GetAllMonsterSize@0x87F990` 从 BoundInfo 原第 8 列读取模型尺寸；`GetSize@0x94ABB0` 以及 Hunt 范围使用双方尺寸的算法已在 [Hunt/Return 还原记录](../../research/v15/v15-hunt-return-runtime-reconstruction-20261009.md) 记录。该业务用途可以基于当前已确认第 8 列映射接入候选逻辑，但当前 getter 的完整战斗调用链尚未声称已确认。模型 scale 也未额外乘入该值。

新增 `ClientModelBoundsCatalog` 在构造时通过现有 `ClientResourceCatalog` 建立内存查询索引，保留规范库只读身份校验。`Get(uint pictureId)` 要求调用方提供本 actor 已选定的非零 picture ID，只查 `m/n`；`GetByClientKey(string)` 按原拼写查询，`r` 只返回 `ModelBoundsKind.Ride` 参考记录。`CandidateModelBoundsDefinition` 保留七个 native float、候选尺寸、原字段、行号及来源 hash。无资料、重复、源 hash 不符、布局不符、非法键、非有限 float、负尺寸分别返回诊断，不虚构尺寸 0。

代码对原键采取严格 ASCII 十进制 int32 后缀校验，拒绝符号、空白及溢出；这是资料防御校验，未声称完全模拟原生数字 parser 对损坏输入的容忍行为。源文件可选择 SHA-256 pin；默认由现有资源 catalog 校验客户端与资源索引身份，同时保留源 hash。

独立合成资料回归覆盖原键 / 数字命名空间、`r` 分离、原列顺序、前导零、SQLite ID 隔离、重复、缺项、非有限 / 负尺寸、布局和 hash、数据库只读。3 个新源码 / 测试文件已单独 `dotnet format --no-restore` 通过；测试注册与统一构建由 root 集成执行，本记录不先声明其测试通过。
