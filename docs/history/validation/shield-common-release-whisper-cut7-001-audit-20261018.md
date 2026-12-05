# CUT7 剑盾已提交结果发布故障及原根恢复独立审计

2026-10-18，仅只读核对现有故障／恢复原件、实际五服务日志及公共源码。恢复执行者为root；审计者未执行真实账号、数据库写操作、启停／强杀或源码／测试修改。正常恢复实际成功；原codec故障与未送达的展示不能因此改写为成功。

## 原故障与两个不同层次的root

剑盾2962／账号5530的Road4重置已进入真实Game／Map共同操作，Map已安装并确认共同完成，但 `ReleaseActionAsync→ZoneSceneRuntime.EnqueueCommittedResultAsync→PlayerSkillLevelPackets.Values` 在准备原生技能级结果组时抛 `InvalidDataException`。原故障保持在CUT7 Map stderr10及其后重复堆栈，没有伪造拒绝／Abort，也没有将尚未保存的共同结果说成Archive Committed。

必须区分：

| 标识 | 原件含义 |
| --- | --- |
| **`fd61c413157e4c13aaf8e36cfdb834f1`** | 实际共同业务 `OperationId`。Map stderr10为 `Map common release retained: character=2962; root=...; kind=GameBusiness`；恢复后的Game stdout151也是同一个root。 |
| **`e97bb6711661433c991f78f70140254e`** | Map stderr1055的一次 **CommonRelease RPC request root**，不是新的共同业务OperationId。前后还有其它重试请求GUID。 |

probe原`setup.json.OriginalCommonRoot`保存的是第二个值，其原字段名不准确；原件保留不改写，本审计明确纠正。多个RPC请求GUID不能解释为多次重置、多个业务决策或重抽结果；当前适配器按原completion／releaseHash及原共同业务身份重试。

执行本恢复的测试源码SHA为 **`40DB1AD8133564E8A555A97AFBD9261D89C0181529D8F96B9362FE9230968C44`**。root随后仅纠正当前source setup标签：`OriginalCommonRoot=fd61c413...`，另列`OriginalReleaseRpcRequest=e97bb671...`，修正后的source SHA为`54C0FC4CF8ACB7CD08AAAAE02B4112087E14E2DCC79449353B16451722D7B02D`。这是后续源码标签修正，不是本次旧执行输出；原setup SHA仍为下表26F012...，没有回写原JSON，也没有把标签修正声称为重新执行或新的恢复证明。

故障只读快照 `work/tmp/ten-profession-cut7-skill-level-fault-{fleet,owners}.json`：2962仍epoch13／v179、owner存在、Archive saved／confirmed sequence均0、当前epoch未Confirmed。Game／Map／Gateway均Degraded，未决分别1／3／1；但三者AdmitsNewWork=true，Archive／Login仍Ready。角色原client已关闭，正常退出等待释放失败，不能清owner或先丢弃旧Game／Map的唯一内存结果。

## 为何现有普通恢复入口不能先替换进程

`CommonOperationCoordinator`、`CommonParticipantJournal`、Map `ActionEntry` 和Game `CommonPending`保留在原进程内。Manager的`recover-crashed all`只为**已停止的整fleet**写准确旧实例的crash-retired文件，源码明确不宣称丢失的volatile结果已保存；它不会导出／重建这笔普通共同结果，也不把新实例当作原actor／owner authority。

已有合法边界是：`ReleaseActionAsync`只有在准确Map输出仍`IsClosed=false`时才准备／发布原生结果。实际输出退休后可跳过死连接展示，继续原reservation `ConfirmCompletion`，然后由原Game释放共同资产／保存fence，沿正常Archive保存和owner释放完成。这不表示死socket收到了原生技能级结果。

普通EOF在`GameConnection.ReadTransportAsync`中只返回null；Gateway StopInput也只停止接收，因此仅FIN／管理drain不能保证Map已知输出关闭。既有正常私聊出口则不等待接收者BusinessTurn／Commands，也不重新调用坏技能级codec，可通过原准确binding、现有共同完成证明及prefix0的可靠writer，实际观察该已关闭传输。

## 本次最小真实操作

原件目录：`work/logs/20261018/shield-common-release-whisper-cut7-001/`；console：`work/tmp/shield-common-release-whisper-cut7-001-console.log`。只复用真实小竖琴2963／账号5531，从原epoch13／v193无owner正常进入epoch14。没有创建账号、夹具、广播、GM属性／HP／伤害或owner／回执写入；只向用户自有角色“组测剑盾”发送三条C52087私聊。

| 请求UTC | 实际输入 | sender原生S6340回声UTC |
| --- | --- | --- |
| `20:29:54.1229043Z` | 私聊channel1／组测剑盾／恢复链路诊断1 | `20:29:54.1727053Z` |
| `20:29:55.1924325Z` | 同一准确目标／诊断2 | `20:29:55.2233758Z` |
| `20:29:56.3295943Z` | 同一准确目标／诊断3 | `20:29:56.3679176Z` |

相邻输入间隔均大于1秒，最多3条。三份C52087原hex与完整frames独立解析的S6340姓名／文本一致；这些回声只证明发送角色自己的正常协议表现，**不证明2962收到了私聊，更不作为恢复成功依据**。

## 实际输出退休与原共同业务续完

以下日志来自原CUT7实例，前后PID与instance均未替换：

- Map8564／`48d77b33-ee71-400f-9782-a06a7a06d634` stdout **501**：`Map presentation retired: character=2962; reason=presentation-lost; groups=1; bytes=189; ageMs=11; prefix=23.`
- 同Map stderr **10**保留原业务root的发布失败；stderr **1055**保留上述具体RPC重试root及相同技能级堆栈。
- Game18184／`ca9a15b6-b385-4b8e-942f-068d236005fb` stdout **151**：同业务root `fd61c413...`、kindGameBusiness、totalMs457307.3、release=457131.7；plan／prepare／apply／finalize／confirm各阶段保留原计时。

