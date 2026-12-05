# 浏览器 GM 工具框架

2026-10-13修复[服务端管理执行策略故障](../../../implementation/tools/gm-server-management-20261012.md)：固定PowerShell子进程增加执行策略参数，系统/用户策略不变。
用户授权只更新GM，现为PID4116；状态GET及页面读取恢复，游戏服PID33724保持运行，操作全流程仍待集中测试。

2026-10-13已修复[GM启动临时目录与检测超时](../../../implementation/tools/gm-startup-temp-permissions-20261013.md)：原`uv run --frozen task gm:start`命令不变，构建使用项目内临时目录和PowerShell7（`pwsh`），不修改全局缓存或执行策略。当前GM完整构建已更新为PID11432，PG商城5835条读取成功，游戏服离线时也可启动；下列限购/服务端管理页面已随构建更新，业务功能仍待集中测试。

2026-10-12新增[服务端编译、部署与重启界面](../../../implementation/tools/gm-server-management-20261012.md)：`#server`。
显示进程、端口、健康状态、构建与运行摘要及操作日志；三个入口共用管理脚本，独立worker、编号防重及网页/CLI互斥。
必要增量编译与文件轻量检查，功能待集中测试；本批未更新运行GM/游戏服。

2026-10-12新增[商城永久/周/月限购配置](../../../implementation/items/item-mall-purchase-limits-20261012.md)：账号额度键、周期和份数可维护，取消必须显式提交，旧页签省略新字段保留规则；源码未更新运行副本、待集中测试。

> 2026-10-12状态校正：下列日期、PID、SQLite文件/schema及当批未部署说明属于历史交付快照。当前业务/运营配置读写PG业务schema，商城目录读写独立PG商城schema，见[切换记录](../../../deployments/postgres-runtime-cutover-20261011.md)；当前运行见[状态页](status.md)，本文旧快照不作为数据库选择指引。

2026-10-11新增[独立商城管理](../../../implementation/items/item-mall-management-20261011.md)，并扩展[目录树和活动配置](../../../implementation/items/item-mall-configuration-20261011.md)：`#mall`维护商品、分类/子类、
价格/份量与上下架，完整S362可导入空目录，官服活动数据独立归档。真实`mall.db`已导入5835条商品；
GM源码、HTTP和隔离浏览器验证通过；用户授权后正式GM已更新为PID36828、6580页面读到真实目录。
游戏服PID38424保持原进程，尚未启用新目录；活动事务和GP/LP购买尚未接入。

2026-10-11新增[运营配置与统一热重载](../../../implementation/tools/server-runtime-configuration-20261011.md)：
`#configuration`编辑掉落、商城、场景可见/同步及任务/打怪经验倍率，显示运行版本并支持立即重载。
配置与原因保存业务SQLite，旧版本编辑拒绝覆盖。15:06经用户授权备份业务库后更新游戏服PID4368/GM PID1356；
正式页面读取、保存、立即重载及后台轮询通过，运行版本5，任务/打怪倍率均1倍；15组指定验证通过，未跑全量。

2026-10-11新增[GM经验、等级、召唤与目标死亡命令](../../../implementation/tools/gm-gameplay-commands-20261011.md)：
游戏聊天、现有本地HTTP及PowerShell均可用。`/gm exp 数量`、`/gm level 1..100`、
`/gm spawn 原始怪物ID [数量1..20]`、`/gm killtarget [场景目标ID]`。编译及定向验证通过，此批未更新运行服。

2026-10-10新增[资源与动作目录](../../../implementation/tools/gm-resource-browser-20261010.md)：
`http://127.0.0.1:6580/#resources`，4715个光效引用、66个已入库场景声音/音乐引用，以及四种角色模型的4576个动作登记。
支持检索、分页、原文定位、复制命令及选在线角色测试；声音目录尚未覆盖完整声音包。
网页POST表现入口与游戏聊天共用同一执行逻辑，动作仍须指定伴随光效ID。编译和三组定向验证通过；2026-10-11经用户授权已更新并重启正式GM6580及本地游戏服，接口连通，实机播放待用户测试。

