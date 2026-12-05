# 翔天术与急降：已习得技能的公共执行链（2026-10-16）

## 本批落地

按用户“翔天术和急降的执行链也补齐”，把此前已有的1997/1996效果层接到真正的自身技能请求、学习资格、Formula、时间线、场景接纳、公共效果及物理发布。当前资料对应62048「翔天术」、62049「急降」；生产准入按kind、targetMode、伤害能力和宏图处理整类定义，没有按这两个ID放行。

Game/Map增量编译通过，新增测试已接现有测试入口但未编译/执行，未部署、未重启。当前落地仍是起跳支撑面的有界估计，完整三维地形及普通玩家实体AOI未由本批完成；不能据源码接线宣布当前客户端已经验收。

## 当前证据与来源

规范资料来自`work/runtime/sqlite/impact_client_18_0_1_58.db`，先核对来源、布局、字典，再按client_key查询，没有修改源数据、增加资料副本或执行PG写入。

| 来源 | 本批身份 |
| --- | --- |
| Impact game.bin | SHA256 21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2；base0x140000000 |
| packageindex | SHA256 0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388 |
| C_Spell.ini | V.16/87；SHA256 aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04 |
| C_Enchant.ini | V.3/63；SHA256 a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4 |

已执行`uv run --frozen task ida:check`，并在同一192.168.1.9:13336端点核对模块/完整输入SHA、基址后重读`0x1407E14F0 / RVA0x7E14F0`：定义+356的kind在7..12走另一分支；13进入普通登记值、全局/组14/种类0修正与signed WORD至少1的分支。不能因为服务端旧准入只写2/18，就推断当前kind13没有登记Formula。

本批MCP与静态来源记录在`work/exports/impact58_21b311448cd9/glide-dive-execution-20261016/`。输入、物理通知及V15控制流沿用[前批研究](player-glide-dive-research-20261013.md)和[效果层记录](player-glide-dive-effects-20261013.md)。V15参考仍绑定ZoneServer SHA256 363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f及其原地址，不是本批新读取的V15证据。

当前资料确认两技能kind13/mask0/targetMode1、元素通道7且无伤害系数，动作651/653，基础CD25tenths。根效果来自原63：滑翔根1997、1809、2051、1081及子效果2204；急降根1996。当前g/b/l/s的Motion651均有约0.466s的hit，普通公共调度保留原有tenths截断策略，实际候选效果点约0.4s，已超过250ms高度报告期限。

## 闭合的公共链

```text
C36684 -> 原报告资格 -> Map保留候选相对高度和场景时刻
C41097 -> 排除原内建跳跃 -> 当前自身施法公共入口
        -> Game给出的登记集合/学习资格 -> 当前Formula选行
        -> 当前KFM动作/Motion时序、控制、技能CD和效果图
        -> 场景预约内完整重新资格化 -> TryBegin公共接纳
        -> 精确本次flight/报告接纳事实 -> 原动作与碰撞冲刺
        -> 实际效果点 -> 公共self效果提案/属性/Buff/物理提交
        -> 发送时刻的S47983与活动状态快照
自然估计落地/急降/控制/死亡/租约退休 -> 公共来源撤销
```

### 资料、Formula与根准入

`ClientSkillCatalog`已存在的UtilityAbilities读取/学习判断继续作为唯一登记来源：定义存在不自动习得，未登记仍拒绝；公用技能不塞进职业面板列表。当前`GetLevelAbilities`及Map登记视图继续恢复相同已学集合，本批不另发放技能、不修改角色数据。

`CurrentPlayerSkillFormula`仅补kind13/mask0/targetMode1的登记分支；`ClientTargetedSkillCatalog`要求自身、元素7、无伤害系数/附加属性及有效根，`ClientPlayerSkillTimingCatalog`与`CandidatePlayerSpellEffectRoots.CreateRegistered`同步接受该资格。原来最后一层根仍只接受2/18的问题也已补齐，避免接纳后才拒绝效果。

`PlayerSkillExecutionAdapter.TryAttachSelf`进一步要求完整可编译的根恰好含一个滑翔1997或一个1996，混合/未实现主动空中命令不放行。动作、根、CD、子效果、宏参数均从当前Catalog读取；已有1809冲刺仍走公共Movement预检和当前碰撞，没有复制移动数值或绕开墙体。

技能仍复用Map原有参与者发现、真实预约、完整重新资格化及资源边界。无耗材路径复用Map内存短提交，相关可定位拒绝发生在资源接纳之前；不新增数据库连接、事务或技能专属锁。

### 空中接纳与一次报告

新增`ScenePlayerAirSkillSource/Admission`绑定公共Runtime、准确租约、当前不可变flight与高度偏差。滑翔要求正在普通空中状态、位于支撑面之上、有效移动控制和新鲜/容差合格的报告；急降允许普通空中或滑翔，只检查已有运动，不要求新的C36684。已在滑翔时再次滑翔、已在下降时重复下降、地面和失效来源不接纳。

