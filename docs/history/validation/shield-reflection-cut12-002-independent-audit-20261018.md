# 剑盾反射 CUT12-002 原帧与双日志失败独立审计

本批 **51404接纳，且有一次准确51370实际反伤335及BossHP闭合；完整三段验收仍未通过**。06:35:54同native身份的普通51370与事件投影发生真实碰撞，剑盾观察器随后退出。缺失原根Remove的超时是后续观察失败，不把它单独当成期限机制根因，也不把本次写成完全未反射或Boss胜利。

原件目录 `work/logs/20261018/shield-reflection-cut12-002/`。独立重解775帧，6份批次原件及5份console/post共11份长度与SHA审计前后不变。详细JSON `work/tmp/shield-reflection-cut12-002-independent-audit-20261018.json` SHA-256 **6B575FA532A38013B243271294C7FE28D1A28C2D0F2E0B8EE067F76982E1AEE3**；精简结果 `work/tmp/shield-reflection-cut12-002-independent-summary-20261018.json`。本处理仅只读原件/源码并新增审计材料，无生产/测试/构建/服务/live/PG操作。

## 固定运行身份与有界双日志

run.json绑定C12 Map PID9328、实例 `6aec8975-00bd-4481-bb71-549793c98bb9`、Core `F9018367B56E34992712989A6D0A4921ACA7F2CD2E151E9ED345FEAA712BBB06`，harness `3581B40D6EBE835718C9B0B60833F7360D326A41DDD3E66E2405EE78EAC5E475`。没有用随后待构建源码冒充本次运行。

同实例日志目录为 `work/logs/20261017/services/map/6aec897500bd4481bb71549793c98bb9/`：

| 日志固定区间 | 字节 | SHA-256 | 独立副本 |
| --- | ---: | --- | --- |
| stdout [9525,33515) | 23990 | 77BB9D1F80A98B92D7B904421928FDE603DB508A868591D27A663770138F727D | work/tmp/shield-reflection-cut12-002-independent-map-stdout-bounded.raw.log |
| stderr [0,2355) | 2355 | A9D2C1A973555A29807EBFC278B0BE0B8420AAEEDA64ECE4521C5DD4B7B64FDC | work/tmp/shield-reflection-cut12-002-independent-map-stderr-bounded.raw.log |

stdout区间与本批原 `map-append.raw.log` 逐字节一致，stderr为审计时固定的同实例前缀；结束前重新核对同原区间，均未变。stdout原scope无owner clock诊断不能代替stderr无发布故障；后续日志追加不属于这两份固定范围。

## 基线与一次真实51404

复用真实剑盾2962、小竖琴2963，双方已满HP，准备记录均 `already-full-no-command`，没有为本次主动GM回血；实际Move/ACK将盾放在Boss侧2.5m、琴再错开8m。均无出战宠。当前61103 template level47、HP13643906；最早原生S36124是C000034B/3221226315、wire level1、HP=Max13643906，随后双方各有key6 +1，不能用晚期Max13643907覆盖原出生。

盾一次普通pull实际30700、BossHP-30700。基线自然Boss普通1782与盾本人HP-1782相差约3.31ms；盾66331→64549，Boss13613206保持，未观察51370反伤，baseline原门通过。

真实C41097请求 `89A0CCC8000000000000` 发51404，原生40994确认与16863/cast2均存在；1接纳、1动作、0拒绝、0取消。本人准确S17501发布51370/source481、stack1、剩余259t。源当前左60正规根的ordinary2037(100,20)与2002(15)不同于事件slots1/2的条件和1004(5,5)；技能接纳和正式载体出生不代替数值、事件概率或到期验收。

## 实际335反伤与未闭合active门

准确盾本人S45144为：

`58B0920B00004B0300C0AAC8000000000100B1FEFFFF00000000`

独立解码source2962、targetC000034B、effect51370、HP属性0、单差量 **-335**。它是剑盾最后保存帧，At724719032764，按本批原Clock锚约06:35:54.000397；Boss **13613206→13612871** 与该差量一致，琴本人随后也有准确Boss S53742 -335。因此这次实际反伤存在，不能抹成“只有动作、没有效果”。

