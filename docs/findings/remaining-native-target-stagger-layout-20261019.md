# 真实目标分散布位驱动与位移资格（2026-10-19）

本驱动源码提交时只改tests和文档，作者未构建/native/PG/启停。随后总负责人用node100/harness120完成[121有限实测](../history/validation/remaining-tachi-stagger-three-targets-121-20261019.md)：三个真实分散点、原ACK/出生及三目标父/子HP闭合。此前harness101/105不包含新驱动；121不证明其它间距/数量、blocked、双枪拉拽或Boss通过。

## 入口和实际证据

`--live-remaining-professions`新增remaining-only `HXSY_REMAINING_TARGET_SPACING`：默认0，保持原一次SpawnWhipDummies(count)的同点目标；显式有限2..4时要求TARGET_COUNT为2..5且不是admission-only。旧六职业入口不读该参数。没有新增self选敌规则，也没有直接修改actor位置、HP、归属或注册。

正间距先读取当前Catalog实际地图collision，在真实玩家位置附近尝试8个旋转的有界正多边形。点坐标量化到1/16；静态预检要求每点可站立、顺序路径和返回主点路径可达。实际所有pair最小距离要求至少2，并接近请求间距（量化容差0.125）；相邻实际间距上限4。4/5目标的非相邻距离可能大于4，逐对保存准确距离，不把参数当全部pair的距离。

执行每步复用原MoveCombatPoint(requireArrival:true)，等待实际本角色S65238后，核真实到达坐标，再调用原SpawnWhipDummies(1)并等待原生出生/AOI。每个目标需要自己的原GM runtime ID、原出生帧、实际存活HP和出生坐标；最后再次核全部实时位置和分离距离。任何不可达、帧缺失、出生位置不符、目标消失或分离不足均保存blocked并抛回原finally，不能改写成prepared。捕获最多4096个布局位置/出生帧，超过同样blocked。

`target-layout-{character}.json`增量保存planned、positioned-partial和最终prepared/blocked（最后状态覆盖同文件，setup同步其完整最新对象）；内容含准确本次S4038原帧、UTC/单调时钟、计划点、逐步开始/结束时钟、请求点/实际玩家点/目标出生点、每pair实际距离、原始S65238/场景出生/移动/移除帧、丢帧数和原cleanup登记ID。S4038证明本次角色入场身份，本身不冒充XY来源；位置来自真实ACK和出生/移动帧。现有完整frames输出仍保留所有原包。

GM返回ID在原helper等待AOI前即登记whipDummies。分散过程中失败时，该登记仍供原ClearWhipDummies逐一公共killtarget、Close和原准确epoch/Confirmed门使用；没有另造fixture或删除业务身份。若GM原回包本身丢失、cleanup/断线失败，保持原未决边界，不能声称全部清理或伪造释放。

正常非self技能仍通过原PreparePartyPosition移动到实际主目标；新布局没有改C59811目标、C41097内容或SelectPartyTarget语义。每个输入的HostileGeometryBeforeInput/AfterObservation仍记录施法前后真实几何，便于区分出生布局、施法前移动与后续pull。初始prepared不保证此后怪物静止或在技能实际范围内。

## 建议最小参数与几何边界

```powershell
# 仅为下一次正确harness构建后的执行参数，本节点未执行。
$env:HXSY_REMAINING_PROFESSION = '双枪'
$env:HXSY_REMAINING_BRANCH = '0'
$env:HXSY_REMAINING_SKILLS = '51910'
$env:HXSY_REMAINING_TARGET_COUNT = '3'
$env:HXSY_REMAINING_TARGET_SPACING = '3'
$env:HXSY_REMAINING_REPEATS = '1'
$env:HXSY_REMAINING_OBSERVE_MS = '8000'
$env:HXSY_REMAINING_PROFESSION_EVIDENCE = 'work/logs/20261019/remaining-pistol-blackhole-stagger'
dotnet 'F:/AI/hxsy/work/build/Impact.Server.Tests/bin/Debug/net8.0/Impact.Server.Tests.dll' --live-remaining-professions
```

51910是当前target4；应保持准确敌方输入，51954是C_Enchant不能作为技能ID伪发。三个近似等边点边长3：主目标在施法位置附近、另两个有非零空间距离，足以给成功后的实际pull提供可观察位移；并不自动证明范围外/友方对照或caster与anchor分离。原PreparePartyPosition把施法者移到primary，本节点未增加远程caster布位；需要该对照时另用实际原生移动输入设计，不能把当前布位称为完整锚点因果证明。

太刀可改PROFESSION为太刀、SKILLS为52879、BRANCH为0，建议同样间距3。其原extent4，实际范围仍受group/body/关系/状态/障碍影响；真实Miss不触发合格impact。是否有3次父命中、最多3波子CastId以及每波准确目标/incarnation和HP，必须按原帧分账，不由targetcount推断。

## 47941当前可移动性依据

当前规范Game SHA为`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，Index为`f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。f6ca中47941 Biology flags为985171174099713，现字典未确认各未知位，不能把某未知位推作NoMove。当前新SceneEntry使用KnownEmpty控制快照，forced102按公共MovementAllowed/NoMove、浮空、实际collision和当前生命周期资格处理，没有47941模板例外免疫。

现有[Book CUT7独立审计](../history/implementation/combat/book-orbit-pull-cut7-001-independent-audit-20261018.md)已记录同当前身份的真实47941侧目标：初始距主点5，五次S44113 mode102后依次距主点1.625、0.8125、0.4375、0.1875、0.0625；是实际原生移动而非仅模板推断。因此本节点继续使用同一公共GM目标，无需替换成另一个未经核准的怪物。该历史结果不证明未来控制状态必然可移动，也不替代51910的新真实验收。

源码范围为RemainingTargets partial与SixProfessionBatch顶部参数/setup/zone-observer/target-spawn小区；RemainingInputs已有通用前后位置/HP证据未作本次功能扩展。资源tail等同文件他区成果保留。源码提交时仅定向源码/链接/文档检查；后续120构建22.64秒/0警告错误，121的count3/spacing3实际布位与太刀三波有限结果已有独立报告，其余类别仍待真实验证。