2026-10-10补充游戏内表现测试源码：`/gm effect 光效ID [秒数]`、`/gm sound 资源名`、
`/gm soundstop`、`/gm actions [页码]`、`/gm action 动作ID 光效ID [秒数]`。
动作预览必须明确伴随光效ID；资源名与UI声音索引分开。当前编译和加密TCP定向通过，未更新运行服，
实际播放待验。详见[使用说明](../../../implementation/tools/gm-presentation-testing-20261010.md)与
[当前消息证据](../protocols/gm-presentation.18.0.1.58.md)。

> 2026-10-09 文档校正：RMI查看页的“只读、不写账号”边界只适用于该页。GM账号管理另有注册、改密等写操作，不以RMI查看能力覆盖整个工作台；早期“保持暂停”已由[当前执行约定](server-reference-policy.md)中的恢复移植授权替代。

状态：账号与角色查询、账号新建/密码重置、物品资源查询、在线道具发放与RMI移植台账已实现；另有本地在线角色生命值、死亡与复活测试命令，见本文末尾。副本操作待接入。面向 Aura Kingdom Impact / 源神启动，
由 .NET 8 独立 HTTP 主机和原生 HTML/CSS/JavaScript 组成，无额外前端依赖。
早期框架搭建未做IDA分析；后续游戏聊天及表现消息的当前客户端证据分别记录在对应协议页。

## 运行

```powershell
uv run --frozen task gm:start
uv run --frozen task gm:status
uv run --frozen task gm:stop
```

访问 `http://127.0.0.1:6580`。`gm:run` 为前台运行，`gm:build` 为单独编译。
已加入 `Hxsy.sln`，统一 `check` 包含 GM 工程编译。
只监听 loopback，尚不具备管理员认证、权限或远程管理功能。

## 页面与边界

游戏聊天新增`/gm god`切换无敌、`/gm god on/off`明确开关，`status`返回无敌状态。状态仅属于当前登录租约，重登关闭；怪物普通/技能伤害和GM damage走统一伤害免疫，显式hp/kill仍可测试死亡。HTTP及PowerShell用法、实现范围与定向验证见[GM无敌模式](../../../implementation/tools/gm-god-mode-20261011.md)。

| 页面 | 当前能力 | 后续接入 |
| --- | --- | --- |
| 总览 | 模块导航、页面状态、最近会话记录 | 在线人数、账号数与实例数 |
| 账号管理 | 本地账号搜索与分页、账号角色列表、新建账号、密码重置 | 封禁/解封、持久审计与管理员权限 |
| 角色管理 | 角色/账号搜索、按账号筛选、已保存属性、背包与装备详情、选择发放目标 | 在线状态与角色属性修改 |
| 道具管理 | 本地资料分类、来源/类型/品质/关键词筛选、分页、六项基础属性、固定效果和组合候选、原始字段与确认状态 | 更多已确认语义的关联资料 |
| 道具发放 | 按分类/来源/关键词选择物品与角色；预览确认、在线事务入包、自动堆叠、重复请求保护、在线同步及成功记录 | 离线发放、期限/绑定选项及未接入品质规则 |
| 副本管理 | 目录占位、实例与原因输入、操作入口 | 定义查询、开放/关闭、实例重置 |
| 资源与动作 | 原始光效/声音引用、四体型动作ID/KF/序列查询与来源；复制命令、在线客户端播放/停止 | 完整声音包目录、未映射光效资源、动作中文意义与客户端实机验收 |
| 操作记录 | 本次会话查询/预览记录、模块筛选、清空 | 业务审计与持久化 |
| 连接设置 | 检查页面服务、查看当前地址 | GM 业务连接、认证与权限 |
| RMI移植台账 | 1140项登记、业务模块／方向／接入状态筛选、关联RMI与源码／协议链路、字段及V15证据 | 未识别职责和尚未补齐的业务链路逐项记录 |

账号页读取统一选择的业务数据库目标（当前为PG），通过服务端 `GmManagementStore`
查询账号与角色。查询使用只读连接和延迟读事务，不生成属性、背包或钱包。
账号名来自 `local_account_credentials.login_name`；历史账号显示原存储登录标识，并注明未绑定。
在线状态尚未接入，不能根据是否保存了角色属性推定在线。

