# 低通过率职业木桩逐项验收（2026-10-22）

本轮涉及9职业，新增80项通过、2条待复验记录。全表599通过、789条历史，744已纳入、145待验/复验、0失败；46专项、416来源待核另列。
从repair003保存基线519通过/707条历史推进；实际已纳入736→744，专项54→46，净新增通过80。

## 策略、入口与构建边界

优先提升低通过率职业；只剩一两个难项时先记录问题并转到其它可验项目，不为最后单项改来源或审核合同。只打木桩，不打Boss。直接输入、条件子技、选择入口及公共专项分别按原合同审核；父通过不能替代子通过。
原角色不降级。真实补充身份按其实际双1/双30及同身份1→30/60推进，正常Confirmed保存释放；账号、角色、库存和进度继续保留。准备、施放消耗、切支和派生值改变会如实留痕，不声称所有字段相等。
本轮沿用repair003 Core `39fa911bdf530e5014c5cbba3008167d168357f95ce77f4dcf8a594785601f3d`、验收工具 `97b64558676847f7b2a9022433418ccf65f61b573b40b22d99e0742d8000ed0b`，未新增产品源码编译或部署。所有本轮wrapper绑定与这两个pin一致。手里剑004未编译、未测试、未部署、未通过的候选已精确保存并移出活动编译，003及原始实测证据保留；见[004暂停位点](../implementation/combat/shuriken-owned-rebound-paused-20261022.md)。
当前C表是当前客户端资料，不能冒充准确S端静态定义。能力域候选及来源限制继续显式保留；释放通过不等于官服公式、完整Buff寿命、仇恨因果或GUI已确认，21职业全部技能尚未完成。

## 本轮职业增量

| 职业 | 原通过/纳入 | 当前通过/纳入 | 新增通过记录 | 新增待复验记录 | 当前专项 | 当前来源待核 |
| --- | --- | --- | --- | --- | --- | --- |
| 剑盾 | 17/36 | 31/36 | 14 | 0 | 2 | 20 |
| 升龙棍 | 20/28 | 30/32 | 10 | 0 | 4 | 24 |
| 双手杖 | 26/41 | 32/41 | 6 | 0 | 2 | 19 |
| 太刀 | 28/43 | 39/43 | 11 | 0 | 2 | 17 |
| 小竖琴 | 20/28 | 21/28 | 1 | 0 | 2 | 6 |
| 御神鞭 | 22/39 | 27/39 | 5 | 0 | 2 | 37 |
| 撼魂弦 | 16/33 | 26/37 | 10 | 0 | 4 | 13 |
| 星天球 | 24/46 | 29/46 | 5 | 2 | 2 | 10 |
| 魔枪 | 6/43 | 24/43 | 18 | 0 | 2 | 23 |

## 逐项效果和验收边界

以下均由原单审绑定collection逐条读取；名字取最终当前视图。父53334已通过事实仅作53335来源证据，不重复新增父通过。主F列正式结果按新独审更新，M:R仍是历史巡检记录。

