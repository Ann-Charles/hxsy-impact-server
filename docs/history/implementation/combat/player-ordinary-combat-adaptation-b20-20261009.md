# 玩家普通近战输入与共享实例执行接入（B20）

> 2026-10-09 文档校正：本页实现/未接入清单限定标题所示批次；后续成功提交和请求闭环见[B18自动攻击](../scene/automatic-ordinary-combat-adaptation-b18-20261009.md)、[B23请求成功子链](four-request-chain-b23-20261009.md)及[B28战斗修复](combat-live-fixes-b28-20261009.md)。仅内部TryDamage测试、结果缓存或候选公式通过不等于所有玩家技能和实机画面完成；旧拒绝与测试结果保留原时点。

日期：2026-10-09。当前输入与布局已确认；V15 空效果业务作为候选移植。
本模块走通本地已实现的正常、一级职业4、无主武器 starter 分支的起手、命中裁定、
延迟切片、权威 HP、仇恨和死亡生命周期。它不代表所有 C31053 模式、武器、效果及奖励均完成。

## 样本和证据

- 当前 Impact 18.0.1.58：模块 `game.bin`，base `0x140000000`，SHA-256
  `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
  packageindex SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- 当前分析仅用 `http://127.0.0.1:13336/mcp`，开始时 `ida:check` 成功；查询代码
  核对真实模块与完整输入哈希。新原始结果在
  `work/exports/18.0.1.58_21b311448cd9/player-melee-chain-20261009/`。
  部分大型函数保存定向行及完整行数，不能把选段标为完整反编译；其他函数原文保留。
- V15 ZoneServer：base `0x400000`，SHA-256
  `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，
  独立端点 `13338` 的 preflight/真实身份已核对。算法复用
  [B19 玩家普攻重建](../../research/v15/v15-player-ordinary-attack-reconstruction-b19-20261009.md)，
  不用 V15 消息号、字段偏移或资源充当当前依据。
- 本批规范库只读核验前后 SHA-256 为
  `41ba1538a37999c8bde9571279b287083c1de7e41d459f8380a41eb80e73c0e6`。
  `canonical-model-before.json` 保留全部 core 表行/ID 指纹、原8个 KFM 完整行指纹和
  `model_resources` AUTOINCREMENT sequence=8。新4原件待主线程统一离线导入，
  运行只从同一规范 SQLite 取资料，manifest 和 raw 不作并行运行数据源。

## 当前玩家输入闭合

| 输入 | 当前样本证据 | 使用范围 |
| --- | --- | --- |
| 攻击周期 | S8825 对象 u16+60，`1404D08C0` 按0.1写 PlayerData float+56；`140477CF0` getter，`14052FC60→1403D0730` 延长本地普通攻击时钟 | 使用该最终缓存的 tenths；不把面板 Speed+80 当攻击间隔 |
| 未装备主武器默认范围 | `14052EF70→1403C9740`；当前参数原key85原列2=2；主装备虚+872查询slot5，有武器则另取模板word+588，runtime另有覆盖/加项 | 仅当前无slot5武器/无实现中的范围效果；参数从规范库查询 |
| body | `1403C3970` 读 appearance QWORD+24 bits36..37，调用 `14047E5D0` | 0/1/2/3→g/b/l/s.kfm |
| player目录 | `1402F6230→140EB4ED0` 建 type6 `char/model`；`140EB4AC0` 加 `..\\` 和body文件 | 规范虚路径仅放开 char/g.kfm、b.kfm、l.kfm、s.kfm |
| 普通动作 | 构造/重置 `1404E6190/1404E6F20` 写 main family DWORD+440=0；实际虚+184 `1404E6230` 查表 `1414CBCE0`，该表首项1020 | 正常初始 family0；必须验证实际KFM action和当前Motion timeline，无资源/缺key不构造攻击 |
| 两伤害缓存、暴击和百分比 | [B19 当前进攻属性](../character/player-offensive-attributes-b19-20261009.md) | 两伤害值相等才解决本分支主武选择；不同缓存待实际武器桥接，百分比仅接受精确整数 |

当前完整默认动作表含22种 family，不能统一将所有主武器当1020。自身 wrapper+209
的动作改写在 `140472290`，也不扩大为本分支已支持的形态。
范围为当前默认参数+现有本地玩家半径+调用者给出的目标半径+V15 padding1.5；
半径和 padding 在 provenance 标为本地/V15 策略，不宣称当前完整官方距离公式。

当前 `Weapon.ini` 是8列外观资源表，不能从中伪造武器攻击间隔、EQWave 或耐久属性。
当前角色个人 `ExtendedProperties` 是货币余额，非战斗效果；金币等非零不妨碍普通进攻缓存。

## 四种当前 KFM 原件

当前安装 `F:/GAME/hxsy/AuraKingdom_Impact` 的 game/index 与登记快照一致。
每件均核对原 packageindex、name/folder hash、NFS容器 SHA、offset/header、完整 zlib 原件和 payload SHA。

| 虚路径 / model key | 完整 payload SHA-256 | 动作数 / 字节 |
| --- | --- | --- |
| char/g.kfm / g | `7fb01ddb7648256c24998cf973bc99d2a9650e67dacee0f2fa3390b4678fab90` | 1150 / 10617418 |
| char/b.kfm / b | `88ed63b19b90836f6fb828f1c210c133781358b172067a7a1fa4ec5889c2cd2f` | 1150 / 10617418 |
| char/l.kfm / l | `958e887c9a5d66750f4b23fb6cebb72e0846868533d292bd200508d8a89cd1f1` | 1138 / 10397366 |
| char/s.kfm / s | `9025ab0c0ec332cba4be0eff6d3d4ce208c32ba9f44976cb0117d60402e74165` | 1138 / 10397366 |

完整 KFM parser 消耗全部原件；1020各自 KF 引用为原 body 的 attack01、sequence0。
当前 Motion 的普通 `hit=0.627868s`，各body的 `end≈1.1333s`。
现有明确的 current seconds→V15 tenths 截断适配在周期20时产生600ms切片；
`_hit`/`_hit1` 等没有冒充普通命中。见 `player-kfm-action-validation.json`。
这证明静态资源和当前 cache linkage，不代替实机成功加载/播放确认。

`combined-model-import-manifest.json` 合并原8个 Biology KFM 与新4个 body KFM。
现有 `client:models:import` 任务即可导入，独立 verifier 支持严格上述char子集与
`--capture-existing`；after使用before报告作 `--baseline`，检查原8 bytes/provenance/ID
完全不变、旧core完全不变、sequence只增4。没有重建原8资源或改它们的证据字典。

## 目标属性与执行链

`SceneBiologyPlayerCombatProfile` 使用当前type5、当前71列 C_Biology、当前模板等级与
现有候选攻防属性。原列23由当前 `14120FF29` 存为 DWORD+280；**当前业务语义仍中性，
这里采用V15原列23 Dodge含义作显式候选映射**，不把它标为已确认的当前最终 Dodge。
完整确切空token按现有当前 parser 空转0语义处理，并保留 `DodgeWasEmpty`；缺列、坏token、
空白或溢出不退回0。防御复用现有低等级、空效果候选计算，不能将目标 Dodge 恒置0。

```text
当前 mode0请求 / 当前来源租约
 → 新鲜inventory+正常starter profile+body+KFM1020+Motion命中key
 → target actor/incarnation、当前template defence/dodge候选
 → shared gate验证来源cache / 双方存活 / 目标普通敌对
 → V15独立0.8请求冷却（先写再查距离）
 → 明确的无主武器资源能力（新鲜inventory确认slot5空）
 → 玩家专用命中/暴击/伤害结果（一次roll）
 → Started journal，延迟命中切片
 → shared HP提交、实际伤害仇恨、Death记录、CutCommitted journal
 → 与HP同一gate快照的事件、S53742实际HP增量、S219起手/FFFF结果
 → 现有普通怪死亡cleanup/generator通知
