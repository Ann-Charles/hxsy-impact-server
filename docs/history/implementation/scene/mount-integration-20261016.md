# 驾驶位骑乘接入五服务

日期：2026-10-16。用户在完成坐骑研究后要求开始接入；本批没有运行更新授权，未停服、复制构建或重启。范围为装备坐骑的驾驶位上下骑、完整效果、模型变化及解除联动，共乘业务与养成不包含在本批。

后续用户另行授权完整部署与启动，实际五服务发布、启动故障修复及健康记录见[部署批次](../../deployments/mount-full-fleet-deployment-20261016.md)；不回填为本实现阶段已经完成玩法验收。

## 证据与业务映射

当前Impact模块`game.bin`，base `0x140000000`，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；资源索引SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。优先读取规范SQLite，保留client_id/client_key及原序号。各来源固定在Catalog资格中，不另复制定义表。

| 来源 | 列数 | SHA-256 |
| --- | ---: | --- |
| C_Item.ini | 69 | 908273c8e15d92cec1c472dfa61404400fde543d284a01a128dbfba55ad5987e |
| C_ItemMall.ini | 69 | 1a2074453ec2b54a184bd3cb6e01b89b4bf282ecc7877f512a9a1a7dc09a14a1 |
| C_Enchant.ini | 63 | a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4 |
| C_ItemMallEnchant.ini | 63 | 6fa01074acda2ecbfdf741b365c498b87b36eebd3d10fe4de4e437ce3b59c280 |
| RideList.ini | 13 | 5411582e977f9562dd1398f742dff746a02ef46ffee43707ba81d0616a01741a |
| C_RideStep.ini | 6 | 58422bee71f893b69d9ba1ce118873ea6adcd916f29b21a9495eb65da2ae2ce7 |
| C_Node.ini | 89 | 918f251b96c97b69822732c644e1ffd1a4f71dedf352d7ed596694db27f4cbc7 |

2134业务使用已读[V15参考](../../research/v15/v15-mount-state-reconstruction-20261013.md)：ZoneServer ELF64 base`0x400000`，SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。参考调用链`769920 → B27820/B275B0 → B287A0/B27DB0`及解除`B28790`。参数1为PicID，参数2为模式（3转1并设置固定移动候选），参数3为range，参数5为座位数，参数4/6的非零行为本批拒绝。当前请求/网络结构、模型/动作资源、字段布局不沿用V15偏移或ID。

本批新增Impact Node证据：IDA预检通过后通过LAN13336 MCP核对身份；`1411E8D50`在`1411E9030/1411E903B`将原列11读入DWORD+112，与既有`1403CD690`Node+112限制消费者对应。仅数字类别确认，不命名当前类别枚举。反编译整函数输出截断，所用前段字段链完整，截断没有视为完整函数分析。原始身份、job、日志及输出保留`work/exports/18.0.1.58_21b311448cd9/mount-integration-20261016/`，其中`data-check.py`只读资料审阅确认Node字段及骑乘效果Kind1。C表仍是客户端静态资料，候选服务端用途不等于准确S表定义或官服算法。

## 实现链

