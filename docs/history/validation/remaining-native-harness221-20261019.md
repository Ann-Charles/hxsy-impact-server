# 剩余职业验证入口221（2026-10-19）

本批仅修改验证程序，产品来源见[节点220](../deployments/remaining-professions-public-node220-20261019.md)。三个独立验证入口与后续Boss战斗共用保留的真实身份及正常释放机制，不创建或删除账号、角色、装备、源神或业务进度。

- 拳刃次数耗尽验证：按当前Catalog/Motion及公共多击展开读取完整配置切片。每次必须有唯一真实接纳/动作、全部配置正伤切片和目标HP闭合；在真实短冷却及全局门后继续输入，不把更长动画End误当公共pending结束。第四次须发布可区分的完整剩余冷却，第五次须在原窗口及完整冷却期限前被实际拒绝，自然冷却后还须恢复接纳。原201未证实记录保留。
- 受控治疗：完整友方效果图资格通过后，才允许已持有补给策略的职业使用职业恢复。药水优先，登记、资源、真实冷却、队友范围/HP、原阶段/总预算、贡献及存活门保留。NPC召唤、敌向/混合目标、触发技能、未知后继等整图拒绝。已编译分类确认52914为可用候选，52882混合能力仍拒绝；此分类不等同实际回血。
- 两个独立2974入口：精确出生坐标及原始float方向相同的源神手动直线技能；真实准备中技能被单次普通移动打断。二者不计入18场Boss战绩，也不回填189/C204原记录。

首次必要编译出现一处`Healthy`局部函数遗漏，0警告、1错误，20.50秒；原编译日志及28文件前像保留为`work/tmp/remaining-professions-harness221-attempt1-*`。补齐同类既有五服务健康检查后，修复编译24.01秒，0警告、0错误，产品未重新构建。另一个编译前检查曾因`server:reuse:check`只接受`src/server`、不接受测试路径而拒绝，原日志单独保留；产品220的8文件及规范库检查已经通过，测试文件执行适用的定向空白及编译检查，没有改为全量检查。

冻结测试/Task源28个。测试DLL SHA-256：`BAC7A423E0A62B8BC88C1BB1028A1A38E7C2FBD51C2F6A205AB2244CED70049D`；Core为节点220的`48F056BBD140E2B9616ADB67880E3CBB54127CE4EDD17361BF06EC4BAAE7D1E2`。

原件：`work/tmp/remaining-professions-harness221-{source-files,build-proof}.json`、`remaining-professions-test-harness-build-221*.log`、`remaining-zero-cancel-204-source-freeze-fix001.json`、`remaining-boss-controlled-friendly-recovery-source-209-stable.json`和`remaining-repeat-exhaustion-pending-cuts-installed.json`。逐次实际验收另记对应真实批次，不从编译成功推断玩法通过。
