# 本人动作最终冷却观察器修复（2026-10-18）

本次只改真实协议探针的公共 `FiveServiceLiveProtocolTests.Cooldowns.cs`，同时影响 `BossNativeSkillReady` 与 `PartyCast` 内部等待，不修改服务端冷却、命中、职业数值或业务数据。当前修复源 SHA256 为 `BD5C79F3331F3AFA9ECC2058B3B3DBC5B76A7694AC623D9A7DD7D5968CE27B17`；初稿 SHA256 `0419AE93672BE4CFF49802909D2211EBFC6A5D770E878F342CFC6D773984F29F` 的最小复现失败如下保留。修改文件 `git diff --check`、根负责人统一必要tests004编译及原有 `--native-cooldown-observer-repro` 定向运行已通过，实际证据另列；这不构成后续实战通过。

## 当前实际触发与来源

`work/logs/20261018/boss-b43680-cut10-001/team-B.json` 中，杖2964的51604在原生 S40994 `At=690018715376` 接纳，随后 S16863/cast40 `At=690018716842` 明确给出最终冷却228t。当前规范 `C_Spell.ini` 原38是300t、原75是51604；源 SHA256 为 `23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`。旧观察器只处理 S40994/S3857，因此未收到 S3857 时始终等待原38的30秒保守值，忽略了已在本人动作中实际发布的22.8秒。原件 SHA256 为 `5EC3F9A3D0214DBD253A28EF8B594468932C5E6863BBD1467DD364C65FC9981C`；console SHA256 为 `F77B9F87148E6B0D67ED17D4E47103367256B942CEBD3DFA0252F1295267836B`，原件不改写。

该轮两次52513输入分别距51604实际接纳4518.1622ms、21063.0828ms；后者距原生动作冷却结束仍有1737.0638ms。因此不能把这两个选择描述为“51604当时已可用却被低效恢复抢先”。51604本身也是当前根3001/period10的持续恢复。52513的恢复子图仅面向亡灵，已另由玩家恢复目标分类修复排除；匿名本人正HP不等于该次52513的精确来源恢复，原失败和此归因边界保留。

S16863全帧39字节：cast@2、skill@10、最终冷却DWORD@12、skipCooldown@38，**没有source actor字段**。本人限定来自现有生产出口：`ZoneSceneRuntime.cs` 只有 `item.Plan.Source == observerLease` 才调用 `TargetedSkillEventPackets.FromEvent` 向该连接发本机动作；该codec再用 `SkillCastPackets.TargetAction` 构造S16863。当前原生桥也以本机玩家作为动作来源。不能从目标字段捏造来源，也不将包含其他actor真实来源的S47988广播/宠物动作当作本机冷却。

## 观察规则与验证边界

观察器只在同一活连接内，已有实际S40994接纳的当前原75组，且组内现值仍为该接纳的 `S40994-accepted/raw38` 保守值时，接收完整39字节、cast>0、skip=0且显式正冷却的S16863。它以该动作接收时刻起算最终冷却，再保留原100ms本地等待边界，并唤醒等待者重新计算。cast只消费一次，防止保持/重复动作重新启动期限；alias仍按规范原75共同归组。

S3857已有缩短、延长和明确零剩余语义不变。若它先替换了接纳保守值，后续S16863不覆盖；若它在动作之后到达，仍可正常调整。S16863的CD0表示客户端默认计算，skip1是跳过重算，二者均不当作清零。无准入、未登记/错组、未知长度、cast0、旧连接和S47988保持原值；既有S3857未知向量仍保留可见诊断。

必要case加入已有无DB/无socket的 `NativeCooldownObserverRepro()`：保留原迟到准入、拒绝、S3857缩短/延长/清零、连接退役和格式拒绝检查，新增本批真实51604两原包、228t替换300t、严格到期、同组alias、一次消费、S3857先后顺序及上述不接纳类别。这些是包/时钟最小复现，不是职业治疗、Boss胜利、概率或真实账号验收；未新建夹具或角色。

根负责人必要tests003编译0警告/0错误后运行最小复现，旧用例前缀完成，但新用例在 `Current Staff raw fallback did not start at actual admission` 停止。原日志 `work/tmp/native-cooldown-cut10-wire003-repro.log` SHA256 为 `E13EE25167D870DA9942C80FD3944BE8F38C8961BE9BDC49CD40CEAF00ECA90B`。原因是新增断言把总期限30100ms误当作首次调度期限；既有等待器单次 `delay(Math.Min(remaining,30000))` 先调度30000ms。修订仅改复现期望、不改观察器或实际期限，并新增先满30000ms、仍待100ms、再+99ms未完成/+1ms才完成的纯时钟检查；228t实际动作覆盖及全部已有门继续保留。旧失败不回填为通过。

## 冻结004必要验证

根负责人沿同C10生产Core完成必要tests004增量编译，0错误/0警告、6.8秒，构建日志为 `work/tmp/ten-profession-native010-harness004-build.log`。冻结出处 `work/tmp/ten-profession-cut10-wire004-checkpoint.json` 对应 `work/build/ten-profession-cut10-wire004`，Test SHA256 `73CC49CBC95AA5664ADBA02DDEFB459E81458524E41F951B9F6258AEADFCBDD3`，Core SHA256 `AA8039E357DB7849A34DCFB8F37786AD724B65C25029ADCA918100C85AC0D084`；其中本文件记录的修订源SHA匹配。

随后仅运行必要 `--native-cooldown-observer-repro` 并实际PASS：包括原六类等待/更新边界、完整30100ms与首段30000ms的区别、本人228t替换、alias/一次消费/S3857先后及排除类别。日志 `work/tmp/native-cooldown-cut10-wire004-repro.log` SHA256 `D806D6C0143EC67046771B1367207287C11E40685976CF03AABDB1D76B8672FC`。这是无DB/无socket的原生包/任务时钟最小验证；不宣布B队胜利、玩家治疗公式、其他Boss或全量回归通过。
