# 登录后顶部血条浅色残留：当前定位

## 修复交付：本地SDK桥接的登录显示对齐

本批已实现并构建`src/launcher/Impact.LocalPlatform/local_hp_hud.c`，由既有SDK的`Native_EventLog_EnterMainScene`与`Native_FirstViewLogined`导出安排一次有界UI线程初始化。不是服务器改血、额外HP包或游戏代码hook；game.bin和官方资源未改动。最新源码/发布范围以本节及模块正文为准，以下早期“未修复”条目保留研究时序。

同一当前样本远程MCP重新预检/核对完整hash、模块与base，新增证据在`work/exports/18.0.1.58_21b311448cd9/hp-ui-fix-20261018/`：`1401F1710`动态解析SDK入场导出，`1401F25C0`来自`14040EC40`的MigrationDone；`1401F2610`在同一流程初次视图登录分支调用FirstViewLogined。native world/self getter ABI也独立核对。修复通过现有扩展回调承接，不改game.bin机器码、IAT或vtable。

UI消息循环100ms timer最多等60秒，找到准确MiniInfoCharacter vtable、校验原生actor当前/最大HP读数与可见进度已一致，并跨一次消息循环确认HP未变化。只对两个损失层仍为默认1.0/alpha0.5、start/fade均0的状态调用当前原生`140CCF830`使其跟随实血进度，再以`140F593C0`将state3透明度置0。若已开始真实受击/淡出、HP变动、控件/资料未就绪、页不可读、超时或样本不同，跳过而保留原生行为；无无限轮询。只读actor当前/最大HP，不修改任何actor数据或业务存储。损失层的后续普通受击计时仍归原生控件处理。

边界保护：要求本地运行root与进程当前目录一致，启动时使用Windows BCrypt核对game.bin文件完整SHA-256为本文当前样本后才允许访问这些RVA；对象按每次入场重新解析，不复用上一进程地址。日志只记录是否对齐/跳过原因，不记录账号、票据。DLL只由登录器放进work独立运行副本，官方SDK/资源和不可变样本不变。

验证与交付：MinGW Windows x64 `-Wall -Wextra -Werror`编译通过；独立实际加载新DLL，两个SDK导出均存在，非匹配主进程安全跳过，不调用原生地址的最小验证通过。未新建账号/角色夹具、未编译测试项目或执行回归。首次验证仅PowerShell位置变化未改变进程cwd，日志检查失败；该原输出留在会话，产生的两行日志已移入`work/tmp/hp-ui-build-verify-20261018/first-attempt-process-cwd.log`，纠正进程cwd后复验通过，根目录未保留日志。构建脚本采用bcrypt系统库，Task的bridge构建切到现有pwsh，避免Windows PowerShell签名策略拒绝执行，不修改机器策略。

首轮桥接SHA-256 `495eed0f69695d40af9cdca5541afb53747adc95255a74146b94ec23ec2ca360`，已通过既有准备脚本生成`work/runtime/client-local-495eed0f6969/`完整独立副本，复制DLL哈希一致、game.bin仍为原完整hash。用户当前进程PID42088仍加载旧副本，未强制退出、注入或覆盖已加载DLL；下一次完全关闭游戏并通过登录器启动会按新桥接哈希选择新副本。旧登录器可直接使用新构建，无须改认证配置或重启五服务。非满血重新登录、满血/死亡、返回选人和随后受击/回血的图形客户端验收待新副本实机，不宣称已经通过。

最终发布又收紧运行路径：除root/cwd相符外，要求root为work/runtime/client-local-*、实际主程序路径恰为该root/game.bin。通过公共 `uv run --frozen task launcher:bridge:build` 重建，最终桥接SHA-256 `ed857c14204c18580c0e2cb073092eb035fa5b6a747722aa3b203435b1b9ceb5`，当前待启动副本为 `work/runtime/client-local-ed857c14204c/`；前一副本只是本批中间产物并保留，不是当前发布目标。最终构建及复制DLL哈希一致，game.bin仍与原样本相同；只修改原生显示层的边界保持。

## 状态与范围

用户截图显示HP1638/1769，反馈右侧浅色段一直不缩回；进一步明确重新上线登录后出现，其他场景尚未观察。尚未取得本轮重新登录后、第一次实际HP变化前的运行控件状态，因此不能将首次初始化遗漏直接宣布为已确认根因。未修改服务端HP、协议或客户端，未构建、启停或部署。

## 当前Impact证据

