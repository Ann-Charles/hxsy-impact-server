# HP 恢复的绿色数字表现

## 2026-10-12 补充 Buff 实际恢复量战斗文字

用户指出战斗频道没有“某Buff恢复了多少血”的消息。source0使S219不再生成错误伤害提示，也没有Buff名称文字，因此在原有`PlayerNotificationPackets`/`PlayerNotificationPublisher`增加公共恢复出口，格式为`【Buff名称】恢复了 X 点生命值。`；沿用当前S23855字面文本及已确认的收到战斗结果分类16，这是本地恢复通知策略，不新增未经取证的频道编号。

药剂`AdvanceRecoveryAsync`在每条`ItemRecoveryTick`的表现发送后补一次文字，使用提交回执`RestoredHp`，非理论每tick数值；合并due ticks只报该回执实际总量，满血/死亡实际量0不发。通用效果journal的自身治疗在已发送HP水位推进到AfterHp之后调用同一出口，沿用lease/incarnation/可见/cursor及历史裁剪资格，不影响伤害的原生提示，不因文字失败重结算HP。

Buff名由现有`CurrentSkillEffectCatalog`缓存读取同一hash校验资源Catalog的`T_Enchant_cn.ini`，依原client_id查唯一行、六字段布局及名称（与`ClientItemBrowseCatalog`现有本地化布局一致）；无并行JSON/硬编码名称。当前静态库source_tables已核对六列与SHA-256 `757a3c1debe9446e3e436b97df070b439e170594c20ef8ccd685db8300fda6f3`，原始35001/35002存在。缺失/歧义名称跳过文本并记包含effect ID与来源的诊断，已提交回血和HP同步继续，不把缺资料伪装成成功名称。

必要增量编译0警告0错误、五个生产修改文件reuse通过。增加名称/实际量、零恢复抑制及一回执一文字的通知夹具，未运行，待集中测试。药剂35001、同类35002、满血拒绝边界、通用HOT、延迟合并tick、重复刷新、名称缺口及真实战斗分类开关显示待集中测试。本批未部署，无数据库改动。

## 2026-10-12 再次实机反馈与默认命中特效抑制

用户截图可见绿色50，但仍反馈受击特效。读取运行副本PID35916的实际`HealingPackets.HpRecovery`（独立AssemblyLoadContext反射，仅纯编码器）得到source0、target3、flags0200，确认先前来源修正已在运行服，并非旧版本。前节“来源查找失败即可跳过默认特效”的推断错误，以本节为准。

已确认当前Impact MCP13336重新握手并核对`game.bin`、base140000000及完整SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。`0x1404D3C40`即使来源为空，正恢复量仍经过`0x1404D446E`调用`0x1404E2970`；后者在没有专属技能/来源时按武器类别0取默认命中资源并向目标发送特效（`0x1404E2A94`、`0x1404E2BB1`），没有检查治疗位0200。

修正公共恢复消息flags为8200：0200保留原生绿色style5，8000利用当前bridge `0x140423660 movsx r9d,cx`将线格式有符号i16扩展为FFFF8200，使结果bit31为1；`0x1404D3CFA`提取bit31，`0x1404D3FA4`转LABEL105，无bit3/11时直接进入LABEL96，不调用默认命中特效选择。source0继续跳过来源伤害文字。FFFF直达、实际恢复量和独立HP同步保持。当前`0x1404E1DD0`数字门控没有bit31拒绝条件，`0x1404DD490`优先按0200选择绿色；未把8000当作不经扩展就已确认的通用协议枚举。

证据原件：`work/exports/18.0.1.58_21b311448cd9/potion-reaction-20261012/identity-recheck.json`、`default-hit-effect.json`、`direct-flags-sign-extension.json`、`number-display-gates.json`、`number-style.json`。实施：`HealingPackets.cs`公共出口修改，单独消息夹具验证8200扩展后的bit31/0200及无3/11，药剂TCP夹具同步source0/flags8200。一次服务端增量编译0警告0错误，修改文件reuse通过，仅运行独立纯消息最小复现，未编译完整测试项目。最新8200修正未部署；消除受击特效及保留绿字仍待实机验证，TCP/持续伤害交错待集中测试。

## 2026-10-12 药剂来源误作攻击者及通用 Buff 治疗修复

本节修正下文2026-10-08对“source=自身”的候选选择，以及此前对S219不生成文字的过宽结论。运行日志确认15:32:48使用10534，ItemRecovery效果35001，走药剂专用恢复入口。13336 MCP重新检查并核对`game.bin`、base与本文完整SHA-256，原件在`work/exports/18.0.1.58_21b311448cd9/potion-reaction-20261012/`。

已确认当前`0x1404DD950`找到来源actor后，`0x1404DD9E1`无论0x200治疗位都调用`0x1404E2D30`；后者对player target生成ChannelWnd事件23（`0x1404E310A`），治疗位没有传入该文字生产者。同时`0x1404D3C40`解析来源、`0x1404D446E`选择默认结果特效；纯治疗位只保证绿字，不能保证不生成伤害提示或默认命中特效。

