# 当前 KFM 动作注册与显式普通攻击资格：B18

日期：2026-10-09。本批确认当前 KFM 的 action ID、KF 文件引用、sequence index 与原生惰性动画注册链，
新增只读 typed reader/catalog。服务端可以据静态正 action ID 选择明确的本地候选动作；
这不恢复未知的动态默认动作家族，也不保证每个实时实例的 KF 已成功加载或通过播放 gate。

## 样本与唯一资料来源

当前 Impact `game.bin`，imagebase `0x140000000`，完整 SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；
packageindex `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
本批先执行默认13336 `ida:check`，再由同一 MCP 实际读取模块、base、输入 SHA；没有切换数据库或其他端点。

canonical `work/runtime/sqlite/impact_client_18_0_1_58.db`，实际 SHA-256
`41ba1538a37999c8bde9571279b287083c1de7e41d459f8380a41eb80e73c0e6`，core schema5/model extension1。
先只读核对 `model_resource_metadata`、六条 `model_resource_fields` 和八条完整 `model_resources.payload`，
各 payload SHA 与来源记录相同；没有新增模型表、字典、CSV/JSON runtime 来源或修改 canonical。
来源 provenance 与 NIF 映射沿用 [B17规范模型入库](model-kfm-canonical-adaptation-b17-20261009.md)。

新 raw：`work/exports/18.0.1.58_21b311448cd9/kfm-action-registry-b18-20261009/`。
其中两个 canonical JSON 是只读分析结果，生产接口只读取规范SQLite原始 payload。
完整 MCP 响应、复用链、覆盖及 SHA 集中于同目录 `evidence-index.json`。

## 当前二进制动作布局

复用并实际阅读 [B16](model-ordinary-action-family-b16-20261009.md) `0x1400459F0` 完整1166行四个连续窗口。
八份当前资源均为 `;Gamebryo KFM File Version 2.2.0.0b\n`、endian1；没有以其他版本格式推定当前字节。

| 依序字段 | 当前读取与 native 布局 | 本地读取边界 |
| --- | --- | --- |
| NIF signed-length ASCII string | byte37长度、byte41内容 → Tool+32 | 复用已确认 prefix；与来源派生字段逐项一致 |
| root signed-length ASCII string | → Tool+40；当前均 `Scene Root` | 保留原字符串 |
| 四个32位 word | Tool+112/+120默认记录的两个首word及两个后word | 中性跳过；不充当攻击时间 |
| uint32 action count | 后续 action 记录总数 | 数量必须受剩余字节边界限制 |
| action int32 | action record+0，Tool+48 hash表键 | 保留原 signed 位；只对正 ID提供 `FindAction` |
| KF signed-length ASCII string | action record+8 | 保留原路径，禁止凭KFM/NIF名字另造KF路径 |
| sequence int32 | action record+16 | 是KF对象数组索引；不能当 action/wire ID |
| uint32 transition count | 每 action 后续转换数 | 不决定普通攻击家族 |
| target action int32、type int32 | action内部转换表 | type4/5引用共享默认记录，没有 inline body |
| 其他type的 inline body | scalar word、string-pair count/两字符串、word-pair count/两个32位word | 完整消费中性字段；不命名未知控制语义 |
| 最后的 group count/records | group ID、string、entry count，每entry六个32位word | 完整消费到EOF；当前八份group count均0 |

当前全部190条action唯一，4,926条transition均type5，八份都精确解析到原始文件末尾。
本地对负 sequence、重复 action、非ASCII、缺KF引用、边界越界及额外尾字节拒绝；
这些严格资料策略不声称 native 同样拒绝。原生重复action会覆盖旧值，本地不默选最后一条。
转换/group的丰富布局通过同一当前 parser 支持，合成回归覆盖它们以防跳位；当前原件没有额外转换业务。

## 实际原生 registry 创建与 KF 加载

当前 biology 模型路径入口已在B16闭合 `0x14045E080` → 实际 model virtual24 `0x140522010`。
本批完整读取该135行 load，沿 `0x140EC2F70` 的已归档137行，确认：

```text
522010 (SingleModel load)
  -> EC2F70 (current cached KFM factory)
     -> cache miss EC3D70: current Tool / NIF / ActorManager
     -> EC2350: clone real model/controller and action registry
     -> EC33B0 @ EC3180: initialize every Tool action in the clone
