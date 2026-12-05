# Actor 属性覆写通知：Impact 18.0.1.58

日期：2026-10-10。**已确认** S36517 的登记、reader、secondary桥和actor字段写入。
已加入独立编码器；尚未把2164的施加/叠加/撤销业务接入正式技能会话，也未做实机验收。

## 样本与来源

当前 `game.bin`，基址 `0x140000000`，完整SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
本批先执行 `uv run --frozen task ida:check`，查询均经 `http://127.0.0.1:13336/mcp`，
各py_eval再次校验模块名和完整输入SHA。下列均为该样本VA，RVA为VA减基址。

当前资源依据是规范库 `work/runtime/sqlite/impact_client_18_0_1_58.db` 的 `data_enchant`，
C_Enchant V.3/63列、SHA `a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4`。
只读审核保存source_tables完整来源、macro字段字典及8条相关完整行；未另建运行资料来源。

## 身份、reader与固定线格式：已确认

- Zone ordinal959、S2C、原始登记 `0x8EA5` /36517；完整空表登记模拟的既有当前表也为36517。
- `0x1411587F5` 调用登记器 `0x14114B7A0`，`0x1411587FF` 写回 `word_141F5F178`。
- ID getter `0x14114B088`；factory `0x1410F4DD0`；reader虚表 `0x141588870+16`。
- reader thunk `0x14112A4A0 → 0x14112A4B0`：依次U32、WORD，无剩余字段。
- dispatch `0x141177510` 使用 **secondary桥** `*((QWORD*)&xmmword_141F5DFF0+1)` 的+1072槽。
- 对应虚表地址点 `0x1414C5CF0+1072 = 0x1414C6120`，指向 `0x14042A820`。

| Body偏移 | 类型 | 消息对象偏移 | 用途 |
| --- | --- | --- | --- |
| 0 | u32le | +32 | 已建立actor ID，保留完整u32 |
| 4 | u16le | +36 | 原始属性覆写值 |

body6字节，含u16消息ID共8字节。没有duration、stack、buff来源键或可选byte。
reader没有在此处限制WORD范围；本地codec只开放当前已资格的0..6与FFFF。

**排除相同槽位的另一消息：**`0x141174180` 也使用+1072，但使用primary桥。
其消息S1444、factory `0x1410E6420` 的reader `0x14108F488` 调用字符串reader，
不能将它当作actor+WORD通知。不同桥的相同虚槽不证明消息业务相同。
初次检索只找call未命中；补读包含尾调用jmp的汇编后才定位两条独立路径。
`control2164-current-message-readers.json` 中 `0x14111CCE0/0x141126B70` 实际是析构器，
不作为reader依据；完整body以factory的reader子虚表和上述最终reader为准。

## 当前字段消费：已确认

`0x14042A820` 按actor ID查询现有对象，取得其data，写
`data WORD+848 = message WORD+36`。对象不存在时不创建实体。
当data虚方法返回类型低三位为7时，另外调用 `0x1403581D0` 刷新属性相关呈现。
该函数优先取覆写值，FFFF时回退角色属性记录；具体角色各属性记录的完整提供器不随本批完成。

普通biology选择函数 `0x14045DB40`：

```text
if data.word848 != FFFF: return data.word848
if data.ptr936 != null: return alternateTemplate.word460
if data.ptr928 != null: return biologyTemplate.word292
return 0
```

构造器 `0x1403E8E80` 将word848初始化为FFFF。FFFF表示取消运行时覆写、重新使用模板分支，
不能发送0代替恢复；0是明确物理属性。当前0..6选择域沿用既有
`CurrentBiologyAttributeSelection` 的同版消费者依据。
本批客户端只证明字段同步与选择，不证明官服服务端的重叠效果顺序、撤销算法或伤害公式内部实现。

## 2164资料映射与待补业务

当前63列资源中，四个macro槽检索2164恰有8行：

| 原始client_id | 资料名称 | macro2164 p1 |
| --- | --- | --- |
| 120683 | 沉睡 | 4 |
| 130321 | 測試用目標改物理 | 0 |
| 130322 | 測試用目標改風 | 1 |
| 130323 | 測試用目標改火 | 2 |
| 130324 | 測試用目標改雷 | 3 |
| 130325 | 測試用目標改冰 | 4 |
| 130326 | 測試用目標改光 | 5 |
| 130327 | 測試用目標改闇 | 6 |

8行均为slot1，p2..6空。七条独立测试定义支持2164是**目标属性变更候选**，
不能只根据120683名称把它接为Sleep或Freeze。120683另外有2055(1,1,1,0,0,1)和1823删除marker，
其禁止行动与属性变更须分别处理。资源测试标签不是官服实际执行抓包，也不直接证明宏的Start/Once阶段。