- 样本：Impact18.0.1.58，模块game.bin，imagebase140000000，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。远程MCP `192.168.1.9:13336`预检与实际模块/base/完整hash核对通过。所有分析结果均来自该端点，未连接V15或直接读取IDB。
- S53742桥`1404100C0`先调用actor属性增量虚槽344，随后对自身派发MiniInfoCharacter事件1004；该UI不是完全缺少刷新入口。
- MiniInfoCharacter工厂`14057CC80`构造`14062B240`，vtable`1414D8FA0`，注册位置`140581087`；事件handler`14062E5B0`的1004分支调用`140630960`。
- `140630960`使用当前HP/最大HP比值调用进度控件`140CCFAB0`，和HP数字展示共用actor来源值；按actor data+76选择三种同族血条。`14062B5E0`为其绑定`/bg/hp`、`/bg/hp2`、`/bg/hp3`并安装6535计时回调`1406308F0`。
- 进度控件`140CCECE0`建立state0本体、state1未显示背景、state2 LostBar、state3 LostImage；state2/3是独立显示层，不能将其缓存比例误当服务器当前HP。
- `140CCFAB0`对下降比例启动损失计时；对非下降比例只在达到state3历史比例等条件下重置。`140CD0230`约保留1秒后调用`140CCF8C0`，再淡出state3；`140CCF830`清理计时并让state2跟随实血比例。
- `140F593C0`设置widget+328的透明度；`140FAEA70`设置widget+952的进度。浮点时钟`1417470F8`由本地`14022ADA0`/`1400D6B60`推进，不能直接归因World绝对UTC秒精度。

## 本地实际控件只读检查

仅对现有`work/runtime/client-local-310af9bd915f/game.bin`进程PID41828使用OpenProcess(QUERY_INFORMATION|VM_READ)/ReadProcessMemory，不写进程、不注入、不关闭客户端。文件完整hash与上述样本一致；实际ASLR base `7FF780130000`，按MCP确认的RVA读取UI注册表，确切MiniInfoCharacter对象vtableRVA为14D8FA0。辅助探针留在`work/tmp/hp-ui-readonly-20261018/`，不是新的测试账号、夹具或后台监控。

当前已发生过HP变化的会话中：

| 项目 | 只读结果 |
| --- | --- |
| 本地时钟 | 两次间隔3秒采样正常递增，另有有界30次/秒采样 |
| 可见血条state0 | 0.830978，alpha1 |
| 同血条state2 | 0.830978，alpha0.5，与state0相同 |
| 同血条state3 | 历史比例0.8456755，但alpha0，已经淡出 |
| 控件start/fade/alpha | 均0，没有正在等待的损失计时 |
| 其他两种血条 | 父控件不可见，其初始state2/3=1不应当作当前可见层残留 |

这些结果确认此次采样时可见受击层已经淡出，不能证明截图发生时也是同一状态，也不能据此否定用户重新登录后的现象。初始化首次比值从默认0上升到非满血比例，而state2/3仍保留默认1且未触发下降计时，是当前待验证假设；需要重登后第一次受击/回血前采样后再确定修复位置，不能通过假满血、假扣血或多发HP增量来掩盖显示。

## 原件与失败记录

所有MCP请求/结果、实时比例和可见性采样在`work/exports/18.0.1.58_21b311448cd9/hp-ui-20261018/`。`job19.json`在预检TCP阶段超时，未进入工具查询；`console19.log`保留原失败。没有可用远程主机重启控制工具，未假称重启；一次有界复检远程自行恢复。已重新核对远程身份后用`job19-recovered.json`接续。本地仅预检成功，未在本地读取分析结果、未混用两端证据。最初uv默认cache/temp拒绝访问，通过进程级`UV_CACHE_DIR`及`TEMP/TMP`指向work恢复，不修改机器设置。

## 待复现

真实持久角色非满血退出/重登后，在第一次受击、药剂或自然恢复前读取state0/2/3、透明度、计时与可见资格；随后只做必要一次实际HP变化，观察是否自行恢复。也核对满血重登及切图/选人返回，但不新建夹具或清理真实账号数据。图形客户端验收尚未完成，本批没有修复或测试通过声明。

## 用户重登后补充采样：已捕获残留

用户明确告知已重登、尚未吃药或受击且浅色段仍在；本次请求仅为读取。重新核对进程为PID42088，同一独立运行路径，ASLR base `7FF6EFD60000`，MiniInfoCharacter vtableRVA仍14D8FA0，未复用旧进程地址。读取仍只申请QUERY_INFORMATION/VM_READ，无写入、注入、客户端重启或服务端变更。

原件`live-relogin-before-health-change.txt`：本地时钟303.166→306.1831，间隔约3秒；当前可见血条state0=0.8756424/alpha1，state2与state3都为1.0/alpha0.5，且本层及父层均可见。控制器start、fade、alpha均为0，两次采样不变。其他两种颜色血条的父层不可见，不能混作该残留。

**已确认**：在用户指定的非满血重新登录现场，实血比例87.56%，两个损失显示层仍保留满条100%且半透明，未启动损失/淡出计时；并非本地时钟停止，也不是只看见了底图。与前节已经历HP变化后的state2跟随实血、state3透明度0形成对照。结合当前MCP读清的初始化/更新条件，根因定位到血条首次显示时的损失层初值与实血未对齐；不把这一显示值当真实HP，不改服务器HP来消除残留。此处确认的是现场及公共控件条件，修复尚未实施，首次受击后的完整时序及满血/切图边界仍待验证。
