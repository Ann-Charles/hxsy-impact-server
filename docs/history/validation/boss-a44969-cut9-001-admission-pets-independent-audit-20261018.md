# Boss A44969 CUT9 首批战前入场与五宠独立原帧审计

本批 `work/logs/20261018/boss-a44969-cut9-001/` 已终态并正常释放。它完成五个真实持久角色入场、真实编队和五宠出战绑定，随后在战前的全员 Boss 可见性等待超时。**尚未拉怪，没有 Boss 战斗失败或胜利结论。** 原 failure、release 和其余原件保持不变。

## 原件与核对方式

独立读取4份批次 JSON，以及 console/post-fleet/post-verify/post-dependencies/post-ports 五份原件，共9份；审计前后 SHA256 和长度完全不变。1752条保存帧重新解析 S62569、S2962、S554、S36124 和移除包，没有仅采信 `IdentityQualified` 或捕获摘要的 bool。

审计结果及全部 SHA：`work/tmp/boss-a44969-cut9-001-independent-audit-20261018.json`；有界只读脚本：`work/tmp/audit-boss-a44969-cut9-001.py`。

资料仍绑定 Impact game SHA `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`、index SHA `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。本次 Map 是 `d04d3418-7d7a-4235-b87a-deee75b88e04`、PID37336，主 DLL `18dbd85b9211ee4c25636a0a0dc334081986c2834c074d6f08fa44cf2bade45e`；实际 stdout/stderr 的有限前缀、长度与 hash 已单列，不能据此声明后续批次无错。

## 五只真实源神的已观察范围

每位主人只有一条本人 S62569 槽0记录，其 runtime ID 与当前 C_Partner key 均等于所选源神；各自 S2962 槽0 level80，随后 S2962 status1、S554 active1。每只宠物在主人流恰有一次 S36124，真实特殊模板63500、level80、准确 Picture、HP/MaxHP和 master 字段均与保留的当前 Catalog 计划相等，五个 actor 各不相同。

| 主人/职业 | 源神 | 实际 actor | Picture / 模型 | 原生 HP = MaxHP | 绑定→释放（同 epoch） |
| --- | --- | --- | --- | --- | --- |
| 2962 剑盾 | 6 | C0000341 | 951011 / m951 | 125385 | epoch16，v221→223 |
| 2965 法书 | 106 | C0000342 | 661011 / m661 | 131654 | epoch15，v197→202 |
| 2963 小竖琴 | 7 | C0000343 | 979011 / m979 | 106577 | epoch16，v199→201 |
| 2961 双手斧 | 5 | C0000344 | 790011 / m790 | 106577 | epoch13，v69→71 |
| 2958 御神鞭 | 2 | C0000345 | 610011 / m610 | 131654 | epoch16，v103→106 |

master 分别为2962、2965、2963、2961、2958，没有把其他玩家看到的同一 actor 重复计算为另一只宠物。原 `Owner` 只读快照均 `OwnerPresent=true`、有正 lease 期限，各 epoch 与最终释放一致；原快照没有保存 owner token，因此不宣称从出生包重解出了 token/incarnation。star1、资源路径 `biology/mNNN.kfm` 来自保存的持久/当前 Catalog 计划，原生出生包没有 star 或 Partner key，也未做图形客户端渲染验收。

本批没有独立保存 C13189 出站字节；可独立重解的是实际 S554 active1 与准确主人出生。五只宠物共15个候选技能都没有实际动作或结果，本次不能证明伤害、治疗、友方 Buff、每招技能、连携、守护或手动技。

## 战前超时和实际释放

44969/C0000347 在四条近处成员流出现，原生 HP/MaxHP 均10815188；2958未收到其出生。2958当时在 `(583.107,307.633)`，Boss/队长在 `(511.0625,651.875)`，实际距离约351.7001m。原代码在移动之前等待全员已经可见，故无法越过前置；`Formations`、`Engagements`、`Casts`、`Encounters`、`Pacing`、`ContributionPacing` 均为空，完整帧中 S219/S8941/S47988 各0条。四条 S53742 均属于已记录的战前正常 `gm heal` baseline，不是职业或宠物恢复，未用战斗 GM 调伤/回复。

五角色按现有 `Role.Close` 顺序断开、`WaitReleased` 成功，`LocalFailures=[]`。该 helper 实际要求当前 owner epoch 的 `cold/ReleaseOwner` 已有 `confirmed_utc_ms` 且结果为 `Confirmed`，不是只看到 owner NULL；保存的 release 快照列出了同代最终 epoch/version、OwnerPresent=false、LeaseUntilUtcMs=0，但没有完整回执正文，不冒称可从原件重解所有回执字段。

前三只源神另有仍在线近处同伴流的 S34024 移除见证；最后两只没有仍在线近处观察者，不能补造其本人删除包。这是正常断开和权威释放证据，不是五宠死亡/收起矩阵。事后五原实例均认证 Ready、未决0，47依赖完整 SHA 匹配、四Gateway端口监听；健康不替代玩法验收。

## 新等待顺序的只读核对

Root已将顺序调整为：生成者本人先收到准确 Boss 出生→五人实际 Move/ack 到其位置→再等待五人都收到准确 Boss 出生。该依赖顺序正确，001不回填为已执行移动。

仍有一个具体前置风险已定向报告：当前先在旧位置 C13189 生宠，再将远处主人移到队长。宠物按实际速度/碰撞跟随，AOI按100/140m范围可能先删除旧远处宠物的本地视图；`ObserveBossEidolons` 却把任何 S34024 当永久 terminal，导致同一个活 actor 后续重入的真实伤害被截断。最小规避是**五名主人在首次 C13189/绑定前先用真实 Move/ack 聚集**，再保留 Boss 后的全员可见门；不造宠物传送、不替换原实例。本风险未在001执行，因为本次尚未开始聚集。本审计未修改测试/生产或启动下一批。
