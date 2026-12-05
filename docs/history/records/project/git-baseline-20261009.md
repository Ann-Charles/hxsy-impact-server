# 首个 Git 基线与远程仓库

2026-10-09 用户授权代为提交并推送到以下远程仓库，替代此前禁止代为提交的约定：

`ssh://git@81.70.30.100:2222/a784502165/hxsy.git`

远程名为 `origin`，首个基线分支为 `main`。此次操作前仓库没有任何提交，
`HEAD` 指向尚未产生提交的 `main`，因而 Codex 创建工作树时出现
`fatal: invalid reference: HEAD`。首个实际项目提交用于建立可检出的基线。

提交内容为源码、工具、测试、配置模板和整理后的文档。`work/`、虚拟环境、构建产物、
本机配置、凭据、SQLite 数据库、客户端样本、IDA 数据库及原始抓包继续排除。
SSH 私钥和本机密钥选择仅保存在现有本机 SSH 文件与仓库本地 Git 配置中，不进入提交。

## 基线检查记录

`uv run --frozen task check` 已执行。提交保护、Python lint/格式、C# 格式、配置语法、
GM 构建、登录桥接构建及前置辅助工具测试通过；服务端回归出现两项失败：

- `ClientModelActionCatalogTests.VerifyCanonicalActions`：当前归档 KFM 覆盖数量或完整解析断言失败。
- `NpcInteractionTests.Session`：会话测试读取期待的消息时出现 `Sequence contains no elements`。

全量入口因此返回失败。原始日志保存在
`work/tmp/initial-commit-check-20261009.log`；此记录不将基线视为全量回归通过或实机验收完成。
被该失败中断的后续检查已独立执行并通过：登录器测试、密钥搜索测试、抓包解密自测及转储读取自测。
登录器和密钥搜索日志分别保存于
`work/tmp/initial-commit-launcher-check-20261009.log` 与
`work/tmp/initial-commit-capture-check-20261009.log`。

提交期间继续发生的业务编辑保留在工作目录，首个基线采用已暂存的项目快照，
不覆盖或回退后续未暂存修改。
