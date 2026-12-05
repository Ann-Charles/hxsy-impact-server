# C15 AdmissionHealth001：真实高HP保存与再入场独审

本批独审通过限定范围：剑盾2962实际取得有限MaxHP来源，接受琴2963真实恢复到74908，在合法在线Max74908下正常退出并保存74908；该来源不持久化，随原Map角色正常退休结束。第二代入场首个原生S4038已经是66331/66331，第二次保存也为66331。四次正常Close/同代Confirmed与Road/库存保留均有原件。**这不是离线自然到期、反射战斗、Boss胜利、零HP复活或完整客户端GUI验收。**

审计只读固定原件、冻结源码契约与既有C15部署清单；未访问PG，未运行live/build/服务，未改源码、测试、中央/status或C14旧报告。仅写本唯一报告及 `work/tmp/shield-admission-health-cut15-001-high-hp-native-audit-20261018.json`，后者SHA `9EEEC306938450D90D3D85A81DD7D5F857FEC2FE5B2226B5F34A944C2E93DEE0`。

## 原件与版本范围

目录 `work/logs/20261018/shield-admission-health-cut15-001/` 共7文件，审计前后SHA逐个相同，原帧1222条。独立JSON保留完整文件大小/SHA、逐原Hex解析、固定Map字节、源结束读取和四次释放：

| 原件 | SHA-256 |
| --- | --- |
| complete.json | 807C0FBF03DDE433F3B9817E6C93FD35872BB4AD3E842567BA6BBF50688A51F9 |
| evidence.json | DF3280E0BE4881AE6CA77F5BCDA191C950C19D4AB1C30324A05999EB67F076ED |
| release.json | 49A8C798AD6BEBF9EB47569D62DDDA0A722578F2F08A9B80DDFEC0899A2BD900 |
| sources.json | 1708C3A34AE3539EB3FFC0BAE53CADD8F71B2DA267A68ED02532C9FABFBCF90F |
| run.json | 044A3AD619192F7503FF00BC70F131BE3081C918B929BD2356C5C0145E947CE1 |
| map-append.raw.log | 3408D7F9EAAB0D439FCAF2F33E4A010DD19BA8F6CA7BF4F3EC12B0A9E585F791 |
| map-stderr-append.raw.log | E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855 |

原run绑定 `ten-profession-cut15-wire015`：Core `1F756C283704CF418E59C59FEA36D04583BE22476DECD081812C882DE6A69718`，Game库 `13F5B7738E8203A51242C7314562669BF33484A83E72A7208F863F5798D23A7A`，测试DLL `A7A40E3CAE2656D30FEBB76970D1AED9944E2ED844033641FAF262BD23032B74`。Map PID23020、实例 `29779e2c-493b-4923-bf9d-dd559bda6190`。保存的部署fleet/47依赖/四端口记录与本run一致；加载Core的Archive/Game/Map三端均为此SHA，五服务记录Ready。只读既有清单，没有再次请求健康或端口，也不把它冒充后来Boss批次的事后检查。

## 四个首包与合法高HP

独立从每条原S4038解析三个长度前缀字符串后跳过11字节，剑盾HP/Max位于完整帧偏移35/39，琴位于38/42；没有用summary数值或测试端夹限替代原字节。

| 代 / 本人 | 首S4038 At | 原HP / Max | 原始HP八字节 |
| --- | ---: | ---: | --- |
| 第一代剑盾2962 | 751511249546 | 66331 / 66331 | `1B0301001B030100` |
| 第一代琴2963 | 751592581945 | 51690 / 51690 | `EAC90000EAC90000` |
| 第二代剑盾2962 | 751939839886 | **66331 / 66331** | `1B0301001B030100` |
| 第二代琴2963 | 751984492724 | 51690 / 51690 | `EAC90000EAC90000` |

永久属性重建、第一代无临时源S8825及原生baseline均Max66331。真实51404输入 `89A0CCC8000000000000`，S40994接纳、S16863 cast2/skill51404存在，无拒绝/取消；其正式51370在At751622610481新增，原Hex：

`5D44920B0000AAC8000004010000010100000000006200FFFFC10100000000000000`

解析actor2962、effect51370、stack1、TTL260t、native SourceKey449；SourceKey不冒充实例GUID。紧接本人S8825 At751622610659的偏移10 Max为74908（`9C240100`）。当时HP仍66331，**增加Max本身没有制造+8577恢复**；实际+8577来自后面的共同恢复提交。这是本次聚合后的Max差量，不声称已隔离一个百分比公式。

真实恢复后、正常Close前记录HP/Max74908/74908，正式源仍余18237.242ms。第一代正常退出后的权威原始读取为CurrentHp74908、永久profile.MaxHp66331；第二次入场之前的原始读取仍保持同值，证明不是测试先改成66331。74908保存时原Map实际允许Max74908，不能因持久永久Max不同而称其在线HP非法。

第二代首S4038已经限制为66331，原生面板也为66331；随后第二次权威保存CurrentHp/Max66331。这证明实际Game再入场在首包之前限制退休高HP，而不是等客户端或测试reader以后修正；该代没有−8577补偿帧来伪装首包正确。

