# selector28控制器与实际子键输入分层（084后续驱动，2026-10-19）

现有Impact同哈希客户端MCP原件足以确认正常UI输入路径先选择实际子键再派发；本轮没有重复连接IDA。当前typed selector28控制器不能作为普通有动作技能直接遍历。已修驱动分类，尚未构建或复跑，084/085原结果保持。

## 真实失败和已成立的不同输入

084 `work/logs/20261019/remaining-string-all-left-084/input-2977-52918-5.json`把52918规划为ordinary/InputSupported=true，并实际发送C59811 `A3E9B6CE570300C00000`；服务端invalid-current-skill-action拒绝，Action0/Result0/HP0。这是实际发错当前控制输入层的保留原件，不能删除失败或改称52918已施放。

059 `work/logs/20261019/remaining-string-resource-111-left-059/resource-input-2977-004-52919.json`实际Parent=52918、ParentRegisteredValue=88，按真实音符111借准确controller资格，发送52919的C59811 `A3E9B7CE580300C00000`，Accepted/Action1、两段各50958、HP−101916。该批证明所用子键的真实接纳/伤害/HP与消费证据，不能扩大为52920/52921或图形UI全面验收；同号C_Enchant52919不能与C_Spell子键合并。

## 当前二进制证据，没有以“无action”替代协议追踪

当前game.bin SHA `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`、base `0x140000000`。复用`work/exports/skill-field-followup-20261013/identity-restored.json`与`consumers-job.json`的完整身份断言；`function-1403db050.json`的structuredContent.stdout保留完整858行，不能只使用另外截断到500行的1403DB050.txt当完整证明。原件采集时静态索引仍为旧0431；本次只复用**相同二进制通用消费者**，资料行另从现规范f6ca核准，不把旧表原值混入当前行。

`0x1403DB050`在本次普通输入取得原Spell后读selector+376==28：

- mask0x8000分支（VA1403DB6FF起）要求本人三token，从key0完整有序候选取Spell，逐一读取候选key0/1/2与三token原顺序比较；匹配后在1403DB7C7/7CA把后续技能ID替换成该候选原ID。
- 随后的普通输入/目标派发仍使用这个替换后的ID，最后在1403DC0D0调用`(qword_141749DB8+24).virtual104`。已有普通目标链确认其后是140454DB0→action-manager.virtual232→1404783C0→1404EBA60→14052F2F0/当前请求序列化，见[原普通目标输入证据](../history/implementation/combat/ordinary-skill-target-distance-20261009.md)。所以这是执行路径的选择，不只是颜色UI。
- 同函数mask0x4000分支按key0 marker列表、key1容量和key2候选的实际要求/CD选实际子ID。`0x140A6D350`另用相同候选/三token映射GuitarBlue/Red/Purple显示（完整原件`work/exports/starball-implementation-20261013/consumera6d350.json`），该函数本身只是UI消费者，未单独拿它证明网络请求。

可确认的是此正常UI路径先替换为实际子技能再交公共施法链；不能据此宣称客户端一切脚本/异常/其它入口永远不发送父ID。52918当前无action只是与该结构一致的静态事实，不是本结论的唯一依据。

## 现规范完整typed family

本轮对规范f6ca库先沿用schema/source/layout、再核原32及80..83字段字典，按原client_key查询。Game同上，Index为`f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`；C_Spell87列SHA `23c80d095fb7ec4ae4a9c8eb477ff4ae9ea261b731920099ecda6bb3e2db66b6`。当前全库selector28有7行：6条魔枪paired-marker控制器及1条撼魂弦ordered-note控制器；原件与完整身份/字典/证据SHA保存在`work/tmp/remaining-controller-084-current-family.json`。数量是覆盖事实，不作为白名单。

撼魂弦52918当前kind2/target4/shape0、无action/根，唯一key0为52919/52920/52921；三个子均selector27，key0..2分别111/333/222，有各自真实action、目标模式及完整根120150/151/152。驱动通过现有`ClientResonanceStringCatalog.ReleaseChoices`核全部有序候选/三音符，魔枪通过现有`ClientLanceChargeCatalog.ReleaseChoices`核完整marker、容量、每个候选组合。只识别完整typed family，未知selector28形状/其它职业/根或追加根仍记UnsupportedInput，不按52918单ID跳过。

## 驱动改动和准确统计

仅修改`FiveServiceLiveProtocolTests.RemainingInputs.cs`与`SixProfessionBatch.cs`的计划/最终统计区；没有改生产server、资源状态、registration、请求/结果编码、业务PG或现行资源释放入口。

计划新增`ChoiceControllerFamily`、`ControllerChoices`、`ChoiceControllerOnly`。完整当前控制器的InputKind=`current-choice-controller`、Status=`ChoiceControllerUseActualChild`、InputSupported=false；保存原生登记原值和全部候选，不在直接ordinary循环发送。控制器资格必须是87列当前kind2/18、target4/shape0、无action/根/追加根，加相应公共Catalog完整选择族；“selector28”或“没有动作”本身都不够。

SixBatch计划矩阵单列控制器，Unsupported和UnsubmittedRequested只排除完整已识别的该类；DirectInputRequested明确直接输入分母。RequestedCoverageComplete仅按其它真实请求receipt计，控制器独占请求集合不会被空集合All算作通过；控制器不写receipt、sent、accepted或伤害。原始Requested与实际登记仍保留，资源序列、linked观察和GUI边界独立，不能把这次统计修正当作未运行子技能成功。

已有资源probe对真实正登记controller与三音符进行实时资格，发送准确子键并保留Parent；已有Boss选择也从当前正controller派生候选并复查资源，本次不重复另一套自动发子逻辑。全普通技能遍历缺乏指定音符准备时将控制器列为已识别而非直接技能失败，52920/52921等未实际释放仍待资源批验证；不能为填覆盖强加音符、登记或换成任意子键。

## 检查与后续验收

源码清单`work/tmp/remaining-controller-084-driver-files.json`与冻结hash`work/tmp/remaining-controller-084-driver-stable.json`。本次只读旧MCP/保存native原件、规范SQLite和源码，做定向diff/文档轻检；没有新MCP、构建、测试、native会话、PG、启停或部署。085运行中的旧harness不含本次改动，后续新harness需在matrix确认52918被准确分类且没有新增父请求；逐个实际子键的音符、请求、来源结果、HP、消费与Confirmed仍按各自原件验收，不回填084/085。
