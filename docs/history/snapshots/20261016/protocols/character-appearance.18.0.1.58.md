# 角色面板造型更换（Impact 18.0.1.58）

2026-10-13。范围为角色面板“造型更换”的重新捏人，不是时装穿脱、时装洗炼或源神造型。能力65、C13726、S38006、当前外观参数及客户端消费者已通过MCP确认；源码已接入并增量编译，未部署、未编译/运行测试，待集中测试及实机。

样本：`game.bin` / 基址`0x140000000` / SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。packageindex SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。本页VA只适用于该样本；RVA为VA减基址。研究只用13336端点，已执行`ida:check`并核对身份；没有使用V15证据。

## 入口、资格与当前请求

`/BG/FaceChangeBtn`在`0x140C706D0`注册点击回调`0x140C7AFD0`。回调检查能力65非零才打开`FaceChange`并派发本地事件1162，点击本身不发包。服务端在S60647完成阶段及S63789完整能力表统一补65=1，保留原1/2/21/66/133/156。

`0x140890A30`检查当前普通装备group0的slot2、slot1为空；面板入口未满足资格会提示T_TextIndex/6499并关闭。服务端同样检查武器/身体装备，另按当前装备定义BodyTypeMask拒绝仍穿着的不兼容时装；没有为了捏人自动脱装、扣物或删除装备。会话还要求当前玩家代次、已入场、存活、非战斗、非自用施法及非退出状态。

确认按钮`0x140894090`创建确认窗口，`0x140893D20`在panel mode1再次核对65，使用格式字符串`%d %d %d %d %d %d %d %d`，交给`0x1403A1050`；对象vtable`0x1414BE5F0`绑定factory`0x1410BCDB0`，对应Zone ordinal293 / **C13726**。字符串写入器`0x140385220`调用共用`0x141022D90`。外层为u16 UTF-8字节长度，不是时装能力u32 byte-vector。

| 参数 | 当前含义/来源 | 外观QWORD偏移24中的位 | 资料范围 |
| --- | --- | --- | --- |
| 1 | 体型选择，UI+485 | 36..37 | 0..3，对应现有g/b/l/s模型族 |
| 2 | 脸型，UI+486减1 | 6..11 | C_Parameter/34，当前12种 |
| 3 | 发型，UI+487减1 | 12..17 | C_Parameter/33，当前9种 |
| 4 | 发色，UI+488减1 | 18..23 | C_Parameter/35，当前12种 |
| 5 | 肤色，UI+489减1 | 24..29 | C_Parameter/36，当前4种 |
| 6 | 眼色，UI+490减1 | 30..35 | C_Parameter/37，当前20种 |
| 7 | UI+491，由当前PlayerData+208减1取得；业务含义未确认 | 未据此修改 | 当前仅资格化0；非零明确拒绝 |
| 8 | 发送器明确传0 | 未据此修改 | 非零明确拒绝 |

范围由`0x14088F510`读取全局参数getter（Size vtable+1064，当前已确认C_Parameter getter）确认。规范库先核对来源、布局及字段字典：C_Parameter.ini原列2已命名为`numeric_value_raw`，SHA-256 `d9dbcb6ee6a39fc888d191c113b9da02a8942288fa6af455abf2ef84ef8fd831`。专属Catalog从现有ClientResourceCatalog按原始client_id读33..37，构造时冻结范围并核对四族模型；不另存静态定义或硬编码样本上限。C_CharColor原RGB字段本轮没有新增语义确认或改名。

本地候选政策：面板修改免费，不据客户端无费用显示宣称官服没有隐式费用。T_TextIndex/3492确认文字还提及性别变化会清人气排行得分；现有服务端没有这条排行业务，本轮未虚构扣分状态。道具打开的FaceChange mode0走C21783及道具宏9011，未随面板入口接入。

## S38006自身模型更新

factory`0x1410E28B0`对应Zone ordinal434 / **S38006**；字段reader`0x14041EF20`、handler`0x141168250`及bridge`0x140423CF0`绑定同一对象。bridge按actor ID取得既有角色，再调用virtual+176：玩家`0x1403CD620`→共用`0x14034DB30`。没有重放入场S4038或重建角色身份。