2026-10-10道具页按当前装备研究补充品质、六属性、模板固定效果及组合候选，复用既有资料Catalog；规范库实际迁移82列，保留未知字段与原始值。字段证据、候选策略边界和本轮定向验证见[道具页与装备字段同步](../../../implementation/tools/gm-item-equipment-reference-20261010.md)。

新建账号复用 `LocalAccountStore.Register`；密码重置复用同一密码规则、PBKDF2-SHA256、
600,000 次迭代及随机盐，只替换指定账号的凭据，不更改角色归属或踢出已登录会话。
历史未绑定账号不能通过重置接口凭空设置登录名。网页只允许本机 loopback 访问；
POST 必须带自定义操作头，提供 Origin 时必须匹配当前页面，避免跨站表单触发变更。
这只是本机管理入口，远程访问、封禁、权限与持久业务审计仍待实现。

发放表单不提供角色/物品 ID 输入框，选择保存在页面内存；物品身份始终包含来源和原始键。
预览前重新检查角色与物品定义存在；数量限定为 1–65535，原因必填。
预览不执行发放，点击确认后由游戏服校验入场状态和容量；目标必须已登录并进入场景。空间不足整单回滚。
页面切换保留选择，刷新后清空选择；结果不明的已发送单保存在浏览器localStorage，支持恢复原单重试且不会重复入包。成功发放记录存于业务库并在发放页显示。会话记录仅在页面内存保留最近 200 条，
不保存密码、登录名、关键词或操作原因，不能充当服务端审计。

## 扩展位置

`Services/IGmGateway.cs` 定义 GM 账号/副本业务查询、账号变更、道具发放和副本操作模型；
`PlaceholderGmGateway` 只返回 `NotImplemented`，没有网络、SQLite 或游戏协议访问。
`Program.cs` 和 `Services/ItemBrowseEndpoints.cs` 的路由：

| 方法 | 路径 | 当前结果 |
| --- | --- | --- |
| GET | `/api/gm/status` | 页面主机状态，`mode=local-resources`、`connected`实时检查本机游戏服health |
| GET | `/api/gm/accounts?keyword=...&page=1&pageSize=25` | 本地账号搜索、角色数量与分页 |
| GET | `/api/gm/characters?keyword=...&accountId=...` | 角色搜索、可选账号筛选与分页 |
| GET | `/api/gm/characters/{id}` | 属性与背包详情；不存在为404 |
| POST | `/api/gm/accounts` | 本地新建账号，成功201；重名409 |
| POST | `/api/gm/accounts/{id}/password` | 重置已有凭据；历史未绑定409 |
| GET | `/api/gm/items` | HTTP 200，资源查询结果、分页、分类/类型计数和来源信息 |
| GET | `/api/gm/items/detail?source=...&clientKey=...` | HTTP 200，物品详情、中文原文与字段字典；无匹配为404 |
| GET | `/api/gm/rmi` | 全量RMI身份、接入统计、模块分类及已登记链路 |
| GET | `/api/gm/rmi/{channel}/{ordinal}` | 按通道和注册序号查详情、字段、支持范围及关联链路；无匹配为404 |
| GET | `/api/gm/rmi/source?path=...` | 只读预览docs中的Markdown／JSON或src中的C#证据；拒绝其他目录、绝对路径和遍历 |
| GET | `/api/gm/dungeons?keyword=...` | HTTP 501 / `not_implemented` |
| POST | `/api/gm/accounts/change` | HTTP 501 / `not_implemented` |
| POST | `/api/gm/items/grant` | 在线入包、重复单回执；非法单400，离线404，容量/来源/策略冲突409，服务不可用503 |
| GET | `/api/gm/items/grants` | 最近50笔成功单，来源/原始键/ID/数量/原因/时间/单号 |
| POST | `/api/gm/dungeons/change` | HTTP 501 / `not_implemented` |

