# SessionInitialize与背包附件容器约束

## 第26轮实际入场拒绝

账号5537/角色2969第26轮在选人后、S12767之前被Archive SessionInitialize拒绝，原角色随后正常Close/Archive Confirmed。本批只读查该角色最近6条SessionInitialize持久业务回执，并读取当前`inventory_containers`种类约束及该角色container5；没有全库巡检、登录、补值或清除owner。原件为`work/logs/20261018/quest-holy-city-completion/session-initialize26-readonly.json`。

本次业务OperationId为`71317bc5-ab40-497b-92c3-5d1d546408bd`，producerGame为`55e54c4f-e063-448d-8cad-a1518f42a7cf`，回执实际Status=Rejected、FailureKind=PostgresDatabaseException、Diagnostic=null。`e95e1b4913644f90b1883f255d2cc99e`是原入场RPC请求，不冒充该Archive业务OperationId。ArchiveBusinessExecutor的PG拒绝分支没有存具体SQLSTATE或constraint名称，因此不把它们写为已实取。

当前约束实际为`CHECK (kind = ANY (ARRAY[0,1,2]))`，2969的container_id5不存在。现代`LocalServer.MapBridge`声明additional容器包括`ClientBagExpansionCatalog.Container`；该Catalog复用`BagExpansionInventory.Container`，容器id5、kind5。SessionInitialize预览发现缺容器后，经原初始化事务调用InventoryStore.EnsureContainer缺失分支执行INSERT。因此当前源码与实际schema之间有确定阻断；不是任务奖励、物品原11参数或角色进度问题。

另排除PG布尔读取猜测：本次只读确认EXISTS的PG类型为boolean，但共用`BusinessDataReader.GetInt64`在`BusinessConnection.cs:278`调用`Convert.ToInt64(native.GetValue(index), InvariantCulture)`，将bool正常转0/1，并非调用Npgsql的原生GetInt64。此前成功初始化回执保留，不为这一猜测修改通用读取器。

## 必要处理与范围

现有`PostgresBagExpansionSchema.Install`和`Impact.PostgresSetup upgrade-bag-expansion <workspace>`已实现本次专用升级：同一事务把`inventory_containers_kind_check`扩为0/1/2/5并补comment，不改已有物品、数量、实例、槽位、容器或角色归属。Taskfile入口为`server:bag-expansion:upgrade`。本次无需再写初始化特例、在登录时偷偷修改schema或运行全库upgrade-assets。

由总负责人核对包含该命令的已有必要构建后执行显式工具；本代理未自行升级、构建、部署或启动角色。旧Rejected回执保持原样，结构升级不能把它变成Committed。后续正常新入场产生新的SessionInitialize操作，新增缺失声明容器继续走原公共初始化事务，不重发已登记starter或任务奖励。旧操作防重、Archive保存与角色所有权约束保持。

当前已完成只读定位和现有升级入口复核，未宣称升级已应用或第26轮恢复成功。执行及重登验收另由[运行记录](../../deployments/quest-holy-city-completion-20261018.md)集中维护；[背包扩容原实现记录](../items/bag-expansion-20261018.md)保留当批未升级的原边界。

后续总负责人完成必要工具增量编译及唯一显式`upgrade-bag-expansion`，原约束按上述范围升级，保留旧Rejected回执；复用完整16b快照恢复五服务。第27轮原5537/2969实际收到S12767及Ready11074，随后正常出本、NPC重接及再次入本，具该初始化故障恢复证据。该轮后续首领未出生是另一个场景事件重入问题，不把容器升级等同于任务通关或全部背包玩法通过。
