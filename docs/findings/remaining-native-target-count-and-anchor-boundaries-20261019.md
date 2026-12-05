# 余下职业真实多目标输入与锚点边界（2026-10-19）

本节点只改tests驱动及本文，没有改product、数值、owner、注册或任何静态数据，未构建、native、PG、部署或启停。默认仍生成一个公共真实目标；可选原生分散布位见[stagger驱动](remaining-native-target-stagger-layout-20261019.md)。新增驱动随后由总负责人以harness120构建，并在[121](../history/validation/remaining-tachi-stagger-three-targets-121-20261019.md)完成真实分散三目标太刀三波与逐目标HP闭合；双枪黑洞仍待新批，当前报告不把多目标源码等同全部验收。

## 明确的驱动参数与保存证据

`--live-remaining-professions` / Task `server:remaining-professions:wire`新增remaining-only `HXSY_REMAINING_TARGET_COUNT`，默认1，显式整数1..5；旧六职业入口不读该变量、仍为1。admission-only不能请求额外目标；已有held post-release单目标选择仍要求count1，未放松原边界。

RunProfessionBatch复用原Role.SpawnWhipDummies(count)，仍以公共GM生成当前47941真实scene actors，要求GM返回恰好count个不同runtime ID，并等待每个原生出生和可见。所有ID在等待AOI完成前就由原helper登记入whipDummies；正常finally沿原ClearWhipDummies逐一公共killtarget、Close、准确epoch WaitReleased/Confirmed，不建业务夹具、不删角色/账号/库存。原GM回包丢失、AOI失败、cleanup失败、断线与未决根边界保持，不为补齐证据伪造出生或清owner。

setup.json保存TargetCount及逐真实owner的TargetSetups；独立targets-{character}.json保存全部原GM返回actor、当前原生观察的Biology/XY/HP/MaxHP与UTC/单调时钟。初次setup要求每个目标真实存活、原生坐标有限；不是把最后一个whipSpawnPosition复制给所有对象。

RemainingInputs再保存HostileGeometryBeforeInput与HostileGeometryAfterObservation，补各原目标ObservedHostileHpDeltas。无receipt时HP字典为空，不把未发输入写成零伤通过；实际HP窗可能包含旧DOT/他源，须结合准确父/子S8941与CastId分账。原primary receipt的TargetHpDelta仍只属于原主目标，不冒充全部目标总量；所有结果/HP原帧照原完整捕获保存。

## 太刀52879三目标参数与几何限制

```powershell
# 下一次正确harness构建后由总负责人执行；本报告没有执行。
$env:HXSY_REMAINING_PROFESSION = '太刀'
$env:HXSY_REMAINING_BRANCH = '0'
$env:HXSY_REMAINING_SKILLS = '52879'
$env:HXSY_REMAINING_TARGET_COUNT = '3'
$env:HXSY_REMAINING_REPEATS = '1'
$env:HXSY_REMAINING_OBSERVE_MS = '5000'
$env:HXSY_REMAINING_PROFESSION_EVIDENCE = 'work/logs/20261019/remaining-tachi-three-targets'
dotnet 'F:/AI/hxsy/work/build/Impact.Server.Tests/bin/Debug/net8.0/Impact.Server.Tests.dll' --live-remaining-professions
```

该命令仍要求原真实角色2975的当前正登记、正确左分支、真实武器与当前完整公共图，参数不能强行制造52879。其当前target4/shape0、基础cast range2、extent4、原链接52880$3$0；父全部伤害键和末端effect-hit保留，子按真实已提交非Miss命中中心发有限波，每波独立CastId。三只目标不保证三次合格命中：Miss、提前死亡、条件或普通属性资格失败都可降低波数，必须记录真实结果，不能按count直接生成3波。

现公共SharedSceneGmBiology.SpawnTemporaryBiology每个placement.Position均取玩家真实当前位置，**同批count目标重合出生**。现PreparePartyPosition又通过原生Move/到达将玩家移到首个目标点。52879当前普通圆形选敌可包含这些重合目标（实际范围仍含group修饰/body/关系与状态门）；该布位可测1/2/3命中人数对应最多波数，不能测三条分离方向或不同命中中心。重合源目标时子线使用真实facing兜底；三波可能同方向，同一波每准确incarnation最多一次，独立波各自的命中不得混成重复HP。

