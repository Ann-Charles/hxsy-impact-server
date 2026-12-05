# 通用跃击与击退的地图碰撞

2026-10-11。当前地图碰撞资料进入规范 SQLite，1802/1804 等所有强制位移在同一场景入口检查完整线段，遇到阻挡截停。没有怪物或地图 ID 成功例外。编译与定向验证、运行身份见本文后续记录；实机表现仍须重登核验。

## 当前 Impact 已确认

每次分析先执行 `uv run --frozen task ida:check`，通过 13336 MCP 核对 game.bin、base `0x140000000`、SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。资源索引 SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。先查规范库的 source_tables/source_layouts/field_dictionary/source_payloads；原来只有 INI 引用，没有 SMP 归档或包索引项，才提取缺失二进制。

| 地址 / RVA | 已确认事实 |
| --- | --- |
| `1411FD880 / 011FD880` | globe_data 原5写 SceneQuery string+40，V>=3读取；原始 SMP 名称。 |
| `14032D9A0 / 0032D9A0`、`14032C870 / 0032C870` | 读取引用；无显式引用时由 FSM 名称派生 SMP；去扩展名交 SMPManager。 |
| `1402F6230 / 002F6230`、`140EB4ED0 / 00EB4ED0` | 解码 `1414AF810` 为 `map\sknodemap\`，以类别2写入路径数组 `141733A20+64*2`。 |
| `140EB4E70 / 00EB4E70`、`140EB4DE0 / 00EB4DE0` | 从该前缀生成主 SMP / 辅助 FSMP 路径；`140F25240` 调用读取。 |
| `140F36D50 / 00F36D50`、`141022C80 / 01022C80` | 两个 u16 长度 ASCII 字符串、四个 short 原点/宽高、u32 网格字节数与原始网格。当前主版本 SMP2.0。 |
| `140F237F0 / 00F237F0`、`140F25A30 / 00F25A30` | 每世界单位2个半格，4个二位单元/字节，MSB 起；主图测试 `0x40 >> 2*(x&3)`，辅助图 `0x80 >> ...`。索引 `(x+2*y*width)>>2`。 |
| `1411FB6E0 / 011FB6E0` | dynamic_block 原1为键，原2/3为半格 X 上下界，原4/5为 Y 上下界；随后 `(maxX-minX)*(maxY-minY)` 个整数的非零值构成逐行阻挡位。 |

S002 主资源：`map/sknodemap/s002.smp`，key `ca513fc7748daecc`，raw SHA-256 `ec95344fbf378d63ef88670d49fbd2e82aa43d39b3affd2b596fa91938a08cb9`，原点0/0、宽高896/896、网格802816字节、总802846字节；NFS `3/321932e3` offset15467728。FSMP key `7ad9234da4e16ec8`，同边界，总802847字节。哈希按规范当前 NFS 规则：小写 basename 后接 `map/sknodemap`。

**内部第二字符串是原始标签，不是包身份。** 导出发现不同包项复用 S990 等标签，不能据此匹配地图。导出与 C# 导入都从原始地图引用计算真实 key，并独立核对安装 game/index、容器 SHA、包索引 offset/size/checksum/stamp、NFS header、完整解压字节和 raw SHA；标签单独保存 `header_label_raw`。

MCP 原件：`work/exports/impact58_21b311448cd9/scene-collision-20261011/` 的 reader-v1、bit-read-v1、globe-field-v2、identity-v1..v4、dynamic-v2；提取清单 `resources-export-v2/manifest.json` 只作导入归档，服务端不读取 JSON。

## V15 业务参考，不能代替当前格式证据

分析前执行 `uv run --frozen task ida:check -- --port 13338`，经该端点核对 ZoneServer、base `0x400000`、SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`。

`CEC_DistanceGoto.Execute@AF0B70 → CNode::CheckLineOfMoveUntilBlock@A49C40 → IsBlockGrid@A47D60 / CNodeTemplate::IsBlock@6249A0`：旧端按0.4间距推进，遇到阻挡回写最后安全位置；第一步阻挡与推进后阻挡返回值不同。水域另走 A49FE0。参考伪代码：

```text
last = source
for candidate on source→destination:
  if candidate blocked: destination = last; stop
  last = candidate
```

本轮 C# 使用当前半格资料做逐格线段遍历，替代固定距离采样，长距离位移不能漏过单个半格。斜角同时检查触及的两个邻格和对角格，结束位置按当前1/16坐标朝起点量化，保留一个坐标单位间隙。该截停和保守门策略是本地候选算法，不宣称与官方浮点/寻路完全一致。

原件：`work/exports/v15-server_ff7e039fe330/scene-collision-20261011/`，以及同样本 monster-skill-ai-20261011/distance-execute-v8.json。

