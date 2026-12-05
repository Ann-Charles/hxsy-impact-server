# 剑盾反射 CUT14-001 三段原帧独立审计

本批同一受控61103完成**未施放基线→准确51370存续反伤→原根真实删除后的新普通攻击无反伤**三段。独立解码1615帧，核对12份终态原件及双Map固定区间SHA均不变；原Completed/Passed与三个窗口Passed=true有实际包和HP依据。数值仍为unisolated，不能升级为精确20%/5%、概率或Boss胜利。

原目录 `work/logs/20261018/shield-reflection-cut14-001/`；只读脚本 `work/tmp/audit-shield-reflection-cut14-001.py`，完整结果 `work/tmp/shield-reflection-cut14-001-independent-audit-20261018.json` SHA-256 **085DB9F68D6BA28B8B38E242F9FE29B95CD08280C6AB3C1C8F96028CA0276FB0**，精简结果 `work/tmp/shield-reflection-cut14-001-independent-summary-20261018.json`。未构建、发起live、修改生产/测试/原件或写PG，也未检查正在进行的下一Boss批次。

## 运行、入场和出生分层

run.json绑定[第十四发布](../deployments/ten-profession-native014-20261018.md)的Map PID38340、实例 `8259b98f-8acc-437e-981f-88e7dad3c7ef`；Game业务DLL `96E8A748F6456E40C175D3FCA6ABAE06B3B263E324FE6C0E6C28630417A897A7`，Core沿用C13 `4F5A030FCD075F698A23BD6FEA348FE80259B5331A48355CF33A31E58EADE709`。当前资料Game/index身份沿原21b31144…897d2/f6ca849d…0997，未用新来源替换原批。

真实盾2962、琴2963最初4038分别HP=Max66331、51690，C13的66842/66331入场前置在此次实际重入已恢复一致。两人准备记录都是already-full-no-command，没有新增GM heal。原生Move/ACK将盾放在(513.5625,651.875)，琴(513.5625,659.875)，均无主动源神。最早61103原生出生是 **C000033B/3221226299**、wire level1、HP=Max13643906；来源template level47分别记录。双方稍后各有key6 +1→Max13643907，未据晚期Max覆盖原出生。

盾唯一初始普通pull30700与BossHP-30700相符，此后用停止输入避免主动重复攻击。Boss基线余血13613206，反伤、来伤、恢复和最大HP另分账。

## 三段的新普通起手与本人HP

每个普通cut都独立找同一盾本人流中、同source=本场Boss、target2962的前一真实Started；基线与到期窗口要求Started晚于各自窗口下界，不复用旧动作的迟到cut。存续正例还要求处于当前原根有限期内。

| 窗口 | 新Started At | 实际FFFF cut At / 伤害 | 本人HP配对 | 反伤/HP |
| --- | ---: | --- | --- | --- |
| 基线 | 733673164181 | 733678208131 / 1782 | At733678175781 -1782，66331→64549 | 无；Boss13613206保持 |
| 存续关键正例 | 733874163279 | 733879178784 / 1677 | At733879168358 -1677 | 准确51370/S45144 -335；本窗口共4条2105 |
| 到期后新起手 | 734120110809 | 734130158781 / 1677 | At734130147922 -1677 | 无；Boss13610431保持 |

到期后窗口始于At733974656850；此前At733974590685的真实1677 cut早6.6165ms，明确不用于这项新起手门。期间保留三次自然Miss及Boss技能来伤，直到新的正伤普通cut才闭合负对照；没有把等待超时或Miss当作机制通过。

存续窗口At733688644712..733879224665含四条准确source2962→C000033B/effect51370 S45144：**335+783+652+335=2105**，Boss13613206→13611101。另在等待原根删除时还有两条335，故**全批六条反伤合计2775**，不能把2105与2775混成同一窗口。

六条均由原S45144解HP属性0一次，未再叠加为S53742伤害；琴自身观察流也各有对应Boss负HP。盾观察总账为13643906−30700−2775=13610431，准确对应其最后快照。原生hit结果没有完整内部来源/实例图，S45144上的effect与source确认此反伤通道，不等于全部宏公式隔离。

虽然部分cut的floor(实际来伤×20%)与反伤兼容，完整来源/周期/自愈窗口使原 `InputHpIsolated=false`、`Matches=null` 保持。两次source0本人恢复各2097独立保存；不把净HP、事件概率或相近数值当成精确20%反射、5%自愈、50%概率及10秒CD已经测量。

## 原根自然删除和纯一次HP展示边界

51404只发送一次，有真实40994及16863/cast2，1接纳、1动作、0拒绝/0取消。正式51370/source449/stack1的原生Add为At733703479138（约06:50:52.445036），广告260t；同source准确S28356 Remove在At733964544174（约06:51:18.551539），接收间隔 **26106.5036ms**。没有刷新51404、换源、GM移除或退出制造该Remove。