Game日志的`release=`阶段在 `GameMapBridge` 共同操作流程中必须经过原Map `CommonRelease`成功返回、原Game `ReleaseCommonMutation`和结果投影记忆后才调用`Mark("release")`。因此这里不是仅凭finally打印慢日志推断成功，而是原共同业务确已越过原阻塞点。Map适配器保留相同完成证明／释放hash，已经Finalized的动作不重新安装；没有把原Commit改成Abort或重发重置。

输出退休行没有UTC／原始exception／socket errno／聊天MessageId。Gateway stderr另有 `Gateway connection12 stopped(IOException)`，但未单独提供该行到2962 binding的完整映射。故可确认的是“**准确2962的真实公共输出链已退休，原共同业务随后继续完成**”；结合输入与当前公共writer路径，这是本次恢复链的实际证据。不能指定三条私聊中哪一条导致某次精确底层TCP write失败，不能声称任何死socket帧已成功送达，也不从bytes189反推消息数量。Map stdout501自身没有精确时间；只保留其行序及邻近sender入场／Game完成日志窗口，不编造时间戳。

## Archive自然释放与同代服务证明

probe先只读确认原2962 epoch13 owner仍存在；随后`target-observation.json`实际记录：同epoch13、**v211／owner=false／lease0**。`NaturalOwnerReleaseAndCurrentConfirmed=true`不是只检查owner字段：既有`HasConfirmedArchiveRelease`还要求对应真实账号／角色、当前owner epoch的`cold/ReleaseOwner`持久回执有`confirmed_utc_ms`且result状态Confirmed。没有另开数据库探针，也没有手写owner或伪回执。

sender2963正常Close并沿`WaitReleased`完成：**epoch14／v195／owner=false／lease0／Confirmed**。双方账号、库存与进度保留。v179→v211本身不能用于倒推这笔重置的金币或节点数值；这里只确认原共同结果得到释放并正常归档，具体业务数值另由root的道路记录与最小资料复核承担。

`work/tmp/shield-common-release-whisper-cut7-001-post-{fleet,dependency-hashes,ports}.json`及`...-post-verify.log`实际确认：同五实例Ready／认证、**47项依赖全部Match**、6545–6548四端口正常、Unresolved均0。Game／Map／Gateway分别仍为18184／8564／11960，证明没有先停止旧进程再用新实例冒充原根完成。此后可以进入root安排的正常更新，不能将本次旧版恢复说成技能级codec已经在运行中修好；root准备的真正codec修复及其必要复现另记。

## 保留原件与哈希

| 证据 | SHA-256 |
| --- | --- |
| frames.json | `EE704DD5B885A9942587E13934F2D661B0B2734E171BAD402A072031DC09EC78` |
| inputs.json | `DEB9BA734F59BEAB2A9BE4388D3F108A4244F0BCFC02BA4AED4B25254B68931B` |
| native-whisper-echoes.json | `8C9727A5F40C9DC20B2F962C620ACFF3DBB43B8C7D28D9A3DF66314D2054E12F` |
| target-observation.json | `9B399D4208317A52443F75972558FEEBC6A5B6715A7889A8DBC71367B87B8DD7` |
| release-sender.json | `AD352AFEE82013F58C4ACA75D1BB160721523413D3817A872D7E9409D0484AEC` |
| complete.json | `EE4DD1C3673770C302BD058504210194D24809ADFFC25CDA77FEE87AE561690E` |
| admission.json | `016583E395FECB6387A549E5B942D0B86ED3627CEF42BAB236D9B73073807D3A` |
| setup.json（含上文已纠正含义的原root字段） | `26F01232C3F152A1298BCFDEADD50EC8CEE70410FAE94DB20F230EE405D34845` |
| 原故障fault-fleet.json | `788069649AD3586F4CCD878CA536F0CDFC074E106F17F6BFF329614CC71B022C` |
| 原故障fault-owners.json | `3A2B5655D55216053A4C5A61C35F3E3952B90EEC028A4EAC1A4A4527F634DF66` |
| 恢复后post-fleet.json | `7EFEA1C05455FB1450BE9F9DAFFFFFC8D6FFFBF5E7A89A3773AECE5416D290DB` |
| post-dependency-hashes.json | `24E403EE3C3CE866352D528679C24951101C0CE20E0176DA1CE602AB2370A034` |
| post-ports.json | `393A0F4BC616A90AEF2AFACB66214485190B8DF3393020FA618DDA36FD69EDED` |
| post-verify.log | `D066809788071CC9EC1FF9DACE638A36FBA3A33AFF398D60234556A2BFEAA947` |

服务日志仍是持续增长文件；本次只读捕获前缀长度／SHA，而不冒称未来整个文件不变：Map stdout84789字节／`C54D091707518D21571E5F2BCE79CD90129F133A0C16BF4F25E7F810BF492B44`；Map stderr4252550字节／`72FFC8A41AA8DB00A9C233ABC09F7481AEF0E8EF2E1A4C148F7C36C039667498`；Game stdout12544字节／`EACC850F015D09F68A7C8E61D41D1A92EC1F27A9360CB182159778AD0E808AE2`。精确路径／选定行／其它日志前缀信息保留在辅助只读审计 `work/tmp/audit-shield-common-release-whisper-cut7.py` 与 `work/tmp/shield-common-release-whisper-cut7-readonly-audit.txt`。原始失败、所有JSON与实际运行构建保持追溯。