1. Gateway既有Map原生路由 → Map C29313严格读取单byte → 角色Commands顺序门。调度依赖读取Assets/PermanentAttributes/Lifecycle，写SceneState/RuntimeHealth/Movement，不写资产。上骑仅从Game已提交装备投影的group0/slot16解析实例、模板及绝对期限，不接受任意请求物品ID。
2. `ClientMountCatalog`验证type41/part16、参数0效果、完整宏组及无额外事件，普通效果与商城效果继续使用公共来源解析。仅2134+2051完整程序通过。RideList按行内r数字引用匹配PicID，不把DB行键当模型ID；RideStep使用`R{PicID/1000:D3}`，不当成升阶表。资料缺失明确诊断，不添加成功样本ID例外。
3. `SharedSceneMounts.TrySetPlayerMount`检查精确租约、无待提交冲突、存活/控制/施法/采集/空中动作、候选形态2、一秒上骑间隔、装备期限及全部地图/战斗限制。限制3映射Map既有战斗观察，4..9用当前Node数字比较；1/2仅保留已读switch不拒绝范围。水域门缺少当前地图水域资格实现，明确列为缺口。
4. 准备公共效果批次，入参-2作为本次会话无限期限效果，不写长期自用效果。只有装备入口带`EquippedRideQualified`；通用技能/子效果遇到2134继续诊断。完整效果提交后，`SynchronizeMountState`按仍存活的效果实例推导模型；2051经既有属性工厂和Buff贡献更新速度，仍走公共S57191 key2出口。
5. 场景视图按已原生可见且租约一致的owner发布S38006 mask2；固定移动候选使用4002，附带入场movementFlags基线+bit5。驾驶者为乘员列表首项，其后座位为0。只在发送成功后推进该连接去重状态；提交后发布异常不再转换成业务拒绝。现有其他玩家原生出生注册缺口保留，不宣称多人骑乘表现完成。
6. 手动下骑、受限坐骑战斗输入、怪物战斗观察、死亡与期限在公共效果运行时移除精确实例。战斗输入覆盖普通、目标、中心技能及C41097非内建移动的技能分支；先解除再交原战斗资格/执行链。主动攻击请求即触发下骑属于候选本地策略，即使后续技能被拒绝也不会重新上骑。
7. Game装备变动通过既有共同提交向Map准备新装备投影；`PrepareMapMountEquipment`为被替换/卸下/期限改变的骑乘实例准备移除资格和参与者预留，固定原实例ID。在Map原操作安装前校验原cut，其它已准备业务安装后基于当前效果图移除该原实例，避免旧整owner快照覆盖同一root中的职业/物品/属性变化；已被前一cut移除则保持空移除，新授予的其它实例保留。资格限定2134+2051，移除不会重掷概率、执行End子图或重做扣费。准备阶段不提前发布，释放前复用公共before-image隔离及效果参与者预留。没有增加第二套资产连接或PG写入口。

`ClientNodeFieldEvidence`同批接入字段字典、物理命名、导入和`semantic-names ... C_Node.ini`定向迁移；只改原列11为`node_type_raw`，迁移报告1列，源字节与行身份保留。Catalog继续根据原列位置读取，按地图key缓存只读类别，模型依赖使用可重试的公共延迟缓存。

## 验证与边界

- `dotnet build src/server/Hosts/Impact.MapHost/Impact.MapHost.csproj --no-restore --nologo -v minimal`：最终增量编译通过，0警告/0错误。所需资料工具增量编译亦0警告/0错误。
- 资料工具`semantic-names work/runtime/sqlite/impact_client_18_0_1_58.db work/samples/18.0.1.58_21b311448cd9 C_Node.ini`：只迁移1列；只读复核字典确认`node_type_raw/confirmed`及当前地址证据。
- `uv run --frozen task server:reuse:check -- --files <本批21个服务端文件> --database work/runtime/sqlite/impact_client_18_0_1_58.db`：通过。不是全量检查或业务回归。
- `MountIntegrationTests.Run`已加入集中测试入口，覆盖普通/商城来源、材料/缺效果/缺动作拒绝、通用入口拒绝、地图拒绝无部分移速、上下骑速度/模型、非持久效果、装备准备与安装、战斗解除及原生参数/空座/固定移动恢复格式。**本批未编译或运行测试项目，全部待集中测试。**

后续集中测试另需覆盖：各类2051叠加及解除顺序、无Buff/驱散/状态9移除、死亡及复活、坐骑到期与装备事务并行/中断/重放、其他角色不受影响、过期租约、上骑间隔边界、施法/空中/形态门、多人原生可见性、切图与重连不恢复临时骑乘、固定移动与其它模型修改组合。当前没有客户端画面、速度、动作、Buff/模型解除或双人共乘验收。

特殊2134行为参数、乘客邀请/接受/拒绝与离开、自动骑乘设置、水域门、升华/刻印/洗炼、当前资料缺链均未以空实现或模板回退算作完成。普通/商城物品静态关联数量仍引用前次研究，不把静态关联数升级成本批可用数或实机通过率。