## 入库、公共入口与边界

447套主/辅助图，共894资源、471960501原始字节，覆盖503个 INI 场景引用；剩余467组原始名称在该当前索引中未匹配，按名称保留 missing 清单，不能作为无遮挡地图。所有入库图原点均0/0。资源归档、SHA、包来源、原始标签和具名 SMP 前缀保存在 `scene_collision_resources` / `scene_collision_field_dictionary`；原始资源名是主键。动态数据按原生文本流跨行消费，不把 S9034 等长掩码的续行当新头；零宽/高的空定义不产生阻挡。原 globe5 改为 `collision_resource_name_raw`；dynamic 物理原2..5改为 `header_min/max_half_cell_x/y_or_mask_raw`，明确它们在逻辑头与跨行掩码中的双重角色；原6及后续直接列改为 `blocked_mask_word_NNN_raw`；超宽单元继续保留通用 source_extra_fields 的原始序号和值。字典、DDL、来源 SHA 验证和追加在一个事务，旧源 BLOB、原文、ID及字段顺序保留，重建导入保留碰撞归档。

```text
ClientResourceCatalog → ClientSceneCollisionCatalog → SceneMapData.Collision
→ ZoneSceneRuntime.CreateSharedScene → SharedSceneInstance
→ TryPrepareWorldEffects (完整位移预检)
→ SceneCollisionMap.ClipMove → 提案中的截停坐标
→ 已有 HP / 效果图原子提交 → AI/patrol 位置同步
→ 已有 WorldEffectPackets / S44113
```

怪物放置、动态生成和跨图召唤都使用所在实例的碰撞图；碰撞按地图资源，技能参数仍按怪物自身定义。墙前截停不取消已命中的基础伤害和浮空，位移未提交、SQLite忙重试仍复用原提案。缺失/损坏主辅图或非法动态数据返回地图/资源/行诊断，拒绝相关位移，不能假成功穿墙。S44113发送与服务器相同截停位置。

动态门/临时屏障开关状态尚未接实例事件消费者，本轮将当前定义中的阻挡单元保守合并，**仅这些单元持续阻挡**，不禁用整张地图。非零原点加动态片段仍缺当前证据，返回诊断。没有恢复完整 A*、普通巡逻寻路、身体半径净空、高度/Z、官方水域细分、动态门开关或实机验收；本轮不自动扩为这些业务。

必要跨模块修复：地图读取的 generator event Catalog 延迟到真正查询事件时构造，避免静态地图/碰撞读取被未使用的战斗事件资料前置阻断；保留原事件能力资格，没有用合成数据替代缺失资料。

## 定向验证与运行

编译0警告0错误；`server:collision:check` 七组通过，另三组直接效果/玩家技能/属性生命周期通过，共十组定向链路。覆盖主/辅助位图掩码、单个半格薄墙、长距离、反向、斜角、地图边界、真实S002/S003/S004/S122/S9034资料、空动态定义、跨行长掩码、非有限坐标、资源版本/截断/哈希拒绝、复制标签但正确包身份、语义迁移前后字段/超宽单元一致、追加幂等、整批失败回滚、缺资料拒绝、跃击与击退截停、已有HP提交/SQLite重试/浮空、跨图召唤、TCP墙前坐标与HP→浮空→击退顺序及不重播。12个修改服务端文件及规范库语义检查通过；新增提取脚本 Ruff 检查和格式检查通过。没有运行全量 check、全量测试或历史审计。

日志：`work/tmp/scene-collision-20261011/final-targeted.log`、`affected-effects.log`、`reuse-final.log`、`fields-v3.log`；第一次提取因标签重复中止，保留 resources-export 现场，实际导入只用经包身份校验的 resources-export-v2。首次测试发现浮点边界多退一个wire单位和地图事件Catalog提前构造问题，均已修复后复测。

13:45左右核对实际服务端PID30000及GM PID28408，通过受保护Task停止消费者，静态库备份 `work/runtime/sqlite/backups/impact58-before-scene-collision-20261011.db`；原子追加894资源，重复追加0，随后定向刷新双角色字段。13:56刷新公共构建并启动独立服务端副本PID13916，SHA-256 `0A36D3D9C1400B4620C0E86C97F70D4ABBA55711FC49B5499EAB46D21114A5C7`，6545..6548四端口均属于该PID、实际DLL哈希一致、stderr为空。GM恢复PID37988，6580就绪。原件 `runtime-verification.json`，日志 `work/logs/20261011/local-server-135612-080.out.log`。

重登后验证墙边跃击、击退和原生动作；自动验证与运行更新不等于用户实机验收。
