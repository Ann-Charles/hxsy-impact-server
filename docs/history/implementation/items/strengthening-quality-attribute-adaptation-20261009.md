# 实例六品质与强化属性合成（2026-10-09）

后续B26已接入四槽六属性、效果及攻击元素；本文非零组合保护描述属于本阶段历史，
当前成功范围见[品质词条战斗适配](../combat/quality-combo-combat-adaptation-b26-20261009.md)。

## 已确认的当前版本证据

Impact 18.0.1.58，模块 `game.bin`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，
image base `0x140000000`。本批先执行 `uv run --frozen task ida:check`，
经 MCP13336 核对模块与哈希，再读取 `0x1404BADC0`；未直接读取 IDB。
原件：`work/exports/strengthening-quality-attributes-20261009/identity.json`、
`quality-attribute-consumer.json`。此前完整调用链见
`work/exports/strengthening-attributes-20261009/item-tooltip-attribute-tail.json`。

`0x1404BE550` 在 `0x1404BF0D7` 调用 `0x1404BADC0`，位于强化主属性增量之后。
品质消费器逐项读取六个 unsigned byte，分别写六个属性缓存：

| 实例偏移 | 属性 | 缓存偏移 | 消费地址 |
| --- | --- | --- | --- |
| +136 | 攻击 | +216 | 0x1404BAE27..0x1404BAE74 |
| +137 | 暴击 | +220 | 0x1404BAE85..0x1404BAEC2 |
| +138 | 速度 | +224 | 0x1404BAED3..0x1404BAF10 |
| +139 | 最大HP | +228 | 0x1404BAF21..0x1404BAF5E |
| +140 | 防御 | +232 | 0x1404BAF6F..0x1404BAFAC |
| +141 | 闪避 | +236 | 0x1404BAFBD..0x1404BAFFA |

伪代码（各乘法及减法保留 float32，`lroundf` 为半值远离零）：

```text
Pmain = 武器攻击品质 / 防具防御品质
q = Pmain == 0 ? 1 : f32(f32(Pmain - 100) * 0.01) + 1
强化增量 = lroundf(f32(f32(f32(模板主属性 * q) * 强化增量百分比) * 0.01))
缓存主属性 += 强化增量
for 每个属性i:
    if Pi != 0:
        delta = f32(f32(Pi - 100) * 0.01)
        basis = 模板需求等级 <=75 ? 当前缓存属性i : 初始标准化基础向量i
        缓存属性i += lroundf(f32(basis * delta))
```

因此不能把六品质统一设为100，也不能合并成一次 `round(模板 * 倍率 * 品质)`。
当前10002攻击142、+1配置倍率1.02、攻击品质120：强化先加3成为145，品质再加29成为174。
品质增加部分来自强化后的缓存，是当前消费器的实际行为。
`15 * ((110-100)*0.01f)` 落在1.5略下方，品质增量为1；不能替换为 decimal 或预先除100。

## 本地接入与边界

`InventoryItem.AttributeQuality` 使用 `ItemAttributeQuality` 六项实例字段；null旧实例按六项100消费，
不重掷、不把默认值写回实例。`StrengtheningAttributeFactors` 只携带所选主属性的品质，
packed强化状态仍仅含阶数与独立配置增量百分比；潜力、绑定及品质码不参与倍率替代。
`ClientStrengtheningAttributeCatalog.BuildItem` 按上述顺序产出单件六属性。
`ClientMainWeaponStrengtheningAdapter` 消费该贡献，之后才合成角色主动百分比效果，避免第二次乘品质。
`StrengtheningAttributeStore` 在调用者事务内读取实例，只写角色派生字段，不写任何实例品质或强化状态。

本地重建仍限定此前已映射的 class4/level1初始装备和type9主武，模板原始六属性读取规范资料库，
不宣称已恢复客户端标准化预算或高等级成长；`ApplyQuality` 提供显式增量基值入口以保留原生>75分支，
当前一级装备不会触发它。后续B26已消费非零`QualityCombos`的四槽六属性、比例、已映射效果与攻击属性0..6，
真实110178及NPC514对应19项type9一级池已做定向资格验证，不能继续将所有非零组合描述为拒绝。
原生额外属性索引6/7/9/15、原25/26非零或攻击属性>6仍明确拒绝；未知效果宏保留待消费列表并阻止完整战斗资格。
详细来源、成功范围及剩余保护见[B26品质词条](../combat/quality-combo-combat-adaptation-b26-20261009.md)。

V15买装备及`RandPlusParameter(0x485AA0)`的quality4六独立110..120区间沿用主负责人已读候选业务；
这不是当前Impact官方概率证据。本批未重做V15生成链，六品质的当前消费顺序来自以上Impact样本。
当前DataItem线布局与SQLite schema9由购买负责人独立适配，本批不修改其文件。
旧文档的固定100政策和`2052/100/100`线值已被本次实例品质适配替代：
旧实例+1仍packed2052，六项100的两个DWORD应为`0x64646464/0x00006464`。

## 验证

使用`work/tmp/strengthening-attribute-short/ShortCheck.csproj`独立运行器及work/tmp新建SQLite。
本轮记录：`work/tmp/strengthening-quality-build.log`、`work/tmp/strengthening-quality-short.log`。
覆盖六独立轴、零/100中性、float32舍入、强化与品质顺序、武器攻击/防具防御品质选择、
主动8%效果在品质之后合成、重复重算幂等、事务回滚、重登保留品质/潜力/绑定、未知JSON与金币/HP保留。
数量型强化成功和失败另核对六品质、品质码、四槽组合完整保留，潜力与强制绑定不会覆盖这些字段。
强化迁移fixture降回schema7时同步删除schema9品质列；S17962/S4480继续核对同一DataItem实例编码。
最终构建零warning/error，三个短检组（属性、强化业务、Session）均通过；限定六个代码文件的格式verify及diff检查通过。
本批未操作真实账号、运行库或游戏/服务进程，实机待验收；阶段统一check留给主负责人收口。
