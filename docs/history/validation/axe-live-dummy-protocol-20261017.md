# 双手斧原生协议打桩验证（2026-10-17）

## 范围与结论

按用户要求，对正在运行的五服务，通过真实账号HTTP认证、RSA/RC4 Login/World/Zone连接、选角/进图和当前技能入包攻击47941木桩。临时角色主职业掩码4、等级85、装备当前双手斧10002，god只保护测试角色。没有更新、停止或启动服务，没有调用IDA或新增旧版参考。

结论：双手斧不能宣布全技能正常。八个基础主动技能中，六个攻击技能两轮均观察到自身S40994起手、动作、当前目标S8941伤害和S53742/key0实际HP扣减；大地之力补齐当前定义的11111耗材后观察到起手/动作及51508增益；基础旋风斩重复拒绝。专精追加验证中怒爆连斩命中三段；狂力重斩、专精旋风斩和60级专精焰叱斩变体均被拒绝。狂斩本体正常不代表追加子链完整。

当前样本：game.bin SHA256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；资源索引 SHA256 `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。规范库使用`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`，先核对source_tables/source_layouts/field_dictionary/source_payloads布局。C_Spell.ini为87列，表SHA256 `23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`；47941原生血量1999999999。字段和说明属于当前C资料；本次实际结果只证明本地运行实现，不证明官服公式。

## 逐项结果

| 技能 | 真实协议结果 | 目标HP／边界 |
| --- | --- | --- |
| 51501 狂斩 | 两轮起手/动作/1段命中 | 扣21408、22491；追加子链有缺口，见下文 |
| 51502 横扫斩 | 两轮起手/动作/3段命中 | 扣34502、38252 |
| 51503 翔空斩 | 两轮起手/动作/命中 | 扣30786、32934 |
| 51504 回影飞斧 | 两轮起手/动作/命中 | 扣32891、36234；日志有51504效果加入 |
| 51505 焰叱斩 | 两轮起手/动作/命中 | 扣30294、33987；日志有51505效果加入/到期 |
| 51506 旋风斩 | 两轮S40994拒绝，无动作/结果 | `invalid-current-skill-action` |
| 51507 震地波 | 两轮C41097起手/动作/3段命中 | 扣17526、17604；日志有51507效果加入/到期 |
| 51508 大地之力 | 初始缺耗材两次拒绝；准备11111×10后成功 | C41097起手/动作；自身S17501/effect51508，约1800秒；未另测扣券数量守恒 |
| 51509 怒爆连斩 | 分支1/专精60级，真实登记后起手/动作/3段命中 | 三段13304，共扣39912 |
| 51510 狂力重斩 | 分支0/专精60级，真实登记后拒绝 | `effect51541: slot2: unqualified-passive-macro-selector` |
| 51511 专精旋风斩 | 分支1替换51506并真实登记，拒绝 | `invalid-current-skill-action` |
| 52875 专精焰叱斩 | 分支0替换51505并真实登记，拒绝 | `linked-skill-generator-not-implemented`；自身无结果，窗口内33614扣血不能归功于本次拒绝施法 |

前六项基础攻击的目标S8941数值之和与准确木桩S53742/key0扣血相等。横扫/范围技能同时影响附近其他生物，表中只计准确生成actor。专精阶段捕获真实初始S4480及S49406/S41655/S61419后续登记/替换，不能只凭离线Catalog投影认为已授予。分支0实际登记51510、52875；分支1实际登记51509、51511。

初版探针误用219而未用S53742筛选HP，控制台及原始receipts中的`TargetHpDelta=0`是探针统计错误，未改写原文件。原帧已经捕获S53742，逐帧重算产物`axe-dummy-084208/hp-verified-summary.json`保留正确数值；后续探针已修正为公共常量。原始失败与更正均保留。

## 运行缺口与场景故障

狂斩两轮日志均报告：`slot3: child51547: slot2: triggered-spell/51514: paired-charge-current-input-unqualified`。主伤害成功，但此追加子链被延后/拒绝，不能把本体命中视作全部效果通过。51514、51515是条件追加定义，本次没有伪造学习直接强行释放，完整生产/触发仍待验证。

2026-10-17 16:45:57（上海时间）大地之力51508增益已发布。随后S002/instance0场景worker停止，异常为：`A past-due finite addition needs its separately mapped native duration branch.` 调用栈是`CombatEffectBuffNotifications.Prepare` → `SharedSceneInstance.PrepareCombatBuffPublication` → `ClearDeadCombatBuffAttributes` → 场景Tick。对应代码拒绝已过期且不是移除的有限增益加入/刷新。场景中同时存在其它职业测试角色及有Buff的死亡木桩；本次证据没有给出异常transition的准确owner/effect，不能归因于大地之力、双手斧或某个其它职业。需要按公共死亡/过期效果链定位，不能按技能ID吞异常。

S002的连接丢失后，角色2830先前已发布的51508起手/动作和Buff仍保留在frames.json及partial-receipt.json中。探针现已在GM清理之前保存本次receipt，避免清理失败丢失施法结果。未重启故障场景；后续两条专精分支分别进入S003、S004进行上述限定验证，不能据此声称S002已经恢复。

尝试准备更低阶的52873时账号注册失败；补记HTTP状态后确认503，尚未发出该技能输入，52874也未继续。收尾管理状态为Archive Ready、Login/Game/Gateway Draining、Map RecoveryRequired（`Application drain did not complete: InvalidDataException`），Gateway `/health`为HTTP200但业务status=degraded。这些状态不是本次执行启停所致，本次没有调用down/up/start/stop。后续须先恢复服务再补52873/52874及追加链；不能把52875拒绝外推成两条未测变体的结果。

本次是协议和本地运行日志验证。未操作图形客户端，按键手感、模型动作、特效、真实Boss战AI、组队/副武/不同体型及全部怒气/专精层级不在已通过范围。

## 重现与证据

入口为显式`uv run --frozen task server:axe:wire`，只编译隔离的探针并连接已经运行的五服务，不自动启停服务；不作为默认全量测试组运行。可用过程环境变量限定`HXSY_AXE_SKILLS`（逗号ID）、`HXSY_AXE_ROUNDS`（1..3）、`HXSY_AXE_EXPERT_BRANCH`（-1/0/1）、`HXSY_AXE_EXPERT_LEVEL`（1..89）与`HXSY_AXE_MAP`。默认基础八项、两轮、正常初始地图。专精状态由当前Catalog预资格后仅写入该批临时开发角色，进图后的真实授予包另行观察。

本次实际使用独立构建目录`work/build/axe-dummy/`和`work/build/axe-dummy-followup/`。原共享测试DLL被其它测试进程占用后改用独立构建，未结束该进程；仅编译测试探针及必要引用，最后增量编译0警告/0错误，没有运行其它测试组或全量检查。`git diff --check`限定修改文件通过。server:reuse:check拒绝tests路径，仅接受src/server；本批没有修改生产服务端源码，故该检查不适用，不冒称通过。

- `work/logs/20261017/axe-dummy-084208/`：基础八项×两轮、原始receipt/frames及HP重算。
- `work/logs/20261017/axe-dummy-084541/`：耗材复测、分支0/60级setup、原始帧及partial-receipt、S002故障日志和收尾五服务状态。
- `work/logs/20261017/axe-dummy-084746/`：S003，分支0的51510/52875及真实技能登记。
- `work/logs/20261017/axe-dummy-084815/`：S004，分支1的51509/51511及真实技能登记。

四个创建成功的临时角色均经过关闭连接、等待真实owner释放，再由已有DevelopmentDatabaseTestFixture清理本批账号/角色。账号密码不写入证据。木桩通过GM真实场景入口创建/清理，无持久怪物定义修改；异常时可能保留故障场景内临时actor，没有清理其它玩家/测试的实体。
