# 角色仓库与地图标记（18.0.1.63）

2026-12-11，通过本机 IDA MCP 查询。远程端点未连接成功、无可用远程重启通道，故依工作区约定使用本机。模块 `game.bin`，base `0x140000000`，完整 SHA-256 `f4db40f6dd13eb4d3c366f7f0b1a52a4dca9c2e08f6f9ab1df89428e140bc7d2`；自动分析和 Hex-Rays 已就绪。原请求和返回保留在忽略目录 `work/exports/ida-18_0_1_63/warehouse-map/`。旧版地址没有作为本批证据。

## 仓库消息

| 消息 | 已确认的 wire body | 当前消费者 |
| --- | --- | --- |
| S52368 | u32 NPC actor | 注册141164A3C，reader1403802A4，dispatch141180A00，bridge1404310D0；缓存非空时打开 StorageUI |
| S11230 | u16 header；u16 byteCount + bytes；u8 groupCount；每组 u16 capacity、u8 group、u16 bitmapBytes + MSB bitmap；按位发送非空 DataItem | 注册141164A73，reader141180A30，dispatch141180D40，bridge140431770；141096F60复制到内部消息，1404C1F30建立角色仓库组 |
| S14422 | u16 storageSelector、u16 group、u16 slot、DataItem | 注册141164AAA，reader14114AD80；selector==1映射账户库，其他映射角色库；bridge140433B80调用1404AF130并刷新StorageUI |

DataItem 复用现有公共编码。容量先于开窗：1404310D0检查1404BA7A0返回的仓库组总容量，零容量走另外的原生分段请求，不能靠单独开窗解决。当前实现主动发完整 S11230，header=0，7个扩充状态字节为0，然后发S52368。账户仓库与分段读取族未接入。

普通移动回执140434DF0明确区分 kind4／12（StorageUI），现有C54095／C50553普通地址布局保持适用。本地只启用角色库kind4，复用公共移动、数量、堆叠、交换及拆分，S14422补齐专属格刷新。银行与普通背包互通；装备、扩充袋、账户库不取得银行操作能力。

## 资源和资产规则

友方C_Biology interaction type3、问候字段 `#5##` 作为仓库服务的整类本地映射，不按NPC编号放行。当前角色在可见、近距、存活的保管员处打开后持有该次 PlayerLease、Scene、ActorId、BiologyId、Incarnation；每次存取重新与Map事实比对，并交公共SceneChange在共同提交时校验。

初次开库为同一Game资产提案补kind4/group0，默认40格为**本地服务策略**，不宣称官服容量，不覆盖已有组。物品实例、寿命、绑定及附加字段随原资产保留，Archive异步保存沿用公共容器增长／库存事务。新建PG结构和显式 `Impact.PostgresSetup upgrade-bank <absolute-workspace>` 均允许kind4；不在登录时升级DDL。账户库、银行扩充袋、仓库整理仍未启用。

## 大地图／雷达标记

S25514 注册141166E54，reader141155C50：`u32 actorId, u16 biologyId, u16 operation, float32 x, float32 y`。reader以u32读取最后两字段，1407901CC／1D1以float加载。dispatch1411837E0调用桥1404200D0，向ZoneMapUI和RadarUI发布event500。

ZoneMap14078FE30：operation0读取模板并新增／更新以actorId为键的标记；operation1经140795780按键移除。原生模板查询1411EC700访问GameData+7744；加载1411EB4CE／1412249C0的当前文件为C_Biology。行解析141222F00的第5列按分号拆分至vector+216；14078A5C0取首个图标，空列表拒绝标记。C_Biology SHA-256 `f3254975454359811600d538b3a00d09076d2a893fc6c72056d63bd8e57018e2`。

第5列已登记 `map_icon_keys_raw`，同步语义列名、字典证据、导入／迁移入口和Catalog消费者。当前运行源为Data目录，本机没有离线SQLite参考库，故未伪造一次SQLite迁移或数据库检查通过。

服务端按当前非空图标资料处理整个生物类别，使用完整已发布场景快照，与战斗AOI独立；不以玩家距离漏掉配置精英，不让标记授予交互／攻击权限。死亡、消失和离场删标记，重生重新发布，位置变化增量更新。没有图标的模板不伪造图标；实机仍需确认不同原生界面的呈现。

## 验证

生产增量编译0警告／错误。`--storage-map-repair-repro`通过角色库存入／取出、物品实例与数量守恒、缺失／过期保管员拒绝、原生容量和MSB位图，以及真实图标定义40231在AOI外的标记、静止去重和死亡删除。`--current-gameplay-repairs-repro`通过非零背包组4／槽7的任务数量通知修复及本批直接相关既有复现。未执行全量测试。已对开发PG显式启用kind4，五服务已更新并Ready；真实仓库交互、重登保留、拆分／交换图形表现及M地图仍待用户验收。
