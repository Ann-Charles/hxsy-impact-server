# 有限命令事件投影展示与延后End证据（2026-10-18，CUT8源码）

真实C7魔枪击杀第二轮roll20命中事件后，原52931 carrier与其0.1秒命令投影占用相同原生effect/source槽，observer在End期限前崩溃。原[独立失败审计](../../validation/lance-kill-event12-cut7-001-independent-audit-20261018.md)保留第一轮roll69自然未触发、第二轮准确击杀/原实例/HP和未完成native死亡边界，不把remove超时当作独立时钟根因。

## 公共分类修复

`CombatBuffPresentationPolicy.RequiresNativeView`扩展现有“执行实例与原生Buff显示分离”的完整能力：当前Kind1/2有限event projection、准确RuntimeProgram/原SHA/原字段、无Gaps/diagnostic，且无属性、控制、护盾、HP、周期、条件、形态、移动等自有状态，Once为空、End全部为targetMode1/概率0..100/正子时长的TargetChild命令时，不创建第二个同名父图标。该类别按完整program处理，没有52931等ID放行、原flags改写或碰撞发生后任选一个实例。

原carrier仍有正常原生视图。投影的真实GUID、0.1秒Clock/ExpiresAt、ProgramOverride和End全保留；当前7002→52942仍到期才执行，52942→1999/53102及资源提交仍复用已有consumer。没有把7002挪到Once、提前返蓝、重复执行、重抽概率或撤销原carrier。未知或含自身状态的投影继续要求原生视图/现有严格身份检查。

## 准确两阶段观察

nonattack接纳诊断增加`DeferredEndPhases`，记录准确新投影GUID、来源、期限、原End子命令和NativeViewRequired。公共clock仅在真实提案成功提交、controls/Buff状态已安装后增加`deferred event end trace`：准确expired投影、同次全部变更、ExecutedSpells、原caster/source及提案revision。诊断不执行命令、不读改业务所有者、不消费战斗随机，也不把prepared/queued或未知提交写成成功。多个同时End投影保留原数量，受控专项不作模糊归因。

`FiveServiceLiveProtocolTests.LanceKill.cs`两阶段判据绑定：

1. 准确原carrier GUID、victim/killer非空incarnation、真实死亡/原抽签roll<50的admission。
2. 新增而非原carrier的projection GUID，准确100ms期限、End52942，且无重复父native视图。
3. 同projection GUID、同caster-inc/source、同AppliedAt/ExpiresAt的真实End committed提案，At不早于期限；单一expired End投影、准确Expired变更。
4. 同次唯一52942 child GUID，53102的ParentEffect/ParentInstance准确指向该child，再有同owner-inc/source的蓝1变更。
5. 本轮实际蓝0→1及唯一原生Add，实际原source本体结果、目标HP/死亡；自然原carrier删除及下一合法技能仍各自严格检查。

不是同时间近似，也不接受另一caster、新同名source或任意蓝层。旧C7不具备End trace不会被回填为通过。原生HP、marker、日志与后续失败均继续保存；Program/Task未改。

## 修改与检查边界

生产修改：`Domain/CombatBuffPresentationPolicy.cs`、`SharedSceneNonAttackTrace.cs`、`SharedSceneCombatControls.cs`（成功clock提交后仅新增诊断调用）。隔离`HxsyBuildRoot=work/build/eidolon-event-projection-cut8/` MapHost最终必要增量编译0警告0错误，3文件`server reuse`检查PASS，定向diff-check通过。首次Task入口的嵌套uv遭本地cache访问拒绝，保留该工具失败；随后使用既有`.venv/Scripts/python.exe`运行相同公共`check_server_reuse.py`通过，没有修改检查规则。

测试源码由root统一必要构建，本模块未另编测试、运行账号或操作服务。源码已冻结；编译/分类不等于C8部署、实际延后End返蓝或稳定性成功。真实复跑仍须按上述完整两阶段链验收，并保留自然chance-miss，不能强制RNG或补造蓝层。
