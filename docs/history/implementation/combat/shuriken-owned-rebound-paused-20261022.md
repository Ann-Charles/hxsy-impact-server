# 手里剑协同反复斩击候选：暂停位点（2026-10-22）

状态：repair004 **未编译、未测试、未部署，未取得新的技能通过记录**。用户要求优先提升整体通过率，先推进通过率低的职业；仅余一两个困难项目的职业保留待办。本次将未完成候选完整保存并移出活动编译，不继续死扣手里剑专项。21职业全技能目标继续有效，仍按真实持久账号、木桩实测、不降级、保留角色与业务数据执行。

## 精确源码位点

只读审计 `work/tmp/shuriken004-checkpoint-audit-20261022.json`，SHA256 `a425ef8333dd2e2a185f060685b06944d7274fd020e43bf03e7479e7d5dbf04f`。五文件均精确符合已知004内容；三份既有文件相对冻结基线只有1、17、12行新增，没有混入额外差异。原始冻结清单为 `work/tmp/shuriken-repair004-before-edit-20261021.json`；不以Git HEAD覆盖既有工作。

执行位点 `work/tmp/shuriken004-paused-checkpoint-20261022.json`，SHA256 `5ea05f13cfc9c479bf78e123c364c1a7a32b9036c40e415452db7842b16db8a6`。下列文件均完整保存在 `work/tmp/shuriken004-paused-source-20261022/`，文档落稿时五份保存字节的SHA全部复核一致：

| 保存文件（相对上述目录） | SHA256 |
| --- | --- |
| `CandidateOwnedReboundPolicy.cs` | `ae9ac22363c0ea32ae559424c198fd25b0428f7392988c7397143c0b2ba972db` |
| `SharedSceneOwnedRebounds.cs` | `b7f16990e66570a345bf6f29b2944d210792a34870847d6ce14bbef01b8361b8` |
| `SceneMonsterSkillProfile.cs` | `257281be142b7cbf6308c1a429f1c3cc42bfdf192b092d889ab6bfb945b5a13c` |
| `ClientMonsterSkillCatalog.cs` | `68d5c3dea91103faa79e2fdc8ea02e8011d83cee3eab391585073363756e059b` |
| `SharedSceneOwnedSummons.cs` | `6d2250cda85a58770be5415bd484a2ccd3a2bd755eebd963590565f410e6aa5c` |

活动目录中的 `Domain/SceneMonsterSkillProfile.cs`、`Persistence/ClientData/ClientMonsterSkillCatalog.cs`、`Domain/SharedSceneOwnedSummons.cs`（均位于 `src/server/Shared/Impact.Gameplay.Core/`）恢复为精确pre-004冻结字节；两个新增文件仅从活动编译目录移出，保存件未删除。执行位点核对repair003生产来源1206项、验收工具来源530项，漂移均为0。

[repair003的1005/1121公共候选与影沼验收](shuriken-expiry-damage-candidate-20261021.md)完整保留；此次暂停没有编译、部署或业务数据修改，没有改变原生实测证据、正式验收表或既有通过记录。源码恢复不冒充新的运行验收。

## 当前客户端证据与候选边界

沿用同一当前Impact样本 `game.bin`，base `0x140000000`，完整输入SHA256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。原只读批次使用远程MCP `http://192.168.1.5:13336/mcp`，预检记录 `work/tmp/shuriken-repair004-ida-preflight-20261021.log`；health、identity和各查询均在该端点。本次仅整理已保存证据，没有启动新IDA查询。

- [前继动作回退调查](../../../findings/shuriken-owned-action-fallback-current-20261021.md)及原件 `work/exports/18.0.1.58_21b311448cd9/shuriken-repair003-clone-20261021/`确认生物动作选择器存在请求动作缺失回退。1020/1120等默认值属于展示姿态，不能充当攻击hit或结束时间。
- 本批原件 `work/exports/18.0.1.58_21b311448cd9/shuriken-repair004-jump-20261021/`保留001–008及job回执。`003-shape18-dispatch.json`、`004-shape18-case-full.json`记录`0x140473880`的case9与case18共享视觉调度，并创建event9链式展示；没有由此证明服务端伤害时间。
- `006-skill-parameter-helper.json`、`007-skill-parameter-callers.json`、`008-skill-motion-shape18.json`保留参数访问及消费者证据。已见辅助函数调用集中于shape11分支，不能把该分支单位和业务含义直接裁定为shape18规则。

未完成源码按Kind6/shape18能力域尝试有限反复斩击；原字段与候选分别为：

| 原字段 | 暂存候选处理 | 仍未确认 |
| --- | --- | --- |
| 原42 | 当前多段说明与原值支持尝试作为次数；52753原值5 | 跨整类的准确业务映射及官服裁定仍待验证 |
| 原47 | 尝试作为下一目标搜索半径 | 准确语义、单位和各形态差异未确认 |
| 原48 | 尝试以原值除10作为旅行速度 | 除10、速度单位及时间算法均为显式本地候选 |
| 原49 | 完整保留不透明原值 | 未赋予高度、寿命或时长含义 |

候选另以正客户端施法间隔作为每跳时间下界，不借用其它技能hit、不传送演员、不伪造Motion键。这些选择尚未经过必要编译、有限时钟检查或真实协同输入验证；字段字典、SQL语义列和Catalog对原42/47/48/49的确认状态不因保存候选而升级。

## 后续接续边界

优先完成低通过率职业可执行的木桩项目，已通过项继续复用。手里剑两个62009条件入口及来源待核项目继续保留；直接生产者扫描未找到合法玩家入口，只能说明扫描范围内未命中，不能证明不存在间接或被动来源，也不能制造浮空状态换取通过。

恢复004前先核对当前活动源码及本位点保存哈希，按功能区域合并，不能整份覆盖后续职业修改。若继续依赖IDA分析，重新按现行远程优先预检并核对同批端点、模块、base与完整输入哈希；旧批地址和原失败保留。实现仍按公共能力域推进，不加技能ID成功例外；后续需要分别验证有限完整次数、目标切换及代际、来源生命周期、冷却、公共HP提交、完整结束和真实角色正常Confirmed释放，再决定是否更新对应验收项。
