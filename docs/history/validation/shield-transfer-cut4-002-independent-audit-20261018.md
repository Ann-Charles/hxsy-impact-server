# 剑盾2075 CUT4第二批原帧独立审计（2026-10-18）

原批次 `work/logs/20261018/shield-transfer-cut4-002` 保留failure，不补造complete。四份原JSON在独立审计前后SHA均相同；实际Map追加区间18694bytes的SHA为`1406A6C85DCE0D638770074F752C2FB32AA9F0603F8EC6563A9BB3E19D76EA2A`，与原捕获一致，typed行也与原字节区间一致。明细为 `work/tmp/shield-transfer-cut4-002-independent-audit-20261018.json`。没有启动账号、构建或操作服务。

第一次正例严格通过逐点核对：同原实例`7192d23843f3443687fb2b1853d9617d`，input9930、share3475，floor35%准确；NPC59114实际结果6455，琴本人HP−6455；盾70906→68648、本人HP−2258，原hex、绝对Before/After与三方非空incarnation一致。随后双方三个实际来源S28356建立barrier，到期反例窗口来源者无负HP、无typed分摊；窗口内NPC实际结果10099，琴HP还合并了531 DOT，不能把总−10630当作本体10099的单独伤害。

第二次施放真实接纳并产生新实例`193a8fd04fe1477c940ef3650b097919`。原正例窗口内可确证typed DOT input531/share185、来源者64592→64472及本人−120、受益者−346；缺少该cut独立NPC结果，所以原`TypedPositive=false/partial`保留。窗口里另一笔普通NPC伤害先于新关系原生发布，不能与这个DOT拼成完整直接正例。后续同实例仍有真实分摊，但存在多cut HP合并，未逐项宣布全过。

原harness在第二次窗口后调用`ReturnToSelection()`，该公共原生退选明确等待10.25秒，超过本次约8秒关系。真实盾51410/51443于UTC19:44:28.993743/28.993773移除，琴51410于19:44:29.253977移除；琴在19:44:33.263997由本人HP4297→0，NPC59114结果10162于33.265518到达，约1.52ms后，符合真实过杀后只扣剩余4297的致死切。它在关系删除约4秒后，且原帧仍处于退选倒计时阶段，不能证明原关系期限内caster离场停止转伤，也不能称琴存活。

最小测试修正改为正常Close连接后等待真实权威释放，先保存退出前/Confirmed后的checkpoint；不清owner、不伪造回执。正例必须等实际同typed直接NPC cut的双HP唯一配对才截窗，并继续保留all-cuts严格门。negative窗口可记录上述合法致死格式，但必须明确自然死亡，并仍要求原期限内的实际受击；过期后的致死不提升为离场隔离证明。

终态两人均Confirmed、owner不存在、lease0：盾2962 epoch10/version171，琴2963 epoch11/version187。受控Boss不计击杀或五人队胜利。下一场的复活使用现有公共C9356/u32 mode4和S57178/HP1，或离线死角色重新连接时既有正式dead-login复活流程；随后仅在新encounter之前建立一次实际heal基线。不得在战斗内用GM恢复补造生存结果。
