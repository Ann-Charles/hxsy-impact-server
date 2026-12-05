# 镰刀对47941木桩的原生协议探测

2026-10-17，用户明确要求模拟客户端协议测试，观察技能是否能释放、不被资格门挡住。本轮仅运行此定向探测，未部署、未启动/停止/重启服务，未修改生产业务代码；没有连接IDA或新增V15研究。

## 范围与真实入口

复用FiveServiceLiveProtocolTests的真实RSA/RC4加密TCP连接，经过6545认证、6546 Login、6547 World选人和6548 Zone完整初始化，连接现有五服务；没有用Compatibility宿主或直接调用技能领域方法代替协议测试。

开发PG中准备独立85级镰刀角色，职业mask2048，当前Catalog选出的1级镰刀15382，所需材料按C_Spell原36准备。C40595实际发送2048/51292、51293、51294/0，逐项等待S17501永久选择效果。使用原生GM聊天请求生成模板47941，解析返回的准确actor ID并等待对应出生包/移动回执，再发送目标选择与C59811或中心技能请求。每项观察九秒，保留S40994、S16863/S42606、S8941、S53742与Buff帧。

普通自动习得范围为52501–52509。52510/52511属于kind18，52512/52513具有隐藏/派生标记，不通过伪造已学状态绕过其来源。本轮未覆盖专精、两种死亡免疫、队伍互斥或副武重置的完整功能。

当前资料：`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`。game SHA256为`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，packageindex SHA256为`f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。C_Spell源SHA256为`23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`。以上仍是当前客户端资料身份，不能据此称为准确S表定义或官服算法。

## 实际结果

地图2第一项魔魂弹已接受并造成四段伤害，观察HP减少130860；之后S002场景线程发生公共异常，后续角色进场断线。改用当前资源有合法入口的地图3，通过CharacterLocationStore准备离线测试角色位置，继续使用相同五服务与原生协议。

地图3有效记录：

| 技能 | 请求/出招 | 九秒内结果 | 判定边界 |
| --- | --- | --- | --- |
| 52501 魔魂弹 | S40994成功、1条动作，无失败回包 | 4条本人S8941，目标S53742合计-117936，1条Buff添加 | 主施法/伤害成功；附加子链52561仍有诊断 |
| 52502 黑火袭 | S40994成功、S42606出招，无失败回包 | 0条伤害、0 HP变化 | 已出招，但命中未验证；同点生成木桩可能影响直线几何，尚无拉开距离的有效复测 |
| 52503 亡灵契约 | S40994成功、1条动作，无失败回包 | 33条Buff添加；两个召唤物actor对指定木桩发4条S8941；目标观察窗口HP合计-847579 | 选择和召唤入口能执行；第三只亡灵有独立技能缺口，不能称完整可用 |
| 52504 极冰地狱 | S40994成功、1条动作，无失败回包 | 4条本人S8941，目标S53742合计-34088，3条Buff添加 | 本次主施法/伤害成功；全部控制与出生效果未逐项验收 |
| 52505–52509 | 未执行 | 环境拒绝后续认证/进场 | 未测，不记为技能拒绝或通过 |

HP列是观察窗口内的公共HP变化，可能包含周期/召唤物效果；不据此验收技能公式。亡灵攻击的两个source actor为3221226312与3221226314，对应结果技能51337和51341；原始帧另存summon-results.json。没有渲染客户端画面，原生动作/图标视觉与手动操作仍待实机。

## 已定位的阻断与缺口

