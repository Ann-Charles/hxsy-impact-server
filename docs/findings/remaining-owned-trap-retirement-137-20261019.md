# 137双枪陷阱：反向子根的准确召唤物退场

本批针对node130实际`51212`周期子图失败补公共源码。原生137仍是失败证据：没有重跑、构建、部署、服务操作或业务PG操作，不能把下面源码当作陷阱效果已通过。角色2971原释放证据为epoch8/v175、Confirmed=true、OwnerPresent=false；本次没有fresh PG复查。

## 当前资料与实际失败

规范库为`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`，以只读方式按原始`client_key`查询，先核`source_tables/source_layouts/field_dictionary`。本批原值分别保存在`work/tmp/remaining-pistol-trap-retirement-137-current.json`和`remaining-pistol-trap-retirement-137-descendants.json`。当前C表是客户端资料；以下公共执行策略不冒充准确官服S端算法。

| 来源 | 当前表SHA-256 |
| --- | --- |
| C_Spell.ini，87列 | `23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6` |
| C_Enchant.ini，63列 | `86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa` |
| C_Biology.ini，71列 | `75e1bcb532d425b0120c242ba8b58f352a1259629d69ecc21709f95b27a23b06` |

实际原件在`work/logs/20261019/remaining-pistol-traps-and-fifo-left-137/`。Map实例`6869ede348254e818eeb863262c28c3b`的stdout原行805记51904实际Buff，809起连续`area-child-rejected effect=51212 target=0xC0000357 biology=47941 reason=fixed-emitter-self-retirement-source-unqualified`。先前[through133前缀审计](../history/validation/remaining-map-node130-background-prefix-through133-20261019.md)只读到原行404；137发生在其范围外，不改写旧前缀，也不能继续把旧前缀的零fault用于当前整场景。

| 完整原值链 | 作用及本次定位 |
| --- | --- |
| Spell51904 target1，root51904/300t；Enchant51904宏2077 `(0,38001,0,0,0,7)` | 公共level-group创建实际type8陷阱；level88为Biology38088，category6/AI10001 |
| 38088出生51211、51954；51211 kind1/flags32/period10，7001 `(4,0,4,51212,0,0)` | 真实陷阱为周期施放源，caster中心半径4敌方接收者；该段未改 |
| 51212 kind2/flags98560，1999 `(51201,0,1,0,0,0)` | 使用实际C_Spell51201；其target4/action2011/root51201，保持C_Spell来源 |
| 51201 kind2/flags4096，1081 `(100,51200,0,0,0,0)` | 既有1081明确交换参与者：敌方成为child caster，陷阱成为child target |
| 51200 kind1/flags2199712，唯一1092六参数全零 | 退场目标为准确陷阱实例；旧1092门只接fixed-emitter自体，错误拒绝这一完整图 |
| 51201另三1082→51207/60t、51208/60t、120599/60t | 原控制、周期健康/命中跟进及属性图仍按原完整资格处理；没有跳过任何根来令退场通过 |
| 51905→38188出生51213→7001/51214→1999/Spell51202 | 同类另一实际trap路径；51202周期伤害/属性根没有1092，不强加寒霜陷阱的退场行为 |

51207为2055控制；51208为3001 `(-166,-166)`及7004；120599为2042/2050。它们与退场同处原批图，但本次没有宣称DOT、控制、51954/51952反馈或护盾效果通过。全库1092还包含kind2、非零参数、多宏等其他类别；新分支不放开这些情况。

## 公共候选与准确提交

保留既有fixed-emitter自体资格和出口。新增分支只允许完整的“当前1999实际调用→该Spell完整root中的100%单一1081反向child→纯kind1零参数1092”链。7001的原始0时长经既有decoder变为direct(-1)，51212和51200没有真实instance，不能虚构其ParentInstance。本次在原area-child队列带上实际51211出生根instance/slot/caster，direct执行栈记录准确当前program；同一detached Work的1999 trace保留这些准确来源。最终核对trace直接父51212、51211真实出生根instance及当前periodic command、同一trap incarnation、原51904 lifetime-owner instance。没有按51904、51200或任何职业/模板ID放行。

场景签发并在world proposal再次核对不可变proof：实际出生且存活的Biology、type8、stationary、非follower、category6、实际effect-summon placement、准确incarnation、原真实player lease、同Runtime、相同source effect和lifetime-owner instance、仍在寿命内、未预约/退休。foreign caster不提供拥有者，也不能取得其他宠物或玩家的退场权。proof不成立仍返回可定位诊断。

`ActorReserved`只拒绝不同于当前`executingMapReservation`的准确operation；原reservation的inspect/Install已进入此scope。因此本次preflight和Install再次资格不会因自己的reservation误拒，也没有放开其他operation。area provenance及trace新增字段为internal并显式JsonIgnore；Runtime引用也显式不序列化，不改变既有公开trace结构或产生循环对象输出。

world提交调用现有`RetireOwnedSummon`，共用HP死亡、IsToolRemoval及无奖励出口；没有直接删除actor、篡改owner、取消1092或伪造战斗结果。固定emitter继续调用`RetireFixedEmitter`。退场与本次原根/HP/world动作沿既有同一提案提交，不额外重发伤害、扣盾或创建PG结果。

## 本次交付和待实际验证

源码为`CandidateCombatEffectProgram.cs`的internal proof、`CandidateCombatEffectRuntime.cs`的1092委托、新增`CandidateCombatEffectRuntime.EmitterRetirement.cs`、新增`SharedSceneOwnedTrapRetirement.cs`以及`SharedSceneWorldEffects.cs`的proof校验/原出口接线。未修改宏Factory、OwnedSummon Catalog/handler、InheritedChildLifetime或原角色数据。

本次只完成修改文件diff与来源/资格静态核对；没有编译或运行。下一节点需在同一保留真实账号上确认：真实type8出生及完整源；51212实触发后准确陷阱只退场一次；命中/DOT/控制/反馈各自的真实帧和HP；无重复周期fault；其他trap无额外1092；普通宠物/foreign实例/过期源继续被拒。多接收者的现有area-child队列逐个结算，源退场后不会继续接受该源后续排队输入，尚未证明同一次陷阱触发对多目标的完整官服语义。失败137保持原事实，整场景稳定性与C/D/E Boss均未因此通过。
