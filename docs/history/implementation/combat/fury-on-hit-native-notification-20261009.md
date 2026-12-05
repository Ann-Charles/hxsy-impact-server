# 怒气第四档效果伤害的当前通知

> 2026-10-09 文档校正：本页当时“待主链集成”“未接范围技能”等交接已部分由[B23](four-request-chain-b23-20261009.md)与[B28](combat-live-fixes-b28-20261009.md)推进。仍按51501/51502、四档怒气和已资格效果分别登记，不扩成全部技能、复杂烙印或21职业战斗实现；移动无敌候选另见[全模式巡逻](../scene/scene-patrol-all-modes-adaptation-20261009.md)。

日期2026-10-09。当前51245效果伤害的原生结果是S45144，并自带客户端HP增量；
用51501的S8941字段或再叠加同量S53742会产生错误。当前通知与共享HP基线子链已实现，
第四档on-event触发/1003业务由效果代理和主任务整合，不把独立codec算全部C59811完成。

## 来源与方法

Impact18.0.1.58模块`F:/AI/hxsy/work/database/gamebin/game.bin`，imagebase140000000，
SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
当前资料库绑定packageindex `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`，
C_Enchant V.3/63 SHA-256 `a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4`。
每阶段经13336 MCP check与module/hash核对，只读当前规范资料及已授权官服capture。

本次输出目录`work/exports/18.0.1.58_21b311448cd9/fury-on-hit-notification-20261009/`。
`impact-identity.json`核实际模块，`effect-damage-attribute-bridge.json`82行完整，
`effect-damage-target-attribute-write.json`41行完整，
`effect-damage-hit-cache-producer-full-corrected.json`574行完整。
首次py_eval因JSON换行字面量产生SyntaxError，失败原件保留，不用于任何结论；
修正为`chr(10).join`重新MCP全文获取，stderr空。

## 当前consumer闭环

复用[当前S45144布局](../../snapshots/20261016/protocols/melee-attribute-result.18.0.1.58.md)与
[B17资源holder](ordinary-result-resources-b17-20261009.md)，本次不重扫RMI全表。

```text
S45144 source/target/Enchant key0 vector/flags
 -> bridge140435570先定位target
 -> 对每个raw signed delta调用target.virtual344
 -> 当前biology1403ECF60 key0更新HP并负夹0
 -> bridge14043572B再call1404D4670
 -> 查询当前Enchant holder virtual864(Field40)
 -> cache[sourceID] FIFO写-displayDelta、转换flags与本地deadline
 -> 模型hit消费1404D5D00或目标update到期1404E4410
 -> 反应1404D3C40/数字1404E1DD0，不再更新HP
```

本地deadline首项0，rawFlags02000000才以0.25开始；每项加0.25。
当前51245官服flags0，因此不借用S219/S8941的Hit1/Critical101生产掩码。
Field40在当前明确是Enchant lookup，51245确实在规范资料且同版官服生产；不是技能ID或动作序号。

## 官服第四档窗口

已授权pcap `official-initialization-222611-609/game.pcapng` SHA-256
`7255a9f7664229ba540ac77b5f375a7c9ea2886763311dda8200917512aa0217`；
stream2477 JSONL SHA-256 `ce2abe42db3bed5ce976f013470ece61ea801caa0baf9cb23f5e0a540ab7b777`。
自身身份仅通过同版普通51501 S8941 source唯一匹配，输出自身/其他别名。
`official-fury-tier4-damage-window-safe.json`记录packet5470..5830的明确消息字段。

packet5498自身51244 Add永久-2，packet5813 Remove；期间51245结果8条：

| packet | actual current raw HP vector | flags |
| --- | --- | --- |
| 5526 | -4 | 0 |
| 5548 | -4 | 0 |
| 5569 | -5 | 0 |
| 5598 | -1 | 0 |
| 5630 | -5 | 0 |
| 5657 | -2 | 0 |
| 5682 | -4 | 0 |
| 5705 | -4 | 0 |

全部source自身、target同一biology、Field40=51245、AttributeKey0、count1。
同窗口有S219普攻起手/直接cut和51501/51502 S8941，没有同目标S53742 key0重复HP增量。
时段关联不证明具体on-event触发，不能将8条改称8次普通攻击或固定Periodic tick。
该资格由V15稳定业务还原加当前定义映射另行闭合。

## 代码与一次HP同步

主任务Domain `CurrentEffectDamagePresentation(int EffectId,ushort AttributeKey,uint Flags)`、
`ScenePlayerEffectDamageEvent`和`TryCommitPlayerEffectDamage`负责原lease、target incarnation、
serverCalculatedDamage与SceneHealthChange/事件日志。只在实际damage>0追加event。
`EffectDamagePackets.CommittedHp`编码已提交实际damage的负值，metadata明确由当前定义owner传入。
当前已观察51245子集输入为 `(51245,0,0)`，不设通用宏默认或复制旧wire masks。

ZoneSceneRuntime同snapshot，在genericHPdelta之前按独立cursor读取effect journal：
own source exact lease、previouslyKnown、active/terminal、OwnsPlayerEffectDamageTarget。
逐条先将sentHp修正到BeforeHp，再发S45144并推进至AfterHp；最终genericHP只补余差。
连接其他source lease仅获得最终HP delta。新appearance/替换登录/cursor历史裁剪不重放旧HP-applying包。
terminal目标在删除前发送最后结果，退休incarnation仍须匹配。

本地明示展示策略用ActualDamage。比如计算100但剩余HP3，S45144 raw为-3，native飘字也由3产生。
这保证广播状态与服务端实际HP一致；当前官服样本未覆盖此效果overkill，不能说已确认官服展示相同。

## 短检与剩余边界

`dotnet build tests/Impact.Server.Tests/Impact.Server.Tests.csproj --no-restore`成功，0 warnings/errors。
隔离`work/tmp/effect-damage-codec-smoke/EffectDamageCodecSmoke.csproj`执行两组检查PASS：
EffectDamagePacketsTests验证源目标顺序、负值actual、显式metadata、致死clamp与无效提交拒绝；
ZoneEffectDamageRuntimeTests验证otherdamage→effect4→真实AI Return recovery→effect6→otherdamage，
own TCP依次-10纠正/S45144-4/+14恢复纠正/S45144-6/-2补差，最终HP92；other view只同步-8。
另核多effects不重复、致死S45144→Remove无重复S53742、退休身份、替换lease/unseen出生、
2049event裁剪成2048后仅generic最终HP同步。
无实际账号库/规范库写入，未启停服务/游戏/IDA，未提交。

本子链已可消费效果生产者的真实event；当前trigger资格、once伤害1003公式与效果runtime整合及实机验收由主链推进。
