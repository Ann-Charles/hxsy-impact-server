# 本地服务端运行更新（2026-10-10 21:39）

## 已确认

用户本次要求更新正在运行的本地服务端。原进程 PID34436 使用20:45构建，晚于该构建的物品使用、箱包及资料读取改动尚未进入运行副本。本次从当前工作区重新构建服务端，未另做静态资料读取重构。

- 独立构建：`work/build/runtime-update-20261010-2138/`；0警告、0错误。
- 新进程：PID37700；运行副本：`work/runtime/server/33029908ad81408ab4f438ea3ce9844b/Impact.Server.dll`。
- DLL SHA-256：`0e4dc21c3c8e11324b73f41e4ff7c7a3bd5a9a625d02abaf7b2e7673670ee975`。
- 使用当前规范SQLite资料库 `work/runtime/sqlite/impact_client_18_0_1_58.db`；业务库仍为 `work/runtime/sqlite/impact.db`。
- 当前客户端 SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；资源索引 SHA-256：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。

## 验证及记录

仅执行6个已注册定向组：完整资源行身份与重复键、物品使用能力路由、装备箱创建与静态选择、原生箱包网络与重连、公共Buff显示生命周期、业务库迁移与回滚。全部通过；没有运行全量检查或全量服务端测试。编译前后构建输入摘要一致，运行副本与测试构建DLL哈希一致。

运行更新前核对旧PID和运行状态文件；停止旧进程后备份业务库，再启动独立副本。更新前业务库已经是schema16、31表，本次没有新增迁移。启动健康、四端口归属、stderr及业务库前后摘要以 `work/tmp/runtime-update-20261010-2138/runtime-ready.json`、`database-verified.json` 为验证记录；构建与定向输出也在该目录。

一致备份：`work/runtime/sqlite/backups/runtime-update-20261010-2138.impact.db`。新进程日志：`work/logs/20261010/local-server-213909-267.out.log` 与对应 `.err.log`。实际最新运行身份以 `work/runtime/local-server.json` 为准。

21:39:42核查健康为ready，6545至6548四端口均由PID37700监听，stderr为空；业务库schema16、31表的结构和数据摘要前后完全一致，quick_check及foreign_key_check通过。备份SHA-256：`fe09de6f7f03d90429af6049bc6e4d27bb9dd3802d73e816ef2f554b1250197a`。

## 待验证

重启会断开原游戏连接，需重新登录。启动检查及上述定向组通过不代表所有模块或客户端画面已经验收；箱包、Buff图标等实际表现仍按各模块实机记录判断。