| Key | 职业/技能 | 实际入口 | 本轮记录 | 效果及验收边界 | 问题 | Batch | 原单审 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| 16384:0:52888 | 魔枪／祭礼之枪 | 普通施放 | 已通过 | 本体4次正结果/合计88787；完整效果另验 |  | skill-release-lance-low-rate001-left | [原单审](../../../work/tmp/lance-low-rate001-left-52888-review-20261022.json) |
| 16384:0:52951 | 魔枪／镇魂绞杀 | 普通施放 | 已通过 | 本体2次正结果/合计143477；完整效果另验 |  | skill-release-lance-low-rate001-left | [原单审](../../../work/tmp/lance-low-rate001-left-52951-review-20261022.json) |
| 16384:0:52954 | 魔枪／冰河碎击 | 普通施放 | 已通过 | 本体5次正结果/合计111496；完整效果另验 |  | skill-release-lance-low-rate001-left | [原单审](../../../work/tmp/lance-low-rate001-left-52954-review-20261022.json) |
| 16384:0:52955 | 魔枪／毁灭战枪 | 普通施放 | 已通过 | 本体3次正结果/合计128060；完整效果另验 |  | skill-release-lance-low-rate001-left | [原单审](../../../work/tmp/lance-low-rate001-left-52955-review-20261022.json) |
| 16384:0:52956 | 魔枪／雷鸣惩戒 | 普通施放 | 已通过 | 本体4次正结果/合计128835；完整效果另验 |  | skill-release-lance-low-rate001-left | [原单审](../../../work/tmp/lance-low-rate001-left-52956-review-20261022.json) |
| 16384:0:52961 | 魔枪／舞枪共鸣 | 普通施放 | 已通过 | 已确认释放及本次动作/合法状态；完整效果另验 |  | skill-release-lance-low-rate001-left | [原单审](../../../work/tmp/lance-low-rate001-left-52961-review-20261022.json) |
| 16384:0:52962 | 魔枪／聚力轰炸 | 普通施放 | 已通过 | 本体5次正结果/合计105286；完整效果另验 |  | skill-release-lance-low-rate001-left | [原单审](../../../work/tmp/lance-low-rate001-left-52962-review-20261022.json) |
| 16384:1:52951 | 魔枪／镇魂绞杀 | 普通施放 | 已通过 | 本体2次正结果/合计97093；完整效果另验 |  | skill-release-lance-low-rate002-right | [原单审](../../../work/tmp/lance-low-rate002-right-52951-review-20261022.json) |
| 16384:1:52952 | 魔枪／祭礼之枪 | 普通施放 | 已通过 | 本体4次正结果/合计98525；完整效果另验 |  | skill-release-lance-low-rate002-right | [原单审](../../../work/tmp/lance-low-rate002-right-52952-review-20261022.json) |
| 16384:1:52954 | 魔枪／冰河碎击 | 普通施放 | 已通过 | 本体5次正结果/合计119147；完整效果另验 |  | skill-release-lance-low-rate002-right | [原单审](../../../work/tmp/lance-low-rate002-right-52954-review-20261022.json) |
| 16384:1:52955 | 魔枪／毁灭战枪 | 普通施放 | 已通过 | 本体3次正结果/合计142120；完整效果另验 |  | skill-release-lance-low-rate002-right | [原单审](../../../work/tmp/lance-low-rate002-right-52955-review-20261022.json) |
| 16384:1:52961 | 魔枪／舞枪共鸣 | 普通施放 | 已通过 | 已确认释放及本次动作/合法状态；完整效果另验 |  | skill-release-lance-low-rate002-right | [原单审](../../../work/tmp/lance-low-rate002-right-52961-review-20261022.json) |
| 16384:1:52963 | 魔枪／流雷之怵 | 普通施放 | 已通过 | 本体7次正结果/合计129042；完整效果另验 |  | skill-release-lance-low-rate002-right | [原单审](../../../work/tmp/lance-low-rate002-right-52963-review-20261022.json) |
| 16384:1:52971 | 魔枪／雷鸣惩戒 | 普通施放 | 已通过 | 本体4次正结果/合计166515；完整效果另验 |  | skill-release-lance-low-rate002-right | [原单审](../../../work/tmp/lance-low-rate002-right-52971-review-20261022.json) |
| 2:1:51401 | 剑盾／盾刃重劈 | 普通施放 | 已通过 | 本体4次正结果/合计113286；完整效果另验 |  | skill-release-shield-low-rate003-right | [原单审](../../../work/tmp/shield-low-rate003-right-51401-review-20261022.json) |
| 2:1:51402 | 剑盾／戒慎击退 | 普通施放 | 已通过 | 本体3次正结果/合计58396；完整效果另验 |  | skill-release-shield-low-rate003-right | [原单审](../../../work/tmp/shield-low-rate003-right-51402-review-20261022.json) |
| 2:1:51406 | 剑盾／盾墙 | 普通施放 | 已通过 | 已确认释放及本次动作/合法状态；完整效果另验 |  | skill-release-shield-low-rate003-right | [原单审](../../../work/tmp/shield-low-rate003-right-51406-review-20261022.json) |
| 2:1:51407 | 剑盾／破胆怒吼 | 普通施放 | 已通过 | 已确认释放及本次动作/合法状态；完整效果另验 |  | skill-release-shield-low-rate003-right | [原单审](../../../work/tmp/shield-low-rate003-right-51407-review-20261022.json) |
| 2:1:51408 | 剑盾／备战示威 | 普通施放 | 已通过 | 已确认释放及本次动作/合法状态；完整效果另验 |  | skill-release-shield-low-rate003-right | [原单审](../../../work/tmp/shield-low-rate003-right-51408-review-20261022.json) |
| 2:1:51409 | 剑盾／反击突刺 | 普通施放 | 已通过 | 本体4次正结果/合计112372；完整效果另验 |  | skill-release-shield-low-rate003-right | [原单审](../../../work/tmp/shield-low-rate003-right-51409-review-20261022.json) |
| 2:1:52872 | 剑盾／雷击领域 | 普通施放 | 已通过 | 本体7次正结果/合计137160；完整效果另验 |  | skill-release-shield-low-rate003-right | [原单审](../../../work/tmp/shield-low-rate003-right-52872-review-20261022.json) |
| 2:1:53094 | 剑盾／反击挥砍 | 普通施放 | 已通过 | 本体4次正结果/合计143472；完整效果另验 |  | skill-release-shield-low-rate003-right | [原单审](../../../work/tmp/shield-low-rate003-right-53094-review-20261022.json) |
| 2:1:53099 | 剑盾／疾雷旋刃 | 普通施放 | 已通过 | 本体3次正结果/合计479974；完整效果另验 |  | skill-release-shield-low-rate003-right | [原单审](../../../work/tmp/shield-low-rate003-right-53099-review-20261022.json) |
| 2:1:51413 | 剑盾／晕眩飞跃 | 蓄力后松键 | 已通过 | 本体2次正结果/合计111500；完整效果另验 |  | skill-release-shield-low-rate004-held | [原单审](../../../work/tmp/shield-low-rate004-held-51413-review-20261022.json) |
| 32768:0:62005 | 撼魂弦／跳跃 | 原生跳跃 | 已通过 | 真实原生起跳/动作/结果及当前飞行结束窗通过；没有落地ACK或图形表现证明 | 专项入口独审；不以普通Spell回执数量判定。 | skill-release-remp-low-rate005-left | [原单审](../../../work/tmp/remp-low-rate005-left-62005-review-20261022.json) |
| 32768:0:62006 | 撼魂弦／二段跳 | 原生二段跳 | 已通过 | 真实原生起跳/动作/结果及当前飞行结束窗通过；没有落地ACK或图形表现证明 | 专项入口独审；不以普通Spell回执数量判定。 | skill-release-remp-low-rate005-left | [原单审](../../../work/tmp/remp-low-rate005-left-62006-review-20261022.json) |
| 32768:1:62005 | 撼魂弦／跳跃 | 原生跳跃 | 已通过 | 真实原生起跳/动作/结果及当前飞行结束窗通过；没有落地ACK或图形表现证明 | 专项入口独审；不以普通Spell回执数量判定。 | skill-release-remp-low-rate006-right | [原单审](../../../work/tmp/remp-low-rate006-right-62005-review-20261022.json) |
| 32768:1:62006 | 撼魂弦／二段跳 | 原生二段跳 | 已通过 | 真实原生起跳/动作/结果及当前飞行结束窗通过；没有落地ACK或图形表现证明 | 专项入口独审；不以普通Spell回执数量判定。 | skill-release-remp-low-rate006-right | [原单审](../../../work/tmp/remp-low-rate006-right-62006-review-20261022.json) |
| 16384:0:52886 | 魔枪／祭礼之枪 | 普通施放 | 已通过 | 本体4次正结果/合计28862；完整效果另验 |  | skill-release-lance-low-rate007-low1-left | [原单审](../../../work/tmp/lance-low-rate007-low1-left-52886-review-20261022.json) |
| 16384:1:52969 | 魔枪／雷鸣惩戒 | 普通施放 | 已通过 | 本体4次正结果/合计34920；完整效果另验 |  | skill-release-lance-low-rate008-low1-right | [原单审](../../../work/tmp/lance-low-rate008-low1-right-52969-review-20261022.json) |
| 16384:0:52887 | 魔枪／祭礼之枪 | 普通施放 | 已通过 | 本体4次正结果/合计27314；完整效果另验 |  | skill-release-lance-low-rate009-mid30-left | [原单审](../../../work/tmp/lance-low-rate009-mid30-left-52887-review-20261022.json) |
| 16384:1:52970 | 魔枪／雷鸣惩戒 | 普通施放 | 已通过 | 本体4次正结果/合计38648；完整效果另验 |  | skill-release-lance-low-rate010-mid30-right | [原单审](../../../work/tmp/lance-low-rate010-mid30-right-52970-review-20261022.json) |
| 524288:0:53319 | 星天球／星曜解放．奥秘-XV | starball-resource-release | 已通过 | 已确认释放及本次动作/合法状态；完整效果另验 |  | skill-release-orb-low-rate011-left | [原单审](../../../work/tmp/orb-low-rate011-left-53319-review-20261022.json) |
| 524288:0:53321 | 星天球／星曜解放．夜惑-XV | starball-resource-release | 已通过 | 已确认释放及本次动作/合法状态；完整效果另验 |  | skill-release-orb-low-rate011-left | [原单审](../../../work/tmp/orb-low-rate011-left-53321-review-20261022.json) |
| 524288:0:53322 | 星天球／星曜解放．灭世-XV | starball-resource-release | 已通过 | 已确认释放及本次动作/合法状态；完整效果另验 |  | skill-release-orb-low-rate011-left | [原单审](../../../work/tmp/orb-low-rate011-left-53322-review-20261022.json) |
| 524288:1:53313 | 星天球／星曜解放．夜惑 | starball-resource-release | 已通过 | 已确认释放及本次动作/合法状态；完整效果另验 |  | skill-release-orb-low-rate014-right-single | [原单审](../../../work/tmp/orb-low-rate014-right-single-53313-review-20261022.json) |
| 131072:1:52561 | 御神鞭／神炎断裁 | 普通施放 | 已通过 | 本体2次正结果/合计48623；完整效果另验 |  | skill-release-whip-low-rate015-low1-right | [原单审](../../../work/tmp/whip-low-rate015-low1-right-52561-review-20261022.json) |
| 32768:0:53179 | 撼魂弦／宣死雷临 | 普通施放 | 已通过 | 本体2次正结果/合计34322；完整效果另验 |  | skill-release-remp-low-rate016-low1-left | [原单审](../../../work/tmp/remp-low-rate016-low1-left-53179-review-20261022.json) |
| 32768:0:53182 | 撼魂弦／混音魔击 | 普通施放 | 已通过 | 本体1次正结果/合计36012；完整效果另验 |  | skill-release-remp-low-rate016-low1-left | [原单审](../../../work/tmp/remp-low-rate016-low1-left-53182-review-20261022.json) |
| 32768:1:53183 | 撼魂弦／热音四射 | 普通施放 | 已通过 | 本体6次正结果/合计43653；完整效果另验 |  | skill-release-remp-low-rate017-low1-right | [原单审](../../../work/tmp/remp-low-rate017-low1-right-53183-review-20261022.json) |
| 131072:0:52982 | 御神鞭／血舞鞭 | 普通施放 | 已通过 | 本体6次正结果/合计40639；完整效果另验 |  | skill-release-whip-low-rate018-mid30-left | [原单审](../../../work/tmp/whip-low-rate018-mid30-left-52982-review-20261022.json) |
| 131072:1:52884 | 御神鞭／神炎断裁 | 普通施放 | 已通过 | 本体2次正结果/合计48419；完整效果另验 |  | skill-release-whip-low-rate019-mid30-right | [原单审](../../../work/tmp/whip-low-rate019-mid30-right-52884-review-20261022.json) |
| 32768:0:52924 | 撼魂弦／混音魔击 | 普通施放 | 已通过 | 本体1次正结果/合计40682；完整效果另验 |  | skill-release-remp-low-rate020-mid30-left | [原单审](../../../work/tmp/remp-low-rate020-mid30-left-52924-review-20261022.json) |
| 32768:0:53180 | 撼魂弦／宣死雷临 | 普通施放 | 已通过 | 本体2次正结果/合计37485；完整效果另验 |  | skill-release-remp-low-rate020-mid30-left | [原单审](../../../work/tmp/remp-low-rate020-mid30-left-53180-review-20261022.json) |
| 32768:1:53184 | 撼魂弦／热音四射 | 普通施放 | 已通过 | 本体6次正结果/合计45597；完整效果另验 |  | skill-release-remp-low-rate021-mid30-right | [原单审](../../../work/tmp/remp-low-rate021-mid30-right-53184-review-20261022.json) |
| 131072:0:52983 | 御神鞭／血舞鞭 | 普通施放 | 已通过 | 本体6次正结果/合计42905；完整效果另验 |  | skill-release-whip-low-rate022-high60-left | [原单审](../../../work/tmp/whip-low-rate022-high60-left-52983-review-20261022.json) |
| 131072:0:52992 | 御神鞭／破风横扫 | 普通施放 | 已通过 | 本体1次正结果/合计37918；完整效果另验 |  | skill-release-whip-low-rate022-high60-left | [原单审](../../../work/tmp/whip-low-rate022-high60-left-52992-review-20261022.json) |
| 524288:1:53318 | 星天球／星曜解放．月光-III | starball-resource-release | 待复验 | 本次条件拒绝，未释放；轮盘/资源前置和完整效果待核 | 实际正登记88且已发送单次合法原生请求；Map preflight以StarballUnavailable拒绝，并返回map-fixed-skill-admission-rejected。无Accepted/动作及完整End，不标绿。DestinyBefore/After均1只证明该计数观察值，不能证明轮盘/资源前置已齐备；尚不判定产品故障。 | skill-release-orb-low-rate012-right | [原单审](../../../work/tmp/orb-low-rate012-right-53318-pending-review-20261022.json) |
| 524288:1:53335 | 星天球／星殒之地 | 条件触发子技 | 待复验 | 父53334真实请求及当前条件子源Catalog已核；53335完整正式验收尚未完成 | 当前公共ground-field及完整子图Catalog均Qualified；父53334普通独审通过但本次不重复记父通过。53335专审在原wrapper引用的003 BuildProof缺SourcesFrozen字段时KeyError退出，未生成通过输出；保留原proof/wrapper/失败，不修改审核器。首次export guard曾因沿用LASTEXITCODE报错，但实际Catalog已生成且Qualified；该guard错误仅root本轮工具返回可见，不冒称文件独审。 | skill-release-orb-low-rate013-field | [原单审](../../../work/tmp/orb-low-rate013-field-53335-pending-review-20261022.json) |
| 8:0:52808 | 双手杖／冰风暴 | 普通施放 | 已通过 | 本体1次正结果/合计36827；完整效果另验 |  | skill-release-staff-low-rate023-tier1-left-ordinary-001 | [原单审](../../../work/tmp/staff-low-rate023-tier1-left-ordinary-001-52808-review-20261022.json) |
| 8:1:52811 | 双手杖／火陨石 | 普通施放 | 已通过 | 本体1次正结果/合计35702；完整效果另验 |  | skill-release-staff-low-rate023-tier1-right-ordinary-001 | [原单审](../../../work/tmp/staff-low-rate023-tier1-right-ordinary-001-52811-review-20261022.json) |
| 8:1:52817 | 双手杖／瞬雷术 | 普通施放 | 已通过 | 本体1次正结果/合计22289；完整效果另验 |  | skill-release-staff-low-rate023-tier1-right-ordinary-001 | [原单审](../../../work/tmp/staff-low-rate023-tier1-right-ordinary-001-52817-review-20261022.json) |
| 8:0:52809 | 双手杖／冰风暴 | 普通施放 | 已通过 | 本体1次正结果/合计41271；完整效果另验 |  | skill-release-staff-low-rate023-tier30-left-ordinary-001 | [原单审](../../../work/tmp/staff-low-rate023-tier30-left-ordinary-001-52809-review-20261022.json) |
| 8:1:52812 | 双手杖／火陨石 | 普通施放 | 已通过 | 本体1次正结果/合计32542；完整效果另验 |  | skill-release-staff-low-rate023-tier30-right-ordinary-001 | [原单审](../../../work/tmp/staff-low-rate023-tier30-right-ordinary-001-52812-review-20261022.json) |
| 8:1:52818 | 双手杖／瞬雷术 | 普通施放 | 已通过 | 本体1次正结果/合计30297；完整效果另验 |  | skill-release-staff-low-rate023-tier30-right-ordinary-001 | [原单审](../../../work/tmp/staff-low-rate023-tier30-right-ordinary-001-52818-review-20261022.json) |
| 1024:0:52877 | 太刀／飞燕返 | 普通施放 | 已通过 | 本体3次正结果/合计41443；完整效果另验 |  | skill-release-katana-low-rate024-tier1-left-ordinary-001 | [原单审](../../../work/tmp/katana-low-rate024-tier1-left-ordinary-001-52877-review-20261022.json) |
| 1024:1:52412 | 太刀／煌龙闪 | 普通施放 | 已通过 | 本体1次正结果/合计39377；完整效果另验 |  | skill-release-katana-low-rate024-tier1-right-ordinary-001 | [原单审](../../../work/tmp/katana-low-rate024-tier1-right-ordinary-001-52412-review-20261022.json) |
| 1024:1:52413 | 太刀／一瞬千斩 | 普通施放 | 已通过 | 本体6次正结果/合计46726；完整效果另验 |  | skill-release-katana-low-rate024-tier1-right-ordinary-001 | [原单审](../../../work/tmp/katana-low-rate024-tier1-right-ordinary-001-52413-review-20261022.json) |
| 1024:1:52422 | 太刀／暗牙突 | 普通施放 | 已通过 | 本体1次正结果/合计56956；完整效果另验 |  | skill-release-katana-low-rate024-tier1-right-ordinary-001 | [原单审](../../../work/tmp/katana-low-rate024-tier1-right-ordinary-001-52422-review-catalog-recheck-20261022.json) |
| 1024:0:52405 | 太刀／居合斩 | 蓄力后松键 | 已通过 | 本体1次正结果/合计69111；完整效果另验 |  | skill-release-katana-low-rate024-tier1-left-held-52405-001 | [原单审](../../../work/tmp/katana-low-rate024-tier1-left-held-52405-001-52405-review-20261022.json) |
| 1024:0:52410 | 太刀／疾龙闪 | 蓄力后松键 | 已通过 | 本体4次正结果/合计40866；完整效果另验 |  | skill-release-katana-low-rate024-tier1-left-held-52410-001 | [原单审](../../../work/tmp/katana-low-rate024-tier1-left-held-52410-001-52410-review-20261022.json) |
| 1024:0:52878 | 太刀／飞燕返 | 普通施放 | 已通过 | 本体3次正结果/合计44151；完整效果另验 |  | skill-release-katana-low-rate024-tier30-left-ordinary-001 | [原单审](../../../work/tmp/katana-low-rate024-tier30-left-ordinary-001-52878-review-20261022.json) |
| 1024:1:52414 | 太刀／煌龙闪 | 普通施放 | 已通过 | 本体1次正结果/合计40366；完整效果另验 |  | skill-release-katana-low-rate024-tier30-right-ordinary-001 | [原单审](../../../work/tmp/katana-low-rate024-tier30-right-ordinary-001-52414-review-20261022.json) |
| 1024:1:52415 | 太刀／一瞬千斩 | 普通施放 | 已通过 | 本体6次正结果/合计49048；完整效果另验 |  | skill-release-katana-low-rate024-tier30-right-ordinary-001 | [原单审](../../../work/tmp/katana-low-rate024-tier30-right-ordinary-001-52415-review-20261022.json) |
| 1024:1:52423 | 太刀／暗牙突 | 普通施放 | 已通过 | 本体1次正结果/合计40761；完整效果另验 |  | skill-release-katana-low-rate024-tier30-right-ordinary-001 | [原单审](../../../work/tmp/katana-low-rate024-tier30-right-ordinary-001-52423-review-20261022.json) |
| 1024:0:52843 | 太刀／居合斩 | 蓄力后松键 | 已通过 | 本体1次正结果/合计67183；完整效果另验 |  | skill-release-katana-low-rate024-tier30-left-held-52843-001 | [原单审](../../../work/tmp/katana-low-rate024-tier30-left-held-52843-001-52843-review-20261022.json) |
| 262144:0:51552 | 升龙棍／龙血怒放 | 普通施放 | 已通过 | 已确认释放及本次动作/合法状态；完整效果另验 |  | skill-release-dragonstaff-low-rate025-tier1-left-ordinary-001 | [原单审](../../../work/tmp/dragonstaff-low-rate025-tier1-left-ordinary-001-51552-review-20261022.json) |
| 262144:0:51567 | 升龙棍／龙刹击 | 普通施放 | 已通过 | 本体3次正结果/合计38986；完整效果另验 |  | skill-release-dragonstaff-low-rate025-tier1-left-ordinary-001 | [原单审](../../../work/tmp/dragonstaff-low-rate025-tier1-left-ordinary-001-51567-review-20261022.json) |
| 262144:1:51571 | 升龙棍／龙血怒放 | 普通施放 | 已通过 | 已确认释放及本次动作/合法状态；完整效果另验 |  | skill-release-dragonstaff-low-rate025-tier1-right-ordinary-001 | [原单审](../../../work/tmp/dragonstaff-low-rate025-tier1-right-ordinary-001-51571-review-20261022.json) |
| 262144:1:51574 | 升龙棍／暴风碎雪 | 普通施放 | 已通过 | 本体5次正结果/合计49735；完整效果另验 |  | skill-release-dragonstaff-low-rate025-tier1-right-ordinary-001 | [原单审](../../../work/tmp/dragonstaff-low-rate025-tier1-right-ordinary-001-51574-review-20261022.json) |
| 262144:0:51568 | 升龙棍／龙刹击 | 普通施放 | 已通过 | 本体3次正结果/合计37311；完整效果另验 |  | skill-release-dragonstaff-low-rate025-tier30-left-ordinary-001 | [原单审](../../../work/tmp/dragonstaff-low-rate025-tier30-left-ordinary-001-51568-review-20261022.json) |
| 262144:0:62005 | 升龙棍／跳跃 | 原生跳跃 | 已通过 | 真实原生起跳/动作/结果及当前飞行结束窗通过；没有落地ACK或图形表现证明 | 专项入口独审；不以普通Spell回执数量判定。 | skill-release-dragonstaff-low-rate025-tier30-left-common-001 | [原单审](../../../work/tmp/dragonstaff-low-rate025-tier30-left-common-001-62005-review-20261022.json) |
| 262144:0:62006 | 升龙棍／二段跳 | 原生二段跳 | 已通过 | 真实原生起跳/动作/结果及当前飞行结束窗通过；没有落地ACK或图形表现证明 | 专项入口独审；不以普通Spell回执数量判定。 | skill-release-dragonstaff-low-rate025-tier30-left-common-001 | [原单审](../../../work/tmp/dragonstaff-low-rate025-tier30-left-common-001-62006-review-20261022.json) |
| 262144:1:51575 | 升龙棍／暴风碎雪 | 普通施放 | 已通过 | 本体5次正结果/合计41454；完整效果另验 |  | skill-release-dragonstaff-low-rate025-tier30-right-ordinary-001 | [原单审](../../../work/tmp/dragonstaff-low-rate025-tier30-right-ordinary-001-51575-review-20261022.json) |
| 262144:1:62005 | 升龙棍／跳跃 | 原生跳跃 | 已通过 | 真实原生起跳/动作/结果及当前飞行结束窗通过；没有落地ACK或图形表现证明 | 专项入口独审；不以普通Spell回执数量判定。 | skill-release-dragonstaff-low-rate025-tier30-right-common-001 | [原单审](../../../work/tmp/dragonstaff-low-rate025-tier30-right-common-001-62005-review-20261022.json) |
| 262144:1:62006 | 升龙棍／二段跳 | 原生二段跳 | 已通过 | 真实原生起跳/动作/结果及当前飞行结束窗通过；没有落地ACK或图形表现证明 | 专项入口独审；不以普通Spell回执数量判定。 | skill-release-dragonstaff-low-rate025-tier30-right-common-001 | [原单审](../../../work/tmp/dragonstaff-low-rate025-tier30-right-common-001-62006-review-20261022.json) |
| 2:1:51403 | 剑盾／晕眩飞跃 | 普通施放 | 已通过 | 本体2次正结果/合计30392；完整效果另验 |  | skill-release-shield-low-rate026-tier1-right-ordinary-001 | [原单审](../../../work/tmp/shield-low-rate026-tier1-right-ordinary-001-51403-review-20261022.json) |
| 2:1:51404 | 剑盾／反射盾 | 普通施放 | 已通过 | 已确认释放及本次动作/合法状态；完整效果另验 |  | skill-release-shield-low-rate026-tier1-right-ordinary-001 | [原单审](../../../work/tmp/shield-low-rate026-tier1-right-ordinary-001-51404-review-20261022.json) |
| 2:1:52870 | 剑盾／雷击领域 | 普通施放 | 已通过 | 本体7次正结果/合计28078；完整效果另验 |  | skill-release-shield-low-rate026-tier1-right-ordinary-001 | [原单审](../../../work/tmp/shield-low-rate026-tier1-right-ordinary-001-52870-review-20261022.json) |
| 2:1:52871 | 剑盾／雷击领域 | 普通施放 | 已通过 | 本体7次正结果/合计29354；完整效果另验 |  | skill-release-shield-low-rate026-tier30-right-ordinary-001 | [原单审](../../../work/tmp/shield-low-rate026-tier30-right-ordinary-001-52871-review-20261022.json) |
| 128:1:51704 | 小竖琴／摇滚电音 | 普通施放 | 已通过 | 本体1次正结果/合计45249；完整效果另验 |  | skill-release-harp-low-rate027-tier1-right-ordinary-001 | [原单审](../../../work/tmp/harp-low-rate027-tier1-right-ordinary-001-51704-review-20261022.json) |
| 524288:1:53304 | 星天球／巨神崩落 | 普通施放 | 已通过 | 本体4次正结果/合计153736；完整效果另验 |  | skill-release-orb-low-rate028-tier1-right-ordinary-001 | [原单审](../../../work/tmp/orb-low-rate028-tier1-right-ordinary-001-53304-review-20261022.json) |

