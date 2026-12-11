# 账号、角色与会话


## 认证与角色权威

登录器把本地账号/密码提交Gateway账号入口，Login执行认证和一次性票据策略，持久化经Archive。账号/票据/密钥只留忽略配置，不写入文档、源码或日志。已保存密码使用Windows DPAPI CurrentUser，切账号/取消记住密码时清理绑定密文。

World角色创建、列表、选择与长期角色资料归Game；Zone首包由Game复核准确账号/角色/选择版本与票据，再建立Map lease及Gateway路由。相同账号不能授权替代任意World连接，旧连接/旧token不能清理新角色或发送迟到包。

四职业协议入口复用所选开发PG中四个不同账号的持久角色，当前准备右60；本机凭据清单只存忽略路径 `work/runtime/four-profession-party-right60.local.json`，报告仅列非秘密身份。准备已实际完成；复跑校验账号/职业、保留库存与进度并按缺量公共发放耗材，结束正常关闭连接并等待真实Confirmed释放，保留全部账号和角色数据。准备分支与实际已选分支分别记录，入场后仍走原生专精选择；战斗结果按[四职业记录](../history/validation/four-profession-party-protocol-20261017.md)另行验收。

六职业与源神集中入口另复用`work/runtime/six-profession-party-experts60.local.json`的剑盾、小竖琴、双手杖、法书、魔枪、圣剑独立持久账号，与原四身份合为十职业。`server:ten-profession:prepare`仅准备真实身份/等级/专精经验储备，SourceQualified失败保留诊断而不激活分支；`server:six-profession:wire`只加载既有身份并走实际原生准入/分支选择/技能与同代Confirmed释放。`server:ten-profession:loadouts`通过公共发物、穿戴、钥匙拥有和编队准备当前规范资料中的不同套装/饰品/武器/源神，明确开发等级准备不等于自然养成或战斗验收。阶段身份及实际结果只见[本批集中记录](../history/validation/ten-profession-eidolon-boss-20261018.md)，不将准备完成当作技能/Boss通过。

开发角色批量调整通过显式离线管理入口，按忽略请求文件指定账号范围；公共事务保留角色归属、等级、原物品与凭据，更新体型、相互不同的合格时装和模块资格。prepare不写库，apply要求五服务/GM停止，源码、已提交数据和新运行版本分别记录，见[调整记录](../history/implementation/character/character-customization-loli-utility-20261016.md)。

## 入场、回选人与切图

[过期归属下的初始化顺序](../history/implementation/services/entry-owned-session-initialization-20261018.md)已调整为同一Archive固定cold事务内取得新归属后补建资料/容器，再读取真实版本快照并保存原根回执；Game不再在Acquire前另做SessionInitialize写入。实际角色2970的P0001最小复现、epoch4→5/版本440→441、保留13件物品、同根重放和真实Confirmed/Released通过；7文件reuse/生产增量编译通过，五服务更新及实机边界见该记录。有效其他owner不抢占，旧失败/未决证据保留。

入场从Archive冷加载与归属确认建立角色基线，由Map创建实时actor；初始化使用当前Impact codec并按真实阶段发布。[公共失败收尾](../history/implementation/services/entry-failure-public-cleanup-20261017.md)按实际阶段返回明确拒绝：准备阶段的值校正不隔离整个角色队列，准确恢复严格结果、保存已接纳前缀、退休健康检查点并取得Archive释放凭据后，清本次Zone lease与原World选择，复用S23181和角色列表返回。Map预约必须有实际无actor拒绝凭据并fence旧epoch；共同入场已经Abort的返回原共同证明。旧连接/旧选择不能清新owner，不用超时、不可达或部分冷加载推断没有归属。

清理遇临时IO/容量等待会在原操作下退避恢复，不换业务根、不重复发放。Gateway以已有RPC等待配置限制前台入场等待；明确调用失败或等待到期只断开该Zone网络流，后台仍观察原Task及准确资源退休。已提交/未知结果不盲删。该机制已编译并通过三组最小故障复现，已随[加载顺序修复的完整构建](../history/implementation/services/entry-loading-window-order-20261017.md)发布；真实客户端回选角和断线提示待验。

