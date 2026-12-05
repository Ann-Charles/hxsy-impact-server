# node040 星天球右路 53318 首周期失败（045）

2026-10-19，只读复核 `work/logs/20261019/remaining-starball-periodic-right-045/`。总负责人已实际轮询 session9385 至 Closed/exit0；complete/release 原件存在。角色 2980/account5548 最终 Confirmed epoch9/v180、OwnerPresent=false，原身份与进度保留。本审计未再运行测试、修改业务库或启停服务。

本批沿用[已发布 node040/harness041](../deployments/remaining-professions-public-node040-20261019.md)，右路 53318 一次真实请求，观察45秒。04:24:14.3591842 UTC 发出 C41097，接纳、动作各一次，六条 Buff 加入。请求后476.679ms，本人 S53742 的 property0 相对 HP 为 +2883；这是初始恢复，不能证明随后周期支付成功。

## 实际故障和有限发布结果

六根均为本人2980、nativeSource482、stack1，首帧239t：

| 效果 | S17501 加入（UTC） | S28356 同源撤除（UTC） |
| --- | --- | --- |
| 53318 | 04:24:14.8388117 | 04:24:38.9312894 |
| 122507 | 04:24:14.8388294 | 04:24:38.9313145 |
| 122610 | 04:24:14.8388347 | 04:24:38.9313181 |
| 122625 | 04:24:14.8388389 | 04:24:38.9313212 |
| 122667 | 04:24:14.8388464 | 04:24:38.9313262 |
| 122669 | 04:24:14.8388531 | 04:24:38.9313294 |

Map 行134–139有同源加入。首个周期处，行140在12:24:15.6636171+08明确报：

`effect-clock-admission ... reason=inherited-child-final-source-or-lifetime-unavailable/effect122610/source53318; runtimeRevision=376; faulted=True`

该行精确 owner incarnation 为 `2980/28e1fabc47fc40758497a9ab96de8548`，父 GUID `419ccea6dc8143a0a5770b9459fba618`、122610 GUID `34105ede207a46e08ce6f761427abcad`，已有根的记录期限均为场景 `00:05:57.7060267`。此诊断是运行提案拒绝，不应被输入回执中的零失败/取消帧覆盖。

随后 Map 行141–146和 wire 记录六根有限撤除，147–152及04:24:39.4334542–39.4335192的 S28336 记录延迟刷新；后者没有 source key 字段。尾窗无新加入，但行154在12:24:59.5183922+08又有 `local combat effect commit rejected`，原因 `equipment-event/53373: inherited-child-final-source-or-lifetime-unavailable/effect122669/source53318`。因此六根撤除发布不能证明整个 runtime 状态已稳定，更不能把本批判为周期或末次支付通过。

资源实际 S8034 为04:24:13.3288961的12→14.8345868的0；没有后续点数回补证据。全局 frames 记录至04:24:59.5018158。单条+2883、有限撤除、正常角色释放分别保留其证据，**本批周期结果失败**。

## 根因修复与下一批边界

只读源码核对确认：旧 Clock.Complete 按实际 now 重排下一周期，仅扣名义 period，导致 `Deadline=Due+Budget` 随迟到切点向后移动；Runtime 再将子 Effects deadline 设为该值，使它晚于准确固定父期限，严格依赖守卫正确拒绝。不是仅凭墙钟延迟猜测，也不应放宽准确来源守卫。

后续源码节点在公共 Clock 增可选固定绝对期限，由完整资格的 -3 子调用传入，保存于 Schedule/Fork/相等比较；续排不越界，最后不足整周期仍产生一次真实 Final，延迟不补跑，准确 generation 门与依赖组支付→父End顺序保留。改动与候选边界见[实现记录](../../findings/starball-past-due-child-lifetime-036-20261019.md)的045节和 `work/tmp/remaining-inherited-child-fixed-clock-files.json`。该修复未属于 node040，045 原件和失败结论不回填。新的实际周期、中间HP、尾次支付、期限撤除、尾窗无重付及无同类 fault 必须另批验证。

派生原件 `work/tmp/remaining-node040-starball-045-derived.json`，SHA-256 `8241a12b5301821cf9183a67455b754e81dc9fb5af2a4a48ff8b3d2b037d00c3`。其中保存所有输入/释放/frames 原件哈希、本人原生 Buff/资源原帧及Map行132–155。共享日志仅冻结读取时前缀 `work/tmp/remaining-node040-map-prefix-044-045-audit.log`，准确长度、行数、哈希在派生 JSON；原日志仍可追加。没有图形客户端、队友、3036/3037、全职业或 Boss/稳定性验收。
