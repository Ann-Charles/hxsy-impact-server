# 玩家进入与退出战斗状态

适用 Impact18.0.1.58，game.bin SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`。2026-10-18 本地 MCP 同样本只读核对；远程 TCP 超时、无法重启及本地复检记录在 `work/exports/combat-state-20261018-local/endpoint-recovery.json`，未使用 V15。

## 当前客户端已确认部分

复用 Zone ordinal452 / S63709 / ActorControlFlags，正文为 u32 actorId、u32 完整 flags、u8 未完全命名分支字节。进入战斗置 `0x40000`，退出清除此位；其他状态位必须保留，不发送孤立的0或该单个位覆盖完整集合。

当前 `14040CD40` 查找已存在 actor，virtual144 调用自身 override `1403C7760`。该函数比较新旧 flags 的 bit18：上升沿发送 NotifyWnd event2/text165、OptionMenuUI1004、DPSWnd419/value1；下降沿发送 text166、OptionMenuUI1004、DPSWnd419/value0，并更新其他窗口。当前规范库 `text_text_index_cn.client_key=165/166` 对应“进入战斗”“脱离战斗”，不是 SQLite 自增 id。

manager getter `140472530` 返回 data+120 的 `0x40000` 是否非零；LogoutWnd tick `140610930` 的 virtual56 消费此判定并取消退出倒计时。通用 setter `140471E20` 与死亡控制链沿既有入口继续执行。原件 `own-flags-override.json`、`manager-state-getter.json`、`flags-client-bridge.json`、`logout-tick.json`、`identity.json` 保存在上述工作批次。

这确认消息、状态位与客户端消费；没有确认官服入战条件或脱战秒数，也没有确认剩余 flags/尾字节的全部业务语义。

## Map 公共映射与发布

共享场景在同一锁内观察原角色 lease 的战斗关系：已接纳普通攻击、敌方目标技能、怪物攻击/技能与有效 AI 目标/仇恨，以及最近已经提交的伤害。采集、自体或友方施法本身不制造战斗；菜单退出仍保留原有采集占用拒绝。实际受击、护盾吸收的切片、周期伤害及源神/召唤物的准确 owner 统一由公共 HP 提交路径续期。

`LocalScenePolicy.CombatExitDelayMilliseconds` 默认5000，是显式本地候选缓冲。没有有效攻击/仇恨且最后伤害缓冲到期才退出；有活动关系时不能仅因5秒到期脱战。死亡立即结束本角色战斗；复活不继承旧期限。无静态字段确认或数据库结构变更。

`SharedSceneObservation.InCombat` 与本次场景观察一起交给自己的已注册客户端视图；共同操作占用本角色时为null，保持上次已发布值，待原操作释放后发布。观察者按变化发送一次 S63709，发送成功才更新缓存；死亡/复活合并同一 flags，重登初始化清除持久 Profile 中残留战斗位，新的 lease 按新场景重新建立。不向尚未原生登记的其他玩家发送虚构的 actor 状态。

源码、检查、运行更新及待验边界见[实现记录](../history/implementation/combat/player-combat-state-notification-20261018.md)；既有[死亡协议](player-death-state.18.0.1.58.md)保持独立的死亡窗口职责。
