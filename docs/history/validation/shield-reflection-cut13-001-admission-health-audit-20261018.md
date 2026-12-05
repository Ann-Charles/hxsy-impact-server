# Reflection C13-001入场HP独审与公共出口修复（2026-10-18）

本记录独审原件 `work/logs/20261018/shield-reflection-cut13-001/`，保留447条原帧、sources/run/release和双Map日志。此次未生成Boss、未拉怪、未发51404、未发生战斗伤害；失败在入场准备的`Hp==Maximum`门，不是反射效果验收失败。两角色正常释放，2962 epoch28/v283、2963 epoch28/v235，均Confirmed、owner=false；本次stderr空，无scope发布/clock故障。

## 原生事实

| owner | 唯一初始S4038 | CurrentHP / MaxHP | 后续S8825 | HP/伤害增量 |
|---|---|---|---|---|
| 2962 | At728460553931 | **66842 / 66331**；HP wire+35 `1A050100`，Max wire+39 `1B030100` | 三条均Max66331，wire+10 | 无S53742/S45144/S9190/S219/S8941 |
| 2963 | At728537903294 | **51690 / 51690** | 三条均Max51690 | 同样无HP/伤害增量 |

S4038按公共PacketReader次序读取三条u16长度UTF8字符串，再跳过原固定字段，得到HP/Max位置；没有按角色名固定字节长度猜偏移。`ObserveNativeProbeState`对初始S4038使用`Interlocked.Exchange`，只有S53742/S45144才累加HP。整批没有这些包，因此不存在本批“+511”或重复计数。`sources.json`的`SavedProfile`也直接是66842/66331，不是由观察器计算的摘要。

不可把C12的66842判为超限恢复：`shield-reflection-cut12-002/evidence.json` active window的After是 **66842/74908**，当时临时上限确实更高，真实恢复合法。C13换成永久Max66331后沿用原66842是本次入场边界问题，不能改写旧恢复原件。

## 两层公共生命周期

正常Map退休先捕获该准确actor的最终HP/实时Max、正式PersistentSnapshot，再Detach。`CompleteMapHealthAsync`向原checkpoint提供退休HP/实时Max和Game永久Max；最终Archive checkpoint保存准确CurrentHp，不以临时Max覆盖永久装备/等级属性。故离线checkpoint可能暂保留高于下次永久Max的合法旧HP；这不是一次新的治疗或全程实际HP超限。

现有`CharacterCombatStore.OpenRuntimeHealth(profile)`已明确处理该情形：保留原durable HP作保存基线，内存初值使用`min(CurrentHp,MaxHp)`，正常最终退休再保存实际调整。MapActorSeed也已有相同min策略，Map注册再次保持有界。在线实际source自然退场引发Max变化时，`RefreshPlayerAttributeSnapshot → CommitHealth(min)`已有公共夹限链；本次没有证据要求修改它，或改变合法C12最终capture/持久策略。

确定的漏洞在Game公共 `LocalServer.PrepareMapSeedAsync`：原S4038初始化帧直接取未投影profile的66842/66331，而同批Map seed/内存已经是66331/66331。`ZoneSceneRuntime`的`sentPlayerHp`从Map正确内存66331开始，后续snapshot也是66331，故没有-511差值可发，原生起始66842一直未被纠正。该源链与原件“唯一S4038已异常、无后续HP增量”一致。

## C14最小修复与边界

仅修改 `src/server/Services/Impact.Game/Composition/LocalServer.MapBridge.cs`：保存`durableProfile=state.Profile`不变，另生成一次有界局部`profile`，让原有S4038、ready、actor projection和Map seed统一使用同一个`profile.CurrentHp`；原位置`OpenRuntimeHealth`仍读取原`durableProfile`。既有owner fence、打开/失败清理顺序、持久脏基线及正常退休保存均不变；不写额外PG，不GM补HP，不改解析器，也不修改全局GetOrCreate或临时来源生命周期。

该投影对0保留0，对低于Max的HP保持原值，不引入复活或补满。此前独立dead-login safe revive先于本投影，属原有业务政策，未由此次变更扩大或撤销。原checkpoint 66842与内存66331的差异仍保留，避免把已经投影的66331作为durable输入而丢失最终应保存的调整。

源文件冻结SHA-256：`E85D528824BBAB5F1992245BCE476ACC24D2DF4CCF941CC799E7B8E200EEFC35`。修改文件`git diff --check`通过。本作者未build/reuse/live；root统一C14必要构建、复用检查及真实重入执行。未为几行min镜像复制测试，也未为测试扩大公共API或创建PG夹具。真实S4038/ready/seed同值、临时Max期间合法恢复→正常Close/Confirmed→后继重入，以及原0/低HP边界仍按所需范围验收，不能把当前源码修改当成玩法通过。

精简JSON为 `work/tmp/shield-reflection-cut13-001-admission-health-audit.json`，含所有原件字节长度/SHA、逐owner原始S4038与三条S8825、C12合法临时上限、C13退出和修复范围。旧C13失败及C12合法恢复原件不回填。
