# 逐职业木桩：镰刀原等级、保持与耗材专项

2026-10-20。接续关联子技能批次136项，使用同一真实保留角色2960、原four-profession-party-right60 journal。067–079共13批新增21项释放通过，累计157项；左右分支分别计，不表示21职业全部完成。无Boss，未创建夹具、补物、强授技能、清CD、降级、删除账号角色或清业务数据。

## 原角色与运行来源

每批均readExistingOnly/LoadExisting，只通过原生请求切分支，不调用Prepare/Advance。原角色85级、左Level1/XP0、右60、Road[40]在13批实际sources中持续核定；低档52845正登记已保留，没有先补到60。角色正常释放均Confirmed/Retained、准确epoch、无owner/lease0；不以退出0或顶层ReleasePassed单独判通过。

当前客户端SHA256为`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，packageindex为`f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。规范SQLite和当前Catalog为资料来源，不新增V15/IDA研究，不把C表当官服S公式。复用原fix015产品Core0F08…A67、fix016 harness ECD2…9DD与其完整来源/196发布工件证明；本批未改C#、重建或重启服务。

## 实际逐项结果

| 分支 | 技能 | 本次实际效果及验收边界 | 批次 |
| --- | ---: | --- | --- |
| 左 | 52501 | 本体4次正结果/合计302688；完整效果另验 | scythe-left-ordinary-067 |
| 左 | 52502 | 本体2次正结果/合计85911；完整效果另验 | scythe-left-ordinary-067 |
| 左 | 52504 | 本体2次正结果/合计116646；完整效果另验 | scythe-left-ordinary-067 |
| 左 | 52505 | 已确认释放及本次动作/合法状态；完整效果另验 | scythe-left-ordinary-067 |
| 左 | 52510 | 本体1次正结果/合计105352；完整效果另验 | scythe-left-ordinary-067 |
| 右 | 52501 | 本体4次正结果/合计304276；完整效果另验 | scythe-right-ordinary-068 |
| 右 | 52502 | 本体2次正结果/合计90382；完整效果另验 | scythe-right-ordinary-068 |
| 右 | 52504 | 本体2次正结果/合计110235；完整效果另验 | scythe-right-ordinary-068 |
| 右 | 52507 | 本体3次正结果/合计93698；完整效果另验 | scythe-right-ordinary-068 |
| 右 | 52511 | 已确认释放及本次动作/合法状态；完整效果另验 | scythe-right-ordinary-068 |
| 右 | 52506 | 本体12次正结果/合计191750；完整效果另验 | scythe-right-keeping-069 |
| 左 | 52506 | 本体12次正结果/合计182394；完整效果另验 | scythe-left-keeping-070 |
| 右 | 52513 | 已确认释放及本次动作/合法状态；完整效果另验 | scythe-right-shield-073 |
| 右 | 62005 | 真实原生起跳/动作/结果及当前飞行结束窗通过；没有落地ACK或图形表现证明 | scythe-right-ground-jump-074 |
| 右 | 62006 | 真实原生起跳/动作/结果及当前飞行结束窗通过；没有落地ACK或图形表现证明 | scythe-right-air-jump-075 |
| 右 | 62029 | 真实本人源神出场、状态回执、冷却后准确收回通过；源神战斗/成长效果另验 | scythe-right-eidolon-076 |
| 左 | 62005 | 真实原生起跳/动作/结果及当前飞行结束窗通过；没有落地ACK或图形表现证明 | scythe-left-ground-jump-077 |
| 左 | 62006 | 真实原生起跳/动作/结果及当前飞行结束窗通过；没有落地ACK或图形表现证明 | scythe-left-air-jump-078 |
| 左 | 62029 | 真实本人源神出场、状态回执、冷却后准确收回通过；源神战斗/成长效果另验 | scythe-left-eidolon-079 |
| 左 | 52508 | 已确认释放及本次动作/合法状态；完整效果另验；真实材料14586实例1108433数量100→99，原生包/同Confirmed持久核对；完整效果另验 | scythe-left-material-071 |
| 右 | 52508 | 已确认释放及本次动作/合法状态；完整效果另验；真实材料14586实例1108433数量99→98，原生包/同Confirmed持久核对；完整效果另验 | scythe-right-material-072 |

## 保持与伤害归因

公共独审原先错误限定bit36为Kind18，本批补完整当前Kind2/18、原Kind/Flags一致、selector0、单正key0/其余键空与Plan一致。仍要求准确原生停手、reason10、Map相邻周期完整End、Stop不早于末周期、准确Completed/release及terminal emission QPC；bit41正form/reason0仍独立，不顺便放宽其它保持形状。冻结工具SHA `50c9b02e155062f8c8a55b0260213d0960a7420ee2ad921ee25781e07a0545a0`。54项针对性纯内存检查中47负例拒绝，四份旧完整原件回放未改原记录；未执行服务端全量回归。

