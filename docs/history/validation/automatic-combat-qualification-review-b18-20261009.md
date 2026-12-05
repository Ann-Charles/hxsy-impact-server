# 自动普通攻击资格独立复核：B18

> 2026-10-09 文档校正：资格检查限定B18快照。后续[B23](../implementation/combat/four-request-chain-b23-20261009.md)已有玩家请求及主武器成功子集，[B26](../implementation/combat/quality-combo-combat-adaptation-b26-20261009.md)消费已映射装备词条；完整当前算法与实机动画仍未由这些候选证明。

日期：2026-10-09。只读审查根代理本轮自动攻击接入，并用当前 canonical 与生产
`ZoneSceneRuntime.CreateSharedScene` 独立复核。**42 个普通 AI 中，32 个取得自动攻击候选 profile；
另外10个保留巡逻但被候选 NoAttack 标志排除。338个非type5实例没有AI或自动战斗profile。**
已发现的公开 profile 工厂缺少自身 type5 门控问题由根代理修复，本报告与最终诊断均使用修复后源码。
本次未发现剩余阻断问题。

## 范围、身份与产物

本次审查：`SceneAutomaticOrdinaryAttackProfile`、`SceneOrdinaryAiProfileFactory`、
`SharedSceneAutomaticCombat`、`SharedSceneOrdinaryAttack`、`SharedSceneInstance`、
`ZoneSceneRuntime`、`ClientSceneCatalog`，并核对 host timer、ZoneSession 的 owned persistence 接线、
`CharacterCombatStore` 与相关定向测试。本子任务没有修改这些生产文件、测试或 Program，没有IDA读取、
启动live服务、游戏或HP事务，也没有执行全suite。新 runner/helper 仅存于 work。

当前 Impact `game.bin` SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；
当前 packageindex SHA-256：
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
本次没有新访问IDA；当前身份由生产只读目录校验与[已冻结B18动作证据](../implementation/scene/kfm-action-registry-b18-20261009.md)提供。

唯一静态来源是 `work/runtime/sqlite/impact_client_18_0_1_58.db`，查询前后完整 SHA-256均为：
`41ba1538a37999c8bde9571279b287083c1de7e41d459f8380a41eb80e73c0e6`。
reader/catalog校验game、packageindex、core schema5及已有模型扩展；不存在额外JSON运行表。

新独立诊断仍放同批目录 `work/exports/18.0.1.58_21b311448cd9/kfm-action-registry-b18-20261009/`：

- `automatic-combat-qualification-review-v2.json`，SHA-256
  `cdc6ca5b91023307b8c3a972c467598b027bea847046e3474140f2ee40692211`。
  包含输入DB前后hash、来源记录、七个生产源文件hash、全部42AI和另11个type5原placement/source row、
  实际保留的profile、动作/KF引用/sequence index、hit切片和明确暂缓原因。
- `automatic-combat-qualification-crosscheck.json`，SHA-256
  `a40f48eb5c54dd8065b4cc7f5cefda9891007a6c813d8d1050fc9ebc6495b105`。
  与根代理最终 `automatic-combat-b18-20261009/scene-audit.json` 作逐placement与动作ID比较；
  根审计SHA为 `cfae6b128972021dd52be0385f30d4cf8b2ca1eb30443f9a9db8c2b1b18a41de`。
- 初版 `automatic-combat-qualification-review.json` 是同资格的初步诊断；v2补齐AI缺项原因和候选flags，
  最终引用以v2为准，未覆盖初版。

原先冻结的 `kfm-action-registry-b18-20261009/evidence-index.json` 和主动作报告均未修改；
本次新文件不宣称已经收录于那个MCP完整性索引。

## 生产实例与资格闭合

独立 runner 使用只读 `ClientSceneCatalog.GetMap(2)`，调用生产 `CreateSharedScene`，再以固定时间0取得
共享 snapshot。为避免用平行工厂代替生产结果，诊断只读反射实际 retained Entry.Placement，
读取其中的 `AutomaticCombatProfile`，与公开计数逐项比较。反射只用于 work 下验证程序。

| 当前S002范围 | 独立实际计数 |
| --- | ---: |
| typed source placement | 459 |
| 基础出生实例 | 391 |
| 暂缓 | 68 |
| type2静态 | 38 |
| type3静态 | 300 |
| type5出生 | 53 |
| 普通AI | 42 |
| 自动攻击候选 | 32 |
| 候选动作总数 | 64 |

两份审计不仅总数相同：42个AI的placement集合、32个自动候选集合及各自的动作ID全部精确相同。
根代理的五分钟独立生产审计同时显示type2/type3移动0、自动profile0；本runner只核时间0资格，
不把该五分钟观察说成自己重跑的结果。

32处自动候选全部为当前type5，具有同一选定模型来源的KFM registry以及1020/1120的唯一匹配
Motion hit/end时间线。以下ID均为S002原placement key，只作可复核清单，不用于生产白名单：