候选修正：公共`HealingPackets.HpRecovery`的source改为0，不关联攻击actor；target仍为治疗目标，实际量/0x200/FFFF保持。`0x1404235E0`的FFFF分支只要求目标存在；来源查找失败时`0x1404DD950`跳过上述文字生产，`0x1404D3C40`无来源且无攻击位3/11时跳过默认来源特效选择。没有伪造物品/技能ID，没有改变HP结算。该选择依据当前消费者，尚无官服药剂source0样本，绿字门控与实机画面仍待验证。

- 用户实机反馈药剂 Buff 回血显示受击特效，战斗提示为受到伤害；运行日志已定位物品10534/效果35001。
- 已确认代码问题：`SharedScenePeriodicHealth` 将实际治疗和伤害都写入同一效果 journal；`ZoneSceneRuntime` 原先统一调用 `EffectDamagePackets.CommittedHp`，治疗正增量也进入 S45144。当前客户端 S45144 的原生伤害日志链见[通知取证](notification-routing-20261011.md)，不能仅凭 HP delta 为正就当治疗表现。
- 修复整个通用 Buff HP journal 出口：实际治疗使用 S53742 正增量后接 S219（source0、0x200、动画FFFF）；实际伤害继续 S45144。每条成功发送后仍将连接 HP 水位推进到 AfterHp，后续绝对差量不重复加血；裁剪历史、归属、可见与 incarnation 门控沿用现有实现。伤害专用编码器拒绝治疗，防止误接回旧路径。
- 药剂专用 `AdvanceRecoveryAsync` 原本已经使用 S219，本次通过公共治疗编码器修正攻击来源，没有改其结算和持久化。
- 验证：服务端一次增量编译0警告/0错误；三个生产修改文件 server:reuse:check 通过。仅执行故障最小消息复现：95→100实际恢复5，恰一条HP增量及一条原生治疗表现，无S45144；伤害仍恰一条S45144，伤害专用入口拒绝治疗，原治疗字节夹具通过。通过 `work/tmp/buff-healing-result-20261012/Probe.csproj` 单独引用最新服务端及 `HealingProtocolTests.cs`，未编译或运行完整测试项目。
- 未部署。通用3001 HOT实机受击/绿字/战斗提示、DOT交错、满血不显示、最终tick与Buff移除顺序待集中测试；本次无新字段确认或数据库改动；新增当前Impact MCP取证见本节。

## 样本、状态与边界

本轮仅分析 `game.bin` 18.0.1.58，SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
模块首选基址为 `0x140000000`；以下地址为该样本 VA，RVA 为 VA 减去基址。
2026-10-08 开始 IDA 阶段前已执行 `uv run --frozen task ida:check`，
通过13336 MCP核对输入哈希，并以只读调用取得证据。

**已确认**：S53742 更新实际 HP 和 HUD；它没有调用浮动数字链。
客户端另外存在 S219 通用结果消息，其直接结果分支可以用治疗标志选择绿色恢复数字，
无需假造技能定义、起跳动画或任意药水编号逻辑。**本地策略**：持久恢复事务提交后，
先发送已恢复量对应的 S53742，再按各效果实际恢复量发送 S219。
**待验证**：这组消息用于本地药水时的真实绿色飘字、客户端显示设置及持续效果表现。
静态消费者和协议测试通过不等于实机显示通过。

## HP 更新与数字显示是两条链

S53742 读器 `0x141136F60`、桥接 `0x1404100C0` 根据 actor ID 查找已存在角色，
调用属性虚槽 `+344`；自身角色另发 `MiniInfoCharacter` 事件1004。
属性键0在 `0x1403ECF60` 对 `PlayerData+8` 加上有符号 delta，负结果归零。
因此这里必须使用事务实际增加量，不能再次发送新绝对 HP，也不能把效果理论恢复量当实际恢复量。
这条路径没有调用浮动数字分派 `0x1404E1DD0`。

S8941 技能结果路径 `0x140438860 → 0x140476050 → 0x14052C260 → 0x1404D7830`
也能调用浮动数字，但需要有效的 `C_Spell` 定义，并包含技能效果与反应逻辑。
它不能仅凭某药水效果 ID 被当作通用回血结果。当前跳跃专用编码器不复用于药水。

## S219 的直接治疗结果

当前 Zone 注册表 ordinal422 的实际消息编号为219，注册调用 `0x141151496`
将编号写入 `word_141F5E988`，工厂为 `0x1410E1B50`。
主虚表 `0x14156F970` 的 handler 为 `0x14116C580`，读器调整入口
`0x1411365EC → 0x141136600`，写器为 `0x141160810`。
结构包含18字节 body、连消息编号共20字节，读写顺序如下：

| 顺序 | 编码 | 对象偏移 | 本地 HP 恢复编码 |
| --- | --- | --- | --- |
| 1 | u32 | `+32` | source actor ID = 自身 |
| 2 | u32 | `+36` | target actor ID = 自身 |
| 3 | u32，消费者按 int32 使用 | `+40` | 正的实际恢复量，最多 `int.MaxValue` |
| 4 | u16 | `+44` | `0x0200`，原生治疗标志 |
| 5 | u16 | `+46` | `0xFFFF`，选择直接结果分支 |
| 6 | u16 | `+48` | 0；完整业务意义未还原 |

