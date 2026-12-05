# 拳刃左路次数耗尽探针201：未证明及冷却重合归因

## 原批次结论

201仍为正式exit1／`unproven`。它实际发送并接纳了四次52836，随后因“第四次没有可区分的剩余完整冷却”停止；**没有第五次请求、拒绝或自然恢复输入**。不能把四次接纳写成次数耗尽通过，不能引用不存在的Map第五次`Cooldown`原因，也不能把后续观察超过6秒解释为第四次原输入已过窗。

真实保留角色为2973，拳刃class256、左路0／专精60，观察目标为被动47941，actor`0xC000035B`；这不是Boss战。原目录为`work/logs/20261019/remaining-knuckle-repeat-exhaustion-left-201/`，起止17:29:25.7963808至17:29:50.238383+08。其26份原件未改；逐份完整SHA与时间推导见[独立201审计](../../../work/tmp/remaining-knuckle-repeat-exhaustion-201-derived.json)，SHA256=`8ebbf128659944c19b89b3822f602e6f39beb5e86d17c2411107768c49b4ead1`。

本轮审阅没有发送协议、查询PG、构建或操作服务。h199测试构建证明与node190产品源码身份分别留在原件／审计，不能以构建成功替代本批次玩法通过。

## 实际输入、结果与释放

下表以第一条真实S40994接纳时间为零点。时间频率由各原receipt的request／action与毫秒数独立核对为10,000,000；原request stamp、UTC、报文和完整frame均在审计中。

| 输入序号 | 实际发送／接纳秒 | 实际cast | S8941正结果／总额 | 目标HP增量 | 两个S3857 |
| --- | --- | --- | --- | --- | --- |
| 1 | −0.0257632／0 | 10 | 5／142035 | −142035 | 52836与52205各10t |
| 2 | 1.6143429／1.6309903 | 12 | 5／167846 | −167846 | 各10t |
| 3 | 3.2197763／3.2408364 | 14 | 5／200033 | −200033 | 各10t |
| 4 | 4.8264942／4.8404992 | 16 | 5／189971 | −189971 | 各10t |

四条均各有一条真实S40994接纳与一条自身S16863动作，拒绝／Failure／Cancel均为0；第四S16863自身cooldown也为10t。完整连续观察内共八条S3857，只有上述10t值，没有先full后short、零CD清理或遗漏的52205别名full包。S3857公共publication先于Started；普通52836的Started只写接纳／动作，不另发普通S3857，未发现一个额外普通CD出口覆盖full的证据。

20条主技能正结果合计699885，九条目标S53742 key0实际增量合计−699885，一致；没有将C_Enchant表现或同一HP重复计算。目标初始HP1999999999。最终清理所见kill capture是正常观察目标清理，不能当Boss击杀或靠这20条伤害击杀证明。捕获dropped=0；原Map追加4364B、起始byte86262、SHA256=`b8debb74784326108b055daf5a55fc547e1ae28aaedf72d5696e12f54ce8baa6`。选定runtime fault marker未出现；已知被动47941无AI动作诊断仍保留，不能据此宣布全场景健康。

原admission由epoch19／asset286／owner false进入epoch20／asset286／owner true。正常退出原件记录`Confirmed=true`，最终epoch20／asset289／owner false／lease0，`Retained=true`。本审阅没有另查PG来覆盖该原回执，也没有清owner、删账号或删角色。

## 第四次10t的数值解释

当次十四条S8825的Speed均为11377；S57191 key1022实际值100，现有出版编码为`10 × combat.recovery-rate-extra`，所以公共输入Extra=10。已核当次真实073装备／被动／Road／Expert及可达资源触发源，没有将同职业合法重置能力误删。详细当前原值、来源与float32逐步重建见[冷却归因审计](../../../work/tmp/remaining-knuckle-repeat-exhaustion-201-cooldown-cause.json)，SHA256=`d49f4786cb4f60ee5ee8e747b96ebd5287766e02d35513e8d810f0b3eb2bd09f`。

