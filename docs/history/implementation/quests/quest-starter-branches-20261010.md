# 后续职业任务接取修复（2026-10-10）

## 实际阻断与当前资料

**已确认**：用户确认第一个任务交付正常。运行日志
`work/logs/20261010/local-server-134145-863.out.log` 的13:48:46记录角色2交付3227，
状态1、经验109；随后点击NPC10219回到普通对白，没有收到后续任务的59378接取请求。
只读业务库显示该角色职业mask1048576（bit20），3227已经完成，武器110196已经装备。
阻断在服务端开窗资格预检：未配置职业身份，接取发装备、关闭其他职业分支及RewardBuff缺少消费者。
不能把没有接取请求解释为客户端确认无效。

当前证据均来自规范资料库 `work/runtime/sqlite/impact_client_18_0_1_58.db`：

| 当前任务/资源 | 当前定义 |
| --- | --- |
| 3233 | 前置3227 done、If_CheckWeapon20；NPC10219接取/交付；赠送110196×1，关闭其他20个职业分支；目标EquipItem110196；奖励XP109、金币10及113197×1 |
| 3261 | 职业bit2的同族任务；武器110178；用于第二职业定向验证 |
| 3234 | 接取NPC10219、交付NPC10213；职业任务完成OR前置；击杀40323、40324各1只；XP302、金币11、10534×5 |
| C_Enchant113197 | Kind1、Flags4096、Period0，唯一宏1076参数2/26，其余0；说明为装备武器获得技能快捷列 |
| S002/event26 | 类型5、条件1；脚本 `Event_If_Level 1 1 0` → `Event_SpellOn 0 0 0` |

任务库列10为接取NPC，列17为交付NPC；原实现仅按列17建立关联，导致3234在接取NPC找不到。
职业任务的原始ID和装备品质均从当前Catalog读取，保留999级条件，没有绕过未开放职业分支。