V15独立13338 MCP、本批规定check及完整SHA
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` 校验通过。
既有decoder分支仍不生成2164命令；本批命名筛查未取得该新宏的直接参考实现。
不能将V15的独立CEC_Sleep、ItemConvertAttackAttr或TransformAttrBase直接映射到2164。

当前官服宏执行阶段/资格、重叠顺序仍待实机验证。下述本地候选已接入运行时、伤害适配及S36517发布，
但必须显式提供属性槽归属和稳定基线；正式Session尚未提供该资格，120683的完整AntiStun子链也未闭合。
编码或候选执行通过不等于正式角色的整个效果图已接入。

## 后续接入：2164候选执行与当前状态发布

`ClientCombatEffectProgramCatalog` 按当前宏的原始slot/p1编译 `AttributeOverrides`，接受0..6、p2..6全零。
七个当前测试定义130321..130327均实际通过编译与运行；120683同时保留完整2055的AntiStun缺口。
非数值、非整数、域外值或额外参数继续按完整图失败处理，不产生部分覆写。

**明确的本地候选策略，待实机校正：**2164随持续效果施加/刷新，最新成功施加或刷新优先；
隐藏的旧覆写按实例GUID、原始slot保留。删除或到期后选下一仍存活的覆写，最后恢复该实体最初的稳定基线。
Start/Once分类并非V15已确认的2164分类：本地的直接duration=-1分支只预检，不安装Start属性，
有限/永久生命周期则由既有候选clock处理。多层负stack适配未确认时拒绝，不推算属性贡献。

`CandidateEffectAttributeQualification` 必须明确：0..6或FFFF的稳定 `BaselineOverride`、
`LatestActiveApplication` 策略、该精确incarnation生命周期内 `OwnsOverrideSlot`、资格结果和证据来源。
没有适配器、未知/非法基线、外部基线变更或非独占槽位均拒绝整个图。此约定要求外部写入方先完成槽位交接；
不能只根据actor ID或模板属性猜测“当前没有覆写”。首次成功施加后保存基线；失败、条件抑制、直接执行都不保存基线。
刷新更新序号但不制造额外计数；撤销最新与删除隐藏实例分别处理。

状态跟随 `Owner.Fork` 和detached graph准备；HP提交前不改活runtime。stale proposal、后继宏失败、资格缺失
不会发布暂存属性。`CandidateCombatEffectExecution.AttributeState` 可让后续有序伤害看到先前已暂存的覆写。
`CandidateCombatEffectElementComposition.ComposeWithTargetAttribute` 先调用当前属性选择器，决定
“目标与技能同属性”的减伤分支；针对目标属性的增伤索引由独立的 `attackAgainstTargetElement` 输入提供。
两条通道不能共用覆写结果：V15 `985E60` 的kind11增伤索引来自target+1672→+784→WORD+192，
`986890` 的同属性减伤则另行调用 `CBiology::GetAttrType@93F1C0`，读取运行时或固有属性。
这仅说明V15算法的独立输入，尚未完成当前增伤索引的字段映射。未知索引明确拒绝，不拿已知覆写值替代。
其余装备、属性修正和基线仍由调用方明确资格。正式伤害提供器尚未统一消费此接口。

`SharedSceneCombatAttributes` 从已经提交的scene-owned runtime捕获只读状态，
`TryReadCombatAttributeOverride` 对活精确实体返回已知或Unknown；快照不额外推进时间。
自然到期与显式删除走既有场景原子提交，无需继续施法便能恢复属性。
`ZoneSceneRuntime` 在既有原生biology注册后发送S36517：对本连接own lease及已出生的biology发送，
相同值去重；重新可见/新连接恢复当下值；最后到期发送精确基线，FFFF与物理0不同。
发送过出生包时记录原生actor的精确incarnation，移除时清理；复用ID不能借用旧出生状态。
他人player尚无原生注册链时不发送。这里是场景内连接恢复，不是跨进程持久化。

V15继续按规定独立端点核查：已命名CEC类的Init/Execute/RollBack/CanExecute清单整理出475类，
没有得到2164直接消费者。`CBiology::GetAttrType` **0x93F1C0**完整16行读取DWORD+2160，值-1时取
模板WORD+384或0，说明旧样本也有运行时属性槽；它不是当前WORD+848的字段布局证据。
对2160常数的MCP全样本搜索完成65处匹配，其中可识别的同类写入是构造器
**0x949680** 的初始化 **0x949A3F** 与 `CNode::BornPet` **0xA4FF20** 内 **0xA506AD**；
其余多为别类/栈偏移。这不排除别名指针写入，也不证明技能撤销规则。
`ItemConvertAttackAttr::Execute` **0xB0C770** 返回false、`RollBack` **0xB0CA00**为空，各完整4行，
不能作为2164算法参考。上述均为V15样本结论，候选覆盖策略由本地明确选择。

## 本地编码与定向验证

`Protocol/ActorAttributePackets.SetOverride(actorId,nativeAttribute)` 写S36517，
仅接受非零actor、0..6或 `NoOverride=FFFF`。它不修改场景属性、不创建buff、不代替2164执行。
`CurrentBiologyAttributeTests.Run` 增补独立reader检查8种值、完整u32 actor ID、8字节固定包、
准确FFFF清除向量和不支持值拒绝；原有属性选择、来源/版本/字段映射测试同组通过。
编译0警告/0错误；日志 `work/tmp/skill-control2164-20261010/attribute-override-{build,verification}.log`。
未修改公共测试入口、真实账号或运行副本，未全量检查/部署/重启。

后续运行时批次：`CombatEffectAttributeOverrideTests` 实际读取当前规范库，验证七种原始定义、
重叠/刷新/隐藏删除/最新到期/最终基线恢复、未知和非法资格整图失败、物理0外部基线、stale proposal、
新incarnation隔离、直接分支不安装，以及暂存属性的同属性减伤与提交时序。
后续复核修正了初版适配将两个属性通道合并的问题；不同索引测试使用独立增伤索引2（25%）、
目标覆写4与同属性减伤20%，得到100×1.25−25=100；独立索引改为4（80%）得到180−36=144。
覆写到期恢复模板5时仍保留独立索引2的25%增伤，得到125。缺失独立索引不能从覆写补全。
`SharedScenePlayerTargetSkillTests.VerifyAttributeNativeTransport` 走真实TCP加密GameConnection：
实际技能首cut的HP+属性提交、两个观察者、当前值去重、自然到期恢复旧源、晚进入出生后恢复、
离开/重入、最终FFFF清除、own永久/新连接恢复/删除及lease替换。
定向日志在同目录 `attribute-runtime-*`、`attribute-effect-regression-*`、`attribute-skill-transport-*`。
这些测试显式提供属性基线/槽位资格；不能作为真实角色资格已取得的证据。
最终runtime编译与属性/效果组v5通过（0警告/0错误），原生SharedScene组v3通过。
后续补严格的属性快照资格和来源校验，并将新属性测试挂入本模块既有runtime测试链，未修改全局Program。
受影响 `PlayerTargetSkillSessionTests.Run` v3也PASS，日志 `attribute-session-regression-v3.log`；执行前后规范库SHA一致。

上述两通道修正的后续定向build为0警告/0错误；`CurrentBiologyAttributeTests`、
`CombatEffectAttributeOverrideTests`、`CombatEffectRuntimeTests` PASS。
日志 `work/tmp/skill-element-formal-20261010/two-channel-{build,attribute,runtime}-v1.log`。
本次未修改Scene/Hosting传输，未将以前的传输/会话测试标成重新执行。

## 原件与输出范围

当前原件在 `work/exports/18.0.1.58_21b311448cd9/skill-general-20261009/`：

- `control2164-current-canonical-audit-qualified.json`：当前规范来源、字段字典和完整8行。
- `control2164-current-attribute-override.json`：完整22行getter；385行初始化函数仅首180行。
- `control2164-current-override-setter.json`：完整28行setter及构造器/初始化相关局部窗口。
- `control2164-current-override-route.json`：完整113行类型7刷新；299行视觉函数仅首130行。
- `control2164-current-secondary-call.json`：包括尾调用的两条+1072桥包装器完整内容。
- `control2164-current-message-locator.json`、`control2164-current-factory-register.json`：虚表、factory、ID登记写回。
- `control2164-current-body-final.json`：完整reader、字符串reader与52行登记器。

另有strings、immediates、primary-offset及call-only搜索原件；均保留范围/上限，
call-only无命中不作为语义缺失证据。immediates输出848的394处匹配仅显示首120处，
2164整数检索的8处多为偏移/其它业务，不作为宏消费者映射。
两通道复核的V15原件 `formal-element-v15-target-linked-item.json`、
`formal-element-v15-target-selector-types.json` 在下述V15目录；前者完整10行 `CCloneItem::GetAttackAttr@A87AC0`
读取WORD+192，仅为增伤索引的关联线索，尚不能据此确认target+1672→+784的完整类型。
`CBiology`构造器本次反编译仅返回None，未作为初始化证据；`#3312/#3338`也没有可靠类型名映射。
V15原件在 `work/exports/v15-server_ff7e039fe330/skill-effects-20261010/`，
`control2164-v15-attribute-commands.json` 输出2187匹配的首200处，
`control2164-v15-attribute-specific.json` 输出筛选的全部122处；不能将局部命名筛查当作全库不存在证明。
以上MCP结果均核对isError、stderr和END；未发生MCP全局截断，局部读取不宣称覆盖全函数。

后续V15原件 `control2164-v15-class-inventory.json` 首次输出发生MCP全局截断，已从同端点返回的
`/output/e55a4def-5a98-45dd-b024-3fdd34daac52.json` 保存完整
`control2164-v15-class-inventory-full.json`，核对身份、完整475类和END后使用。
`control2164-v15-attribute-names.json` 完整45处筛选匹配、
`control2164-v15-attribute-getter.json` 完整getter及两个命令方法、
`control2164-v15-attribute-writes.json` 常数2160完整搜索65匹配（上限350未触及）；三者无全局截断、stderr为空、END完整。