当前52880原range27、width3、speed40，公共有界line sweep/障碍、真实当帧body与目标incarnation均保持。分离方向、边缘碰撞、射程外和线障碍仍须实际验证。新增可选TARGET_SPACING已接原生移动后逐点公共出生，121实际spacing3三pair为2.971216/2.971216/3.005204，逐ACK、出生和三目标HP已核；本节点没有位置伪造或场景直写。

## 当前51910和51954身份核准

只读规范f6ca资料按原client_key核：51910是C_Spell kind18/target4/shape0、range25/extent6、真实action2054，原53为52883$1$1。它应保持真实敌方选择和C59811准确runtime目标；不是Centered/self技能。51954是**C_Enchant战斗韵律**，本规范库无C_Spell51954；不能把它填入SKILLS伪发。其3109(50809)、2215两组51201/51202→51952、2208范围修饰须从真实寒霜/黑炎陷阱父51904/51905等来源触发后验。当前资料摘录与完整Game/Index身份保存work/tmp/remaining-native-targets-current-sources.json，仅审计输出，不作运行资料源。

本节点未加入HXSY_REMAINING_SELECT_HOSTILE_FOR_SELF。51904/51905确是target1自体陷阱，但不能从51910或51954误串出本任务“自体必须选敌方”的当前消费者事实。现协议C18447只报告所选actor，MapRuntime.NativeInput转SetPlayerSummonTarget，完整lease与目标存活/敌方门后供已有summon/charm等使用；C41097的中间U32是原float/facing位而非敌方目标ID，Map把centered技能显式映射本人，不能把自体请求改成伤敌或伪造anchor。当前普通目标C59811则独立携带实际敌方ID；资料不足不为补测加未知选择规则。

## 51910现有公共pull缺口

按当前source，driver和Linked adapter仍只接纳原53第三段0，51910的第三段1在到Runtime前就标Unsupported/拒绝；本节点targetcount或选敌不能修复它。当前源码没有名为publicSpellScope的实现；已有准确命中位置/actor identity与普通area child由各自公共入口维护，没有可直接复用为该第三段1的独立敌方空间锚点。

即使只放开这个门，根52883为7004(100,4,1,8,54580,1)，现SelectOrdinaryEffectTargets的mode4以**caster位置**为中心，friend1只取友方；Runtime仍以原caster派后代。54580为全零1807，现公共位移把真实target移向真实caster；没有“原敌方命中位置”参数。C18447选中的playerSummonTargets不在这个普通7004选择/1807几何链中，不能借选中敌人改写caster/friendship。仅将第三段1等同0会吸错对象/中心或合法空，不构成黑洞完成。

后续公共修复需保留真实施法owner与结果来源，另有准确命中位置/目标incarnation的typed空间scope，给7004敌方域和1807目的点提供同一有界锚点；完整根、层/概率/时长/原实例、碰撞/控制与共同提交仍走原公共能力。该方案只读说明见[旧锚点设计](remaining-linked-target-anchor-candidate-20261019.md)，旧未实施事实不改写；本次没有改product或宣称官服控制值1语义已确认。

黑洞拉拽的实际布位必须让caster与anchor明显分离，并有至少一个距anchor大于0、位于有效范围内的原敌方actor，以及范围外/友方对照。当前count批全部同点并随后同点施法，即使出现1807也可能没有可观察移动，不能据零位移判成功或失败；typed scope由另一公共产品节点处理；本tests节点已提供显式实际Move+分次GM出生及坐标证明入口，尚无实际结果。51910父伤害、DOT、吸引中心/范围、51954条件/附加与寿命分别验，不以多目标数量替代。

## 冻结和未验

本功能文件：新增FiveServiceLiveProtocolTests.RemainingTargets.cs，RemainingInputs只加几何/HP证据，SixProfessionBatch仅顶部参数/setup与生成点。mech代理同批资源tail在SixProfessionBatch其它区域增量合并，最终整文件hash以总负责人集中冻结为准。清单work/tmp/remaining-native-target-count-driver-files.json；本次仅定向diff/文档检查，没有构建或运行。当前105及之前证据不包含此新增驱动，不回填。
