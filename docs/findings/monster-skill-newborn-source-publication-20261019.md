# 本轮出生来源的怪物技能结果公共发布修复（2026-10-19）

本次修复公共MonsterSkillEvents发布资格：同一次场景刷新已经await完成S36124出生并登记准确身份的biology，可以发布该刷新内尚未消费的实际技能事件。未修改技能/怪物ID、伤害公式、HP、源图、S45144早期发布或业务数据。本次仅源码和文档收口，没有构建、测试、原生会话、PG操作或部署；当前已运行节点及后续批次由各自证据登记。

## 实际问题与保留原件

[手里剑032/033独立审计](../history/validation/remaining-shuriken-native-left-right-032-033-20261019.md)确认：三个新分身的首个敌方S53742先于其S36124约1–4ms，完整frames没有相配的分身S8941。左总差额114462，右为38654+19390。此前把这些差额解释成“前窗结果”并不成立；原件、差额与拒绝继续保留，不回填为修复通过。

修复前ZoneSceneRuntime在发布前保存previouslyKnown，稍后已await发送changes.Spawned并登记位置/身份，MonsterSkillEvents却仍要求来源ID属于previouslyKnown。新源被拒绝后仍正常推进monsterSkillCursor，导致实际已经提交的首批结果永久失去发布机会。HP同步独立运行，所以敌方HP确实降低。此为本地公共发布问题的源码映射，不是官服公式或客户端图形结论。

旧区域原文及完整源码SHA保存在 `work/tmp/remaining-shuriken-native-032-033-derived.json` 的PublicationSourceRead，原产物SHA为 `bd482e090d8abcc9ec39e5661167a663f2c010c24ac69b4d2c72dea05dccb468`。

## 选择现有准确身份登记

复用nativeCombatAttributeOwners，没有新增snapshot字段。CurrentCombatAttributeSnapshot.Owners来自当前所有actors的token/incarnation，不限于具有属性覆盖或Buff的实体；TrackNativeAttributeOwner在实际出生成功后读取同一snapshot，并在身份不唯一时移除登记。实际移除也会清除此登记，因此它可与已发送位置、当前biology视图共同证明这个准确实例已经在本连接初始化。

新增 `ZoneSceneRuntime.MonsterSkillPublication.cs` 的公共资格辅助函数，MonsterSkillEvents区域调用它们：

- 来源必须有非空事件incarnation，已发送位置/native身份完全等于该事件，仍在当前snapshot身份集合及当前biology视图中。仅凭相同actor数字或全场景存在不能通过；未发布出生、范围外、旧incarnation和已经移除的来源不通过。
- 本人目标仍要求事件Target等于观察者准确lease。biology目标继续要求previouslyKnown，并核对已发送位置、准确Target.Token、当前身份和biology视图；本轮新目标不会因本次源门修复一起放行。
- 保留实际已提交事件允许在源死亡但仍为当前已登记biology时呈现，未添加“当前必须存活”来丢弃死亡前合法结果；已移除的源仍不能发送。
- 构造器起始journal边界、Sequence比较、historyLost裁剪和每次刷新推进cursor全部不变，没有等待、重入缓存、重播或从HP差额虚构事件。迟到连接不能重播构造之前的旧事件；不可见刷新已经消费的旧事件也不会在重入AOI后补播。

该选择与同文件GeneratorActions“本轮出生成功后允许准确当前实例在同刷新发言”的发布顺序一致，同时增加了本技能源/目标的准确实例核对。未简单移除所有来源门，未迁移早于birth的S45144路径，也未要求为每个召唤物单独开通。

## 文件与待验证边界

本轮仅修改 `src/server/Shared/Impact.Gameplay.Core/Scenes/Presentation/ZoneSceneRuntime.cs` 的MonsterSkillEvents条件区，并新增同目录 `ZoneSceneRuntime.MonsterSkillPublication.cs`。完整主文件含此前其它有效改动，本轮没有覆盖或宣称重新实现那些区域。文件清单为 `work/tmp/remaining-newborn-monster-publication-files.json`。本轮编码/冲突/空白与引用轻检通过；修改文件的公共复用检查、必要增量构建和集中原生验证仍待总批次执行，不能将未运行记通过。

后续最小原生验收需使用保留真实角色，明确捕获本次新分身S36124、源/目标准确ID、首个S8941与敌方S53742；本次窗口及完整会话都应分开核算本体/分身/周期，并保留随机Miss和HP钳制。还需核未初始化目标、不可见源、旧incarnation、AOI离开/重入、迟到观察、裁剪后同步及死亡/退休边界不会收到错误或重复结果。原032/033只有其已经实际记录的有限结论，不因源码变化升级。
