# 公开服务端参考资源调查

日期：2026-10-08。状态：公开发布、实际下载与静态文件完整性已确认；运行行为及包内独立构建号待验证。

用户本轮授权下载其他版本服务端作为基础业务参考。研究目标仍为Aura Kingdom Impact / 源神启动
18.0.1.58，当前game.bin SHA-256为
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
旧版业务设计和资料只能提供调查线索，不作为当前协议字段、消息编号或属性语义的确认依据。
本轮为公开网络与文件调查，未进行IDA分析，没有新的代码地址/RVA结论。

## 已确认的公开发布

| 资源 | 原始发布与版本 | 内容及本轮可见范围 |
| --- | --- | --- |
| [Yokohiro V15](https://forum.ragezone.com/threads/aura-kingdom-v15-yokohiro.1229786/) | 2024-06-19，V15 | 首帖列出虚拟机、服务端、Bins、数据库备份和客户端；下载链接需论坛登录。未见游戏服务端源码发布证明。 |
| [Dulgan Ultimate Installer](https://forum.ragezone.com/threads/aura-kingdom-ultimate-server-installer.1233612/) | 2024-09-18，明确V15.001.01.16 | 作者说明游戏文件未改，重写安装及启停脚本；推荐Debian 11，使用PostgreSQL。公开脚本仍可读，包含独立服务端压缩包的MEGA地址。 |
| [国内V15/18职业一键包](https://t.paijishu.net/thread-19605-1-1.html) | 2023-08-04，帖子标称V15、18职业 | 发布者标出魔枪、撼魂弦、幻龙偶、御神鞭。论坛“游戏源码”分类不能证明包内有源码；链接需登录。 |
| [Jangan AKAP/Impact](https://forum.ragezone.com/threads/akap-aura-kingdom-allure-of-the-past-impact.1256826/) | 2025-12-07开发帖，后续2026更新 | 作者自述完整自行实现的兼容服务，正文介绍开发与运营；本轮没有看到公开服务端/源码下载，不能记为已流出的Impact端。 |

公开文件汇总仍将可用服务端按V3/V7/V15列出，见
[Released Files](https://forum.ragezone.com/threads/aura-kingdom-released-files.1204666/)。
同帖017.001.01.38位于Publisher Client分类，MikuLauncher V18位于Custom Launcher分类，
均不证明公开的V17/V18游戏服务端。

[2026-09-18的V17 leak帖](https://www.elitepvpers.com/forum/aura-kingdom/5378116-aura-kingdom-v17-source-code-leak-sql-db-setup.html)
现正文仅剩单个字母并已关闭，没有可核验资源。
因此本轮能核实的公开服务端基线最高仍为V15；这不证明全网绝无更高版本的私人文件。

## 内容升级包的线索

[藏宝湾2026求助/讨论帖](https://iopq.net/forum.php?mobile=1&mobile=no&mod=viewthread&simpletype=no&tid=17141687)
提到“18职业、觉醒135级、强化+30”及52GB改包；这是用户报告和售卖线索，
尚无包内原始版本、二进制哈希及完整性证据，不能据等级上限判定高于V15的引擎版本。
帖子的发布时间、最后回复时间与实际服务端构建时间分别处理。

## 取得与核验

优先选择Dulgan作者[公开仓库](https://github.com/MrDulgan/AKF)的
[fullinstaller.sh](https://raw.githubusercontent.com/MrDulgan/AKF/main/fullinstaller.sh)。
安装器版本号属于工具版本，不能作为游戏构建号；仓库提供管理脚本，不是游戏服务器源码。
脚本只下载归档供文本检查，不执行。作者公开的压缩包链接为：

<https://mega.nz/file/z6AyGIaA#1OXGc4amedlwtNvknc-KC9im_B9nh0FeXO1Ns51Fvr0>

原始下载、元信息与临时核验材料存放于
`work/tmp/public-server-reference-20261008/`，完整核验后已将样本归档到
`work/samples/aurakingdom-v15-server_ff7e039fe330/`。
公开脚本已取得：40,541字节，SHA-256
`35733d99638f060d6a1355557eb464b5035b9c4bc2585f7afb7711aa77961b0d`。
匿名MEGA API已返回有效对象；文件名属性解密为`hxsy.zip`，大小358,542,037字节，约342MiB。
整包下载成功并通过MEGA MAC和2,400项ZIP CRC检查；压缩包SHA-256为
`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`，
总未压缩大小1,678,082,095字节。没有执行安装脚本或包内程序，没有导入SQL备份。
归档的`metadata.json`、`archive-summary.json`和`zip-entries.json`记录来源、时间、
校验与各文件清单；各服务端模块SHA-256也记录于摘要。
未找到明确版本文件，V15.001.01.16仍来自作者发布说明，不能冒充包内字段独立确认。
压缩包是否实际可下载、版本与文件完整性，以匿名接口及下载后静态检查为准。
论坛资源页[263.5KB的V15数据库备份](https://forum.ragezone.com/downloads/aura-kingdom-v15-db-file.52/)
匿名访问明确显示无下载权限，本轮没有绕过该权限。

## 包内已确认内容

| 路径 | 实际检查结果 |
| --- | --- |
| `hxsy/Data/db/` | 包含S_Ai.ini、S_Biology.ini、S_Spell.ini、S_SpellFormula.ini、S_Enchant.ini、S_DropItem.ini、S_Mission.ini、S_Item.ini及商城等资料。尚未逐字段解释。 |
| `hxsy/Data/scene/` | 866份直接.ini文件，另有其他文件和目录项；文件数不能直接当作可运行地图数。 |
| `hxsy/SQL/` | FFAccount.bak、FFDB1.bak、FFMember.bak，头部均为PostgreSQL SQL文本备份。 |
| GatewayServer、TicketServer | ELF、32位x86，未运行。 |
| LoginServer、MissionServer、WorldServer、ZoneServer | ELF、64位x86-64，未运行。 |
| C/C++/C#/工程源码 | 本轮扩展名清单未找到，不应称为可直接编译的服务端源码包。 |

## 对本地服务端的参考顺序

先核对服务端资料、场景事件和数据库结构，再研究缺失的业务行为：

- 生物/AI、掉落与刷新：查看S_Biology、S_AI、掉落表及场景事件是否齐全。
- 技能/buff/装备强化：核对S_Spell、S_Enchant等资料与处理顺序，未知规则保持待验证。
- 任务/副本：查看条件、触发、生成、完成与奖励事务，尤其客户端资料中缺少的服务器侧条件。
- 持久化：查看角色、物品实例、任务、邮箱/商城等表的关联与事务边界。

文件存在情况见上表；具体字段、事件、算法及其与Impact的对应仍待验证。
同名定义必须以原始client_id/client_key和字段语义比对，不能按行号/自增ID直接拼接。
当前规范资料库仍为`work/runtime/sqlite/impact_client_18_0_1_58.db`，
不得把旧版整表导入覆盖、或建立与当前资料库并行的业务定义来源。
