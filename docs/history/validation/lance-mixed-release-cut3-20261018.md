# 魔枪 CUT3 混色解放独立实证审计（2026-10-18）

本次只读既有真实批次，没有发新协议、访问业务PG、改账号、启停服务或依赖IDA。根处理者已分别完成事后fleet核对；本报告独立逐hex解码S17501/S28356/S8941/S53742，并与receipts、lance-choice和准确Map stdout窗口交叉比较。账号与角色2966均保留。

## 原件与归属

|批次|本次真实输入|角色终态|
|---|---|---|
|`six-lance-two-red-one-blue-right60-001`|52951、52952、52954、临时52958、52955，5/5接纳，动作/伤害均有，无拒绝或取消|epoch5→6、AssetVersion34、Confirmed、OwnerPresent=false、lease0|
|`six-lance-one-red-two-blue-right60-001`|52951、52954、52955、临时52973，4/4接纳，动作/伤害均有，无拒绝或取消|epoch6→7、AssetVersion37、Confirmed、OwnerPresent=false、lease0|

原件位于`work/logs/20261018/`对应目录。两个来源快照均为右60、道路仅40；实际原生controller52974，native替换52956→52971、52965→52974及52963正授予。52958/52973仍是controller+真实刻印组合的临时选择，不能把静态GrantedSkills中列出的内部choices当永久S41655登记。

