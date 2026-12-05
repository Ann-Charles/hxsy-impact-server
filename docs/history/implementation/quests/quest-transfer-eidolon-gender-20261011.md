# 任务传送、源神阶段奖励与体型事件公共接线

日期：2026-10-11。当前实现了公共传送事务、自动 World/Zone 交接、简单自动入口区域事件、
`RewardEudemonLevel 0 0` 的角色阶段状态及四体型事件分支。**3243 整条场景仍未接通**：
真实 TCP 联测发现 S622 首领生成器的出生/死亡图还有公共能力缺口，现于接取开窗及事务前拒绝，
不提交任务或位置，也不把玩家送进无法推进的实例。以下明确区分能力验证与完整任务验收。

## 样本与证据

全部 IDA 查询经过各自 MCP，开始前握手检查并在同端点核对模块与输入 SHA-256。

| 样本 | 端点 | SHA-256 |
| --- | --- | --- |
| Impact 18.0.1.58 game.bin | 13336 | `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| V15 ZoneServer | 13338 | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` |
| V15 MissionServer | 13339 | `b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b` |

规范资料仍为 `work/runtime/sqlite/impact_client_18_0_1_58.db`，资源索引
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
本批没有新确认静态列语义、没有规范资料库迁移；区域读取保留原始字段/序号与候选解释。
当前 Node V.23 来源哈希为 `918f251b96c97b69822732c644e1ffd1a4f71dedf352d7ed596694db27f4cbc7`，S622 来源哈希
`5a4b01b90216720dfc71557ba0c51b33509cbd52b87871ebc3820b5cf350726b`。
原始 MCP job/result、失败现场与定向验证日志均位于
`work/exports/18.0.1.58_21b311448cd9/quest-transfer-eidolon-gender-20261011/`。

### V15 已确认的业务参考

- Mission `MC_AcceptTPA 0x551CE0 → TC_TPA 0x55C540`：接取命令保存 map/area，交给 Zone 传送。
  `TC_Event_Transport 0x55C970` 另处理随机 area 范围及迁移参数；本批只接确定落点、随机范围0的子族。
  Zone `TransportCharacterToArea 0x5F8980` 调用 QueryEventArea、SetValidCoord、CheckNodeLimit、CharacterMigrateNode。
  该复杂函数只完成调用链检查，未还原完整组队/私有副本准入。
- Zone `LoadNormalArea 0x89CBA0` 的汇编显示：第二/三列建立 area/geometry 关联，第一列编辑器行号被忽略。
  因而**不能把 normal_area 行号当成事件号**。早期候选代码曾这样关联，已在本批联测前修正。
- Zone `LoadGatewayTargetID 0x89D6F0` 建立 geometry 对应的事件/触发类型列表；
  `CGatewayArea` 构造 `0x9AE090` 与 `TestIn 0x9AEA60` 使用中心及半径作圆形检查。
  当前13列简单自动入口子族据此接候选生产器，其他触发模式/标志返回逐区域诊断。
- Mission `MC_RewardEudemonLevel 0x551520 → GainReward 0x48BE90` 发 `gain_eudemon_level`；
  Zone `TC_GainEudemonLevel 0x8FA120 → SetEudemonLevel 0x9F0510 → InvokeEudemonLevel 0x9D50D0`
  保存阶段并通知属性1045。V15 的阶段0还维护效果45292与收藏评分，阶段3/4依赖实际源神对象；
  **这些副作用和拥有/召唤链没有因本批阶段状态写入而自动算作已实现**。
- Mission `Event_If_Gender 0x54B2E0`：37/38/77映射体型0/1/2，读取 ModelModifier 位；
  `If_Gender 0x54D450` 使用体型位集合，并非简单男/女二选一。
- Mission `TC_Event_EquipOn 0x55E7F0 → Zone Mission_TC_ChangeEquip 0x8EFF80 → EquipItemsFromInventory 0x9EB4A0`：
  装备已经持有的模板，不是发放物品。装备内部复杂函数未完整反编译，当前适配复用已有移动、资格与交换事务。
- 新发现的后续缺口已有参考：Mission `TC_Event_GiveBuffToTarget 0x55F690` 将13/14/15/31
  路由为自身/队伍/指定生成器/群体，永久期限-2保留；`TC_Event_KillMonster 0x55FF80`
  调用 Node KillMonsterByTID。这里只确认 V15 路由，未声称完成 Impact 的对应群体效果和脚本清怪出口。

### Impact 已确认的当前映射

- S4038 `+176 → 0x141086DC0 初始化+168 → 0x1403C3970 PlayerData+2188` 是源神阶段。
  S57191 `0x140415A50 → 0x1403F2090 → 0x1403D8610` 的属性1045更新同一整数槽；
  属性1046更新原人物状态标志。源神阶段0不能再被当作异常进场/死亡哨兵。
  JSON仍保留旧 `PacketField176` 键以兼容既有档案，业务新增 `EudemonStage` 访问器；+178的
  SurvivalGhost Mode 独立保留原校验。成长、重建、主武器、普通战斗和进场共用修正后的阶段资格。
- `0x1403C3970/0x1404ACE56` 的32字节外观块+24、位36..37对应四种当前模型体型。
  当前 S002 event38 使用37/38/77/78四分支；78依据当前第四模型与资源分支作候选对应，
  不能说V15已经支持78。
- World S23181 reader `0x141190670` 为 u16/u32/u16/u16/u16；
  `0x1404188A0` 非零+42分支保留迁移界面、加载目标图并设置自动选角。
  S60647完成 `0x140418DF0` 读取 `0x1403301B0/0x140330C80` 标志，选择保留的角色再获取 Zone 票据。
  当前新包采用 `(world=1, character, map, mode=1, reserved=0)`。
  自动传送仍走原始 World 所有权、清理完成、完整新列表、票据链，绝不借用同账号其他连接。

