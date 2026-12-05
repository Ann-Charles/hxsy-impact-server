# 快鞭乱舞与我流的连续动作差异

2026-10-17。用户在本聊天确认御神鞭快鞭乱舞能持续释放、动作无卡顿，要求对照我流。该反馈作为本次测试角色的画面证据，不扩为全部体型、结束/中断或其它保持技能验收。本轮核对当前源码、规范库及已有当前Impact原生记录；未修改技能逻辑、客户端文件或运行服，没有编译、测试、部署，没有新增IDA或V15研究。

## 当前样本与查询

规范库为`work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db`，dataset `18.0.1.58_21b311448cd9_idx_f6ca849d0efe_20261017`。

- game.bin SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- packageindex SHA-256：`f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。
- C_Spell.ini V.16/87/18135行，SHA-256：`23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`。
- Motion.ini SHA-256：`48de5bfde506e2d8e71bad588ac36e6fbd9f8218ffb5c96cf437ad778ea8fd2f`。

本轮SQLite MCP未提供，按项目允许的只读CLI通道使用`mode=ro`及`query_only`；先检查表结构、dataset、source_tables/source_layouts/field_dictionary/source_payloads，再按client_key读取。完整查询及原值保存于`work/exports/whip-tachi-continuity-comparison-20261017/current-data.json`，不是新增运行资料来源。一次无界分组查询因SQLite临时文件打开失败而中止，不计为阴性结果；后续设置连接级temp_store=MEMORY后按模型/动作限定读取成功。字段字典文本与name_raw存在编码显示异常，未据此修改库；引用原ID、ASCII列名与数值，名称沿用用户及当前模块记录。

## 数据差异

| 项目 | 快鞭乱舞52555 / 52989 | 我流52409 |
| --- | --- | --- |
| 原31 | 68719476736（bit36）/ 206158430240（bit5/36/37） | 3298534883328（bit40/41），无bit36 |
| 执行动作 | 2190 / shoot180，四体型KFM均有对应KF登记 | 2160 / shoot150，四体型KFM均有对应KF登记 |
| Motion end | g/l约1.133333秒；b/s约1.2秒 | g约0.566711秒；b/l/s约0.566650秒 |
| 原35形态要求 | 0 | 4，斩击魂资格 |
| 原80控制参数 | 50，现有有界保持候选映射为5秒 | 空，当前采用形态保持而非该固定时限 |
| 原39/41 | shape16、程度空 | shape1、程度13 |
| 原44/45保持动作字段 | 均空 | 均空 |

C表只确认当前原值与客户端资料布局，不冒充当前S端静态定义。原80的5秒业务映射复用当前说明与现有候选，不声称完整官服服务端算法。Motion end是动作时间线边界，不单凭时长解释是否循环。

## 实现中直接影响连续性的差异

1. `ClientPlayerSkillTimingCatalog`将bit36及合格控制参数接入有界保持，产生KeepingMaximumDuration；我流仍按bit41与形态资格产生formKeeping，没有该上限。
2. `PlayerSkillExecutionAdapter`按有界、无准备、target4/shape16/空程度形成公共KeepingArea，快鞭匹配、我流不匹配。KeepingArea同时承担当前范围选择与保留原生循环策略，不能把名字误认为所有持续动作的完整分类。
3. `SharedScenePlayerSkillKeeping.TryAdvancePlayerSkillKeeping`对KeepingArea维持StartPublished=true，续轮只推进伤害/效果时间线；我流该值为false，下一轮再次发布Started。
4. `TargetedSkillEventPackets.Started`另有KeepingArea且cycle>0直接返回空包保护。快鞭只首轮发S40994/S16863，后续不重启；我流续轮仍发显式2160的S16863。现代Map对重复按键也有区别：只有retainsNativeLoop时不再回发S40994；当前这个返回值由KeepingArea决定，因此我流重复保持输入仍有InstantStart通知。
5. 既有当前Impact[保持起手证据](whip-keeping-area-correction-20261017.md)确认`1404D8380`读取bit36，设置actor+228/229，并由`1404E2C20`选择播放参数1/2。它与[我流退出链](tachi-keeping-exit-chain-20261013.md)所见完整起手清上下文、有限动作结束撤销登记相互对应。此为当前样本的历史取证复用，本轮未连接IDA再读。

所以当前快鞭的连续性来自已匹配的客户端保持动作路径与服务端不重复起手的组合；我流仍使用逐轮完整起手的候选实现。用户本次快鞭无卡顿反馈支持前者在该角色上有效，但未直接观测两者当前运行中的controller/sequence，也不能单凭此把我流停顿全部归因于某一bit或某一帧。

## 结论与剩余边界

第31列在原生表现上存在已知差异，不能再把它整体排除；它也不是服务端把整列发过去的参数。首轮通知让客户端按技能ID读取本地定义，服务端选择持续、再次起手与结束的流程。

不能仅给我流伪加bit36、套用快鞭的5秒上限或直接设置KeepingArea。这会混入不属于我流的形态、范围与目标规则。也不能假定删除我流后续S16863就自动持续：它尚未建立已确认的同一原生保持路径，历史仅一次动作的失败仍保留。

后续针对我流应独立区分持续伤害、动作续接和目标/形态资格，验证它正确的原生续播或连续登记方式。本轮只完成对照与反馈登记，未修复我流，未扩大快鞭终态或其它体型的验收范围。
