# 当前Impact源神成长映射核准 2026-10-18

本批确认六轴静态映射的真实缺陷：旧本地候选将攻击与最大HP对调。当前同版C_Partner/C_PartnerGrow的解析器、源神六个getter和中文UI链共同证明正确顺序为**攻击、暴击、速度、最大HP、防御、闪避**。星级1..4选择C_Partner四组六轴grade，等级key选择C_PartnerGrow行。该确认不等于完整额外养成或官服最终战斗公式，也不把修改源码、迁移或部署写成真实玩法已通过。

本研究先落稿`docs/findings/eidolon-growth-20261018.md`，定稿完整归档到`docs/history/research/impact/eidolon-growth-mapping-20261018.md`；provider证据引用固定使用后一路径。现行入口为[源神模块](../../../modules/eidolon.md)、[源神协议](../../../protocols/eidolon-requests.md)及[字段查询](../../../project/client-data-query-schema.md)。本文相对链接按最终归档位置编写。

## 样本、通道与来源

仅Aura Kingdom Impact 18.0.1.58；game.bin，image base `0x140000000`，完整SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；索引完整SHA-256 `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。规范SQLite为`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`。

根代理已在本批远程`192.168.1.9:13336`完成Impact预检及identity核验，导出位于`work/exports/18.0.1.58_21b311448cd9/eidolon-growth-20261018/`。本文作者仅复核已保存导出、当前源码和规范SQLite，只读打开SQLite；没有新增MCP、IDA/UI、V15、构建、服务、live或PG操作。全部VA/RVA只适用上述样本，VA减基址即本样本RVA。

| 来源 | 版本/结构 | 原始表SHA-256 |
| --- | --- | --- |
| C_Partner.ini | V.21，137列、178行 | `f61900332c461dd0871d199da8dac43366638a8106dc1b92319479e5a36e2905` |
| C_PartnerGrow.ini | V.1，61列、150行，level1..150 | `95b5d3456ee91e0bf056a083da8dc7c6edcb21d700de112582d432251cee602c` |
| T_TextIndex_cn.ini | V.1，2列、50794行 | `0b9d80d52566dfc34df58ccaf31f54960050b0ddfb8e6edebe720d95af5882bc` |

库内`source_tables/source_layouts/field_dictionary/source_payloads`已按原client_key/source核对；source_payload原始字节重算SHA等于表来源SHA。`static-before.json`保存迁移前资料身份、字典、payload哈希和按原列序计算的全表值指纹；它不是额外运行资料源。迁移前84列字典仍为unverified，物理名仍为field_XXX，不能在实际执行迁移前把资料库状态写成已改名。

| 来源 | payload SHA-256 | 原始列序全表值指纹（static-before算法） |
| --- | --- | --- |
| C_Partner.ini | `f61900332c461dd0871d199da8dac43366638a8106dc1b92319479e5a36e2905` | `b2b2fbabc15ae6c0c47da27b4568c684b6a8e152eed54687777853fc251171fd` |
| C_PartnerGrow.ini | `95b5d3456ee91e0bf056a083da8dc7c6edcb21d700de112582d432251cee602c` | `f8d9bc1de292874ebb2b2918871ac403c1fa055672dacb61d97603d6d12d68d2` |

## 已确认的六轴读取与UI命名

源神运行对象在`+72`保存Partner记录指针，在`+80`保存Grow记录指针，`+530`为星级WORD。`constructor.json`的`0x1404F108C`按Partner ID查询，`0x1404F10ED`按等级查询，结果分别接入两个指针。

下表axis从0起算。Grow段偏移是getter加在Grow记录指针上的段基址，grade从1起算；解析器每段首值实际位于`段基址+4`。

| axis | 语义 | getter VA | Grow段偏移 | Grow原始列（1起算） | 对象附加DWORD | UI文本key |
| ---: | --- | --- | ---: | --- | ---: | ---: |
| 0 | 攻击/伤害成长 | 0x1404F1990 | 0 | 2..11 | 476 | 1278 |
| 1 | 暴击成长 | 0x1404F19C0 | 40 | 12..21 | 480 | 1279 |
| 2 | 速度成长 | 0x1404F1A80 | 80 | 22..31 | 484 | 1280 |
| 3 | 最大HP成长 | 0x1404F1A50 | 120 | 32..41 | 488 | 5400 |
| 4 | 防御成长 | 0x1404F19F0 | 160 | 42..51 | 492 | 1282 |
| 5 | 闪避成长 | 0x1404F1A20 | 200 | 52..61 | 496 | 2812 |

`0x140DF4610`及续片中的调用点`0x140DF4886/0x140DF4F4C/0x140DF5505/0x140DF5A87/0x140DF5EA7/0x140DF6373`依次调用六getter，并接同版TextIndex键。规范T_TextIndex_cn文本分别为：

| key | 当前原文 |
| ---: | --- |
| 1278 | 对同等级目标最多造成%s1的伤害 |
| 1279 | 对同等级目标有%s1%爆击机率 |
| 1280 | 普攻速度%s3秒；攻击速度提升%s1%；技能冷却时间减少%s2%（原文换行） |
| 5400 | 源神血量上限为%s1 |
| 1282 | 对同等级目标抵免%s1%伤害 |
| 2812 | 额外提高%s1%闪躲同等级目标攻击的机会 |

这一链确认的是属性轴名称及表读取。暴击/速度即使某些等级值相同，也有各自getter与消费；不能靠数值相似重新合并。

## 已确认的星级段与grade

`partner-loader-wrapper.json`的`0x141257FD0`绑定C_Partner parser `0x141255790`。`partner-row-parser.json`显示先消耗原1..11；`0x141255B6E`设WORD指针`base+115`，第一次写`pointer[-1]`，即字节偏移228。每轮六个short，`0x141255C4B`移动6 WORD，`0x141255C53`控制四轮，因此原12..35是连续24个grade。

| 星级 | 原列 | 内存偏移（字节，十进制） |
| ---: | --- | --- |
| 1 | 12..17 | 228..238 |
| 2 | 18..23 | 240..250 |
| 3 | 24..29 | 252..262 |
| 4 | 30..35 | 264..274 |

统一选列为`Partner原列 = 12 + 6*(star-1) + axis`；原生short地址为`P + 216 + 12*star + 2*axis`。

`0x1404F3AE0`读取运行对象`+530`，`0x1404F7090`在`0x1404F70E1`初始化为1。S2962既有消费者`0x140409410 → 0x1404F7470`的case0x16（十进制22）在`0x1404F77EB`写这个WORD。因而不能把默认1当成无需同步的全局固定星级；要由真实拥有记录的Star逐槽发布。`EidolonPackets.Star/TeamSnapshot`已统一发布，已有十个保留账号、十种源神的原始S2962核对真实Star1..4及等级80/90/100；各角色随后均取得准确出生与独占宠物直接伤害/目标HP账。002/003/005原失败仍保留。分批结果见下文及[真实账号验证记录](../../validation/eidolon-growth-real-accounts-20261018.md)，图形客户端显示未验。

迁移前178行×24个grade共4272值在2..10；Grow虽有grade1档，当前178行未选择1。`grade-display.json`的`0x140559FB0`存在1..20图标分支只证明图标选择能力，不能把成长读取范围扩成20档。

## 已确认的Grow列与等级key

`grow-loader-wrapper.json`的`0x141258BB0`在`0x141258BC6`绑定parser `0x141258920`，在`0x141258C62`调用`0x1412580D0`。`grow-load.json`外层envelope标addr为`0x141258710`，但导出的代码函数头实际为`sub_1412580D0`，不能把envelope查询点冒称函数首址。

parser在`0x141258953/0x14125895D`读取原1的u8等级并设为map key，六个十次DWORD循环的目标首项分别为`+4/+44/+84/+124/+164/+204`，对应原2..61。加载器`0x1412585F7`分配`0xF4`字节，与等级/填充和60个DWORD相符。

对axis0..5、grade1..10：

```text
G = 按等级key查到的Grow记录
P = 按原Partner ID查到的Partner记录
grade = int16(P + 216 + 12*star + 2*axis)
成长表基线 = uint32(G + 40*axis + 4*grade)
Grow原列 = 1 + 10*axis + grade
getter返回值 = 成长表基线 + 对象DWORD[476 + 4*axis]
```

native无`grade-1`，因为记录开头含等级及对齐；按SQL原列定位时则要正确换成0基数组索引，不能同时减两次或给native再加4。

`0x1404F71D0`先把等级写入对象`+58`，通过表接口`+1352`按key查询，`0x1404F723E`更新Grow指针。`object+576==0`分支会按`0x1403E2310`返回对象`+12`值限制查询等级；既有同样本建槽函数进一步证明该字段为银行标记，0为非银行、1为银行，不能声称所有显示路径均无条件使用源神原等级，也不能据此伪造持久等级。当前服务端按真实持久level查Catalog并保留公共combat level1..100上限。静态level1..150行存在不等于大于100已实现。

## 静态例值与真实缺陷范围

以下仅从同一规范库按原始client_key读取的演算例，源神2、level80。它不是新增JSON/CSV运行资料源，也不是新角色/账号或真实战斗测试。

| 星级 | 六轴grade顺序 | 攻击 | 暴击 | 速度 | 最大HP | 防御 | 闪避 |
| ---: | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 1 | 5,2,3,2,4,2 | 131654 | 3215 | 4823 | 64565 | 13583 | 3215 |
| 2 | 6,3,3,2,5,3 | 137924 | 4823 | 4823 | 64565 | 14628 | 4823 |
| 3 | 7,6,5,4,7,5 | 144193 | 7716 | 6752 | 73013 | 16718 | 8038 |
| 4 | 8,7,6,5,8,6 | 150462 | 8681 | 7716 | 77237 | 17763 | 9645 |

旧映射将axis0读作HP，将axis3读作攻击。星1例因此曾使演员HP使用131654，而正确成长表HP是64565；攻击方向相反。该问题是当前映射真实缺陷，不应继续只写“未知候选待考”。旧源神与Boss原始日志、HP与伤害保留当批事实；不回填它们为新基线的实测，也不按修后数值重算旧胜场或补全未验技能。

## 非银行最终缓存与必须同步的六项属性

本轮根代理新增当前Impact MCP导出`nonbank-object-create.json`（`0x1403BEE50`）与`attribute-receiver.json`（`0x140409410`），并核同一完整样本身份；旧同样本`eidolon-combat-20261018/partner-add-native.json`继续原位保留。建槽函数`0x1403BEE84`先置v10=0，银行标记a5非零时改1，`0x1403BEF04`把v10写到对象`+576`；receiver接入`0x1404F7470`。因此final属性函数的零值分支与普通非银行源神槽已由本轮原件再次确认，不能假定所有分支都执行Grow公式。本文作者只读复核这些导出，没有自行调用MCP。

普通槽对象的final getter直接读服务端缓存。`property.json`的`0x1404F7470`逐键写入：5→+204攻击、6→+208暴击、7→+212速度、4→+216最大HP、8→+220防御、9→+224闪避。只发布Level/Star不能替代这些缓存。本批已发布的实现新增Domain纯值`EidolonBaseAttributes`，由Game `LocalServer.ReadEidolonBaseAttributes`复用同一GrowthCatalog，`GameMapBridge`的ReadyFrames接入`EidolonPackets.TeamSnapshot`并发六项基线。

每个合法编队槽先S62569，再等级key0、星级key22、攻击5/暴击6/速度7/最大HP4/防御8/闪避9，共八个成长S2962；原待机key3和S554仍有自身职责。发布值代表当前已实现成长基线，未纳入的守护/装备额外修饰不能借cache字段名冒称已还原。十个保留账号已核八项原生值、准确出生HP及实际宠物伤害；002/003/005的失败由后续独立成功原件补充，没有改写。Map六轴安装诊断与原生核包分别保留，诊断不是共同Finalize回执，GUI实际显示仍未验。

## 本地公共映射、尚未确认的公式

本批Catalog按当前来源身份、唯一Partner行、唯一等级key行、实际137/61列和合法grade检查，返回带原Partner/Grow列号与SHA的六个具名成长值；原公共生物属性工厂接攻击、暴击、速度、防御、闪避与TemplateHp。不采用单个源神ID、数值白名单或缺行fallback。暴伤/命中参数与命中/伤害结算仍有各自原来源与候选边界，本研究不将其升级为官服算法。

六个getter本身还加`+476..496`运行值；完整final攻击`0x1404F18A0`及最大HP`0x1404F35A0`另有`+140/+152`、`0x1404F3130`百分比/平值、舍入与分支。`object+576==0`的final路径还可直接返回`+204/+216`等已发布值。因此确认table term不等于装备、洗炼、守护、进化、附加养成或最终战斗全链已还原，不能把所有附加项默认0的当前兼容基线称为官服最终数值。

C_Partner原12..35的24项与Grow原2..61的60项是本批84个具名字段范围；原1仍是原始key，其他未知字段保留序号。`ClientEidolonGrowthFieldEvidence`已按当前game/index/两表SHA精确登记：

- Partner：`star_{1..4}_{attack|critical|speed|max_hp|defence|dodge}_grade_raw`。
- Grow：`{attack|critical|speed|max_hp|defence|dodge}_grade_{1..10}_raw`。

SQL的dodge与业务纯值Evasion均指本批axis5闪避，不新增另一轴。`ClientEidolonGrowthCatalog.Get`与`ClientEidolonCatalog.GetGrowth`是静态level1..150/star1..4读取；`GetCombatAppearance`在接入生物战斗前另明确限制level1..100。静态读取能力与当前战斗能力分开，不能用较高等级缓存/表行证明实打支持。

本批物理SQL/字典通过公共资料工具已完成84列迁移，紧接重跑为0；`static-after.json`记录Partner24项、Grow60项confirmed，且`AllOriginalValuesAndIdentitiesUnchanged=true`，原始列序全表指纹和payloadSHA均与迁移前一致。当前字段查询正文已列实际provider名称及迁移后SQL示例，未使用别名替代物理改名；以下构建、运行发布和真实账号证据分别记录。

## 实施、发布与当前原生验证

根代理保存的`work/tmp/eidolon-growth-field-migration.log`为84列改名，`eidolon-growth-field-idempotent.log`为0列；两次均明确source bytes/row identities未改。`eidolon-growth-services-build.log`记录包含Core的服务端必要构建24.63秒、0警告/0错误；`eidolon-growth-wire-build.log`记录真实协议runner构建11.50秒、0警告/0错误。`eidolon-growth-reuse-database.log`记录语义字段检查PASS（`0 selected files; semantic fields checked=True`）；后续`eidolon-growth-reuse-files-002.log`明确11个修改生产文件PASS，两个检查范围分别成立，原错误路径的失败日志保留。

更新前五实例inspect已停止，旧登记的`eidolon-growth-crash-retirement.log`明确`crashRetired=true/safelyStopped=false`；`down.log`为空，不能将这一步写成正常排空停服已验证。随后`pins/deploy/up`原件记录五宿主完整快照/依赖发布及启动；`eidolon-growth-published-{fleet,dependency-hashes,ports}.json`证明当时五实例running/Ready/authenticated、47份依赖哈希全部相等、6545..6548四端口由同Gateway监听。005随后出现的Gateway未决及本轮第二次更新另有原件：Map/Game/Login正常停止，Archive最后正常停；Gateway9952未正常完成排空，按已核实例与启动ticks作准确异常退休，不能写成正常停服成功。`eidolon-growth-routing-retirement-plan.json`及`routing-{down,crash-retirement,archive-stop,deploy,up}.log`保留该完整链。最终`eidolon-growth-final-*`核对五实例Ready/authenticated/未决0、47依赖匹配、四端口，以及十角色当代真实Confirmed释放、owner空/lease0、saved=confirmed；原发布成功与中途故障、最终恢复分别记录。

| 发布依赖 | 已保存SHA-256 |
| --- | --- |
| Gameplay.Core | `24eaa2a9120e30ea3d5b2be2d664eb6b0bc01c7341df2713d81ad4967e4303f3` |
| Game | `bf2f9b1e2cf59a90fc83e8705d03e087aaaf218a51100c4e1488d666c934cb3c` |
| Map | `2551ea9ad9230d6ffbd4ef51eeeca766b3e7f2168dd831736ad70504dc2ec077` |
| Gateway（退休路由修复后） | `6230414399e2b998478b7ff0dfbc634c42bbfa762594d980012c87e97c90846c` |

本次成长验证使用原十职业身份journal中的保留账号，不创建或删除账号/角色/源神。显式开发进度准备只升不降，原owner离线与当代Confirmed、已拥有行和无active/pending门继续保留；不称自然练级/升星消费已验。最终十个账号、十种源神的完整成功结果如下，六轴依次为攻击/暴击/速度/最大HP/防御/闪避：

| 原批次/角色 | Partner | 等级/星 | 六轴基线 | 实际出生HP/Max | 实际技能/正伤＝目标负HP | 释放epoch/资产版本 |
| --- | ---: | --- | --- | --- | --- | --- |
| 001/2958 | 2 | 80/1 | 131654/3215/4823/64565/13583/3215 | 64565/64565 | 54002/43010 | 28/142 |
| 002/2959 | 3 | 90/2 | 134755/9756/6098/102998/15854/4065 | 102998/102998 | 54005/56683 | 24/115 |
| 002/2960 | 4 | 100/3 | 224923/10532/13541/120480/24448/10030 | 120480/120480 | 54007/61756 | 25/175 |
| 002/2961 | 5 | 100/4 | 205364/15045/12036/133658/24448/20060 | 133658/133658 | 54012/72779 | 25/111 |
| 004/2962 | 6 | 80/1 | 125385/3215/3215/68789/13583/4823 | 68789/68789 | 54432/38721 | 49/363 |
| 006/2963 | 7 | 80/1 | 106577/3215/3215/77237/13583/4823 | 77237/77237 | 41253/33797 | 45/295 |
| 007/2964 | 103 | 80/1 | 119116/6752/4823/64565/12539/3215 | 64565/64565 | 54055/43048 | 25/227 |
| 007/2965 | 106 | 80/1 | 131654/4823/4823/64565/12539/3215 | 64565/64565 | 54019/37391 | 29/257 |
| 007/2966 | 109 | 80/1 | 131654/4823/4823/64565/11494/4823 | 64565/64565 | 54064/43670 | 34/291 |
| 007/2967 | 112 | 80/1 | 119116/6752/4823/64565/11494/4823 | 64565/64565 | 54028/50014 | 27/255 |

每行八个S2962值与真实Owned的level/star和Catalog六轴一致，S36124的准确pet actor/owner/model/level/HP均匹配；S8941为该pet直接正伤，独立目标HP等值下降，S45144额外HP差量为0。目标初始HP均1999999999，目标终值逐角色见各evidence；全部满足`1999999999 - 本行正伤 = 目标最终HP`。各角色原Owned/Team前后相同，正常Close并沿既有WaitReleased核对释放，最终owner=false、lease=0且无清owner/伪回执。星级1..4是不同Partner/等级的横向样本，不能称同一源神四星变化或自然升星已验。

002在2962已通过同步/HP后，GM目标未在AOI出生而超时，整批原`Passed=false`保留；其中前三角色成功不因此抹去。003重连与旧目标当前不可见的失败保留，未对迁图或公共Reveal唯一归因。004在当前1251原地完成2962同保留源神的最小重放，不能反写002/003成功。

005原批终态失败，无complete.json：2963/Partner7、80级星1的八项同步与准确出生HP/Max77237成立；目标C0000355可见后45秒直接伤害与HP差量均为0，随后cleanup killtarget取消。角色仍正常释放epoch44/资产版本292，owner=false、lease=0。`eidolon-growth-005-failed-fleet.json`记录当时Archive/Login/Game/Map Ready、Gateway运行但Degraded（原未决1），后续实跑当时暂停，未把未出伤归为职业或源神公式错误。根代理定位并修正Gateway退休Map路由的Resolve消费门：只在原binding/原seq/prefix校验后接受`Finalized && UnresolvedOperations==0`来关闭Outstanding，随后仍需MapRouteClose的准确RetirementCompletion；不伪造该输入Accepted/Rejected或执行成功。GatewayHost必要构建1.41秒、0警告/0错误，精确异常退休9952及完整五服务更新后，006以2963当前1251位置重放成功，原005失败不改写。

007其余2964..2967通过正常GM/Role.Transfer从3迁到1251，每次核对owner epoch准确+1，并在新代重新核对八项属性、准确出生与独占宠物直接伤害/HP；未直接改PG位置，正常收起、Close与Confirmed释放，角色位置和进度保留。`eidolon-growth-audit/summary.json`汇总十账号十源神、星1..4、等级80/90/100全部通过；`raw-files.json`固定44份成功/失败/进度原件的字节数与SHA，本次复核全部相同。

完整分批证据、旧失败、Gateway窄修/准确异常退休与后续重放统一见[真实账号验证记录](../../validation/eidolon-growth-real-accounts-20261018.md)。本轮确认十角色的成长属性同步、准确出生与实际伤害，不将单例伤害扩大成全部三十技通过；星1..4为不同Partner/等级的横向样本。旧Boss胜场/失败继续原位保留，本轮没有重跑两队Boss，不宣称新成长基线已复验先前重复战斗稳定性。升星消费、GUI、守护/连携、额外养成、完整官服最终公式及等级大于100仍未验。

## 改正文前完整版本与检查

改写前完整原文在`docs/history/snapshots/20261018/eidolon-growth-mapping/docs/`，原相对目录保留，`manifest.json`记录字节与SHA；不覆盖既有历史版本。

| 原正文 | 原字节数 | 改前SHA-256 |
| --- | ---: | --- |
| `docs/modules/eidolon.md` | 9461 | `6cde673b8d07415a9b07ea87d2813b76adce9d6d0bd4a313cabbc1bc12420c17` |
| `docs/protocols/eidolon-requests.md` | 10592 | `765ef3d22e62a328756fe14ccd0f7195f57b4210be8e0b6b4b4be918f5a56fe1` |
| `docs/project/client-data-query-schema.md` | 6011 | `67199008317ca33adcc895bc255cc6b830921178da76fb12c18e5d4de2d19454` |

正文只改源神成长/星级和字段支持边界，不改status、中央Boss统计或旧验收原件。本批文档轻量检查已核UTF-8无替换字符/冲突标记、代码块成对、全部相对正文链接存在、三份原文快照字节/SHA相等、84字段命名和算式与实际provider一致、表内固定原始导出SHA保持；本次状态更新只复核根代理保存的迁移/构建/发布/真实协议记录，未自行执行玩法、构建或服务操作。

## 固定原始证据索引

以下文件均相对本批exports目录，SHA是本文只读复核时的原件值；原件保持原位，不改envelope地址或输出内容。

| 文件 | 字节数 | SHA-256 |
| --- | ---: | --- |
| identity.json | 497 | `70cc9848c486a014152f897370e3f294faedbfef223f0d417d1b034adeba9796` |
| health.json | 865 | `76babec61cefd4f20f781e340e0b127aaa4f65487887710b1a897e5e1e55690e` |
| static-before.json | 1054815 | `e0b47b961d1790756ab26b330cf8d48cb8708e50c98348edd092e607aa4fbf67` |
| partner-loader-wrapper.json | 4243 | `4e714931c896d862664c5c635bf49683933d4428acf0afe5f2019a89d52e10a3` |
| partner-row-parser.json | 66168 | `a15480bed3073aed5fa7e73ffe4167a5ec7f15cda012efcd062898a701a0cfae` |
| grow-loader-wrapper.json | 3622 | `a3d5eec40011b815ed97efa3a2589294b213ea89f98a56cd0c095f1b7ba01ba9` |
| grow-parser.json | 9970 | `ed0990bd6b3c4acaa82de9bcd436c900388f7e9bc02da18286e281adfc012fb8` |
| native-1404F1990.json | 1003 | `7a14813dd78c93d00049544efbdb721dfdd5607d0e2e4192c5217b98623b3b9b` |
| native-1404F19C0.json | 1082 | `489abe66ec674ec1940d7ec7f831675915204e373320f8b9f6e40eed2da496db` |
| native-1404F1A80.json | 1082 | `86df05960995c05a6ffc7397f3a4da6a0b3d90f0d9656b08bc5b1fcbb6a6685c` |
| native-1404F1A50.json | 1084 | `634f4ac93455b089394f8f3097b0d0dff35dbc09b6e98dffcb2be4d6364cc9cd` |
| native-1404F19F0.json | 1084 | `8debac0ab5ad6b70fc393eaa1ff152aeedefa825813e22e3bd536f6cee7a5ac2` |
| native-1404F1A20.json | 1084 | `7643cb0108569e82c89ce0b4daba4c8678c071f2543a24fcf3ea6a117fc73957` |
| growth-tooltip.json | 73726 | `f5aed676d6e078bf7df549296cead28d5efa533b0da6b3c709567727216a5943` |
| growth-tooltip-816.json | 61144 | `267fce70827768d8a78cb457f8d0906ae334d325a9e9e79e38a66a16157d30ce` |
| star-value.json | 637 | `bdb046cfcb33481e9f62f2134bbe47b5bfbcd7781ad6c8ae0f6370329cea090d` |
| init-fields.json | 4582 | `389690e9c47a967734d4bd821700f03e91ab56ff8abcd7c97ec628addcf4fe72` |
| property.json | 45695 | `5fd73cb0aa83c449973600eadf6e4a2503f1a8ef0a2c7290ccec787a19af3ea2` |
| constructor.json | 14777 | `3a3f211786b6476740f5a739c00cfb3f904ee15376ae956dfef465a1c2ffe4a4` |
| set-level.json | 3690 | `de554a313e9d47e8ff37ebf60ae9af0bd0f0fee46b979522bb650266ca51fcd0` |
| attack-final.json | 2419 | `189d940d1e932441fba2a175b4c010639c25571c21b2ebb04faeae485e9bd277` |
| maxhp-final.json | 2072 | `3d217487b57d4e918ddf343fe6305198c54c59fd699c970fbfa8fcda705ebfbc` |
| attribute-receiver.json | 10397 | `893f27504eb8329ad76211a10c93368cd80b66751aed5fba619514ae173737f4` |
| ../eidolon-combat-20261018/partner-add-native.json | 4090 | `05e40cfbb63d56e44b617cf3629526f589c39cc5dae08227b72da5ce07b34e28` |
| nonbank-object-create.json | 4090 | `05e40cfbb63d56e44b617cf3629526f589c39cc5dae08227b72da5ce07b34e28` |
| static-after.json | 67506 | `047fb3bc724013ce44743d3ca2e45416c67133b91589421a8d8b24416174db9f` |
