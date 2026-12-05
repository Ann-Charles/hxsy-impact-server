# B43680 CUT10-002 原失败与冻结005观测器回放独审

2026-10-18，只读原件和冻结005源码，不登录、不构建、不改生产/测试/中央状态。B002仍为exit1，失败原文保留；005是对原3538帧的离线观测器回放，不补写原B002为Boss胜利。

## 原失败实际边界

目录 `work/logs/20261018/boss-b43680-cut10-002/`。Boss为实际出生43680/actor `C0000361`（3221226337），五人原生出生帧对应同一数值身份，捕获期间无Boss Remove/rebirth；原生帧不提供服务端incarnation Guid，不捏造该字段。Map实例 `73f0d347-9c12-45aa-8cad-67aa37a2920d`。初始镰刀2960普通输入实伤16604，Boss从1342088到1325484（98.7628%），未越90%。

Boss并非未施放58040，也不是实际改打宠物：三条S50740准备及三条S47988 Started均以准确Boss为来源、2960玩家为目标。S8941为各受击玩家本人流；原Miss保持不变。

| Cast | Started单调时间 | 本人正结果 | 本人实际HP | 原门结果 |
| --- | --- | --- | --- | --- |
| 57 | 700238923487 | 2960、2966均0/flags8 | 无该技能正结果可配负HP | 0受击 |
| 58 | 700309162303 | 2966为8405，2960为0/flags8 | 2966为−8405 | 1受击 |
| 59 | 700384451682 | 2960为7123、2966为9026，均flags1 | 2960为−7123、2966为−7934 | 仅2966通过HP下界 |

第三次镰刀本人S53742 `At=700384440799`、Hex `EED1900B000000002DE4FFFF`，比本人S47988早1.0883ms；本人S8941 `At=700384451832` 与之相邻。旧 `InHitWindow` 对HP也要求 `at>=action.At`，因此把已经实际收到的镰刀负HP排除。不能称为“镰刀HP因Close没有收齐”，也不能声称9026必须等于−7934；S53742是本人实际净HP传输，可能合并同帧其它变化，未伪造等值。

另有独立尾窗边界：pause从700239090032开始，15秒原期限为700389090032；第三Started在pause+14536.165ms，原期限仅覆盖它之后463.835ms。原Area函数的End+500是关联上界，不是必须等完整End才可判定。延长已起手动作尾窗有价值，但单独延长不会修复这份已经到达、却被HP下界永久排除的证据。Map原stdout行6335/6351/6354还分别保留58040在Lance、Scythe、Lance身上的根发布，nativeSource515；不据此推测未记录的随机roll或官方概率。

角色正常Close，release记录五人的owner=false/lease0，身份和数据保留；根负责人另完成全部Confirmed及post五服务Ready/47依赖/端口/未决0核对。Lance本人后来还收到Boss匿名HP+16604（At700390988848），数值恢复到原1342088；这不是Boss死亡，也不自动构成下次入场资格。完整提取及原包见 `work/exports/20261018/boss-b43680-cut10-002-phase0-diagnostic.json`（SHA256 `48C2819E3D7102BBBB5B766BAE5D321804B03148BBA0231EE870F34ADAEB3F19`）。

## 冻结005源码门核对

核对 `work/tmp/ten-profession-cut10-wire005-checkpoint.json`，当前三份对应源SHA匹配：主文件 `12B722B983A8E89C44FE9A7E2915F1EF614A4946948995929839FC02ACAB06D7`、Pacing `1DFFF7CB937C053483A550D5AAF352320E2715F18D5E5C00CC97AB216D22B4F2`、BossAreaReplay `67B2854A8DC7BA1E39F00414B9B0B592159B3A6E6331B1CBF89E9F007EAEA159`。

Area关联仍要求准确Boss/source、技能、受击者本人正S8941且非Miss/恢复、该受击者本人负HP；HP与该正结果相差不超过500ms，并处于当前源hit±500ms、End+500ms内。现在允许有界早到HP，同时拒绝落在前一次同技能完整End+500ms内或下一同技能action之后的帧。两受击者的门仍要求同一cast；不借另一观察者HP，不把匿名HP增加来源字段，不把同窗DOT或其它Boss伤害直接计为本技能。该关联仍是明确本地时序策略，S8941不含castID。

Pacing保持原暂停截止时刻，只有在原截止前已Started的准确Boss、所需技能动作能获得其当前End+500ms完整尾窗；截止后新起手不续期，同一场总预算、全员存活和全部阶段/双受击门仍保留。共享timed ID的新阶段证明还要求同一观察者在保守HP越阈值边界后收到新的S50740，来源/技能准确，准备到动作间隔不超过当前Preparation+500ms。它防止旧阶段先选招、跨阈值后晚到动作被直接当作新阶段证据；此回放未直接执行该阶段分支。

## 必要构建与实际回放

根负责人执行必要tests005增量构建，0错误/0警告、5.85秒，日志 `work/tmp/ten-profession-native010-harness005-build.log`；冻结Test SHA256 `798479112B7C719BE71446D1A30233AAF92D3101D0552D70D6BE2FFACF77B1CA`，生产Core仍 `AA8039E357DB7849A34DCFB8F37786AD724B65C25029ADCA918100C85AC0D084`，没有生产更新。

随后以 `HXSY_BOSS_AREA_REPLAY` 指向原B002 `team-B.json`，运行现有 `--boss-native-area-observer-repro`，实际PASS3538原帧：cast57结果/HP受击0/0，cast58为1/1，cast59为2/2。日志 `work/tmp/boss-area-cut10-wire005-repro.log` SHA256 `E620BAB5BF15C8DDAEC97526037062348ED109B31F7149F54936DE2DDE1D9E5E`。回放只执行Area observer及当前规范Catalog，未创建actor/账号、未访问业务PG、未联网或生成新战斗结果。Pacing尾窗与共享timed阶段门目前在本记录中仅为源码审查及编译边界，不能冒称已经由本次Area回放实际执行。

原B002 `team-B.json` SHA256 `E315DC8C02B7EA484637E3D3904D1A346BD69F888DD75294E1E9B10866D194A8`，failure `7906BF136BA84FF8E6A584D103A27362B0F29E16DFFF62421181B4A3F87211FF`，release `022EA141DF342A49B0E8FB96F08C0D45EDA9984BFBB8AFE3886108AC012FF5CC`，console `9E465F2BCF5CF728306204650773A64853D0CA49E4D0110C4BF7BB5A322080B1`，均保留不改写。该结果不证明B队胜利、多Boss、全员每宠贡献、治疗公式或全量稳定性通过。
