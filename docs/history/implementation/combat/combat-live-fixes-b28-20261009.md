# 死亡、横扫斩与敌对鼠标：B28 实机问题收口

2026-10-09。用户18:05测试日志确认两次横扫斩51502仍因范围结果链缺失被拒绝；
怪物HP0后没有原生死亡状态且视野立即移除。已修复死亡生产链、横扫斩完整候选业务及技能失败反馈。
攻击鼠标的具体阻断分支仍待实机复核，不登记已解决。自动检查不代替画面验收。

## 当前证据与实现

当前Impact18.0.1.58 `game.bin` base `0x140000000`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
规范资源索引SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`，
规范SQLite SHA-256 `badc1511ad4c423ff57c6a68773c910ca254ed78c34ac3d52c0159ae1c9093a1`。
本轮各分析先执行ida:check，再经13336 MCP独立核对模块、输入哈希、基址；新查询和日志快照在
`work/exports/18.0.1.58_21b311448cd9/combat-live-b28-20261009/`。
资料仍由只读ClientResourceCatalog/ClientSceneCatalog获取，不创建游戏定义的并行数据源。

- [怪物死亡](../scene/monster-death-presentation-b28-20261009.md)：实际HP与打击结果后发S63709死亡mask1；
  已见尸体保留现有清理窗口。活动关闭仍是普通移除；新连接不创建历史尸体。
- [横扫斩](sweep-skill-chain-b28-20261009.md)：当前动作2030全部三个hit-like节点由Motion资料读取，
  共用调度器按时间执行；对目标中心范围内的已资格敌对生物分别计算伤害和结果，首次武器磨损只一次。
  主目标先死不取消已建立队列的其他目标。冷却为实际速度修正后的正tenths，施法门控独立。
- [鼠标与失败UI](hostile-hover-and-skill-refusal-ui-b28-20261009.md)：重建的两只兔子出生关系正确；
  hover还受客户端选取/UI命中/鼠标策略/地图gate影响。没有为此修改NPC、箱子或土堆的关系位。

V15业务参考模块 `ZoneServer` base `0x400000`，SHA-256
`363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，独立13338 MCP。
完整动作key、圆形范围、伤害分配及清理业务的旧函数地址与来源分别见上述分项报告；
当前消息号、字段宽度、动作ID、结果参数来自Impact，不用旧wire字段作当前证据。

## 原生技能失败反馈

之前S1978(59811,0)的消费者 `1403CDE00` 只调用组件virtual416 `1404EC3B0`，
清动作等待bit `0x40000`，不刷新技能界面。
本轮重新读取S40994 bridge `140437D50`：失败byte+44=0时向FunctionWnd和ManualEnchantWnd
发送事件54(skillId)，随后调用相同组件416；不进入成功起手 `140475E20`。
FunctionWnd `1405C7DF0` 的54分支按资格清word1948，再刷新35个快捷槽及现有冷却状态。
它不删除真实冷却，不保证横扫斩之前一定占用了word1948，也没有直接修改攻击鼠标分类。

新增 `Protocol/TargetedSkillFailurePackets.cs` 写完整S40994失败分支：
`u16 skillId, u32 0, u32 0, byte start=0, byte 0`。
ZoneSession拒绝定目标技能时用此原生失败通知，保留所有资格、冷却与无资源副作用校验。
成功仍为start=1的S40994，随后S16863动作/正冷却及逐目标S8941结果；不发送假成功。
普通攻击及其他请求的S1978策略保持其各自已证实范围。

同时更正旧B23文档和SkillCastPackets注释：wrapper208 `140477C90`不消费Field40，
清短技能等待位发生在bridge返回前的组件416，不能把208的其他动作职责命名为清pending。

## 检查

受影响必要短检查通过，构建0警告/0错误：

- 死亡模块六组：视野、共享死亡时钟、原生传输、效果伤害、活动开关与生成器；
  `work/logs/20261009/monster-death-b28-short-check-final.log`。
- 技能域和Fury两组：完整四体型资料、三段多目标、边界、主目标死亡后续段与单次磨损；
  `work/logs/20261009/sweep-skill-b28-domain-check.log`。
- CombatRequestProtocolTests与PlayerTargetSkillSessionTests加密TCP整合：保留狂斩、真实已购买body2斧，
  新增51502多目标/范围外HP/正冷却及到期再次施放、失败分支完整字节/资源不变、一次磨损和重登。
  `work/logs/20261009/combat-b28-session-check.log`。

首次整合检查发现新factory改变51501已证实的reaction0，已修正为保留51501原合同，
51502才按当前已映射的逐key反应值。随后检查发现测试只取最后一个多目标事件，
错过仅首事件附带的武器receipt；改为明确要求唯一有receipt事件，未改变资源业务。
修正后上述TCP检查通过。实机动画、冷却观感与敌对鼠标需重新登录复测。

## 运行更新与后续安排

18:35已确认没有在线游戏连接，停止任务所属游戏服与GM，再以独立运行副本启动。
游戏服PID38564，18:35:50完成启动；GM PID45024，6545/6546/6547/6548/6580均监听，stderr为空。
服务端DLL SHA-256 `982c36f6d8af840bbddb1c37519253c259093c30c330bb679aedb22c095de315`；
游戏服、GM引用的服务端库与构建输出一致。RMI页面正常，B28补的是已有链路范围。
界面当前1140/connected98/annotated115，其中比B27新增的一条是同工作区快捷栏接入，
不是把死亡／横扫斩修复重复计成新RMI。

在线只读SQLite备份为`work/runtime/sqlite/backups/impact-b28-before-20261009T101938613026Z.db`，
SHA-256 `b717e526eca50ebebcf8a046e8d342175e148ae56d7915b55ab5509bb1d54d3c`。
前后比较12项通过：物品全部列、角色profile、位置及既有其他业务表保持，规范库hash保持。
同工作区快捷栏功能已加入BusinessDatabase原生迁移，重启使schema10→11，仅新增空
`character_hotbar_slots`表；HotbarTests与RmiCatalogTests另行通过，没有重置或生成装备／角色状态。
元数据为本轮导出目录`runtime-before.json`、`runtime-after.json`、`database-comparison.json`和
`service-observations.json`。辅助脚本初次输出摘要引用旧B27字段名导致KeyError，比较文件已完整
写出且12项全通过；已更正摘要键，未重复写不可变前后证据。

源码/格式/JSON等hooks全部通过，日志`work/logs/20261009/combat-b28-source-check.log`；
GM及全测试项目构建均0warning／0error。本轮只运行上述受影响必要检查，未重复整套server:test。
活动managed118/inactive118与当前275演员策略保持。客户端当前未运行，未新做画面观察。

用户随后明确攻击鼠标后续再看、会到游戏中寻找线索。本轮按此停止鼠标调查，保留已确认出生、
hover消费和地图gate证据；后续从实机选取/UI命中/鼠标策略继续，不能登记鼠标已修。
