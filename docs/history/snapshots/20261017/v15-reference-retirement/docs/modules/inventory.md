# 背包、道具与公共消耗


## 武器宝玉容器

当前type119使用服务端专用kind2容器，与普通装备、时装和主包区分；C58458/C54599复用公共PlanMove和资产提案，S7263发布独立原生缓存，普通库存kind2地址不能绕过宝玉资格。交换保留原实例，卸下满包拒绝，装卸共同重建永久属性；存档沿Archive原异步前缀。48种等级内定义装卸及9种等级拒绝已最小验证；非零强化/限时实例明确拒绝。字段、协议、迁移及运行状态见[宝玉接入记录](../history/implementation/combat/weapon-jade-integration-20261017.md)。

## 库存与角色顺序

Game维护唯一库存/容器、实例、数量与自然来源。公共创建/入包/扣物/货币/快捷栏入口处理移动、合堆、拆分、丢弃、整理、购买/掉落/任务/GM产物。操作核account/character owner、位置/实例、容量与完整兼容条件，不接受客户端生成模板或伤害。

普通操作先完整内存提案，必要Map结果共同完成后进入可保存前缀，Archive后台一次固定批次落PG。不能为每次移动打开SQLite事务，不在网络发送后重做已接纳入包；未知提交先解析原根。

## 使用、数量与箱包

普通C21783和带数量C5016分别按当前正文/目标上下文解码。数量入口已有即时个人货币等明确子集，但不是所有持续恢复/箱包的万能批量接口。定义按当前类型、宏图、施用/冷却、目标及资格预检，未知或混合未支持效果不扣物、不伪成功。

有限、无条件的最大HP百分比持续恢复药剂已接公共自身Buff入口：当前HP治疗药剂及两个限定版按物品期限5秒、效果周期1秒、每跳5%最大HP、组701共享2.5秒CD处理，复用Map公共Buff时钟与实时HP出口。不是另建固定回血表；混合条件/未知宏、公式恢复或永久恢复保持原资格边界。当前三种资料资格与五跳时钟最小复现通过，已完整发布，实际扣量/回血/刷新及重登待验，见[实现记录](../history/implementation/items/hp-percent-potion-20261017.md)。

开箱按当前经营/箱包定义、抽组/权重与实际实例创建规则固定奖励；素材/金币/所得/容量与领取来源共同规划，不能拿旧V15奖表覆盖当前经营内容或从C_DropItem缺项补造奖励。随机结果与防重根保存，ACK丢失不重抽。

当前货币候选246种中233种通过源码Catalog资格，包含24种LP券、146种普通/金色神域晶石；163种符合数量入口。LP按当前取得期限字段和V15启动候选，在公共入包时固定7天绝对截止，移动/拆分/整理/重登不重置，期限不同不合堆；旧实例缺取得时间明确拒绝，不能补一轮7天。到期bag清理由Map截止提示唤醒Game共同提案，Archive同批保存，无SQL轮询。首次使用/装备才启动的期限与限时装备仍有生产者缺口。

宏2916与8006分开：晶石按第一正参数选普通、否则按第二正参数选金色，两者共用角色累计进度，兑换券不累计。按用户指定本地策略，每个角色独立、每月1日北京时间00:00重置；策略复用现有runtime配置版本/快照。V15角色五档候选读取当前C_Level阈值/奖励，累计上限30000，跨档逐档发奖；余额满仍可累计，余额和积分都满则拒绝无收益消耗。每个新达档改发[角色系统邮件](mailbox.md)，与扣晶石、余额和已奖励档位进入同一Game/Archive保存前缀；背包满不阻止发信，领取时空间不足保留附件。用户指定奖励信永久保留、领取后可删，LP券在成功领取入包时启动7天期限。不发送会改到武器专精的旧属性23；原生积分面板尚未映射。

## 资产与Map联动

道具消耗/CD/长期恢复投影归Game，实时HP、临时Buff/职业资源、目标生命周期归Map。药剂、耗材施法与任务工具使用固定两域提案，双方Finalize前不发布半结果。在线HP不定时写库，不用旧Profile覆盖新伤害。

纯准备型自身/目标任务道具从资料读取准备技能壳，开始只预检并记录Map施用，S40994呈现动作/读条；到期后复核原实例/目标incarnation及中断事实，再共同提交扣物、CD、任务与目标变化，S63186清准备。计时来自注明来源的候选，不把原列37直接认定最终官服时长。

## 协议与边界

见[库存](../protocols/inventory.md)、[物品使用](../protocols/item-use.md)、[快捷栏](../protocols/hotbars.18.0.1.58.md)和[Buff](../protocols/buffs.md)。取得期限的type57背包消耗品已有公共实例能力；主包、装备、仓库/辅助组权限、其他期限/绑定/额外效果及完整客户端交互仍按类别核对。期限/积分及邮箱源码已随[完整五服务更新](../history/deployments/hp-percent-potion-mailbox-20261017.md)发布；本轮未重复执行期限子表升级，集中功能及实机验证仍待执行，原始研究见[完整证据与边界](../history/implementation/items/item-lp-dkp-20261016.md)。


## 依据与验收

源码、定向验证、运行发布与客户端验收分别按[模块状态](../project/status.md)登记。下列原报告保留样本、地址、算法、日志、失败和批次范围；本页不替它们新增验收。

- [ordinary-module-memory-20261013](../history/implementation/services/ordinary-module-memory-20261013.md)
- [inventory-organization-20261013](../history/implementation/items/inventory-organization-20261013.md)
- [item-batch-currency-chain-20261009](../history/implementation/items/item-batch-currency-chain-20261009.md)
- [weapon-box-opening-20261010](../history/implementation/items/weapon-box-opening-20261010.md)
- [five-service-game-equipment-items-20261015](../history/implementation/services/five-service-game-equipment-items-20261015.md)
- [quest-target-tool-preparation-20261016](../history/implementation/quests/quest-target-tool-preparation-20261016.md)
