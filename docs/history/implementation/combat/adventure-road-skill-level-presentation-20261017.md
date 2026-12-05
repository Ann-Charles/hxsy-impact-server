# 冒险之路有效技能等级显示修复

2026-10-17。用户反馈鞭中心写技能+3，技能页仍显示13。只读核对角色2807保存等级已为13、主职业131072、冒险节点[40]；中心无待定宏，已有skill.weapon-level.131072=3、暴伤8、头目攻7/防5、穿透100及技能组/效果替换等贡献。本轮GM在线列表为空，未操作客户端，截图与保存等级对照证明应显示16；没有将旧10级时的角色快照当当前等级。

服务端MapRuntime.Gameplay的TryQualifyRegisteredSkillFormulaModifiers原本已把公共快照Skills.Level(ClassMask)加到SkillKindLevel。遗漏在现代Map的显示：只有旧ZoneSession.AdventureRoad调用S61419有效值出口，现代ZoneSceneRuntime仅发布属性与组修饰。故本轮补显示，不再给战斗叠加一次+3。

## 实现

- 公共PlayerSkillLevelPackets以快照和基础登记按定义职业mask计算显示值；零值旧键排除，普通/专精变种共享规则，无职业或物品ID成功例外。
- Map给观察者注入当前资产登记的只读投影。首次观察、Buff/被动快照变化按差异发布；共同完成从已安装Map快照取值，与基础登记/成长/替换同组尾发布。恢复同值时也覆盖刚写入的基础值；无关业务与空闲刷新不重复通知。
- 本地入队成功才记显示基线；拒绝不吞掉下次撤销通知。服务端基础登记、技能资格、保存事实与伤害公式保持原权威。
- S61419当前线格式/消费者证据复用[现行协议](../../../protocols/player-skill-registration.18.0.1.58.md)，未调用IDA、未猜新协议或修改未知字段。

## 验证与边界

MapHost必要增量编译0警告/0错误，4个修改生产文件server:reuse:check通过。独立最小宿主链接AdventureRoadSkillLevelTests执行通过：当前鞭中心暴伤158与技能+3；真实ZoneSceneRuntime首次刷新16、空闲无重发；重复基础登记后仍恢复16；专精旧键零值排除/变种16；升级基础14/显示17；撤销恢复14；本地拒绝后仍补发；无关共同操作不重发。测试已登记主入口，未编译或执行全量测试项目。多职业/主副手/Buff组合、跨服实机收包和重登待集中测试。

当前源码ClientResourceIdentity已选择索引f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997及对应规范库，最小复现跟随该入口；game.bin完整SHA仍为21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2。本次初始只读角色诊断链接此前Game构建，使用原0431索引库；两个查询的中心贡献一致。未因测试切换运行配置或修改静态库。首次小宿主编译的构造参数/byte到ushort错误、缺原生SQLite加载及旧索引路径失败原件均保留，修正测试宿主后通过，不放宽Catalog身份检查。

构建、最小复现、失败及reuse日志位于work/tmp/adventure-road-skill-level-20261017/；辅助诊断只读PG，无数据修改。修改前在用文本保留docs/history/snapshots/20261017/adventure-road-skill-level/。未重启/部署服务，真实客户端16级显示仍待发布后验收；其他已有部署记录不代表本次代码已运行。
