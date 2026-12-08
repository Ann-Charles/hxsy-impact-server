# 自动寻路自动上马滑行根因与修复记录（2026-12-08）

## 现象
- 角色**空手**时，自动寻路途中自动召唤坐骑，骑行奔跑动画正常。
- 角色**装备武器**时，自动寻路途中自动召唤坐骑会出现**无骑行动画、模型滑行**，行走到下一个路点后恢复正常；而原地静止手动召唤坐骑再移动则正常。

## 样本与验证信息
- **状态**：已确认（静态反编译 + 实机空手/持武对比测试 + 服务端修复实机验证通过）
- **客户端版本**：Steam `018.001.01.63`
- **样本模块**：`game.bin`（`work\runtime\client-local-637063accb72\game.bin`，image base `0x140000000`）
- **SHA-256**：`f4db40f6dd13eb4d3c366f7f0b1a52a4dca9c2e08f6f9ab1df89428e140bc7d2`
- **验证方式**：本地官方 Hex-Rays IDA MCP（`http://127.0.0.1:13336/mcp`）反编译核对 + 服务端修复后实机测试确认。
- > 注意：下列地址与 RVA 仅对应上述 `.63` 样本，不视为跨版本通用地址。

## 根因分析（已确认）
1. **自动寻路触发时序**（`0x1403CF9D0` / RVA `0x3CF9D0`）：
   - 当 Capability 78 置位时，自动寻路启动会调用 `0x1403CEA20`（发 `C29313(1)` 请求上马）并同步调用 `0x1403CFDA0` 立即开始步行寻路。此时在 `S38006` 到达前，角色已处于移动状态。
2. **奔跑动作选择逻辑**（`0x1404EAFA0` / RVA `0x4EAFA0`，`CharacterActor::GetRunForwardAction`，`vtable[+112]`）：
   - 检查 `CharacterActor+120`（`a1[30]`）上的骑乘标志位 `0x200`：
     - 若 `(a1[30] & 0x200) == 0` 且装备了武器（`a1[110]` 为 `1..21`，由 `0x140356B00` 设置），返回武器专属跑步动作 `dword_1414E0AC0[1..21]`（如 `111/121/131...`）；
     - 若 `(a1[30] & 0x200) != 0`（或空手 `a1[110] == 0`），返回通用/坐骑跑步动作 `101`。
3. **坐骑模型切换与动作续播**（`0x140350230` / RVA `0x350230`，`ChangeRideModel`，由 `S38006` 路径 `0x14034D810 -> 0x14034FD50` 调用）：
   - 在真正替换坐骑模型前，先根据当前正在播放的动作槽调用 `sub_140478170(v4, v6)` -> `0x1404EAFA0(v4)` 计算切换模型后要续播的新动作 ID `v61`。
   - 随后在上马分支中：先临时清除 `0x200` 停止旧步行控制器，再置位 `0x200` 挂接坐骑模型，最后用先前算好的 `v61` 调用 `sub_140459490` 续播动作。
   - 下马分支同理：先临时置位 `0x200` 停止坐骑控制器，再清除 `0x200` 恢复人物模型并续播 `v61`。
4. **服务端缺失的状态前提**：
   - 客户端该逻辑默认**服务端在上马 `S38006` 之前已通过 `S63709`（`ControlFlags`）将 `0x200` 置位，下马 `S38006` 之前已将 `0x200` 清除**。
   - 此前服务端从未在 `S63709` 中同步 `0x200`，导致带武器移动中收到 `S38006` 时，`0x1404EAFA0` 仍读到 `0x200 == 0` 并算出武器跑步动作（如 `111/121`），坐骑模型不存在该动作从而续播失败、表现为滑行，直到抵达下一路点重新计算移动动作时才恢复。

## 修复方案
1. [ActorStatePackets.cs](file:///d:/_Ai_DeepSeek/HXSY/src/server/Shared/Impact.Client.Protocol/Codecs/ActorStatePackets.cs)：定义 `public const uint RidingFlag = 0x200;`。
2. [ZonePlayerDeathRuntime.cs](file:///d:/_Ai_DeepSeek/HXSY/src/server/Shared/Impact.Gameplay.Core/Scenes/Presentation/ZonePlayerDeathRuntime.cs)：新增 `PublishPlayerAliveFlagsAsync`，追踪 `sentPlayerCombat` 与 `sentPlayerRiding`，在角色存活且战斗/骑乘位变化时下发 `S63709`（死亡时自动清除 `0x200`）。
3. [ZoneSceneRuntime.cs](file:///d:/_Ai_DeepSeek/HXSY/src/server/Shared/Impact.Gameplay.Core/Scenes/Presentation/ZoneSceneRuntime.cs)：从 `playerAliveFlags` 基准值剔除 `RidingFlag`，并在每帧发布顺序中确保 `PublishPlayerAliveFlagsAsync`（`S63709`）位于 `PublishMountsAsync`（`S38006`）之前。

## 经验总结
- 客户端“同类表现只在特定前置状态（如持武+移动中）出错，而静态触发正常”时，重点排查**状态标志包与表现包之间的先后顺序**（如 `S63709` 控制位 vs `S38006` 外观/换乘包），不要只看单一协议包内部字段。
- 实机构造最小 A/B 对比（例如空手 vs 持武、静止 vs 移动中）可以极快缩小客户端分支范围，配合 IDA 反编译即可一次命中根因。

## 验证边界
- **静态检查**：`scripts/dev/check_server_reuse.py`（修改文件）通过。
- **构建与实机**：`Hxsy.ServiceFoundation.slnf` 增量编译 0 warnings / 0 errors，五服务部署就绪，实机测试持武自动寻路自动上马滑行已修复。
- **自动化测试**：待集中测试。