## 两条星球待复验及原始失败

53318已有合法来源和实际正登记88，发送真实C41097后收到拒绝S40994；同一输入在Map产生StarballUnavailable preflight及派生map-fixed-skill-admission-rejected两条诊断。命运点观察值1不证明轮盘/资源前置已齐备；本轮未进入Accepted/动作/完整End，先记条件待复验，不判定产品故障。原53313审核在同批捕获这两条拒绝而退出的原日志保留，后继独立输入按其自己的单审记录。
53335父53334真实输入及当前ground-field/完整子图Catalog已Qualified，但子专审在原wrapper引用的003 BuildProof缺SourcesFrozen字段时KeyError退出，没有正式通过输出。首次export guard因沿用LASTEXITCODE报错仅见root本轮工具返回；实际导出JSON/文件Qualified可独核且未重放，不能伪称guard报错原文也在该文件中。原proof、wrapper、首次失败和子专审失败均保留，没有硬改审核器补绿。

## 真实业务数据保留及实际变化

以下三份已完成业务审计与第三批原执行报告分别绑定；数据保留指身份、既有资产和进度保留，不等于全库或全字段不变。
- [主魔枪/剑盾前后业务审计](../../../work/tmp/low-rate-main-business-audit-20261022.json)。
- [主撼魂弦/星球及新增魔枪业务审计](../../../work/tmp/low-rate-secondary-business-audit-20261022.json)。
- [御神鞭/撼魂弦逐档生命周期审计](../../../work/tmp/low-rate-progressive-tier-business-audit-20261022.json)。
- [第三批原native执行及角色保留记录](../../../work/tmp/low-rate023-028-native-business-handoff-20261022.json)。

