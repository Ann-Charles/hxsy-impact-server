# 魔枪击杀事件 CUT9-001 独立原件审计（2026-10-18）

本批在以下精确范围通过：三个当前40024由本人实际52951击杀；前两次事件12自然未触发，第三次原carrier→新投影→同投影实际End→52942→53102→本人准确来源返1蓝闭合。三次原carrier实际移除后，后继52955均接纳并执行；**只有第1/3轮有实际伤害与HP，第2轮为真实Miss，伤害未建立。** 不从 `complete.Passed=true` 代替下列核对。

## 原件、样本和运行身份

原目录 `work/logs/20261018/lance-kill-event-cut9-001/` 的9份JSON及raw Map append，加console和三份post，共14份原件，在审计前后SHA/长度不变。1147条原帧重新解码。Map实际stdout `[167657,224146)` 共56489bytes与保存raw逐字节相同，SHA `909cc9be1d8b839e6abfc444d227ccaa6ae4b9e2d1b28f47578936c2d7da1350`；6条nonattack和1条deferred End JSON均由raw重新读取，与evidence同值。

精简逐点/实例/原件SHA：`work/tmp/lance-kill-event-cut9-001-independent-audit-20261018.json`；只读脚本 `work/tmp/audit-lance-kill-cut9-20261018.py`。未运行native、账号、构建或服务。

game SHA仍为 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，index `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`；当前 C_Enchant SHA `86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`，C_Spell SHA `23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`。Map为C9的 `d04d3418-7d7a-4235-b87a-deee75b88e04`、PID37336、主DLL `18dbd85b9211ee4c25636a0a0dc334081986c2834c074d6f08fa44cf2bade45e`。

## 三次真实击杀与原抽签

三只出生均真实模板40024、HP/Max1833、wire level1；当前Catalog记录的战斗模板等级19另记，没有把wire1冒充模板等级或修改出生HP。实际52951 Source均2966，Map捕获的Owner/Caster/Killer同一 incarnation `76bb26c9-8285-47dd-b383-694836f03402`。三个victim incarnation不同，完整值保存于审计JSON，与各自权威kill capture逐项相等。

| 轮次 | 真实target | 原52931 carrier GUID | 本人S8941伤害 | 实际HP | 原roll与状态 |
| --- | --- | --- | --- | --- | --- |
| 1 | C0000357 | a4d7518e-302a-437f-a5b3-376a0d2ab7bc | 23495 | 1833→0，−1833 | 70≥50，chance-miss |
| 2 | C0000358 | bc82a0a4-71b8-47eb-b38e-3005ed5d2a25 | 23222 | 1833→0，−1833 | 83≥50，chance-miss |
| 3 | C0000359 | a2c3e432-87bc-435e-a2be-79f5ced88a6d | 23968 | 1833→0，−1833 | 4<50，committed |

每轮实际63709死亡及34024移除均存在。输出伤害大于剩余HP属于overkill，不能要求伤害等于−1833或把多余值加到账上。每次kill capture的准确原carrier applied/expires均相差5秒，CapturedAt严格处于该原实例存续期间，SourceKey均493。493是原生来源discriminator，不是角色ID、GUID或独立归属证明。

原生marker状态重新按S17501/S28356重建：每轮实际三蓝52918/source493→52972释放准确Remove→kill输入前蓝0。前两轮实际窗口没有蓝返还；未触发不改为失败，不追加抽签或修改RNG。合计22条实际输入，22接纳、0拒绝、0取消；不从这一小样本估计概率或宣布官服算法。

## 第三次精确延后End与原生返蓝

原资料52931为事件12/概率50，slot1的7002参数指向52942/1t；52942的1999指向53102。以下是当前公共映射和实际消费者链的验证，不将原字段升级为官服裁定。

第三次kill correlation `20f38773-3f32-440f-bf16-83a9f2c3625c`、DeathSequence3、victim incarnation `9e56bbae-ea1a-4721-8c18-bded83568042`。事件Trace `7585a1c1-dc8d-4ded-92ff-8e323d2330b5`准确捕获上述原carrier，真实roll4后admission proposal `94eb19d2-c832-4aae-89d8-d95f34e54a5d`/revision984 committed。

