# 基础背包整理接线与当前完成包

状态：当前Impact请求、完成包与UI消费已通过13336 MCP核对；基础背包源码已接入。生产增量编译和7文件reuse通过，故障最小组件复现通过；PG事务、TCP会话与真实客户端验收待集中测试。未部署、未重启。

## 故障与当前协议证据

服务端原HandlesMessage和背包分派只有拖动C54095、拆分C50553和丢弃C36629，C498没有处理；整理按钮进入客户端整理流程后得不到专用完成包，无法执行预期合堆或完成展示。

本次先执行`uv run --frozen task ida:check`确认13336握手，再由MCP核对模块game.bin、基址0x140000000及SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。地址仅对应Impact18.0.1.58；原始查询与输出位于`work/exports/18.0.1.58_21b311448cd9/inventory-sort-20261013/`。本批未使用V15或前项目的协议、排序算法作为当前证据，也未直接读取IDB绕过MCP。

已确认调用链：

- UI建立`1407F45C0`定位`/Embed/DownPanel/FunctionStatic/AutoStackBtn`；注册`1407F84A0`将该按钮接到`1407F3420`。
- 普通点击`1407F3420 →1407F8110 →140C50AC0 →140C613F0`；带修饰键的确认窗口`140C63710 →140C50F10 →1407F8110(a2=1)`。UI会准备合堆候选；本地页/保留格筛选存在，但C498没有显式页或范围字段。
- `140C613F0`复制当前背包进行候选演算；`1404B2970`将扁平索引转换group/slot。sender `1403A5B00`使用body writer `140387C40`，写u16计数及四u16候选：源slot、源group、目标slot、目标group。kind隐式为0。
- 注册`1411509A1`、id_store `1411509AB`、global `14174C65C`与不可变RMI映射一致：Zone ordinal371、wire498、factory `1410C1AD0`。相邻19413是另一客户端发送业务，不能因为邻近当作整理回包。
- 专用完成为Zone ordinal752、wire59616、factory `1410CECE0`、global `141F5EED8`。reader thunk `141129E20 →1411742A0`读u32计数、四u16条目、u16 kind及boolean rejected。
- `141174390`通过已安装inventory bridge+768到`14042DCC0`；`140C4D930`将条目存入按首段slot/group比较的原生map。完成消费按每项的末段源地址移动到首段目标地址；kind0消费普通包，4/8/12有其他存储分支，不在本次实现范围。
- 完成消费先清player+5592等待位；rejected非零清player+5596且不移动，成功遍历map，刷新InventoryWndV2/FunctionWnd并设置客户端整理时间及完成提示。S8383会激活玩家，继续禁止在整理时当成全量刷新包。

## 实现与明确边界

`InventoryRequests.ParseOrganize`严格检查向量长度和末尾；`ZoneSession.Routing`接入完整消息家族与公共资产操作屏障，场景ready后调用专用处理。整理同拖动一样会中断待处理物品施法。

`InventoryOrganizationPlanner`只支持当前单页基础包kind0/group0且capacity不超过110。请求的所有地址先统一校验；非法组/格整单拒绝。合堆只按请求候选进行，兼容性复用`InventoryDeliveryPlanner.Compatible`，包含模板、绑定、耐久、field58、强化、有效品质、六轴品质和组合词条；达到真实模板上限即停止，不兼容候选跳过而不吞物品。没有物品ID白名单，装备maxStack1不会合并。

合堆后按已有格位顺序将剩余物品收拢到包前面的空位。这是**本地稳定收拢策略**，不是已确认官服的类别/品质排序算法。当前请求没有完整的本地页/排除格配置，不能宣称支持扩展多页、特定保留格、自定义分类排序或仓库整理；多页范围明确拒绝，单页排除格设置仍待实机核对。

`InventoryStore.Organization`使用`OpenForCharacter`、同连接事务及`CharacterAssetReadContext`校验归属、读取一次当前快照，再调用公共`SetQuantity`/`Relocate`。先更新合堆数量及清理耗尽源，再按目标格递增移动到确实为空的格子；无需临时越界位置。存活实例ID、绑定、耐久、强化和所有品质字段保留，不重新生成装备；穿戴集合不变。全部执行成功才提交，事务失败不发布。

提交后顺序是：公共状态出口发布合堆数量→S59616原生顺序移动/解除等待→公共状态出口最终格位核对。完成回包map每个目标唯一且递增，避免原生map重排导致移动顺序错乱；失败返回空map/kind0/rejected1，空包或已整理包也会完成。网络发送异常不重做已提交的事务。

未猜解快捷栏完整u64的低28位；S59616已确认会触发原生FunctionWnd的移动事件，当前C28526保存入口保持。整理后的物品快捷栏重绑、耗尽源引用以及重登恢复仍须集中实机确认，不能以协议编解码通过代替快捷栏验收。

## 编译、故障最小复现与待测

生产构建`dotnet build src/server/Impact.Server/Impact.Server.csproj --no-restore`最后一次0警告/0错误，日志`work/logs/20261013/inventory-organization-build.log`；该次DLL SHA-256 `227DB4844F9B44C808E7F3934F1AD068D34E3920B11F1E9DE12A9B1D094CC853`。初次修正本模块不存在的错误枚举；另一在途时装模块的编译错误已由其当前改动消除，本批未覆盖其代码。

`server:reuse:check -- --files`检查7个修改生产文件，通过，日志`inventory-organization-reuse.log`；本批没有新资料列语义确认或数据库结构变更，因此不运行--database检查。

实际故障仅运行独立最小组件复现`work/tmp/inventory-organization-20261013/Repro.csproj`：确认498进入会话路由，四字段地址顺序正确，4+6合成10并保留目标实例，格2收拢到0，59616使用u32计数及正确目标/源顺序，并加载当前两条版本绑定RMI注解。结果PASS，日志`inventory-organization-minimal-repro.log`。没有连接或修改业务库，没有运行完整测试项目、模块回归、全量检查或重启。

`InventoryOrganizationTests`登记待集中测试：堆叠上限、绑定不兼容、稳定顺序、装备完整元数据、耗尽源、重复空候选、截断/多余字节、原生顺序map与最终快照一致、拒绝解除等待。**该测试入口未执行、测试项目未编译。**

集中测试需补：共用PG开发库的真实归属/回滚/位置唯一约束、多种候选及后项失败、资产异步写屏障后整理、当前客户端整理按钮/完成提示/重复点击、空包和满包、多页拒绝、保留格配置、物品快捷栏及重登。TCP检查必须等同连接后续完成屏障，不能只收到结束包就立即宣称最终状态已处理。

本批未更新运行服；当前local-server.json仍记录PID29984。源码接线不等于用户当前连接已生效。
