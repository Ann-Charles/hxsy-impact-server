# 原为0职业的正式释放逐项审核

日期：2026-10-21。用户要求“还有好多职业都是0，先把职业过一遍，比如双刀”。本批接续现存真实账号木桩输入，将可独审的结果写进原表正式通过列；问题只记录、不修复，未打Boss。

## 范围和结果

双刀与另外13个原为0的职业共286个上下文完成本批逐项处理：普通20+230项审核、公共专项36项审核；148项通过、138项受原审核门阻塞。原有197项有效通过均保留，正式通过增至345；账本从210增至496条历史。原先为0的14职业中9职业取得正式通过，剩5职业保留0及具体原因；任何一职业的部分通过均不等于全技能完成。

| 职业 | 当前正式通过 | 原件审核范围与剩余 |
| --- | ---: | --- |
| 双刀 | 26 | 本体20、左右公共专项6通过；条件子技/浮空/反支来源各2项未通过 |
| 双手斧 | 0 | 本次现存普通输入16项：独审通过0，受原门阻塞16；公共专项另按实际原件审核 |
| 剑盾 | 17 | 本次现存普通输入24项：独审通过11，受原门阻塞13；公共专项另按实际原件审核 |
| 双手杖 | 26 | 本次现存普通输入20项：独审通过20，受原门阻塞0；公共专项另按实际原件审核 |
| 法书 | 8 | 本次现存普通输入17项：独审通过2，受原门阻塞15；公共专项另按实际原件审核 |
| 小竖琴 | 20 | 本次现存普通输入18项：独审通过14，受原门阻塞4；公共专项另按实际原件审核 |
| 手里剑 | 9 | 本次现存普通输入10项：独审通过9，受原门阻塞1；公共专项另按实际原件审核 |
| 魔枪 | 6 | 本次现存普通输入16项：独审通过0，受原门阻塞16；公共专项另按实际原件审核 |
| 撼魂弦 | 16 | 本次现存普通输入16项：独审通过16，受原门阻塞0；公共专项另按实际原件审核 |
| 幻龙偶 | 0 | 本次现存普通输入16项：独审通过0，受原门阻塞16；公共专项另按实际原件审核 |
| 御神鞭 | 0 | 本次现存普通输入18项：独审通过0，受原门阻塞18；公共专项另按实际原件审核 |
| 升龙棍 | 20 | 本次现存普通输入20项：独审通过20，受原门阻塞0；公共专项另按实际原件审核 |
| 星天球 | 0 | 本次现存普通输入23项：独审通过0，受原门阻塞23；公共专项另按实际原件审核 |
| 源核炮 | 0 | 本次现存普通输入16项：独审通过0，受原门阻塞16；公共专项另按实际原件审核 |

138个受阻项写入原表正式Issue：137个Counted=true记待复验，唯一8192:1:52789保持Counted=false/来源待核；未增加技能失败结论，没有伪造PASS Facts或改变来源分母。原始traceback、准确Key、原输入及原生批次均保留。通过项按左右分支计，不是不同ID数量。

仍为0的主要边界：双手斧角色2961实际88级、旧静态资格probe为85，现有来源资料不足；幻龙偶原批存在52938/52939资源/形态拒绝；御神鞭原批52554血资源拒绝且两项保持循环不连续；星天球原批存在53309取消和其他CastGate拒绝；源核炮原wrapper退出1。它们是本批正式审核阻塞，不将同批异常反推为每个已观察本体都新增失败。剑盾右、法书原失败批、小竖琴准备方式和手里剑52789的资格门也逐项保留；未放宽End、来源、异常和Confirmed门。

双刀20个普通本体为51801–51809左右各9项、左51810、右51811。另本人62005/62006/62029左右各一项正式通过。51816左右未强发：父51806原链接51816$1$0，child root120539，但原流无准确子结果或根效果；不能由父通过推导子通过。62009左右缺浮空受击前置；反支51810/51811来源未核。双刀当前32个Key中26通过，正式已纳入28项中尚有2项待验。

## 真实输入与业务保留

仅新增 `dual-formal-common-left-001` 和 `dual-formal-common-right-001` 两批木桩专项原生输入，左右均成功准入地图3，均正常Confirmed/Retained；随后经公共C64683恢复原左支。复用账号5527/角色2959/ClassMask1，最终owner epoch31、asset version147、owner不存在、lease0、ArchiveConfirmed。

前后完整Profile/Inventory/Currencies只变化公共切支冷却及只读快照时间；库存、货币、HP、等级、XP、Road、加点等已比较业务字段均保持。未创建夹具、删除账号/角色、退款、重置、清owner或伪造回执。审计为 `work/tmp/dual-common-business-and-release-readonly-audit-20261021.json`。源神专项使用本人实际slot来源及准确出生owner/召回/移除；未读取独立Owned/Team/成长/星级持久表，不宣布成长公式、AI、伤害或完整生命周期验收。

## 工具和正式登记

仅调整两个Python原件审核入口的日期/显式选择兼容：`review_native_skill_release.py --log-date` 严格核实际input和Receipt UTC+8日，旧默认不变；`review_dedicated_skill_release.py --log-date/--skill/--output` 精确选唯一原件、核Route及裁定关键帧与本人whole一致，旧单项模式保留。普通15项、专项37项纯文件检查保留；没有放宽任何来源、完整结束、拒绝/取消、本人源神或准确释放门。未修改玩法C#、未构建、部署、启停服务或运行Boss。