```

核心 `SharedScenePlayerOrdinaryCombat` 与biology→player执行器分开。
每次scene dispatch每player最多一个cut；miss只消耗首key，保留总伤害拆分及末片余数。
持有完整来源lease、目标incarnation和offensive-cache revision，换登录/目标死亡/
profile变化会撤销旧切片；主动取消保留请求冷却。攻击启动和切片journal最多2048条。
目标末次致死结果可用死亡记录核对已退役incarnation，发送移除前仍能识别。

无slot5主武器是 V15 耐久的已确认 no-op 资格；缺失inventory结构/adapter不能默认Accepted。
装备耐久提交若改变进攻缓存，需要新的 attacker bridge，不能用旧缓存结果继续攻击。
验证在资源回调之前完成，资源回调不允许重入共享实例。

当前S219普通成功链的模型结束会经 `4590E0→3ED030→472B60` 清动作mask、目标关系和
manager168状态；C31053普通producer未设置技能1448等待锁。没有凭空增加普通ACK或
猜测S64242编码。具体transport由共享事件消费者接入。

## 验证与剩余边界

新增 `SharedScenePlayerOrdinaryCombatTests` 覆盖一次资源提交、等时key每次只提交一片、
HP/结果、独立请求冷却、取消、非法Dodge不触发资源、距离失败先消费冷却、旧登录租约、
显式no-main-weapon资格、货币变化不改变进攻缓存、致死片实际5HP与表现95分离、
原子journal快照以及retired同incarnation/错误incarnation。静态4KFM完整解析独立通过。

仍需继续移植：装备主武器和两缓存选择、非零EQWave、武器耐久扣减及归零重算、强化后
进攻属性、战斗效果/触发器/变身/骑乘/浮空、复杂友敌资格、特殊可破坏对象、完整mode1用途。
已有Death/cleanup/generator记录不是奖励收据；经验、任务进度和掉落发放尚未在本模块实现。
这些边界必须保留在RMI进度中，不能因starter普通分支实际执行便称整个RMI所有业务完成。
