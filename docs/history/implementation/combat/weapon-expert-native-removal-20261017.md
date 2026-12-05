# 切换专精遗留0级技能：原生移除（2026-10-17）

用户实机截图为13级角色切换专精后，特殊技能区保留0级技能。**源码已修复，必要编译、最小复现及5文件复用检查通过；尚未重新部署，实机消失效果待验。**本轮没有重启服务、改角色/快捷栏或修改静态库。

## 证据与根因

只读五服务身份及入场记录存于`work/logs/20261017/weapon-expert-remove-inspect.json`；Game仍是当前运行快照18e982a8e943…，不是本轮新构建。既有等级门槛修复尚未部署，不把本次画面当成它的失败验证。截图未显示该次所有出包；用当前生产规划及独立原生集合模型复现到`oldLearned=True, oldRaw=0, newLearned=True`，负向日志为`weapon-expert-remove-focused-before.log`。

独立授予2301的技能撤销曾只发S61419/raw0。该消费者只改+3808等级值，+3768已学集合仍有键，故留在窗口。真实技能替换S49406能移除旧键，但也会安装新键；不能拿新键0级的替换当作独立删除。

13336预检通过并在同端点断言game.bin完整SHA256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`、base`0x140000000`。本轮查清S26144完整已学集合更新会真正省略旧登记和值；它同时复制快捷栏，不能发空栏。当前格式、VA、未知Field32及生产范围见[协议正文](../../../protocols/player-skill-registration.18.0.1.58.md#s26144完整已学集合与原生移除)，原件在`work/exports/weapon-expert-removal-20261017/`。

## 公共实现

PlayerSkillRegistrationPackets.LearnedSet复用权威正值登记集合与HotbarPackets编码。Game/兼容专精规划在撤销、降级不合格或清理旧零值残留时删除服务端键，先发完整集合，再完成实际新登记/替换，最后写回所有正值等级。正常等级变化及没有变化的分支不重复重建集合。资料投影继续区分独立授予与基础技能变种，不按52560等样本ID加生产例外。

现代入场及业务刷新从角色资产Quests.Hotbars取完整4×8原始值；兼容入口经已有HotbarStore读取。缺完整栏位时拒绝准备，未另造DB连接、并行状态或空栏回退；原生替换在完整向量之后执行。不重写用户保存的快捷栏，栏位/低位未知含义均原样保留；已撤销技能在快捷栏的具体原生图标表现仍待实机，不以模型声称画面通过。

## 验证与执行边界

- GameHost必要增量编译0警告/0错误，`weapon-expert-remove-production-build.log`；5个修改生产文件reuse通过，`weapon-expert-remove-reuse.log`。无C表字段确认/迁移、全量检查或部署。
- 只执行正式测试中的RunRemoval及直接受影响RunLearningGate。当前资源身份从ClientResourceIdentity同时取得路径与完整hash；当前所选新索引库为`impact_client_18_0_1_58_idx_f6ca849d0efe.db`，索引SHA256 `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。旧运行库及旧负向复现的0431索引保留；未混表、修改hash或绕过资料校验。
- 复用既有临时宿主，仅其绝对输出路径执行，未运行总测试入口。执行前由MSBuild确认TargetPath并逐个核对Game/Core/Client.Protocol依赖hash；`weapon-expert-remove-focused-current-identity.json`保存构建身份。最终`weapon-expert-remove-focused-verified.log`通过：13级左右切换/切回、关闭专精、旧0级残留清除、重复无消息、无关技能值和完整u64快捷栏保留；24级同时移除独立技能并恢复基础技能的消息顺序；6/7/23不提前替换、24首次解锁及降级/撤销。
- 中间focused-after/final/current日志保留失败：前者依赖拷贝未匹配最新构建；随后旧库路径与新索引常量不匹配被资料校验拒绝。改为单一ClientResourceIdentity路径并核对实际依赖后通过，没有降低生产校验。其他聊天在推进资源修订的事实以[资源更新批次](../tools/client-resource-update-20261017.md)为准，不把中间失败伪写成玩法通过。

待实机：更新后保持技能窗口打开切换、快捷栏旧引用及重登、跨专精等级分段、主副职业与多来源同授予。协议消费模型和源码结果不等于这些画面已验收。
