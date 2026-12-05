# 圣剑材料、专项与蓄力条件104–109

2026-10-20。接续[097–103](skill-release-holy-right-ordinary-097-103-20261020.md)，保持21职业全技能逐项木桩目标，不打Boss。复用账号5535、角色2967，85级、右路、左右60/XP0、空加点及原Road。104–107四项已分别独审、保存原工作簿和冻结，累计639纳入、181通过、0当前失败、458待验/复验，129专项、438来源待核；1222个Key、509来源行和194条历史记录保留。圣剑30纳入、12通过、18待验，5专项、55来源待核。

108提前松键条件与109满蓄变体现已取得独立typed来源/原帧审核。整类22个既有变体Key先显式纳入待验并实际保存，保留181通过及194历史；再仅给109的51164一项写账、保存并冻结。最终661纳入、182通过、0当前失败、479待验/复验，129专项、416来源待核；1222个Key、509来源行及195历史保留。圣剑52纳入、13通过、39待验，5专项、33来源待核。108为condition-proven且Records为空，没有重复增加主技能通过。开头181为104–107四项完成时的历史点。

## 104真实材料

52608剑意凝视是selector0、target3，使用默认control0的10字节C41097中心请求，不套selector8普通直放合同。实际正登记88、14字节正常Start、唯一动作2130、Motion End1500ms及至少1500ms尾窗成立。本次状态包含52655的18000tenths通知；4秒释放窗不证明其30分钟完整寿命或恢复/增益公式。

实际15978材料来自既有Container0、实例1119718、slot0，96→95；实例1119719保持100，总196→195。独立材料审核复放普通释放，核当前C_Spell原35字段及唯一请求，原生S17962完整DataItem和S52719绝对数量95均匹配，同37/v288 Confirmed后的持久实例数量一致。全流四个库存消息为初始4480/8383及本次17962/52719，没有发物、退款、重建夹具或删除实例。

必须保留准备边界：driver把本项归入恢复房准备，在技能输入前经既有公共命令将HP46768→1；原S53742为-46767。新鲜完整只读快照证明Profile唯一变化是CurrentHp，其它Profile字段、全部容器/物品除这一材料数量外逐值相同，货币不变。不能写“Profile完全不变”，也不能把准备阶段扣HP归因52608伤害或治疗。本次Receipt未含治疗HP结果。

正式审查为`work/tmp/skill-release-holy-right-material-104-52608-material-review-001.json`；独立66项raw/成本核对及完整持久补充为`work/tmp/holy-material-104-independent-readonly-audit-20261020.json`、`holy-material-104-full-persisted-readonly-supplement-20261020.json`。原始目录`work/logs/20261020/skill-release-holy-right-material-104`，新只读快照`retained-holy-after104-inspect-030`。

## 105–107原生专项

| 批次 | 项目 | 本次实际边界 | 准确Confirmed |
| --- | --- | --- | --- |
| 105 | 62005跳跃 | 高度0真实上报，单C41097，实际602动作/本人结果/47983冲量，约880ms飞行及结束后观察 | 38/v290 |
| 106 | 62006二段跳 | 同次真实62005前置后推导当前高度1.4449906，再发62006；实际603动作和当前冲量，约1605.0604ms飞行及尾窗 | 39/v292 |
| 107 | 62029源神召收 | 本次实际slot0→原有Partner112，初始收回；本人源神新生、S554状态、30tenths冷却后准确同actor移除 | 40/v295 |

106的地面跳是二段跳合法前置，只登记62006一条，不重复登记已通过62005。飞行结束采用已有当前本地冲量算法及完整观察窗，不捏造落地ACK或GUI证明。

107源神实际actor3221226326、owner2967、Level80、picture721011、HP/MaxHP64565。团队S62569、初始状态、birth和remove均来自107自己的原件，不拿105团队帧回填，不发新伙伴或强设编队。本项只证明本人原生召收和冷却，源神战斗、成长、全部生命周期另验。

