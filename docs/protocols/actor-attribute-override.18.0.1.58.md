# Actor 属性覆写通知：Impact 18.0.1.58

适用Impact `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`。正文偏移不含消息ID；多字节数值按已核codec解释，未知字段/枚举不扩大命名。

本页维护当前线格式和消费者边界。实现职责与成功范围见[模块说明](../modules/combat.md)，运行、测试和实机分别见[模块状态](../project/status.md)。新IDA查询使用[当前LAN端点](../project/ida-mcp-endpoints.md)，历史端点/样本不回填。

## 样本与来源

当前 `game.bin`，基址 `0x140000000`，完整SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
原证据查询先执行 `uv run --frozen task ida:check`，查询均经 `历史MCP端点127.0.0.1:13336`，
各py_eval再次校验模块名和完整输入SHA。下列均为该样本VA，RVA为VA减基址。

当前资源依据是规范库 `work/runtime/sqlite/impact_client_18_0_1_58.db` 的 `data_enchant`，
C_Enchant V.3/63列、SHA `a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4`。
只读审核保存source_tables完整来源、macro字段字典及8条相关完整行；未另建运行资料来源。

## 身份、reader与固定线格式：已确认

- Zone ordinal959、S2C、原始登记 `0x8EA5` /36517；完整空表登记模拟的既有当前表也为36517。
- `0x1411587F5` 调用登记器 `0x14114B7A0`，`0x1411587FF` 写回 `word_141F5F178`。
- ID getter `0x14114B088`；factory `0x1410F4DD0`；reader虚表 `0x141588870+16`。
- reader thunk `0x14112A4A0 → 0x14112A4B0`：依次U32、WORD，无剩余字段。
- dispatch `0x141177510` 使用 **secondary桥** `*((QWORD*)&xmmword_141F5DFF0+1)` 的+1072槽。
- 对应虚表地址点 `0x1414C5CF0+1072 = 0x1414C6120`，指向 `0x14042A820`。

| Body偏移 | 类型 | 消息对象偏移 | 用途 |
| --- | --- | --- | --- |
| 0 | u32le | +32 | 已建立actor ID，保留完整u32 |
| 4 | u16le | +36 | 原始属性覆写值 |

body6字节，含u16消息ID共8字节。没有duration、stack、buff来源键或可选byte。
reader没有在此处限制WORD范围；本地codec只开放当前已资格的0..6与FFFF。

**排除相同槽位的另一消息：**`0x141174180` 也使用+1072，但使用primary桥。
其消息S1444、factory `0x1410E6420` 的reader `0x14108F488` 调用字符串reader，
不能将它当作actor+WORD通知。不同桥的相同虚槽不证明消息业务相同。
初次检索只找call未命中；补读包含尾调用jmp的汇编后才定位两条独立路径。
`control2164-current-message-readers.json` 中 `0x14111CCE0/0x141126B70` 实际是析构器，
不作为reader依据；完整body以factory的reader子虚表和上述最终reader为准。

## 当前字段消费：已确认

`0x14042A820` 按actor ID查询现有对象，取得其data，写
`data WORD+848 = message WORD+36`。对象不存在时不创建实体。
当data虚方法返回类型低三位为7时，另外调用 `0x1403581D0` 刷新属性相关呈现。
该函数优先取覆写值，FFFF时回退角色属性记录；具体角色各属性记录的完整提供器不随本批完成。

普通biology选择函数 `0x14045DB40`：

```text
if data.word848 != FFFF: return data.word848
if data.ptr936 != null: return alternateTemplate.word460
if data.ptr928 != null: return biologyTemplate.word292
return 0
```

构造器 `0x1403E8E80` 将word848初始化为FFFF。FFFF表示取消运行时覆写、重新使用模板分支，
不能发送0代替恢复；0是明确物理属性。当前0..6选择域沿用既有
`CurrentBiologyAttributeSelection` 的同版消费者依据。
该客户端证据只证明字段同步与选择，不证明官服服务端的重叠效果顺序、撤销算法或伤害公式内部实现。

## 2164资料映射与待补业务

当前63列资源中，四个macro槽检索2164恰有8行：

