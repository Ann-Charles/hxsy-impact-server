# 战弓满蓄、环绕与太刀命中弹道：102–104有限复测

三批在[node100/harness101](../deployments/remaining-professions-public-node100-20261019.md)上，复用真实保留身份2974/account5542与2975/account5543。总负责人确认三个实际runner均已终态；102、103、104的原生release分别Confirmed epoch7/v165、epoch8/v169、epoch11/v191，owner=false，账号/角色/业务数据保留。此处只读原件与日志，没有新输入、PG/journal查询、构建、源码或服务操作。

DamageOnce六文件、Orbit一文件与普通命中弹道四文件均逐项匹配production100冻结源。163项生产源、196完整产物与14项harness源是发布/构建分母，不是功能通过率。必要构建31.54秒/0警告错误、harness101为23.46秒/0警告错误；发布时五服务Ready的事实与下列真实功能证据分开。旧[078–083](remaining-bow-tachi-native-078-083-20261019.md)失败不回填。

## 102/103：三重矢满蓄的单一额外伤害

| 批次 | 本人/目标 | 准备与实际keyup | 三段C_Spell52301 | 唯一C_Enchant51135 | 敌方HP |
| --- | --- | --- | --- | --- | --- |
| 102左 | 2974→0xC0000331 | S40994=15t；准备至keyup1750.0296ms | 23431+23431+23433=70295 | 一条S45144 −70501 | −140796 |
| 103右首步 | 2974→0xC000034B | S40994=15t；准备至keyup1750.0138ms | 19510+19510+19512=58532 | 一条S45144 −64125 | −122657 |

两批分别有真实登记88、Accepted=true、Action1、三个本体正结果，Failures/Cancellations均0。S8941源/目标准确，三段为Flags257；额外51135的S45144均Flags0。原生HP不是每个S8941另发一帧：102前两段合成−46862，再−23433与−70501；103对应−39020、−19512、−64125。各自单独闭合，没有把效果包作为第二次HP变化重复求和。

102请求至实际准备另有1804.4686ms；103首步为18.7627ms。这是请求/接收证据，不直接映射成服务端场景时钟。102的本体Action早于keyup36.6579ms，103为282.4921ms，均保留公共满蓄自动开始可能；只说已达到满蓄且确实发送keyup，不把先出现的Action因果归于keyup。

当前raw P6=3已经由真实满蓄key1触发唯一一次51135，没有被复制到本体前两段。此结果有限验证[typed DamageOnce](../../findings/current-damage-once-controls-bow-078-079-20261019.md)候选的真实执行与HP出口；不能从一次额外数值或Flags0证明其暴击分支、P6官方bit语义或官服公式。短放/半蓄排除、原0/1其他来源及七个raw3效果的其它完整图未由这两批补验。

## 103第二步：有限环绕与派生伤害分账

52310真实S40994=15t，准备至keyup1750.2491ms；Accepted/Action1、Failures/Cancellations0。该Action同样早于keyup181.2844ms。父cast6，环绕child52860独立cast7、来源2974、目标0xC000034B。

| 来源 | 实际结果 | 合计 |
| --- | --- | ---: |
| C_Spell52310本体 | 1条72927/Flags257 | 72927 |
| C_Spell52860环绕 | 1179、1085、1110、0、1115、1070；5正与1个Flags8有效Miss | 5559 |
| C_Enchant54570 | 5条S45144各−7277 | 36385 |
| 敌方真实HP | 逐HP帧求和，与三类来源相符 | −114871 |

54570单独记账，不能把整个114871归给主技能或环绕。六个52860结果包含Miss，不写成六次正伤；各源变化只有一份真实HP结算。

Map于本地13:49:52.8657410记录child cast7 launch：orbs6、turns3、period0.667、lifetime2.000、center=(458.562,651.875)，标记`continuous-orbit-v1`。实际准确target incarnation为`6347c97c2b00485ea96b12c4dfa9faf5`，仅orb0/1的lap0/1/2各提交一次，接触时基0、0.666667、1.333333。没有将六orb×三圈直接乘成18次伤害，未接触的外层orb不补造命中。

