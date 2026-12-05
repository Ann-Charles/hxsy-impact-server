# 武器宝玉右键根分页崩溃（2026-10-17）

## 结论与修改

用户报告任务奖励“什么玉”佩戴后卡住。规范库对应3242「Lv6.战斗准备」奖励130101「启程宝玉(限定)」，type119、最低等级5、普通equipment_part为空。入包不等于普通装备穿戴，既有119奖励创建支持不扩大为镶嵌支持。

实际客户端00:04:27崩溃为CEGUI缺失根分页C++异常：服务端完整能力表缺51，SkillWnd没有注册native id3；宝玉右键仍强制选择该分页。源码GlobalPropertyPackets新增具名WeaponExpertCapability=51，初始化S60647和后续S63789均发布1；任意Properties替换缺失/空/零51直接拒绝，保留原Dress133约束。无需任务奖励补发、角色重置或PG升级；没有单物品特判、客户端补丁或普通装备槽映射。

开关171只控制内部宝玉页，170控制内部源神注魂页，不能用171代替根页51。两者仍不发布。根页可构造并不表示宝玉镶嵌和属性生命周期已接通；现代Map/Game对选择/学习/重置仍缺入口，相关实现只见SceneCompatibility。它们是功能缺口，不能冒充本次崩溃直接原因。

## 当前客户端与转储证据

分析先执行ida:check，实际`http://192.168.1.9:13336/mcp`模块game.bin，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`。本次未借V15证明当前协议或控件。

- `140C57570` InventoryWnd/type119：等级比较C_Parameter1166后向WeaponExpertWnd发1361，不检查51/171。
- `140CB12D0` event1361：先向SkillWnd发1038，参数3，之后才调用140CB1940切内部宝玉页。
- `140826080` SkillWnd构造：创建WeaponExpertWnd并赋native id3，只有全局51非零才加入TabControl。
- `140827310` tab回调：140827324调用140FA8780，返回140827329。
- `140FA8780`找不到已选分页则抛CEGUI::UnknownObjectException，源码CEGUITabControl.cpp第174行，与崩溃日志原文一致。
- `140CACF50`内部Page2/Page3分别由170/171控制，与SkillWnd根tab51不同。

原始MCP导出：`work/exports/18.0.1.58_21b311448cd9/quest-jade-crash-20261017/`，关键原件inventory-jade-event1361、expert-window-event、skill-root-page-construction、tab-visible-lookup、tab-selected-index-throw、expert-jade-page-construction、jade-force-page各JSON。

转储及日志不可变拷贝：`work/captures/20261017/quest-jade-000427/`；dump SHA-256 `a29998b54ddd9c8d4c78e1f1b5186547cafd3d15b68bcdb1fcad0f38ef624b16`。read_client_dump.py给出0xE06D7363，游戏加载基址0x7FF624CE0000，CEGUI.log精确00:04:27记录上述异常。Game peer在00:04:27.987关闭，五服务当时仍Ready，不能称为服务端崩溃。

异常线程栈中候选返回地址映射为140FA8841、140827329、140CB16DC、140C58249，与MCP实际调用点一致。stack-candidates.json来自扫描栈qword，**不是完整unwind调用栈**，不扩大到其它候选指针。解析辅助脚本在work/tmp/quest-equip-crash-20261017/。

只读规范库C_Item来源SHA-256 `908273c8e15d92cec1c472dfa61404400fde543d284a01a128dbfba55ad5987e`，索引SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。查询脚本/结果catalog.py、catalog.txt均在同一work/tmp目录。

日志另有3243 AcceptTPA62221目的Map生成器生命周期资格拒绝，以及cutscene格式问题；本次没有把它们归为宝玉崩溃根因，也未扩展修改这些机制。

## 验证与交付边界

仅执行实际故障相关组`World global capability update layout and required UI wrappers`，selected1/passed1。独立固定线格式期望八项1/2/21/51/65/66/133/156，确认S60647/S63789共享相同完整表、保留51/65/133、未启用170/171；缺失/空/零51替换拒绝，原多值/空向量/长度上界约束保持。该组是协议和能力契约验证，**不是运行原生CEGUI崩溃重放或真实穿戴验证**。旧测试夹具只有六项，遗漏既有65，本次同步修正。

必要生产依赖及测试增量编译通过，0警告/0错误；首次测试源码ushort键推断编译失败，改显式ushort后通过，原失败日志保留。日志`work/logs/20261017/quest-jade-{build.log,build-repair.log,tests.log,tests.json,reuse.log}`。没有全量回归、PG改动、补发奖励、自动重启或更新客户端文件。

生产修改文件轻量复用检查通过（1文件），日志reuse-final.log；首次检查因临时目录权限失败，重试误包含测试路径被工具拒绝，均保留原日志，最终按工具范围仅检查生产文件。五个完整宿主及依赖必要增量构建全部通过，日志quest-jade-host-build.log；测试、Core及GameHost携带Core哈希一致，结果见quest-jade-build-verification.json。运行版本尚未更新，须用户授权后按完整五服务发布流程执行。发布后需完全退出并重启客户端，复测同类type119右键、专精根页，以及登录后全量能力刷新；真实页面和实际镶嵌仍待集中/实机验收。改写前在用正文保留于`docs/history/snapshots/20261017/quest-jade-root-capability/`。