## 实现与事务边界

`AcceptTPA`、`Event_Transport`、`Event_If_Gender`、`Event_EquipOn` 按宏/资源类别接入，没有任务或物品ID白名单。
`SceneTransferStore` 在原任务事务内共同保存任务、落点和传送待处理记录；业务schema22新增
`character_scene_transfers`，到达目标实例后完成记录。提交后先保护新位置，再发布；旧 Zone 保存位置和
Dispose不能覆盖目标。发送失败不重做任务奖励。

本地任务准入暂按角色隔离实例；普通事件返回共享实例0。这是**明确的本地策略**，不是根据未确认
Node标志推断出来的官服队伍/频道行为。入口采用既有 Catalog 和场景运行时，未重写生成器或复制资料。
简单入口区域穿入后通过既有持久事件生产入口排队，复用场景事件执行器、条件、调度及待处理记录。
跨图传送只能出现在分支末尾，避免切图后丢弃仍有语义的动作。

自动请求信号唤醒 LocalServer 正在等待的 RC4 读，保留同一次读操作，不取消并重新开始解密。
两个任务同时完成时先检查传送信号；原 World gate 保护旧清理、新列表与重新选择的顺序。

阶段0状态奖励和任务奖励共用一次事务，提交后通过公共 PlayerProgressPublisher 发当前1045。
体型条件也同步接入任务场景与道具事务条件入口。装备事件复用 InventoryStore 内部移动事务，
缺少模板不发物，已经装备的模板不重复交换，发布和属性重建走公共入口。

## 同类覆盖、定向结果与剩余阻断

规范资料中183份 AcceptTPA 指令，**180/183落点资料资格通过**；这不是180条任务完整可玩。
3份阶段0奖励为2744/2952/3243；2952另有 get_spell 缺口。全部8份阶段奖励的3/4及其他参数
仍需源神对象和技能生命周期，不冒充整族已经完成。体型事件资料共13行、9个场景，当前完整
event38四体型分支已验证，其余事件仍受各自完整图的能力资格限制。

`server:quest:travel:check` 只运行五个直接相关组：公共传送/源神阶段/体型，原 World 清理与重进场，
既有任务场景事件链，任务交付升级/属性/后继接取，奖励实例族。独立构建与最终结果见下方。
新增验证包括：

- 接取前识别未合格生成器，确认没有任务/位置/传送记录残留；传送事务提交与失败回滚。
- 角色实例隔离、目标图初始化、S622实际 gateway101 生产事件并提交返回S002。
- **隔离 Ready/本人死亡记录夹具**下，3243真实NPC交付、1045状态包、持有物品装备、
  3244实际开窗和接取、同连接及重连。此夹具没有验证 S622 真首领出生或实际战斗。
- 当前 event38四体型均只执行一个装备分支；缺物不创造、已装备重复执行不改变实例。
- 实际 LocalServer TCP：无客户端请求的信号唤醒、原 World 新列表、旧会话释放、
  新票据重入目标图及旧 RC4 通道清理。原生客户端自动选角/画面尚待实机观察。

主动发现的3243阻断：S622 gateway1依赖生成器1/3/5，其中1/3未合格。
首领1出生205引用指定生成器永久Buff、后续事件；死亡201引用按模板清怪、群体Buff、延迟事件，
还有返回/首次战斗挂钩。生成器3另有交互事件资格。既有完整生命周期检查阻止它们变成缺失副作用的
假成功生成器；当前接取前诊断为 `map=622,gateway=1,event=1:unqualified-generator-lifecycle=1,3`。
下一批应按**生成器/群体Buff、脚本清怪、消息/演出及事件图**补公共生产链，不能按首领ID跳过出生/死亡钩子。

源神阶段0的45292/2072副作用、收藏评分和3247的阶段3/RewardAddElf/get_spell仍明确待接；
其中旧样本45292不能仅凭ID相同直接作为当前绑定证据。没有修改实际玩家任务、物品或完成记录。

## 最终验证与运行

最终 `server:quest:travel:check` 五组全部PASS，编译0警告/0错误；29个修改服务端文件
复用检查PASS。日志为 `final-admission-tests.log` / `reuse-final.log`，此前失败整链现场保留。
没有静态字段确认，未启动数据库全量字段检查；未运行全量check/全量测试。

部署前发现运行已被另一批更新至PID36068/BF52DD6F…且业务schema22已迁移，先复制
实际运行DLL进行六组直接验证（五组任务链加通知组），全部PASS，结果留在
`running-artifact-targeted-tests.log`。随后补齐开窗前的实际场景准入诊断，重建并重跑五组，
再次核对原指针、进程、四端口和测试DLL后，按授权部署最终固定产物；保留同批其他有效源码。

2026-10-11 16:51运行更新为PID38140，DLL
`work/runtime/server/f86893756e2241a898bb3595ff3902ba/Impact.Server.dll`，SHA-256
`A11219AC344FDFD8FBDF61F5885CE16DFCF6711F0973BB7B6F2209251BB1F6EC`。
SQLite备份 `work/runtime/sqlite/backups/impact-before-quest-transfer-eidolon-gender-20261011-165100.db`；
部署时数据库已经为schema22，没有再次迁移或覆盖档案。16:51:13启动后健康接口ready、
6545–6548全部归属PID38140、stderr为空。核查实际角色2仍为等级9/XP2040、阶段-1，
3239/3240/3241/3242均已交付、修订2/5/3/4，没有本批传送记录或测试夹具写入。
玩家可以重登更新后的服务；3243仍会明确提示场景事件未接通，原生自动切图视觉待实机。