`Services/ManagementEndpoints.cs` 接入账号和角色接口，查询非法参数为400，业务库缺失或
schema 不符为503，不会静默创建空库。账号密码材料不会返回到查询接口。
POST占位不读取请求体，不执行变更；副本操作及旧 `/accounts/change` 仍返回501。
道具发送走固定loopback代理及已认证Zone，不由GM主机直接写背包。事务、幂等与在线同步已接入；远程管理员认证/权限待实现。
GM 网页通过 HTTP 查询 .NET 主机；主机复用服务端只读资料接口，
校验客户端与资源索引哈希，游戏定义以来源和原始 `client_id/client_key` 查询。
副本运行规则、原始字段含义与服务端实例操作继续标为待验证，不从旧版资料推定。

构建产物在 `work/build/Impact.Gm/`；后台日志在 `work/logs/<日期>/`；
进程归属记录在忽略的 `work/runtime/gm.local.json`。

### 在线发放（2026-10-10）

先启动本地游戏服与GM，角色登录进入场景，在“道具发放”选择角色/道具、填写数量和原因，点击“预览发放单”后“确认发送道具”。当前GM测试策略为永久、不绑定；普通装备逐件使用已接入的品质规则，期限和未接入品质分支拒绝。失败整单回滚；已提交但同步失败时提示重登，不重新发放。

业务库schema15→16由服务端迁移，审计与入包共用事务。网络超时保留原单号，可点击重试或刷新后恢复；不要另建单重复发送。GET记录只列成功单，不把“已发送更新包”当作客户端确认。实现、来源证据、边界及定向验证见[在线发放接入](../../../implementation/tools/gm-item-grant-integration-20261010.md)。定向复验命令：`uv run --frozen task gm:test`，仅运行4组。

本批已更新任务拥有的独立运行副本：游戏服PID34436，日志`work/logs/20261010/local-server-204535-363.out.log`，GM归属仍以`work/runtime/gm.local.json`为准。更新前通过SQLite在线backup保存`work/runtime/sqlite/backups/impact-before-gm-grant-20261010-204530.db`。实测6580状态`connected=true`、成功记录200合法JSON、非法数量/单号POST400，业务schema16且成功单0笔。浏览器验证箱21599选择、角色选择、确认弹窗及按钮可用后清空预览，未发送真实单；验证截图`work/exports/gm-grant-preview-20261010.png`。实机游戏画面到账待用户操作验证。

## RMI移植台账

入口为 `http://127.0.0.1:6580/rmi.html`，GM首页与侧栏均有链接。
页面使用同一.NET主机与本地原生HTML/CSS/JavaScript；通过只读API读取台账，不需要另外托管静态副本。
搜索与模块、通道、方向、接入状态、V15对应筛选可组合；选中条目后查看业务链、字段与原始证据。
链路中的关联请求／通知可以按完整身份跳转，源码与文档支持正文预览；未登记链路或未实现步骤明确保留缺口。

登记与方向／V15对应来源为B22的`rmi-progress-b22-20261009-v2/progress.json`；
当前线格式和实现注解仍来自`docs/protocols/rmi-semantics.18.0.1.58.json`。
`docs/protocols/rmi-workbench.18.0.1.58.json`只记录人工业务分类、已有源码状态补正与链路引用，
不是游戏资料副本或新的协议ID来源。未注解的1033项保持待确认，不按Request／quest等子串猜业务。
三份输入的样本身份、主键、编号、方向及注解工厂一致性由后端校验；缺失或冲突返回503，
页面显示错误和重试，不伪造空表。输入修改后刷新页面即可重新读取台账。

本地接入基线为90/1140=7.89%，请求39、通知／回包51，包含明确支持的局部功能。
四项仅解析／拒绝的partial请求从成功接入口径排除；World C38752按实际角色列表处理补正，
原冻结注解保留。仅codec的S45144不计接入；实际失败回包可以计通知接口，不反过来计被拒绝请求。
实机子集状态按原注解单列，不能作为全业务验收。业务分类和V15结构候选均不升级字段确认状态。

