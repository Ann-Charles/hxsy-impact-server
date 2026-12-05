# 御神兔真实协议：副本位移、耐久与3243闭环

2026-10-18。当前Impact .58，规范SQLite `impact_client_18_0_1_58_idx_f6ca849d0efe.db`；game SHA `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，index SHA `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。本批没有连接或新增V15参考。

## 真实身份与原问题

用户授权使用现有角色御神兔（2807，账号161）。登录器保存凭据仅在忽略目录内使用，没有输出密码/票据、重置密码、新建账号、创建夹具、改任务状态或GM击杀。首次登录：御神鞭131072、15级、3243 Active、副本622，已有宝玉130101及原装备。

原运行批五服务已恢复Ready，与上批保留的旧故障进程不同。本批先检查真实PID/hash/健康，再执行正常更新，没有沿用旧部署完成结论。证据主目录 `work/logs/20261018/quest-real-role/`，所有失败批次保留。

## 公共修复

### 缺失碰撞资源的同模型候选

当前S622明确声明 `S609.nif,192,192,V8,S622.smp`。规范库和当前包索引均没有S622主/辅助碰撞资源，已有S609完整主辅图，且S609自身声明同一NIF、同边界。原CanExecuteSpellMovement在无碰撞图时拒绝快鞭乱舞/猎影袭；救赎牵引已起手后也在WorldAction提交处失败。

ClientSceneCollisionCatalog只在请求的主辅图**都缺失**、模型同名基础场景有原声明、NIF及尺寸一致、基础主辅图完整且原点一致时选择基础模型碰撞对。原场景dynamic_block仍保留，不据内部SMP标签、相邻地图ID或任意无遮挡网格补齐。返回 `collision-model-pair-candidate` 来源诊断；这是显式服务端候选，**没有把客户端缺资源时的行为说成相同回退算法**。原字段和来源不改confirmed。

S609主图SHA `98126b498e70f3058ed291f422daf88c30ee6442860c261dab645cc7feb101f7`，辅助 `97867f693d04b7ad97f050e0753d495b859d8c33cba79d70bf6d25d6fcecec8f`；S622原三组动态阻挡保留。Map使用该图后，真实位移技能可起手/提交并进入伤害链。

### 完整装备范围包含宝玉

实际回天鞭出现起手后无结果，Game原拒绝为 `The complete equipped instance snapshot changed before resource validation.`，不是资源不足或数据库延迟。装备重建的七件贡献包含独立WeaponGem容器；PlayerWeaponResourceStore.RequireExpectedGear却只比较Equipment组0/1，因此抽中耐久消耗时误拒带宝玉角色。

新增公共InventoryEquipmentScope.ContributesAttributes，让重建与完整实例校验共用主装备、时装、宝玉范围；装备组0/1唯一性校验按Kind区分，不把宝玉group0算成第二套主装备。保留完整实例相等、职业/等级、属性与共同提交约束，没有跳过宝玉或忽略耐久。

使用御神兔真实库存/属性进行**未提交的纯耐久提案**：原七件贡献含宝玉，固定有效耐久抽签后正常产生武器耐久-1提案，输入快照不变；无数据库写入、虚构回执或角色归属。原真实拒绝与修后最小结果分别保留，整类现场耐久随机命中仍与纯提案证据区分。

### 拒绝诊断

ScenePlayerTargetSkillError将此前合并的ResourceRejected拆为血能/形态、职业资源、效果资格、位移等具体原因；客户端沿原拒绝包，不暴露内部实现。不改变实际资格或消耗条件。

## 五服务真实协议闭环

入口 `--existing-character-quest` / `server:quest:existing:protocol`，从私有HXSY_EXISTING_QUEST_AUTH读取**现有角色**身份。正常HTTP认证→Login/World/Zone原生RSA/RC4→初始化→场景移动/选目标/施法→NPC/任务操作，原生收包持续记录。没有本地兼容宿主替代五服务。

- `combat-run.log` 修前：52551/52552/52557/52561部分成功；52555/52556 ResourceRejected，52552另有位移WorldAction失败。
- `combat-fixed3.log` 修后：52555连续伤害、52552牵引效果提交；52556起手可用，第一次短窗口无伤害，不把它记为完整伤害通过。
- `full-run2.log`：正常13次技能起手将真实奎达HP23462降到0；52555/52556/52557/52561/52551/52552均收到真实伤害结果。途中用角色原有10534轻型HP药水，实际恢复包和血量上涨已收；未发药或改HP。
- 原死亡201分支继续生产113299/113287/113288/113289/113290、同地图落点/随从及出口；通过原gateway101跨图进入S002，Map初始化3243 Ready、目标1。
- 首次领奖驱动误将未选奖励参数写0，被服务器严格拒绝，任务仍Ready；修正为原生uint.MaxValue，从持久Ready继续，无重置/重复击杀。该驱动失败原样保留。
- `delivery-run.log`：原NPC10221开启3243奖励窗口，原59378操作交付；收Completed与后续窗口，接取3244。正常关闭并等待Archive Confirmed release，`native-025547/after.json`确认3243 Completed/revision3、3244 Ready/revision1、目标1。此后不再提交3244，留给用户继续。