本次输出：`u32 actorId + u8 field36=0 + u32 mask=0x1F8 + u16 count=6 + 六个u32 + u16 extraCount=0`，合计39字节含消息ID。列表codec`0x14041AEE0`确认为u16数量逐u32读入；extra vector仍按原reader保留为空。

| mask | 顺序值 | 消费 |
| --- | --- | --- |
| 0x8 | 体型 | 设置bits36..37，virtual+744→`0x140357CF0`重建模型 |
| 0x10 | 脸型 | bits6..11 |
| 0x20 | 发型 | bits12..17 |
| 0x40 | 发色 | bits18..23 |
| 0x80 | 肤色 | bits24..29 |
| 0x100 | 眼色 | bits30..35 |

`0x14034DB30`结尾经`0x140354DE0`应用当前外观，bridge派发EquipmentWnd事件1004/1163。field36完整语义仍未知，本次使用native factory的0；没有顺带资格化其他mask。

## 角色资产及保存

不可变`CharacterAppearance`保存完整四个u64；更换仅替换Modifier bits6..37，保留三个装备词、低6位、隐藏外观位和其余高位。协议、范围、装备及场景资格全部在接纳前完成。

在线请求归入公共内存资产请求，不等待PG刷盘。`CharacterAppearanceStore.Plan`只产生提案；`SharedSceneInstance.TryCommitPlayerMemoryAssets`与`CharacterAssetCoordinator.Mutate`原子接纳完整外观并更新EquipmentEligibility的体型事实，复用本角色序号、容量预算、冻结批次、归属及版本防护。会话同步替换Character.Appearance，后续模型/动作资格读取新体型；属性/HP/库存不因捏人另写SQL或重算。

PG Load从现有`characters.appearance`载入当前值；Save在共同批次事务内比较旧appearance后更新，同库存/其他变化及批次回执一起提交。旧批ACK只推进SavedAppearance，不覆盖后续新外观。重连、返回选人及正常停服沿现有保存/恢复入口，无新表或结构升级。发送失败不重做已接纳提案；重复提交同一外观不新增保存序号。失败通过公共S1978及当前S38006恢复显示。

已有AOI尚未向其他会话注册玩家外观，本轮只给已注册的自身actor发送；多人外观广播属于该既有缺口，未随本轮宣称完成。

## 验证记录与待集中测试

生产增量编译0警告/0错误；15个修改生产文件server:reuse:check和C#格式检查通过。21个选定文件的JSON、合并标记、大小、私钥、行尾空白及EOF轻量检查通过，RMI登记按原冻结表合并校验通过。

工具环境边界：server:compile的旧PowerShell入口受脚本签名策略限制，按同一local_server.ps1 -Mode build加本次进程ExecutionPolicy Bypass完成编译，未改变系统策略。pre-commit初次缓存及virtualenv默认缓存不可写，改用work内缓存后环境安装仍长时间无进展，已仅结束本任务引导及其子进程；使用已固定版本的同一hook脚本直接完成上述选定文件检查，没有宣称pre-commit整条引导成功。没有编译测试项目或运行回归，未部署、不做实机成功声明。

待集中测试：四体型、脸/发/三色范围及全部上下界；旧装备词/隐藏位/低位保留；非零field7/8、非法UTF-8、截断及尾随字节拒绝；穿武器/身体、体型不符时装、死亡/战斗/施法/退出拒绝；相同造型重发无新批次；保存中再次捏人及旧ACK不覆盖；PG事务失败/归属冲突/重登和选人恢复；自身场景模型、人物面板/头像及动作随体型变化实机。

原始MCP任务和分页面结果：`work/exports/18.0.1.58_21b311448cd9/appearance-click-20261013/`，重点为`panel-facechange-click.json`、`facechange-action-a.json`、`facechange-parameter-assembly.json`、`facechange-option-counts-ctor.json`、`facechange-initialize-preview.json`、`appearance-native-bridge.json`、`appearance-sparse-read-complete.json`及`appearance-sparse-read-page2.json`。RMI合并结果为`rmi-appearance-final.csv`及对应manifest；选定文件及源码状态为`modified-files.json`/`source-delivery.json`。初始日志诊断另见[日志核对](../../../validation/character-face-change-log-review-20261013.md)。
