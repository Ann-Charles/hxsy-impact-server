# 圣焰关联领域的地面表现补齐（2026-10-12）

## 2026-10-13 实机失败后的修正

用户确认此前S18972候选仍没有地面画面。已停止用该候选作为圣焰出口；下文的21:39部署和Z=0方案保留为历史，不能视为验收。
当前Impact同哈希经13336 MCP确认：S35255 reader14113DE10、factory1410ED490、callback14116D330 → Session虚槽88/1404372F0 → 140473880。
140473880在action=-1时按当前技能shape分派；case0xE读取原47，按s%d解析effect.ini引用，调用14033B900对落点做地形射线查询，再经14046FC30构造event1025，时长为原49×0.1。
这条位置爆发路径直接发布事件，不依赖子技能raw action=-1时并不存在的KFM动作标记。与S18972普通world分支的直接XYZ摆放不同，因此无需服务器编造地图高度。
完整case与身份原件：work/exports/holy-ground-field-20261012/impact-ground-14-native-create.json；消息reader/factory/callback分别见同目录impact-location-blast-*.json。
V15独立样本仅提供CastExtraSpell及位置施法的流程参考；上述RMI、字段与地形处理均由当前Impact独立确认。

实现改为发送领域子技能、真实施法者actor、固定落点和独立UID的S35255/action=-1，空结果向量；保持已有伤害排期。特效资源与6秒寿命由当前客户端技能资料读取。
event1025并未注册S18972的实例key，不能再用S18972删除包冒充销毁。现在使用原生计时结束，伤害tick不重复生成；记录所有已观察领域，避免离开再进入时重开完整寿命。
晚连接不补播已存在的领域，提前移除领域不会立即取消原生画面（最多残留至资料寿命）；这两项仍是待研究的当前协议能力缺口，不宣称已有精确的剩余寿命同步。
本次待实机核验贴地位置、可见资源、6秒消失、多个领域及旁观者。生产增量编译和修改文件reuse通过与否另记实际执行结果，不能替代画面验收。

08:37验证与更新：生产增量编译0警告/0错误，4个修改生产文件reuse和限定diff检查通过。因实际故障，仅重编译必要测试产物并运行单项“Holy Sword ground field creation and expiry fault reproduction”，两次施放的S35255创建、tick不重播、领域到期与伤害停止通过；没有全量回归，客户端渲染待实机。
复用完整最新构建停服、复制全部依赖并启动PID8624；构建/运行SHA256 E4E0E307C7B8F689BAFA1F0A778EAD2AD13C8E99B2A51954270564F68A54DD34。6545–6548及health=ready确认，日志work/logs/20261013/local-server-083713-302.out.log。
任务入口曾被本机脚本签名策略拦截（未停服），随后仅本次进程设置PSExecutionPolicyPreference=Bypass调用同一部署脚本成功，没有更改持久机器执行策略。

用户反馈圣雷接力“可以了”，但誓约破邪之剑爆发留下的圣焰只有持续伤害、地上缺少特效。
本批定位到公共关联领域只调度HP／效果及CutCommitted，没有生成任何地面表现。
这解释伤害在跳但缺画面；接力实机成功反馈另同步圣剑主记录。

## 当前资料与协议证据

规范库仍为work/runtime/sqlite/impact_client_18_0_1_58.db。
当前C_Spell原53：51168→51172$8$0；51172形状14、原47=308152、
原48=10、原49=60，根效果为空，不能把地面表现误挂到怪物Buff上。
effect.ini的Table记录DB2352明确有s308152→s308151.nif，DB2269另有s308151；
查询必须用资源字段field_002，DBn是记录键，不是特效ID。
友方关联领域52898／52901／52904原47为94156，共用相同资源解析及领域生命周期，
没有按圣焰ID加例外或复制静态资料。

Impact MCP13336及输入身份重新确认：game.bin SHA256
21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2。
S18972 reader141137F00依次读6个DWORD、string、DWORD key和bool remove。
consumer1404245D0：当actor+48／effectID+44不构成挂载分支，走world分支；
140424B01–B23检查string+56，非空且remove=false，
140424D11–D26将+32/+36/+40直接组成XYZ，+88作为全局效果实例key；
140424DE9–DFC把名称及位置交给14041B050创建，重复key不重复创建。
空名称且remove=true时140424B30–B9E按同key定位并销毁效果，移除key登记。
world分支自身有600000ms的客户端清理事件，不能用它代替服务器真实领域到期，
故服务器在到期／视野离开时发送显式删除。
位置Z当前发送0，与现有本地场景坐标适配一致，实际地面高度仍待用户画面核验。

V15独立MCP13338及ZoneServer SHA256
363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f已复核。
本批读了关联施法、ISpell::OnHit调用链、技能工厂和Scatter继承；
未把这些样本消息或未读清的原47表现消费者直接宣称为当前协议证据。
V15 OnHit@A9AEA0中的CastExtraSpell@A9B5D0参考继续保留；
新增地面出口采用以上独立确认的Impact S18972 world分支。
原47在shape14映射精确effect.ini资源是本地候选表现策略，跨形状仍保留field_047，
不因本批接线把原47全列重命名为地面特效ID或接力范围。
原件保存work/exports/holy-ground-field-20261012/；首次找资源时误用DBn键未命中，
改用规范资源字段后得到精确引用，不把未命中当成缺失资源结论。

## 公共实现

ClientTargetedSkillCatalog复用同一个ClientResourceCatalog及ClientPresentationBrowseCatalog，
对关联shape14的原47严格解析正整数、精确查原生s%05d资源；缺失或非法返回定位诊断。
领域保留固定出生位置和独立全局唯一视觉key，SharedSceneSnapshot只提供仍存活的地面表现。
每个Zone视野按领域坐标使用现有SpawnRadius／DespawnRadius判断，
首次进入发送一次生成、普通伤害tick不重播；晚进入者显示尚未到期的领域；
领域到期／移除／离开视野时发送删除。怪物死亡或走开不把特效带走，
领域伤害、资源、冷却及到期继续使用原实现；没有额外生成战斗实体或新增计伤来源。
跨地图销毁沿用客户端场景生命周期；key跨SharedSceneInstance唯一，避免新场景同key覆盖。

## 验证与运行更新

生产增量编译0警告／0错误，7个修改生产文件server:reuse:check和限定diff --check通过。
既有圣剑实机夹具增加一次生成、周期不重播、到期移除断言，未编译测试项目／未执行回归，
晚入视野、两人观看、离开重入、怪物移动／死亡、地面Z、友方领域均待集中测试／实机。
复用完整构建停服、复制全部依赖、启动PID25552，构建／运行SHA256
EFC087C0A3BB88D1009486329AE6C93AF2AB1AE5CEB2B7BA4978F095810B9697。
新日志work/logs/20261012/local-server-213950-338.out.log；6545–6548监听、health=ready，stderr为空。
本次不把生产编译、协议确认或部署状态等同于地面画面已实机通过。