规范game SHA=`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，PackageIndex=`f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`，C_Spell SHA=`23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`。Map实例为`6278500b-b586-4757-a2fe-9658040fa5f3`、宿主SHA=`33bc0b3a1d6027131b9f3b7ae5d9b6e454d4e1b1ed3c10a60da173320dd8dede`。其路径由`ten-profession-native003-deployed-fleet.json`及两份after-fleet原件定位，不以当前不同实例日志替代。

## 刻印真实消费与HP

|选择|释放前准确标记|原生准确source移除|选择观察结束|实际伤害与HP|
|---|---|---|---|---|
|52958，二红一蓝|52917红2、52918蓝1，sourceKey480，原期限尚余约48/54秒|释放后82.3808/82.3952ms分别S28356；两条hex均actor2966、对应effect、source480|两标记均0，6秒窗口无任何52917/52918重新添加。余下120098三层是另一效果，不是刻印返还|本体4段S8941合计114285；场子52964八段合计212641；目标3221226315的S53742合计-326926，恰等两者和|
|52973，一红两蓝|52917红1、52918蓝2，sourceKey482，原期限尚余约42/54秒|释放后39.6207/39.6324ms分别S28356，actor2966、原source482吻合|两标记均0，6秒窗口无重新添加，after Buffs为空|本体3段S8941各35221、合计105663，目标3221226316 S53742合计-105663|

逐hex移除证明消费，不只依赖Accepted或after当前UI为空。剩余期限远未到期，所以不能把本次移除误归自然60秒到期。52958额外场伤害与本体分开；不能将观察窗口的全部326926当本体技能伤害。52973 flags原值1281保留，本次没有布置方向对照，不能由该值独自宣布背击倍率通过。

两批没有任何玩家2966正S53742 HP，也没有S219或S45144恢复出口。当前两条混色选择只能记录“伤害与消费已证，恢复未观察”；不能用这一空恢复窗口否定另一条3蓝选择的恢复。

## 52925自然到期后与旧003精确比较

所有下列日志时间为`+08:00`。

|批次与目标|52925/120129发布→移除|到期后真实操作|可下的结论|
|---|---|---|---|
|旧003，3221226319/source488|02:35:48.057987→54.084782，约6.0268秒|02:35:59.136330发52955；随后52958两次、52963、52971，共5次被`effect52925: source-basic-attribute-snapshot-unavailable`拒绝|旧失败保留。S28356和UI隐藏本身未证明Runtime静态源已正确退出|
|本次二红一蓝，3221226315/source480|02:55:33.218617→39.244003，约6.0254秒|02:55:44.292369发52955：1动作、3主结果合计117157、准确目标HP-117157，无拒绝/取消|同类“52954→52958跨旧根到期→52955”序列本次未复现003快照拒绝；不扩为所有期限路径均已验收|
|本次一红两蓝，3221226316/source482|02:56:15.657159→21.677874，约6.0207秒|52955于20.729020发出，早于到期，不能作为到期后准入证明；真正到期后为26.734487发52973，1动作、3结果、HP-105663|到期后临时选择真实完成，未见旧source guard；不能把到期前52955记入这一证明|

两批精确frame起止窗口分别为UTC18:55:19.667713～18:55:50.363241、18:56:08.116830～18:56:32.803754。对应Map窗口没有`source-basic-attribute-snapshot-unavailable`、`effect-clock-admission`或ClockFault记录。正向的到期后伤害/HP是本次主要证据；没有故障字符串只是附加观察，不能宣称所有Runtime内部状态已直接读取或全进程无fault。

## 同CUT已发现的004稳定性失败，不能被混色通过掩盖

同一Map stdout第174行，`2026-10-18T02:50:30.9999136+08:00`：

```text
owner=0x00000B96/7f653d411a6e489cb4bbca19fc3f78cc
reason=effect52931: effect-event-header-owner-unavailable
runtimeRevision=407; faulted=True; reserved=True; reservation=00000000000000000000000000000000
due root52929/370e4af3049045e387c228fc49b8460f; end=00:00:51.4542164
other roots52972/60c5ad921d524c1da62deb2a01d343dc,52974/b8570962ce394cf6bf5471d5e0ad924b were not due
```

这是真实拒绝提案后设置的ClockFault，不是`participants-deferred`或`IsReservationBlocked`。52929 End生成52931，后者原事件类型12尚无消费者；其错误没有因为源owner已存在而消失。随后31.254附近仍有本人实际恢复+13499、52972/47tenths；36.124420移除52972，52971仍有HP-98093。同owner成功提交会解除fault，因此存在恢复迹象，但这些记录不能证明52931后继已执行。004完成与Confirmed不等于这条稳定性路径通过。当前源码修复、纯值检查和下一批边界另见[击杀事件与cap候选](../../implementation/combat/lance-kill-event-cap-candidates-20261018.md)。

同一004窗口另有02:49:44三只其他biology的112836→112837/45926资料资格fault，owner分别0xC000030A/B/C，不能归为玩家52931同一根，也不能删去全进程存在的故障。新两混色窗口没有重现上述记录。

## 原始哈希保留

全部四批json原件、fleet与Map有界窗口的完整SHA/大小/行号在`work/tmp/lance-mixed-cut3-independent-audit.json`；该审计文件SHA=`01248532a2a287444a283e61d76bf9d5ebe092b4e138ef4898f07aca216eedbd`。其中Map记录是审计时已读前缀的字节数与SHA，服务继续追加日志时不将新文件SHA误当旧前缀被改写。

|原件|SHA256|
|---|---|
|二红一蓝frames.json|`e94aaa7b58b2b44157a7caf696e3cff6e988f26b6a7274230c7ed6b597dc4c44`|
|二红一蓝receipts.json|`cab0fdfafbd7db73a86d32aeebefae503414d640054bb31f2e8b62224491f957`|
|一红两蓝frames.json|`797896baccd8cba0b980079107a14e9262c96fedbb2674691317f029446136c0`|
|一红两蓝receipts.json|`ca5d56d4af2343d7f2140d831a085766ec6efe52409a9de385baaa964a9c97e0`|
|CUT3 Map stdout前87088字节|`e2b131d65c2b04d4b208dd541a7b55e17d0e24e5d9ced3eddba3bb8f75796dca`|
|旧003 Map stdout前105573字节|`72ab63fa0786fb3f907fe1405e78096c3feb1ce71c6517f23809c326f5055b91`|

旧003消费失败、旧clock来源诊断及其独立审计原件均未回填或删除。
