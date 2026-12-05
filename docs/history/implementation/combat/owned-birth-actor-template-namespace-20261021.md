# 手里剑续批：普通召唤出生归属命名空间

状态：当前 Impact 客户端字段、公共修复、定向编译/检查、完整发布及真实保留角色新出生报文已核。此处归属修复通过，不新增技能通过项。

## 当前证据

- MCP：`http://192.168.1.5:13336/mcp`，本批始终同端点；开始时执行 `ida:check` 成功。
- 模块 `game.bin`，base `0x140000000`，完整输入 SHA256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- 原始结果：`work/exports/18.0.1.58_21b311448cd9/shuriken-repair002-20261021/`，预检、identity、构造、出生桥、模型选择及分页原件全部保留。没有改名、修改 IDB 或切换端点。

当前 `S36124` reader 的可选 bit5 对应对象 `+104`。`14045A9C0` 将其存入 actor `+952/+956`；主人实例存在还参与 owned actor 类型选择。这个实例归属不只适用于源神的两个特殊模板。

可选 bit8 对应对象 `+168`。出生桥 `140426695..140426776` 通过与生物模板读取相同的数据管理接口查找它，并取模板属性/名称；这是 `C_Biology` 引用命名空间，不是角色实例查找。原公共发布器仅对源神使用 bit5，而把普通召唤物的 `OwnerActorId` 放进 bit8，导致普通召唤的实例编号与模板编号混用。

修复按所有普通 owned actor 处理：公共出生发布器一律将真实 `OwnerActorId` 写到 `masterActorId`/bit5；独立 bit8 参数改名 `templateReferenceId`，未取得独立模板引用时保持缺省，不猜一个模板补入。两个通用真实协议观察器同步从 bit5 读取 owner，bit8 只作为模板引用跳过。没有按影武者/技能 ID 建成功例外，没有修改场景中原有真实 owner/epoch、资产或召唤生命周期。

原固定偏移的 `actorFlags` 字段未改；可选 `+88` 模型覆盖与该固定字段是不同布局，不能混称。既有模型选择仍保持当前规范资源及原生路径。

## 实际验证与发布

- 必要增量生产图编译一次，随后必要验收工具编译一次。
- 两个修改的生产源码执行 `server:reuse:check`；仅选择相关文件。
- 原 `SceneEntityProtocolTests` 组增加普通 owned master 与独立模板引用同时存在的读器顺序检查；只运行此直接相关组。
- 按开发态公共部署入口发布后，复用原手里剑85级/双专精60角色，以原生合法召唤技能验证新出生包 bit5 的准确角色实例归属及正常 Confirmed。
- 当前529文件的前编辑快照以 `work/tmp/shuriken-repair002-pre-edit-harness-snapshot-002-20261021.json` 为准。第一份报告误写数量525，未作为529验证凭据；原文件保留，002逐文件重新核对后准确记录529。

## 保留边界

规范当前 `39897` 的本地化名称确为影武者，实际当前模型 `m345` 的 KFM 没有 `2013`，对应协同 `52753` 仍为 Kind6/shape18 且公共动作资格未过。归属字段修复不自动解决协同动作，不用别的动作顶替，也不把这一项标为通过。

影沼子效果的1005/1121仍保留当前四行同类原值与编译缺口：1005没有顶层周期，不能直接猜成持续治疗/伤害；1121的正负测试和嘲讽样本尚不能确认加值/比例及阶段。当前资料不足时返回诊断，不把支持登记、字段读取或候选规则冒充官服算法。

本批未新增技能通过记录时，原表518个通过、手里剑26/27及其余专项/来源边界继续保留，不以这次公共字段修复代替全技能目标。

## 本批完成证据

- 生产五宿主图必要增量编译及验收工具必要增量编译均成功，0警告/错误；没有全量回归。Core SHA256 `F5A506461776F08C80FC7E6533DE35B974570CE9FDF0D549A968B1A7FBBA7D48`，工具 SHA256 `405B4347527656533017EDAC87CFC45F97F657C29FB7DE37D45663705E8F72E5`。证明分别为 `work/tmp/shuriken-repair002-product-build-proof-20261021.json`、`work/tmp/shuriken-repair002-harness-build-proof-20261021.json`。
- 两个生产修改文件的定向复用检查通过；原生物出生协议组1选中/1通过，涵盖新增普通master及独立模板引用的布局检查：`work/tmp/shuriken-repair002-focused-spawn-report-20261021.json`。未把一个测试组说成全协议验收。
- 公共开发态部署入口完成直接停服、完整依赖发布及启动；92个实际宿主依赖逐文件匹配，五实例认证Ready。证据 `work/tmp/shuriken-repair002-published-dependency-proof-20261021.json`。Login/Gateway不引用Core，不要求不存在的依赖文件。
- 真实原角色2976/账号5544，实际85级、左右专精60，以合法原生52720输入产生新的影武者 `0xC0000336`/模板39897。Map中主人2976，实际S36124 bit5也为2976，bit8缺省；不是仅静态编码测试。该技能已有通过，不重复记账。
- 新批目录 `work/logs/20261021/skill-release-shuriken-repair002-owned-birth-right/`；父释放独审 `work/tmp/shuriken-repair002-52720-parent-release-review-20261021.json`，出生/归属独审 `work/tmp/shuriken-repair002-owned-birth-native-review-20261021.json`。这证明本次出生报文字段一致，不等同图形客户端完整动画、召唤自主战斗或协同动作通过。
- 原角色正常Confirmed释放：owner epoch34、asset version364、owner absent、lease0。前后完整Profile、Inventory、Currencies相同；没有降级、清理或伪造回执。补充真实角色2983/账号5551仅只读复查，未开原生会话，保持85级/左右专精1及epoch1/version11。
- 原验收表和账本没有新增键或修改通过状态，仍为518通过/706历史，手里剑26/27、1待复验、2专项、13来源待核。原失败不回填，21职业全技能目标未完成。

## 接续位点

本批闭合记录 `work/tmp/shuriken-repair002-final-closure-20261021.json` 绑定当前证据、原表/账本未变及两真实角色最终状态。后续从52710的1005/1121公共消费者、52717/1995→52753当前动作/模板资格和62009实际浮空条件接续；必须取得新合法输入及完整独审再标绿，不重跑已过项，不打Boss。原始MCP分页截断及最初快照数量笔误保留，未读部分不作结论。

初稿完整原文保存于 `../../snapshots/20261021/shuriken-owned-birth-pre-final/docs/findings/shuriken-owned-birth-namespace-20261021.md`；在用协议正文同步字段命名和命名空间，未知静态表字段没有据此升级为confirmed。
