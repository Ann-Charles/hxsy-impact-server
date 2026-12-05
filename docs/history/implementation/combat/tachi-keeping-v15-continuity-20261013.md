# 我流保持循环"一顿一顿"：V15 续接流程与动作重播修复

日期：2026-10-13。用户反馈：0.1 秒 CD 修复后，我流变成一顿一顿，原版是持续不断的斩击。
本页记录 V15 ZoneServer 的保持流程取证、我们实现的偏差、修复与待实机事项。
前置的冷却取整修复见[我流 0.1 秒 CD 取证与截断适配](tachi-cooldown-truncation-20261012.md)，
更早的保持循环接入见[暗牙突与我流专项修复](tachi-two-skill-keeping-20261012.md)。

## 样本与端点

| 项 | 值 |
| --- | --- |
| V15 ZoneServer | `ZoneServer`，SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，base `0x400000`，端点 `http://127.0.0.1:13338/mcp` |
| Impact 客户端（对照） | `game.bin`，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，base `0x140000000`，端点 `http://127.0.0.1:13336/mcp` |

两侧分析前均执行 `ida:check` 并核对模块与完整哈希。原始输出：
本批 `work/exports/tachi-keeping-20261013/`（`v15-onblast-job.json`、`v15-callsites-job.json`、
`v15-keepeffect-job.json`、`v15-keepeffect-asm-job.json`），
前批保留在 `work/exports/tachi-skills-20261012/`。全部经规定 MCP 只读读取。

## 已确认：V15 的保持续接流程

### 保持事件的创建（ISpell::OnBlast，0xAA0C40）

三个创建点（0xaa10ca / 0xaa12a2 / 0xaa137e）都调用
`CEventSpellKeepingCut::CEventSpellKeepingCut(spell, keys, end_time, flag, max_keeping_time)`：

| 参数 | 来源（VA） | 值 |
| --- | --- | --- |
| `end_time`（周期） | `0xaa105f CKfm::GetMotionEndTime(motion_id)` → `0xaa10bb ecx` | KFM 动作结束时间（0.1 秒单位） |
| `max_keeping_time` | `0xaa10ad [rcx]`（actor+148 按 key0 的向量首值）或 `0xaa128a/0xaa1366 mov r9d, 12Ch` | 缺省 **300**，即 30.0 秒总上限 |

构造函数 `0xD0FCD0`：`*(DWORD*)(this+25) = end_time`；`if(!max_keeping_time) max_keeping_time = 300`；
并把 `this+16/17` 设为**当前时间 + max_keeping_time**，作为整段保持的绝对截止。

### 每轮做什么（CEventSpellKeepingCut::Execute，0xD0F820）

1. 先比较 `this+16/17`（截止）与事件自身到期时间；已超上限则走 LABEL_24 停止。
2. 取当前 hit 序号 `*(WORD*)(this+48)`；首段调用 `ISpell::ClearDamageCut`。
3. 判断该键名是否为 `hit`/`hit_r`/`hit_l`/`fhit`，然后调用
   `spell->vtable+0x50(spell, &hitIndex, isHitKey, hitIndex==0, damage)` —— **执行这一段命中**。
4. 命中序号 `+1`；若还有后续键，`v24 = hurt[n].time - hurt[n-1].time` 并按当前实际时间重排下一次到期
   （`field37` 在特定条件下每段 `+7`，以 `10000 * field37` 微秒计入下一次排期）。
5. 全部键执行完：调用 `KeepTest`（`spell->vtable+72`）。通过则
   `hitIndex = 0`，`v15 = hurt[0].time + end_time - hurt[last].time`，据此续约下一轮并 `field37 = 0`；
   不通过则 `SetEvent(nullptr)`、清 `spell+648`、`CSpellFactory::CheckRemoveSpell` 结束保持。

**整个过程没有重新创建 spell、没有重新宣告动作开始**，只重排命中。

### 自身 keep 效果的业务生命周期

- `ISpell::AddSelfKeepEffect`（0xAA0090，反编译失败，以汇编取证）由 `ISpell::OnCast`
  （0xAA47D0，调用点 0xaa4cd1）安装：取 `spell_data+0xB8` 的效果 id，
  `CCharFormula::SpellDuration(life, spell_data)` 取时长，
  `CEffectFactory::EffectToLife(arg, effect_data, duration, save_effect=1)` 落到施法者身上。
