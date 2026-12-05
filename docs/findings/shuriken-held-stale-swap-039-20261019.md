# 手里剑039蓄力输入与跨专精临时替换冲突定位（2026-10-19）

本次只读039原件及当前公共源码/规范SQLite，未fresh查询PG、构建、原生重跑或部署。根节点正冻结构建prod040，因此**没有落实本报告的任何server修改**；此前newborn两个源文件保持其原稳定节点。本报告是下一节点的公共方案，不把039改成伤害通过。

## 实际输入与保留结果

`work/logs/20261019/remaining-shuriken-held-left-039/` 使用保留账号5544/角色2976，手里剑8192、85级、左0/左右60；入场epoch5/v160→epoch6/v160，正常释放Confirmed epoch6/v165、owner absent/lease0、Retained=true。原20个Road节点不变。

52704主帧 `A3E9E0CD4D0300C00000`，实际S40994为 `22A0E0CD0C0000004D0300C00101`：准备12t，offset8准确为本次目标 `0xC000034D`。确认准备至实际空包keyup `5FAE` 为1450.0105ms。37551实际捕获 `AF920000` 与 `AF920100`（能量0/1），只证明这两次真实值，不补未观测的容量、增长/消费公式。

本次Actions=1、Cancellation=1，S8941/有效HP变化均0。Map 12:04:29.3116272记录52704/cast16 aborted：`temporary-skill-replacement-source-conflict/52706`。因此闭合的是驱动的准备上下文和真实held/keyup输入；技能伤害、满蓄效果及分身仍失败。原032/033有伤害但没有keyup的原件不回填。

派生诊断为 `work/tmp/remaining-shuriken-held-039-diagnosis.json`，SHA-256 `ac5c3469678022dc2b878f97682f76c8000a5547b59e7561248d01e819ead301`；同目录脚本 `remaining-shuriken-held-039-diagnosis.py` 保存11份原件前后哈希、准确资源/准备/注册/Buff帧、当前原行及源码片段。11份JSON/控制台原件未改变。

## 冲突是不同目标，不是相同映射重复

当前Runtime.SkillGrants、Factory.Emission.Append、Factory.SourceLifecycle及ClientTemporarySkillCatalog均已实现：同from已有相同to时合并；只有prior!=to才抛这条conflict。不能再“允许重复”来修复本次问题。

| 当前准确来源 | 条件 | 临时替换 |
| --- | --- | --- |
| C_Enchant52995 | 3103(50991)，专精marker存在 | 2304：52706→52791 |
| C_Enchant52996 | 3104(50991)，该marker不存在 | 2304：52706→52789 |

039在主输入前04:04:26.2614251已经收到本人52996/sourceKey481/remaining−2；对应临时52789正值85注册也在入场原帧。随后实际切左，sources确认为branch0/60并授予52709，仍未撤52996。左50991是当前route27的实际永久专精来源；52704可经1084→52714→52994到52995/52996的互斥分支。新左来源52706→52791与仍活的右来源52706→52789不同，符合准确冲突条件。

失败提案没有发布52995，因此这里只定位新提案路径，不能说52995已经实际加入、分身已出生或同窗存在两条已提交替换。当前规范C_Enchant完整2304查询中，这个from的两个目标正是上述两种，不存在“同目标重复却误报”的证据。

## 持久恢复、切支与未清理的公共链

当前可核对的恢复链如下，原值和读到的源码SHA/片段已保存，不以当前源码哈希冒充node034所有二进制的逐函数证明：

