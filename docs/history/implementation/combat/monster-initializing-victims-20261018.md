# 怪物范围技能排除尚未发布的入场角色

Node原43公共入场效果的定向审查发现：角色在共同Prepare中先注册为initializing，再准备效果与取得原预约。普通玩家视野、时钟和脚本受众已有初始化门，但怪物圆形/直线技能只按alive/token收集次目标，可能把活着但尚未完成入场的角色列入固定受击集合。该风险不等于本轮实际HP0角色已经受击；原死号入场与地图效果组不覆盖活人并发入场。

仅修改公共`SharedSceneMonsterSkills.cs`：主目标、圆/线受击收集及每个真实切片执行均复用现有`PlayerBusinessInterestEligible`，排除初始化和退休身份。已发布但被正常Map操作预约的受击者按`ActorClockReserved`等待，保留原NextSlice；释放后继续同一切片，不把预约中的前像误判为失效目标，也不扩大已经固定的受击集合。来源公式、伤害量、HP、技能资料及共同事务规则没有特例。

新增必要最小入口`--monster-initializing-victim-proposal`，由统一私有构建一次带入后运行。它复用已有纯内存场景/怪物技能测试构造，仅增加可选范围形状参数；不创建持久账号/角色夹具、不读写PG、不登录真实角色或重启服务。圆和线两族分别验证活initializing未受击、ready不加入旧cast、正常次目标真实预约时不消耗切片、释放后仅续一次、下一次真正起手后ready角色实际掉HP。该组是实际内存dispatcher与HP边界，不是图形客户端或原号自然副本通关。

生产1文件`server:reuse:check`及定向`git diff --check`已通过；必要编译和该最小组尚待root统一private54执行。没有另开构建、重复运行已通过旧组或部署。