- 移除点在 `ISpell::Clear`（0xA9D770，调用点 0xA9D869）。
- 另有 `ISpell::KeepTest`（0xA9DFA0）在每轮边界重验：selector7 的 `CheckOpFlag`/`CheckWeapon`/
  `CCharacter::CheckForm`、form 位 4 的额外检查、存活、以及 `IGameObj::HowClose` 范围判定，
  返回 1 或 2 分别走不同通知后返回 0（终止）。

## 已确认：动作长度与命中键（Motion.ini 全键）

`ClientMotionCatalog` 的时间键来自当前 `Motion.ini` 的 `KEY_INFO`/`KEY_Table`（客户端文本键缓存），
不是 KF 字节解析。当前资料库 `config_motion` 查得动作 2160（`shoot150`，四体型各 10 键，
`KEY_INFO` 声明 `declared_keys=10`）的全部键：

| 时间（秒） | 键名 | 时间（秒） | 键名 |
| --- | --- | --- | --- |
| 0.000000 | `start` | 0.160929 | `c1` |
| 0.000001 | `e1` | 0.324124 | `_hit3` |
| 0.000002 | `s1` | 0.420455 | `hit` |
| 0.044199 | `_hit1` | 0.436321 | `c2` |
| 0.150729 | `_hit2` | **0.566711** | **`end`** |

由此确认：

- **动作长度 = 0.566711 秒**，与 V15 `CKfm::GetMotionEndTime(motion_id)` 同义；
  我们 `ends[0].TimeSeconds` 取到的 `interval=0.567` **正确**，不是取值错误。
- 含 `hit` 的键共 4 个，量化后为 0.000/0.100/0.300/0.400，与日志
  `cuts=4, firstHit=0.000, lastHit=0.400` 吻合。
- `end − lastHit = 0.147` 秒的收尾休止也与 V15 `end_time − hurt[last]` 一致。

这批确认了当前动作文本键与既有服务端排期偏差；尚不足以证明人物动作停顿只由排期造成。2026-10-13后续用户仍反馈停顿，原生收尾及循环资格见[循环字段复核](tachi-keeping-loop-evidence-20261013.md)。

## 实机测量与方向修正

### 第一轮（错误方向，已回滚）

最初判断 `SharedScenePlayerSkillKeeping.cs` 每轮重置 `StartPublished`、于是每轮重发
S40994 `InstantStart` + S16863 `TargetAction` 是"一顿一顿"的原因，改成**一次施法只宣告一次动作**。
2026-10-13 实机反馈 **"只砍了一刀"**：动作推进本来就依赖每轮的这次宣告，
当时的候选通知没有启动自动循环。该改动判定为错误方向并回滚；不能据此排除当前客户端存在其它原生循环入口。

### 第二轮：节拍确实在累积，但第一次修法无效

第二轮部署（PID 26636）已带 `elapsed`/`startedAt` 日志：

```
cycle=1  interval=0.567  lastHit=0.400  elapsed=167.319  startedAt=167.486
cycle=2  ...                              elapsed=168.325  startedAt=168.492
cycle=3  ...                              elapsed=169.331  startedAt=169.498
cycle=4  ...                              elapsed=170.539  startedAt=170.706
```

起点间隔仍是 **1.006 / 1.006 / 1.208 秒**，节拍没有被纠正。原因是我把修正写成
`max(前轮 StartedAt + interval, elapsed + interval − lastHit)`：后一项等于
`前轮起点 + lastHit + 迟到 + (interval − lastHit) = 前轮起点 + interval + 迟到`，
**恒大于前一项**，`max` 永远选中它，等于没改。这是本轮实现上的直接错误。

### 第三轮：两个独立的漂移源

由第二轮日志可反推帧内实际耗时：`cycle=2` 的推进发生在 `startedAt₁ + 0.839s`，
而该轮最后一个命中键的理想时刻是 `startedAt₁ + 0.400s`——**帧内切片已经漂了 0.439 秒**。
两个漂移源都是"以当前时刻为基准"：

1. **帧内切片**：`AdvancePendingPlayerSkill` 用
   `Due = elapsed + offsets[next] − offsets[prev]`，每个切片的迟到都被加进下一个切片的截止时间；
   0.400 秒的四个命中在 100ms tick 下被拉长到约 0.84 秒。
2. **轮起点**：`TryAdvancePlayerSkillKeeping` 用 `elapsed + interval − lastHit`，
   同样把推进迟到写进下一轮起点。

