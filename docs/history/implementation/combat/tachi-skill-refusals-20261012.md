# 太刀实机技能拒绝定位

后续源码接入、候选边界及待集中测试见[太刀技能整类接入](tachi-skill-integration-20261012.md)；本页保留当时的实机拒绝证据。

日期：2026-10-12。用户已逐个尝试，当前任务定位实际故障。本批未修改执行代码、业务数据或运行副本；未执行测试。

## 已确认：刚才的请求已到服务端

日志：`work/logs/20261012/local-server-191323-986.out.log`，角色15，19:29:03–19:29:17。

| 技能 | 实际请求/结果 | 当前代码与资料原因 |
| --- | --- | --- |
| 舞翔闪52401、飞燕返52402、暗牙突52404、煌龙闪52406、一瞬千斩52407 | C59811，`current-skill-resource-selector-unavailable` | 当前C_Spell selector7/key0=10；`PlayerSkillProfessionHooks`默认只登记selector1与8，缺少斩魂钩子 |
| 居合斩52405 | C59811，同上 | selector0，但key2=51284、key3=51285；现有selector0只接受完全空Variables，蓄力效果参数被拒绝 |
| 斩击魂52403 | C41097，`Current body bits, finite actor radii and explicit qualified cooldown/gate inputs are required.` | 当前基础冷却为空，Catalog按0解析；`ClientPlayerSkillTimingCatalog.TryCreateQualified`强制冷却>0，因此尚未进入自身效果执行 |

同期普通攻击已成功开始，action1020，出现Critical；这些拒绝不是未收到请求。刀语52408和乱舞太刀52409没有在以上日志窗口找到明确释放请求，不能由“全都放不出”推定相同日志原因。

## 当前Impact资料与线格式

规范库：`work/runtime/sqlite/impact_client_18_0_1_58.db`，按原始client_key查询；检查field_dictionary，并归档当前原始字段和效果宏。

- 客户端模块`game.bin`，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，imagebase `0x140000000`。
- C_Spell源SHA-256 `aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`。字段字典已确认original32为special_execution_selector_raw、original38为base_cooldown_tenths_raw、original80..83为special_parameter_0..3_raw；参数意义依选择器和消费者解释。
- 本轮先检查13336，再经同端点server_health/py_eval核对模块与完整哈希。
- MCP反编译`0x14041DC20`（RVA`0x41DC20`）：mask`0x400`分支将消息交给`TachiTacticWnd`、event1078。现有`CharacterResourcePackets`的当前S8034双DWORD编码已用于其他职业，此分支确认太刀使用mask1024；V15消息编号不作为当前消息依据。
- 原件：`work/exports/tachi-skills-20261012/impact-health.json`、`impact-identity.json`、`impact-class-resource.json`、`current-resource-evidence.json`。

## V15业务参考，独立标记

初次13338连接被拒绝，已告知用户并停止依赖IDA的分析；用户恢复后重新检查成功，未绕过MCP。

模块`ZoneServer`，SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，imagebase`0x400000`，同端点核对。以下是V15参考算法，不能充当Impact布局或协议证据。

调用链：`ISpell::OnCast -> GetGrudge@0xA9DD20`；条件selector7、角色type7且非form4，Variables key0首值加入斩魂，超过99设100，发送mask1024资源通知。既有OnCast调用位置`0xAA4C15`见`skill-generic-executor-field-map-20261010.md`。

效果链：`CEC_Grudge::Init@0xB05970 -> Execute@0xB057F0`；delta非0，清理范围用两个short及第二类型参数；Execute按`clamp(old+delta,0,100)`修改，通知，再在值归0时按类型范围移除效果。参数flag和form4控制是否跳过正增加。

伪代码：

```text
OnCast:
  if selector == 7 and caster is character and not form4:
    if key0 exists:
      value += first key0 value when nonempty
      value = min(value, 100)
      notify class resource(1024, value)
Grudge effect:
  if skipPositiveInForm4 and delta > 0 and form4: return success
  value = clamp(value + delta, 0, 100)
  notify class resource(1024, value)
  if value == 0: remove enchants in configured type range
```

原件：`work/exports/tachi-skills-20261012/v15-health.json`、`v15-identity.json`、`v15-get-grudge.json`、`v15-grudge-init.json`、`v15-grudge-execute.json`。反编译返回truncated=false、cursor.done=true。

## 已确认的后续执行缺口与待修复范围

仅允许selector7通过不能完成太刀业务。当前根/子效果包含尚未登记的3025（当前样本120586/120587增加5斩魂，52403配置-2及12403范围）、2136（52403 form参数3）；居合斩key2/3关联51284/51285，含2202/2206蓄力技能修饰。需要按宏/职业能力接入完整资源和效果状态，不能按技能ID白名单绕过或静默忽略宏。

修复范围：公共职业钩子与场景斩魂owner、当前资源通知、自身零冷却资格及Domain一致门禁、form和资源宏生命周期、通用蓄力参数及松开执行。必须保持资源变化所在施法/效果阶段、原子接纳、打断行为和公共Buff出口；缺口不能伪装成功。

待集中测试：selector7至少两条当前记录、非太刀归属拒绝、斩魂上限/爆发期间增加/耗尽清理、斩击魂零冷却切换、居合斩短按/半蓄/全蓄/移动取消、刀语与乱舞实际请求和全效果图。实机恢复尚未验证。本记录是故障定位，不是修复完成或技能可用验收。
