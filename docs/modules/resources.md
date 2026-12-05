# 静态资料、模型与RMI登记

后续研究和接入遵守[V15参考停用约定](../project/server-reference-policy.md#v15参考停用-2026-10-17)。本页保留既有实现的历史来源；仅有V15依据的数值与流程仍为待复核候选。

## 唯一资料来源

当前Impact18.0.1.58静态资料在`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`，只读Catalog核game.bin/packageindex身份并按原client_id/client_key查询。来源、原文、字段字典与语义列保存在同库；自增id只作库内关联，不发给客户端。

官方更新只变资源索引时，按完整索引身份另建`impact_client_<版本>_idx_<哈希前12位>.db`，不覆盖原库。已导入`f6ca849d0efe`修订的资料、场景、模型动作、碰撞原件和图标索引；该修订已完成字段与Catalog适配，五服务和GM已切换并重启，见[发布记录](../history/deployments/client-resource-cutover-20261017.md)。新旧game.bin字节、已有表版本及列布局一致；复用已确认的读取序号证据，更新来源哈希及物理语义列，保留完整身份/来源校验。未知字段仍保留原状态。原件入库不自动继承旧字段确认或解除专属Catalog样本门，流程见[资料库约定](../project/client-reference-database.md)，实际结果见[更新记录](../history/implementation/tools/client-resource-update-20261017.md)。

确认字段时同步物理语义列、字典、导入/迁移、Catalog、必要消费者与待测场景；仅布局确认或未知字段继续保留原序号/待验证，不为命名猜测语义。缺失定义、重复键、未映射宏/布局变化返回可定位诊断，不生成硬编码、CSV/JSON并行运行来源。

## 模型与协议证据

AI与场景核心引用、坐标及布局适用范围见[静态字段格式](../protocols/scene-ai-static-fields.md)。

普通生物模板等级/类型/静态标志、场景格式版本、普通区域到几何记录的引用、区域类型/XY及位置标记XYZ已按当前消费者确认并迁移具名。Catalog与普通区域查找共用原序号映射；位置标记不会因此自动成为出生点，未知几何和选择参数继续保留。原件及实际迁移范围见[字段消费者闭环](../history/research/impact/scene-field-consumers-registration-20261016.md)。

AI三组的阶段/概率/时间、阶段与技能喊话、阶段附加效果，组外扫描/保持距离概率，以及普通生成数量/延迟/寿命/启用共27个槽位的历史参考映射已写入同库字段字典，保持`unverified`及原序号；新导入复现同样证据。阶段附加效果按C_Enchant读取，不把同号C_Spell当作效果施放；喊话按C_Dialogue原client_id读取。当前客户端诊断确认的三组挥空技能引用已具名并接Catalog，触发未闭合处明确诊断。阶段/队列见[前批记录](../history/research/impact/ai-stage-spawn-runtime-20261016.md)，新增12槽的来源、迁移摘要和通用消费者见[分组闭环](../history/research/impact/ai-group-runtime-20261016.md)。C_Ai本批未新增当前业务已确认列，仍为9个confirmed、1个source_key、38个unverified，不能将参考已读清计入当前确认数量。

挥空原20/30/40字典证据已补记TRIGGER_UNCONFIRMED和V15缺少对应槽位的版本差异，引用含义的confirmed状态不等于触发算法已确认。Catalog单独冻结挥空引用/定义及诊断，不并入普通定时/战斗技能；等级超出现有公式资格时仍保留引用，不回退等级。[最新核对](../history/research/impact/ai-whiff-trigger-20261016.md)记录4份当前配置、模式0缺口和必要源码修正。

本批新增scene_position原8用途编号、scene_gateway_area原2几何引用两个当前已确认语义列，导入/迁移及入场、复活、传送公共Catalog同步；1249条来源字典具名更新。AI原5/9的扫描/保持距离参考映射新增2条字典证据，仍是unverified。BYTE空值/低位转换接入现有AI读取，原始数据不改变，见[组外与场景字段闭环](../history/research/impact/ai-scene-outer-fields-20261016.md)。C_Ai当前确认数量不增加，27个有界参考槽位分属AI23与生成4；旧批次25槽统计仅属于其原范围。

后续核对已确认scene_gateway_area原3首个事件编号，物理列`first_event_id_raw`及914条适用字典登记实际更新；6/9/13列公共读取与导入/迁移同步。原9退避证据补齐上层阶段门、出生计时、最大攻击范围输入及汇编调用参数，并接入带碰撞、取消/停止与攻击互斥的普通AI通路；这些既有候选业务仍保留unverified，C_Ai当前确认数量不增加。详见[退避与事件字段闭环](../history/research/impact/ai-retreat-scene-events-20261016.md)。

KFM原始payload、NIF路径、模型动作/sequence、Motion和来源哈希在规范库及原归档保留。动作ID不等于sequence index，静态登记不证明客户端live加载或所有姿势存在。当前布局/ID由Impact证据确认；V15仅保留历史来源，不再用于后续业务参考，AzerothCore继续按架构参考边界使用。

原生演出时长通过`ClientCutsceneTimingCatalog.Get(stem)`读取规范库`cutscene_resources`原件及具名TimeLength/StartTime/RepeatStartTime，校验payload与样本身份。原场景宏/来源表哈希及容器/包索引证据同库存档；`client:cutscenes:export/append/read`提供按实际场景引用提取、短事务追加和只读查询。当前14份覆盖新手旅程所经四图扫描，缺失或非零start/repeat保留诊断；只读协议模拟使用，不等于图形影片验收或服务端计时回调，见[演出资料及边界](../history/implementation/quests/scene-client-trigger-completion-20261018.md#演出原件与时长规范追加)。

RMI按通道/ordinal/wire身份登记，注册、注解、codec、成功业务与实机是独立轴。语义JSON及workbench仍在docs/protocols，历史CSV/manifest按原输入冻结，不能用注解覆盖率推算整体玩法完成。当前查询/维护入口见[RMI规则](../protocols/rmi-catalog.md)。工作台按当前Impact请求调用者、窗口/控件绑定与通知消费者维护模块归属，保留未闭合字段和业务边界，见[逐项归类依据](../history/research/impact/rmi-classification-20261016-b7.md)；本轮只改元数据，不改成功/实机标记。

## 查询与工具

资料结构/SQL例子见[字段查询](../project/client-data-query-schema.md)与[资料库规则](../project/client-reference-database.md)。资源缺口先查source_tables/source_layouts/field_dictionary/source_payloads，确需逆向才按[IDA端点与恢复规则](../project/ida-mcp-endpoints.md)优先使用远程MCP；远程超时先尝试仅重启MCP并复检，仍不可用可改用本地MCP。开始分析、重启后或切换端点后重新预检实际模块、image base及完整输入哈希，每批检查与查询固定同一端点；记录切换和原超时请求状态，不跨端盲重放有副作用操作。历史端点保持原记录身份，不改写为本次来源。

AI三组技能引用、Biology的AI引用、场景布置与巡逻核心字段已按当前Impact消费者证据登记语义列、字典及导入/迁移，并同步Catalog消费。入口为`client:scene-ai:fields`；原始序号、样本及迁移核对见[字段登记证据](../history/research/impact/ai-scene-core-field-registration-20261016.md)。技能引用确认不扩成阶段/概率/冷却算法确认，混合巡逻布局不能共用V5后续点的列步长。


## 依据与验收

源码、定向验证、运行发布与客户端验收分别按[模块状态](../project/status.md)登记。下列原报告保留样本、地址、算法、日志、失败和批次范围；本页不替它们新增验收。

- [client-reference-full-import](../history/research/impact/client-reference-full-import.md)
- [client-model-action-sql-20261010](../history/research/impact/client-model-action-sql-20261010.md)
- [skill-fields-remaining27-20261014](../history/implementation/combat/skill-fields-remaining27-20261014.md)
- [rmi-migration-progress-20261013](../history/research/impact/rmi-migration-progress-20261013.md)
- [azerothcore-architecture-study-20261014](../history/research/azerothcore/azerothcore-architecture-study-20261014.md)
