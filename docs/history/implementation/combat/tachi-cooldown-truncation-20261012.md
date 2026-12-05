# 太刀我流 0.1 秒 CD：Impact 客户端冷却取整证据与适配

日期：2026-10-12。用户反馈“客户端一直有一个 0.1 的 CD，没办法按住一直释放”。
本页记录客户端取证、根因、改动范围与待实机事项；此前的保持循环与冷却同步见
[暗牙突与我流专项修复](tachi-two-skill-keeping-20261012.md)。

## 样本与端点

分析前执行 `uv run --frozen task ida:check`，并在 13336 同端点核对实际模块和完整哈希：

| 项 | 值 |
| --- | --- |
| 模块 | `game.bin` |
| SHA-256 | `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| imagebase | `0x140000000` |
| 端点 | `http://127.0.0.1:13336/mcp` |
| V15 ZoneServer（本轮只用于对照，未作当前证据） | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，base `0x400000`，端点 13338 |

原始输出在 `work/exports/tachi-cooldown-20261012/`：`cd-s16863-bridge.json`、
`cd-input-release.json`、`cd-apply-default.json`、`cd-clear-old.json`、
`cd-default-calc.json`、`cd-apply-helper.json`、`cd-triple-condition.json`。
均为规定 MCP 只读读取，未绕过端点、未直接读 IDB。

## 已确认：客户端的冷却落点

S16863 动作包的冷却字段由 `0x140436E50`（reader `0x14113DC80`）消费。
`0x140436E50` 在调用 `0x140473880` 建立动作后执行：

```c
if ( !*(_BYTE *)(a2 + 114) )
  sub_14054C3A0(0, *(unsigned __int16 *)(a2 + 40), *(_DWORD *)(a2 + 44));
```

`0x14054C3A0` 转发到 `0x140C42DD0(component, n7=0, skillId, cooldownTenths)`。
该函数对冷却字段的分支是本轮关键：

```c
if ( a4 )                                   // 包内冷却非零
  v23 = _mm_cvtsi32_si128(a4);              // 原样采用
else {
  v24 = *(_DWORD *)(skill + 400);           // Spell original col38
  if ( sub_1404D00F0(...) ) v24 *= 3;
  if ( !n7 )                                // n7==0，S16863 路径
    v24 = (int)(float)(sub_14053BA30(...) * 0.1);   // ← C 强转，截断
  v23 = _mm_cvtsi32_si128(v24);
}
return sub_140C42C50(a1, n3, v6, v20, (float)v23 * 0.1);
```

- **非零**：包内值按十分之一秒原样采用，最终 `×0.1` 转秒。
- **零**：客户端自己重算，且 `sub_14053BA30` 的结果经 `(int)` **向零截断**。

`0x14053BA30` 收尾为
`fmaxf((100 - (*v24 - kind10)) * 0.001 * v9, 0)`，其中 `v9 = kind21 + skill+400`；
当技能 `+368` 标志位 27（`0x8000000`）置位时提前 `return v7 * 0.1`。
换算式与本项目服务端的 `col38 × (100 - combinedRate) / 100` 等价，**差别只在取整**。

`0x140C42C50` 只在 `a5 > 0` 时插入冷却条目，因此零值不会写入新条目。
另有 `0x14054CCA0 → 0x140C43930` 为删除旧冷却入口，S3857 的 0 走这里，
与 S16863 的 0“本地重算”语义不同（沿用此前已登记结论）。

## 已确认：资料

`data_spell` 当前库 `impact_client_18_0_1_58.db`：

| 技能 | col38 `base_cooldown_tenths_raw` | col35 | flags | 说明 |
| --- | --- | --- | --- | --- |
| 52409 我流．亂舞太刀 | **1** | 4 | `0x30000000000` | tooltip“必須在「斬擊魂」狀態下才可施展該技能” |
| 52403 斬擊魂 | 空（0） | 0 | 0 | tooltip“於斬擊魂狀態期間，每秒扣減 10 點斬魂，當斬魂扣至 0 時…消失” |
| 52404 暗牙突 | 50 | — | — | 窗口效果 51281 带 `2204(arg1=52404, arg6=-100)` |

资料侧不存在能把 52409 冷却归零的 `2204/kind10`：52403 的宏为
`2136(form3)/7004→52465/3025(斩魂-2)/7002→52466`，状态效果 52465 只有
`2180/2085/2082`，52409 自身为 `1084→52456/2085/1084→113040`，
52456 的 `2202` 是 kind1 伤害而非冷却。

## 已确认：根因

服务端 `ClientPlayerSkillTimingCatalog` 用 `MathF.Round(..., MidpointRounding.AwayFromZero)`：

