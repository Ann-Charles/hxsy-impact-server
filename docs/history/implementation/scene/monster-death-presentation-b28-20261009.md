# 怪物死亡动画链修复（B28）

日期：2026-10-09。用户实机反馈怪物死亡没有动画。已确认服务端提交HP0后缺少原生死亡状态通知，
且连接视野按 `IsAlive` 直接移除，绕过既有共享死亡清理窗口。已补当前死亡消息消费链和视野状态；
实机动画、淡出与时间观感待再次测试。

## 证据与样本

当前Impact `game.bin`，base `0x140000000`，完整SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
已读README、layout、参考约定，执行 `uv run --frozen task ida:check` 成功，随后通过13336实际核对
模块、输入路径、完整hash和base。所有新反编译经MCP，不切换／修改现有数据库。

新原件在 `work/exports/18.0.1.58_21b311448cd9/monster-death-b28-20261009/`。
该目录 `evidence-index.json` 登记每份原件、完整性、源码与检查日志hash；`live-log-excerpt.json`
保留用户此次18:05的实际服务日志片段及源日志hash。日志显示对 `C0000032` 的狂斩和普攻起手后
视野removed，源代码确认之前没有S63709死亡状态生产者。日志没有客户端动画观测字段，不能单凭
removed日志区分每次是否因距离还是死亡；当前缺失通知和过滤器行为由代码／MCP独立确认。

## 当前消费者已确认

| VA / RVA | 完整代码结论 |
| --- | --- |
| `0x1403ECF60 / 0x3ECF60` | HP key0只加数并钳负值；HP0不会主动播放死亡 |
| `0x14116D470 / 0x116D470` | S63709按actor ID符号更新cache，随后调用primary bridge |
| `0x14107C380 / 0x107C380` | 生物网络cache+112替换flags，+52保存末尾byte |
| `0x14040CD40 / 0x40CD40` | 查已存在actor，virtual+144接受flags地址 |
| `0x14045D8C0 / 0x45D8C0` | 实际Biology+144，经基础setter进入manager |
| `0x1403EC350 / 0x3EC350` | actor+80 manager的virtual+48 |
| `0x140471E20 / 0x471E20` | flags mask1上升沿置manager byte304 mask4、选并播放死亡动作 |
| `0x140518090 / 0x518090` | 实际普通manager+208，当前选择201或202 |
| `0x1404070D0 / 0x4070D0` | S34024转原生移除，而非设置死亡flags |
| `0x1403F2230 / 0x3F2230` | 移除进入state3及原生fade事件 |
| `0x14045F120 / 0x45F120` | 生物state转换清动作队列并转selector；不是HP0死亡producer |

因此新增 `BiologyDeathPackets` 复用S63709，body `u32 actorId, u32 actorFlags, byte opaque`。
当前本地生物出生flags0，死亡保留已有flags并加mask1，末尾byte政策0。
完整线格式和调用链见[生物死亡协议](../../snapshots/20261016/protocols/biology-death-state.18.0.1.58.md)。
没有把S219结果mask4的旧版含义当作当前证据，也没有强制给模型发送201动作编号。

## V15业务参考与本地接入

旧样本是V15 `ZoneServer`，base `0x400000`，SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
本轮不重新查询旧端，复用已经确认的
[死亡队列B12](../../research/v15/v15-death-spawn-runtime-reconstruction-20261009.md)和
[死亡清理B15](scene-biology-death-cleanup-adaptation-b15-20261009.md)：
`KilledBy@0x940280 -> Die@0x946620 -> CEventEradicateMonster@0xD06D00/0xD067F0`。
普通清理deadline为死亡事件构造时刻+500ms；Boss候选从第一次实际清理执行再保留30秒。
这些时钟已经在 `SharedSceneBiologyLifecycle` 接入，本轮不改业务常数、生成器释放或奖励。
旧地址、消息和flags不作为当前Impact协议证据。

`ZoneSceneRuntime` 从同一快照发布实际HP和已有普通／技能／效果结果，随后：

```text
for each previously spawned dead biology:
    if this view has not sent death:
        stop any old movement at final shared XY
        send current native death flags
        remember this view's first death notification elapsed

if qualified dead actor is still in shared registry:
    retain only the existing view; never spawn it into a new view
when registry retires it or it leaves this view:
    remove after this view has had the existing 500ms death window
```

`LocalSceneState.Advance` 接受当前快照中已资格尸体集合，保留已知演员到共享注销，不凭集合生成死人。
`ZoneScenePresentation` 保存静态清理资格；死尸仍不可交互／攻击。未知清理资格仍不进入共享注销，
其当前已有视野只补死亡表现窗口后按原行为移除，不擅自开启物件、NPC或任务寿命清理。
正常视野保留原500ms，Boss保留原共享30秒；错过整个窗口的慢连接只延迟自身原生Remove，
不影响已退役身份或生成器新incarnation。每次Remove清除本连接死亡记录和等待集合。

活动关闭移除的是存活演员，不满足HP0死亡条件；不发死亡、奖励或生成器死亡计数。
普通活体AOI离场仍立即发送S34024；其他连接、替换租约、未见目标和新连接不重放历史死亡。

## 检查

独立构建0warning／0error，格式化后的最终日志 `work/logs/20261009/monster-death-b28-build-final.log`。
六组必要短检查通过，最终日志 `work/logs/20261009/monster-death-b28-short-check-final.log`：

- LocalSceneState：已有尸体保留、未知视野不生成死人、权威退休仍移除。
- SharedSceneBiologyLifecycle：并发一次死亡、500ms普通清理、Boss实际执行+30秒时钟保留。
- ZoneSceneRuntime：两连接相同HP0／Stop／mask1；不重发；499ms不早退；慢连接补死亡窗口；
  Boss原尸体保留；生成器新ID和旧尸体独立。
- ZoneEffectDamageRuntime：S45144已经更新HP后只补死亡flags，不重复HP；晚到Remove分离。
- SceneActivity、SharedSceneGenerator：活动关闭与补刷、演员身份、原生成时钟保持。

第一次短检因生成器其他存活演员的新动作包导致测试用 `.Single()` 过宽失败；改为只筛选
该已死actor的终态包，第二次及格式化后最终上述六组全部通过。没有修改规范资料库或真实业务库／运行副本。
根流程负责本轮统一检查与运行更新，本文件不提前声明实机通过或服务已部署。
