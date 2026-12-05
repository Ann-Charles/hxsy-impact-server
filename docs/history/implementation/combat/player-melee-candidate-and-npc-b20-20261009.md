# B20 玩家普通裁定、生成职责与实机交互记录

> 2026-10-09 文档校正：B20运行副本仍为B19的描述是本批交接，后续[B23请求链](four-request-chain-b23-20261009.md)、[B21生成器](../scene/scene-generator-business-adaptation-b21-20261009.md)及[B29商店](../items/npc-potion-costume-purchase-b29-20261009.md)另有更新。PID40332及391/574统计不能说明当前进程或演员数量。

本批增加独立的玩家→普通生物伤害裁定模块，供后续玩家伤害形成被动威胁使用。
生成数量、限时NPC和ShopWnd的新证据分别归档；当前玩家请求仍不执行伤害。
用户已经进入现有B19运行副本，本批构建和测试使用独立目录，未重启该服务。

## 样本与资料身份

- 当前Impact `game.bin`，base `0x140000000`，SHA-256
  `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- 当前资源索引SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- V15 ZoneServer，base `0x400000`，SHA-256
  `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`；
  参考包SHA-256 `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
- 唯一规范资料库 `work/runtime/sqlite/impact_client_18_0_1_58.db`，SHA-256
  `41ba1538a37999c8bde9571279b287083c1de7e41d459f8380a41eb80e73c0e6`。

当前与V15研究分别先检查13336/13338，再核实际模块、base和完整输入哈希。
新查询保留原source/client_key与字典状态；没有新增运行资料副本或写回资料库。
B20生成调查时MissionServer尚在解析，未把Zone转发当条件执行。
收尾时用户提供独立端点13339，fresh MCP已核模块MissionServer、base`0x400000`及完整SHA-256
`b0b92656a1089390b16cdf9e8019b8ee84100ff9ec47b6044cb392804d211a4b`，与本地V15原二进制一致。
身份原件在`work/exports/v15-server_ff7e039fe330/mission-session-b21-20261009/identity.json`；
后续B21实际条件与数量消费者研究已开始，本报告不预先宣称它们完成。

## 玩家裁定的具体实现

`Domain/CandidatePlayerMeleeDamage.cs`复用[B19完整旧端证据](../../research/v15/v15-player-ordinary-attack-reconstruction-b19-20261009.md)：
`9C6390→985B80/985330→9899D0→97FC40`。这里只复用V15算法，未复制旧协议ID、
对象布局、结果位或旧资料读取。随机数由服务端注入，模块不修改共享场景或SQLite。

| 输入／阶段 | 本批行为 | 与怪物攻击的区别 |
| --- | --- | --- |
| 最终输入资格 | 显式普通玩家→普通生物、正常无保护／觉醒、空已知战斗和武器效果、已知EQWave0 | 不由低等级或UI缓存存在自动推出空效果 |
| 等级分母 | 双方实际Level取最小，float32 `(L*L+30)/20`，上限280；限定1..100 | 怪物→玩家原模块按各自Level分母 |
| 命中 | 最终HitRate可为−50..75，显式signed16扩展，lroundf后低16位有符号比较 | 玩家使用严格`>`，相等miss |
| 暴击 | 分母使用上述最小等级；阈值0..10000，signed16严格`>` | 玩家阈值0不能胜过roll0 |
| 防御 | 75%第一层及P834/P835溢出；空效果资格排除第二层修正 | 原等级分母必须保留玩家→生物分支 |
| 物理等级差 | source实际Level−target ValidLevel，乘0.25并夹−10..10 | 不沿用怪物0.5、−40..−1分支 |
| float32物理阶段 | `B=(100*FinalMeleeDamage)/100`；`factor=(100-R)+(offset+offset)`；`factor*B*100/10000`逐步计算后lroundf | 没有怪物25%下限，不用double合并运算 |
| 极低伤害 | 成功命中且物理结果≤4才抽Random(4)+1 | miss不抽低伤害或暴击随机数 |
| 暴击伤害 | 显式最终整数百分比夹100..300，signed64乘damage，转float32、除100、lroundf | 当前float爆伤缓存尚无自动取整桥接 |

V15参数P12=100、P834=5、P835=3.5、P915=100作为明确候选策略集中保存。
当前规范库没有P12；同名参数值相同也不证明当前算法相同。
未知分支、非零Wave、不支持等级、非法属性与非有限参数在消费随机数前拒绝。
随机源必须满足exclusive bound；native低word阈值窄化保留，未改成饱和或unsigned比较。

