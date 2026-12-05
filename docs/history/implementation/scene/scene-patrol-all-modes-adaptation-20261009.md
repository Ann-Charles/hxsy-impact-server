# 全模式巡逻候选接入

日期：2026-10-09。用户要求实现[巡逻研究记录](../../research/v15/v15-patrol-runtime-reconstruction-20261009.md)中的全部模式。
`ScenePatrolController`现支持mode0..6，生产编译、共享实例、普通AI和当前移动下发使用同一实现。
状态为“已接入待实机”；路线事件执行、联动物件实际控制和导航碰撞仍有独立缺口。

## 样本及证据

V15参考模块为`ZoneServer`，image base `0x400000`，SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
本轮先执行`uv run --frozen task ida:check -- --port 13338`，通过独立MCP
`http://127.0.0.1:13338/mcp`实际核对模块、image base和完整输入哈希。
原始输出保存在`work/exports/v15-server_ff7e039fe330/patrol-all-modes-20261009/`。
反编译selector/update分别在`0xA84955`/`0xA86217`失败，完整汇编补读265/602条；
Init反编译96行完整。未修改打开中的IDA数据库。

| V15函数/分支 | VA / RVA | 已确认业务 |
| --- | --- | --- |
| GetAllMobPatrolPoint | `0x882310 / 0x482310` | mode1追加`N-2..1`内部点；事件不追加 |
| CAI::Init | `0xA73A80 / 0x673A80` | mode0/1/4/5/6调用Wakeup；mode2/3仍依赖外部唤醒；mode4置一次移动无敌 |
| SetNewGoalPatrol | `0xA844D0 / 0x6844D0` | 已到达旧槽的事件先提交，然后推进游标 |
| selector `0xA8456C`、`0xA848B0` | `RVA 0x68456C / 0x6848B0` | mode5/6尚未到达时保留游标 |
| selector `0xA84870`、`0xA84978` | `RVA 0x684870 / 0x684978` | mode4尾部联动物件分支；无联动物件时解除一次移动无敌 |
| selector `0xA849B0`、`0xA845B8` | `RVA 0x6849B0 / 0x6845B8` | mode5游标置count并返回false；mode6钳制到count-1 |
| Roam::Update | `0xA85670 / 0x685670` | mode4/5/6移动到达免普通SleepTime休息；mode6预算150，其余巡逻900 |
| Update `0xA85962`、`0xA861A1` | `RVA 0x685962 / 0x6861A1` | mode4/5近点置arrived；mode4近点只SleepTime，其他近点SleepTime+5+rand()%5 |

当前Impact为18.0.1.58 `game.bin`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，资源索引
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
资料只读现有规范库`work/runtime/sqlite/impact_client_18_0_1_58.db`，通过既有
ClientSceneCatalog/ClientResourceCatalog按原键关联；未另建运行资料源或修改规范库。
当前路线loader `0x1411FDDF0`的XY、七列槽、mode读取和AI走跑资料沿用
[当前字段映射](../../research/impact/impact-patrol-runtime-fields-20261009.md)；移动、停止和速度消息沿用已映射的
[当前变速协议](../../snapshots/20261016/protocols/actor-movement-speed.18.0.1.58.md)。V15地址、偏移和消息编号不用于当前协议。
库内field_dictionary的巡逻字段仍为unverified，资料字典现状已记录；已有同版本MCP映射文档提供实现依据，
本次没有把候选事件/速度/模式的业务语义写成当前已确认算法。
S002原资源`data/scene/S002.ini` SHA-256为
`7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40`。

## 实现行为

| mode | 路线推进 | 到达及终点 |
| --- | --- | --- |
| 0 | 源槽顺序循环 | 正常到达休息2秒，重复/近点7–11秒 |
| 1 | `A,B,C,D,C,B,A,...`，内部逆序点保留源槽及速度 | 同普通循环；逆程不虚构事件 |
| 2 | 源槽顺序循环 | 同mode0；本地实例显式启动 |
| 3 | 源槽顺序循环 | 保留此前普通巡逻行为 |
| 4 | 向尾部单程推进 | 正常到达立即选下一槽，近点休息2秒；到尾停止，解除本地一次移动无敌，登记一次联动完成序号 |
| 5 | 已到达才推进，未到达重试原目标 | 正常到达立即推进；近点休息7–11秒并置arrived，允许重复槽继续；到尾停止 |
| 6 | 已到达才推进，未到达重试原目标，尾部钳制 | 正常到达立即推进；近点休息7–11秒且不置arrived，继续重试；不回绕、不变为mode5完成态 |

