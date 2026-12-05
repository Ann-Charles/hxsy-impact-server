# 单次拥有者召唤不应由可选7016推成强制选择

2026-10-19，node130真实火炮134的52882虽Accepted，却在请求后769.355ms取消，Map明确 `owned-summon-selection-incomplete/group38301/required1`。本批已修公共资格推导并冻结3个源码文件，selected+database轻检通过；尚未构建、部署或重新实打。134原失败不回填，不能由同批旧炮塔的伤害或本次登记宣布52882效果成功。

## 当前完整来源与故障

原件目录 `work/logs/20261019/remaining-cannon-right-grant-source-recheck-134/`，角色2972最终Confirmed epoch11/v187、owner absent。Map instance `6869ede3-4825-4e81-8eeb-863262c28c3b` 第437行是本次self-skill-effect-preparation整提案拒绝，继而取消；原始StopReason0也保留，不能把它解成成功结束。仅固定截至本人退场的前449行：`work/tmp/remaining-node130-map-prefix-cannon134-selection.log`，SHA-256 `689bf2a41fab348c96b295a4cea62f210c9355d770d0d5b429beb0956e17ce2f`，原stdout后续继续追加。

规范库 `impact_client_18_0_1_58_idx_f6ca849d0efe.db`按原client_id/client_key和字段字典核当前图：

| 原来源 | 完整业务关系 |
| --- | --- |
| C_Spell52882 | 当前kind2、target1、mask32、action−1、自体effect-only，根52882/100%/10t；说明机工组装。 |
| C_Enchant52882 | 1999→C_Spell52116；另1084→51130/200t及1084→51217/10t。整图不能只取某个2077跳过其它根。 |
| C_Spell52116→根52116 | 内层根300t。根先1084→51393/10t清旧，再单2077 `(0,38301,0,0,0,4)`，再2087六项100。不是要求先有一个38301召唤。 |
| group38301 | 150个当前等级定义；等级88按已有Catalog索引选38388、AI10011。可选7016改造51231/32/33覆盖template38301..38400，分别替为38701/2/3。存在这些定义不证明施法者实际持有或必须选择。 |
| C_Spell52110→根52110 | 2077组38913、六项100继承与120874/400t。真实39000是该组等级88行，AI10019，出生引用51194/51269/52124；不是38301组的前置、选择或替代证明。 |

原51393的纯1823仅清52114、52115、52116、52118、51187、51218，不含52110。52882当前原图没有2077→38401，51217是owner恢复效果，不能为了“水晶”文字新增一个原图不存在的治疗actor，更不能把既有39000的52864/52866正伤记作新52882造成。

证据 `work/exports/18.0.1.58_21b311448cd9/remaining-professions-20261019/owned-single-selection-current-134.json`，SHA-256 `1e4750196f78bdb0766b0d06fa1f4c2890d43fd5674782481c02c8792be65935`；只读脚本 `work/tmp/audit-owned-single-selection-134.py`。包含来源SHA、87/63/71字段布局、相关字典、全48个当前2077根、所有相关7016族及两个biology组等级索引、当前134输入/receipt/释放和原件哈希。该导出只作审计，不作运行时平行资料源。原biology64仍为原序号/布局证据，未借本次候选重命名为官服语义；无新增IDA或V15研究。

## 最小公共修复

旧 `DecodeOwnedSummon` 在birthType11下，只要全库存在任何覆盖group的7016，即把当前根的同组2077数量写成 `RequiredDistinctSelections`。单次机工组装因而被推成required1，但当前 `ClientSummonSelectionCatalog.Family`只从**2..6个同group且P6=4的重复2077**建立实际选择族；火炮单次图没有相应强制选择族。先召base或借另一个group的炮塔无法满足该错误的PetModifiers要求。

新 `RequiredSelectionCount` 与实际Family共用同一完整重复族形状读取。只有完整重复同组图且拥有足够当前7016候选，才要求N个distinct；不完整重复/选择数量不足返回定位诊断。单2077保持普通base组/等级解析，施法者若实际持有合法7016则仍用原消费/轮转路径，不合成选项、不自动授予modifier，也不改runtime的required-N检查、owner、准确source、slot、属性继承、寿命、父实例或撤销机制。

全48根静态比较只有两项由旧required1改为普通单次：52116/group38301，以及同类52118/group38401（可选水晶改造51234/35/36）。这是整类比较的结果，不是两个ID例外。真正三选召唤根51336、52503、52512均维持group38707/required3及六个当前选项51292..51297。没有执行或以该静态覆盖宣布这些功能通过。

文件冻结清单 `work/tmp/remaining-owned-single-selection-source-stable-134.json`，SHA-256 `7220050a600aab9abe0e6aba77cac1015576cb6472ee147c8de7144bbec700e8`：

- `ClientSummonSelectionCatalog.cs`：统一重复group资格及实际选择数推导。
- `ClientCombatEffectCatalog.cs`：只读薄入口。
- `ClientEffectOwnedSummonHandlers.cs`：使用同一公共requirement。

`server:reuse:check` selected3 + database字段检查PASS，日志 `work/tmp/remaining-owned-single-selection-reuse-134.log`；diff check通过。没有改Runtime或tests，没有构建/native、PG/journal或服务操作。本地候选是按当前图区分可选改造与强制多选，不能升为官服选择算法确证。

## 待集中验证

统一新节点后，复用2972右侧真实账号，实际正登记52882单请求；不授选择效果、不先伪造38301、不借39000。首先要求无同类selection拒绝、无Cancel，核52116/300t与准确新生38301族actor及owner/source。随后通过真实普通选敌输入观察该actor自身AI结果，精确区分旧39000、主技能和后继派生HP。若要验证6% owner恢复，单独准备真实HP空间并按51217来源闭合；仅有Buff不算恢复。完整约30秒来源期限与准确父撤销另按实际全窗核，不能用300t静态值证明出生后精确30秒。

真三选族缺少N个选择仍应拒绝；已有合法可选modifier、重复/不足选择、同源刷新、并发/退出及物理视觉均保留待验。137双枪trap的另一个51212退休来源故障由其公共消费者另修，不混入本召唤选择门。
