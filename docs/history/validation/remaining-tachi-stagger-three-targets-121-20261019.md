# 太刀121：真实分散三目标、三波与逐目标HP闭合

本批由总负责人在production100/harness120执行，真实角色2975（原保留账号5543）、左分支、单次52879；不是新建夹具。原件`work/logs/20261019/remaining-tachi-impact-three-targets-left-121/`。本报告独立只读原始hex、保存布局/输入/释放及Map100日志，未新增输入、PG查询、构建或服务操作。130是在该批结束后的独立部署，不将其新修当本批已运行。

## 布局实际完成

参数为TARGET_COUNT=3、TARGET_SPACING=3、REPEATS=1。`target-layout-2975.json`最终Status=prepared、Map3、DroppedFrames=0，保留本次S4038身份及逐步实际S65238和三个S36124。每个请求点、ACK实际玩家点、GM出生点完全一致；没有将同点spawn-count或最后一个缓存点当作三个坐标。

| 准确actor | 到达后实际出生XY | 与其他目标实际距离 |
| --- | --- | --- |
| `C0000355`（3221226325） | 458.5625, 649.5625 | 至0356为2.971216081，至0357为2.971216081 |
| `C0000356`（3221226326） | 461.4375, 650.3125 | 至0357为3.005203820 |
| `C0000357`（3221226327） | 459.3125, 652.4375 | 同上，三pair均在2..4 |

三者均为原公共GM 47941真实scene actor，出生HP/MaxHP均1999999999。布局捕获共三本人S65238、三出生S36124及一场景S44113。原S4038只证明本次角色身份，位置依据实际ACK/出生帧，未从S4038臆造XY。随后原PreparePartyPosition实际返回primary0355点，一次ACK成功，再发原C59811准确0355目标。

本批证明spacing3/count3这一真实地图布局可执行；没有验证其它间距/数量、blocked分支、障碍/控制拒绝、远程caster与锚点分离、双枪pull或不同场景可达性。原三目标全由原whipDummies清理登记管理，沿原正常finally关闭与释放；未直接写怪物坐标、HP或归属。

## 本体、子波与准确HP

原输入`input-2975-52879-0.json`为Accepted=true。`Receipt.DamageResults=3`只统计原primary的父技能结果，不能把它称为全场三条结果。独立按RequestSentTimestamp至ObservationEndTimestamp解原26字节S8941（target在source之前）及12字节S53742/key0，得到14条结果和如下逐目标账：

| 目标 | 52879本体结果/合计 | 52880子结果/合计 | 实际HP变化 | 闭合 |
| --- | ---: | ---: | ---: | --- |
| C0000355 | 3 / 39948 | 3 / 100721 | −140669 | 39948+100721=140669 |
| C0000356 | 3 / 41488 | 1 / 28964 | −70452 | 41488+28964=70452 |
| C0000357 | 3 / 40247 | 1 / 35274 | −75521 | 40247+35274=75521 |

全部准确source为2975，本体9条共121683、子5条共164959，总286642与三原actor负HP总和闭合。该原始窗口无S45144，不另造Enchant伤害，也不把源技能展示再加一次HP。结构化HostileHpDeltas与独立hex重算相符。

Map100原日志`work/logs/20261019/services/map/24a84172ba434ac3a8a097f74aed7e4d/stdout.log`781–786行记录：parentCast138在三准确真实非Miss父目标分别启动52880独立cast139/140/141，speed40/range27/width3；三波分别实际victims1/2/2。原生S47988共有3条。这证明本次达到原max3的三波上限，每波独立cast，各波合法命中数可不同；**不是五波，也不要求每波只能打一个目标**。S8941本身没有castId，不能单凭三条0355结果逐条分派到哪个波；结合三独立cast及每波唯一incarnation的公共约束，它们与同目标跨波受击相符，不能误判为同一波重复结算。

最大数是已命中父目标的有界启动数，本批没发第四个父目标，不将三目标正例扩成任意输入的上限反例。全Miss不生波、命中时死亡/退出/替换、障碍和GUI仍未验；各波facing/中心与width几何的官服公式不由本批升级。

## 真实释放和可复用边界

原release为Confirmed=true、OwnerEpoch12、AssetVersion195、OwnerPresent=false、LeaseUntilUtcMs0、Retained=true。账号/角色/库存/进度保留，没有fresh PG复查，也没有将输入准入或Map退休替代Archive正常释放。

本批补充104的一目标一波为三分散目标真实三波/五子命中及三HP闭合，不改写080原飞行拒绝或104原范围。它可作为之后C/D/E太刀基础输出与多目标公共链的有限证据，不能代替Boss、左右所有专精、资源完整反例、Road逐效果、源神贡献或整场景稳定性。

独立派生JSON及所有原JSON SHA、固定Map100来源SHA/准确相关行保存在`work/tmp/remaining-tachi-stagger-three-targets-121-derived.json`。该文件是审计证据，不是运行资料表；未覆盖原件。新[stagger驱动说明](../../findings/remaining-native-target-stagger-layout-20261019.md)的当前边界同步本有限结果；四个共享模块/目标/validation入口由其负责人维护，本次不编辑。
