# 武器宝玉原生协议（Impact 18.0.1.58）

证据样本、完整哈希及MCP原件见[实现与证据](../history/implementation/combat/weapon-jade-integration-20261017.md)。本轮不参考V15。

| 消息 | Zone序号 | Body |
| --- | --- | --- |
| C58458 装入 | 385 | i16 bagGroup、i16 bagSlot、i16 gemSlot |
| C54599 卸下 | 386 | i16 gemSlot |
| S7263 状态 | 963 | u32 actor；七个独立u16长度的向量：i16 slot，u32 template，四组u32 comboReference，u32 strengthLevel |

装入实际secondary vtable1414C04E8→getter140383D48→14174C694，发送1403AD610；卸下1414C0550→140380F18→14174C698，发送14039C620。状态factory1410F6CB0、reader1411438D0，dispatcher1411775C0→1414C5CF0+1096→14042B8A0→1404BF960更新角色DataPack的独立宝玉map。event1349→140E9C7C0刷新格6000+slot；不得用S17962的kind2替代。

C_Level原列81/native+392是每格累计专精等级门槛，当前9格。140E99D70/140E9BF30按slot+1读取，比较1403CA320。根页面能力51与内页171分开；服务端将全局UI能力和角色任务奖励持久功能分开管理。9格状态全部发送，包括空格；是否可用由角色资格与客户端展示门分别判断。

源码包括严格请求长度/负值域、共同资产装卸、主包变动与独立宝玉通知、登录完整状态及任务解锁。必要编译和整类最小组通过；发布/PG/实机边界见实现记录，非零强化和期限实例未接。源神注魂170独立，不能由宝玉支持推定已完成。

S7263不承担EquipmentWnd六轴汇总。该窗口普通状态下按18个普通装备格与资料重新计算，即使S8825含宝玉，总伤害/HP等六轴也可能仍显示无宝玉值；顶部血条可以同时使用正确的总HP。六轴显示已在公共属性快照和发布出口补充S57191 key1343..1348，协议与重绘顺序见[面板通道](player-panel-attribute-rates.18.0.1.58.md#宝玉等独立装备贡献的六轴显示补偿)。本修复编译、单组最小复现及静态检查通过，尚未发布，真实装卸/重登UI待验；[本次记录](../history/implementation/combat/weapon-gem-native-panel-20261017.md)。