069右52506本体12次191750，另effect51358四条DOT共87578；070左本体12次182394，另DOT81519，分别单列。两批均同cast两cycle，约2秒实际主动停手后等最后End再发reason10，不宣称自动4秒终止、12秒完整DOT或叠层上限完成。S53742仅闭合本体，S45144效果HP另计，不重复合并。

067左52504本体116646与旧52502 DOT23676分开；52510本体105352、本人DOT34872与旧52502 DOT31931分开。068右52504/52507也各见旧52502 DOT23640，不计为本体。52505只证本人52505 Buff；52511见本人52511/120622 Buff；52513本次只按实际动作/状态证明释放。盾吸收量、治疗/免死、队友和亡灵作用、控制实际位移及完整Buff生命周期不因此通过。

补充独审原件为`work/tmp/scythe-left067-independent-audit-20261020.md`及`work/tmp/scythe-native-068-070-independent-audit-20261020.json`。后者280断言、41原件哈希不变。原木桩收尾kill位于观察窗后，不计本体伤害或自然Buff退休。

## 耗材与公共成本审核

071左、072右52508使用实际C41097中心自身输入、action2120；原35字段14586与当前来源一致。真实库存本批200→199→198，两个独立请求各扣1。释放审核和成本审核分开：普通独审不直接证明成本；新通用材料独审从当前定义推材料/角色，精确绑定cost请求At/Hex/skill到本次真实释放请求，独立核实际初始库存包、完整地址/数量更新、同实例和同Confirmed后的真实持久库存。原native包不携带PG InstanceId，身份靠真实before实例与wire地址闭合。

新入口`scripts/dev/review_native_material_skill_release.py`保留旧太刀脚本；非耗尽与耗尽分支分别核准，执行依赖按内容寻址冻结后绑定证据，不把可变脚本路径绑到历史记录。当前实际两批是非耗尽，不把纯内存耗尽反例检查说成真实库存耗尽通过。30分钟增益自然寿命、全部容器/并发/断线组合、队伍和宠物增益仍未验。

成本首版各29个派生负例拒绝，另核三个内存边界及旧044/054/055完整原件兼容，原件和旧记录不改。真实扣减是实例1108433/槽0的100→99→98，实例1108434/槽1仍100；200→199→198为材料总量。

独立补审又发现首版仅单向join库存observer→whole的通用缺口：在脱离原件的Whole副本额外添加同地址扣数包，首版audit_material仍可能返回。该探针不是实际业务失败；本批两份真实whole各只有4480/8383/17962/52719四帧，与observer按完整Hex/UTC双向一一对应，无漏帧、重复或额外扣数。`work/tmp/scythe-material-071-072-independent-audit-20261020.json`的472断言、23直接原件hash及全composite/frozen源复核作为补审绑定账本VerificationAudits，不增加通过数、不改已冻结首版或原review；原发现保留。

随后公共入口v2补齐五类库存包的完整顺序/Hex/接收角色/数量双向覆盖，仍仅把50ms作为两个原生观察器的UTC配对界限，不借其放宽Map时间轴。源码新SHA `600cba3ac6f03c42c039995f4b8ed0746ac16977ecc841e1cb30ebd2cfb5177d`，新证明`work/tmp/native-material-reviewer-v2-coverage-proof-20261020.json`（SHA `f02d55292ae0dd729bb56499cb7e981eaafe0f2f218cb208aba11dbab72ee9ef`）逐字段确认两真实批除新增Coverage诊断外与v1相同，并准确复现“v1接收、v2拒绝”的Whole-only额外扣1探针。每批34个显式负例、三个派生边界及旧044/054/055只读原件兼容通过，65原件/冻结hash保持，十份执行来源按内容寻址保留；没有新native、重复通过、改写原composite或原AFCB冻结版本。

## 六项原生专项

074–079按每支、每项一个实际会话验证62005、62006、62029。起跳/二段跳需实际高度前置、唯一接纳/动作/结果及完整计算飞行窗；没有原生落地ACK或图形物理全部验收声明。源神召回需本人原队伍登记、当前活的owned birth、状态回执、真实冷却后准确同actor移除及尾窗；不因此验收源神成长或战斗。六项从原专项条目取得独立证据后纳入分母，原487保留、493为加6，未删项缩分母。

| 批次 | 精确Confirmed epoch / assetVersion |
| --- | --- |
| scythe-left-ordinary-067 | 26 / 184 |
| scythe-right-ordinary-068 | 27 / 190 |
| scythe-right-keeping-069 | 28 / 193 |
| scythe-left-keeping-070 | 29 / 198 |
| scythe-left-material-071 | 30 / 202 |
| scythe-right-material-072 | 31 / 208 |
| scythe-right-shield-073 | 32 / 211 |
| scythe-right-ground-jump-074 | 33 / 213 |
| scythe-right-air-jump-075 | 34 / 215 |
| scythe-right-eidolon-076 | 35 / 218 |
| scythe-left-ground-jump-077 | 36 / 222 |
| scythe-left-air-jump-078 | 37 / 224 |
| scythe-left-eidolon-079 | 38 / 227 |

