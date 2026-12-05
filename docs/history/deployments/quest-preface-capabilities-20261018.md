# 新手源神前奏与功能入口发布

2026-10-18，用户本聊天授权补公共能力、同类验证、更新及御神兔回退；常规更新按现行默认授权执行。[实现/候选/剩余缺口](../implementation/quests/quest-preface-capabilities-20261018.md)分开记录，本记录不声明整条新手主线或图形客户端通过。

- 完整生产构建0警告/0错误，选定50源码reuse通过；实际故障所需分离Map/规划器最小组通过（18宏家族逐项保留未接诊断、5坐骑奖励定义、实际跟随、奖励幂等/JSON、喂食曲线与110/epoch）。无全量测试，无夹具或测试身份删除。
- 正常down五服务，五个stopped=true/forced=false、未决0。没有强杀旧进程、清除owner或伪造保存回执。
- 显式upgrade-quest-eidolons增加经验/version和source0非物品来源范围。首次guard因历史过期token误拒，原失败schema-upgrade.log保留；修为现有Profile升级同类活跃lease检查并锁表，再构建一次是该实际失败修复所需，非部署重复回归。schema-upgrade2.log成功，历史token未改。
- 停服后刷新build pin、复制完整五服务及依赖、依赖顺序启动。Archive22388/Login19840/Game12748/Map18348/Gateway7604均认证Ready；196个文件逐一SHA256匹配；6545/6546/6547/6548监听归Gateway，HTTP/health返回ready，内部认证健康均未决0。只读状态和完整文件清单位于 `work/logs/20261018/quest-eudemon-preface/`。
- GM原进程已离线，为用户授权的重测复用完整新构建启动GM；未另迁库。GM→Game→Archive通用重测单f4b2a58d-cf6c-4176-b4c0-b3d8ed043395于2026-10-18T16:12:07+08:00提交；预览无blocker，固定plan hash2358c1e19cd490de7660117adc35ff6263267e06fdb7d6c94549e1827c7a1ba8。保留3242 Completed，删除原有3243/3244/3245/3246及相关来源；3243未接取，阶段-1以便重做前奏；其它奖励保留。
- 既有只读角色快照前后逐项比较 inventory_items、inventory_containers、character_currency_balances完全相同；等级17及经验low/high未变，准确owner已释放。reset-request/result/verification保留，未发未来3249坐骑或重做普通奖励。新GM公共重测根据剩余完成任务重建源神阶段，保留已学技能/拥有奖励/成长。

命运轮回塔200=1是初始可见开关；副本入口当前Parameter1354=3252完成门保持真实历史，未伪造Completed。蓝色小球、奖励、喂食及传送落地尚待真实GUI；注魂26、区域/多段对白/缺失40983、宏2301后续仍未闭合。重新启动客户端后可从3243重测，运行Ready不扩为整条任务验收。