`FinalMeleeDamage`要求已资格的实际主武器结果；不在两份当前面板伤害中任选一个。
当前目标Dodge、主武器选择／EQ贡献／动作、攻速／飞行和耐久仍缺完整适配。
普通请求的0.8冷却先于后续范围拒绝、miss也可能消耗耐久，是独立资源和时间职责；
本纯函数没有实现这些副作用。因此C31053仍拒绝，不能把单元裁定通过当作玩家实机伤害已完成。

## 生成数量和限时实体

[V15生成职责研究](../../research/v15/v15-spawn-population-reconstruction-b20-20261009.md)确认本次新入口
`InitMonster@608030`只是加载定义／索引，未给出普通生成补满、死亡起算或零间隔排期。
当前391个基础布置的候选容量574分为物件38/138、NPC300/310、普通怪53/126。
普通怪36处多数量；31条普通怪定义的重生原值为0，不能直接定义为立即重生或永久不补。

[当前字段复核](../../research/impact/impact-spawn-fields-b20-20261009.md)补闭合原col14→WORD+56的
NPC地图列表非零门控。它不是全部actor的生成器启停消费者；怪物列表没有同一门控。
原col13→DWORD+52为寿命候选，原col18→DWORD+64独立且未命名，不互相替代。
14条正寿命全部原col14=0，关联3个原生type3 NPC定义。
现有type5死亡清理资格不覆盖它们；未来显式启用还需要独立的限时NPC能力和注销流程。
现有391生成／68暂缓、静态移动资格和任务活动初始阶段本批保持。

## 本次实机链路与ShopWnd

[交互消费研究](../quests/npc-interaction-boundary-b20-20261009.md)记录真正ShopWnd安装和handler，
不以InventoryWnd名字代替商店消费者。当前商店和NPC定义仍从同一规范库读取。
ShopWnd的UI203原word已闭合为有条件的signed16展示价附加百分比：仅item native+484==5时，
将`trunc(basePrice * signed16(value) * double0.01)`加到基础展示价。
现有值0表示这项增量0，商品价格不会因此全部归零；该分支不充当全部价类或购买扣款公式。
协议、codec注释与当前S65429语义注解据此更新，线格式和发送值未改。

用户于本次登录后，现有PID40332日志记录08:37:34 C27827目标actor `0xC00000EF`，
Biology原ID10836、问候6939、1个无条件选项；08:37:36 C58997选择索引0，
服务端发送store151、item_shop开窗回复，随后收到C12176关闭请求。
只保存上述窄窗口，不复制账号／票据日志。它证明真实客户端请求到达及服务处理，
不单独证明商店商品／价格／界面显示正确；购买仍拒绝。

## 验证与待完成项

新增回归检查严格命中／暴击相等边界、min等级、不同ValidLevel、玩家独立物理分支、
防御溢出而无25%下限、低伤害随机顺序、wide critical product和signed16阈值。
独立复核补充固定float32回归：Level3、伤害54308、目标防御1得到54029；
错误合并乘除得到54030。该例及物理4的floor边界已加入最终源码。
未知资格及非法输入不得消耗随机状态。初次`server:test`退出0，76个注册组全部通过；
额外canonical PASS行属于组内诊断，不重复计作测试组。
最终`uv run --frozen task check`退出0，76个注册组全部通过，canonical未SKIP；
日志为`work/logs/20261009/player-melee-b20-check-final.log`。固定54029及物理4边界在该次检查中执行。
既有源码／测试只有Program注册项和NPC codec注释两处变化，新增纯裁定与其回归两个文件；
生成、AI和现有NPC业务行为源码保持。独立复核确认V15 float32／随机顺序及当前数量口径。

最终统一检查和逐文件哈希以
`work/exports/18.0.1.58_21b311448cd9/player-melee-and-npc-b20-20261009/batch-final-validation.json`
为准。当前运行副本仍是B19 PID40332/DLL SHA-256
`065294f89999a00a72555b34ded5a5d95afd813ed13b670ed1fc8278992a5271`；本批源码未部署进用户测试会话。
RMI对照更新为comparison-v11，仅补当前S65429条件价格字段；
1212/1140、12业务确认/46业务候选/768序列候选/37未映射、107注解保持，v10原件不覆盖。
任务活动启停／数量补刷、完整普通战斗和原生界面验收仍未完成，持续目标保持active。