冷启动后持久位置在副本中段时，原场景人口尚未激活；本批通过实际入口gateway1（47.3767/90.3083）生产首战。该同地图传送走场内更新，驱动最初误等World选人事件而超时，已改等真实首领出生。**副本中段冷恢复自动重建战斗检查点仍未解决**，本次入口绕回不是该能力验收。

## 体型证据与未解决项

当前真实S36124为biology41165、Picture71010、ModelScale1.5，原C_Biology `M071010$150`；模型配置BiologyList m071010基础倍率1.05，BoundInfo记录高度约3.303。前批后缀/100仍是显式本地映射。当前MCP沿reader→bridge→构造确认该float原样传到模型构造，基础倍率相乘；原件 `work/exports/quest-real-role-20261018/`。

用户补充“比角色更高，但仍小于预期”。这不能证明1.5已还原正确视觉大小，当前尚未找到额外放大来源；**体型问题未宣布解决**，没有按首领ID硬加2倍、抬高所有首领或把倍率发包当图像验收。实际客户端game/index与规范哈希一致。

## 检查、运行更新与当前故障

生产增量编译0警告/0错误，五个修改生产文件reuse通过；测试项目仅为本次真实故障驱动必要编译，没有全量回归或历史夹具。无数据库迁移、全量备份或全库巡检。新增驱动的中间编译/观察器参数错误保留在driver-build日志，不作玩法成功证据。

第一次正常排空/完整构建复制/启动成功，五服务Ready，此批完成上述真实玩法。第二次为宝玉耐久修复正常更新，旧批正常停服后复制成功，但新Game 3416的10秒冷启动期限先到，Map 26636随后启动超时；Gateway未开放。当前正常down仍有Map启动/排空未完成，不当作Stopped或持久成功。角色在第二次更新前已Confirmed release。

准备将Game启动期限改为60秒（模板和忽略配置），没有解除所有者/版本/未决操作约束。因用户此前对异常恢复明确要求保留现状，正在另行询问是否允许终止这两个新启动失败实例并恢复；**未获授权前不强停，当前不能写五服务Ready或再次重登通过**。故障快照 `start-timeout-inspect.json`、`start-timeout-normal-down.log`及管理器原失败记录保留。

本批前的模块、协议及状态正文在 `docs/history/snapshots/20261018/quest-existing-protocol/`。后续运行与画面结果应继续分开记录，不改写本段原失败。

## 授权恢复续记

用户随后明确回复“允许异常恢复并启动”。重新核对失败批次的PID、启动时间及实际DLL后，仅异常终止Game3416和Map26636；Login22188正常停止。Archive32252第一次正常停止因旧参与者尚无停止/异常登记证据而拒绝，原失败保留，没有将其伪记为Stopped。

原管理器只允许整批crash-retired，导致Archive必须等Game/Map登记、登记又要求Archive先退出。公共管理器改为显式选择角色，保持原身份、PID/启动时间、操作租约及独占运行租约检查，目标活进程仍拒绝。Game/Map各自保留原状态/hash的异常登记后，Archive正常停止；未清owner、删除回执或将crash-retired改成SafelyStopped。管理器必要增量编译0警告/0错误，实际两个已退出目标登记成功，存活Archive的负例拒绝且进程保持存活。工具不在server:reuse:check支持的src/server范围内，本次工具路径检查被拒绝，未记为通过；差异空白检查通过。

复用已经复制的完整构建，仅Game启动期限采用准备好的60000ms，依赖顺序启动成功；没有再次编译生产五服务、迁移数据库或重复领奖。认证管理健康确认五服务全部Ready、未决操作0；运行快照196文件均与完整构建匹配，6545–6548及6601–6605归属、Gateway HTTP健康正常。PID及hash只保留在本批运行证据，不作为稳定入口配置。

再次使用御神兔原持久身份执行正常原生登录：角色2807进入地图2；实际S13039和持久任务记录均确认3243 Completed/status1/revision3、3244 Ready/status4/revision1，目标1。正常断线取得Archive Confirmed release，随后五服务仍全部Ready。本次只重登核对，未重复领奖、重置任务或推进3244。

证据位于 `work/logs/20261018/quest-real-role/`：`recovery-authorized-before.json`、`authorized-termination.jsonl`、`recovery-login-stop.log`、两次`recovery-archive-stop*.log`、`recovery-retire-game.log`、`recovery-retire-map.log`、`recovery-manager-build.log`、`recovery-live-guard.log`、`recovery-up.log`、`recovery-files.json`、`recovery-relogin/`及`recovery-after-relogin-inspect.json`。原启动失败、停止拒绝和恢复负例分别保留，不改写为正常停服通过。

这次恢复确认运行可用和任务进度未回退，不增加体型画面验收、实际随机耐久命中的技能验收或副本中段冷恢复验收；这些边界沿用前述记录。
