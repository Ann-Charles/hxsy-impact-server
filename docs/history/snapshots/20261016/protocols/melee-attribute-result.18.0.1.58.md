# 当前近战属性结果与命中缓存 S45144

样本：Impact 18.0.1.58 `game.bin`，imagebase `0x140000000`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
当前MCP13336检查及实际模块/完整哈希已核对。原件、完整性与离线实例见
[B16结果缓存研究](../../../implementation/combat/ordinary-attack-result-cache-b16-20261009.md)。本协议不引用V15编号或结果flags作为当前布局证据。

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

## 实现与待验证

`MeleeAttributeResultPackets`编码/解析明确的positive-count子集，拒绝0、signed-negative count、缺少flags及不匹配尾长。
这是本地严格子集；原生0-count消息不会进入结果bridge，不据此断言整个原生反序列化器拒绝0。
count最高32767是字段读取资格；当前`GameConnection.MaximumPayload=65535`，整包 `22+4*N` 的单帧上限为16378项。
codec的大向量测试不代表能直接单帧发送，也没有自动拆分业务结果。

Field40现已通过实际manager构造器、真实virtual864及loader闭合到当前附魔资料；
原始signed值<=-1000时取32位取负结果作key，flags bit31跳过lookup。
必须按原始client_key核对真实资料项，不能把缺失fallback当有效默认定义。
八条官服实例的51245为“狂怒霸气LV4”，不作普通攻击证据。
完整链见[B17当前结果资源](../../../implementation/combat/ordinary-result-resources-b17-20261009.md)。

V15已读普通AI起手和每cut结果走独立Melee/HP消息，普通候选无需合成S45144向量或Field40。
当前布局映射后可接候选业务，flags生产、合法动作和实机显示仍须独立验证，见
[B17旧端普通通知](../../../research/v15/v15-ordinary-attack-notification-reconstruction-b17-20261009.md)。
当前codec不默认flags0，不把跳跃FFFF特殊路径、旧版结果mask或缓存deadline当作普通攻击资格。
原始NPC/怪物AI与生成目标继续；真实客户端动画、数值显示和完整交互尚待验收。

## 当前怒气第四档51245效果伤害子链

同版官服packet5498添加自身51244永久档，packet5813移除；期间8条S45144
packet5526/5548/5569/5598/5630/5657/5682/5705全部为自身source→同一biology target，
Field40=51245、AttributeKey0、count1、rawValues依次-4/-4/-5/-1/-5/-2/-4/-4、flags0。
窗口中还存在S219普攻起手/直接结果、S8941技能结果，但没有该目标重复的S53742 key0。
该时段关联确认当前51245使用S45144，不把这些包重新命名为51501技能结果或S219普通结果。
触发原因和1003伤害算法仍以独立V15业务还原/当前定义映射为准，抓包邻接不证明每次具体触发条件。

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
