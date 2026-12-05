# 商城领取直接安装提交结果：授权异常恢复与发布

2026-10-17用户明确回答“允许异常恢复并发布”。源码、最小验证与旧回执边界见
[实现记录](../implementation/items/item-mall-direct-inventory-commit-20261017.md)。

## 操作

- 重新inspect配置、PID、启动UTC ticks和实际命令行DLL路径，核对旧Gateway14844、
  Login29716、Map6456、Game17556、Archive33636准确实例。
- 依次终止已核对旧Gateway14844、Login29716、Map6456、Game17556、Archive33636。
  Service.Manager recover-crashed all保留旧state/drain与crash-retired记录，SafelyStopped仍为false。
  原业务加密根、PG回执和归属fence不手工清空。
- 复用已完成的完整生产构建及最小验证；未重复编译、回归、备份或迁移。
  现有部署脚本刷新完整build pin、复制五服务依赖、启动。脚本最终退出0/STEP=health。
- 11:27:30核对五服务authenticated/Ready/AdmitsNewWork；新进程当前未决计数0。
  该健康计数不代表旧持久根已交付或结案。196个文件逐一与对应构建SHA256相同，
  Gateway34384拥有127.0.0.1:6545–6548监听。

## 新实例

| 服务 | PID | 实例 | 文件数 |
| --- | --- | --- | --- |
| Archive | 31784 | 1f4eb298-0e19-45e0-a181-1a94bd2272ba | 54 |
| Login | 30508 | 38c44f69-b79c-4832-989e-1e61331c9ec1 | 15 |
| Game | 37240 | 3714d579-c31a-4bec-a9b4-a95023979c15 | 58 |
| Map | 36632 | 571224ab-8b65-4e3f-85db-0280951bfafb | 52 |
| Gateway | 34384 | 4da6fa5d-5623-4fcb-ab47-c66b9fc0e0b7 | 17 |

运行Core SHA256 `8905E144FFE51BAA3823FEFAE5E0DAC6733FDD1C0E4468E17D945E1C854C3831`；
ArchiveHost SHA256 `06FFBD657417F7FA345D9EA8F1396B88EBB7A683F77E0F91957EA963C395E1CF`，
与已验证构建一致。证据work/logs/20261017/mall-direct-install-recovery-targets.json和mall-direct-install-deployment.json。

完整构建也含既有[失败业务根清理](../implementation/services/session-failed-business-cleanup-20261017.md)源码，
其原最小PG断言在本轮两组中一并通过；不由此宣布旧角色已实机解卡。
GM网页服务与客户端未修改/重启，没有对玩家补发、清订单或手改余额/背包。

正常新回执走严格提交→验证/安装Game库存和新持久版本→确认原根→库存输出，省去逐笔完整角色重载。
历史回执、确需恢复及不支持新库存补丁的业务保持原路径。
实机端到端新耗时、客户端显示/连续领取、退出/切图与GM共用路径待重新确认；不能以PG事务约0.66秒替代全程实测。
