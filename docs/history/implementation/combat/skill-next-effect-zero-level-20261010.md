# 宏1082子效果等级修正

日期：2026-10-10。范围：技能/战斗候选效果执行器，不包含部署或小兔子实机验收。

## 结论与修复

**V15已确认：**宏1082的p5开启时传递字面等级0；关闭时继承当前效果等级。
此前将它命名为definition-level并要求外部resolver的实现不符合实际调用链，会错误拒绝该分支。
这里的0不是角色等级1，也不是读取C_Enchant某个“定义等级”字段。

**Impact候选已修正：**当前规范宏的p5=0/1映射为 `ForceZeroLevel`。
`CandidateCombatEffectRuntime.ExecuteOnce` 对普通/交换主体两条路径使用同一等级选择规则，
并交由既有生命周期处理0等级的重复/互斥判断。新的构造器不再要求定义等级resolver；
原有构造器形状保留供现有模块消费，其旧resolver参数明确不执行。
普通子效果的等级拒绝仍不扩为父效果执行失败。

## 样本、调用链与证据

参考样本：V15参考包SHA-256
`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`；
模块 `ZoneServer`，imagebase `0x400000`，输入SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。
实际端点 `http://127.0.0.1:13338/mcp`。本批规定check成功，查询代码均断言模块与完整输入哈希。
原始产物在 `work/exports/v15-server_ff7e039fe330/skill-effects-20261010/`。
V15地址仅用于该样本算法参考，不作为当前客户端偏移/消息布局证据。

1. `CEC_EffectNextID::Execute@AF4C50`：`AF4CF8`调用GetEffectLv，`AF4CFD`清EDX，
   `AF4CFF`测试command BYTE+0x25，`AF4D25`仅在该字节为0时把继承等级放入EDX；
   `AF4D48`将EDX写入新参数对象的等级DWORD+48，`AF4D79`调用EffectToLife。
2. 交换路径 `CEC_EffectNextID2Other::Execute@AF4940` 的 `AF49ED/AF4A15/AF4A38` 同样选择等级；
   `AF4A00/AF4A0C`交换target/caster，`AF4A69`调用EffectToLife。
3. `SEffectToLifeArg::GetEffectLv@460880` 完整10行：有当前enchant时读取其signed WORD+84，
   否则读取参数对象DWORD+48。它没有读取定义表的等级字段。
4. `CEffectFactory::EffectToLife@45FA60` 完整294行：执行目标、flags、控制和直接分支检查，
   持续效果通过目标virtual+448转到AddEnchant；没有把该等级0替换为定义/角色等级。
5. `ILifeEntity::AddEnchant@A37F60` 完整157条函数指令，调用 `CEnchantMgr::Add@B52290`。
   Add的 `B522C9`读取参数DWORD+48，`B52489`保存其低WORD，
   `B5280C/B52829`将它作为short传给 `CEnchant::CEnchant@B49DF0`。
   该构造器完整106行的第44行将这个参数写入实例WORD+84。

候选伪代码：

```text
if rand100 < signedProbability:
    childTarget, childCaster = swap ? (caster, target) : (target, caster)
    childLevel = p5 == 0 ? inheritedEffectLevel : 0
    EffectToLife(childTarget, childCaster, childDefinition, duration, childLevel, stack1)
```

原件：`formal-effects-v15-child-definition-level-source.json`（两个Execute反编译返回None，使用指定汇编窗口）；
`formal-effects-v15-level-resolver-locator.json`、`formal-effects-v15-factory-level-full.json`；
`formal-effects-v15-add-level-entry-asm.json`（AddEnchant完整，Add只读取首110条/共547条）；
`formal-effects-v15-zero-level-to-instance.json`（Add指定窗口）；
`formal-effects-v15-enchant-metadata-fields.json`（两个构造器完整内容）。
上述结果isError=false、stderr为空、身份/END完整，无MCP全局截断。
未读取的Add分支不宣称全部复核；等级的数据流由上述实际入参、保存和构造器写回闭合。