| 实际NIF/Motion model key | 原placement key | 数量 |
| --- | --- | ---: |
| m021 | 35,36,71,72,73,74,213,214 | 8 |
| m025 | 31,63,64,209 | 4 |
| m030 | 34,37,69,70,201,212 | 6 |
| m035 | 29,30,59,60,61,62,210,211 | 8 |
| m067 | 32,33,65,66,67,68 | 6 |

每处都只得到正1020、1120两个动作，没有1220/1320、替代家族或虚构hit。候选interval实际为1.8、3.1或3.2秒，
原hit时间、十分之一秒截断和预算缩放均在诊断中保留。来源仍是当前KFM原payload与同模型Motion，
最终属性/间隔/伤害公式使用独立V15候选，不能把这些秒数宣称为Impact原生服务端的已确认公式。

42AI中另10处暂缓自动攻击：

| 原placement key/source row | Biology key | 原Biology flags（hex） | 当前候选排除 |
| --- | --- | --- | --- |
| 168–171 / 890–893，187–191 / 894–898 | 21827–21835 | `0002080000106EF0` | NoAttack（mask `0x200`） |
| 436 / 1115 | 48365 | `0003808200110A93` | NoAttack，同时NoMelee（mask `0x8000000000`） |

这些flags的原始当前64位布局已映射；NoAttack/NoMelee的业务含义仍明确按V15候选解释。
它们仍有普通mode3路线并可巡逻，profile暂缓不改变出生或巡逻资格。

其余11个type5原本没有普通AI，因而也没有自动profile：140、200是mode0；352–354为mode2；
361为mode1；363、365、369、371为mode4；367为mode2。m316另缺可用hit/end，n419只有1/2/201动作；
这些静态资料缺口不能令特殊route变成普通route，也不能回退到1020。

## 已修边界与控制流审查

最初只在 `SceneOrdinaryAiProfileFactory` 与生产Runtime保证type5；
公开 `SceneAutomaticOrdinaryAttackProfile.Create(definition, ai)` 接受外部已构造的有效ai时，
没有自身type检查。根代理已在该入口增加 `LocalSceneInteraction.FromDefinition(definition).Type == 5`。
修复后的独立canonical探针使用原有效placement29定义，只改变原列11；type0、2、3、13即使传入有效ai
也全部拒绝，type5继续通过。根代理另有空/unknown等合成回归，本runner没有冒充执行那些测试。

本轮确认的接入契约：

1. **资格独立于出生。** Runtime先执行原source生成决策，再建立ordinary AI与自动profile；
   NPC/type2物件不因可受击、带路线或存在KFM而获得AI。未知生成条件、寿命、初始activation暂缓仍为68。
   `ModelActions.Source == MotionModel.ModelResource` 将已选模型与registry绑定，缺字段只取消对应候选。
2. **共享一次裁定。** host timer100ms调用共享dispatcher；Snapshot/AOI不制造目标或伤害。
   当前目标只来自内部实际提交伤害形成的被动threat；没有主动scan资格。起手选择一次动作并裁定一次total，
   miss保留首cut，普通hit均分加最后余数，每次dispatch至多一cut，不在晚tick循环扣全部HP。
3. **每cut保持能力验证。** UpdateActors使source死亡、离开范围、target死亡/换lease/cache revision或返程时
   旧PendingAttack失效；exact plan、source incarnation、target token与有序slice检查防止跨实例重放。
   target还必须具备owned SQLite callback与当前Level1/Class4/provenance的typed属性缓存。
4. **提交失败不会冒充成功。** 受控store在SQLite commit前验证owner、Level、同MaxHp和expected cache，
   并构建receipt；busy/locked保留原roll与cut供重试。其它受控错误取消plan并隔离该lease。
   callback的commit后throw仍是明确不支持的契约；本次未发现受控store正常输入下违反该契约的路径。
5. **终端只观察。** 连接先同步final-minus-sent自身HP，再按sequence发journal表现，不重复每cut持久化。
   仅自身exact target lease与前后已知biology source收到S219；新view、初次appearance或截断历史不回放旧伤害。
   同观察窗口的多个cut采用合并HP同步，因此不能声称每cut网络即时成对发布或等于客户端播放时钟。

本次未发现修复后剩余阻断。32只表示**静态资料和本地候选规则合格**，不会因可见自动发动攻击，
不表示当前KF live加载、状态覆盖、实机动画/HP节奏已经验收；玩家普通攻击请求、效果/装备最终属性、
其他目标等级职业、飞行延迟及活动NPC通用事件执行仍按各自已记录边界保留。

## 本次验证

独立project位于 `work/tmp/automatic-combat-qualification-b18-20261009/`，引用实际server工程。
build-v2实际exit0、零warning/error；direct DLL execution实际exit0；之后只读crosscheck实际PASS。
日志分别为 `work/logs/20261009/automatic-combat-qualification-b18-{build,run}-v2.log`。
没有启动服务或修改SQLite，也没有重复全套检查。统一测试数、livePID/DLL和部署由根代理最终清单负责。
