# 接取任务后的同图位置控制器重置

> 后续实机发现本版停止包遗漏自身位置标识，接取传送后不能移动；已接续修复[停止/强制动作标识冲突](quest-transport-motion-epoch-clobber-20261018.md)。本页原离线通过和更新事实保留，不作为完整移动链验收。

2026-10-18。用户最新纠正3244“阴影与诅咒”为接取后自动传送，非追踪点击传送；服务端范围不变。撤回[上一版寻路终点匹配](quest-scripted-navigation-20261018.md)，保留原失败、验证及部署记录。没有客户端或规范SQLite修改，未连接V15。

## 当前证据

远程Impact MCP `192.168.1.9:13336`本批已预检，模块game.bin、base `0x140000000`、完整SHA256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`一致。当前规范索引SHA256 `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。原始job47/48及`click3-position-reset-native/codec.json`在`work/exports/quest-tracker-transport-20261018/`。

实际用户点击的C46982 Source345.94193/486.95776、Target378.25/499.75；不是约克NPC557.948/228.493或剧情区域557.156/231.398。这是路径中间点，没有任务编号，不能把它当作最终NPC目的地。撤掉生产中的静态坐标筛选、Game猜测资格、ContinueNativeMovement及有界诊断；普通移动回到Map原路径。C44970原生任务NPC专用入口独立保留。

规范任务3244接取MC为`Event_TriggerEvent 33 1 0`；S002/event33条件`Event_If_MissionCheck 26 3244 13`，动作`Event_Transport 2 33 0 53`。御神兔2807真实PG记录为3244 Ready、event33 step2/Completed/termination0；事件已经执行，不能用没派发解释。原SourceMode53保留追溯，未确认官服完整含义。

本次确认Zone ordinal420/S64633：factory `0x1410E94D0`、reader thunk `0x1408DA3C8`→`0x1408DA3E0`、handler `0x14116C1A0`→bridge `0x140425430`。载荷为float32 X、float32 Y、u32自身位置重置标识，无actor ID。消费者清pending移动缓冲，重置player+2768控制器，应用落点并清移动命令，写player+2568；C46982 Field28回显同一字段。原S65238只更新actor缓存XY与确认计数，不替代控制器重置。线格式与消费者见[移动协议](../../../protocols/movement.md#s64633自身位置控制器重置)。这说明原同图传送出口缺少原生控制器重置；实际画面是否完全恢复仍待接取实机。

## 公共实现

- `MovementPackets.PositionReset`编码当前S64633，独立于普通源XY确认；不把actor ID写进本包。
- Game的普通同图ScenePlayerTransport与C44970共用位置重置编码，保留原Map时间、场景/实例及共同提交，落点与Location沿原异步保存。
- MapGameBusinessFacts携演员MovementEpoch，位置提案同时给PositionEpoch。共同准备验证下一标识、准确演员与坐标，Map安装落点/标识并停止旧动作；仅epoch变更同样属于Map变更，不能绕到角色单方完成。
- 原生C46982在Map按回显标识资格读取位置。旧标识不能覆盖已安装落点，会重发当前S64633与Stop；正确标识继续移动，普通源坐标ACK保持原样。

标识按每次重置递增是本地防旧包策略，不宣称官服分配算法。它属于本次Map演员，不进业务PG；新演员初值0，客户端若仍携旧值通过当前重置恢复。没有移动专用查询、逐包写库、轮询、任务ID白名单或提前解锁3276。边界溢出保留显式失败，不静默回绕。

## 最小验证

生产增量构建0警告/0错误；15个修改生产文件reuse通过，无字段DDL。测试项目仅为本故障必要构建，没有全量回归、夹具或新测试身份。

从御神兔真实PG历史来源读取原图/角色资料，在离线Map模拟中验证原区域22/SourceMode0与区域33/SourceMode53两类传送，均经实际Map reservation、Validate、Install、Confirm：S64633 XY/epoch位模式、共同位置安装、旧epoch移动拒绝且落点不变、新epoch移动可继续、旧位置提案重放拒绝、缺标识拒绝及epoch-only分类通过。该模拟没有登录、接管owner、重放真实任务根、改PG或发奖励，不能冒充客户端画面或跨进程完整接取通过。

初轮验证只从活动来源取图，已完成event33被正常过滤导致未覆盖传送，失败保留`accept-minimal.log`。改为读取实际持久历史来源后，`accept-minimal2.log`通过，两条重置输出见`accept-minimal2/npc-transport-proposal.json`。现场其它生成器资料缺口保留诊断，未为本次验证放行或修改。

证据集中在`work/logs/20261018/quest-npc-transport/accept-*`。旧副本组件测试仅同步位置标识契约，本批未运行。当前角色任务根已完成，更新或重新登录不应自动重放；重新接取场景需通过通用GM任务重测按用户选定范围退回，保留既有奖励。

## 部署与实机

常规五服务完整更新完成：正常排空、完整构建及依赖复制、按序启动，五服务全部认证Ready。196文件hash与构建一致（Archive54、Login15、Game58、Map52、Gateway17），6545–6548/6601–6605九个监听端口与角色PID匹配，6545 HTTP health返回ready。无异常强停、DDL、真实角色任务写补丁或重复业务测试。准确运行快照、身份、日志与文件hash见`accept-pre/post.json`、`accept-runtime-proof.json`及`accept-health.json`；不依赖旧批PID。

当前尚无新构建下重新接取3244的真实客户端结果，不记为任务实机验收。用户随后明确授权通用GM重测，实际执行如下。

## 御神兔按授权重置

用户选择“现在重置，保留奖励”。通过GM HTTP→Game Management→Archive通用Preview/Apply执行，角色2807/账号161，根3244、保留已交付前置3243。预览无阻断、无物品/Buff/冷却回收，既有后继尚未接取，因此实际撤回列表只有3244；未开始的未来任务不造新记录。

操作单`e5e17e06-c86f-4496-9f48-0c7e435f5bd6`，2026-10-18 13:35:38 +08:00提交，assetVersion895。提交前原任务3244为Ready；提交后3243保持Completed/revision3，3244进度、目标、接取来源及含已终结记录的图进度均清除。正常离线owner保持释放，没有踢人、强清owner或重放奖励。

本次实际开发PG的前后只读快照核对：16级/经验10140、货币账本、全部库存实例/数量/容器未变；profile与progress只清除3244追踪槽，其余字段一致。第一次整行比较把预期的追踪清除也视为差异，随后限定只排除QuestTrackingSlots再逐表核对通过，未修改资产以迎合比较。原GM角色详情GET503，未依赖它的缺失结果；管理预览/执行正常。首个POST遗漏X-GM-Action而被403拒绝，补正确本地管理头后预览通过，没有绕过管理门。

完整selection/preview/request/result、前后只读状态及verification在`work/logs/20261018/quest-npc-transport/accept-retest/`，读取脚本仅在`work/tmp/quest-accept-retest-snapshot-20261018.ps1`。本批无源码改动、额外构建、回归或服务重启。角色已可重新登录并正常接取3244验证原接取事件；尚未执行该实机步骤。
