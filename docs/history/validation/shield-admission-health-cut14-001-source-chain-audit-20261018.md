# C14 AdmissionHealth001：恢复呈现缺口独立审计

本批在首次51703准备恢复后以 `observation-incomplete` 退出。真实输入已接纳、动作完整、受益者HP61305→66331；但**双方连接保存的1177原帧均无S219**，不能解释成“恢复包已发给2962，只因筛2963漏掉”。扩大observer范围本身不足以使这批旧原件通过。51404尚未输入、ActualSource=null，高HP退出/再次入场分支未进入。

原件目录 `work/logs/20261018/shield-admission-health-cut14-001/` 七文件SHA审计前后相同；详细JSON `work/tmp/shield-admission-health-cut14-001-independent-audit-20261018.json`，SHA `41349076DE547C49D6D5627A415421639516C91DCE36548A0D7308945F6105C4`。只读生成器 `work/tmp/audit-shield-admission-health-cut14-001.py`。没有改写原件或用后来源码回填成功。

## 原帧证据

| 原帧 / 时点 | 收件人 | 准确内容 |
| --- | --- | --- |
| S4038 At746973288917 | 剑盾2962 | 原HP偏移35：61305；Max66331 |
| C59811 At747027783737 | 琴2963实际输入 | `A3E9F7C9920B00000000`，51703、target2962 |
| S40994 At747027934452 | 琴2963 | `22A0F7C914000000920B00000101`，skill51703、20t准备、target2962、接纳 |
| S16863 At747048203730 | 琴2963 | `DF415E000000920B0000F7C906000000D9C60C4483E80344000000001908000000000000000000`；cast94、target2962、skill51703 |
| S53742 At747054030330 | **受益者2962本人** | `EED1920B00000000A2130000`；actor2962/key0/i32+5026；61305+5026=66331 |
| 完整观测至At747080067191 | 双方 | Accepted=true、Actions1、Complete=true、0拒绝/取消/失败；S219共0条；S45144共0条 |

Tap在两连接打开时保存每个解密packet，没有过滤219；对Opcode及原Hex `DB00` 前缀分别计数均为0。原 `ActualRecoveryPresentations=[]`、`SourceQualified=false` 正确保留了实际未观察的呈现。原PartyCast.TargetHpDelta=0来自琴端窗口，不可据此否定剑盾本人+5026。安静窗口、一次真实技能和实际满HP属于可验事实；匿名S53742未编码技能/治疗者，不升级为数值独占来源或51703未夹限治疗强度。

现有 `HealingPackets.HpRecovery` 协议为20字节：opcode0、source u32@2（恢复为0）、target u32@6、signed amount@10、flags u16@14（0x8200）、animation u16@16（FFFF）、opaque u16@18。该包仅恢复数字，HP须独立S53742。这里只列已有producer/decoder契约，**本批没有可引用的此类原帧**。

## 公共原因与边界

当前顶层友疗进入 `PlayerSkillExecutionAdapter.Recovery.CreateTopLevelRecovery`，保留实际skill为EffectId、TopLevelSpellRecovery=true、EffectKind1；共同 `PrepareRecoveryBatch → PreparePeriodicHealth → CommitPeriodicHealth` 在ActualHealing>0时写入实际Source/Target incarnation的effect journal。它不依赖另造Buff或玩家peer生物出生。

C14 `ZoneSceneRuntime` 的journal原选择门只允许Source为observer自身，或原召唤物owner；对异己目标另要求native `previouslyKnown/sentPositions`。受益者视角目标准确但source不是自身；琴视角source准确但友方玩家并不进入Biology native AOI。`LocalSceneState`只选择Biology，`ZoneSceneRuntime.PlayerVisibility`明确businessPlayerInterest不能伪装native sentPositions。两端因不同门拒绝呈现重放，之后受益者正常最终HP同步仍发+5026。这解释原帧，不构成HP提交失败或高HP入场失败。

修复另在C15候选中只允许exact ownTarget且ActualHealing>0的已提交事件由受益者本人重放；保留原Source/Target身份fence、Before校正、cursor及一次HP基线。S219使用source0而只引用已初始化的本人actor，不把未知peer塞进codec，也不增加NPC/PVP伤害入口。此报告不预先声称候选已构建、发布或真实重放通过。

## 固定Map与释放

原Map实例 `8259b98f-8acc-437e-981f-88e7dad3c7ef`、C14 Core `4F5A030FCD075F698A23BD6FEA348FE80259B5331A48355CF33A31E58EADE709`。stdout固定 `[1715893,1719931)` 共4038字节，SHA `2DD100BE2BDF37B6BE1A4F4A6AC961930C830290E48DD3B72C4B7F81399F2CA9`；同目录stderr `[0,0)` 0字节。两保存文件均与原路径该固定区间逐字节相等，原ScopedFaultBlocks=[]，UnexpectedIncoming=[]。普通Map事件109不支持条件的retained记录与一次37358 chance-miss照常保留，不冒充本恢复或高HP失败。

双方正常Close及真实Archive Confirmed：剑盾epoch31/v297、琴epoch31/v245，OwnerPresent=false/Lease0；RoadMatched、InventoryMatched、Confirmed均true，Cleanup=null。最后Close后观察channel结束不误列为原本呈现前的服务observer故障。角色、账号与业务数据保留；不修改中央/status，不执行live/build/服务/PG。