三个正式审核分别为`work/tmp/skill-release-holy-right-jump-105-dedicated-review.json`、`skill-release-holy-right-air-jump-106-dedicated-review.json`、`skill-release-holy-right-eidolon-107-dedicated-review.json`，均复用既有通用专项原帧门、准确归属释放和完整Map日志。105另有30项只读独审`work/tmp/holy-right-jump105-independent-readonly-audit-20261020.json`。未重跑仍有效的其它职业通过项。

四项通过后立即逐项写账、导入原XLSX、保存和核对全Key/状态/来源/133公式及错误0；178、179、180、181四个实际保存点按内容冻结。107点表SHA-256为`82c789066e7ed821fda9b1f4130e50abe8490782684a4360c545ceac4007568e`，view为`7db9f9aa018b7b8bdef1d53244958c87beb4e92f14146b06f14ee6043ac34aaa`。新鲜只读导入查看进度及四行，未重新打开WPS占用原表。

## 031公共取证工具

合并的8个C#辅助/包装入口在应用前核准确原字节，保留完整525份030源码及旧包装脚本；最终候选双重只读审查、7份C#及PowerShell语法、隔离同字节复用检查和副本应用一致性均留证。随后必要031工具增量编译一次，0警告/0错误；未重新构建产品、重启服务或执行全量测试，Core仍为029同字节。

公共观察目标与原生请求目标分开：中心攻击按当前Catalog的TargetMode/IsSelfEffectCast选合法敌方观察对象，SelfTarget、中心target0和准备context语义保持。新增Requested/ExpectedExecution/NativeRequestTarget/ObservationTarget元数据；旧103原件/摘要0及正式绿标不回填。新批中心攻击的实际诊断验收继续另列，不以target4的108/109代替。

新增显式selector8准备模式，按当前完整key1家族、真实master正登记、实际所属wire的S8034自然满1000、真实主准备及C44639松键取证；满蓄变体继承主rank/formula及自身完整Motion/End。覆盖主准备时间后重新核总观察预算。工具各层始终Pending/ReleasePassed=false，不伪造变体Start或Receipt.Accepted，不强制正伤拒绝合法Miss，异常保留原输入和frames并清WindowComplete。

实际路径的server复用检查拒绝tests路径，原拒绝保留为不适用边界；没有把它写成实际服务端路径PASS。隔离映射的7份相同候选代码通过静态规则，实际语义编译另有独立证据。本批未改产品源。应用和构建证据为`work/tmp/skill-release-selector-preparation-fix031-actual-application-20261020.json`及`skill-release-selector-preparation-fix031-harness-build-proof-20261020.json`；此前候选、草稿、检查原文保留。

## 108–109实际条件原件

108源资源1000，真实preparing为3tenths、目标context及1,1；接收准备后约25ms实际松键，随后第二个主技能正常InstantStart、单52601动作、3笔本体正结果99251。观察资源仍1000，主与变体分别核；本项是早松条件补充，不重复增加普通主技能通过数，准确41/v298 Confirmed。

109重新正常入场并自然达到1000，真实主52601准备，松键延迟550.6182ms，实际执行51164、单cast24和3笔正结果126006。动作距request发送489.9733ms、距preparing接收467.0584ms；两者是不同观察锚点，不冒称服务器精确时钟。观察到资源清零后恢复，结束时491不要求仍为0。Receipt.Accepted保持原始false，因为变体没有单独Start；准确42/v301 Confirmed、无owner/lease0。

原件在`work/logs/20261020/skill-release-holy-right-early-108`及`skill-release-holy-right-full-109`，新鲜公共完整快照为`retained-holy-after109-inspect-031`。109请求后487.2004ms观察资源清零、489.9733ms观察变体动作，实际keyup在573.5331ms；满蓄已自动执行，随后才观察到真实松键，不能声称本次由keyup触发。108/109的whole/local分别17/17、37/37完整帧逐项同序匹配；接收端/QPC观察锚点不冒充服务器时钟。原始资源增长率仍是既有本地候选，不升级官服公式。其它左路、低档、奥义、合法目标浮空和其余职业继续，不缩小全技能目标。

## 整类来源、正式审核与实际入表