当前game.bin SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，基址`0x140000000`；
packageindex：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`；
C_Mission：`47c1e0726f7f0eabf9c2e0d33d10ada3a607edb650de24d7c6116191cf3696a0`；
S002来源193：`7377611ffc4979b98ab05a0fd929a26ab20156c1db19fb9c1d4c14e4d6e2ee40`。
当前MCP13336先检查端点及输入身份，补核对快捷栏u64写入/读取链，原件在
`work/exports/18.0.1.58_21b311448cd9/quest-next-20261010/identity.json`、`hotbar-source.json`。

## V15业务参考

两个端点分别先执行 `ida:check -- --port 13338/13339`，核对实际模块、基址和完整哈希，均为只读MCP。
MissionServer SHA-256：`b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b`；
ZoneServer：`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`；基址均`0x400000`。
以下是**V15样本已确认的控制流**，不作为当前Impact线格式或结构布局证据。

| 模块/地址 | 读取结论及原件 |
| --- | --- |
| Mission MC_IfCheckWeapon `0x550EA0`、FMSCheckApproval `0x470D60`/比较点`0x471156` | 构造1<<职业索引，与executioner主职业WeaponType[0]比较；不是查已装备武器。`check-weapon.json`及前批`quest-lifecycle-20261010/mission-0x470d60.json` |
| Mission MC_AcceptCloseMission `0x558340`、TC_FMS `0x55D2E0` | 接取关闭列表任务为disable状态5，恢复仅把5改回0；不登记done。`accept-close.json`、`mission-fms-execute.json` |
| Mission MC_RewardBuff `0x551820` | 产生GiveBuff命令。`reward-buff.json` |
| Zone DecodeEffectCommand `0x8B46C0`/分支`0x8B5FC7` | 宏1076映射ItemTriggerEvent并取两参数。`zone-cmptext.json`、`zone-1076-disasm.json` |
| Zone CEC_ItemTriggerEvent Init `0xB13BA0`、Execute `0xB13CE0` | 图/事件打包为触发键，传给Mission事件类型8。`item-trigger-init.json`、`item-trigger-execute.json` |
| Mission TC_Event_SpellOn `0x55E5A0` → Zone TC_SpellOn `0x8F8CA0` | spell_on命令发送无正文ClientPutOnSpell。`mission-spellon-execute.json`、`zone-spellon-exec.json`、`zone-spellon-type.json` |

除特别注明前批文件外，原件均在
`work/exports/v15-server_ff7e039fe330/quest-next-20261010/`。探索中错误地址、类型查询失败及无结果不作正面证据。

候选流程：`检查主职业和前置 → 同事务赠送合格装备/关闭其他分支 → 按装备快照重算目标 → 交付XP/金币 → 113197触发当前S002事件26 → 填充已知技能快捷栏`。
本地同一SQLite事务的原子性沿用项目策略，不归因于V15跨服GiveBuff成功应答。

## 当前实现与边界

- `QuestStarterEffects`复用当前物品定义、ClientItemQualityCatalog、CandidateNpcEquipmentCreation，创建合格品质/耐久实例。未知品质家族仍整任务拒绝；资料资格在同一只读快照内缓存，避免NPC每次重复查询分支列表。
- `If_CheckWeapon`默认提供当前持久化主职业mask，无需先装备赠送武器。装备目标仍读取真实装备。
- `AcceptCloseMission`当前只支持未接取分支：保存类型化ProfileJSON `QuestDisabledMissions`，禁止再接取；不伪造Completed、不发未经映射的状态5。任一目标已有任务记录则整笔回滚。类型化属性保证装备/成长重写Profile后保留。
- `RewardBuff`只映射上述瞬时1076→合格当前事件→SpellOn子集。按已有ClientSkillCatalog获得职业已登记、达到等级的kind2技能，以当前已确认type6/u64格式填充主栏空槽，保留玩家现有栏位、避免重复；状态、XP和快捷栏同事务提交，提交后发已有S42299。这是**Impact候选快捷栏策略**，不是V15槽位顺序或当前无正文PutOnSpell消息已恢复。
- NPC关联同时记录接取/交付身份；未接取按StartNpc、已接取按FinishNpc查找。成功库存操作和NPC开窗前重算装备/物品目标，支持Active↔Ready。
- 会话串行处理前后消费SharedScene真实死亡journal，仅本人直接击杀、以incarnation持久化去重。入场跳过旧journal，接取前死亡也保存收据，不在接取后重放；后台延迟死亡于下一条会话请求消费。组队/共享归属另待实现。

没有新增业务库迁移，没有代玩家接取、完成任务或改写在用角色记录。
S13039仍仅kind0；中间目标数量的kind1显示、S18443全量集合、NPC头顶标记、循环/共享/选择奖励及其他Buff家族仍待实现或验证。

## 定向验证

最终编译：`work/logs/20261010/quest-lifecycle/quest-next-build-09.log`，0警告/0错误。
最终测试：`quest-next-final-directed.log`，任务组、快捷栏、经验成长、死亡journal四组PASS；未运行全量check或全量测试。
本模块RMI67/532/534及对应工作台说明更新后，`quest-next-rmi-directed.log`的RMI注解定向组PASS；仅3227交付登记客户端ConfirmedSubset，新增职业链仍pending。

任务TCP夹具覆盖3227既有链；职业mask1048576的3233、mask4的3261均经NPC窗口接取、赠送当前品质武器、真实穿戴请求、Ready、交付、20个其他分支禁用、技能快捷栏提交和重复交付拒绝。
随后在StartNPC10219打开并接取3234；当前资料所需两个击杀目标进入Ready并发kind0状态，接取前、他人及重复死亡不重复计入。
隔离测试先前失败由“固定猜品质0”“超时前重复查20分支”“把原始脚本40323 1 0误写成10只的夹具断言”引起，修正资料断言/查询缓存后通过；未通过放宽业务资格绕过。

**原生客户端验收**：3227交付由用户和13:48运行日志确认，仅此范围登记ConfirmedSubset。新职业任务链、即时技能快捷栏UI、3234目标显示/实际交付仍待更新服务后实机复测，TCPPASS不替代该验收。

## 本地运行更新（14:21—14:22）

必要编译包含最新共享源码；在四组定向PASS后从隔离构建目录复制独立运行快照，核对保存的旧PID/命令行和runtime目录后停止旧服务。未覆盖公共build目录、未执行数据库迁移或修改角色任务。
新PID46576，DLL `work/runtime/server/da2b2f3ced464a93b4d7f078a82b9ef0/Impact.Server.dll`，SHA-256
`ae97f29db940cb66caaa1aee0946dfb14397357024a90a99de376ccbab6fbccf`。
启动日志 `work/logs/20261010/local-server-quest-142139-123.out.log`，stderr为空；14:22完成预热，6545/6546/6547/6548均由该PID监听，命令行指向同一独立DLL。
最初16秒探测窗口不足，保留 `quest-next-runtime-ready.json` 的原始未就绪结果；复核成功另记 `quest-next-runtime-verification.json`，不把初次超时登记为成功。
运行更新已完成，需用户重新登录后点击NPC10219复测后续任务；未作Git提交/推送。
更新后的只读核查仍为角色2仅3227 Completed1/revision3、职业mask1048576、无禁用分支，后续任务没有被测试或更新脚本代操作。

## 后续复测：延迟与数量（14:29以后）

角色1在新运行副本正常接取并交付3261、接取3234；首只40323已入库，因缺kind1数量通知而未显示。后续已补齐共享缓存、自动后续开窗、周期死亡消费、当前MonsterKilled kind1及重登恢复，见[延迟与数量修复](quest-flow-latency-and-kill-progress-20261010.md)。上文“kind1未支持/下一玩家请求消费”是本批交付时点，不代表最新实现。
