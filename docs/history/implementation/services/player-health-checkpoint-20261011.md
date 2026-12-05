# 玩家HP内存提交与合并保存

2026-10-11。用户明确要求取消逐次血量写库，并核对V15参考。当前源码已将生产Zone玩家HP提交改为场景内存权威，公共死亡／归属／HP通知仍即时生效，SQLite保存由独立任务合并处理。没有部署或重启运行服。本地策略和V15证据分开记录，不把旧版地址、协议或定时参数当作当前Impact证据。

## V15已确认的处理方式

独立MCP为`http://127.0.0.1:13338/mcp`，开始前执行`uv run --frozen task ida:check -- --port 13338`。实际模块ZoneServer，ELF64、base`0x400000`，SHA-256为`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。下列地址均为该样本VA，RVA=VA−base。

| 入口／地址 | 已确认的行为与边界 |
| --- | --- |
| `CCharacter::GetHurt@9C8E80` → `ILifeEntity::GetHurt@A3D4A0` | 普通伤害在实体内存的`+140h`扣HP、夹零及返回死亡；不是逐刀调用SavePlayerCharacter。复用[完整HP提交证据](../../research/v15/v15-hp-damage-healing-reconstruction.md)，本批另核查全函数调用列表。特殊保护与回调不能扩大为全部无数据库副作用。 |
| `CCharacter::GetCure@9C4590` | 按上限修正实际治疗量并写实体内存HP，没有自身SQL保存步骤。表现和HP同步由上层处理。 |
| `SavePlayerCharacter(character)@88DB10` | 完整汇编读取当前`+140h`HP和MP、位置、flags等，构造`Update PlayerCharacter ... hp = ...`命令，先发更新再发`Flush All`。 |
| `SavePlayerCharacter(character,fields)@88F4C0` | 按空格分隔的字段列表构造局部更新，并调DBAgent命令；不是每次普通受伤必经的入口。 |
| `CDBAgent::Command(id,text)@87EBC0` | 通过`MissionServerConnection`构造命令网络事件，调用`CMSTCPConnection::ComposeOutput`，没有在这个Zone入口等待数据库提交回执。连接缺失时有直接退出分支，不能称为有可靠提交确认。 |
| `CPCInterface::OnClose@5714B0`，call`571579` | 连接关闭时调用完整角色保存，含HP。 |
| `SaveDBBeforeEraseCharacter@608A60`，尾调用`608AB2` | 保存效果及移除角色前调用完整保存；`+160h/+164h`与HP/MP还有比较修正，字段语义未读清，不移植此修正。 |
| `CCharacter::Revive`，call`A00E65` | 明确传`hp flags`局部保存。 |
| `CCharacter::Die`，calls`9D6CFD/9D6D10` | 保存`survival_ghost`后FlushAll；不能把这个局部字段保存写成“死亡时必然完整保存HP”。 |
| `CCharacter::GainExp`，calls`A05DB0/A05DC3` | 升级链保存等级、经验与生命并FlushAll，详见[成长证据](../../research/v15/v15-base-growth-reconstruction.md)。 |

**V15待确认**：本次只研究ZoneServer。Mission／DBAgent侧实际SQL提交、缓存／合并机制、定时保存周期及可靠确认未展开，不能宣称V15每秒落库或每次FlushAll就是磁盘同步。可直接参考的是“在线HP内存提交，与存档命令分离”。

原件：`work/exports/v15-server_ff7e039fe330/health-persistence-20261011/`，含每个MCP job、原始JSON、函数完整汇编、直接调用和xref；反编译失败以同MCP汇编补读，没有读本地IDA数据库或绕过端点。

## 当前Impact的实现

当前Impact仍使用现有场景实体、公共伤害计算器和HP出口；没有更换协议、宏映射、技能参数或资源库。生产`ZoneSession`绑定`ScenePlayerCombatAuthority.BufferedRuntimeAttributes`，普通攻击、怪物技能和周期伤害／治疗提交的回执首先代表**场景内存接受**。`SharedSceneInstance.CommitHealth`统一标记最新玩家HP，覆盖伤害、治疗及临时上限到期的夹限。

`PlayerHealthCheckpoint`每个角色会话保留最新不可变actor快照、已保存HP和变化版本。HP观察不取数据库写者锁；多次变化合并成最新绝对HP，不保存或重放伤害命令。写库期间即使HP回到旧的已保存值，也保留这一最新状态；旧批次确认只能推进保存基线，不能删除更晚的变化。

用户随后明确血量存档无需精确，优先保证在线HP正确，因此取消最初的每秒保存默认策略。`LocalServer`的独立保存任务默认只重试已退休会话的失败最终保存，不定时保存在线角色。关闭期间每5秒读取内存配置并检查退休队列；没有待保存的退休角色时不打开HP数据库连接或事务，在线角色的最新HP仍留在内存。配置启用非零周期后才定时保存在线角色。

`CharacterCombatStore.FlushPendingHealth`对符合保存范围的脏角色分批，每批共用一个连接和事务，复用事务内`CommitHealth`的角色归属、持久MaxHP、缓存及预期HP校验，只用`json_set`更新CurrentHp，保留未知JSON字段和临时属性的持久基线。一个角色资格无效会保留诊断与待保存状态，其他合格角色仍可保存；SQLite busy/locked使该事务整批回滚，保留最新值等待下轮，不回滚场景HP、不重抽范围／暴击、不重发已提交死亡或伤害。

| 本地运营参数 | 默认／范围 | 来源 |
| --- | --- | --- |
| `HealthCheckpointMilliseconds` | 默认0：关闭在线定时保存；非零100..3600000ms，例如300000ms为5分钟 | 现有业务库ServerRuntimePolicy，GM运行配置可改；不是V15周期证据 |
| `HealthCheckpointBatchSize` | 每批256角色；1..4096 | 同一运营配置与revision快照；每轮处理当时捕获的全部脏角色，超过一批会继续分批 |

旧schema21配置JSON缺少这两项时用默认值，无需改schema。本次只读核对本地`work/runtime/sqlite/impact.db`：两项均未写入，更新源码后自然采用关闭默认值，没有修改运行库。若其他库已显式保存非零周期，需通过原GM配置入口设为0，启动不会覆盖已保存的运营配置。新配置经原GM API、范围校验、revision和重载链进入同一快照；保存任务在下一计时边界应用新参数。

## 必须同步保存的边界

公共`TryCommitPlayerHealth`／武器属性提交、复活、普攻／施法资源回调及Fury档位重算，在持有场景gate时先checkpoint，随后原业务事务按最新HP运行。持久回执更新保存基线，之后临时上限引起的真实夹限仍排队保存。GM副职业的直接持久化入口也先checkpoint。此类业务事务仍可能同步写库；没有把扣物、耐久、经验或奖励改成延迟交易。

下线／切图共用Zone销毁：停止连接视图，完成原清理后保存最终HP，再退休会话队列。失败会记录并将退休队列留在主机供后台重试；新会话读取角色Profile前必须完成旧队列checkpoint，失败则不能用旧HP进入游戏。旧会话退休后不能再次观察或覆盖新会话。正常关服在连接清理结束后再做最终保存尝试；进程崩溃、断电或关服时数据库持续不可用仍可能丢失最后未保存HP，不能称为逐次持久。

无恢复计划或尚未到期时，`AdvanceRecoveryAsync`直接返回，避免空药水推进先触发HP同步屏障。真实药水恢复的日程、防重复执行和消耗事务保留。

同步屏障会受数据库锁等待影响；纯战斗HP接受和通知不因HP批次锁等待而停住。关闭在线定时保存后，异常退出可能恢复到较早的HP；准确的在线伤害、治疗、上限及死亡状态不依赖存档新鲜度。装备资格、资源、Buff存档和奖励等其他SQLite路径仍有独立成本，见[其余高频访问审计](../../validation/sqlite-high-frequency-write-audit-20261011.md)。本批没有宣称整个战斗完全不访问数据库，也没有做实际多人吞吐压测。

## 定向验证与交付状态

`server:health-checkpoint:check`只登记本模块及直接相关链路。核心真实SQLite验证覆盖：30次HP变化合成一个角色最终值、多角色同批、未知字段保留、数据库锁住时三段真实自动攻击仍更新HP与日志、busy回滚、保存期间的新值和回到旧值、无效角色隔离、真实HP事务前同步、死亡唯一事件与复活屏障、退休队列保存及旧会话拒绝。

9组模块验证通过：HP合并、3001/2217、自动攻击、药水事务、玩家普攻资源、炮职业连续TCP、原生复活、Fury联测、配置迁移/API。随后无到期恢复短路及配置新字段补了API、药水TCP、连续技能链的定向验证，共10个不同直接相关组通过；最后三组日志为`health-checkpoint-last-tests.log`，前九组为`health-checkpoint-module.log`。编译0警告/0错误，16个修改生产文件的指定reuse通过。原持续回血错误的“伤害专用保存”入口已改为公共HP保存，保留伤害专用API拒绝正向治疗的契约。

同批仅修复两个直接阻塞项：旧迁移夹具未去掉schema22场景传送表；在途自身技能分支的Buff绑定缺少空值拒绝。没有改迁移生产schema或为某个技能放行。相关构建与验证日志在`work/logs/20261011/health-checkpoint-*.log`及前序`runtime-health-save-*.log`。未跑全量检查、未部署、未重启或实机验收。

关闭默认周期的后续定向验证：连续30次退休队列检查不保存在线HP、不丢弃内存状态；退休最终保存不带上其他在线角色；数据库写锁下在线伤害即时执行且退休队列检查无需HP SQL。另核对缺字段旧配置默认关闭、GM API启用5分钟并设0关闭及范围拒绝。HP组通过日志为`health-checkpoint-disabled-tests.log`；配置夹具首轮修改JSON触发revision后未重载，修正夹具并通过`health-checkpoint-disabled-tests-r2.log`。最终编译为`health-checkpoint-disabled-build-r2.log`（0警告／0错误），4文件reuse为`health-checkpoint-disabled-reuse.log`。只验证HP与配置两组及4个修改生产文件，不重复全量或前批所有联测。