当前部署公共算法在level85将demand夹到280；在已核initial／group修正为0的来源条件下：

```text
recover = float32(11377 / 280) = 40.63214111328125
effect = float32(10 / 10) = 1
normalRate = 41.63214111328125
corrected = float32(float32(100 × (100 − normalRate)) / 100)
          = 58.367862701416016
FullCooldownTenths = truncate(corrected) = 58
```

故完整冷却为5.8秒。第四次真实接纳在4.8404992秒，剩余约0.9595秒，按现有ceil出版恰为10t，正好与reentry10t重合。接收时差并不是直接序列化的Map elapsed；这个重建解释了当次包值，却不是读到了私有Remaining或FullCooldownUntil。它足以排除“看到第四10t就必须是repeat业务bug”的推断，仍不能单独证明第四次真正清零计数。

原helper等到第四次完整Motion End后才审查，观察结束为6.3677053秒，此时5.8秒full和6秒window均已过去。**原发送4.8264942与接纳4.8404992均确实在6秒内**；End过晚只影响后续第五次验证预算，不能倒过来解释第四次的值。真实full小于固定10秒也不是缺陷；不得改速度、装备、window、次数或完整冷却公式来让探针过门。

## 公共状态与合法重置来源

公共repeat owner为准确`ScenePlayerLease(actor, token)`和group52205；首次真实接纳建立3次additional及6秒window，后三次递减，最后一次按首次full deadline切换。只有实际资源提交后的Prepare／Commit消费次数；Map preflight在资源边界抛出私有完成信号，发生在repeat Prepare之前，不会把预检当接纳。这也解释实际cast10／12／14／16的编号间隔。

已核该状态唯一公共写入／移除位置、别名52836→52205、publication、clock prune、profile安装与普通动作结束。现普通pending在最终配置cut提交后移除，不要求等待1.5秒Motion End。没有发现201中的明确重置／shift包或full被普通Started包覆盖的证据。

同职业仍存在合法重置路径：52206经当前根替换52259→caster child120888，条件120889后1085(52205)调用公共Reset并移除repeat状态。201仅发52836，没有52206，也没有120888／120889实际Buff；“源码可达”不能当作本批次已执行，且不能为排查201破坏该合法能力。真实可见触发50546／50858／52244／53136及相关Road、装备、套装已留原值审计。

## 探针修正与待验

原strict门“第四剩余full > reentry10t”保持。后续只调整探针的合法等待：当前Catalog→Motion→公共hit expansion提供完整配置cut；每次必须捕获唯一实际动作、配置数量的本体正结果和匹配HP，等最后配置cut、实际native结果、独立global gate及真实short CD结束后再发下一次。不能用硬编码五条、缺cut、SkillPending或重复请求凑数。完整Motion End作为连续观察边界，统一在自然恢复之后等完，不再阻塞四次窗口输入。

草稿位于`work/tmp/remaining-repeat-exhaustion-pending-cuts-draft.cs`，SHA256=`69f27024ddaa08487b82d404e5cf672560833a4551ff9e5ee159675976bf3bc0`；冻结清单为`work/tmp/remaining-repeat-exhaustion-pending-cuts-draft-freeze.json`。root已另行核SHA后将其安装到测试partial，原201版保存在`work/tmp/remaining-repeat-exhaustion-before-pending-cuts.cs`；安装记录为`work/tmp/remaining-repeat-exhaustion-pending-cuts-installed.json`。SixProfessionBatch未因这次等待修正再变。此处仅记录安装，不宣称已编译或已跑新探针。

下次仍须：四次实际接纳；第四可区分full；第五在短间隔后、full之前且原6秒内实际发送与拒绝；独立Map明确`Cooldown`而非`SkillPending`；真实完整CD自然恢复后重新接纳；完整日志及正常Confirmed释放。缺任意一项仍为未证明。不存在native wire Remaining字段，计数清零只能以当前公共候选状态和上述实际拒绝／恢复链作有限推导，不是官服次数算法确认。
