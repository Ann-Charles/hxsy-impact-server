# 圣剑与影舞施放被固定HP装备事件资格阻断

2026-10-13。用户反馈无法施放技能。当前日志在施法前拒绝，尚未发送圣焰地面通知。

## 运行与当前资料

原PID13180/6A1AEE766F4CC51AA47BED1D0DEA960398E443BE0205C02539B0D0446AED7CD3，日志work/logs/20261013/local-server-125133-005.out.log。
13:45:51–53角色17的52605/52604/52603均为source-equipment-effects-not-qualified。初始化明示set305/pieces3/reward37370/effect42619/macro3002；角色18同样被set306/pieces2/reward37371/effect42620/macro3002阻断。

SQLite MCP查表/字典后按client_key核对当前data_enchant与text_enchant_cn：42619的普通2034/2085保留，原42事件槽3为3002(792,792,0,0,0,0)，候选头3/12/150/10/1，描述为受击概率触发固定恢复15秒。42620事件槽3为3002(-1268,-1268,0,0,0,0)，候选头2/35/150/10/2，属于攻击目标的固定持续伤害。
来源布局仍为当前Impact18.0.1.58/63列，客户端SHA256=21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2；字段42已确认事件槽，后续头语义继续使用既有候选，不升级SQL字段名称。
V15已读清的Decode3002@8BE3CA→HP p1 p2 0 p3 p4及CEC_HP控制/算式参考沿用docs/findings/v15-effect-command-reconstruction.md，V15 ZoneServer SHA256=363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f。当前资料/协议证据与V15算法参考分开；本轮未新增IDA分析。

## 修复范围

命令工厂补3002的固定同端点、整数、零附加参数子族；正值只接kind1恢复，负值只接kind2伤害，其它范围/附加攻击参数仍诊断拒绝。固定HP不伪装为最大HP百分比或属性贡献，也不为特定套装/技能开放资格白名单。
FixedHealthAmount/FixedDamageAmount进入现有CandidateEffectPeriodicHealthAction；复用公共生命准备、护盾、HP提交、死亡与恢复呈现。周期事件只排PeriodicCommands，无周期时排Once；周期捕获实际实例层数，使用已有时钟/寿命。固定范围保留随机%1，负HP沿现有候选持续伤害暴击/承伤路径。
ClientEquipmentEventCatalog仅新增这类已编译固定HP周期能力；常驻宏、概率、触发对象、内冷却、其它程序资格保持检查。保留同区域在途固定伤害实现并完成共同接口命名，不覆盖其它模块改动。

## 最小复现与部署

必要生产增量编译0警告/错误，6个修改生产文件reuse通过。复现工具work/tmp/holy-equipment-refusal-20261013读取真实PG角色17/18现有profile/装备，没有修改开发数据。两者UnappliedEffects均降为0，主武器CanResolveOutgoingCombat=true。
角色17内存场景经公共装备受击事件产生每秒792点实际HP恢复（40975→41767），按每秒推进后到期清除通过。角色18只验证实际装备资格和固定1268伤害事件解析，实际怪物DOT/多目标/层数伤害未运行；不能将其说成实机战斗通过。
初次工具缺原生SQLite DLL，复制既有完整构建的win-x64依赖后解决；崩溃工具曾锁住输出，确认本次启动的PID31548后停止再构建。早先失败日志来自旧工具；最终character17.log/character18.log分别记录上述PASS。
新增TrophyEquipmentTests真实固定恢复解析断言，未编译测试项目、未跑模块/全量回归；变量区间、附加参数、死亡/重复触发/多人、源失效等待集中测试。

14:00复用最新完整构建停服→完整依赖复制→启动PID2676。运行与构建SHA256均为02765BEB14A2DECD9793956D75FCE194A6C7D33DACCC7A6B47C5ED256590C754；6545–6548、health=ready、stderr为空。日志work/logs/20261013/local-server-140027-502.out.log。
Task的Windows PowerShell包装两次未识别既有PID，拒绝停止并报端口占用；实际同PID路径、哈希及四端口已核对。使用PowerShell7执行同一local_server.ps1及UseBuildDirectory参数完成正常停服/复制/启动，没有强制终止服务或放宽脚本所有权检查。
圣剑/影舞施放与圣焰地面画面均待重连实机复测；本页不替代地面效果验收。