## 真实recipient恢复包与HP只结算一次

只有一次琴51703输入 `A3E9F7C9920B00000000`，target2962；本人S40994接纳，S16863 cast4/skill51703，完整观测为true、Actions1、0失败/拒绝/取消。该输入发生在实际Max已为74908之后。

| 准确原帧 | 收件人 | 解码 |
| --- | --- | --- |
| At751672964256：`EED1920B0000000081210000` | **受益者2962本人** | S53742 actor2962 / key0 / signed +8577 |
| At751672964479：`DB0000000000920B0000812100000082FFFF0000` | **受益者2962本人** | S219 source0、target2962、amount8577、flags0x8200、animationFFFF、opaque0 |

两帧相隔223个10MHz tick，即0.0223ms。S219完整20字节，source@2、target@6、amount@10、flags@14、animation@16、opaque@18。本批全流恰一条正HP与一条恢复数字，没有S45144或第二条+8577；**S219只作呈现，不再加一次HP**。66331+8577=74908与真实退出HP完全相符，琴端没有这条受益者恢复包也不再成为误拒条件。

原 `SourceQualified=false`保持不变：S219刻意source0，没有skill、治疗者或实例GUID；S53742也是匿名属性变化。实际合法输入、准确受益者HP/恢复数字、安静窗口共同验明这次正恢复，不能将wire改写成来源明确的S8941或反推未夹限51703强度。HP已达当时Max，8577是实际恢复，不是名义治疗量。附加文本/UI名称及真实GUI外观不在本次原帧验收范围。

## 来源结束：原Map正常退休，不是offline expiry

51370没有持久来源行：第一次Confirmed后及后续共26份保存读取的Effects均为空，`PersistedFiniteSource=false`、`SourceExpiryObservedUtc=0`。源正式Add至剑盾开始正常Close仅约7.764秒，早于260t期限，原帧没有51370 Remove，不能补造自然移除。

实际路径为 `nonpersistent-source/ended-by-confirmed-original-map-retirement`。剑盾第一代Confirmed后琴也正常释放，`FirstClosedAt751743288697`（约07:20:56.426），原owner确认UTC1792279256425；该非持久来源随原Map incarnation退休结束。入口继续等原生广告期限加500ms的边界At751887610481（约07:21:10.858），再以1792279271320的空来源读取确认不属于后代；第二代剑盾首包At751939839886又晚于该边界5222.9405ms。

等待旧广告期限margin只是保守隔离时间，不能转称“源被持久保存并在离线时自然到期”。同样没有原生Remove就不声称测得精确自然TTL退出包；本次验收的是原代合法保存、非持久源正常退休以及新代首包/最终权威HP一致。

## Quiet、固定双Map与四次Confirmed

两代全部原帧中本人负key0=0、S45144=0、真实Dead1=0，原UnexpectedIncoming=[]；唯一HP变化就是+8577。没有生成/交战测试Boss，没有GM heal/hp/god或直接写数据库制造缺血/高HP。冻结入口的GM team只建立服务端队伍，实际移动仍走原生Move；正常Archive保存是验收对象，不能把“审计不访问PG”或“探针不直接改PG”误说成整个流程没有业务持久化。

固定Map stdout原路径为 `work/logs/20261017/services/map/29779e2c493b4923bf9ddd559bda6190/stdout.log`，只读取 `[2310,10434)`，8124字节，与保存原件逐字节相等；同目录stderr `[0,0)`、0字节，亦相等。两人scope2962/2963故障为0，没有observer/nativecollision及本队clock fault。

必须保留scope外三条真实clock fault：07:20:37原stdout行48–50、绝对字节 `[5829,6302)`、`[6302,6775)`、`[6775,7248)`，actorC000030A/B/C（3221226250/251/252），均为112837→45926 `linked-skill-kind6-unqualified`。它们是原场景NPC，不属于本批两人或宠物；不据此否定本批HP链，也绝不写成全Map无fault。后续Boss追加日志未纳入本审计。

| 实际正常释放 | OwnerEpoch | AssetVersion | 最后本人HP/Max |
| --- | ---: | ---: | ---: |
| 第一代剑盾2962 | 32 | 300 | 74908 / 74908 |
| 第一代琴2963 | 32 | 248 | 51690 / 51690 |
| 第二代剑盾2962 | 33 | 302 | 66331 / 66331 |
| 第二代琴2963 | 33 | 250 | 51690 / 51690 |

四条原件均HasActualConfirmedReceipt=true、OwnerPresent=false、LeaseUntilUtcMs=0，epoch分别严格等于本次入场前+1，后代亦严格延续前代。冻结入口Close执行正常连接关闭→WaitReleased→同代检查，不清owner或伪造回执。原release Confirmed/RoadMatched/InventoryMatched=true、Error/Cleanup=null；独立比较sources.OriginalInventory与release.Inventory整个对象相等，两个角色原Road数组也分别相同。

本报告确认C15这一次真实高HP分支已闭合，并保留C14两端无S219失败；没有替其它入场状态、伤害场景、离线持久Buff期限、反射机制、Boss胜利或全职业/全源神宣布验收。
