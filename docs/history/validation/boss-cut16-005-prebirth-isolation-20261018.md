# C16 B005：出生前场景隔离阻断

本批使用harness026及既有C16五服务，原件位于`work/logs/20261018/boss-b43460-45903-cut16-005/`，console为`work/tmp/boss-b43460-45903-cut16-005-console.log`。原exit1；`Encounters=[]`，零新增胜利，没有用新Boss掩盖旧活Boss。

首场计划43460，但五人原生视野中均有上批留下的活45903 **C0000363/3221226339**，HP/Max1769626，位置557.1875/527.625。普通场景隔离门在新Boss出生前拒绝继续。复跑安排没有先复用该存活Boss，属于本次执行顺序问题；下一批改45903→43460，原角色、Boss及失败记录保留，不删NPC或重启清场。`SceneInterference=[]`仅表示没有进入战斗内来源记录，不能据它声称出生前视野无干扰。

五人均正常释放，持久OwnerPresent=false、LeaseUntilUtcMs=0：Holy2967 e23/v241、Staff2964 e21/v213、Lance2966 e30/v279、Scythe2960 e22/v154、Dual2959 e21/v107。战前两条GMheal明确早于任何encounter，不是战斗内补血。固定Map字节[509924,516095)，6171 bytes，SHA `6EE56CD50D31BBE7687852352B7492368FCF7426992E58698588CDDA69B48C2A`；stderr固定0 bytes。后置`work/tmp/boss-b43460-45903-cut16-005-post-*`核对exit0，五服务认证Ready、47依赖和四端口保持匹配。

本记录仅审阅该出生前失败、正常释放和后置健康，不为未发生的机制、五人五宠贡献或重复稳定性建立证据。未新增账号、夹具、数据库迁移或生产部署。