1. 魔魂弹主伤害成功后，Map记录`slot2: child52561: slot2: unqualified-passive-macro-selector`。当前52561原slot2为2202，原参数`52501;52052;52504;52506;52507;15`，slot3亦为2202。这里只确认当前原值与运行诊断，不将52052擅自改成其它技能，也不跳过未知输入宣称附加增益成功。
2. 亡灵契约已加载38807/38808/38809。38808的actor3221226313连续记录`effect51339: slot2: command-3201-consumer-unavailable`，其该项技能被延后，另两个召唤物已产生伤害。38807/38808还分别记录51338/51340的`monster-target-mode0-unqualified`。召唤成功不等于三只亡灵全部技能正常。
3. S002的真实异常调用链是`ClearDeadCombatBuffAttributes -> PrepareCombatBuffPublication -> CombatEffectBuffNotifications.Prepare`，抛出`A past-due finite addition needs its separately mapped native duration branch.`，Map记录`Map scene worker stopped`。同场存在其它职业探测，不能仅凭时间相邻将其归因于镰刀。未通过放宽规则、强清效果或重启隐藏故障。
4. 地图3角色2839退出后，等待45秒仍未完成Archive owner释放；后续网关`/health`为`degraded`。对注册接口发送不含账号/密码的空JSON作非变更准入探测，实际返回HTTP503/`unavailable`。剩余技能、同角色连续施放、黑火袭拉开距离补测及召唤出生包补采均被环境挡住，尚未有效执行。

## 产物、清理与复测入口

新增`tests/Impact.Server.Tests/FiveServiceLiveProtocolTests.Scythe.cs`，在Program登记显式`--live-scythe-dummy`入口。默认逐项新角色；可用`HXSY_SCYTHE_PROBE_SKILLS`选当前基础技能子集，`HXSY_SCYTHE_PROBE_SEPARATE_TARGET=1`启用碰撞资料确认的五单位移动和真实到达回执，`HXSY_SCYTHE_PROBE_SHARED_ROLE=1`用于同角色连续技能。后两种新增诊断模式已编译，但本次服务降级前未进入有效技能执行，不能标为测试通过。入口已补Gateway ready前置检查，拒绝时不创建新夹具。

原公共测试输出正被其它探测进程占用，第一次构建复制阶段文件锁失败；随后使用独立OutDir并复用现有构建依赖，最终测试工程增量编译0警告/0错误。没有构建或运行全量测试。`server:reuse:check`只接受src/server路径，本次仅测试/文档变更，传入测试文件被工具明确拒绝，不能记为reuse通过；生产源码检查不适用。修改文件空白/相对链接另做轻量检查。

首次技能已学检查误只监听增量S41655，未读初始化S49133，停止于发技能前；修正为读取完整、唯一的当前技能向量。原失败及原始输出保留：

- `work/logs/20261017/scythe-protocol-run.log`：测试器初始化检查失败，账号已退出清理。
- `work/logs/20261017/scythe-protocol-run-2.log`、`scythe-dummy-084529/`：地图2魔魂弹成功与后续进场EOF；两个测试账号已清理。
- `work/logs/20261017/scythe-protocol-run-3.log`、`scythe-dummy-084658/`：地图3四项有效记录、initial帧、receipts、runtime hash、召唤伤害与Map诊断摘录。
- `work/logs/20261017/scythe-protocol-run-4.log`、`scythe-dummy-085007/`：计划拉开距离/连续补测，在注册阶段被拒绝，没有技能结果。
- `work/logs/20261017/scythe-gateway-admission.json`：降级健康与HTTP503准入实测。
- `work/logs/20261017/scythe-fixture-cleanup.log`：仅清理前缀`rg29245623bd3d`已释放的三个测试账号/角色。仍持有owner的2839及其原状态保留，未清token或删除活owner；补充精确账号label映射复用原InspectRecordedRunAsync清理，可用`--inspect-scythe-run=rg29245623bd3d`复查/仅清已释放部分。

本轮没有服务恢复或发布授权。需先处理公共场景异常/退场与准入问题，再补52502实际命中、52505–52509、同角色重复与连续技能、亡灵缺失消费者及原生实机；不能据本次四项观测宣布整职业验收。

在用正文改写前保存在`docs/history/snapshots/20261017/scythe-native-probe/`。
