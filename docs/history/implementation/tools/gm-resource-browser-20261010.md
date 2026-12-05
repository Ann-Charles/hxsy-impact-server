# GM资源与动作目录及客户端预览

当前Impact18.0.1.58。网页入口为 `http://127.0.0.1:6580/#resources`，侧栏“资源与动作”。
本轮沿用已确认的S18972光效/附带动作、S39132声音消息，没有重新定义RMI，也没有执行新的IDA分析。
原生调用链与地址见[表现协议](../../snapshots/20261016/protocols/gm-presentation.18.0.1.58.md)。

## 当前资料与覆盖范围

统一读取 `work/runtime/sqlite/impact_client_18_0_1_58.db`，使用既有只读ClientResourceCatalog。
客户端game.bin SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；
packageindex SHA-256：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
先核对source_tables/source_layouts/field_dictionary及原字段；来源哈希、原始键、行号或KFM字节偏移一并展示。

| 目录 | 已确认的静态查询能力 | 边界 |
| --- | --- | --- |
| 光效 | 当前effect.ini内4715个s数字引用；展示原始NIF引用、原文与原始键 | 原生`s%05d`是最小五位宽度，六位和七位ID也能匹配；额外前导零等不能往另一个名称猜测映射，仅查看。并未给未验证的INI列声明语义 |
| 声音 | 三类场景段environment_sound/background_music/scene_music中的66个去重scene*/bgm*引用；最多展示20处来源，计数保留全部 | 不是全声音包清单，也未确认所有音乐名称位于sound目录；需客户端试播。支持手动输入其他ASCII资源stem，未假造数字声音ID |
| 人物动作 | 四种当前角色KFM中的4576个登记，g/b各1150，l/s各1138；按模型、原始动作ID、KF路径检索及分页 | 序列号与动作ID分开。不同模型相同ID可能表现不同；未把文件名解释为官方中文动作名 |

光效不是按DB自增行号查ID；只有资源名与当前原生格式一致时恢复候选ID。
同一光效键可引用不同名称的NIF，展示原始字段里实际出现的NIF文件名，不能一律拼接`stem.nif`当作配置文件名。
上述引用、文件和模型登记已确认来自当前资料库；客户端文件存在性、动作含义和实机表现仍待验证。
没有添加并行JSON/CSV目录，也没有修改静态资料SQL语义列或字段确认状态。

## 使用流程

1. 选择光效、声音或人物动作，搜索原始ID、资源名、KF路径或原文关键词。
2. 在左侧选择条目，右侧显示测试参数；展开来源可核对原文、SHA-256和定位。
3. 刷新在线角色并选择已入场、存活、脱战的目标，再发送到客户端。
4. 人物动作需额外指定伴随光效ID；光效秒数只控制挂载光效，不控制动作或KF自带事件。
5. 声音每次先停止专用GM token，再播放；“停止GM声音”仅停止该token。也可复制游戏内命令。

网页不会自动轮播。发送回执仅表示原生消息已发送，不宣称客户端已经成功渲染/播放。
缺失资源或静音时可能无表现；浏览未在线时仍可用。

## 公共入口与跨模块范围

网页只读GET `/api/gm/presentation/resources?kind=effect|sound|action&keyword=...&model=char/g.kfm&page=1&pageSize=25`。
在线GET `/api/gm/presentation/online` 转发到现有游戏服 `/api/gm/online`；状态新增实际角色模型路径。
POST `/api/gm/presentation/preview` 转发同名游戏服接口，请求为
`{characterId,kind,effectId?,actionId?,soundStem?,seconds?,model?}`。
网页遵守既有同源和X-GM-Action约束，转发仅到固定loopback6545；游戏服验证X-Impact-Local-Gm、严格JSON与字段组合。

聊天和HTTP共用`ZoneSession.ExecuteGmPresentationCoreAsync`，认证在线注册表选目标，operationGate下核对身份、入场、存活与战斗状态。
动作查当前外观选择的KFM；网页传入的模型不同则拒绝，不借用另一个体型的同ID动作。
仅向该角色的连接发送，复用GmPresentationPackets，不改HP、属性、背包或服务端位置。
查询目录缓存按进程保留当前样本，分页参数与关键词有界；切换类型或查询时立即清除旧表，防止跨类型选中旧记录。

本轮必要跨模块修改为GM目录Catalog、在线状态模型字段、统一表现入口、HTTP转发和原生网页。
角色模型判断抽成公共私有方法，与聊天及普通动作Catalog选择规则一致；没有给个别资源建立成功例外。

## 验证与运行边界

`uv run --frozen task gm:presentation:check`：GM工程和独立测试输出编译0警告0错误；仅执行GM在线/加密TCP链、版本RMI、目录三组。
覆盖聊天/HTTP原生字节一致、缺头/错误Origin/未知字段拒绝、错误体型/越界参数/离线/未入场拒绝，
声音token清理、本人连接隔离、属性与背包不变；目录覆盖原文/哈希来源、六位ID、额外前导零保留待映射、四模型隔离及分页。
7个修改服务端文件的server:reuse:check通过；17个拟交付文件的定向pre-commit通过，未运行全量检查。
定向日志为 `work/logs/20261010/gm-resource-directed-check.log`、`gm-resource-file-check.log`。

