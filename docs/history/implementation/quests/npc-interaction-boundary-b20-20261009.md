# 当前 NPC 对话与商店开窗边界（B20，2026-10-09）

> 2026-10-09 文档校正：早期普通商店拒绝购买的验证仅属于打开商店阶段，后续金币购买与实例创建已有[B23](../items/npc-shop-purchase-adaptation-b23-20261009.md)和[P0](../items/npc-shop-priorities-p0-20261009.md)明确子集；复杂条件对白/事件仍未随同完成。

本轮闭合了真正的 ShopWnd 消费者及 S65429 Field38 的价格显示分支。现有普通商店传0不会把商品价格乘成0；它在一个特定 native 字段条件下表示零附加百分比。没有发现要求修改当前对白/开店生产逻辑的具体错误。原生客户端已经发来对白选择和开商店请求，但窗口、商品、价格和关闭表现仍未由用户验收，购买仍未实现。

本轮只读研究当前客户端、规范 SQLite 与一段实际交互日志，没有修改源码/测试/规范库，没有运行完整检查或重启服务。B19条件对白及任务/活动生成结论保持原边界，不能由本轮普通商店进展放行。

## 样本与来源

| 对象 | 身份与验证 |
| --- | --- |
| Impact当前客户端 | game.bin，18.0.1.58；SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；base `0x140000000` |
| MCP | 13336；fresh `uv run --frozen task ida:check` exit0；实际模块/完整输入SHA由 identity.json确认；本轮不切换模块 |
| 当前规范库 | `work/runtime/sqlite/impact_client_18_0_1_58.db`；只读查询前后SHA均为 `41ba1538a37999c8bde9571279b287083c1de7e41d459f8380a41eb80e73c0e6` |
| 资源索引 | `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`；数据库 dataset 原记录随查询保存 |
| C_Biology.ini | 71原列；source SHA `10c31a4769828e7f1b3c54373640f68850cf52ec5971578d20f680db7a9cc450` |
| C_Store.ini | 123原列；source SHA `8e868b835f154ddbe2484ab1121a7ca65ff2f95073f33e79f787488b4cdb2a38` |
| C_Dialogue.ini | 2原列；source SHA `48740cd2f7869deeab0c09c0b4f42615a37d4bceacaa200bdf71bc1b2c4485cb` |

先查询 source_tables / source_layouts / field_dictionary，再以原始 client_id查询。诊断导出只用于归档，不成为服务端并行资料来源。本轮没有查询 V15 MCP，引用旧逻辑时仍仅为参考候选。

## 已确认：对白包与正数菜单

现有协议 [NPC交互协议](../../snapshots/20261016/protocols/npc-interaction.18.0.1.58.md) 的 C27827 / C58997 / S19722 布局继续成立。本轮不是重新凭旧ID实现。

`S19722 → 0x140407FA0 → NpcTalkWnd UI206 → 0x14091F260` 中，UI206清旧状态并复制 dialogue header、菜单token、文本、辅助word三条平行vector，close byte及Biology上下文。关键 case 已用完整有界ASM `0x14091F2C8..0x14091F418` 校验。797行UI函数的首719行工具响应截断，因此另存完整78行尾部，不能把首个响应标为完整。

`0x140920E10` 对特殊 `-3`任务token作优先重排；当前服务器发的都是正数token，该分支不改变普通菜单顺序。`0x14091CB50` 按每页4条传递原始索引；选择回调 `0x140919300` 用按钮记录word索引发送 C58997。B09完整正数token ASM已证明 `0x140920310` 调虚槽+960前的EDX仍是正数菜单ID；此前HexRays漏实参不能当成“所有菜单文本为NULL”的证据。

现有菜单数量最多8，低于当前渲染器索引30的边界；选项仅一次有效、实际共享实体/AOI/距离/lease资格仍需保留。当前调查未发现正数菜单需改编码或改为字符串直传的依据。负数特殊token、条件对白与效果执行继续不支持。

## 已确认：真正 ShopWnd 与原字段38

B09沿 `0x140C66300` 等追踪的是 InventoryWndV2，不能用其case充当ShopWnd业务。B20通过MCP读取异常元数据找到了真正的ShopWnd：

```text
.pdata 142441BB0: begin1407EB530, unwind141666608, FuncInfo141666628
FuncInfo141666628 → TryBlockMap141666670
TryBlockMap中的catch handler RVA013EB610 → 1413EB610
1413EB610包含“CUIShopWnd failed assigning component pointers”错误字符串
1407EB530：ShopWnd布局/组件绑定，完整543行
1407EA830：实际对象构造，vptr1414E7300，word+360初始化0
vptr+32=1407ECB70：真正UI消息处理，完整289行
```

早期异常表查询把RVA `0x1666681` 少写一位为 `0x166681`。修正后的直接FuncInfo范围仍无结果；继续读取间接TryBlockMap，再扩大到完整相邻FuncInfo区间，才定位父函数。归档保留空结果及范围，不把失败查询当作已闭合证据。文件 shop-window-actual-object-constructor.json 实际是析构函数 `0x1407EACD0`；构造证据使用 shop-window-constructor-confirmed.json。

S65429现有消费 `0x14042F730` 依次设置上下文及ShopWnd UI203、1001、297、200。真正消费如下：

| UI消息 | 当前实际处理与职责 |
| --- | --- |
| 203 | `0x1407ECC23/27`：把参数word写到ShopWnd+360 |
| 1001 | `0x1407ECF0D..`：检查本地状态、显示窗口，打开InventoryWndV2，选默认tab；未闭合的游戏状态getter保持中性名称 |
| 297 | `0x1407ECC94`：保存Biology DWORD到ShopWnd+444，用 `0x1407EC540` 解析NPC服务信息/窗口图像 |
| 200 | `0x1407ECBC2`：保存原store word到+440；`0x1407ED4A0` 用Biology与store匹配服务tuple；调用买页 `0x140D8DA40` 加载列表 |
| 205 | 调 `0x140D8F480` 更新另一页结果vector；属于独立列表消息，不是普通EnterShop必须附带的商品包 |