网页展示静态分析和实现记录，不展示实时游戏抓包；没有发包、移植执行、账号写入或游戏数据库写入入口。
游戏迁移目标保持暂停，本轮仅实现查看工具。后续每项移植应同步更新当前注解及界面分类／链路元数据。

## 物品资料与分类

当前数据源为 `work/runtime/sqlite/impact_client_18_0_1_58.db`，schema 5。
样本 game.bin SHA-256 为 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；
packageindex SHA-256 为 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
开始实现前已只读核对 `source_tables`、`field_dictionary` 和现有资料接口。

- 已确认：C_Item.ini 26,785 条、C_ItemMall.ini 14,509 条，总计41,294条定义记录；
  中文名称/说明分别来自 T_Item_cn.ini 和 T_ItemMall_cn.ini。两套来源不去重或覆盖。
- 已确认：基础数值复用当前物品的69字段布局。普通物品语义依据已有字段字典，
  商城原字段沿用 `ClientItemCatalog` 的同版本模板解析位置。
- 本地策略：浏览大类以原始类型及当前中文名称复用 `ItemMallCategories`，
  增加1–6的防具/饰品浏览组和7–27的武器浏览组，其余分到时装坐骑家具、
  源神宠物、装备强化洗炼、礼包配方、染色、卡牌商品进化、消耗其他、其他待分类。
  大类只是GM检索用途，不是官服上架分类或全部类型语义确认。原始类型始终可单独筛选。
- 待验证：未确认类型、原始字段的具体用途与正式发放规则。

服务端 `ClientItemBrowseCatalog` 以 ReadOnly + query_only 连接规范资料库，复用现有样本身份校验；
首次查询建立进程内搜索索引，不生成CSV/JSON副本、不访问业务库。
更新资源库前停止全部消费者（包括GM），导入后重启以刷新内存索引。
详情复用 `ClientResourceCatalog` 查询原始行，字段状态/证据来自同库字段字典。
原始字段包括空字符串和未出现字段的NULL；未知数值显示缺失而不伪造0，原文仍可查看。
中文说明为纯文本展示，清除显示用颜色标记和换行转义；字段页保留完整原文。

查询参数：`keyword`（最长100字符，匹配原键/数值ID/中文或原名称/中文说明），
`source`（all、C_Item.ini、C_ItemMall.ini），`category`（默认all），`itemType`，
`unknownType`（未解析类型），`page`（从1起）、`pageSize`（1–100，默认25）。
分类计数按所选来源统计，类型计数按所选来源与分类统计，不受关键词影响。
越界页回到最后一页；无结果为成功空列表，资源缺失/身份校验失败为503，非法参数为400。
详情按来源 + 原始键定位；若键重复则明确拒绝歧义，不把自增主键当作客户端ID。

验证覆盖跨来源同ID、前导零/字符串键、中文说明检索、联合筛选、分页、异常原值保留、
完整字段/确认状态、样本与索引哈希拒绝以及查询前后资料库字节不变。
测试入口为统一 `server:test/check`，类为 `ClientItemBrowseTests`；真实数据分类计数合计已与41,294条源记录核对。

## 账号与角色验证

`GmManagementTests` 覆盖账号/中文角色搜索、归属筛选、字面量与注入字符串、分页、
只读详情不初始化角色、旧版 schema 6 无强化字段读取、缺失数据库不创建文件、密码重置拒绝无副作用、凭据替换与其他账号隔离。
新建注册沿用 `LocalAccountStoreTests` 的验证及并发重名测试；均纳入 `server:test/check`。
本轮未在用户账号库创建测试账号或重置真实密码，写入验证只使用 `work/tmp/tests/` 的合成库。

## 辅助终端测试命令（2026-10-10）

用于减少药水、buff、死亡和复活测试的准备时间。游戏进入场景后，在项目根目录 PowerShell
执行 `uv run --frozen task gm -- <命令>`，或较短的 `.\task.ps1 gm -- <命令>`。
它连接正在运行的本地服务端6545端口，直接使用其认证Zone注册表，不需要另开6580浏览器GM主机。
只有一个已完成场景初始化的角色时自动选择；多个角色时必须提供 `-CharacterId <角色ID>`。
角色离线或正在初始化时拒绝修改，不退回直接修改离线数据库。

