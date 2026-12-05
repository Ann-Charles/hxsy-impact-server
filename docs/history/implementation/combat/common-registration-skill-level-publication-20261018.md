# 通用授予注册与道路等级发布 2026-10-18

真实剑盾2962的Road4批次在结果发布阶段失败，尚未进入三次技能输入。原生重置已返回；随后18节点学习的共同业务根`fd61c413157e4c13aaf8e36cfdb834f1`已安装结果，却在Map共同释放时抛出`effective-skill-level-current-group-unavailable`。`e97bb6711661433c991f78f70140254e`只是一次CommonRelease传输请求ID，不能把多次RPC请求ID视为多次业务决策。原件保留在`work/logs/20261018/six-shield-road4-native-cut7-001/`、准确CUT7 Map/Game日志及`work/tmp/ten-profession-cut7-skill-level-fault-{fleet,owners}.json`。

故障时2962仍是epoch13、owner=true、未Confirmed。停止后续联测并保留原Game/Map内存共同根；没有先终止进程或运行不能保存这份内存结果的crash-retirement。最终经既有原生私聊输出链观察到2962真实presentation退役，原业务根完成，Archive保存并自然释放epoch13/version211。恢复专项、日志和证据边界另由独立审计保留；原道路学习没有取得原生最终回包，持久节点存在也不能补造它已发布或战斗验收的结论。

当前C_Spell的52357/52358/52359是Kind18、weapon mask0，原始group分别为其自身ID。剑盾左专精Route3/60级当前effect50754通过2301授予；现有`GameWeaponExpertBusiness.PrepareSkills`会合法加入85级注册。当前职业面板Catalog故意过滤了这类mask0定义，故Map的两个查询回调分别得到mask0和group=null。错误来自`PlayerSkillLevelPackets.Values`在道路`GroupLevels`非空时对所有注册急切求group；实际`EffectiveLevel`原本就只对weaponMask非零应用这类加成。不是原始C表缺group，也不是这三个技能未获授予。

修复按注册的weapon类别决定是否需要组号：mask0不求weapon group，仍保留原base值；实际weapon注册在有组加成时继续要求当前组号，缺失诊断现在包含skillID。无ID例外、不伪造组号、不修改原始资料或学习状态。通用阵法的实际施放资格是另一待处理边界，本修复不因此宣布三阵法可用。

只读最小复现直接读取真实2962的持久profile和inventory，重建当前合法Road4计划，并走公共`PrepareSkills`补齐实际授予注册；不创建账号、Scene、owner或PG夹具。初版仅普通`GetLevelAbilities`遗漏了三项授予，旧Core也通过，这个不足的结果保留在`retained-shield-skill-level-pre-fix.log`，不能作为有效反证。补公共授予后，`...-pre-fix002.log`在准确CUT7 Core复现原异常；同一资料和公共入口在CUT8的`...-post-fix.log`通过，三项85及四项通用1级值均保留。结果JSON位于`work/exports/20261018/retained-shield-skill-level-post-fix.json`。这些仅证明投影/发布值；实际原生Road4重放仍须另核。

修改文件复用检查PASS；必要CUT8生产增量0警告0错误、6.23秒，测试入口增量0/0、5.05秒。完整构建、正常更新及运行身份独立保留，不把编译替代真实技能或Boss验收。