接纳前的预检不消费报告；真正资源接纳后一次清除该报告，receipt只随本次PendingPlayerTargetSkill存在。效果点在场景门内短暂绑定该receipt，再次核对同一flight、控制、期限、Runtime和租约，以当前预测高度加已接纳偏差生成滑翔，不重新要求报告仍在250ms内。该上下文只包围本次效果提交，其他生产者不能沿用；取消/死亡/退休丢弃Pending即丢弃receipt。

原LocalJumpState与共享flight分工保留。非内建技能请求丢弃其旧跳跃报告副本，避免后续普通跳跃重用；现代Map和旧薄宿主跳跃入口在本地配额处理前检查共享空中状态，记录运动时再次校验。滑翔/急降不能被普通跳跃改成另一份普通飞行。共同技能调度复用动作而不把自身运动能力当作武器攻击，不产生Fury攻击触发或武器磨损。

### 执行、清理与发布

1997按原公共效果执行，2051及1081疲惫子效果/2204冷却贡献走公共来源、属性与撤销链；1996在同一detached图清理飞行关联候选贡献，再提交mode6下降。没有按62050等ID删除效果。

既有自然估计落地、源实例被移除、死亡及租约退休继续清理同一来源。本批补受击浮空/不可移动控制的主动flight撤销；若新的受击浮空已经持有物理通知，不再用旧主动飞行的mode0覆盖它。清理失败保留状态重试，不把未撤销当成功。

`WorldEffectPackets`优先用ActiveAirMotion按发送时刻投影，修复急降事件同时携带旧AirMotion时优先重播旧高度的问题；过期事件投影为停止，不重启已经结束的下降。

`SharedSceneSnapshot.ActiveAirMotions`携带公开、存活、未受预约冻结的活动快照，不推进地图、不读写PG。发布器在原日志之后补当前状态，按租约/开始时刻/mode去重，不按每帧变化的高度反复重启原生物理。已能呈现的实体新进视野或游标丢历史可从当前快照恢复；其他玩家完整外观/AOI仍是原独立缺口，没有把玩家当生物序列化来伪造支持。

## 保留的能力边界

- 当前仍按起跳支撑面计算候选到地时间，没有真实三维坡面/屋顶/跨平台/水域落点或已确认落地ACK；没有急降强写Z=0。
- 飞行关联flag、模式切换与移除业务保留前批V15候选标签，当前原字段未获得新语义证据，不作SQL改名。
- 当前时序Catalog依然要求现有可资格化的1..99级攻速/CD输入；100级及以上的高等级冷却分母没有因kind13接纳被猜测放开。该限制会明确拒绝，后续需补整个高等级公式能力。
- 当前已有显式UtilityAbilities登记可执行；任务get_spell完整奖励生产不由本批新增，定义存在或角色等级高不能隐式获得能力。
- 动作651/653及根效果652/表现资源沿既有技能/效果出口，原生连贯动画、R/双按W/双按S、按键配置及真实客户端效果待集中实机，不把编译当画面证明。

## 必要验证与待集中测试

最终Game与Map各一次必要增量编译均0警告0错误。最初缺Protocol using和旧薄宿主nullable问题已修正；中间一次共享ZoneSceneDefinition/LocalSceneInteraction在途签名差异在当前文件一致后重编通过，本批未覆盖该模块的有效修改。日志为`work/tmp/glide-dive-execution-*-20261016.log`。

16份修改的服务端文件`server:reuse:check --database`通过；24份源码/测试/现行文档的编码、冲突、代码块、本批模块链接及4份归档保真检查通过，选定文件`git diff --check`无空白错误。共享status的源神模块另有在途报告链接尚未落稿，属于本批未修改的模块行，检查单独记录并保留原状。日志/清单在`work/tmp/glide-dive-execution-reuse-check-20261016.log`及`glide-dive-execution-light-check-final-20261016.json`。

未编译测试项目，未跑模块回归、联测、故障注入或全量检查，未改PG、未启动/停止服务。

新增聚焦源码接入现有`CurrentPlayerSkillFormulaTests.Run`和`SharedScenePlayerTargetSkillTests.Run`，待集中执行：

- 当前已登记公用技能Formula与根引用、未学拒绝、错误来源拒绝，四种当前人物模型的真实时间线资格。
- 地面拒绝在资源之前、重复pending不二次消费、报告跨250ms窗口后仍只属于原施法、无新报告急降。
- 滑翔/急降期间普通跳跃互斥、mode8/mode6活动快照、延迟下降通知不会重启过期物理、估计落地退休。

集中/实机另需核验：完整按键与动作/效果呈现、速度/疲惫/CD贡献和撤销、遇墙与特殊地形、NoMove/受击浮空/死亡/换图/断线取消、源实例移除重试、旧租约隔离以及已有实体的晚进视野快照。已有`ActiveAirEffectTests`与碰撞/技能Movement场景继续复用，不为部署重复执行。

四份现行文档修改前完整快照位于`docs/history/snapshots/20261016/glide-dive-execution-before/`，保真清单位于`work/tmp/glide-dive-execution-doc-snapshots-20261016.json`；旧报告不回填为本次功能验收。
