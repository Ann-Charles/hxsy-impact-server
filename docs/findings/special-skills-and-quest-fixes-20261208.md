# 2026-12-08 修复笔记：特殊技能、武器专精分页、坐骑滑行与主线任务排查

- **客户端样本**：Steam `018.001.01.63`（`work/runtime/client-local-637063accb72/game.bin`，SHA-256 `f4db40f6dd13eb4d3c366f7f0b1a52a4dca9c2e08f6f9ab1df89428e140bc7d2`）
- **验证边界**：本批改动均已完成修改文件复用检查（`check_server_reuse.py`）、`Hxsy.ServiceFoundation.slnf` 增量编译（0 警告 0 错误）与五服务部署启动；自动化测试统一记为**待集中测试**。

## 1. 已修复项

1. **自动寻路骑乘坐骑滑行**
   - 详见 [mount-autopath-sliding-s63709-ridingflag-20261208.md](file:///d:/_Ai_DeepSeek/HXSY/docs/findings/mount-autopath-sliding-s63709-ridingflag-20261208.md)。
   - 在 `ActorStatePackets.cs` 增加 `RidingFlag = 0x200`，在 `ZonePlayerDeathRuntime.cs` / `ZoneSceneRuntime.cs` 中于 `S38006` 骑行态前同步 `S63709` 骑行标志，实机确认修复。

2. **技能页（K）武器专精分页缺失「源神注魂」「武器宝玉」**
   - `.63` `game.bin` (`0x140CABFB0`) 中两项能力键相对 `.58`（`170/171`）前移 4 位至 `166/167`。
   - 在 `GlobalPropertyPackets.cs` 补发 `WeaponInfusionCapabilityV63 = 166` 与 `WeaponGemCapabilityV63 = 167`。

3. **特殊技能页激活与解锁**
   - **启源传送术（`62047`，Lv.2）与启源重生术（`62032`，Lv.27）**：在 `ClientSkillCatalog.cs` 按整类规则（`Kind == 13 && ClassMask == 0 && MainRequiredLevel > 0 && (Flags & 0x2000000020UL) == 0`）随角色等级自动登记。
   - **源神必杀技（`Kind == 4`）**：`.63` 客户端 `0x140C94CB0` / `0x140C96190` 要求当前出战源神必杀技存在于 `+3872` 已学技能表（且 `S41655` 消费者 `0x140437170` 对 `kind == 4` 显式跳过新技能弹窗与自动入快捷栏）。在 `GameMapBridge.Eidolons.cs` 与 `GameMapBridge.BusinessQuestRefresh.cs` 中于源神出战时登记、收回/下场时清零，并在切换武器或重置已学集时保持同步。
   - **翔天术（`62048`）/ 急降（`62049`）**：
     - 修复 `MapAssetProjection.Profile` 误清空 `UtilityAbilities` 导致 Map 重算技能时丢失任务解锁技能的问题。
     - 在 `ClientQuestCatalog.cs`、`GameQuestBusiness.cs`、`LocalServer.MapBridge.cs` 按整类规则（接取含 `AcceptTime` 宏 `2301` 且奖励含对应 `MC get_spell`）改为**接取 `Lv10.告别斯坎地`（`3277`）即永久解锁** `62048`/`62049`，并对已接取角色入场自动补齐。

## 2. 暂未修复完成 / 修复暂不理想项

1. **`Lv10.告别斯坎地`（`3277`）任务接取后的飞行引导光球暂未修复完成**
   - 接取 `3277` 后永久解锁翔天术/急降已处理，但官服实测接取后应出现光球引导玩家使用翔天术飞向指定任务地点（对应 `AcceptTime 113216` 触发的 `S002` 引导事件链等），当前本地端**暂未修复完成**，留待后续继续排查。

2. **`Lv10.失控的力量`（`3255`，`S609`）修复暂不理想**
   - 本轮已处理以下底层问题：
     - `CharacterQuestAssetState.ReconcileAcknowledged` 修复 Archive 异步保存竞态导致的 `SaveSceneEventProgress mismatch`；
     - `SharedSceneBiologyLifecycle.cs` 修复源神尾刀击杀归属；
     - `ClientQuestSceneEventCatalog.RunAdmission.cs` 修复 `S609` 未分配独立 `QuestRunInstance` 导致放弃重进不重置的问题；
     - `CharacterAssetCoordinator.CommonPlanning.cs` 修复高并发写入压力下的约 2.2~2.6s 停顿。
   - **但整体任务体验修复暂不理想**：按官服实测，进入战斗后黑豹（`40332`）与布莱恩（`40331`）应直接同时处于敌对状态并可同时击杀，无需从友善切敌对的两阶段逻辑；击杀后直接由布莱恩尸体变为站立布莱恩进行舞台表演，随后渐变退场变为变异布莱恩（`40333`）。当前本地 `.58` `S609.ini` 为两阶段切换脚本且整体演出/刷怪衔接仍不理想，留待后续继续完善。