该child收到一条45-byte S47988：cast7、skill52860、source2974、原点(458.5625,651.875)、方向端点(458.5625,601.875)、animation0xFFFFFFFF、tail0。包体与独立来源成立，不代表图形客户端已实际渲染全部环绕轨迹。

准确source478的父52310在目标上以19t加入，包相对请求2099.6194ms；4112.4252ms收到准确Remove，差2012.8058ms，之后有DeferredRefresh。最后child结果在3610.3252ms，实际请求观察到7778.9252ms，余窗约4168.6ms无52860晚发；父Remove后余窗约3666.5ms无重加。Map没有独立field对象retired日志，因此只验有限launch、三个接触lap、准确父撤除与尾窗无晚发，不宣称直接观察了field对象退休时刻。

这里20t父修饰窗口被用作两秒几何寿命，仍是[有限父Orbit候选](../../findings/remaining-bow-orbit-finite-parent-079-20261019.md)，不是准确父Buff GUID依赖或官服投射寿命。定身/无法移动没有真实移动输入，2051控制语义与实际定身不能由伤害通过替代。多目标、移动、障碍、来源死亡/离场/cache变化和已有固定emitter族未在本批重验。

## 104：普通父三键保留，准确命中阶段后一波独立弹道

左路真实登记88的52879 Accepted=true、Action1/cast9；本体三条各13036/Flags257，合39108。child52880独立cast10、来源2975→目标0xC000034C，真实31885/Flags257；没有S45144。敌HP两帧−26072、−44921，合−70993，与三段本体加单一child闭合，Failures/Cancellations均0。

Map于本地13:51:36.7568798记录`parentCast=9, cast=10`的`committed-parent-effect-hit` launch，speed40/range27/width3；36.8787889记录victims1、distance4.587。原生45-byte S47988为cast10/52880/source2975，原点(458.5625,649.5625)→端点(458.5625,622.5625)，animation0xFFFFFFFF、tail0。父全部三键没有被旧提前发射分支裁掉；只有真实单目标的一波，没有把原`$3$0`解释成固定三次子伤。

准确source480下，本人51278/52441与目标52880状态分别真实加入；目标52880初见98t，观察仅约6秒，尚未覆盖该根完整100t自然撤除。该条件根在本次左分支下能执行，不证明右分支条件抑制或全部来源条件。约6秒窗口无更多52880结果，只是这次单波有限结果，不能升级多目标1/2/3上限、父全Miss不发、障碍、死亡/退休、incarnation替换、旁观者或GUI验证。具体公共能力与候选见[命中后弹道](../../findings/tachi-linked-impact-projectile-080-20261019.md)。

## 原件与有限结论

原件目录均在`work/logs/20261019/`：`remaining-bow-triple-held-left-102`、`remaining-bow-triple-orbit-right-103`、`remaining-tachi-impact-left-104`。102设定观察5000ms，103/104设定6000ms；蓄力批回执还包含实际准备/持有时间，不能把配置OBS值误写成整个请求窗口。

派生`work/tmp/remaining-bow-tachi-public-fixes-102-104-derived.json`，SHA-256 `cd409634eeff8739ddc24dd1bb2482e55d4ce0a20156bf1e7c686b86fdc178d0`；脚本`work/tmp/derive-bow-tachi-public-fixes-102-104.py`。保存31份原件hash、全部四个输入逐来源结果/HP、真实准备帧、原生S47988及11项源在node100的准确匹配。实际Map实例`24a84172-ba43-4ac3-a8a0-97f74aed7e4d`；固定前缀`work/tmp/remaining-node100-map-prefix-bow-tachi-102-104.log`为188行/23783 bytes，SHA-256 `784f04315d125cfa457f8b6b7c0fa2a21670b5da34863cbe27c720a2e33ee88c`。原stdout可继续追加，后续职业结果不属于这个前缀。

保存前缀中无本批对应的拒绝、effect-clock/commit/publication失败或SkillAborted；不是全Map、全技能或压力稳定性证明。三项当前源缺口各取得修后最小正例，旧078/079/080拒绝原件继续保留。全部职业特性/技能/专精/Road逐效果、精确公式、饰品套装/源神、C/D/E多机制Boss与整体稳定性仍未完成。
