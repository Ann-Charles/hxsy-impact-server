# 十职业集中目标第三批公共修复发布 2026-10-18

本次只完成[当前集中目标](../../findings/ten-profession-eidolon-boss-20261018.md)的必要运行更新，不等同职业、道路或Boss验收。用户已在第二批故障恢复时明确“后续全部授权”，沿用本目标授权。

生产`work/tmp/ten-profession-native003-production-build.log`必要增量构建0警告/0错误，原五服务正常down的全部原根真实完成、Archive最后、forced=false；随后显式`services:config:applications -- -RefreshBuildPins`、完整copy/up均实际成功。本轮没有异常终止、DDL、备份、全库扫描或测试套件。

| 服务 | PID | 实际instance | 主DLL SHA256 |
| --- | --- | --- | --- |
| Archive | 19044 | 3fd6e7e0-6892-4ebc-9058-4b35c3c3c721 | 1cb9dea9a2dca1b07a621e328f8c3755e5a4fdc6276c61e7668fb802997c8c8d |
| Login | 43508 | 87b0d2aa-2dc7-44a7-b94c-ad1b0cacd390 | db81d1e9af42d4ddfe2d5b0a5a3533630f8b7a8c34db0df34710afc7f152ce0f |
| Game | 39940 | d9b2a615-e5ed-4020-aacb-e0cac874fb75 | b86a37e328db060d937a8f878aa89f5c3fd29e7a5f22b27303116e869a9acb43 |
| Map | 6116 | 6278500b-b586-4757-a2fe-9658040fa5f3 | 33bc0b3a1d6027131b9f3b7ae5d9b6e454d4e1b1ed3c10a60da173320dd8dede |
| Gateway | 43356 | 97856595-1eb4-481c-a1ea-59368055cbb2 | 048ae4f08cc9667b9f8aa5b54835a7463243e7b1e7d2b288420515daf1ca4071 |

`work/tmp/ten-profession-native003-deployed-{fleet,dependency-hashes,ports}.json`和verify.log确认五服务认证Ready、47项依赖与完整构建一致、Gateway6545–6548准确监听、UnresolvedOperations=0。原文“Pending/Unresolved0”更正：该快照Archive实际Pending=1，检查器未要求Pending=0，原件保留。Map PID6116恰被系统复用，但instance/启动时间/hash与先前失败Map不同，不能按旧PID恢复脚本误杀新实例。

本次包括：2094当前同类HP→攻击候选；杖完整元素事件载体与2046、2038公共治疗平值；静止图腾与保持本人身份修复；琴隐藏替换技能公共准备资格；三职业已完整资格的道路宏/事件/FX；源神精确owner的同队友方及目标范围；生物动态MaxHP整数出口和有界夹限事实；魔枪selector27精确实例消费及clock前置诊断/严格纯到期推进。各自当前依据、候选阶段和未覆盖条件见模块实现历史，不把源码资格变成官服算法确认。

魔枪003原实账没有marker消费/返还帧的证据保留；现在资源改用公共DiminishStack/Cleanup，同提案提交，真实消费和52925残留是否消除仍须本次后续批次验证。2075双HP转移及最后两魔枪道路仍在下一源码cut中，不属于此次发布。

测试harness011必要完整隔离编译0/0，仅为显式真实入口准备，未执行全部测试。其生物MaxHP缓存、真实道路操作、准确marker移除记录和圣能1000等待均为观察证据；所有真实账号、角色、装备、源神和进度保留。
