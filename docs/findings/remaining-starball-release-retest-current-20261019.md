# 星天球旧11133门与当前十二项解放最小复测计划

2026-10-19。只读复核当前规范库、源码及030/031、042/044/049原件；没有修改server/tests、构建、运行、业务PG或服务操作。本计划供node130后新批次使用，不把计划写成已完成实测。

## 已修公共门与仍未验部分

[030/031](../history/validation/remaining-starball-native-left-right-030-031-20261019.md)沿node023的左右各六次解放都被 `additional-root-effect11133: original66..68-recipient-or-stage-unqualified`拒绝。当前代码已经用 `IsFiniteOwnerEndModifierGraph`核完整owner属性/条件图及每个End终端，`AllowSuppressed`允许条件不满足的合法空路径。没有删除11133的3103(11128)、2202、2033或End7002。11134原始第38列为1，非第49列；63列原值及含义候选保留，不升格为confirmed字段。

终端 `CandidateStarballResourceCapabilities`要求Kind1/flags0x1000、正period、完整双宏3037全零和3036(6)、无其它宏/事件/属性/周期副作用，子时长恰为该period；decoder发两个Once，并由实际有限self实例消费。Runtime不得将其变成永久每0.1秒+6。当前附加资格路径覆盖带2033上限的完整11133，旧严格单属性分支不是唯一入口。宏类与完整终端分型均为公共能力，没有按11133或解放技能ID成功放行。

[042](../history/validation/remaining-starball-buff-left-042-20261019.md)实际53319已越过旧门并加入七根；[044](../history/validation/remaining-starball-finite-lifetime-left-044-20261019.md)同根完整自然撤除及尾窗不重加成立；[049](../history/validation/remaining-starball-fixed-clock-periodic-right-049-20261019.md)实际53318有正恢复、周期付款、有限撤除及停付。它们足以说明旧11133前置拒绝已解决，不需要为旧030/031再加资格特例；不能据此宣布全部十二解放/11128遗物/终端+6通过。

## 两批合法输入参数

使用现有 `--live-remaining-professions`，保留角色2980，不创建身份或写资源。所有环境变量均用`HXSY_REMAINING_`前缀：除本批参数外清空前序的RESOURCE_SEQUENCE、INPUT_SEQUENCE、HELD_MS及选择后输入；RESOURCE_ONLY/RESOURCE_PROBE/INPUT_SEQUENCE_ONLY/REPEAT_WINDOW_PROBE置0，TAIL_OBSERVE_MS/RESOURCE_TAIL_OBSERVE_MS置0，RESOURCE_AFTER_TAIL_SKILL为空。不要残留106的resource-only配置。

共同设置：`HXSY_REMAINING_PROFESSION=星天球`、`HXSY_REMAINING_STARBALL_POINTS=1`、`HXSY_REMAINING_OBSERVE_MS=4500`，并各写独立evidence目录。

| 分支 | HXSY_REMAINING_BRANCH | HXSY_REMAINING_SKILLS | 当前实际准入来源 |
| --- | --- | --- | --- |
| 左 | 0 | 53310,53312,53315,53319,53321,53322 | 当前左专精保留三基础+三实际替换 |
| 右 | 1 | 53311,53313,53314,53318,53320,53323 | 当前右专精保留三基础+三实际替换 |

filter只是准确限制实际正值登记的请求，不能借另一分支登记、给隐藏输入赋值或按filter声明成功。driver每个selector35/36前先检查当前S8034真实资源；不足时选择该角色实际正值登记的selector33攻击产生资源，守实际短CD，再发解放。STARBALL_POINTS=1是最低观察目标，不是将资源赋1；自然增长竞态会使最终实际消耗高于1，必须按每次S8034及真实效果时长记录。

4500ms用于最小准入/资源消费/本次根出现矩阵，不保证全部自然寿命。当前基础20t乘实际点数候选最大12倍，真实长根可能约24秒；需要覆盖所有主根自然结束时将OBSERVE_MS设30000，仍须看准确同源Remove及尾窗而非按时间补造。月光类应保留真实HP1恢复空间，其他element7零恢复系数的增益只记状态；攻击触发型解放需另有真实后续攻击，不能从Buff名声称触发数值完成。

不配置11128时11133应合法suppressed：该批仍能验证主解放，但不会有11133/11134、一次+6或selection冷却重置证明。若以后取得完整合法遗物来源，需要在实际准确owner上重新单列150t附加根/End一次及资源分账，不能把每2秒被动+1混成终端回补。

## 53309保持蓄力单批

53309当前selector34，原始准备15t；030/031默认仅从真实preparing帧保持500ms后发送keyup，因此只证明短按准备/clear。当前Map的 `TryReleaseStarballSelection`在Action尚未开始时取消该选择准备，符合现有短按入口；不能将这两批当满蓄或选卡成功。

另取单角色、单filter `HXSY_REMAINING_SKILLS=53309`，设置 `HXSY_REMAINING_HELD_MS=1750`，OBSERVE_MS4500，并清空两种序列/tail参数。driver以本次准确self/S40994/preparing context作为计时起点，实际保持1750ms再发原生`5FAE`；没有传HELD_MS时selector34仍走500ms默认。应保存实际准备值、请求至准备、保持/keyup、Action/clear及状态帧。

满保持请求仍不是原生GUI选卡验收：当前53309静态根没有宏，现driver没有读取客户端星球卡选中项并替它发送实际对应selector35/36。后续某项解放单独直接请求只是该项原生准入，不证明53309的顺时针轮替、GUI当前选卡或满蓄自动对应关系。没有为了填表伪造选卡状态或把原准备结束补为成功解放。

派生当前族/源码hash与旧实测参照：`work/exports/18.0.1.58_21b311448cd9/remaining-professions-20261019/remaining-starball-release-current-retest-plan.json`。

## 138原计划未施放及测试入口修订

138在RunBatch外层held资格门被拒，尚未发送53309；角色仍准确Confirmed epoch13/v209。原计划只核了内部selector34的显式保持分支，漏掉外层只允许普通held类型的门，不能将该计划当成已可执行或把138写成满蓄失败。总负责人已在SixBatch仅扩外层资格到现成`starball-selection-key-up`，保留正定义、单角色/单filter、实际S40994帧时钟及默认500ms；该测试源码将随h151必要编译，138b另批实测，不修改server，也不改写138原件。

改前计划与派生JSON完整保留于`work/tmp/remaining-starball-retest-plan-before138.md`及同名`.json`，改前manifest另存。`HXSY_REMAINING_STARBALL_POINTS`仍是正确环境变量：局部Env函数会把SIX前缀替换为REMAINING，不能只看调用处字面`Env("HXSY_SIX_STARBALL_POINTS")`改成错误前缀。