新实例保留V15的cursor0/arrived=true：通常首次选槽1，初始槽0事件先登记。
mode4/5单点路线因首次前进已到尾而直接完成；mode6单点安全钳制到唯一槽。
重复坐标不去重，mode1只扩展内部点，不复制首尾；速度与事件仍保留当前源槽身份，
不复现旧loader中坐标压缩/速度向量错配。
WalkRun0切walk、1切run，其他整数保持当前走跑状态。

控制器保存arrived、completed、running、oneMoveInvulnerable及本地联动完成序号。
时间仍用实际经过秒积分，跨段结余保留；死亡不推进，复活补刷使用新的actor/incarnation及出生时钟。
Hunt/Return不重建游标；mode5/6返回后会继续未到达的目标，mode4/5已完成路线保持完成。
纯确定循环沿用整圈快进；含事件、未知速度、重复点和特殊模式逐段推进。

`SharedSceneSnapshot.PatrolStates`提供绑定actorId/incarnation的不可变状态和最近64条待映射事件，
每条有单调序号、源槽、原始float事件候选与相对出生时间。事件在下一次选点前登记；
mode0/1/2/3重复近点不成为实际到达，不提交该重复槽事件。
此队列是有界诊断记录，历史溢出可从序号看出，不能当作已实现MissionServer事件投递。

mode4巡逻无敌与既有外部移动效果无敌分别持有；统一资格使用两者的并集。
直接伤害、普攻目标/计划、目标技能及Fury范围伤害均消费该资格；
巡逻完成只解除自身的无敌来源，不清除其他效果。未据旧位编码新的Impact标志消息。

## 生产审计与验证

当前S002五分钟只读审计：生成391处定义、393个演员，暂缓68处保持，
338处NPC/物件保持静态；巡逻和普通AI由42处增至53处，候选自动攻击profile由32增至34。
53处模式分布为mode0两处、mode1一处、mode2四处、mode3四十二处、mode4四处。
mode4布置363/365/369/371在五分钟末均完成、无敌解除、完成序号1；mode5/6由合成时钟覆盖。
巡逻定义按模式统计及布置140的初末状态见本批`scene-audit.json`。
布置140/源行817/生物40325/巡逻138实际是mode0，现已启用巡逻与普通AI，
不是本轮早期宽泛描述中的mode4，也不具有mode4无敌。

自动验证覆盖全部七种模式、往返源槽与逆程事件、重复点差异、单点尾部、
mode4免休息/无敌解除/一次完成、mode5/6返程重试、未知速度保留、
事件序号与64条上限、旧快照不变以及粗细时钟一致性。
此前依赖“mode0未接入”的非AI受伤测试改为仅在测试克隆中设置未知mode7，
继续验证战斗属性/模型半径独立于AI资格，规范资料本身保持不变。
统一`uv run --frozen task check`已通过，服务端回归无FAIL，全部后续launcher/capture等检查完成。
日志：`work/logs/20261009/patrol-all-modes-check.log`；最终文档格式检查也已通过。
MCP完整分页和原始文件SHA-256清单为本批`proof-index.json`。
本轮未重启或替换运行服，新增行为的实机效果尚未验收。

## 独立缺口

所有模式的路线选择、等待、移动和终点状态已实现为V15候选。
未知事件实际条件/效果和MissionServer投递尚未接入；mode4联动物件的当前对象绑定、控制接口
仍未映射，当前仅支持无联动物件的移动无敌解除，并保存完成序号供后续消费者关联。
当前绝对速度/停止沿用已有消息，新增一次移动无敌的客户端状态表现待独立映射。
本地显式启动不等于mode2/3外部唤醒链已闭合；导航碰撞、高度、900/150次路径预算和旧调度债
仍未实现。以上缺口不会静默套用普通循环，实机仍待验收。