V15 的 `D0F820`（`now + period`）与 `D0DF90`（相对推进）都假定帧循环足够细，
在当前 100ms 战斗 tick 下会累积。**周期公式与动作数据本身都是对的**（见上节）。

## 适配（第三轮）

1. `Domain/SharedScenePlayerTargetSkill.cs`——帧内切片改为**锚定本轮起点**：
   `Due = StartedAt + offsets[NextSlice]`（派发及时时与相对形式等值）。
2. `Domain/SharedScenePlayerSkillKeeping.cs`——轮起点改为
   `start = max(前轮 StartedAt + interval, elapsed)`；落后就立即开始、不再把迟到带进下一轮，
   整轮错过后自然重同步，不产生补播爆发。
3. **恢复每轮重置 `StartPublished`**——动作推进依赖每轮的动作宣告，
   第一轮"只砍一刀"即为此前移除它的直接结果。
4. 日志保留 `interval`/`firstHit`/`lastHit`/`elapsed`/`startedAt` 作为节拍判据。

全部按能力族处理，未按技能 ID 加特例。

## 验证与实际结果

- 生产增量编译（`dotnet build src/server/Impact.Server/Impact.Server.csproj --no-restore`）
  **0 警告 / 0 错误**；`server:reuse:check` 对修改文件 **PASS**（三轮均同）。
- 未编译测试项目、未跑模块回归或全量检查，未做数据库结构升级。

## 部署记录

- **第一轮（方向错误，已回滚）**：00:30，PID 34104 → **40228**，程序集 `F23E7222…6F72`，
  日志 `work/logs/20261013/local-server-003045-661.out.log`；实机"只砍一刀"，据此回滚。
- **第二轮（修法无效）**：00:37，PID 40228 → **26636**，程序集 `7CBD10FF…1748`，
  日志 `work/logs/20261013/local-server-003740-708.out.log`；实机仍一顿一顿，
  日志显示起点间隔仍 1.006 秒。
- **第三轮（本页当前适配）**：00:47，PID 26636 → **37808**，程序集
  `4036AF80BB473B6A7D56C5C3D46A51163A39AF89DE0816BB79382744960D7B3A`，
  与 `work/build/Impact.Server/bin/Debug/net8.0/Impact.Server.dll` 构建产物一致；
  6545–6548 均由该进程监听，`/health` 返回 `ready`；
  启动日志 `work/logs/20261013/local-server-004732-411.out.log`。
- **运行身份更正（01:57，由并行会话部署）**：另一会话于 01:55 重新编译工作区、
  01:57 部署，当前运行副本为 **PID 8180**（启动 01:57:51），程序集
  `41DF5A858B00664C2C58775B727293FFF68662903A0C85168815932DFD8B0EE5`，
  6545–6548 及 `/health` 正常，日志 `work/logs/20261013/local-server-015750-977.out.log`。
  该构建晚于本页改动，已逐条核对本页三处修改仍在源码中
  （`SharedScenePlayerTargetSkill.cs:660`、`SharedScenePlayerSkillKeeping.cs:72-73`、`:83`），
  **因此当前实例包含本页适配**；其余并行改动按各自模块记录核对，本页不代为声明。
- 三轮部署均以单次进程级 `-ExecutionPolicy Bypass` 执行项目脚本
  （`LocalMachine=AllSigned` 会拦截），未修改机器或用户级策略。

## 待验证

- **待实机**：按住我流是否连续。判据：相邻两轮 `startedAt` 差值应约 **0.567–0.6 秒**
  （100ms tick 量化），而不是 1.006；帧内四个命中的跨度应约 **0.4 秒**。
- **仍未确证（本轮不再当作病因）**：每轮动作从第 0 帧重播。动作长度 0.566711 秒已由
  Motion.ini 全键证实，在 0.567 秒节拍下理论上正好接续；V15 另有 `AddSelfKeepEffect`
  自身效果，其 Impact 等价物未取证——若第三轮实机仍有残顿，才需要转向这条。
- **推测（未证实）**：V15 `max_keeping_time` 默认 300（30 秒）是整段保持的硬上限；
  当前实现由斬擊魂耗尽与形态失效限制，**没有 30 秒上限**，是否补齐待定。
- **待集中测试**：逐周期斩魂耗尽结束、提前松键 C52904、移动/换目标停止。
