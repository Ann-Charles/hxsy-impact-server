# 友方玩家业务可见性与本人施法出口 2026-10-18

本批为 CUT8 待统一发布的公共修复，不是已部署或实际治疗验收。没有运行live、启停服务、修改真实账号/角色/PG数据、创建场景或身份夹具；ShieldLine测试入口保持冻结。原失败、输入及释放记录不回填。

## 实际拒绝与错误前置

`work/logs/20261018/shield-line-cut7-001/`中51703三次由竖琴2963向剑盾2962施放，均为`target-not-live-visible-friendly-player`。原输入UTC(+08)分别04:13:54.2259014、04:14:10.2841271、04:14:17.8208226；双方实际原生坐标距5、活HP，setup都收到队伍2962的GM成功回包。该回包不替代当刻内部SameTeam或可见性证明。精确请求/拒绝帧、双方位置、队伍回包和原文件SHA见 `work/exports/20261018/shield-line-cut7-001-heal-observer-audit.json`；此前validation片段见 `../../validation/lance-kill-line-native-harness-20261018.md`。

Map友方入口此前复用了`ZoneSceneRuntime.IsVisibleAsync`。它只认已发biology的`sentPositions`，而`LocalSceneState`明确只为Kind.Biology建立出生/AOI列表。peer player没有该membership，故自己可恢复、同队友方被拒；这与ShieldLine测试漏读剑盾本人S8941是两个独立问题。

现有S4038是本人PlayerData初始化，不能向同伴转发；S36124是biology出生，不能拿正号玩家伪注册。完整peer appearance尚未接通也不应自动否定服务端友方业务。按本轮明确授权，改为Map权威的玩家业务interest，保留客户端显示/动画消费独立待验边界。不新建或猜测任何原生协议，不依赖失联IDA，不用V15。

## 公共能力与候选策略

`LocalSceneInterestSelection`从既有biology AOI提取共同纯选择器：实际2D位置、SpawnRadius进入、DespawnRadius保留迟滞、最近优先/actor号稳定次序、MaximumVisibleActors上限；Native biology原有fade的MayEnter也保留。现行AOI没有可复用的遮挡/LOS裁定，本批不声称增加真实地形遮挡，也不另造固定距离。

玩家业务interest是独立实体类别的服务端选择，采用同一当前LocalScenePolicy和选择器，并受该类别MaximumVisibleActors上限；不把它称为已经发给客户端的玩家外观列表或官服人数/遮挡算法。未借同队关系放行全图：候选必须在同一个SharedSceneInstance，正号有效player、有效CharacterId、准确当前非空lease、当前及正式公开活体；排除initializing、retiring、未正式公开出生和被替换实例。业务资格使用`PublishedActor`位置，不拿未共同发布的移动/HP后像授权。

每个连接view在正常刷新和业务查询都更新玩家interest。保留迟滞按完整CombatEffectEntity匹配，旧actor同号的新lease不能继承旧membership。它不写`sentPositions`、不改变`CaptureVisibleActorIdsAsync`的原生biology已发布语义、不发送伪出生包。

`ScenePlayerBusinessVisibility`捕获准确observer lease、目标entity及不可变interest集合。Map友方peer资格钉住这份目标，原`TryGetFriendlySkillTarget`的同队/活体/准确player实体检查仍执行；共同参与者reservation内重新读当前interest和目标，离场、换代或移出业务interest拒绝。原技能范围、公式、完整来源、施法资源及HP/Buff共同提案门保持执行；业务interest不取代技能射程。自己施法沿原本人路径。

## 仅施法者自己的动作出口

仅修准入仍会遇到下一独立门：PlayerSkill journal原先要求目标是自己或native biology已知列表，peer友方的真实施法计划因此可能已提交但不发布自己的Started。

本批将`FriendlyBusinessVisibility`作为typed元数据保留在正式`ScenePlayerTargetSkillProfile/Plan`。发布端只对`item.Plan.Source == observerLease`的Preparing/Started调用公共`OwnsFriendlyPlayerSkillAction`：实际definition须是友方target effect，capture observer/target须与正式plan的目标ID/incarnation完全一致，当前目标仍是原player lease、同队、活体并处于当前业务interest。其后继续经过既有准确target归属门，再复用`TargetedSkillEventPackets.FromEvent`原codec。没有换掉真正目标、把caster改成recipient或让别的peer旁观者收到玩家动作；没有按51703/职业ID做成功例外。取消/完成保留既有本人清理路径。