| 命令 | 行为与示例 |
| --- | --- |
| `help` | 列出命令和参数 |
| `online` | 在线角色ID、姓名、ready、当前/最大HP、等级与位置 |
| `status` | 选定角色当前状态 |
| `hp 100` | 当前生命设置为100；允许0，不能超过最大HP |
| `hppct 20` | 当前生命设置为最大生命的20%；允许0..100，正比例至少1HP |
| `heal` | 活着的角色恢复满血 |
| `damage 50` | 扣50生命，最多扣到0，可触发死亡 |
| `kill` | 生命设置为0，经已有普通死亡通知路径同步 |
| `revive` | 调用已有附近复活逻辑，在当前合格复活点以1HP复活 |

```powershell
.\task.ps1 gm -- online
.\task.ps1 gm -- hp 100
.\task.ps1 gm -- hppct 20
.\task.ps1 gm -- heal
.\task.ps1 gm -- damage 50
.\task.ps1 gm -- kill
.\task.ps1 gm -- revive
.\task.ps1 gm -- hp 100 -CharacterId 2
```

测试药水可用 `hppct 20` 后在游戏中使用药水，等待自然到期；测试死亡/复活用 `kill` → `revive` → `heal`。
死角色须先复活，再设置正HP或满血，保证已有复活位置、控制和临时效果清理正常执行。
恢复计时器和正常战斗仍在运行，所以命令返回后HP仍可继续自然变化；本批未加入冻结生命、
清冷却、改等级、任意buff注入或道具发放命令。

本地管理HTTP合同为 GET `/api/gm/online` 和 POST `/api/gm/command`，挂在既有loopback认证主机。
POST JSON为 `{"command":"hp","value":100,"characterId":2}`；省略characterId采用上述唯一在线选择。
无数值命令不得带value，未知字段/非法数值拒绝；请求须带 `X-Impact-Local-Gm: 1` 和JSON内容类型。
继续沿用现有主机的loopback绑定、Host/Origin拒绝和4096字节请求限制。
这是本地测试工具合同，不能当作Impact原生聊天GM协议或官服权限证据；浏览器工作台原有占位接口不因此变成已实现。

在线执行由 `ZoneSession.Gm.cs` 的operationGate串行化，HP事务同时持有既有场景健康锁。
`GmHealthStore` 验证归属和场景/持久HP一致，只用json_set修改CurrentHp，保留未知字段与属性缓存，
提交后使用已有场景视图发送真实HP差额、死亡或复活消息，不伪造回血表现包。
HP和复活结果直接写服务日志 `GM committed`；正常附近复活也保留原有业务日志。
交叉接线涉及既有LocalServer在线注册表、认证HTTP主机、HP事务及复活路径，由本批直接实现并记录。

对应定向验证：新 `LocalGmCommandTests` 公共组验证HTTP拒绝、初始化边界、唯一/显式目标、
持久HP和真实TCP差额、持续药水不会恢复旧基线、普通死亡及1HP复活、其它角色隔离、未知字段保持和过期写入拒绝。
夹具复用 `SqliteTestDirectory`，成功立即清理，失败最多保留3个。已有 `LocalAuthenticationTests`
身份与票据组也通过，确保新增HTTP路由没有改变原登录行为。
本批仅做这两个对应组、独立编译和指定修改文件格式检查，未跑全量、未提交或推送。
初次GM夹具因满血不能喝药、后续基线断言错误失败，已修正夹具后在 `gm-directed.log` 最终exit0；
初次联合运行 `directed-tests.log` 的身份组PASS保留，其进程因当时GM夹具失败退出1，不称整个初次进程通过。
日志位于 `work/logs/20261010/gm-test-commands/`，运行身份与备份见下方记录。

## 游戏聊天框 GM 命令（当前主要入口）

用户明确要求放在游戏聊天框，已在当前原生文本请求接入相同业务事务。
进入游戏后，在聊天框直接输入以下命令并回车，结果和错误提示会以 `[GM]` 显示在游戏聊天窗口。
每条只作用于自己的当前角色，不需要终端、GM网页或角色ID。