handler `0x14116C580` 在 Zone socket 存在时缓存 source/target，再调用 biology bridge 虚槽 `+72`。
该槽为 `0x1404235E0`，在 target 已存在且 `+46 == 0xFFFF` 时直接调用
`0x1404DD950(target, source, amount, flags, field48)`。
`+46` 为其他值时会进入动作命令链，本地恢复编码不选择该分支。

`0x1404DD950` 构造无技能定义的结果并调用 `0x1404E1DD0`。
其结果没有技能引用，且纯 `0x200` 不进入要求攻击/暴击位的反应动画分支。
`0x1404DD490` 将 `flags & 0x200` 的数值显示为正数，选择 style5，
颜色常量 `0x14172CDF0` 的四个 float 为 **RGBA `(0, 1, 0, 1)`**。
结果同时经过原生结果 UI/特效消费者；它没有修改 `PlayerData` 的 HP，不能替代 S53742。

浮动数字存在正常的客户端显示设置门控：`0x1404E1DD0` 自身 type15 分支要求
配置 byte `+317` 的 `0x04` 位开启；其他角色分支还检查来源、配置 byte `+314/+317`
及显示条件。发送结果消息不能保证用户已关闭的数字显示仍然出现。

## 官服交叉验证的限度

参考为 `official-initialization-222611-609` 的已解密 Zone stream2477，
PCAP SHA-256 为 `7255a9f7664229ba540ac77b5f375a7c9ea2886763311dda8200917512aa0217`。
只读白名单统计发现45条 S219，全部严格符合20字节结构；flags分布为
`1:36、3:4、5:1、8:4`，另有52条 S8941、1条 S53742。
这里只保留消息编号、长度、数值/flag、动画字段及 source/target 是否自身等允许字段，
没有导出账号、名字、token、密钥或完整载荷。

这轮没有 `0x200` 的 S219 治疗实例，因此不能声称已抓到官服药水使用该消息。
治疗标志、颜色和直接结果入口来自本样本 MCP 消费者证据；将该入口用于本地持续 HP 恢复
是有明确边界的实现策略，并非对官服药水整条时序的完整复原。

## 效果资料与 buff 表现

药水从资料库读取 `C_Item/C_ItemMall` 效果引用和 `C_Enchant` 宏，
当前固定 HP 回复家族为3002；完整条件和覆盖见 [物品使用数据](../items/item-use-data.md)。
绿色数字编码接收业务层的实际恢复结果，不按10534或35001等编号写分支。

35001–35007 的 `C_Enchant` 原列2分别为 `I00001/I00003/I00007/I00005/I00009/I00008/I00006`；
读器将该资源字符串写入定义 `+8`。原列7为显示名称、38为本族持续时间10、59为中文效果描述，
35001描述为10秒内每秒恢复50点HP。原列3–6与41–48在这些条目为空，
不能据此捏造额外的治疗粒子资源或技能编号。
客户端 buff 图标/剩余时间另由 S17501 附加刷新、S28356 移除链处理，
不能把 buff 附加本身当作实际 HP 修改或绿色数字。

## 本地编码与验证

`HealingPackets.HpRecovery(actorId, actualRestoredHp)` 编码上述独立结果。
actor ID 不能为0，恢复量必须在1到 `int.MaxValue`；更大量由调用方分块。
业务层在事务提交后发送已确认的 HP delta，并根据每个效果的实际恢复量补数字。
满血、死亡或未实际恢复时不发假恢复数字；到期移除 buff 独立处理。
延迟 tick 结算若合并多个到期 tick，数字反映该效果本次提交的总实际恢复量，
不伪称每一秒都曾发送一次。

`HealingProtocolTests` 使用独立20字节 fixture，验证读器严格 EOF、source/target 分离、
治疗 flag、直接动画哨兵、正数上界、无效输入拒绝以及与独立 S53742 的恢复量一致。
`uv run --frozen task check`已全部通过，包含35组C#回归；
TCP用例核对实际HP提交、S53742与S219数量及最终buff移除顺序，
日志见`work/tmp/buff-healing-rmi-check.log`。真实客户端绿字表现仍待实机验收。

原始证据保留在 `work/exports/18.0.1.58_21b311448cd9/healing-20261008/`：

- `hp-result-consumers.json`：S53742、HP setter、数字分派和颜色消费者。
- `healing-color-result-xrefs.json` / `floating-number-callers.json`：技能与直接结果来源。
- `direct-effect-bridge-command.json` / `healing-bridge-slots.json`：直接分支和 biology bridge 槽。
- `bridge72-tail-handlers.json` / `generic-result-message-class.json`：handler、工厂和消息虚表。
- `generic-result-reader-writer.json` / `generic-result-state-effects-registration-corrected.json`：读写结构和注册。
- `official-result-metadata-safe.json`：官服消息的显式安全字段统计。
- `potion-buff-visual-fields-safe.json`：规范资料库药水视觉相关原字段的只读摘要。
