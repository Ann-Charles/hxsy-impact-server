# 工作区与在用文档目录

五服务职责以[架构契约](multi-service-deployment-plan-20261014.md)为准；本文只维护文件位置，不承载模块部署流水。在用文档只从project/modules/protocols读取，阶段材料统一由history检索。

## 文档结构

```text
docs/
├─ README.md                 # 在用文档总导航
├─ catalog.md                # 在用/历史完整索引
├─ project/                  # 现行架构、开发、持久化、资源及文档规则
│  └─ status.md              # 模块最新状态唯一汇总
├─ modules/                  # 每业务一份当前说明，不追加逐轮日志
├─ protocols/                # 当前Impact格式、消费者与结构化RMI资料
├─ history/                  # 固定样本、旧方案、实现/测试/部署和失败原文
│  ├─ architecture/          # 被替代架构方案
│  ├─ research/              # Impact / V15 / AzerothCore证据
│  ├─ implementation/        # 按业务分组的阶段实现
│  ├─ validation/            # 测试、审计、压力及失败
│  ├─ deployments/           # 运行切换和部署记录
│  ├─ records/               # 入口/约定/状态及整理沿革
│  └─ snapshots/20261016/    # 本次改正文前的完整版本
└─ findings/                 # 工具/研究新批次落稿入口，定稿后归档并整合当前说明
```

架构/复用/交付只各有一个现行来源；模块算法/流程在modules，原生字段在protocols，阶段源码/验证/部署与原失败在history。同样本长清单仅作按需资料，不复制成在用模板或运行定义。新增结论仍可由既有工具写入findings，模块交付时按文档维护规则整合，不能长期积成第二份当前方案。

## 当前服务端源码
```text
src/server/
├─ Shared/
│  ├─ Impact.Service.Contracts/    # 身份、完成值及角色/场景纯值
│  ├─ Impact.Persistence.Contracts/
│  ├─ Impact.Service.Transport/
│  ├─ Impact.Service.Hosting/
│  ├─ Impact.World.Operations/   # 有界共同提交、参与者与退休账本
│  ├─ Impact.Client.Protocol/      # 外部帧、RC4和纯codec
│  └─ Impact.Gameplay.Core/        # 共享算法、Catalog、业务codec与存储适配
│     ├─ Domain/                  # 可复用角色/场景算法，只有实际应用持权威
│     ├─ Scenes/                  # 场景构造/技能适配/发布器及typed跨域视图
│     ├─ Protocol/
│     └─ Persistence/             # Catalog/Store/Archive适配及待纯化PG原语
├─ Hosts/                         # 五个薄宿主入口；Archive现PG执行仍在其宿主
│  ├─ Impact.GatewayHost/
│  ├─ Impact.LoginHost/
│  ├─ Impact.GameHost/
│  ├─ Impact.MapHost/
│  └─ Impact.PersistenceHost/
├─ Services/
│  ├─ Impact.Gateway/              # 外部连接、路由和物理输出
│  ├─ Impact.Login/                # 认证/票据，账号存储远程Archive
│  ├─ Impact.Game.Runtime/         # 无DB的角色来源值、依赖域和公平FIFO
│  │  └─ Commands/
│  ├─ Impact.Map/                  # Tick/AI/战斗/AOI/掉落及真实场景预约
│  │  ├─ Runtime/
│  │  └─ Transport/
│  └─ Impact.Game/                 # 角色生命周期及资产业务唯一应用
│     ├─ Characters/              # 创建/列表/选人、业务服务与公共出口
│     │  └─ Business/             # Zone 纯业务规划；共同完成后由 Map 输出
│     ├─ Transport/               # 真实Gateway route明文入口
│     ├─ Composition/             # Game启动、唯一资产权威与角色接线
│     ├─ Scenes/                  # Game/Map固定资产提案、决定及退休适配
│     ├─ SceneCompatibility/      # 仅旧组合宿主的已有适配，现代Game不启用
│     └─ Legacy/                  # 仅旧薄宿主启用的本地HTTP/认证适配
└─ Compatibility/
   └─ Impact.Server/              # 只保留旧Program，反向复用Game
```

现代Game不创建/Tick场景，Map唯一维护实时状态，Archive当前PG执行在PersistenceHost；Core仍有兼容PG原语，不能称纯值库。SceneCompatibility/Legacy仅供旧薄组合宿主，旧exe反向复用Game，不和现代宿主并行取得同一角色权威。各自交付与未纯化部分读[状态](status.md)。

## 可提交与本地产物

| 路径 | 用途 |
| --- | --- |
| src/server/ | C#/.NET8共享库、五宿主、业务服务、PG结构/迁移及兼容层 |
| src/launcher/ | WinForms及Windows x64 C SDK回调桥 |
| src/tools/ | 客户端资料、PG显式工具、GM与Service.Manager |
| scripts/ida/、scripts/dev/ | MCP查询及项目辅助脚本，常用命令统一Taskfile.yml |
| tests/、config/ | 测试源码、既有历史夹具及不含凭据的模板；后续测试使用开发库真实持久数据 |
| work/samples/、work/database/ | 按版本/完整SHA登记的不可变样本及原位IDA数据库 |
| work/exports/、work/captures/、work/logs/ | 原始MCP/导出、抓包、日志/崩溃/验证证据 |
| work/build/、work/runtime/、work/tmp/、work/cache/ | 构建、独立运行副本/忽略配置、临时和可重建缓存 |
| work/runtime/sqlite/ | 当前静态SQLite、历史兼容夹具及历史业务快照/WAL/SHM/journal |

业务/商城PG目标、密钥、服务build pin和运行选择只存在忽略配置，Archive持业务PG凭据/池，其它服务持端点和最小授权。当前是开发库，schema是职责边界，不按连接文件名字另造测试环境；不默认GUID测试schema、全库复制或每次备份。测试直接在该库创建真实持久账号、角色及业务数据，不同账号分配不同职业，复跑复用并保留库存和进度；不使用夹具或自动删除收尾，正常断线、权威释放与提交确认仍走公共链。

客户端定义只读同一规范SQLite，按client_id/client_key查Catalog。业务运营目录/配置使用PG公共入口，不重新导入旧JSON种子或复制静态CSV/JSON为并行来源。导入/语义字段规则见[资料库](client-reference-database.md)。

官方安装目录`F:\GAME\hxsy\AuraKingdom_Impact`由官方更新器维护；客户端修改仅在授权work独立副本。大资源junction不作为更新入口。已登记样本不覆盖，更新客户端另建快照；`work/database/gamebin`及正在打开的数据库保持原位，不移动/覆盖/关闭。

根目录只保留入口、约定与工具配置。本地二进制、数据库、凭据和原始产物不进Git；每提交文件上限512KiB。既有夹具代码、数据、辅助工具和历史证据保留，不因本次约定调整删除，也不继续作为后续测试的数据准备或自动清理入口。开发/部署/集中测试统一见[交付约定](server-reference-policy.md)。

项目文件大小预算为70 GB十进制，60 GB提醒；快照、旧构建和备份的保留及清理入口见[容量约定](workspace-storage-policy.md)。

原始阶段说明、相反旧结论和失败/验证上下文保存在[整理前完整版本](../history/snapshots/20261016/project/layout.md)，不继续作为当前执行步骤。
