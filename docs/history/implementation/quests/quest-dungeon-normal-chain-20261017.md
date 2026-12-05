# 副本正常击杀、护血与后继任务闭环（2026-10-17）

## 范围与结果

用户明确要求先不更新，继续处理1001引用、护血阶段及正常击杀到奖励/后继。本批只改源码、直接相关最小复现和文档，未停服、复制运行文件、迁移或修改真实角色。共享工作区其它在途修改保留。

已撤销原28/29为NPC交互钩子的错误推断，补出生动作候选；7022从持续护血改为到阈值后撤销本实例、执行原End与子效果。正常玩家普攻击杀、原死亡事件及其后续世界动作、任务Ready、返回规划、领奖与后继接取的组件复现通过。真实RPC共同完成、行走路径、原生连续演出及重登恢复仍待集中测试/实机。

## 来源与证据层次

- 当前规范库：`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`，通过既有Catalog读取原client_id/client_key；无并行运行定义或单ID放行。
- Impact `game.bin` SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，base `0x140000000`。
- package index SHA-256：`f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。
- S622来源SHA-256：`5a4b01b90216720dfc71557ba0c51b33509cbd52b87871ebc3820b5cf350726b`。
- 本批原始研究输出：`work/exports/quest-dungeon-chain-20261017/`；前批原件继续保留。decompile失败、ASM输出截断不能当完整函数已读清。
- 历史参考ZoneServer SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`、MissionServer SHA-256 `b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b`，base均`0x400000`；相关地址仅追溯该样本，不充当当前字段/协议/官服算法证据。后续遵守[V15停用约定](../../../project/server-reference-policy.md#v15参考停用-2026-10-17)。

当前C资料不是准确S端定义。本批没有将未知SQL列、字典状态升级为confirmed；动作字段映射与护血消费策略属于说明依据的服务端候选。当前S25361的读取与路由另有独立Impact证据。

## 1001不是可执行交互根

前批把原28/29的`203/1`、`1001/1`误归为交互事件，甚至为NPC3建立点击203的来源。此推断错误；同号C_Dialogue1001的存在也不能证明消费者。

历史布局`CBiologyDBO::GetAllRebornMonsterInfo@0x880FA0`将原28加载为info+0x80整数向量，原29加载为+0x98模式。`CNC_ZM_ZoneServerRebornMonster::Execute@0x8233C0`的`0x823BD0..0x823C4F`取向量首值，`0x823BE5`读motion_id，`0x823BE7`调用`CKfm::GetMotionEndTime(int)`；原件`zone-tailvector.json`。这支持动作列表/模式候选，不能据此给当前SQL确认命名。

当前S25361 reader`0x14112A4B0`、handler`0x141170D00`、桥`0x140410300`：actorId在object+32、u16 action在+36；201..203调用`0x140471280`，其它生物动作调用`0x14045F120`。原件`impact-action.json/.txt`。普通动作还需当前模型动作登记。

处理结果：

- 删除前批本聊天新增的错误`SharedSceneNpcScriptProduction.cs`及Map调用，不因点击生成203/1001。
- 原28单动作、原29模式1且模型/原生特殊动作合格时，传递IdleMotion，AOI出生后发送S25361；正在移动或战斗不覆盖。
- 其它列表/模式记录`spawn-motion-list/mode`定位诊断，EventId为0，不冒造同号图。
- 真正203根是“重新进入3244NPC”：S622入口root1在3243已完成分支触发203→Resume5。与NPC3点击无关。

## 护血消费与阶段End

前批将7022实现成持续存在的HP下限，导致1%阶段使首领无法自然死亡。

本地候选策略：正伤害跨到当前最强阈值时，先固定本次HP结果，再在同一Detached Work中移除达到阈值的原效果实例，执行公共Cleanup/End，并按原命令产生阈值子效果。End产生的新护血不追溯改变已经固定的本次HP；下一次伤害才进入新阶段。更强阈值不让较弱阈值提前消费。取消提案不改变运行实例；重复提交不再执行End。删除已无用途的HealthFloorChildren侧表。

参数沿现有7022解码：mode1按最大HP百分比取下限（最少1），其余已接受模式沿当前编译器的固定下限，不加本副本或某个效果ID例外。该策略不是V15 CEC_HPLimit四参数算法，也不宣称官服一致。

当前资料同类记录包含15个7022定义（97578、97850、101063、101065、101168、113181、113190、113237、113267、113291、113297、130146、130317、130318、140038）。本次执行验证的是81→41→1链、29%阈值子效果与实际S622的1%来源，并非这15个效果所有附属宏均已实机验收。

**生产来源区别**：113190的End接113237，113237接113267；当前S622首战205实际授予113267。未找到S622生产113190的来源，所以没有为了三阶段演示给实际首领注入81/41效果；它们只用于同类生命周期复现。

## 正常来源到后继任务

新增`QuestDungeonNaturalChainTests`及Story组件驱动，使用当前场景、玩家普通动作与等级/属性入口：

1. 实际`TryBeginPlayerOrdinaryAttack`/`DispatchPlayerOrdinaryCombat`，自然首战授予1%护血，继续普攻直至真实终结cut；不对首领调用TryDamage/脚本Kill、不修改HP。最后一轮621次普攻（次数受运行随机决策影响，不作数值期望）。
2. 死亡记录保留真实KillerLease/RewardOwner，原201仅一次；`PlanOwnedDeathsMemory`使3243 Ready，重复死亡不再记数。
3. 从真实生产队列捕获、共同完成消费原前缀，沿生产`MapSceneEventProgression`及实际Map预约执行38个有序步骤。包含201→2/202/206、群体113299经1076产生256、后续3/6/7/9、221/207清理、113290跟随62004出生、256原定同图落点。脚本55715清理是原图动作；首领55712始终由玩家普通终结cut击杀。
4. 同图位置使用真实`ValidateMapBusinessChange`/`InstallMapBusinessChange`入口，不混用客户端移动报告的速度/距离门。真实gateway2/root101条件成立，取其原S002目的地，经`SceneTransferStore.PlanMemory`产生角色传送。
5. 返回NPC按当前3243 FinishNpcId10221取得S002真实布置及NPC incarnation/距离权威，走`GameQuestBusiness`窗口和操作：3243领奖、真实属性/经验变化及原事件出箱，重复旧窗口交付拒绝；3244提供/接取Ready并保留原事件出箱。

驱动只替代RPC投递、Game/Map共同协调器和物理行走；不是五服务实网通关。gateway入区位置由夹具安排，未证明碰撞/导航可达。PlanMemory通过不表示已执行跨图票据、到达或存档。后继原事件出箱通过不表示3244全部剧情已运行。

原17生成器无当前Resume来源，303..308为关闭的倒数事件且要求17开启；保持原条件和状态，没有为验证出口强行激活。真实普通出口采用gateway2/root101。NPC20518/26655与归还NPC10221不按名称别名替代。

## 执行记录

必要增量编译：测试工程及其实际依赖，最终0警告/0错误。未全量check、全量服务端测试或新全库巡检。

- `quest-dungeon-chain-4.log/.err`：三组选2过1失败。公共事件组的81/41/1/致死、Abort/重复、29%子效果、多玩家、援军/跟随物，以及传送准入组通过；新Story因夹具错用客户端MovePlayer报告替代服务端同图传送而失败。保留原失败。
- `quest-dungeon-chain-5.log/.err`：改用正式Map位置入口后，正常链通过；无运行服务修补。
- `quest-dungeon-chain-6.log/.err`：增加重复领奖拒绝检查后正常链通过，原201/256和38步骤成立。其它两组实现未改变，复用前述通过结果。
- `quest-dungeon-chain-reuse-3.log/.err`：8个修改服务端源码轻量reuse通过。首次TEMP权限失败、第二次误传测试目录（检查器只接受src/server）原日志保留；未确认新语义字段，因此无--database升级检查。
- 测试入口：`server:quest:dungeon:normal:repro`、既有`server:quest:dungeon:repro`与`server:quest:transfer:repro`，均运行已有构建，不附加部署或全量测试。

源码修改包括生成器候选/资格、场景呈现传递及出生出口、效果护血实例生命周期、移除错误Map交互源；测试注册和模块正文同步。改前在用文档保存在`docs/history/snapshots/20261017/quest-dungeon-normal-chain/`，前批错误推断及失败原记录不覆盖。

待集中测试：跨进程固定来源及共同完成、延时中断/重登、真实出生动作/电影/音效/屏幕、实际出口寻路/跨图到达、连续任务交付，以及其余7022定义附属宏的完整场景。**未运行更新；没有完整客户端通关验收。**
