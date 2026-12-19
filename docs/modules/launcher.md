# 本地登录器与SDK桥接

2026-12-13 [任务到达交互](../findings/quest-navigation-key-combine-20261213.md)：当前.63哈希绑定SDK补偿同图任务追踪文字的单次原生对话／采集，复用原UI刷新turn，不添加服务端附近自动触发。新DLL已构建，须完全退出并从启动器重开加载；实际控件与交互待用户验证。


## 当前职责

WinForms登录器直接请求已运行的Gateway账号入口，提供注册、密码登录、客户端副本选择及启动反馈。它不启动、停止、部署或健康维护服务；服务管理使用Taskfile公共`services:*`和管理器。旧“等待脚本启动服务”的方案及卡住复现只留历史。

通过认证后启动`work/runtime/client-local-<桥接哈希>/`独立运行副本中的game.bin EasyFun。SDK桥接是Windows x64 C DLL，经当前Native_*导出回调传一次性票据；game.bin及官方安装资源不在此任务中修改。大资源junction只读复用安装目录，不经junction更新游戏。

## 回调与本机数据

18.0.1.63补个人银行首次开窗布局：`local_bank_ui.c`按完整样本哈希及work运行路径门控，使用当前原生分页重建／容量标签入口读取服务器已下发的容量，并隐藏后续原生刷新再次创建的越界控件，修复左上角覆盖格子。不修改game.bin和资产。默认120格与重叠原因、实现及待实机范围见[仓库协议](../protocols/storage-map.18.0.1.63.md#首次开窗布局)。用户已在后续反馈中明确改为新增个人扩容袋位，暂存页继续保持原生规则。个人原生控件注册及已绑定背包拖拽漏发请求的事件补齐见[右键与拖拽追补](../findings/bank-rightclick-drag-feedback-20261211.md)，实际回调/请求日志与服务端接纳分别核对，未用控件显示宣称操作完成。个人已保存包的图标刷新现改用当前774AF0完整原生袋图入口；776020是鼠标离开/选择刷新，未激活的包位不画图。真实模板绘制阶段有独立日志，见[个人图标追补](../findings/personal-bank-icons-rightclick-20261212.md)。个人扩展内容也需完整绘制：774EA0只处理基础组；SDK现在对原生4B6FF0/4B6CD0解析的扩展真实记录补完整774AF0内容图标/交互刷新，并在客户端库存忙时跳过，见[扩展内容追补](../findings/personal-bank-extension-content-20261212.md)。账户页原生袋位归服务器存储处理。旧18.0.1.58血条残影桥接仍仅适用原哈希，没有把旧地址直接改名为当前版本。

本地SDK桥接在当前Impact样本的入场/首次视图登录回调后，对齐顶部血条未初始化的损失显示层。完整game.bin哈希与work运行root通过后，只处理“浅色层仍是默认满条且未启动受击/淡出”的初态，调用原生UI函数对齐实血比例并隐藏残影；不写真实HP，不改游戏主程序或服务器HP消息。已有HP变化/原生动画/样本不符时跳过；有界UI等待结束即撤销timer。新桥接及独立副本已准备，下次完整退出并通过登录器启动后生效，真实图形重登与随后受击/回血待验。现场读数、MCP链与交付边界见[血条初始化记录](../history/research/impact/hp-hud-login-ghost-20261018.md)。

客户端UI在Native_Login返回后会清SDK登录标志，因此桥接在同UI线程消息循环延后回调；服务端先发登录ready才触发客户端SDK消息8。副本连接端点、运行目录和账号绑定不满足时拒绝回调，不使用旧固定token。

记住密码默认由用户选择；成功认证后使用DPAPI CurrentUser保存本机密文并绑定区分大小写的账号。切账号、取消保存或无法解密时清理密文；日志不输出密码、票据或保护数据。界面设置及配置仅存忽略文件。

## 界面与故障边界

直接登录界面、界面拆分与DirectInput启动修复按新报告维护；旧ctypes/脚本测试、渲染检查和历史成功启动只说明各自构建。真实注册/登录/SDK回调、冷启动与返回登录后的重新鉴权按当前构建独立验收，不能由截图或进程存在推定完成。

SDK当前/旧样本地址不合并为通用地址，.57历史地址仅在归档保留。协议见[登录角色](../protocols/login-characters.md)。


## 依据与验收

源码、定向验证、运行发布与客户端验收分别按[模块状态](../project/status.md)登记。下列原报告保留样本、地址、算法、日志、失败和批次范围；本页不替它们新增验收。

- [launcher-direct-login-ui-20261015](../history/implementation/tools/launcher-direct-login-ui-20261015.md)
- [launcher-directinput-startup-20261015](../history/implementation/tools/launcher-directinput-startup-20261015.md)
- [launcher-server-startup-wait-20261009](../history/implementation/tools/launcher-server-startup-wait-20261009.md)

2026-12-12：允许从启动器再开独立客户端；检测到在用副本时使用独立session目录，避免覆盖运行文件。重复登录提示由固定18.0.1.63 SDK的选角错误回调处理本地60000/60001/60002；首次提示留选角，二次进入才接管，旧端保存退出后弹框说明账号在别处登录。完整保留52项原生回调及前缀，修复早期八项截断导致日志回调跳空闪退。用户已确认本轮功能并授权发布，原失败及最小复现见[记录](../findings/bank-sort-duplicate-login-20261212.md)。
