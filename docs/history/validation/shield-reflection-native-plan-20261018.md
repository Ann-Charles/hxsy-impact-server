# 51404反射盾：当前公共链与最小原生方案

本次仅只读当前源码、当前规范库和既有ShieldLine/ShieldTransfer原件；没有IDA/V15查询、build、live、生产或测试修改。这里是可执行设计，尚未新增入口或运行，不能计作反射HP通过。

## 当前来源与效果

51404为当前target1自身技能，原时长200tenths；左60经50757的2210(51404,51370)替换效果根，技能仍正常登记为51404。当前最近ShieldLine原件实际NativeLearned中51404=98，不能给新专项固定填88或用隐藏51370作输入。重新入场时以本角色实际注册等级和分支投影为准。

51370完整图为：slot1条件3103(50369)、slot2即时1004(5,5)参与event、slot3 MaxHP2002(15)、slot4反射2037(100,20)，另有event header raw4096及event槽1/2。现行说明为反弹20%、MaxHP+15%，主武剑盾受击50%恢复5%MaxHP、10秒内部CD。**slot4原机会100，无需修改或强制任何概率；50%自疗是另一条有界观察，未抽中保留概率未观察。** Road50559可能另给51404等级/时长，保留实际既有Road并记录实际native TTL，不能硬认20秒。

现有完整消费者在 `CandidateCombatEffectRuntime.AttackMacros.cs:PrepareDamageReflection`：只处理实际正伤且非Miss的受击，使用该次入队时捕获的正式实例/stack，反向打实际攻击者。当前实现候选为整数 `receivedActualDamage * rate / 100`，概率为P1×stack；保留既有历史来源标签，不把公式称为官服已证。51370的单层P1=100/P2=20可天然形成稳定的正例输入。`SharedSceneEquipmentEffects.QueueEquipmentHit`捕获实际HP扣损和实例，经公共队列/共同HP提案提交；反伤不递归产生同类受击链。

反伤成功后使用 `CandidateEffectResolvedHealthChange(effect=51370)`、公共 `PreparePeriodicHealth → CommitPeriodicHealth`，真实源为盾玩家、目标为攻击Boss；`EffectDamagePackets`发布 **S45144(source=2962,target=Boss,Field40=51370,key0,negative delta)**。这条帧自己就是HP应用，不要求再有等值S53742，也不将它加两遍。该出口能与盾普通S219、主动技能S8941和其它效果的不同Field40分账；即使有其它被动同时打Boss，也不能把它们算反射。

当前反伤wire没有实例GUID，通用效果HP journal只含准确源/目标incarnation及effect。可通过本次孤立唯一51370/sourceKey的Add→Remove生命周期关联这条线，不伪称wire含GUID；如后续需要验证“同效果多实例同时反射”，再补精确typed来源，不能用本方案冒称已覆盖。

## 下一次最小一步

建议新增独立 **test-only `ShieldReflection()`** 薄入口，复用ShieldLine的两真实身份、入场、原生注册、实际Move/ACK、自然Spawn、本人流、正常Confirmed释放；复用ShieldTransfer的有界Map捕获和双HP时间轴。当前没有该CLI，登记前不可把以下设计参数当已实现。

1. 加载现有2962/2963，实际左60、sameTeam，均无出战宠；保留装备/Road，不删被动。实际移动到一个新隔离场地并收本人ACK，Harp站盾侧后方6–8m、在51703的25m内且避开原始line宽2。通过既有 `SpawnNaturalBoss(61103)`新生原模板（当前规范47级/13643906HP）保留Boss，不覆盖HP/等级/AI/概率。只要自然普攻正伤即可，不必等待20%线形技能。
2. 唯一一次合法普通拉怪，随后全部selection0+ordinary mode2、无宠物/技能攻击。等待初始已提交技能/临时被动后代完成；收一条Boss→盾的自然正结果及本人HP，**baseline无51370来源S45144**。其它来源若仍在，保留分账或将精确比例窗口标为受干扰，不能删Buff。
3. 等当前完整动作/CD门就绪，仅真实施放一次已登记51404，按其当前模型Hit/End+余量完整观察。确认本人准确51370的sourceKey/stack/TTL与MaxHP出口。在同一正式源保守活跃窗，收至少一条自然Boss正命中，以及盾→该Boss、Field40=51370的负S45144；Boss当前HP账含这条delta，只算一次。优先普通命中，技能同样可另记，不把两个不同cut混配。
4. 同一命中若有50%自疗，单独记盾本人真实恢复；由于S53742可合并恢复/扣血，不用“净HP差”冒充反射输入基础。无并发恢复且来源清楚时，再将反伤值与实际正伤×20%的整数候选比对；无法唯一确定基础则只验准确反伤来源/实际HP，不强判精确20%。
5. 不续Buff，等待**同sourceKey真实S28356 Remove**，不能只等广告TTL。排空删前已捕获的旧命中/反伤队列，取删除后新发起且实际cut也在删除后的自然正命中：本人确实受伤，Boss不再有51370来源反伤。删前capture、删后迟到的反伤另记，不能错误报到期泄漏；可借当前Boss全动作End/普通clock+本地出口guard形成安静边界。
6. 全程保持正常存活；仅战前允许既有一次setup满血，战中只能合法51703恢复，所有恢复/伤害来源都保留。真实Miss、未抽中自疗、来不及观察有限TTL分别为未建立，不改随机。需要时上限3轮自然CD后重新真实施放，每轮独立原件；第一次三段成立即停止。正常Close并逐角色同代Confirmed，不删除Boss/角色/库存。

建议必要配置仅：Map日志路径、证据目录、两个finite集合坐标、每段有界等待（建议30–60秒）、最大3轮；不提供反伤率、概率、持续时间或HP覆盖参数。严格PASS为：真实登记/左来源、baseline自然正伤、active准确反射Field40/源/目标及BossHP、同源真实删除后无新反伤、全部角色正常释放。受击自疗与MaxHP精确15%分别单列，不成为强随机PASS前置。

仍需实际验证的公共边界：反伤共同HP提交/准确source出口是否在真实NPC命中下持续工作；受击与自疗同tick合并后的独立基础；过期前已捕获事件的延迟边界；准确MaxHP增长/退场夹限。此次只确认源码可提供这些观测和具体最小方案，不将其写成玩法结果。
