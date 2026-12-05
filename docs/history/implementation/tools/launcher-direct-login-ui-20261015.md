# 本地启动器界面与直接登录（2026-10-15）

用户要求优化本地启动器 UI，并取消登录时自动启动服务，改为直接连接已有登录入口。

## 当前实现

- 主界面改为深蓝品牌区、浅色登录区，统一青绿色主按钮、字段边框、留白和标题层级。
  登录按钮、客户端目录和运行记录按操作顺序排列；注册窗口使用同一套样式。
- 增加密码显示/隐藏、处理状态和进度反馈；操作期间禁用输入与重复提交，失败后恢复。
  账号变化时清空密码、关闭密码显示，沿用原有 DPAPI 密文清理及账号绑定行为。
- 登录和注册直接请求 `http://127.0.0.1:6545/api/accounts/login` / `register`。
  删除 `EnsureServerAsync`、服务脚本调用及原 20 秒服务就绪轮询。`--launch` 复用相同
  登录流程，不启动、构建、部署或管理服务。
- 无法连接时按 HTTP 客户端既有 3 秒超时给出明确提示，不尝试代启动服务。
  客户端准备仅允许 `prepare_local_client.ps1` 和 `client_endpoint.ps1`；服务生命周期
  仍由独立管理器负责。
- 保留密码认证后保存配置、一次性票据、SDK 延后回调与 `game.bin EasyFun` 启动链。
  本轮未修改 SDK 桥接库或服务端、未调用服务管理命令。

## 文件与必要检查

生产源码为 `src/launcher/Impact.Launcher/` 中的 `LauncherForm.cs`、
`LauncherForm.Layout.cs`、`LauncherAppearance.cs`、`LocalAuthenticationClient.cs`。
现有测试中的“启动后台服务”场景改为“拒绝服务管理脚本且不产生启动标记”，待集中执行。

- 启动器增量编译成功，零警告、零错误。使用公共中间产物及私有输出
  `work/build/launcher-ui-20261015/`，没有编译测试项目或服务端。
- 使用不含真实账号/密码的临时工作区，将真实 WinForms 主界面与注册窗口离屏渲染为 PNG，
  检查 96 DPI 下输入框、按钮、日志和窗口布局，无裁切。预览程序只渲染界面，不发认证请求。
  图片和辅助程序位于 `work/tmp/launcher-ui-preview-20261015/`。
- 使用 UI/UX Pro Max 文档中的层级、对比度、焦点及按钮状态指引；本机该技能未附带
  `scripts/search.py`，检索后采用手工桌面设计，没有生成或声称存在 CLI 设计系统结果。
- 已尝试指定四个生产文件的 `server:reuse:check`，检查器以“Not a server source”拒绝
  登录器路径，因此该项不适用，不记为通过；没有为此扩大或修改公共检查器范围。
- 修改文件格式检查通过，静态核对剩余脚本调用只有客户端准备和端点恢复；生产登录器内
  不再包含 `local_server.ps1`、`EnsureServerAsync` 或服务就绪轮询。

## EXE 更新及验收边界

已正常关闭旧启动器窗口，复用完整新构建更新公共 EXE 并重新打开，未终止游戏或服务进程。
入口仍为 `work/build/Impact.Launcher/bin/Debug/net8.0-windows/Impact.Launcher.exe`，
新窗口 PID 9876，DLL SHA-256
`C3D174B069BC227A37C9AC8C74E6EF3DE7EA4FABA80D0B3595AAF4AF17399399`。
没有传入 `--launch`，用户可在新版窗口自行登录。

未执行模块回归、全量检查或真实账号认证。以下待集中测试/实机：已有账号登录、新注册、
服务离线/超时后的恢复、DPAPI 记住密码与账号切换、密码显示开关、`--launch`、
客户端准备及最终游戏入场、键盘顺序和系统 125%/150% DPI。