浏览器在独立私有副本 `http://127.0.0.1:6591/#resources` 验证光效/声音/动作切换、KF检索、模型选择、参数填充与命令生成、来源原文和离线提示；窄屏无页面水平溢出，桌面布局可用。
QA过程中修正类型切换时尚未替换的旧表条目，并限制表格与多处原文展示高度。
2026-10-11用户明确授权“更新并重启”，已更新正式GM6580及游戏服表现HTTP入口；原6591预览服务关闭，正式页面为本页开头地址。
本轮加密TCP验证为独立合成角色，不能冒充实机预览验收。

## 2026-10-11授权运行更新

00:08部署已验证的固定构建：游戏服PID2024，GM PID10268。6545–6548分别由游戏服监听，6580由GM监听，均仅loopback；health ready，GM connected=true。
保留原运行目录与启动状态供回退。工作区存在晚于上一轮定向验证的在途源码改动，未重新编入此次部署；
游戏服使用已通过三组定向验证的`work/build/gm-presentation-check/Impact.Server/bin/Debug/net8.0/`构建。
GM网页使用已验证GM构建，并在独立运行目录内使用同一固定服务端依赖，无改动在途源码或共享构建文件。

| 运行模块 | 固定DLL SHA-256 | 独立运行目录 |
| --- | --- | --- |
| 游戏服及GM的Impact.Server依赖 | `30248d0c21ffbc9698451ec197d32917251982c4a97df7d02afc9897533a1cbf` | `work/runtime/server/ac5bdb08ad7e4962bf5f2947c9711bf4/` |
| GM网站Impact.Gm | `58240428cd16f79fa0042247574411f932f63fb20d6fcf95a11ab79a2c68706b` | `work/runtime/gm/c4d33071350d4776b923c6d80b215148/` |

停服后用SQLite backup API生成一致备份`work/runtime/sqlite/backups/gm-resources-20261011-000717.db`。
运行前后schema17、31张业务表、2个角色、2条进度、46个物品实例、1条本地凭据与3条GM发放记录计数一致，quick_check均为ok；没有新业务库迁移。
正式接口查询到4715个光效引用、66个场景声音/音乐引用和g模型1150个动作，返回四模型列表。
通过正式GM转发的合法格式、不可在线的角色请求得到游戏服404“目标角色未在线”，证明新入口与转发接通；缺X-GM-Action请求403。
未发出真实角色播放请求；核对时在线角色0，实际光效/声音/动作效果仍由用户登录后测试。
正式浏览器页面已打开并核对动作检索/模型与序列展示，临时6591服务停止。

运行与恢复记录位于`work/logs/20261011/gm-resource-deployment.json`、`gm-resource-runtime-http.json`、`gm-resource-database-backup.json`和`gm-resource-database-after.json`，
更新前状态位于同目录`gm-resources-before-server.json`与`gm-resources-before-gm.json`。上述本地产物不进入Git。

## 2026-10-11原始来源乱码修复

已确认：截图中的 `effect.ini / Table / DB1` 源行4第14字段应为 `紅/擊中/泛用`。
归档源 SHA-256 仍为 `6e5747a0a341e8b190102c9cd771ae5da6986bb04e67dad18df7d3712fac0849`，
原始字节可完整按 Windows CP950 解码；旧 `source_tables.encoding=latin-1` 导致中文保存成乱码。
普通 Python `big5` 在源字节偏移169363处遇到 CP950 扩展字 `F9 D8`（`裏`）失败，
同类 `Weapon.ini` 在偏移49995处失败。因此早期整文件回退标签影响两份资源，并非浏览器字体问题。
Weapon 来源 SHA-256 为 `ad03e2c7069690fc3f9a0c9510a6be50b4322bd0a1c7b5a89de297dfeb436934`。

导出器与辅助验证共用严格 UTF-8 / CP950 检测；C# 导入器对历史 Latin-1 回退标签重新检测完整归档字节，
无法无损解码时保留 Latin-1，不用替换字符。原始导出清单与归档 BLOB 不修改；独立验证比较解析后的有效编码。
`client:reference:encoding:repair` 对规范库先使用 SQLite backup API 备份，再用单事务核对样本身份、
来源哈希、布局、字段字典以及所有旧值，按原始来源重写字段、value_raw、raw_text和编码元数据。
仅处理配置/场景来源；数据表派生投影或溢出字段未具备对应修复链时明确拒绝，不跳过成功。
字段语义证据、物理列名、行主键、client_key、源行号、原始字节与哈希均保留。

00:24修复规范资料库，Weapon.ini 改正2714行，effect.ini 改正2036行；ASCII行保持原值。
备份为 `work/runtime/sqlite/backups/reference-encoding-20261011.db`。
重启前重新读取实际运行状态：游戏服已由其他工作更新为 `work/runtime/server/8d119f845e424af7bb8f0bde476db076/`，
本轮复用该实际运行DLL和现有GM运行DLL，未部署其他在途源码、未回退到00:08游戏服。
恢复后游戏服PID25260、GM PID28712；正式6580接口与浏览器均显示正确中文，6545 health ready。

定向验证：3项辅助工具用例（CP950扩展/未知字节保留、幂等与ID保留、坏行/坏哈希/错误样本及事务回滚）、
两组 C# 资料导入与GM资源目录测试通过，编译0警告0错误；指定文件格式与服务端复用检查通过。
运行核对与备份逐来源比较了全部行身份、字段字典和归档字节，quick_check=ok。
入口为 `uv run --frozen task client:reference:encoding:check`；未执行全量检查。
记录见 `work/logs/20261011/resource-encoding-repair.log`、`resource-encoding-directed-check.log`、
`resource-encoding-verified.json` 与 `resource-encoding-fixed.png`。