admission只新增事件投影 `0ebc308d-2ecc-42e5-ada8-3b7418c497d3`，与原carrier GUID不同；applied=`00:12:45.6493617`，expires=`00:12:45.7493617`，精确1t。`NativeViewRequired=false`，原52931没有被重复原生Add或刷新期限。`ExecutedSpells=[]`符合该时点仅登记延后End，不被当作子链失败。

随后独立 End proposal `70e7288d-825a-49ac-8be3-d14e17a59fa4`/revision985 committed，Projection全字段与前提案相同，ExpiredEventEndCount1；At=`00:12:45.7599415`，比准确deadline晚10.5798ms，记录同GUID Expired。此处使用scene elapsed核期限；日志写出UTC与scene At属于不同观测点，不宣称两次日志墙钟恰差100ms。

该同一End提案新增52942实例 `078daf7a-9cc3-4e83-9cca-a72c7ced73f6`/duration1t，实际ExecutedSpells53102的ParentEffect52942、ParentInstance恰为该GUID，Caster/Target均同准确2966 incarnation。新增蓝52918实例 `8cd0ad89-9d11-4ba6-aa13-b501919c0452`，同caster/source493、stack1、duration600t。没有用同时间附近的任意蓝代替这条链。

原生21:01:05.5500491 UTC的单一S17501是准确2966/52918/source493/stack1/TTL600；原帧重建蓝0→1，出现在实际kill观察窗口中，其间唯一输入为52951，没有另一个蓝生产者。52942另有实际Add/Remove。原生短Buff发布可晚于业务期限，不能据1t或显示时长声称客户端精确100ms消失。

## 原carrier到期与后继稳定性

每轮原52931/source493只有一个原生Add和一个真实Remove，不把本地TTL过期当成服务端删除。Native Add广告TTL分别48/50/50t，实际可见Add→Remove约5.02146/5.016887/5.375987秒；原始typed carrier期限均5秒，发布延迟单列。后继请求均在准确原生Remove之后。

| 轮次 | 实际后继52955结果 | 独立同目标HP | 验收范围 |
| --- | --- | --- | --- |
| 1 | 38215+38215+38216=114646 | −76430、−38216，合计−114646 | 接纳、动作、正伤与逐cut/合并HP |
| 2 | 0，Flags8 | 0，无目标HP变更 | 接纳、动作、真实Miss；伤害未建立 |
| 3 | 60188+60188+60189=180565 | −120376、−60189，合计−180565 | 接纳、动作、正伤与逐cut/合并HP |

三轮后继均准确source2966/target C0000356、0拒绝/0取消；本批raw无对应clock/observer故障，捕获的ClockFaults为空，审计时Map stderr有限前缀0bytes。稳定性结论限上述真实顺序，不写成三次都有伤害，更不覆盖全部组合或并发稳定性。

raw中还有第四条kill capture：47941/C0000356、DeathSequence4，属于明确的 `cleanup-no-gameplay-credit` 木桩移除。它晚于原carrier期限，不纳三次40024击杀、概率样本或事件成功，不计Boss胜利。

角色2966同epoch14/version202真实Confirmed，ownerfalse/lease0，PrimaryFailure/CleanupFailure均null；道路仍[40]持久一致，native-reset是已处基点的NoOp，不扣币，Confirmed金币9974000保持一致。post五原实例均认证Ready、47依赖SHA匹配、四端口、未决0。账号/进度保留，健康不替代技能效果。

## 历史边界

[CUT7碰撞与旧两阶段测试门](lance-kill-event12-cut7-001-independent-audit-20261018.md)、[CUT8真Miss被旧稳定门误判](lance-kill-and-shield-line-cut8-001-boundaries-20261018.md)原失败继续保留，不回填。本次确证一个真实自然proc的完整公共延后End链，及原carrier三次自然移除后的有界后继准入范围；不宣布全部魔枪特性、所有概率效果、全部源神或双队Boss验收。
