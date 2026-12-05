# 专精经验独立公共入口与保留角色原生验收（2026-10-20）

本批实现`/gm expert-exp <精确正增量>`，并用既有真实镰刀角色完成一次独立原生经验会话085。请求221,216,236,903，右分支从60级、余量33,591,150到90级、余量0，实际全部计入、舍弃0；正常Confirmed为epoch44/version259、owner不存在、租约0。本批`Records=[]`，不新增任何技能释放通过；图形客户端页面不在验收范围。

## 公共实现与执行来源

命令沿原生GM聊天进入，正的signed64参数、开放等级、所选主职业分支、合法余量、溢出、资料终端及无变化均有集中资格检查。Game资产权威独立规划专精回执，复用Game/Map共同完成、公共技能替换/已学状态/属性刷新及Archive固定存档批。Map只接收实时所需投影，不另持专家经验权威；普通经验路径保持，不乘普通怪物经验倍率，不附加角色经验、升级奖励或掉落。

当前Catalog从绑定Impact的C_Level原52列逐级取阈值（原client_key为专精等级+1），C_Parameter1166给开放等级5；零阈值终端按现行本地候选上限99处理，不能冒充官服公式。实现支持正增量跨级、终端实际计入/舍弃回执，但本批没有实测已到终端、溢出、非法余量或资格拒绝。

实现原补丁`work/tmp/weapon-expert-increment-public-entry-implementation-20261020.patch`（88f5d077b736cb924914fcd26119f6c78bed7393f00e9a58e610c1fa8642a9bd）保留。产品fix023必要增量构建0错误/0警告、32.47秒，并由root完整发布；独立经验工具fix024必要构建0错误/0警告、26.72秒，522来源。构建和发布各自独立于下述实际会话证据。

| 执行身份 | SHA-256 |
| --- | --- |
| 实际产品Core | `333be411a5ce59c66e3b174e218b5b5d8e53032199fc3e9f499c0366c41b109c` |
| 实际Game | `3b4de1e6ef78e8f4576a8e1791f035a23d757ce0314c2f612dcce87d2427163d` |
| 实际工具DLL | `e451ffba84b97bcbf65b7da0a0a5bcb25aa5b9f6eb95c302f55a3d56868bbb4e` |
| 实际执行wrapper | `218ce29d930160f1db07a294e7afc13dc0d250e58832b3025640b001f95c63fd` |

关键公共链45份源先与实际023产品/024工具来源清单逐字节核对，再按内容哈希冻结于`work/tmp/expert-exp-085-executed-sources/<SHA>/`；另冻存3份HP协议源。实际wrapper也已在修改未来入口之前按218ce哈希冻结。独审绑定这些不可变副本，未来修改当前源码或wrapper不会把旧会话解释成新实现。

## 原生会话、保存与保留

使用既有账号5528、角色2960、主职业2048、已选右分支1。runner仅`readExistingOnly`加载；不准备分支、不新建/删除夹具、不施放技能、不造怪、不传送或补满血。连接前读取真实持久状态，与必填ExpectedLevel60/ExpectedExperience33591150精确相符后才接纳；原件`expected-before.json`保存该前值和“尚未Connect/发命令”时点。Catalog30个连续原键阈值合计221,249,828,053，扣实际余量33,591,150，得到精确增量；预测在发送前完成，实际结果另外核对。

原生真实输入为opcode62137、文本`gm expert-exp 221216236903`，QPC313387537401/Frequency10000000，时间17:13:25.8509976+08:00。完整Zone接收359帧、顺序连续、无observer错误；输入后96帧无请求失败1978、普通经验19201或普通升级9190。S59414在序列34和267分别携完整60/33591150、90/0；S57191预算61→91，选择仍1。序列266的S49406将52513换成52505、登记raw85，序列287的S61419更新有效值88；独立重放完整登记流与实际Confirmed后的持久来源投影一致。完整包尾部覆盖发布后至少1500ms。没有将登记52505升级为释放验收。

旧owner43/version254已释放；本次接纳epoch44。两份真实Archive SnapshotBatch使用同一Game实例与owner token，连续前缀1..2/version257，再3..3/version259；各自原payload hash及请求身份保留于`result.json`。ReleaseOwner原请求绑定epoch44/version259/lastCommittedSequence3，原结果同operationId/hash并为Confirmed，确认时间1792487619416；随后持久快照读取时间09:13:40.5232592+00:00。最终无owner、租约0，不删owner、不伪造回执。

逐项深比对保留：普通等级85、普通经验33,591,150、主副职业、冒险之路、StatPoints及其余非派生Profile字段；左分支仍1级/经验0；所选分支及其他配置、切换冷却保持；完整6容器/15物品实例无变化，全币种行相同（该角色实际1行，余额10,000,000）。该角色只有1个已存职业、分支配置均为空，因此没有实测多已存职业或非空配置的保存组合；完整状态比较没有删除或添加职业键。

Game/Map全量有界日志片段与原日志字节区间双向相符、两服务stderr片段均为空。该批没有独立joint-commit运行诊断行，也未导出两批完整payload正文；“经过公共Game/Map共同完成”由对应实际构建、已冻结源码路径及原生/Archive结果推断，不冒充额外运行joint追踪或payload重放。

