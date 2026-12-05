# 魔枪击杀事件 CUT7 首批独立审计（2026-10-18）

原批次 `work/logs/20261018/lance-kill-event12-cut7-001` 为failure，不补complete。9份JSON和`map-append.raw.log`在审计前后SHA一致；实际Map stdout区间[53471,84492)、31021bytes与原raw逐字节相同，SHA `42E0F9B6576F36E1EFA4B1A62221C55A1FD78814AFE2B193AAD03707B8F2E940`，四条nonattack JSON与原区间一致。逐hex/原件SHA/原Map stderr有限前缀见 `work/tmp/lance-kill-event12-cut7-001-independent-audit-20261018.json`。审计不运行账号或服务。

## 两次自然击杀与原抽签

两只目标均为当前40024原生出生，HP/Max1833、WireLevel1；服务端canonical template level19另存，没有改出生HP或等级。实际52951源2966，source incarnation为`dca098ac6e59436ca31eea9b29da21eb`。

| 轮次 | 真实目标 | 实际本体结果 | 独立HP | 权威击杀/原事件 | 原生死亡边界 |
| --- | --- | --- | --- | --- | --- |
| 1 | 3221226319 | 24134 | 1833→0，−1833 | source1741fa5c…，roll69≥50，chance-miss | 实际63709 dead与34024移除 |
| 2 | 3221226320 | 22058 | 1833→0，−1833 | source79905e7d…，roll20<50，proposal committed | 碰撞前收到HP/结果，未收到63709/Remove；Map有准确KillCapture |

第一轮是真实50%未触发，不是资格失败，不强补抽。第二轮Map的victim incarnation=`48ad28a4b38f4561970be3bfff49e542`，死亡sequence3、kill correlation=`fb4097b629f94a15a2694b693de309b4`，准确原52931实例`79905e7d2cd04d7a9e3795219ee81eec`当时尚存续。原native死亡flag未完整到达，不能把权威KillCapture改写成“第二轮原生死亡生命周期完整通过”。

13条实际输入/receipt、两次真实3蓝释放和准确原来源消费均保留；本批未确证击杀返1蓝。没有概率成功率统计或对原RNG改写。

## 生产断链早于延后End

当前C_Enchant52931的事件slot1为7002→52942、child duration1t；当前公共decoder将7002编入End。事件header为trigger12、概率50、投影Kind1/flags4128、duration1t。52942由1999执行53102，53102是selector10的冻雷刻印生产者。这条End映射是现有公共服务端候选，不把客户端原字段提升为官服裁定。

第二轮04:21:25.470803（本机UTC+8）接纳提案，只Added新的52931事件投影`cd19066416354bdfb5e470a981dccbbe`，appliedTicks4906184817、expiresTicks4907184817，准确0.1秒。此时`ExecutedSpells=[]`符合延后End，单凭该空数组不能断言子consumer没执行。

原Map instance为`48d77b33-ee71-400f-9782-a06a7a06d634`。stderr保存了原carrier79905…（eventProjection=false）与新投影cd190…（true）同actor2966/同incarnation、同effect52931、同source485、MultipleSources=false的两条精确实例。04:21:25.5591674，native identity collision使该observer抛InvalidDataException；按同次commit的UTC/elapsed对应估计，比投影End期限还早约11.636ms。观察者退役发生在延后子链应推进之前，故本批无53102/蓝1或完整投影End证据，不证明End消费者在健康存续时仍错误。

原最终报错为“Exact52931 source did not naturally publish removal”，cleanup为EOF。它们是已确证observer断链后的表现，不能据此另判原carrier时钟到期错误；原current native缓存中的AdvertisedExpired也不是服务端仍持有同根的证据。角色仍按权威释放Confirmed，epoch12/version180、owner不存在、lease0，业务数据保留。

## 测试判据的独立问题

旧`LanceKillTraceProvesChain`要求同一nonattack admission提案同时Added52942、ExecutedSpells53102并Added蓝。这与canonical7002的延后End不相容：即使修复断链并实际返蓝，也无法由接纳当次提案满足。CUT8测试改为原kill/carrier/roll→新projection GUID/准确deadline→同GUID实际End committed提案→52942子GUID→53102的ParentInstance→准确来源蓝1，再结合原生蓝0→1、单一Add与实际kill HP；不降为“任意时间出现蓝1”。

本批原failure与原件保持不变，CUT8源码/编译不回填实际返蓝成功。后续部署、无碰撞、延后End消费和自然52931移除须由新真实批次建立。后来的其它Road CommonRelease故障属于同Map实例另一时间/操作，原stderr前缀保留但不归到本次52931根因。