本人的51370全批只有**一条S17501正式Add和一条S28356 Remove**；两次实际本人恢复及六次反伤之间没有新增51370事件投影占槽，也无本队native identity collision。Remove后另有既有28336刷新marker，不把它计成新Buff Add、第二条实例或续期。

这是[条件纯一次HP事件投影展示修复](../implementation/combat/conditional-once-hp-event-presentation-cut13-20261018.md)在本case的真实重放。nativeSource449是显示来源键，**不是GUID**；原帧只能证明一次准确请求、同一未刷新的有限native生命周期。内部instance/control/incarnation归属继续由公共server消费者保证，本批没有把449或该wire期限伪造为运行时GUID，也不宣称穷尽所有事件投影组合。

旧[C12碰撞失败](shield-reflection-cut12-002-independent-audit-20261018.md)原335仍成立、整体失败不回填；旧[C13入场HP失败](shield-reflection-cut13-001-admission-health-audit-20261018.md)无Boss/无施放也不回填。本次为新C14真实序列。

## MaxHP退场的真实夹限

51370正式存续后本人S8825实际Max **66331→74908**；没有用它宣称原2002(15)的隔离倍率。琴恢复后实际HP到74908，最后一笔原根内普通来伤-1677使HP73231。到原根删除时：

- At733964534200，本人准确S53742 **-6900**，73231→66331。
- At733964544174，原51370/source449真实Remove。
- At733964544839，S8825 Max **74908→66331**。

这段严格满足新上限夹限 `min(73231,66331)`，HP损失6900与Max减少8577分别记录；同点没有新直接Boss正伤cut供它归属。它是实际退场HP夹限，不计入Boss来伤、反伤或治疗，也不把Max减少8577当成损失8577HP。其后第一次普通-1677使HP64654，正是到期窗口Before；末尾本人存活HP55633。

## 琴51703的实际目标、范围与HP

本批唯一友方恢复输入由琴2963发C59811，原hex `A3E9F7C9920B00000000` 为skill51703、真实target2962。有实际接纳和16863/cast4，0取消；**16863 wire+6为target2962，caster由本人观察流2963隐含，不能把这段target误解成caster**。

两人实际坐标相距8m；当前C_Spell的51703是target4、BaseMaximumRange25m。该原值由已有同Impact资源SHA `23c80d09…b66b6` 的Catalog投影复核，未另建并行业务资料或重新运行Catalog。实际准备门继续使用真实存活受伤队友，不发Boss作为治疗目标。

窗口Before盾54716/74908，中间另有真实来伤-1677→53039，随后盾本人S53742 **+21869→74908**。这是本场准确受益者实际恢复到上限，不能因healer的通用TargetHpDelta=0误写为无恢复。本人正HP源未被原生唯一标为51703，窗口还包含旧根/反伤，且满HP裁切；`SourceQualifiedRecovery=false`保留，21869不是技能未裁切理论治疗量或精确系数。

## 双Map固定区间、正常释放与剩余范围

固定stdout为当前Map路径 `work/logs/20261017/services/map/8259b98f8acc437e981f88e7dad3c7ef/stdout.log` 的 **[2310,142541)**，140231字节，SHA **532B3DD13922DC1603DA4D5F12A3F14DF6A8A2DD8CF1F20E172522478811B065**；stderr固定[0,0)，SHA E3B0C442…B855。原append与这些区间逐字节一致，独立副本在 `work/tmp/shield-reflection-cut14-001-independent-{stdout,stderr}-bounded.raw.log`，未把后续AB实战追加纳入此case。

scope2962/2963/本场Boss无clock、observer或nativecollision故障；stderr该区间为空。stdout仍有C000030A/B/C三个ambient112837/linked-skill-kind6缺口，全部在原件和审计JSON保留，不能写成全Map无fault。这项仅通过本队/受控演员的有界故障门。

双方正常Close/WaitReleased，盾2962 epoch29/v286、琴2963 epoch29/v238均Confirmed、owner不存在、lease0、Failure=null；Road18节点和分支0不变，账号及业务数据保留。终态accept=false观察器的ChannelClosed在正常Close之后，不能套成旧C12异常发布断链。

固定post五实例Ready、47依赖SHA匹配、四端口监听/未决0，Archive Pending1保留。控制Boss仍存活；盾退出后琴视角另见+33476到Max13643907，C14正式诊断为UpdateActorsCore/Roam/returns1归巢，不归反伤或琴治疗。本case `BossVictory=false`，不增加五人Boss胜利次数。

已闭合的是51404/51370这一真实左右来源下的三段受击反伤、自然有限期删除及后置负对照，连同不额外占native槽和本人Max退场夹限。精确倍率/事件概率、所有伤害类别/参与者/条件、其他反射源、图形客户端、全Map与后续双队稳定性仍各自待验。