| 游戏中输入 | 用途 |
| --- | --- |
| `/gm help` | 显示命令用法 |
| `/gm hp 100` | 生命值设为100（0可触发死亡；不超过最大生命） |
| `/gm hppct 20` | 生命值设为最大生命的20% |
| `/gm heal` | 恢复满血，死亡时需先复活 |
| `/gm damage 50` | 扣50生命，扣尽会死亡 |
| `/gm kill` | 直接死亡，走已有死亡窗口通知 |
| `/gm revive` | 在当前合格附近复活点复活，生命值1 |
| `/gm status` | 当前生命、最大生命、等级及位置 |
| `/gm map 地图ID` | 游戏聊天专用，存活且脱战后准备目标地图，返回选人再进入同一角色；按当前资料库原始地图 ID 查询 |

药水/buff测试用 `/gm hppct 20` 后直接使用药水；死亡复活测试可用 `/gm kill` → `/gm revive` → `/gm heal`。
辅助终端入口保留；14:20的终端候选不能充当游戏聊天接线已部署的证据，最终运行更新另行记录。
当前客户端会去掉斜杠后发送C62137/string16，回执用S23855 literal文本分支，
样本、MCP函数链、完整输出及线布局见 [聊天GM协议](../protocols/gm-chat.18.0.1.58.md)。
公共测试入口同一GM定向组新增实际C62137输入和S23855回执检查通过。
界面显示仍待用户实机确认，完整普通聊天、其它GM能力及远程权限不随本批完成。

### 游戏聊天入口运行更新（2026-10-10 14:41）

最终发布的是14:38通过GM/RMI定向验证的固定编译副本，当前启动核查PID53604，
14:40:58启动、14:41:22 ready，DLL为
`work/runtime/server/0e1a76e984324803adabd8e68066ba8b/Impact.Server.dll`，SHA-256
`1477d47c5b8540961cd4039863d3a64befb843e1a9ae5d42125a4de58177180f`。
同PID监听127.0.0.1:6545/6546/6547/6548，stderr核查时0字节，HTTP health与辅助online查询通过。
这些进程记录描述核查时刻，不能保证之后其它运行更新没有替换PID。

业务库schema12、27表结构及完整行摘要在更新前后保持，quick_check和foreign_key_check通过。
停止真实在用的任务副本PID46576后取一致备份，不沿用已经被该副本替换的终端候选PID53272：
`work/runtime/sqlite/backups/gm-chat-runtime-20261010.impact.db`，SHA-256
`9ef4415b3aaf8029d9bcc1184b57fdce67ded8575121a95ee8fc43e2d3405be7`。
没有在真实用户库执行改血、死亡或复活探针，写入验证仅用合成角色。

本批编译时另一个任务模块处于编辑阶段，曾暂时调用不存在的PacketWriter.U64；核对时已由其编辑
改为两个U32，本批保留该修正，没有扩成任务模块修复或重复验证。
验证后该模块又编辑ZoneSession.Quests.cs及NativeQuestSessionTests.cs；后续源码变更留在工作区，
未并入本次测试通过的固定DLL，不宣称全部402份工作区源码在部署后仍与编译前一致。
GM及直接接线输入保持；区别与指纹见 `later-quest-source-changes.json`、`prepared.json`、
`source-before.json`、`source-after.json`，避免并发编辑期间把未验证后续源码冒称已上线。

最终构建0警告/0错误，GM聊天/HTTP/恢复/死亡/复活及RMI两个公共定向组exit0；
此前登录身份组PASS沿用，没有再次跑全量或重复身份组。RMI新增Zone:3/C62137、Zone:417/S23855，
128项注解、21条链，实机状态pending。证据为 `work/logs/20261010/gm-chat-runtime/` 的
`build.log`、`directed-tests.log`、`startup-ready.json`、`runtime-ready.json`；逐表摘要保存在
`work/tmp/gm-chat-runtime-20261010/`。仅检查指定修改文件，未提交、推送或做全量检查。
