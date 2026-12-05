# 圣剑普通释放与离线地图迁移验收

2026-10-20。目标保持21职业全技能逐项木桩通过，覆盖左右专精、专项和合法条件；不打Boss，保留真实身份与业务数据。本批新增圣剑右路52601裂地重斩的普通释放一项，累计636纳入、170通过、0当前失败、466待验或复验；132专项和438来源待核另列。1222个Key、509来源行和183条历史记录保留，不把普通master通过扩大为满蓄或隐藏变体通过。

## 原入场失败

095在Role.EnterZone等待入场确认时结束，尚未返回Connect，未创建目标、未发技能输入。原frames/receipts/验收输入为空，角色实际正常释放Confirmed28/v256、无owner、lease0。这是入场失败，不登记52601技能失败或通过；原件见`work/logs/20261020/skill-release-holy-right-direct-095`及`work/tmp/holy095-zero-skill-input-and-confirmed-release-audit-20261020.json`。

原位置是1251/S1251。使用同Core和规范资料的只读最小复现，地图原43向量的59940在公共效果资格处拒绝`effect-event-header-owner-unavailable`。当前源是Kind1、事件14、死亡减六轴15%至多5层的说明；放开事件14后仍有0x40生命周期门，现有事件运行入口也不支持死者owner。没有据此放宽名单、忽略地图效果或宣称副本死亡事件已实现。地图3的效果向量通过相同公共资格。

## 公共迁移及真实数据

新增闭集离线管理预览/提交：管理身份进入Game，核在线scope与未决原业务；Archive在单个物理事务内锁角色、核owner缺席/lease0、保存前缀已确认、当前epoch真实冷释放Confirmed来源、无未决业务或传送，复算源及PlanHash，再以原epoch/version/prefix作CAS。目标复用当前map→scene、公共entry/position和完整地图玩家效果资格，不接受自由XY。共享instance0与首个合格位置是明确本地管理策略，不称官服出生点算法。

提交仅保存位置、递增一次资产版本和记录固定请求回执；复用CharacterLocationStore同事务保存，时间严格递增，未成功则整体回滚。保留原OwnerEpoch及全部原释放回执，不伪造新Confirmed、不清owner、不构造Map actor或任务传送。仅Preview是Archive只读操作，Apply复用公共业务根的Committed/Resolve/Confirm，专属离线CAS自行推进version。

真实圣剑账号5535、角色2967：原28/v256、map1251变为同epoch28/v257、map3/S003；Profile、Inventory、Currencies及原Road/专精通过源与新鲜快照逐项核对保持。原请求`9cac864b-2f0e-4d57-9ce9-ba5bb5254d88`再次提交实际返回Replayed=true，位置含时间、Plan、CommittedUtc和version均不再改变。同Guid/Selection/PlanHash仅改reason的真实反例返回409；前后新鲜只读Profile/Inventory/Currencies和29/v261/Confirmed一致。该负例观察器不含Location，不额外声称独立测过其位置；fingerprint先拒属于结合冻结源码的解释。

独立实际审计36项通过，见`work/tmp/offline-map-move-actual-review-030-20261020.json`。原件在`work/logs/20261020/retained-holy-map-move-029`及`retained-holy-map-move-negative-*-030`。其它owner/stale-plan/未决根等门完成源码独审，未冒称全部网络负例或故障注入通过。GM HTTP新端点已接源码及编译，本批实跑的是准确Game管理控制入口，未重启无关GM进程或验收其页面。

029产品必要增量构建0警告/0错误、9个修改服务端文件reuse通过；五服务按公共dev-stop发布完整196工件并核对准确身份、健康、依赖和端口。首次029验证工具构建的int/uint与nullable两处错误保留，修复后的030必要工具构建0警告/0错误；未重复产品构建、未运行全量测试。显式升级只添加本次所需管理请求回执表，不在登录时迁移，也未新建测试schema、夹具或备份。

## 096实际普通释放

新会话从28/v257正常取得29/v257，map3入场确认成立；普通等级85、右路、左右专精60/XP0、空加点，Road原序40/39/38/47/56/41/42/43/52/61保持。52601真实正登记rank88，唯一C59811请求末控制字1；当前selector8主技及单一来源变体51164由规范Catalog核定，51164只是来源，不是本次施放。

实际S40994为`22A079CD00000000000000000100`：正常prep0/context0/1,0，原始源准备300ms另存。动作2123、cast2；完整当前Motion末End1500ms、最后hit769ms及尾窗成立。输入前最近本人S8034为624，既未假设0，也未要求或强制满1000。三正结果合109402并观察到同额目标HP变化；这证明本次普通释放和结果，不证明官服精确伤害公式、满蓄耗条、全部Buff/控制或图形模型播放。

角色末实际Confirmed29/v261，无owner、lease0。真实原件见`work/logs/20261020/skill-release-holy-right-direct-096`。后续重复请求负例前后又通过公共只读快照核对同一29/v261；入场快照与之后持久读取分别保留。

## 审核、表格与接续

新增独立`typed-direct-normal-release`版本：精确control1、当前完整selector8家族、真实正登记、14字节正常InstantStart、唯一master动作、无变体输入/动作/结果、完整Motion结束和真实自身资源前值共同成立。冻结worker用同字节Core、规范SQLite和冻结导出器完整重读Catalog/Motion/KFM并逐值比对，再复放原生审核。4个正控制和22个审核拒绝反例通过，含同步伪造RawFields与变体并重签仍被规范重读拒绝；它们不是22次网络战斗。首版反例检查器对提前拒绝文案预期过窄的失败保留，第二版只修检查器预期，未改原件、正式审核或业务门。

唯一批准的工具版本为`e4f3af30319aeb8eba5441a5349fe5eff8a9519dd844f11293565a969bcfcd14`；批准的是公共审核能力版本，不是职业/技能成功名单。旧inventory、899/bc88末档策略、Road45ea/1aa冻结合同及所有历史记录原字节保持。正式审核与实际正反例证明分别为`work/tmp/skill-release-holy-right-direct-096-52601-direct-normal-review-001.json`及`work/tmp/direct-normal-096-actual-boundary-checks-002-20261020.json`。

本项通过后立即保存原《职业技能释放验收.xlsx》，新增1条记录成为183条、累计170通过，保存后核对全Key/状态/来源及133公式、错误单元格0。随后仅补齐当前职业“圣剑”和准确位点，按同一导入链保存，未再次入账或增加通过数。两个实际保存点分别冻结保留，最终新鲜只读导入并检查进度与52601行。最终汇总及工件绑定见`work/tmp/skill-release-holy096-final-proof-20261020.json`。

接续先重读真实归属和Profile，再推进圣剑52602、52605、52606及其它合法条目。满蓄/keyup和隐藏变体、52608材料、奥义真实学习、62009目标合法浮空以及其余职业仍分别验收；不删除旧待复验项，不重跑仍有效的旧通过。59940/event14未实现，完整被动、召唤寿命、全部数值公式与GUI仍另列，21职业目标尚未完成。