## 当前资料映射与覆盖边界

当前Impact `18.0.1.58`，模块game.bin，imagebase `0x140000000`，输入SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；资源索引
`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
规范只读资料库 `work/runtime/sqlite/impact_client_18_0_1_58.db`，
C_Enchant V.3/63列，SHA-256 `a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4`。

按四个原始宏槽查询，含1082/p5=1的当前定义有266行；例如51503的槽2、52342的槽2。
这是参数使用范围，不是266个效果已经完整执行的覆盖数。
它们的其它宏、保存参数p6、事件槽、目标资格和通知仍按实际实现范围分别处理。
不因本次修正而把p6非零或其它缺口的整图放行。
原件 `work/exports/18.0.1.58_21b311448cd9/skill-general-20261009/formal-effects-current-zero-level-audit.json`
保存来源信息、原始client_key/source_row和全部63列；运行代码继续消费现有Catalog，不使用该导出作第二资料来源。

当前reader `14121AFC0` 的完整1057行本批分页核对：前420、中421..700、尾701..1057，
分别保存为 `formal-effects-current-enchant-level-reader.json`、`formal-effects-current-enchant-reader-middle.json`、
`formal-effects-current-enchant-reader-tail.json`。按四槽循环核对，原7是名称字符串，
原8/9是DWORD+148/+152；未从这些字段引入定义等级。

**另一个已排除的错误线索：**V15实例WORD+136来自SEffectData WORD+728，
`LoadAllEffectData@8D19D0` 的 `8D2260..8D2276` 从原始模板周期读取，0变FFFF、非0保留；
特定生成command flag又在 `8D227F`覆盖为10。`GetNextTime@B470B0`完整7行据此判定永久无周期分支。
因此该WORD不能作为1082定义等级。当前buff Field58/60的统一语义仍未闭合，未把V15消息字段直接搬为当前布局。
原件 `formal-effects-v15-effect-loader-asm.json`、`formal-effects-v15-definition-and-nexttime.json`。

当前参数库另有缺口：C_Parameter的100..111不存在，440存在且值300；
source SHA-256 `d9dbcb6ee6a39fc888d191c113b9da02a8942288fa6af455abf2ef84ef8fd831`。
这不是当前客户端缺键默认0的证据，尚未写入正式元素提供器。
原件 `formal-element-current-parameter-audit.json`、`formal-element-current-parameter-resource.json`。
后者仅按资源hash立即数检索无命中，不证明参数表未使用。

## 定向验证与待接入

`CombatEffectRuntimeTests.NativeZeroLevelChild` 使用规范51503确认真实p5映射，
并在已有120678完整候选图中仅改变1082开关/主体路由作为测试输入：
普通/交换两条路径分别验证继承等级7、字面等级0、父等级不变、完整主体交换，
已有等级9子效果的0等级刷新及普通低等级拒绝，直接duration=-1分支的子等级0与父效果不注册，
旧resolver始终不执行。
测试保留原图的7011命令，未删掉后续宏以制造成功。

最终定向build v4成功，0警告/0错误；效果runtime组v4 PASS，包含既有原子性、根概率、直接/过期、控制、属性测试。
初版新测试误以为120678只有一个子命令，实际还有7011；修正为选取非RandomChoice的1082，
最终测试继续保留完整命令vector。日志 `work/tmp/skill-element-formal-20261010/zero-level-{build,runtime}-v4.log`。
受影响的共享场景技能组 `SharedScenePlayerTargetSkillTests` v3也PASS，包含原生传输、效果有序提交与到期/恢复；
日志 `zero-level-shared-skill-v3.log`；v4仅新增直接执行测试，未再改运行时代码。
未因共享源码参与编译而宣称其它模块通过。

当前正式Session的通用效果/元素提供器与完整buff元数据尚未接齐；本次移除的是一个错误的候选执行依赖，
不能当作52333/52334或小兔子实机已经成功。未修改真实账号、运行副本或规范库，未部署/重启、未全量检查。