加载期间已归属本角色的受支持Game业务先进入actor有界FIFO，Ready后按原顺序、原接收前缀复用公共资格/共同执行，再启动后台业务来源；未Ready断线则清理尚未开始的请求，不生成假业务结果。C56951必须再按内部operation归属，仅41进入豪礼领取，不能把其它窗口操作误派到该路径。此次两组最小故障复现通过，五服务完整更新并认证Ready；原断包内部operation未知，实际重新入场仍待验。范围及待集中测试点见[加载期窗口修复](../history/implementation/services/entry-loading-window-order-20261017.md)。

角色入场初始化前先处理原失败业务根：Archive按原操作串行点核对持久结果，明确Rejected才清理Game本地占用；无回执旧根先持久作废，迟到请求不能重放。已提交或结果未知的根保留，不把失败清理当已提交资产的基线恢复。该机制已接源码并随本次完整构建发布，真实重入待验，见[失败根清理](../history/implementation/services/session-failed-business-cleanup-20261017.md)。

冷加载后的永久属性重建会一起恢复不入库的属性计划和原生面板显示残差，公共无持久变化安装保持角色/库存校验，不因运行元数据恢复推进保存序号。御神兔本次资格阶段的[面板元数据误判](../history/implementation/services/scene-entry-panel-flat-metadata-20261017.md)已修源码并通过最小冷重入复现，[五服务修复版已发布](../history/deployments/scene-entry-panel-flat-20261017.md)，完整文件/端口/健康已核；旧实例走异常恢复重启，实际重新入场待验。

菜单C25499准备，S41293倒计时；C45423/S23117取消，C80合格确认后进入准确生命周期收尾，原World按S23181清场与S60647列表/完成返回。切图复用旧场景退休、新票据及到达确认，不能在两个Map同时保留权威。正常退出保存相关资产前缀及最终Map状态后释放；五服务内部不复用旧同进程锁/callback作跨进程证明。

旧单进程正常回选人及重入曾获用户汇总验收，该事实不覆盖新的五服务全部故障组合。返回登录后的SDK/重新鉴权、立即按钮、换频道、角色删除及坐下动作没有因正常回选人而完成。

## 当前故障与边界

五服务实际协议组已有认证/选角/入场、断线重入及正常退休记录。后续实机加载停滞修复了公共消息归属、错误Session退休及授权前明确拒绝；修复构建的Ready与旧owner现场不等于重新入场画面通过。最新复测只按模块状态和原报告登记。

原生布局见[登录角色](../protocols/login-characters.md)、[World/Zone](../protocols/world-zone.md)、[场景初始化](../protocols/scene-initialization.md)、[退出](../protocols/session-exit.18.0.1.58.md)。


## 依据与验收

源码、定向验证、运行发布与客户端验收分别按[模块状态](../project/status.md)登记。下列原报告保留样本、地址、算法、日志、失败和批次范围；本页不替它们新增验收。

- [session-exit-rmi-20261009](../history/implementation/character/session-exit-rmi-20261009.md)
- [five-service-game-character-lifecycle-migration-20261014](../history/implementation/services/five-service-game-character-lifecycle-migration-20261014.md)
- [five-service-real-client-loading-repair-20261015](../history/implementation/services/five-service-real-client-loading-repair-20261015.md)
- [five-service-cold-load-pg-parameter-20261015](../history/implementation/services/five-service-cold-load-pg-parameter-20261015.md)

2026-12-12重复选角：首次选择已在线角色发送明确提示并保留选角，确认意向绑定原Zone generation，2分钟过期；第二次进入通过原认证Gateway关闭精确旧Zone，由现有Map/Game/Archive保存及释放流程完成退出。原lease真实释放后才签发新入场票据，最长等待15秒，未完成则提示重试。旧World保存退出后返回选角并弹框告知在别处登录。不得借此清owner或伪造保存回执。用户已实机确认功能并授权发布，详见[整理与重复登录](../findings/bank-sort-duplicate-login-20261212.md)。
