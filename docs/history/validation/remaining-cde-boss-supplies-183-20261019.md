# C/D/E真实账号补给183有限验收

2026-10-19，183retry1于15:55:52—15:57:40完成，保存的公共批次记录为exit0。11个保留角色2971—2981、账号5539—5549逐个真实入场，经现有GM公共发放入口各新增14320「初级浓缩HP药水」200件，合计2200件；每人正常关闭后仍准确200件，实际Archive Confirmed、同次epoch释放且owner absent。没有新建身份、夹具、直接PG补量或自动删除收尾。

本批通过范围是**场外补给发放、原生背包同步、关闭后数量闭合和准确身份释放**。没有使用药品、发战斗/目标或GM HP/god命令，不验药品回复、公共冷却、Boss、组队战斗或源神贡献。重放与库存已足量路径仅有源码支持，不能借本次11张新单宣称恢复分支已实测。

## 原预检失败与修复

原183在任何roster构造、角色入场或业务发放前被`Supply grant requires an exact current item source`拒绝；原wrapper exit1、Map追加为空，原控制台和空追加均保留。原因是测试辅助把`ItemDefinition.SourceName`显示名当作C表名。原h184虽编译通过，不能据此称功能通过。

最小修复仅改补给partial：按现有`ClientItemCatalog.ResolveGrantSource`同一有效来源规则，从当前MallItems是否含模板选择C_ItemMall或C_Item；再取准确唯一原clientKey，经`ClientGmItemGrantCatalog.Resolve`的当前哈希/完整raw冲突门终判。配置、新订单和已存订单精确校验均使用同一来源，没有改变产品ItemDefinition语义或为14320加例外。修后h184-fix001必要增量编译23.98秒、0warning/0error；原h184和原183失败未回填。

本轮使用同一当前Impact样本`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`、索引`f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`，准确来源C_Item.ini/clientKey14320。当前完整ItemUse定义为level80、class mask0、consume-one、36166固定HP2220×10次/1000ms、公共冷却组1/6000ms；11人实际profile均85级且对应原class mask满足资格。这些是资料与准备资格，**不是本轮实际治疗或冷却结果**。

## 逐角色的实际闭合

每人原公共GET与入场后before均0；只补缺额200，预先刷盘保存同一D格式RequestId及精确body。11张发放单RequestId各异、HTTP200、CommittedUtc与请求身份/来源/数量一致、Replayed=false。返回SyncStatus均queued，不能单独视为原生成功：本次另核每个独立连接收到S17962 Bag kind0/group0/slot2/template14320/quantity200，紧随S52719同地址绝对数量200；帧UTC均晚于其CommittedUtc。每人另有S8383初始化和S4480装备初始化，共44条已保存库存帧，0drop、无解码错误或S1978失败。

| 角色/账号 | 原epoch→本次释放epoch | 释放asset version | before→online after→关闭后 | 实际释放 |
| --- | --- | --- | --- | --- |
| 2971/5539 | 12→13 | 216 | 0→200→200 | Confirmed/owner absent |
| 2972/5540 | 15→16 | 229 | 0→200→200 | Confirmed/owner absent |
| 2973/5541 | 9→10 | 210 | 0→200→200 | Confirmed/owner absent |
| 2974/5542 | 8→9 | 198 | 0→200→200 | Confirmed/owner absent |
| 2975/5543 | 12→13 | 225 | 0→200→200 | Confirmed/owner absent |
| 2976/5544 | 14→15 | 240 | 0→200→200 | Confirmed/owner absent |
| 2977/5545 | 10→11 | 244 | 0→200→200 | Confirmed/owner absent |
| 2978/5546 | 11→12 | 201 | 0→200→200 | Confirmed/owner absent |
| 2979/5547 | 10→11 | 212 | 0→200→200 | Confirmed/owner absent |
| 2980/5548 | 16→17 | 251 | 0→200→200 | Confirmed/owner absent |
| 2981/5549 | 13→14 | 218 | 0→200→200 | Confirmed/owner absent |

独立审计从原actual-before、online before/after、closed-after逐个比较完整物品对象：原每人12件、合计132件库存实例全部字段相同，所有容器对象相同；每人新增唯一200件药栈，实例ID合计11个各异，关闭后与online after同实例/地址/数量。99件实际CDE装备包含在这132件原实例内，未被替换。原角色、账号、职业和85级均保留。本批没有独立读取源神Owned/成长账本，不能把“未发送其修改命令”扩大为全业务表逐字段审计。

准确释放依据保存的admission/release原件及既有公共释放核对入口：入场获得before+1的owner epoch，释放仍为该epoch、OwnerPresent=false、lease0，Archive Confirmed=true；没有借前次释放代替本次结果。helper结束后再用公共GM GET读取持久数量，要求其精确等于在线after，而非仅检查达到目标。

## 固定证据与边界

原件目录`work/logs/20261019/cde-boss-supplies-183/`，角色证据位于`native-preparation/<character>/<attempt>/`，包含原body/原短缺依据、HTTP原响应、before/after/closed-after、原生库存帧、准确入场与释放、结果和数量。最终`complete-20261019-0757407252561.json`包含11人；`external-batch-retry1.json`记录exit0。

Map运行实例`c928100d144a4b9da18dce0798e7c6d3`。固定`map-whole-append-retry1.log`15行，SHA-256 `c862b01ad6fd148e1df612490f23bd21b9855e8b6c8250d012f53f3f9b83e4f5`，与wrapper相符；内容只有本批入场interest及既有专精发布，没有定位的rejected/aborted/faulted/failed。此有限追加不构成全场景健康或Boss稳定性结论，也不把之后继续追加的服务日志称为整文件固定哈希。

独立派生`work/tmp/remaining-cde-boss-supplies-183-derived.json`，SHA-256 `0f8d5dfa3677d6d34d79e6a393254f732de05737aa35289409dee67ad34928e4`；脚本`work/tmp/derive-cde-boss-supplies-183.py`。派生记录144个实际读取原件摘要、每单/新实例/原生两帧/逐epoch、132旧实例完整对象比较及初次失败。源码冻结清单`work/tmp/remaining-boss-supplies-source-fix001-stable.json`保留于原节点之外；本次读取的partial SHA为`04930f4bf56ac0c41197115d617b202d5b0d3f5cbcdf505b81140fd7cbac2937`。h184-fix001 proof记录18个测试源、Core `2a185704a8618b05717267251ba51cadfaddbfe539ae73252a79aecf2549622f`、测试DLL `6936643e9152eb1f20fecf060810d49be79cb965afccfc710a3ca98a00ed68d0`。

审计只读保存原件，没有访问PG/journal、另起native、调用GM HTTP、构建或启停。原164—166装备/源神准备与本次补给各有独立边界；后续Boss还需真实入场时的来源、实际药品扣量/恢复和场景战斗证据。本轮不修改四个共享模块入口。
