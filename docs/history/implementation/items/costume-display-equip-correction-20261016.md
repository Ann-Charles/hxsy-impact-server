# 武器时装展示与穿戴资格纠正（2026-10-16）

## 问题与纠正

用户以当前客户端截图指出：武器·盖亚烁星天枪说明中的“非战斗时任意武器类型皆可显示，但战斗时仅显示……”描述战斗外观，不能据此拒绝星天球角色穿戴。此前[costume-equip-rejection-feedback-20261015](costume-equip-rejection-feedback-20261015.md)将原69的23564掩码当作穿戴条件，得出“职业限制正确”的结论错误；原报告保留用于追溯，本记录纠正该结论。此前公共失败原因和文本反馈仍保留，但不能替代正确资格判断。

服务端已有type31的parameter1非0跳过parameter0家族门，但InventoryStore又套用了原69通用职业门，永久属性重算亦重复校验，形成客户端允许而服务端拒绝的源码路径。本次修正整类模式，不增加54409或星天球特例。该源码缺陷成立；用户当次无提示究竟在客户端预检还是运行服务拒绝，不以源码推断替代完整当次抓包。

## 当前样本与证据

- Impact `game.bin` SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`；资源索引SHA-256：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- 本次先执行`uv run --frozen task ida:check`，再从`192.168.1.9:13336/mcp`核对模块和完整输入哈希；预检、identity、反编译与布局输出位于`work/exports/18.0.1.58_21b311448cd9/costume-display-gate-20261016/`。没有读取/移动打开的IDB。
- 规范只读资料库：`work/runtime/sqlite/impact_client_18_0_1_58.db`；先查source_tables/source_layouts/field_dictionary及原始来源。C_Item.ini SHA-256：`908273c8e15d92cec1c472dfa61404400fde543d284a01a128dbfba55ad5987e`；C_ItemMall.ini：`1a2074453ec2b54a184bd3cb6e01b89b4bf282ecc7877f512a9a1a7dc09a14a1`；T_ItemMall_cn.ini：`d36a670f0d0d297309b396145039834ffd226836241125b83518e2f32aff6114`。
- client_id54409：type31/part9，parameter0=`9;10;18;17;19;21`、parameter1=`1`、原69=`23564`、body mask=`-1`，固定效果63115。这些是C客户端资料原值，不冒充S服务端精确定义。
- 当前穿戴预检`0x1404ACD60`：`0x1404ACFE4`对type31读取parameter1，非0跳过武器家族匹配；为0才在`0x1404ACFFB`读取parameter0，并于`0x1404AD008`调用`0x140346990`，不符走525错误。等级/体型检查独立，`0x1404AD0E7`处是否显示错误文本受调用参数影响。确认的是非0分支，不推定mode1与mode2完整展示行为相同。
- 共享定义读取`0x1411E6360`在`0x1411E701E`把原69写入定义`+696`；这只确认布局。`0x1403CABB0`本次读取的是group1/group7衣装合成，不能充当武器战斗渲染证据。未找到原69在武器展示中的实际消费者，不将其用途升级为confirmed。

截图确认该物品跨武器非战斗展示与战斗展示有区别，当前native预检确认parameter1非0的家族门跳过。服务端据此采用有效资格映射：group1/type31/parameter1非0时不再应用原69通用穿戴职业门；保留原值、包体和展示资料，由客户端现有路径处理外观。此映射不宣称已还原官服全部展示算法。

## 实现范围

1. `ItemDefinition`保存WeaponCostumeMode，按家族/模式计算RequiredClassMask，ClassMask继续保留原69原值。ClientItemCatalog读取现有parameter1，不新增静态副本、表列或字段重命名。
2. InventoryStore公共穿戴/交换资格改用有效职业门，parameter1为0的CostumeWeaponClassMask仍正常校验；等级、体型和其他装备职业门继续保留。
3. ClientStrengtheningAttributeCatalog的装备/时装贡献入口使用同一有效资格，避免穿戴后因职业掩码拒绝固定属性重算。效果63115仍走已有公共固定属性贡献，无逐ID回退。
4. DevelopmentCharacterRoster同一资格筛选同步，避免开发角色配装仍错误排除；保留该文件其他在途改动。MapAssetProjection既有装备投影没有另一个ClassMask过滤，无需改包或战斗时删除装备实例。
5. CostumeRequirementTests补充跨职业允许、原掩码保留、mode0受限、mode2非0分支、体型拒绝及其他家族不豁免；仅补源码，未执行测试工程。

## 验证与剩余边界

- `dotnet build src/server/Services/Impact.Game/Impact.Game.csproj --no-restore -v minimal`通过，0警告0错误。后续仅调整注释和删除未消费的展示掩码派生属性，不改变已编译的资格逻辑。
- 对本次5份生产源码执行`server:reuse:check --files ... --database work/runtime/sqlite/impact_client_18_0_1_58.db`通过，字段检查开启。没有修改静态库/业务库结构或数据。
- 按开发期约定没有编译测试工程、模块回归、联测或全量检查；上述新增用例及真实Catalog映射、星天球穿戴后+2%属性重算/重登、反向交换、进出战斗的本人/观察者模型均待集中测试或实机。
- 本次没有更新或重启运行服务。编译、静态通过不等于现有运行已含修正，也不等于客户端展示验收。
- 当前equipment/inventory/status修改前完整版本保留在`docs/history/snapshots/20261016/costume-display-gate/`，历史错误报告和原始MCP记录保留。