本批共涉及四个canonical输出/审核工具：上述两个Python审核入口、`export_skill_release_acceptance.mjs` 的全矩阵写值恢复，以及 `skill_release_survey_columns.mjs` 的行高排版修正。最后一项仅将M:R适应行高改为A:R完整行适应，使正式Issue列也参与高度计算；旧完整源码保留在 `work/tmp/skill_release_survey_columns-before-full-row-fit-20261021.mjs`。final001保存的字值、view、账本和公式均无损，仅发现巡检列fit覆盖行高后正式Issue长行显示裁剪；该排版版本未交付，原件保留。修正后以final002作为最终保存及验收版本。

首次双刀右51801单项正常入账并保存，正式197→198。其余19双刀+92其他普通+36公共专项共147个通过保留各自独立review，连同138条阻塞Issue经canonical `record`原生Records数组一次登记；旧历史与每一新增行仍由公共校验完整核验，无会话缓存或关闭worker。聚合只含legacy普通/专用入口，不含要求单项精确重放的typed ReviewKind；顶层Review绑定聚合，各行Evidence继续包含自己的独立review并逐项生成SHA256。每个输入、结果和原件均逐项保留，未由批次退出0代替单项审核。

导出经历两次CPU过慢并准确停止：第一次逐行处理285行，第二次按94个连续段写值及自适应行高。两次均未改变原saved198工作簿、proof和view，`interruption-001`、`interruption-002`及各自原失败日志完整保留；没有结束服务或原生角色。resume002未成功、没有immutable point，不能作为成功保存位点。

最终canonical `export_skill_release_acceptance.mjs` 的公共更新函数采用一次全A:L矩阵写入及一次fit；0变更不写，单项变更仍只处理单行。完整矩阵纯文件证明为 `work/tmp/export-full-matrix-v3-pure-proof-20261021.json`。恢复使用 `work/tmp/resume-zero-professions-formal-export-003-20261021.ps1`，成功恢复原件绑定 `work/tmp/zero-professions-formal-export-resume-003-20261021-saved-immutable-point.json`。随后最终巡检刷新保留既有观察语义，并以A:R全行fit包含正式Issue；本报告主输出及验收证明采用 `work/tmp/zero-professions-formal-final-002-20261021-saved`，不以resume003或排版待修的final001替代最终descriptor/derived或最终保存证明。恢复、刷新和行高修正复用已完整校验的345 view/496账本，没有重复record、build或技能输入。

主要证据：

- 双刀20普通独审：`work/tmp/dual-formal-existing-ordinary20-independent-review-index-001-20261021.json`。
- 其他13职业230原件：`work/tmp/zero-profession-formal-all13-existing230-independent-index-001-20261021.json`；92通过、138拒审，674原件hash复核。
- 36公共专项：`work/tmp/dedicated-common-formal-review-001-20261021-<group>-index.json`，group为dual/shield/staff/book/harp/lance。
- 147通过聚合：`work/tmp/legacy-passed-reviews-147-aggregate-001-20261021.json`；138问题候选：`work/tmp/legacy-blocked-issues138-record-candidates-001-20261021.json`。
- 最终285入账：`work/tmp/zero-professions-formal-intake285-001-20261021.json`，SHA256 `b32c490a3560372af73c34fe6383e0001a55af235e402438d1331c2ea1e3b73b`；另1项此前单独保存。
- 两次准确中断：`work/tmp/zero-professions-slow-export-interruption-001-20261021.json`、`work/tmp/zero-professions-slow-export-interruption-002-20261021.json`；最终全矩阵证明：`work/tmp/export-full-matrix-v3-pure-proof-20261021.json`。
- 成功恢复保存点：`work/tmp/zero-professions-formal-export-resume-003-20261021-saved-immutable-point.json`；最终验收保存点：`work/tmp/zero-professions-formal-final-002-20261021-saved-immutable-point.json`。resume002仅保留失败原件，不列为成功位点。
- final001字值无损的保存原件仍保留在 `work/tmp/zero-professions-formal-final-001-20261021-saved-immutable-point.json`，仅作为交付前排版问题追溯；最终视觉证明采用 `work/tmp/zero-professions-formal-final-002-visuals-20261021.json`。

## 原表、位点及后续

原工作簿 `work/outputs/01a14ae8-936b-7f71-8176-3718af8d53ed/职业技能释放验收.xlsx` 的正式列与巡检列均已更新；1222Key/509来源/3tab/265公式保留，保存后ZIP/XML逐项核对无错误单元格，导入已保存原件渲染检查。A:L及进度D正式通过345项。M:R当前原始观察统计为：沿用已通过197、已施放，待审核287、失败17、未执行713、未巡检0、已发送，释放未证8。既有survey按实际nativeAttempt优先、无实际输入时才沿用已通过；197沿用和287已施放待审核均保留原始观察，不随后来的正式审核重分组。287是巡检观察项数，不是当前正式未通过数；正式状态以A:L及进度D为准，未执行原因继续保持。

最终immutable point为 `work/tmp/zero-professions-formal-final-002-20261021-saved-immutable-point.json`；同前缀descriptor/derived/workbook-proof/saved-check保留新的四份调查journal及当前正式账本绑定。原197/210基线及改写前模块/状态/目录全文保留，不改写历史失败。最终闭合证明 `work/tmp/zero-professions-formal-release-closure-20261021.json` 统一绑定正式原件、保存点、业务审计及文档快照。

本批未启动后续原生输入。下一步按原表准确Issue和真实前置补证，保留现有有效通过；用户当前“问题先不修复、木桩、保留真实账号和业务数据”继续有效。五职业原地图1251入口59940故障仍未修复。全21职业全技能通过、全部效果、图形客户端表现和Boss复测均未完成。
