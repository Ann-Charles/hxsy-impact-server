# 双手斧与镰刀原生探针的严格验收模式

2026-10-17，四职业47941专项。初批只改现有Axe/Scythe测试partial及测试辅助读取；后续52507实际故障另补公共资格修复与独立离线入口，见文末。没有启停服务或修改静态库；总负责人统一live执行。本文是可验收断言与执行参数说明，未执行的live不能写为通过。

原显式`--live-axe-dummy`、`--live-scythe-dummy`默认继续保留诊断行为和原始失败帧；只有设置`HXSY_AXE_STRICT=1`或`HXSY_SCYTHE_STRICT=1`才启用严格验收。既有技能子集、轮次、地图及共享角色参数保留。镰刀新增`HXSY_SCYTHE_EXPERT_BRANCH=-1/0/1`、`HXSY_SCYTHE_EXPERT_LEVEL=1..89`，与既有斧探针一样使用明确开发fixture专精状态，RequireLearnable预检，实际发包仍要求原生已授予正值，不能据离线设置宣称完成专精购买协议。

严格模式要求：

- 明确请求的职业技能必须有当前定义且为真实native learned正值；默认镰刀列表按已选专精来源替换成其实际授予登记。S41655按实际12字节读取，保留S61419/S49406等更新；初期误改为14已由真实授予包与公共Register编码复核纠正。
- S1978进入窗口/生命周期原始帧和失败计数，不再只ack而丢失。失败拒绝或缺接纳会抛出，使显式入口非零退出；失败receipt在finally落盘。
- 直接攻击按当前原56/57/58/59非零系数识别，要求准确skill/source/47941 Actor的S8941正伤害及该Actor权威负HP。HP同时累计S53742与S45144，后者本身携带HP变化，不能漏算或再把S8941当HP。只有已观察到真实Miss且无失败包时，最多三次遵守当前CD重试；原Miss和所有帧、尝试次数保留。
- 自身/队伍辅助技能可没有actor action，但必须有准确当前根效果的自身Buff；根期望复用当前冒险之路/专精的原75效果根替换。严格模式不以S16863缺失否定合法无动作根。
- 旋风斩51506/51511除准确根Buff外，分别要求准确51107/51520周期技能对本木桩的正伤害及HP变化。
- 亡灵契约52503/当前派生52512要求三个实际不同模板、准确本角色owner的actor出生，并要求三个准确actor各自对本木桩有效命中。选择三个永久形态标记不能代替出生/命中。召唤指令52509原根1072无自身直接伤害，先通过真实契约准备三亡灵，再验证既有三个actor命中；不臆造52509自身伤害要求。
- 52511先准备三亡灵，要求自身准确根，并验证120625到达每个准确召唤物。其它辅助技能按实际根能力验收，不能把所有target4一概当主伤技能。
- 木桩必须等待准确S36124出生可见后发包；严格模式按当前地图碰撞选择距出生点2米的有效落点，避免零距离前提。清理仅操作本轮准确Actor。

代码位于`FiveServiceLiveProtocolTests.Axe.cs`、`FiveServiceLiveProtocolTests.Scythe.cs`。公共测试helper包含原生HP、准确主结果、准确根Buff和召唤伤害来源读取，镰刀复用同一Role的原生登记/owner出生解析。角色释放与开发fixture清理约定不变。

修改文件`git diff --check`已通过；测试partial仍待根负责人统一编译执行。该模式不覆盖原生邀请/队伍面板、官服公式、图形客户端动画/飘字、所有召唤物生命周期或所有专精等级行为。

## 52507接纳无本体伤害的公共资格修复

真实失败保留于`work/logs/20261017/scythe-dummy-112846/receipts.json`最后`incomplete-strict-cast`：角色2873发52507，准确目标`0xC0000359`，原生接纳与动作已到，但本体S8941为空，负HP完全来自三个亡灵，不能据此宣布52507正常。源与木桩真实距离2米；当前资料shape0、范围25、area6、暗属性170%、命中键0.7/0.9/1.1秒。

`ScythePrimaryDamageReproTests`以当前47941、15382、85级完整属性计划和实际三宠选择/出生/攻击稳定复现：无宠本体三段正常；有宠时目标已挂51337/51339/51341，其中51339的3201在公共运行时已编译并安装`CandidateEffectTauntCommand`，但`CurrentSkillEffectCatalog.HasFormulaNeutralSceneCommand`的Control资格只检查`program.Controls`，漏掉`Once`中的已编译嘲讽命令。目标资格返回`effect51339: source-spell-modifier-consumer-unavailable`，范围选敌得到空集，原执行器因此没有本体伤害。

修复仅让公共Control资格识别相同SourceSlot的已编译嘲讽命令，证明其不改变技能等级/持续时间；不重放命令、不更改嘲讽的真实caster/AI/期限权威。范围策略补充同一Catalog的诊断回调，只在准确主目标被属性资格排除时输出`local targeted skill primary excluded`，带skill/cast/source/target和原始原因，不改变拒绝或几何语义。

独立构建`work/build/scythe-primary-repro/`在`work/tmp/scythe-primary-repro-build.log`为0警告0错误。`--scythe-primary-damage-repro`两组均通过，日志`work/tmp/scythe-primary-repro.log`：无宠自身3段实际26091；有三个真实亡灵且目标带51339时自身3段实际27396，准确自身计划/目标和权威HP cut，均无技能fault。修改的5个生产文件`server:reuse:check --files`通过。此为实际故障的离线最小复现结果；修复尚待总负责人部署后重跑严格live，不宣称图形客户端或官服公式验收。