## 生命上限变化与档位资料边界

Profile除专精外还实际改变MaxHp81,634→72,809、派生HP百分比35→20；不能写成整个Profile不变。独立只读重算使用同一实际Core及真实原库存，60级前值重算仍81,634，预期90级与实际90级完整重算均72,809，且完整结果一致，因此不是旧冷基线被动修正。

唯一变化的属性来源是`weapon-expert/2048/1/24`。当前原C_WeaponExpert/client_key24的三列为`50901$99`、`50902$29;50903$59;50904$89`、`50905$29;50906$59;50907$89`。现行公共EffectsAt按首个包住等级的上界选择，60级选50901/50904/50907；90级后两列无项，仅50901，50907的macro2085/HP+15及macro2086/`combat.recovery-rate-extra=100`随之撤销。此处记录原值、当前候选选择规则与实际撤销；未新增末档回退，不证明90级以后官服被动就应消失，也不宣称高档资料/算法完整。

当前HP57,769保持，低于新上限72,809，未补满血；实际S4038初始HP57,769、S8825最大生命81,634/81,634/72,809，与完整流没有自身HP增量/绝对改值相符。公共代码的`min(当前HP,新上限)`保留规则有来源，但本次没有触发超上限裁剪分支，不能把它算为实测。

## 入口预检失败与后续使用

统一Task已登记`server:weapon-expert:xp`，透传独立wrapper参数、不隐式构建。085最初通过Task启动时，wrapper服务身份预检因Archive进程不可见而拒绝；失败发生在创建085证据、console、Connect及GM命令之前。原错误`Published role no longer matches: archive`保留于root当次工具stderr，没有独立失败文件。root随后直接执行同一218ce wrapper，发生上述唯一一次真实输入并正常结束；不把第一次预检拒绝写成经验业务失败或重放成功。

后续只读定位在同fleet、同probe及系统pwsh7.6.7/管理员条件下复现：直接上下文CIM可见361个进程、五PID均匹配；Task上下文CIM仅18个、五PID不可见，但GetProcess五PID/开始时间/路径相同。已确认Task上下文WMI可见性缺口，未确认更底层provider/token/job原因，不能说服务实例消失。预检保持拒绝，正式wrapper/Task尚未修复或放宽；修复核准前使用直接wrapper入口，不能把Task列出成功当作该入口可正常完成真实会话的证据，也不以GetProcess可见替代宿主DLL身份检查。只读定位另见`work/tmp/task-published-process-085-readonly-handoff-20261020.json`（db7fcc05de2cc0020e0557911e46b8c4874e284a485ceec45a8a3f3553211e00）及其原件，它们不是第一次错误的原始输出；没有新native、PG或服务操作。未来修复不回写本次实际wrapper或085原件。

后续使用明确ExpectedLevel/ExpectedExperience及精确增量，并绑定已审核的构建、来源清单、服务实例与Game哈希；连接前不符即停止，重新核准增量。经验会话Confirmed后，技能runner须另起新epoch从真实持久状态重新投影，不能复用增长前的level/learned预览。下一技能验收属于独立批次，不由本记录代宣通过。

## 原件与独立审核

原件目录：`work/logs/20261020/retained-expert-xp-scythe-right-level90-085/`。configuration、expected-before、native-whole、release、result、wrapper及4份Game/Map日志片段均保留；独审JSON逐份收录实际SHA，不覆盖原件。

| 只读证明 | SHA-256 |
| --- | --- |
| [085独立原件审核](../../../work/tmp/expert-xp-085-independent-audit-20261020.json)，457项核对 | `a13d3893b6f2eabab28e1a1641414b51521e56fdf65efd8b28cd1294e2f5b6e3` |
| [公共属性重算](../../../work/tmp/expert-xp-085-independent-projection-20261020.json) | `790f948bdbc6c6fb602b4247b1855357916dc048099e697f0889c05fbee273b3` |
| [原始分档/Catalog选择](../../../work/tmp/expert-xp-085-independent-route-source-20261020.json) | `bf5c83bf267d0472e144157554b2412c3316809db4f39f228dbda0032f15440b` |
| [HP原生包补审](../../../work/tmp/expert-xp-085-independent-hp-wire-20261020.json) | `3fc5459cf36ab9c61c6844df532d8e177151e52d56a28bcaab7f651de9d9a988` |
| [发送前084来源精确计算](../../../work/tmp/scythe-right-60-to90-current-catalog-084-20261020.json) | `2a259837f544a673d4ab7a484f3acd85c9a43280fc52e155930f160231ba8564` |

独审不新开PG连接、不写业务数据、不执行原生会话、构建或服务操作；仅重算当前Catalog与既有真实原件，保存内容寻址来源及本报告。正文更新前的完整两篇原版本按哈希保存在`work/tmp/expert-exp-085-document-originals/`。轻量文档检查另存`work/tmp/expert-xp-085-document-checks-final-20261020.json`，仅检查本次三篇，未运行全量检查；此前草稿检查原件保留。