新公共审核Kind为`typed-selector8-resource-release`，满资源变体输入Kind为`selector8-resource-variant`。冻结工具闭包含审核器、规范Catalog导出、既有tiers及原帧decoder；批准能力版本为`e75ed51089f9654a46af45068bfcbb7c2c64f428197f845407c807d5636325fd`，没有职业或成功技能白名单。当前规范库按同Core完整重读，当前家族、真实父技能正登记/分支等级、自然资源1000、准确准备、唯一预期变体/主动作、合法结果及完整Motion结束分别核定。变体独立正登记为false，如实由父登记及整类派生资格承接，不伪造variant Start或普通释放回退。

原生S16863及S42606均核完整形状/所有向量/尾部与有限值；当前单目标与连锁布局分别核准。负wire Buff标识通过既有`EventEffectId`/`SceneEnchantIdentity`映射正确普通/事件半区，不把无符号溢出值伪作客户端效果ID。资源正增量不冒充reset0，也不误拒合法恢复；竞争的负消耗仍拒绝。合法Miss与动作在keyup后的同类可能顺序均有派生正例；本次109自己的自动执行先后顺序另记。四个纯正例、27个拒例及真实隔离worker拒绝伪造规范Catalog分别留证，不重跑旧Direct的已通过边界组。

初稿4d能力因S42606可截断及几何门不足被独审阻断；后续6b草稿未批准。两次批准证明写入器因误读JSON结构/状态失败，源原件、失败记录和各稿继续保留；最终003批准证明才作为e75批准依据。整类家族初001/002因误读LevelRanges未得到合法上下文，空结果明确拒绝；最终18家族、64合法分档上下文与22个已有Key均按当前87原字段/原client_id及实际专精区间交集核定。静态分档Core与实际615a运行Core分别记录，不冒充相同运行构建。

Python入账增加独立typed门及最终selector来源层，保留旧899末档/Road/Direct门。原XLSX使用新显式`SELECTOR_SOURCE_POLICY`模式逐项核22个完整Before→待验After，保留所有旧通过、194历史分片、1222个Key和509来源行；已配置层的后续IMPORT必须同层及新路径的准确复合证明，不能丢层或走旧proof。新建模式拒绝覆盖现存正式工作簿；原CURRENT_SOURCE_POLICY首迁门保持。JS前四稿及独审阻断保留，最终005为3个纯正例/18个拒例，另完成真实原表迁移/保存和独立ZIP/XML读回。来源提名本身没有技能通过。

最终原表SHA-256为`fff9e3eb10086c4b0963b22686c217446bdbb0170c2f39014ac253e4c99e8e3f`。来源待验保存点为`work/tmp/selector-preparation-source-migration-181-saved-20261020-immutable-point.json`；真实109保存点为`work/tmp/skill-release-holy-right-full-109-51164-saved-immutable-point.json`。133公式及错误0、全部Key/状态/来源均核对；新鲜只读导入渲染进度和51164行并实际查看，未打开WPS重新占用。最终验收证据`work/tmp/skill-release-holy109-final-proof-20261020.json`由实际保存点及最新快照汇总，元数据继续位点与实际保存当时账本各自冻结，不伪称同一字节。

## 继续位点

真实账号5535/角色2967最终Confirmed42/v301、owner不存在/lease0，85级、右路、左右60/XP0/空加点、原Road保留。104以后到109的完整Profile/Inventory/Currencies逐值相同；104相对103的HP准备及一件材料实耗按上文明确保留，不退款或伪称批前后完全相同。五服务实例、进程及Ready/auth均保持，必要031工具编译一次，产品未重建或启停；未使用夹具、删除角色/库存、清owner或制造持久回执。

下次先重新读取真实归属/Profile，再继续当前合法圣剑其余满资源变体、左右分支和低档，随后逐职业推进；104–107及109有效通过不重跑。031中心观察修复的新实际诊断、额外24项奥义学习/配置公共链、62009合法目标浮空、59940/event14及旧待复验仍分别待验。全部适用技能通过前，21职业目标保持进行，不转Boss。