| 原始client_id | 资料名称 | macro2164 p1 |
| --- | --- | --- |
| 120683 | 沉睡 | 4 |
| 130321 | 測試用目標改物理 | 0 |
| 130322 | 測試用目標改風 | 1 |
| 130323 | 測試用目標改火 | 2 |
| 130324 | 測試用目標改雷 | 3 |
| 130325 | 測試用目標改冰 | 4 |
| 130326 | 測試用目標改光 | 5 |
| 130327 | 測試用目標改闇 | 6 |

8行均为slot1，p2..6空。七条独立测试定义支持2164是**目标属性变更候选**，
不能只根据120683名称把它接为Sleep或Freeze。120683另外有2055(1,1,1,0,0,1)和1823删除marker，
其禁止行动与属性变更须分别处理。资源测试标签不是官服实际执行抓包，也不直接证明宏的Start/Once阶段。

V15独立13338 MCP、本批规定check及完整SHA
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` 校验通过。
V15命名筛查未取得2164的直接旧端实现，不能据相似类名命名；本项目后续已接本地候选编译/执行及S36517发布，仍需准确属性槽归属、稳定基线与完整图资格。
不能将V15的独立CEC_Sleep、ItemConvertAttackAttr或TransformAttrBase直接映射到2164。

当前官服宏执行阶段/资格、重叠顺序仍待实机验证。下述本地候选已接入运行时、伤害适配及S36517发布，
但必须显式提供属性槽归属和稳定基线；未提供准确资格的效果图仍拒绝；120683的完整AntiStun子链按模块记录保留未闭合范围。
编码或候选执行通过不等于正式角色的整个效果图已接入。

## 原件与输出范围

当前原件在 `work/exports/18.0.1.58_21b311448cd9/skill-general-20261009/`：

- `control2164-current-canonical-audit-qualified.json`：当前规范来源、字段字典和完整8行。
- `control2164-current-attribute-override.json`：完整22行getter；385行初始化函数仅首180行。
- `control2164-current-override-setter.json`：完整28行setter及构造器/初始化相关局部窗口。
- `control2164-current-override-route.json`：完整113行类型7刷新；299行视觉函数仅首130行。
- `control2164-current-secondary-call.json`：包括尾调用的两条+1072桥包装器完整内容。
- `control2164-current-message-locator.json`、`control2164-current-factory-register.json`：虚表、factory、ID登记写回。
- `control2164-current-body-final.json`：完整reader、字符串reader与52行登记器。

另有strings、immediates、primary-offset及call-only搜索原件；均保留范围/上限，
call-only无命中不作为语义缺失证据。immediates输出848的394处匹配仅显示首120处，
2164整数检索的8处多为偏移/其它业务，不作为宏消费者映射。
两通道复核的V15原件 `formal-element-v15-target-linked-item.json`、
`formal-element-v15-target-selector-types.json` 在下述V15目录；前者完整10行 `CCloneItem::GetAttackAttr@A87AC0`
读取WORD+192，仅为增伤索引的关联线索，尚不能据此确认target+1672→+784的完整类型。
`CBiology`构造器本次反编译仅返回None，未作为初始化证据；`#3312/#3338`也没有可靠类型名映射。
V15原件在 `work/exports/v15-server_ff7e039fe330/skill-effects-20261010/`，
`control2164-v15-attribute-commands.json` 输出2187匹配的首200处，
`control2164-v15-attribute-specific.json` 输出筛选的全部122处；不能将局部命名筛查当作全库不存在证明。
以上MCP结果均核对isError、stderr和END；未发生MCP全局截断，局部读取不宣称覆盖全函数。

后续V15原件 `control2164-v15-class-inventory.json` 首次输出发生MCP全局截断，已从同端点返回的
`/output/e55a4def-5a98-45dd-b024-3fdd34daac52.json` 保存完整
`control2164-v15-class-inventory-full.json`，核对身份、完整475类和END后使用。
`control2164-v15-attribute-names.json` 完整45处筛选匹配、
`control2164-v15-attribute-getter.json` 完整getter及两个命令方法、
`control2164-v15-attribute-writes.json` 常数2160完整搜索65匹配（上限350未触及）；三者无全局截断、stderr为空、END完整。

## 证据与历史

字段、地址、原始导出及未确认语义保留在本页与[整理前完整记录](../history/snapshots/20261016/protocols/actor-attribute-override.18.0.1.58.md)。原失败、旧验证、旧部署、历史实现与当前支持分开保存；本次整理没有重新执行IDA、业务测试或实机验收。