此前新Boss普通Started的展示量2096、animation1020已收到，但对应最终FFFF切片没有送达剑盾流。邻近本人HP分别 **-1677、+3970**，另有source0/3970/恢复flag的S219；二者分开保留，不能用净+2293倒推来伤。335与本地20%候选相容，但缺准确最终cut且混有恢复，原 `InputHpIsolated=false`、`Matches=null`、active `Passed=false` 正确保留；不宣布精确20%反射或5%自愈、50%概率/10秒CD已隔离。

## 准确碰撞先于后续期限超时

stderr原始两份实例都属于2962/准确incarnation `c67f8a10f2c842ec98171affe63b3c0e`、effect51370、level98、stack1、MultipleSources=false、nativeSource481：

| 正式runtime实例 | 种类 | appliedTicks | expiresTicks | 期限 |
| --- | --- | ---: | ---: | --- |
| 4596139192fb4c4eb642a56f82114da6 | 普通载体，eventProjection=False | 1324171959 | 1584171959 | 26秒 |
| 3638b553e6b047b588b9f80d3f294037 | eventProjection=True | 1345283061 | 1346283061 | 0.1秒 |

普通载体与事件投影占用同native身份，真实 `Buff native identity collision` 后，**06:35:54.0007278+08:00**记录 `local scene observer failed: actor=2962; lease=c67f8a10...; InvalidDataException`，调用链落在BuffDisplayLifecycle.Prepare→PublishCombatBuffsAsync→RefreshAsync。它紧跟最后反伤帧，按本地UTC/Stopwatch锚约0.33ms；该映射是接收时钟关联，不把它当严格跨进程执行时长。

stdout随后记录 `Map presentation retired: character=2962; reason=presentation-lost`。剑盾原流止于该335帧，琴仍有后续包；因此最终普通cut和原51370 Remove未观察到，与准确发布断链一致。旧failure.json的phase为 `reflection/wait-original-remove`、分类observation-incomplete，保留原错误；独立诊断明确上游实际发布碰撞，不能用没有Remove就认定runtime自然到期没有执行。没有第三expired负对照，三段验收未完成。

## 归巢恢复与存活Boss另分账

06:35:54.0760598的C12正式诊断为：

`biology recovery committed: actor=0xC000034B/64e909794f0a430e98e651305223783e, before=13612871, after=13643907, maximum=13643907, actualHealing=31036, origin=UpdateActorsCore, ... phase=Roam, returns=1`

琴本人随后准确S53742 +31036，独立闭合 **13612871→13643907**。这是实际归巢恢复，有明确origin/phase/returns；不是反伤、额外伤害或剑盾治疗Boss，也不把这个正HP补回旧Siphon数值。盾最后快照仍13612871，是停止接收后的旧视图，不与琴最新归巢快照强作同时相等。

没有Boss准确Dead1、没有自然击杀或工具清除当胜利；`BossVictory=false`，受控Boss存活。无主动恢复施法记录；+3970只保留本人原生恢复和事件投影边界，不捏造治疗输入。

## 正常释放与后续门

双方均实际同代Confirmed：盾2962 epoch27/v280、琴2963 epoch27/v233，OwnerPresent=false、lease0；Road18节点未变、剑盾SelectedBranch0，角色与业务数据保留。release.Failure仍保留原期限观察超时，而Confirmed=true不被该Gameplay失败覆盖。

固定post五实例Ready、47依赖SHA匹配、四端口监听、未决0、Archive Pending1；这不抹去同实例stderr观察器故障。根已暂停依赖live。公共presentation policy的纯一次HP事件投影修复仍另批待构建/发布/真实重放，当前不宣布生效。

本次额外只读复核后续TwoBoss `BossMapLogCapture`：stdout与同目录stderr各自固定offset/bytes/SHA；顶层创建stderr leaf时captureErrorLog=false，故Snapshot在ErrorLog:null终止、Save仅原文件和`.stderr`两个文件；stdout无新增时仅RefreshOwn早返，外层仍调用stderr.Refresh。四类本次碰撞/observer头行能被准确actor scope命中；已新增每行LogPath消除双文件offset歧义。此为源码审阅，尚未执行该新harness，不回填本轮旧stdout-only门。