UI200调用 `0x1407ED4A0` 的第三参实际在R8：先 `movzx r8d,[message+8]`，写+440后保持到call；HexRays显示少一个实参时以保存ASM为准。该helper解析NPC+424的八个服务字符串，按store匹配 `:Service` tuple并把native service值写到ShopWnd+442供列表页面分类。普通商品不是从S65429附带列表读取。

当前实际资料holder由B17完整构造链确认是 singleton `0x141F5F388` / vptr `0x1415952E8`。本轮核虚槽+1032=`0x1411E28F0`：在holder+2192树按DWORD原key查询、未命中返回+2208默认记录；+1520=`0x1411D9560`：在+7744树按Biology原key查询、未命中返回+7760默认记录。两个getter全文已归档；本轮没有重新完整导出相应资源loader，因此“这棵树属于C_Store”的加载绑定不额外升级，本地静态资料仍按规范库原表使用。

Field38闭合链：

```text
S65429 field38 → UI203 → ShopWnd word+360
Shop买页构造140D87D90：vptr141527160
vptr+176 (141527210) = 140D8B130
140D8B130：return unsigned16(parent+360)
商品显示140D90440 @140D90596调用+176
140D9059C：movsx ecx,ax（价格分支按signed16解释）
140D905AF/B3：baseDisplayPrice × signedValue × double0.01
140D905BB/C0：cvttsd2si后加回baseDisplayPrice
```

此分支只在**当前native商品定义word+484等于5**时执行；其他值跳过Field38追加。常数 `0x1414CAF48` 的8字节为 `7b14ae47e17a843f`，实际double为0.01。其前置展示价使用商品float+488、商店数量word及页面倍率，先加0.5并取整。本轮没有闭合 `C_Item` 原列→native+484及该枚举的业务命名，故称 nativePriceType5，不称所有“货币”或“金币”。非零正值显示增加；负的signed16显示减少，不能称纯折扣倍率。

因此本地Field38=0是**已读当前分支中的零附加百分比**，不是乘法系数0。线格式仍为u16；无需修改默认值或包长。可将协议注解更新为该有条件的当前消费含义，不需要改变生产行为；商店价格还受Item资料/数量/本地倍率及资格灰显影响，不由单字段证明全部交易金额。

## 实际请求与当前原始键

仅保存运行日志954..967行的交互窄窗口 `native-session-npc-shop-narrow.log`，不复制账号/ticket或整份活跃日志：

| 时间（Asia/Shanghai） | 观察到的事实 |
| --- | --- |
| 08:37:34 | C27827 bytes6；共享actor `0xC00000EF` 被解析为Biology10836，greeting6939、options1、deferred0 |
| 08:37:36 | C58997 bytes4/index0；服务端处理为store151、item_shop |
| 随后 | 收到C12176 bytes2，本地现处理为generic close、不改业务状态 |

只读当前源记录确认10836原49=`6939###`；原50=`#:Service 6937 3 151 #:::::#:::::##:`，按 `#` 保留空段分割为6段，不能混同条件825或称7段。store151原key存在、123列，前三项原键30702/30703/30711、数量各1；表自增id150不是商店ID151。对话6939及补查6937也按原client_id存在。

这一观察证明真实客户端C27827与C58997进入服务器，且对应回复发送路径已执行。没有截图或用户验收，不能写“原生ShopWnd已经正确显示/交易完成”。C12176的当前注册与日志事实不等于已证明其来源一定是这次ShopWnd主动关闭；`0x1403A3C50` 的共享close发送器及message ctor已归档，但本轮未闭合该对象到C12176注册ID的完整链，不用相邻时序猜因果。

## 可实施范围与待验证

- 无条件、无效果的普通正数对白/Service1..3仍可按现有资格发送。当前包字段、菜单索引与真正ShopWnd列表消费没有出现已确认生产bug；本轮不要求改源。
- S65429 Field38注解可从unknown补为nativePriceType5分支的signed16附加百分比；默认0保留。商品实际展示需真实客户端验收。
- C56923购买、出售、买回的权威上下文/金额/库存提交及专属pending清理仍未闭合，现有拒绝不能宣称交易完成。未来实现需要保存服务端选中的store/target上下文，不盲信请求两个word。
- [B19任务/事件路由](scene-event-routing-and-dialogue-boundary-b19-20261009.md)中的10218条件选项保持整体hold；825不是C_Mission原key。任务状态条件、事件启停枚举及Mission独立消费者未因本轮普通开店而闭合。
- 若实机仍不出窗，下一处应核原生local状态gate `0x1407ECF79..F9B` / 展示函数 `0x14057B700` 与实际窗口状态；若商品列表/价格不符，再核当前Store/Item loader与原字段，不换旧版本协议。

## 归档与验证边界

新原件目录：`work/exports/18.0.1.58_21b311448cd9/npc-interaction-b20-20261009/`。
evidence-index.json登记本轮各MCP响应、范围/完整性、旧B09/B17/B19引用及SHA；batch-final-validation.json登记报告、索引及只读规范库SHA。

所有MCP read wrapper均exit0，实际模块/完整输入hash符合当前样本；完整函数与有界窗口分别标注。零匹配搜索只是定位过程；partial前719行没有作为单独完整函数使用。没有新增测试或完整check，已有TCP回归和本次窄日志只能证明服务器行为，不替代客户端UI验收。
