# 当前近战属性结果与命中缓存 S45144

适用Impact `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`。正文偏移不含消息ID；多字节数值按已核codec解释，未知字段/枚举不扩大命名。

本页维护当前线格式和消费者边界。实现职责与成功范围见[模块说明](../modules/combat.md)，运行、测试和实机分别见[模块状态](../project/status.md)。新IDA查询使用[当前LAN端点](../project/ida-mcp-endpoints.md)，历史端点/样本不回填。

## 已确认布局与调用链

Zone ordinal443 / S45144，factory `0x1410D5250`。
reader `0x1404D3990`（adjuster `0x1404D397C`）→dispatcher `0x141168630`
→singleton `0x141F5E000` / vptr `0x1414C69C0` slot80→bridge `0x140435570`→cache producer `0x1404D4670`。
body长 `20 + 4*N`，不含两字节消息编号。

| body位置 | 线类型 | 对象位置 | 语义 |
| --- | --- | --- | --- |
| 0 | u32 | +32 | source actor ID，保留完整无符号ID |
| 4 | u32 | +36 | target actor ID |
| 8 | i32 | +40 | Field40，当前C_Enchant/C_ItemMallEnchant共享容器的原始lookup输入 |
| 12 | u16 | +44 | AttributeKey，目标属性更新键 |
| 14 | u16 | vector | count；原生循环按有符号i16且大于0读取 |
| 16 | N个i32 | vector | 按原顺序的目标属性增量 |
| 16+4*N | u32 | +72 | 当前flags，codec原样保留，普通分支取值待验证 |

bridge先对每个原值调用target virtual344，再创建按source ID分组的命中缓存。
当前Player virtual344为 `0x1403CD660`→`0x1403ECF60`，Biology对应槽直接为 `0x1403ECF60`。
AttributeKey0更新actorData DWORD+8并负夹0，即目标HP；key2/key12另有缩放，不能一律按HP处理。
缓存显示量由原值取负得到；本地codec只保存原signed值，不替调用方取负、生成伤害或解释flags。

**同一HP变化不能同时通过S45144 key0和S53742再发送一次。** 未来自动攻击发布必须与各连接已发HP基线协同，
当前普通攻击继续使用独立S219表现与S53742 HP同步。
2026-10-09新增效果日志的S45144子链，具体范围见下文；它不改变普通攻击结果资格。

命中缓存按array顺序/FIFO消费，没有新增wire sequence字段；除textkey命中外还存在本地deadline fallback，
因此不能宣称所有显示都必须等待hit textkey。确切时序与flags转换以研究报告列出的当前函数为准。

## 当前怒气第四档51245效果伤害子链

同版官服packet5498添加自身51244永久档，packet5813移除；期间8条S45144
packet5526/5548/5569/5598/5630/5657/5682/5705全部为自身source→同一biology target，
Field40=51245、AttributeKey0、count1、rawValues依次-4/-4/-5/-1/-5/-2/-4/-4、flags0。
窗口中还存在S219普攻起手/直接结果、S8941技能结果，但没有该目标重复的S53742 key0。
该时段关联确认当前51245使用S45144，不把这些包重新命名为51501技能结果或S219普通结果。
既有1003实现的V15来源按[停用规则](../project/server-reference-policy.md#v15参考停用-2026-10-17)只保留历史追溯；触发条件与伤害算法后续依当前资料、说明及实际结果校准，抓包邻接不证明每次具体触发条件。

当前映射由`CurrentEffectDamagePresentation(EffectId,AttributeKey,Flags)`显式输入，
51245本子集为`(51245,0,0)`；没有为全部1003宏默认这些flags。
`EffectDamagePackets.CommittedHp`接受已经提交的SceneHealthChange，编码实际ActualDamage的负值；
它采用实际伤害展示候选策略，致死overkill只显示实际扣除HP，不将计算原伤害替代native HP delta。
这项本地策略保证HP一致性，官服致死overkill表现仍没有该子集样本。

ZoneSceneRuntime以独立effect cursor在genericbiology HP同步之前消费同snapshot日志。
源必须是自身原lease，目标须previouslyKnown且active/terminal、incarnation匹配；
若已发送HP不等于该事件BeforeHp，先用S53742修正真实中间状态，再发S45144，
将sentHp设AfterHp。最终generic同步仅补final-minus-sent。
这样同目标多条effect和未发布的其他伤害/回血都不会让native属性重复相加。
新出现、替换lease或裁剪历史仅同步当前HP/出生，不重播旧effects。

新MCP原件与安全官服窗口在`work/exports/18.0.1.58_21b311448cd9/fury-on-hit-notification-20261009/`，
当前bridge82行、HP增量41行和cacheproducer574行均完整复核。
source/target只输出自身/其他身份别名，无账号、票据、密钥或raw payload。
效果状态和1003生产者的主链接入由SharedScene/效果处理器负责，本子链不等于全部目标技能已完成。

## 追加技能与效果编号的消息边界

2026-10-18修复：1999实际施放的C_Spell结果使用S8941技能编号，实际HP另以S53742更新一次；不得把技能号写入S45144的效果编号。52993/52994在技能文本表为“无我涅槃／罪恶永刑”，在效果文本表却为“召唤影武者／召唤影武者效果”，同号不能混用。公共结果元数据保留真实SpellSource及已结算命中类型，普通效果S45144与治疗出口保持各自职责。定向编码、双烙印连招实测及图形客户端待验边界见[修复记录](../history/implementation/combat/triggered-skill-result-namespace-20261018.md)。

## 证据与历史

字段、地址、原始导出及未确认语义保留在本页与[整理前完整记录](../history/snapshots/20261016/protocols/melee-attribute-result.18.0.1.58.md)。原失败、旧验证、旧部署、历史实现与当前支持分开保存；本次整理没有重新执行IDA、业务测试或实机验收。