## 后续分档来源的只读导出

新增`scripts/dev/export_weapon_expert_input_contexts.ps1`，只读当前规范库及准确已发布Core，按所有Route/lane的联合边界在两端调用公共Project；不连接账号、不改角色等级、技能、经验或业务库。实际新002导出覆盖21职业/42分支/168个连续区间（1–29、30–59、60–89、90–99），700个登记来源上下文、42条关联来源提名，386个技能定义、363个效果定义。168段的静态登记投影均一致；这不表示完整Map图、全部技能释放或效果通过，22条输入形状诊断与31个效果Program缺口继续保留，不借Map缺口否定Game登记来源，ground-field等家族仍需独立实际合同。当前验收inventory、旧Key、493分母和157通过未因此改变。

002原件`work/tmp/weapon-expert-input-contexts-all21-002-20261020.json`，SHA `114130789466c4d667b0ea1a08975bb4ebb8843eca7ab05346d1ee043a1f3c4a`；实际exit0的来源/输出证明`work/tmp/weapon-expert-input-contexts-all21-002-proof-20261020.json`，SHA `d6d1ec70016633ba5e6b8948e835674cc6aa4bf336b192660131de2e5e72b0bf`；结构/边界拒绝记录在`work/tmp/weapon-expert-input-contexts-all21-002-checks-20261020.json`，六个必要拒绝负例符合预期。可复跑参数及完整镰刀八段见`work/tmp/weapon-expert-input-contexts-all21-handoff-20261020.md`。001原输出及其90条异常原样保留；那些异常是导出器空grant/swap数组的JSON指纹序列化缺陷，不是Catalog、Map消费者或90–99区间拒绝。修正后另开002路径，未改写001。

镰刀左1–29由50895映射52507→52845并提名52848，30–59由50896映射52846并提名52849，60–89由50897映射52847并提名52850；90–99按当前Route/EffectsAt已无这条替换，只保留52510授予。右1–59授予52511，60–89另有52505→52513，90–99无该替换。规范公共最大档99与原lane到89的边界须如实保留：不得自行跨档继承89效果，也不因静态Project一致宣称官服90级业务正确。这是下一批来源资格/候选算法的核准边界，本批没有据此抬原左1或更改产品。

## 工作簿与下一位点

每通过一项即向append-only账本登记、刷新同一本工作簿并独立读回ZIP/XML，21次实际保存证明全部保留。当前21职业、1222上下文、509来源行、493纳入/157通过/336待验、132专项/532来源待核；历史167条。原三页、两表、四状态下拉、18条状态格式、冻结与133汇总公式保留，公式错误为0；没有关闭WPS或重建业务表。

最终工作簿SHA256 `5cc787f24e057fe71f8bb92464d8a80189fc0198c9fd3694f07d52b9030c4f64`，view `3532c5e9075ba909f6dc02330c3306f8a3e8c41a0c4363d0747cd0ee1102b3b3`；独立总证明`work/tmp/skill-release-scythe-native079-final-workbook-proof-20261020.json`绑定全部13批释放、21次保存与精确原件哈希。最终变化区域另用当前已保存XLSX只读渲染目视核对，不据文件校验声称WPS交互或游戏GUI通过。

最终角色2960 epoch38/asset227准确Confirmed/Retained、无owner/lease0。下一批继续镰刀，不转Boss：

- 先补全全职业专精分档来源与既有Key资格迁移。52845/52848/52846/52849已存在旧Key，不能追加重复行；左52850也仍是原未纳入旧行。低档完整来源尚未迁入当前inventory，原493分母不冒称全档闭包。当前左1先保留并验52845/52848，再走公共成长到中档；不能降原60或把全档并集当当前登记。精确缺口见`work/tmp/scythe-low-tier-existing-context-gaps-20261020.md`。
- 52503/实际52512召唤需复用原生六选三和本次新出生/活的本人三宠；52509另走完整typed纯命令提交独审，不造action0/本体伤害/假自身Buff。按本次实际Road登记选键，不默认重置Road，不GM补宠。公共1072要求相应birthType至少一只合法活宠，三只是本次三召唤场景的更强验收门。接入方案见`work/tmp/scythe-readexisting-and-summon-tool-integration-plan-20261020.md`，尚未改C#接入。
- 62009保留真实受击浮空来源缺口，不用本人跳跃、假高度或GM浮空补验；全部隐藏/Road/条件、低档、完整效果和图形表现继续逐项核清。既有失败/候选/旧证据保留，不回填、不减少21职业全技能目标。

当前修改仅审核工具及证据/文档；没有触发额外部署、数据库迁移、全库巡检、备份、角色清理或Boss战斗。