1. GameMapBridge准备seed后，从PersistentSceneBuffs建立临时技能投影；ClientTemporarySkillCatalog在普通持久来源上直接读取2304，形成初始注册与完整学习集合。
2. ItemSceneEventStore.ReadSceneBuffs将long.MaxValue持久期限还原为−2，保留RestoreWithoutOnce；Map.InitializeActorGameplay或PrepareEntryPlayerEffects将该source以RestoreWithoutOnce/PersistSelfEffect恢复到准确新角色实例。
3. Runtime.Apply在RestoreWithoutOnce时跳过原admission条件，避免重放Once；但恢复的2304仍登记TemporarySkillSwaps。普通profile/expert同步只更新PassiveMarkers，现有纯swap实例没有额外的永久marker依赖清理规则。
4. 后续52704触发新左分支提案时，TemporarySkillReplacements整类门发现同from不同to，拒绝新提案；正确的冲突门本身不该放宽。
5. 恢复来源若仍在PersistentInstances，正常退休会由PersistentSnapshot→MapPersistentBuff→Game retirement任务状态→Archive公共保存继续保留。修复必须通过准确实例的公共移除提案，才能同时撤销swap/持久成员、登记与原状态出口，不能只隐藏界面或手改PG。

原生帧证明52996确实跨入新会话并在切左后仍在；未读取本角色PG SceneBuff行、原退休完整payload或最初写入来源，所以**不能指定是033哪次提交首次把该source写成持久状态**，也不把“没有52714显示帧”当作其所有内部父源绝对不存在。最初持久来源的形成仍有证据边界；上述消费/恢复/切支后未撤链足以定位当前冲突入口。

## 下一节点最小公共方案

只处理“完整非event、非periodic、纯永久自体临时swap，且条件只依赖当前专精永久marker”的能力类别。当前C_WeaponExpert全部route/common、所有档位动态派生381个不同根；以该数据集识别3103/3104引用，不以52995/52996或50991硬编码。整类原值扫描目前恰好得到52995/52996，数量为证据结果，不是成功白名单。

- 资格要求完整kind1程序、准确自体永久实例、只有3103/3104与2304、当前6参形状完整且条件无额外stack/type/owner控制；依赖ID必须来自当前Catalog派生的永久marker集合。普通Buff的admission条件、DOT、有限源、复杂条件及其它宏不获得持续检查资格。
- 根据当前已提交属性来源的PassiveMarkers判定这个typed依赖是否仍满足；在detached Work中对不满足者逐一RemoveInstance/公共Cleanup，生成正常proposal。保留同映射多来源合并及不同目标冲突门，不使用last-wins，不清整组Buff。
- 复用SharedScenePassiveEffectSources永久来源推进，在原PassiveRootsMatch短路前做精确reconcile；恢复后的首次完整永久来源推进、profile/expert切换提交后的推进和下一技能输入前都应覆盖。不能只等随机攻击再遇到异常才撤源；处理仍经既有scene/common效果提案、持久revision和SkillSourceChanges输出。
- 注册撤销复用原GameMapBridge临时学习集合与hotbar保存路径，撤准确旧source、恢复基础52706及当前合法映射；不清快捷栏，不删除账号/角色、库存、道路或其它Buff。恢复入口若需要提前过滤初始注册，也必须采用同一typed判定与公共移除结果，不能只忽略仍在业务状态中的来源。

预计下一节点写区为：CurrentSkillEffectCatalog一个只读lazy marker集合、PlayerSkillExecutionAdapter.TryPrepareRuntime配置区、SharedScenePassiveEffectSources推进区，以及独立Domain能力/Runtime partial。若采用既有公共profile提交后的永久来源推进，可避开Runtime.cs/通用Lifecycle、Factory与属性核心；其余跨域原子性约束仍需实施前按实际预约入口核对，不能从本只读方案宣布已具备。

待验证需包括：真实右→左与左→右切换、离线恢复时已不满足的来源、满足依赖时保留、相同映射多实例与最后来源移除、普通3103 admission-only不受影响、准确S26144/S61419撤换及原hotbar、正确source的持久删除/Confirmed、新施法与HP实际闭合。prod040的ns/−3/newborn/2115构建和后续部署不包含本方案的未写实现；本报告没有以清数据或放宽冲突门制造通过。