原生动作包真实发送与客户端能否显示未知peer目标是两项证据。此修改允许施法者自己的实际动作出口，仍不声称完成对方外观、队伍面板或peer动画。受益者实际HP仍从公共恢复共同提交及本人状态同步核对，来源须回到正式runtime提案/日志；不能用一个Started或单独正HP冒充完整治疗验收。正恢复来源表现不因本批混进nativeKnown而被伪造放开。

## 文件与必要检查

本批七个生产文件：

- `Domain/LocalSceneInterestSelection.cs`：共同距离/迟滞/排名选择器。
- `Domain/LocalSceneState.cs`：biology复用该选择器，原fade/尸体生命周期保留。
- `Domain/SharedScenePlayerVisibility.cs`：正式玩家业务interest与准确own-action资格。
- `Domain/SharedScenePlayerTargetSkill.cs`：正式plan的typed可见资格。
- `Scenes/Presentation/ZoneSceneRuntime.PlayerVisibility.cs`：每view业务interest/不可变capture。
- `Scenes/Presentation/ZoneSceneRuntime.cs`：刷新业务interest及own Preparing/Started窄出口。
- `Services/Impact.Map/Runtime/MapRuntime.TargetSkills.cs`：准入、共同重验及plan捕获。

以上Domain/Scenes路径均在`src/server/Shared/Impact.Gameplay.Core/`下，完整路径、文件字节数和SHA见 `work/tmp/player-business-visibility-source-files.txt`、`work/tmp/player-business-visibility-checkpoint-final.json`。工作树他人有效hunk保留；没有修改根Program/Task、默认生产输出或IDL/静态资料字段。

隔离`HxsyBuildRoot=work/build/player-business-visibility/`的Map服务最终增量`...-build002.log`为0警告0错误（5.19秒），Core SHA `f8e7c4d71ebfbb279e7433b7c98d63b1e18a9ad3876505e5262f9f0f6654fe85`，Map SHA `ac338c1828eeb0ac2c7eaa7d55f401270a3c9d6d0008ad2f951b490c4cd76a52`。仅七文件`server:reuse`相同检查器通过，`...-reuse004.log`保留原输出；标准uv launcher先后受本机cache/Temp ACL阻止的001/002原日志保留，随后直接用现有`.venv` Python运行同`check_server_reuse.py`，没有因此更改门或绕过检查本身。限定diff检查通过。未编译测试项目、Host或全量检查。

必要纯值只调用共同选择器与回放三次真实坐标，没有Scene、Runtime owner、账号、PG或native输入：11例涵盖原距5、进入/保留边界、超界、容量与最近者替换、稳定排序、biology fade MayEnter、NaN候选及平移旋转，另非法observer拒绝；最终PASS。原结果 `work/tmp/player-business-visibility-values-result.json` SHA `176aa5f8f8dff22dc16e7659036ccfcc7fc53ba385fa6fd970635f6e5944212f`。临时检查器自身最初DLL相对路径错误及NaN JSON输出失败均保留，修的仅work检查器；未因它们修改业务。纯值使用build001中的同一未再改变selector；最终own-action新增门只编译，不冒充场景/玩法通过。

## 待真实验收

复用2962/2963及真实原生同队身份，正常伤血后由51703友方输入核准确current owner/target lease、实际Preparing/Started、正常技能结束、受益者实际HP增加及正式来源提案；同时核本人恢复未退化。受益者流只读本人一次，不能沿用旧单observer假设。若只是本人恢复显示或正HP窗口没有来源，分别记partial。

边界批次应保留同队/退队、超技能范围/超AOI、迟滞内已见与新lease重新入选、目标死亡/退休/同号重入、共同预留暂缓后位置/身份变化、view停止/原生发布失败。未知peer appearance/动作客户端消费独立pending，真实两队战斗不因这批源码或纯值宣称客户端多人显示完成。正常Close与准确Confirmed、原owner/root及角色/业务数据保留继续遵守公共契约。
