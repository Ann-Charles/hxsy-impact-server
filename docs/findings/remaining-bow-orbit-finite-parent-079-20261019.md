# 战弓关联shape11的有限父窗口能力（079后续源码，2026-10-19）

079真实右分支52310在准备前被拒，动作0/伤害0/HP0；公共修复后续已进入node100/harness101并取得103单目标有限结果，不能把079原拒绝改为通过。只改`PlayerSkillExecutionAdapter.Orbit.cs`，没有改TargetSkill、Held/51135、原orbit几何、共同预约、HP/结果或协议出口。

## 当前来源与原失败

原件为`work/logs/20261019/remaining-bow-all-right-079/input-2974-52310-6.json`，Map日志`work/logs/20261019/services/map/b788e0611c3e442d896305dd23123bee/stdout.log`第589行，原诊断为`linked-orbit-parent-or-finite-child-root-unqualified/parentKind18/target4/shape0/masks512:512/duration0/additional`。角色2974该批epoch6/v161正常Confirmed；同窗其它Buff51150/52352/50661不归因于没有被接纳的52310。该批52301的51135拒绝是另一个公共源资格问题，不以此修复代验。

只读当前规范f6ca库，先核schema、source/layout及字段字典后按原client_key查询；未fresh PG、未运行Catalog CLI/native/测试。SQLite MCP实际仍绑定旧0431索引库，本次没有消费其业务行。规范身份是Game `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`、Index `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`；C_Spell为87列/`23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`，C_Enchant为63列/`86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`。

原值、208个shape11及全部关联父、选中完整行和字典记录在`work/tmp/remaining-bow-orbit-shape11-079-raw.json`，仅审计输出，不作运行并行资料源。208行中199个kind6、9个kind2；有职业mask的kind2/18关联父在当前库仅下述两组。这个样本计数不是成功白名单。

| 当前关联 | 父完整来源 | shape11子与根 |
| --- | --- | --- |
| 52015→52868 | kind18/target4/shape0/mask64，原53为52868$1$0；父根1070固定39762/count1/目标处/60t，另1081 | 子kind2/mask0，root60t，2051(-3)及1081完整修饰图；原42/50/51=4/1/8，extent3/speed8 |
| 52310→52860 | kind18/target4/shape0/mask512，原53为52860$1$0；父root20t、100%，Enchant kind2/flags0仅2051(1)，没有1070 | 子kind2/mask512、无动作、target4/shape11；root0t、100%，Enchant kind2/flags0且无宏。原42/50/51=3/2/3，原47/49=0、48空、52/53空，extent4/speed13/range50 |

kind18是当前父C_Spell技能类别，现Catalog按原真实登记/Formula接纳，不等于被动macro或天然带固定召唤者；本次父kind18/target4/shape0本来已通过，真正首断口是子根0t。即便去掉首门，下一旧门仍要求固定emitter，无法正确表达52310这类没有召唤图的父。

## 公共类别修复与候选时基

保留原固定发射体类别：完整父程序无Gaps，准确唯一目标处固定emitter/count1、BirthEffectEmitterOnly、完整profile且正寿命与子根寿命一致；子及所有modifier后代仍走原完整图/深度/循环/世界命令门，不将旧法书60t改成新策略。

新增严格玩家关联类别：父kind18/target4/shape0、当前87列；父子非零相同mask、相同完整Spell SHA、真实原53三项关联；父根100%且显式正有限时长≤short.MaxValue，无追加根。父所有根必须完整kind2/flags0、无周期/事件/条件/Start/Once/End/世界命令/授予/替换等，至少有实际已编译基础属性或控制；不能借环绕隐藏部分父图。子只允许已用的generated bit37与0x20、selector0，无嵌套link或额外特殊向量，子根100%/0t且完整kind2/flags0空程序，无属性、控制、宏或副作用。未知参数/图仍返回定位诊断，无按技能ID、职业mask常量或样本数值回退。

新类别使用**父原显式有限窗口**作为有界环绕clock，本行派生20t=2秒。它是根据当前图及“命中后围绕目标连续打击”说明选择的本地策略；父20t本来是定身修饰根期限，不能据此宣称官服投射寿命也是2秒。没有将子原0t改写成2秒，没有生成不存在的固定emitter，没有改字段字典confirmed级别。原42/47..52仍保持ordinal/unverified，原速度仍按既有表现/几何候选使用。

在现几何策略下，3层×2样本形成6 orb、半径2/6/10、orb半径2，2秒3圈、每圈约0.6667秒。上述数字是原值导出与本地几何算法组合，不是当前客户端逐项轨迹或官服伤害次数证据。每orb/lap/准确目标incarnation的碰撞、成功提交后去重、源死亡/离场/cache变更撤销、Install后未知不得Abort、完整HP/护盾/根共同提案及正常结果出口均沿原公共orbit实现。

## 定身资料矛盾与待验

当前52310说明明确写“定身、无法移动”，但现2051(1)被公共DecodeAttribute投为movement.rate +1，不是CandidateEffectControl.NoMove。本次保留这个独立当前文本/候选映射矛盾，没有按52310特判Freeze、没有宣称定身成立；需后续按整类2051原值、说明及真实移动/控制结果核准。

node100后已在103复用真实2974右分支取得52310准备/keyup、父本体与准确52860来源结果；完整证据见下段。继续保留每目标HP、两秒候选窗口/接触去重与其它周期来源的分账。再核源退出/死亡/自然截止、原目标移动/消失与未决cut；旧52015固定60t/真实emitter结果在相关实现变化时定点核。定身/charged release额外图各自有准确来源、当前root与效果门，不能以环绕被接纳一项替代全部通过。

源码清单为`work/tmp/remaining-bow-orbit-079-public-files.json`，冻结hash为`work/tmp/remaining-bow-orbit-079-source-stable.json`。首次冻结阶段只做源码阅读、原值只读审计与定向diff/文档轻检，当时没有构建、测试、native、PG写、部署或服务操作；后续发布及103证据独立如下，079原件及其正常释放保留。

## node100与103真实有限结果

[103](../history/validation/remaining-bow-tachi-public-fixes-102-104-20261019.md)在当前发布实现上Accepted/Action1，父52310=72927，child52860六条中5正/1个有效Miss合5559，另54570五条36385；合敌HP−114871。独立child cast7与45-byte S47988真实存在，Map仅orb0/1在三个lap各提交一次，未按6orb×3圈补18伤。准确source478父19t加入后约2012.806ms撤除，最后child结果后约4168.6ms尾窗无晚发。没有独立field-retired事件，故只验有限launch/三个接触lap、父准确撤除和尾窗；不冒称直接观察field对象退休、定身、官服两秒寿命、全部几何或源退场。角色epoch8/v169正常Confirmed，079失败不回填。