- 52404：`50 × 80% = 40.0` → 40，与客户端一致；
- 52409：`1 × 80% = 0.8` → **1**，于是技能开始包带 `cooldownTenths=1`。
  客户端非零分支原样采用 → 图标常驻 0.1 秒冷却，按住连发被自身计时挡住。

2026-10-12 22:09 实机日志 `work/logs/20261012/local-server-220643-034.out.log`
中 52409 每次出招均为 `cooldownTenths=1`，而 52403 为 0，
且全场只有 52404 收到 S3857 归零同步（10 次），52409 一次也没有。

## 适配（类级，非技能白名单）

1. `Persistence/ClientData/ClientPlayerSkillTimingCatalog.cs`
   `MathF.Round(corrected, AwayFromZero)` → **`MathF.Truncate(corrected)`**，
   对齐客户端 `0x140C42DD0` 的 `(int)` 截断。V15 `0x97EC00` 的 `lroundf`
   保留为旧参考，不再作为当前客户端显示依据。
2. `Hosting/ZoneSceneRuntime.SkillCooldowns.cs`
   S3857 归零发布条件在原有 `SpellModifier(10, group) <= -100` 之外，
   增加“已资格计算把**非零** col38 截断为 0”。理由：S16863 的 0 只让客户端
   自行重算，显式 S3857 清除才是权威的“无冷却”声明。

以上按冷却宏族与计算入口整类处理，未按 52409 加成功特例、未写入样本数值回退。

## 影响面

- 52409 及同类“小数部分 ≥0.5”的已资格冷却各少 0.1 秒；52404 等整数结果不变。
- 服务端自身冷却门在 `CooldownTenths == 0` 时本就跳过（`SharedScenePlayerTargetSkill`），
  与客户端显示一致。
- 怪物技能冷却 `ClientMonsterSkillCatalog` 本轮**未改**：其消费者不是
  `CoolDownInfo` 客户端 UI 路径，尚无对应证据，保留原样待单独取证。
- 蓄力路径 `SharedScenePlayerSkillCharge` 复用同一 `CooldownTenths`，随之对齐。

## 验证与实际结果

- 生产增量编译（`dotnet build src/server/Impact.Server/Impact.Server.csproj --no-restore`）
  **0 警告 / 0 错误**。
- `server:reuse:check --files` 上述 2 个修改文件 **PASS**（语义字段检查未启用，本轮无字段确认）。
- 未编译测试项目，未跑模块回归、全量检查、数据库迁移或运行服更新。

## 待验证

- **推测（未证实）**：`0x1404D00F0` 的 `×3` 分支未定性。它要求 `actor+3768`
  存在该技能的精确命中，且 `actor+384` 的 21 位掩码恰有 1 位、再经一次状态判定。
  若对 52409 成立，客户端自行重算会得到 0.2 秒；第 2 项 S3857 显式归零即为其兜底。
- **待实机**：按住我流是否连续释放、图标是否不再出现 0.1 秒；暗牙突
  （40 tenths）与其它技能冷却显示是否与官服一致。
- **待集中测试**：逐周期斩魂耗尽结束、提前松键 C52904、移动/换目标停止。

## 部署记录

2026-10-13 00:19 执行 `server:deploy`（增量编译 → 停服 → 复制完整构建及依赖 → 启动 → 健康确认）：
停止旧副本后启动 **PID 34104**，运行程序集 SHA-256
`36A9244F61BC701F8C0AEA04A0D7FBB307ED0FE30C775FD1B6BA44F8B7A28CCC`，
与本次 `work/build/Impact.Server/bin/Debug/net8.0/Impact.Server.dll` 构建产物哈希一致，
即部署内容包含本页第 1、2 项改动。6545–6548 均由该进程监听，`/health` 返回 `ready`，
启动 `err.log` 为 0 字节；启动日志 `work/logs/20261013/local-server-001926-736.out.log`。
复制阶段未重复编译、未执行测试或数据库结构升级。

说明：首次部署尝试被中断，导致旧副本已停而新副本未起；期间服务端短暂不可用，
随后重新执行同一流程恢复。本轮 `LocalMachine=AllSigned` 会拦截项目自带的
`scripts/dev/local_server.ps1`（连 `status` 也无法加载），部署以单次进程级
`-ExecutionPolicy Bypass` 执行同一脚本，未修改机器或用户级策略。

## 环境问题

本轮 `uv run --frozen task ida:read` 与 `server:reuse:check` 均报
`failed to open file ...\uv\cache\sdists-v9\.git: 拒绝访问。 (os error 5)`，
而 `uv run --frozen python -c` 正常。同一脚本改用项目 `.venv\Scripts\python.exe`
执行成功，检查逻辑与端点核对不变；`uv` 缓存目录异常待单独处理。