```

`0x140EC33B0` 完整136行是本批关键新 consumer：
先 `0x1400443F0` 枚举 Tool+48表全部 action ID；为每个ID创建200字节的 sequence，
名字为 `$` 加 registry 枚举位置的hex文本（不是 action或sequence ID）。
`0x1400269F0`创建后交给模型controller `0x1400248D0`，再将**原action ID**与非空占位对象写入
ActorManager+224表。`0x1404574F0` 的 exact-action存在检查只查该表、对象非null；它不证明KF已加载。

播放时 `0x140EC20E0` 完整136行先调用 `0x140EC37F0`，再查同一 action对象及播放条件。
`EC37F0` 完整310行：已有对象名字不以`$`开头且非force时可直接成功；占位名字时继续查Tool对应action。
该记录+8提供原KF路径、+16提供sequence index。新汇编窗口明确：

- `0x140EC38C0` 把record+8送R9，`EC38BC`将record+16放第5参数槽；`EC38D4`的`%s%d`是 KF路径+sequence 的cache键。
- `0x140EC39A5..EC39B3`将record+8作为第5参数，并取Tool+16目录作为R9；`EC39CA`的`%s%s`构造真实KF加载路径。
- `0x140EB6D80`加载到对象数组后，`EC39EF`读取sequence index；必须 `objectCount > index`且目标对象实际继承
  `NiControllerSequence` (`0x141448898`)，否则结果null并失败。
- 成功通过 `0x140059BF0` clone，再由 `0x140011590` 完整58行插入controller并替换同action的ActorManager+224对象。
- 后续真实NIF basename→Motion text-key cache仍走 `0x140044710/0x1400D6920/0x140EC4D60`；没有更换成KFM stem。

另外有普通基类的 eager KF loader：`0x1400107E0` → `010AB0` → `011440` → `027060` → `011590`。
实际读取证明 `011440`不是“占位创建”；它按KF路径调用stream virtual24，`027060`按index并核实际对象类型。
stream ctor `0x14004D9B0` virtual24精确指向 `0x1400511E0`，后者打开原文件并委托stream virtual8。
这个eager分支完整保留为旁证，当前biology创建主链是上面的 `EC2F70/EC33B0` 惰性链。
文件 `actor-manager-animation-registry-build.json` 实际是 `011D50` 的NiControllerManager递归查找；
`kfm-action-placeholder-build.json`实际是 `011440` eager序列加载。文件名不代替函数语义。

本批没有提取或入库KF内容、验证实际KF对象总数/类型、实际启动game或完成动画实机验收。
因此静态action资格与占位注册路径已确认，真实sequence加载成功和实例播放资格仍属于运行条件。

## 当前选中资源覆盖与候选可接边界

| canonical KFM | action数 | 1020 sequence index | 1120 sequence index | 初始生成type5布置覆盖 |
| --- | --- | --- | --- | --- |
| biology/m021.kfm | 25 | 8 | 9 | 8 |
| biology/m025.kfm | 24 | 15 | 16 | 5 |
| biology/m030.kfm | 24 | 5 | 6 | 6 |
| biology/m035.kfm | 24 | 10 | 11 | 10 |
| biology/m067.kfm | 24 | 3 | 4 | 6 |
| biology/m208.kfm | 33 | 6 | 7 | 9 |
| biology/m316.kfm | 33 | 20 | 21 | 3 |
| biology/n419.kfm | 3 | 无 | 无 | 6 |

53处生成type5全部有真实canonical registry来源，且与 `MotionModel.ModelResource` 完整metadata相等。
其中47处有1020/1120，6处N419只有1、2、201；八份都没有1220/1320。
当前Motion已有47处base timeline、44处含可切片hit，m316三处没有hit；静态KFM动作存在不补造缺失hit。

`0x140471710`普通命令完整24行明确：输入action等于`-1`或manager DWORD+120 mask`0x200`时才调用virtual184默认选择；
否则把**显式action ID**传给 `0x140457A80`。
默认selector的 byte304 mask`0x10`与1020/1120、1220/1320选择仍见 [B17动态family](model-ordinary-action-family-b17-20261009.md)，
本批没有找到其正向writer，也不需要以默认selector推断所有普通实例的家族来读取正ID资源。

可实施候选是：为已经独立获得普通AI资格的actor，选择其当前registry存在、同实际NIF ModelKey且有完整hit/end timeline的正1020/1120，
以服务端本地base-family选择策略发送当前正action字段。选择过程必须写明是本地候选，不声称还原native随机默认family。
不选择`-1`、不拿sequence index当wire动作、不从缺alt family推fallback、不为N419或无hit模型造动作。
实际 native mask`0x200`仍可覆写显式ID；无法据服务器静态资料保证每次客户端都原样使用它。

`457A80`完整48行还要求实例model存在、actor+664未阻止、目标action不等于正在占用的64/68/88/96/104/100/120槽、registry对象非null；
成功会取消之前120动作并设新action。这些不是静态reader能证明的状态，仍需后续实机差异调整。
[当前普通起手/回调](../combat/melee-action-presentation-20261009.md)与服务端HP/cut提交责任独立：
静态动作可播放资料不成为完整当前伤害算法或客户端回调扣血时序证据。

## 实现与验证

新增 `Domain/ModelActionDefinition.cs`：`KfmActionDefinition`保留action/KF/sequence和原byte offset/length，
`ModelActionDefinition`携带完整canonical来源、root、只读Actions与EOF字节数；`FindAction`只匹配唯一正ID。
`ClientModelActionCatalog`构造时一次读取/验证所有canonical payload并cache，
`Get(virtualPath)`区分缺resource与invalid payload；某一文件解析失败只隔离该文件，不删除其他模型或AI定义。

仅追加已有 `ClientResourceCatalog.GetModelResourcePayloads()`：继续同一个只读identity/schema/dictionary/payload SHA验证，
返回detached source与`CopyPayload()`，不向其他consumer泄漏可变共享数组。
没有修改原schema/store/importer或持久化派生action表；所有派生定义仅内存cache。
本批owner生产文件仅这一个原Catalog及两个新文件，`ClientSceneCatalog`/工厂由Root接入。

新 `ClientModelActionCatalogTests.Run`：action/sequence分离、不按KFM名字派生KF、完整丰富转换/group字段跳位、
全部截断边界、极大count/长度、重复action、负sequence、非法KF字符串、尾字节、来源hash/identity、
copy隔离、invalid文件隔离、canonical只读和8资源/53布置绑定。
资料层独立build/execution通过；完整服务端定向build0（0警告/错误），随后本模块定向执行通过。
初次server build发生Root施工中的缺类型错误；初次`dotnet run`custom build root导致启动位置错误，
均独立保留日志，最终直接执行实际隔离DLL，不将失败日志当成功验证。
仅owned四文件whitespace格式化；未执行全量check、改Program、重启/部署或做实机验收。
