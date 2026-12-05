# 源神召唤/收起五服务候选接入（2026-10-16）

范围：用户要求参考V15已读链，补当前Impact操作、成功通知与场景实体，先实现、后集中实测。本批没有部署、启停进程、写开发PG或执行功能/并发/实机测试。当前说明见[模块正文](../../../modules/eidolon.md)，[改前全文](eidolon-before-summon-20261016.md)保留原正文，仅调整归档后的相对引用。

## 当前证据

| 样本 | 模块/基址 | SHA-256 |
| --- | --- | --- |
| Impact18.0.1.58 | game.bin / 0x140000000 | 21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2 |
| V15参考端 | ZoneServer / 0x400000 | 363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f |

Impact packageindex为`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。先读规范SQLite的dataset/source_tables/source_layouts/field_dictionary/source_payloads，再按原client_id查询；C_Partner 137列、源hash `b5a6e7aea4b95f877ec9d337311b72e2d6093ae0aa3daff1bb0af6e0a772fca6`。没有新增静态JSON/CSV定义或把未知列改为confirmed。

分别执行`uv run --frozen task ida:check`及`--port 13338`成功，经`192.168.1.9`对应MCP再次读取完整模块、基址、输入哈希。初次uv缓存/临时目录拒绝先于MCP连接，通过将进程级UV_CACHE_DIR/TEMP/TMP设到work/cache、work/tmp解决；未更换端点或绕读IDB。

原始Impact结果：`work/exports/18.0.1.58_21b311448cd9/eidolon-summon-20261016/`；V15结果：`work/exports/v15-server_ff7e039fe330/eidolon-summon-20261016/`。全部新二进制分析均走上述MCP，未改/移动数据库。关键原始文件：state554-factory.json、consumer-vtable-constructor.json、state554-reader.json、attr-body.json、special-template.json、full-spawn-reader.json、born-calls.json、born-asm.json。

- 已确认当前C13189的两个u16与出战getter；当前按钮在对象状态1/2时传operation0，否则1。
- 已确认S554：factory1410E5C00 → reader141137E3C/141137E50 → dispatch141170590 → vtable1414C4BD0+504 → consumer140410E10；vtable由140404360构造。bool/u16/u32，body7。false清当前槽，true安装槽，尾u32供连携技能计时，本轮发0。
- 已确认S2962：reader14112E6EC/14112E700，u16/u16/u32/string；14116F6E0 → vtable+880 → 140409410 → 1404F7470。属性3写状态DWORD+8，其他属性/模式不扩为完整确认。
- 旧顺序S36408的reader141130210是三个u16，不能作S554。本批没有覆盖历史原候选表，而在当前协议与登记中写明确差异。
- S36124当前reader14046A770的mask bit5为owner DWORD+104，与type4的+168不同；140425CE0有63500/63499特殊运行等级与actor分支。当前资料63500主源神模板、63499副本分支，本轮用主模板；不按某个源神ID加成功例外。

完整当前包体和消费者见[协议正文](../../../protocols/eidolon-requests.md)。RMI语义台账只改C13189并新增S554/S2962生产者的有限范围注解；GM既有三项相应改为已连接源码，clientValidation仍pending，不宣称所有模式或实机通过。

## V15参考与当前映射

已读ElfWork73EC50 → ToWork478590：work0转ToIdle，work1转CallElf，网络只允许0/1。CallElf477790含资格、BornElfPet、属性/状态/效果及通知。此次经同样本MCP补读BornElfPet A51140调用链及关键汇编：读取ELF_TEMPLATE，取CKFElf.GetModelID、GetMaxHP，创建CElfPet、配置AI/owner/运行等级，再注册actor。完整反编译失败于A51AB2，保留born.json错误，未宣称完整算法还原。

本批以这条职责链为参考，将0/1映射为收起/召唤并结合当前按钮状态消费实现候选。当前C_Partner原列3的模型关联、C_Ai跑速与模板HP作为场景候选；不声称C表是准确当前S端定义，也未还原V15 GetMaxHP或官方成长公式。特殊模板、消息ID和字段宽度按当前证据，未照搬旧V15协议/地址。

## 五服务实现

Game：准确owner入场时通过EidolonStore/Archive读取一次账号拥有、角色编队；源神请求在原角色资产turn核对资格并固定scene change。复用现有Game ingress维护账号/源神的在线占用，不为功能新增锁/连接/退出Flush；共同结果Unknown保留原根，新占用只在确定Abort释放，成功替换/收起清理旧占用，最终准确owner退休清理其余占用。

Map：原C13189来源进入公共GameBusiness FIFO/预约，包含旧源神actor。预备阶段核对原槽/操作、注册62029、存活/退休、共同身份、现有源神incarnation和基础CD；固定模型、跑速、HP候选。Finalize安装新实体时复用公共birth hold，旧实体保留到Release；同一场景turn原子移除旧演员并揭示新演员。公共AOI发S36124/S34024，跟随复用公共owned-pet碰撞与S44113，避免一侧Applied先被看见。S2962/S554走已有共同结果出口，发包失败不重新执行召唤。

生命周期：死亡帧移除实体并从已发布快照清理源神状态UI；普通退出/断线/切图由公共退休准确代次移除，不跨图自动重召。旧会话不能删除新owner。死亡后的Game账号占用保守保留至显式收起/替换或owner退休，自动死亡到Game的占用释放事件仍待补。当前召唤不写旧PG活动租约，也不新增心跳SQL轮询。

必要交叉修改：MapGameSceneChange/Facts/HasSceneMutations、公共actor metadata/AOI与退休归属增加源神；既有共同完成/保存机制复用。Game编译首次发现Compatibility跳跃代码的可空sharedScene解引用，在原条件加空判断修复；没有接管该模块其他行为。后续运行更新需同步Game/Map和共同依赖，不在本批执行。

## 保留范围

- 使用数据库已有拥有/编队；拥有列表/出战映射全量初始同步尚未接通，不能直接宣称源神UI完整可用。
- 非攻击演员已实现跟随/收起；攻击AI、技能、守护贡献、合体/进化与正式成长公式未接入。HP仅当前特殊C模板原值的场景候选基线。
- 地图禁止召唤、游泳、骑乘、连携等完整服务端门及能力组合尚未完成，不能仅凭客户端按钮或现有基本资格宣称V15全链等价。
- 原钥匙和洗炼适配继续拒绝，真实守护池仍关闭；不授予测试源神、不扣测试钥匙、不开放GM写入口。

## 编译、轻量检查与待集中测试

Game与Map分别`dotnet build .../Impact.Game.csproj`、`.../Impact.Map.csproj --no-restore --nologo -v:minimal`通过，均0警告/0错误。只编译相关服务及依赖；没有编译/执行测试项目。修改C#文件执行了限定include的whitespace格式整理。源神模块及RMI台账更新与其他在途变更按功能区域保留。

新增EidolonSceneLifecycleTests并登记既有测试runner，覆盖共同完成前出生隐藏、替换前旧实体可见、准确槽收起、防旧owner清理新代次；EidolonProtocolTests增加S554及S2962属性3独立字节fixture。测试源码均为待集中测试，未把编译通过写成用例通过。

集中验证清单：

1. 已拥有两种不同源神/四格编队，0/1操作、空槽/越界/未知操作、来源被截断/尾字节、状态1/2下的真实按钮行为；完整初始同步另闭合。
2. 双角色同账号争用、确定Abort与Unknown保留、重复原根不重建演员、连续请求/CD、切槽替换中任一侧断链及准确恢复。
3. S2962/S554顺序、S36124特殊模板等级/模型/owner、AOI进入/移出/重入、多人观察替换无双演员/中间空窗，缺模型/模板/冷却资料在提交前诊断。
4. 碰撞跟随、位置变化/停步、死亡自动移除与界面状态、断线/切图/角色重入准确代次；死亡后账号占用保守边界。
5. 源神攻击/属性/禁召地图等缺口不产生虚假成功；普通库存、药剂、其他召唤物及公共退休不因新增场景change失效。

轻量检查结果：指定22个服务端文件的`server:reuse:check -- --files ...`通过；限定交付文件的pre-commit（C#语义格式hook跳过，已单独完成whitespace格式）通过。pre-commit初次因用户目录缓存不可写未能运行，改用已有work/cache/pre-commit；随后大文件检查暴露既有RMI工作台575KiB超过512KiB，保留770项及所有值，仅将items/modules/chains数组改为每记录一行，结构相等校验后为498422字节，再次轻量检查通过。这不是台账统计重算或其他模块内容改写。
