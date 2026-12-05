# 豪礼大放送重登重复领取修复 2026-10-18

用户实机反馈已领取项目退出重登后重新可领。当前真实角色2807等级16，PG读取的NewbieBenefits为Groups={}、Claimed=[]。此前实现已把字段纳入角色快照和冻结链，但CharacterExperienceStore.SaveProfile显式字段补丁遗漏该字段，导致内存领取/计日成功后未保存。

## 修复与最小复现

公共SaveProfile新增NewbieBenefits差异写入，沿用同一事务与Archive角色保存链，不新建领奖表或连接。未修改奖励规则、任务等级和旧角色库存，未猜测回填已经丢失的领取历史。

新增NewbieBenefitPersistenceRegression及Program专用入口；Task入口为`server:newbie-benefits:persistence:repro`。选定开发PG保留真实账号及职业4角色2968，凭据仅在忽略的work/runtime/newbie-benefit-persistence-account.local.json。检查离线owner后，通过SaveProfile提交领取列表与日计数，再新连接读取并检查Catalog状态3、Ready=false。修复前复现失败，修复后通过，身份和进度保留，不创建/删除夹具。此项仅验证公共持久补丁，不冒充客户端点击领奖或五服务网络重登验收。

必要测试项目编译、生产Hxsy.ServiceFoundation.slnf增量编译均0警告0错误；生产修改文件server:reuse:check通过。没有运行全量回归；部署未重复测试。客户端实机重登、并发、跨日仍待集中验证。

## 部署与故障保留

首次五服务正常排空成功，刷新build pins并复制完整构建及依赖。处理者误用`start all`（只等管理监听）而非`up all`（按依赖等待业务就绪），Login在Archive尚未就绪时连接失败，Game/Gateway随后失败。Map绑定旧Game，在读取配置阶段等待，启动超时后正常排空仍未完成。该失败没有被声明为正常停服。

Login经正常restart恢复。Game经正常restart后也就绪，但Map保留旧Game身份无法恢复；Game随后正常停服。用户明确授权仅本次Map异常终止：校验原实例a5dd5c07-a5df-4843-86c0-5789e80d0ec8、PID40680及进程启动ticks后终止，使用`recover-crashed map`保留原故障，safelyStopped=false；未清除角色owner或伪造保存回执。Gateway正常停服，随后`up all`成功。

最终五服务Authenticated/Ready且Active，Gateway端口6545–6548监听；Archive/Game/Map运行副本的Impact.Gameplay.Core.dll均为SHA256 `0019e12594f54c12836142bc9dd4ab0388b08a18a5694a3f97091e9609332501`。最终PID：Archive30420、Login21564、Game5964、Map44508、Gateway36768。这些仅为本批部署快照。

原始操作和失败证据位于work/logs/20261018/newbie-benefit-*.log/json，最终健康为newbie-benefit-final-health.json；Map原排空及crash-retirement留在服务管理的原始journal。启动顺序异常未改变领奖修复的源码范围。
