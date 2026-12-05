# Kind0有限命中修饰载体与清理事件：幻龙偶062

## 实际失败与当前原值

本批只处理公共能力缺口，不把源码、构建、部署和真实验收合并。原失败保留在 `work/logs/20261019/remaining-puppet-same-wing-left-062/`：保留角色2978连续两次52929后，实际S39648翼序列为`[1,1]`、粉/蓝均0；第三次输入预计自动选择52941。第三次记录为Accepted=false、Rejected=false、Actions=0、HP=0；Map在12:52:58.0877823记录 `additional-root-effect-proposal-unavailable`，随后出现presentation-lost。连接/归属终态由公共恢复任务另核，本报告不将EOS归因于职业资源。

静态来源为当前规范库 `impact_client_18_0_1_58_idx_f6ca849d0efe.db`，先核source_tables/source_layouts/field_dictionary，按原始client_id查询：

| 来源 | SHA256 | 核准范围 |
|---|---|---|
| C_Spell.ini V.16 / 87列 | `23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6` | 52929 selector11；52941 selector19；两者同group52929，当前效果根120289 |
| C_Enchant.ini V.3 / 63列 | `86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa` | 下列完整宏与事件头原值 |

120272普通Kind=1；事件slot1为7002→120334/60000t，事件Kind=1、duration=15t、trigger10。普通slot3/4分别7002→120336/30t、120295/30t。真实日志已记录该事件投影在12:52:55到期，并产生120334。普通源仍可持有“下一击增强”标记，第三次增强输入退出该普通源时会执行普通End。

120295普通Kind原文为空（解析为0），普通slot1/2各有两组2215，当前group52929/52931/52933/52936均指向120296/1t。event slot4为7002(100,1,1,0,120302,1)，trigger10、duration30t、Kind原文为空、flags4096。120302 Kind1，仅1823清120295/120298。命中子图为120296的1081→120297/1t；120297包含form1及1823清这两个载体。炮侧120298同类普通Kind=1，不能凭相似名称把锤侧原Kind改成1。当前全库普通Kind0且含2215的原值共有1根120295；这是样本覆盖事实，未作为代码白名单。

确定的公共拒绝点有两个：普通场景运行器只允许Kind1/2及已核准Kind0直接事件；120295首先被ordinary-spell-effect-kind-unavailable拒绝。完整编译还会发现其Kind0事件有End而无Once，旧Kind0事件仅接受command-only Once，因此保留 `effect-event-kind-zero-needs-command-only-carrier` 缺口。旧总门隐藏内部原因，不能从旧日志声称已观测到任一详细reason。

## 显式本地候选

新增 `CandidateFiniteOwnerModifierCapabilities`，按完整能力核准普通Kind0、零period、只持有2215命中元数据和trigger10有限清理事件的载体。所有命中子图递归核对编译资格、子命令和事件，拒绝缺定义、gap、环、超深及需要另一独立施放资格的lazy triggered spell。没有按职业/技能/效果ID成功例外。

Kind0有限清理事件必须无属性、条件、HP、控制、移动、召唤、授予、Once和周期命令，所有End均为概率100的self/当前self目标子根；每个terminal必须是完整Kind1纯1823程序且明确清除该事件源ID。保留真实duration、slot、Kind原文和End执行阶段，沿用普通实例/stack/conflict/clock/cleanup。运行时额外要求正时长、caster==target、非RestoreWithoutOnce、非持久载体。其他Kind0效果与未知event rawbit仍拒绝。

当前30t是本地候选的有限事件期限：Started真实event10创建一个无属性清理投影；该投影在期限末执行原End。没有把End搬到Started，因为那会在impact前清掉2215。普通载体自己的30t到期也保留原生命周期，不用额外注册或虚构命中。当前源/事件期限先后及后续同类行为仍须集中实测，不宣称官服算法。

清理投影通过完整资格后携带internal/JsonIgnore编译标记，复用现有无状态End-wrapper展示规则，不生成与普通载体相同effect/source的第二个native槽；真实实例、时钟、End和状态命名空间仍保留。没有新增网络或PG字段。

附加根总门现分别记录proposal-result（含Result.Reason）、stale/reserved、foreign transition、application outcome及control诊断，并保留effect、skill、owner/incarnation及来源实例caster。预检与提交共用该门的改动由公共入场任务维护。

## 集中验证边界

本节点仅修改源码并轻检，未构建、部署、运行native、读写业务PG或启停服务。062失败不改为通过。待统一部署后最小复测：

1. 同一真实保留账号完成52929×3，逐帧区分翼`[]→[1]→[1,1]→[]`、第三实际52941、候选锤能量40与实际主伤害/HP；增强变体本身不代表资源消费成功。
2. 核普通boost准确退出、120295精确caster/source/instance及30t期限，2215→120296→120297仅在真实命中对应group时执行，Miss不冒充命中；核form/removal归属与无重复清理副作用。
3. 核清理事件投影只产生一个内部有限时钟，不与普通源占同一native槽；到期原End清理terminal，角色Confirmed/ownerabsent按公共机制完成。
4. 同色炮、异色组合、最大100、均衡/非均衡释放、冷却、增强窗口与结束撤销仍各有真实事件边界；本次修复不自动补验这些分支。
5. 零/负时长、跨owner、restore、持久状态、未知rawbit、未编译子图、lazy spell及无对应清理源必须保留定位诊断。

源文件清单与冻结hash见 `work/tmp/remaining-puppet-kind-zero-owner-files.json` 和 `work/tmp/remaining-puppet-kind-zero-owner-source-stable.json`。未触碰已冻结RemainingTail/SixProfessionBatch及loadout源码。
