# 被动来源 presence 聚合修复 2026-10-18

在本目标真实Road批次`work/logs/20261018/six-lance-road3-native-001/`，完整选点含当前11/54后，假设配置的属性重建于连接前抛出`Conflicting aggregation rules: effect.marker.50435`。原计划/setup及程序失败log保留；没有该批入场、reset、learn或新owner，因此不能称道路已实际购买。前一lance-road2已正常Confirmed及fleet核对。

公共根因：`ClientPassiveSourceMarkers`的资格来源使用Maximum；`PlayerExtendedCombatMacros`中的已资格触发／威胁宏也发相同presence通道，但沿数值Add规则。`PlayerAttributeFactory`严格比较完整AttributeRule record（含描述），拒绝同通道混用不同聚合规则；没有错误地修改这个拒绝门。

修复在`PlayerPassiveAttributeChannels.PresenceRule`集中定义统一规则，Catalog标记和所有Extended产生的`effect.marker.*`共用相同Maximum规则及描述。它只表示至少一个来源存在，数值型属性继续原Add、元素底线继续自身Maximum，实际效果层数仍归Runtime管理。不按50435或职业ID加例外，不合并来源slot、期限或移除边界。

三文件reuse检查通过，原默认uv缓存/系统TEMP权限失败日志与改用忽略的workspace cache/TEMP后的成功均保留在`work/tmp/passive-marker-common-rule-reuse-20261018{,b,c}.log`。必要编译与新版本真实lance-road3复测随下一cut执行，当前不能宣布该失败已在线消失。没有创建DB夹具、改角色数据或清理owner。
