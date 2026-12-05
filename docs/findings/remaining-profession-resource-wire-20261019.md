# 剩余职业自身资源通知：当前MCP线格式登记（2026-10-19）

本记录只登记当前协议布局、客户端消费及源码编码边界。样本为Impact `18.0.1.58`、模块`game.bin`，完整SHA-256为`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base为`0x140000000`。根批次使用远程`http://192.168.1.9:13336/mcp`，按现行IDA MCP预检与同端点完整身份核对后读取；本子任务只读其已保存原件，没有另连IDA、切换端点或重新分析。

原件目录为`work/exports/18.0.1.58_21b311448cd9/remaining-professions-20261019/`，其中`health.json`、`identity.json`及`job-001.json`至`job-019.json`保留查询来源和顺序。冻结完整注册表为同样本`rmi-function-map.json`，身份采用`channel/ordinal/wireId/factory`，没有按名字、旧版本顺序或UI标题猜测RMI。

|当前身份|factory VA／RVA|body布局（不含u16消息ID）|当前消费|
|---|---|---|---|
|Zone784／S49261|`0x1410E0C70`／`0x10e0c70`|u16 count；count×u32 bullet ID；f32 fill value|GunTacticWnd event1084|
|Zone888／S51698|`0x1410F4490`／`0x10f4490`|u16 count；count×u16 note|自身actor音符向量+3240；GuitarTacticWnd event1004|
|Zone908／S39648|`0x1410F4860`／`0x10f4860`|u16 wing count；count×u8 wing；u8 PinkEnergy；u8 BlueEnergy|自身actor天翼向量+3288、Pink+3313、Blue+3312；DragonWingWnd event1004|
|Zone782／S8034|`0x1410D1B80`／`0x10d1b80`|u32 class mask；i32 value，保留DWORD位|多职业scalar分支；包含有符号DragonPower|

这些通知都没有actor ID，消费落在本地自身玩家／窗口；不能套用S53742的actor属性通道。字段偏移、动态数组和协议身份属于当前确认；资源如何增长、抽选、支付、平衡、清除及跨图／死亡生命周期必须另列服务端策略和真实验收。

## 双枪S49261

`0x141135D20`调用`0x140492B50`读WORD数量及逐DWORD向量，随后`0x141022C30`再读一个DWORD。`0x1404235B0`派GunTacticWnd event1084；`0x14097D270`从message+32取得向量、从+56按float取尾值，交给`0x14097D330`。后者逐项显示MagicBulletItem，未填槽循环明确止于4，并读取当前Parameter423乘0.1参与进度显示。

因此“WORD数量、DWORD条目、float尾值”与四个UI槽是当前消费者事实；wire reader自身没有由此证明通用上限4。源码`CharacterResourcePackets.DualPistol`按本功能四槽限制、逐U32及IEEE754位编码尾值。业务FIFO、六类魔弹等权填充、消耗和fill elapsed生产时点仍是[双枪本地候选](dual-pistol-public-capabilities-20261019.md)，不能据尾值float或UI进度推导完整官服抽选／填充算法。

原件：`gun-message-factory.json`、`gun-message-reader-body.json`、`gun-vector-reader-010.json`、`gun-tail-reader-010.json`、`gun-notification-consumer.json`、`gun-event-body-010.json`、`gun-message-apply.json`。本次未捕获新官方资源包，也未验证真实客户端四槽图形。

## 撼魂弦S51698

`0x141140CF0`先读WORD数量，再逐条调用WORD reader，不能因为服务端内部音符用byte就把wire缩成byte。`0x14042A540`复制message+32向量到自身actor+3240，并派GuitarTacticWnd event1004；`0x140A6EAF0`处理该event，窗口构建`0x140A6DAC0`创建编号1至3的音符槽。

三槽UI事实与当前说明中的三音组合支持源码本功能上限3；reader本身仍按收到的WORD数量读取。`CharacterResourcePackets.Resonance`输出WORD条目，内部1..3音符域、入列顺序、三音组合、释放原子消费与失败策略属于[撼魂弦候选及待测点](remaining-string-dragon-puppet-resources-20261019.md)，本记录不把该算法升级为当前客户端确认。

原件：`guitar-message-factory.json`、`guitar-message-reader-body.json`、`guitar-notification-consumer.json`、`guitar-event-body-010.json`、`guitar-event-handler.json`。实际音符入列与释放后的wire、UI图标和持续状态仍待真实保留账号验证。

## 幻龙偶S39648

`0x141135D60`先读取WORD数量，逐BYTE读翼向量，随后两个BYTE读入message+33、message+32；即wire顺序是Pink在前、Blue在后，不能照actor内存的Blue+3312／Pink+3313顺序发送。`0x1411768F0`派Zone桥虚槽+944到`0x14042A750`，其复制天翼向量到actor+3288、分别写Pink／Blue后派DragonWingWnd event1004。初始消费`0x140435F10`也写相同三组字段。

`0x140AA40A0`从天翼byte判断1粉／2蓝，分别选上下翼图，并由PinkEnergy%d／BlueEnergy%d图名读取两量尺；两BYTE和达到0x64时触发满能量显示。窗口有两翼显示阶段；reader没有据此设数量硬上限。源码编码器选择本功能最多2翼、值域1..2及能量和不超过100，是与当前UI和资料配套的本地输入约束。每翼充能量、比例裁剪、第三次转换和marker消费仍见[资源候选](remaining-string-dragon-puppet-resources-20261019.md)，不是本次wire确认的官方算法。

原件：`magic-doll-resource-ui-012.json`、`magic-doll-vtable-014.json`、`magic-doll-event-handler-014.json`、`magic-doll-resource-writes-015.json`、`magic-doll-notification-consumer-016.json`、`magic-doll-initial-consumer-016.json`、`magic-doll-message-factory-017.json`、`magic-doll-message-dispatch-017.json`、`magic-doll-reader-018.json`、`magic-doll-reader-body-019.json`。实际资源、满量／消耗、两翼显示和原生UI仍待真实账号验证。

## S8034当前多资源分支

`job-001`新反编译`0x14041DC20`，结合`dragon-power-window-register.json`确认mask0x40000把message+36作为有符号int转float写自身player+3132，然后向DragonPowerTacticWnd派event1078。此前只记录axe subset的annotation应扩为当前多资源消费，不能仍称其它资源均未实现。

当前该函数还含mask4→AxeTacticWnd、0x400→TachiTacticWnd、0x1000→float+3120、0x20000→非负时写float+3128并派窗口event1078／FunctionWnd1004、0x80000→float+3136／PlanetaryWnd。斧与太刀在此桥只转发，斧下游signed低16语义继续保留原记录。负DragonPower的DWORD位必须保留；容量±10、平衡档、增减及余量算法属于[升龙棍显式候选](remaining-dragon-source-cannon-candidates-20261019.md)，不是有符号codec能证明的公式。

## 文档、源码及验收边界

现行`rmi-semantics.18.0.1.58.json`新增3条`wireStatus=confirmed / semanticStatus=partial`，源码codec已写、handling=partial、clientValidation=pending；S8034保留历史axe官方packetObserved范围，并将新增多资源及本地客户端接受明确列为pending。没有新增协议字段语义静态表，也没有触碰未知C表字段字典。

修改前完整正文保存在`docs/history/snapshots/20261019/remaining-professions/docs/protocols/`，包括原rmi-semantics及class-resource-fury。本次只完成文档登记与保存preimage；未执行构建、测试、PG、部署、启停或实机验证。根批次已有的身份核对与源码事实不能替本批资源战斗／GUI验收。