| 角色 | 材料模板/实例 | 数量前→后 | 已核责任输入 |
| --- | --- | --- | --- |
| 2966 | 18934/1119715 | 94→92 | lance-low-rate001-left／技能52961×1；lance-low-rate002-right／技能52961×1 |
| 2962 | 11110/1119703 | 81→80 | shield-low-rate003-right／技能51408×1 |
角色2966武器模板18747/实例1119808耐久94→92保留实差，未单独核准到具体动作；不恢复或补偿。主魔枪保存HP19289→1由本轮公共GM恢复验收准备fence解释，在线后续治疗HP仍遵守内存契约，不擅自写回。
新增魔枪低1/中30以及御神鞭、撼魂弦首次准备到native后的币从无条目变为10000000、容器2→6，切支、派生属性、Packet180等变化已在完整Snapshot差异中逐项列出。初始武器×1及材料200的补给请求与实际实例保留；后继同journal升级未删除或降级，也不把这些阶段写成所有字段相等。
角色2987武器模板19920/实例1351170耐久100→99同样保留实差，具体责任动作未单独归因。

## 保存位点、完整性及接续

原707条历史与519个已有通过保留；其它非本轮context行、来源行509、265公式及M:R历史巡检列按独立saved-byte审计保留（该审计核对7338个巡检单元格）。本轮变化只进入正式结果和新增原单审；不重写旧失败，也不由本次文档维护重复实测、全量回归或部署。
- [repair003基线point](../../../work/tmp/shuriken-repair003-saved001-20261021-immutable-point.json)。
- [最终不可变保存point](../../../work/tmp/low-rate-next-saved001-20261022-immutable-point.json)；[最终独立saved-byte审计](../../../work/tmp/low-rate-final-independent-saved-audit-20261022.json)。
- [最新原XLSX](../../../work/outputs/01a14ae8-936b-7f71-8176-3718af8d53ed/职业技能释放验收.xlsx)。
- [本轮文档改写前原件及hash清单](../../../work/tmp/low-rate-document-preservation-20261022.json)；[实际文档更新hash清单](../../../work/tmp/low-rate-documentation-update-20261022.json)。
接续仍优先最低通过率的魔枪选择/资源入口，按[公共捕获计划](../../../work/tmp/lance-choice-common-capture-plan-20261022.json)及当时最新view确认实际余项；不为最后单项新改合同，遇难项先记后转。
