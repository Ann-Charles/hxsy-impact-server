# V15实体更新事件容器与实时调度还原（B05）

日期：2026-10-08。范围：角色/普通生物的UpdateEvent登记、取消及框架实际执行循环。
本批只研究与记录，不修改源码、SQLite或IDA数据库；研究完成不代表当前Impact已接入。

## 样本、来源与验证

- 参考包SHA-256：`ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
- 模块：ELF64 x64 `ZoneServer`；完整SHA-256：
  `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`；imagebase `0x400000`。
- 每个分配的查询窗口先执行`uv run --frozen task ida:check -- --port 13338`；
  首批同一显式MCP端点的`input-identity.json`核对模块、完整哈希与基址。
- 原始输出：`work/exports/v15-server_ff7e039fe330/reconstruction/batch-05/event-scheduling/`。
  本文VA仅属于该样本，RVA=VA−`0x400000`，不用于当前Impact PE。
- 当前Impact客户端SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；
  资源索引SHA-256：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。

首先以SQLite只读模式查询当前规范库`work/runtime/sqlite/impact_client_18_0_1_58.db`的
`source_tables`、布局和字段字典；元数据保存为`current-source-metadata.json`。

| 当前来源 | 版本 / 列数 / 记录数 | 来源SHA-256 |
| --- | --- | --- |
| `C_Enchant.ini` | V.3 / 63 / 68,061 | `a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4` |
| `C_Parameter.ini` | V.1 / 3 / 976 | `d9dbcb6ee6a39fc888d191c113b9da02a8942288fa6af455abf2ef84ef8fd831` |
| `C_Spell.ini` | V.16 / 87 / 18,135 | `aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04` |

这些来源提供当前技能/效果/参数定义，不证明旧端事件类型编号、虚槽、容器偏移或时间规则与Impact相同。
本批没有将旧端selector或公式槽填入当前字段，没有建立并行运行资料。

## 已确认：实体持有引用，框架队列负责执行

角色添加事件`CCharacter::AddUpdateEvent@0x9D6430 / RVA0x5D6430`：

1. 空指针直接返回；经事件虚槽`+0x50`读取`IsA()`类型。
2. `ushort(type−1)<=24`时，选择角色`+0x10`指向的指针数组中`type−1`槽。
   已有旧事件先写`old+0x22=0`，`ReleaseRef(old)`，清槽；需要时输出重复登记日志。
3. 将新事件保存到槽，并`AddRef(new)`。其他类型通过角色`+0x28`的AutoPtr列表追加，
   临时AutoPtr增加/释放引用，列表保留自身引用。
4. 两条非空添加路径最后都在`0x9D650A`调用`CSJFramework::PushRealTimeEvent`。

这证明实体容器与框架队列是两层职责；不能把角色Get/Remove当成调度循环。
添加方法的类型范围判断使用16位比较；下列伪代码仅表达正常类型1..25，未扩展异常枚举行为。
Add本身没有把新事件active设为1；前批已读的`CUpdateEvent`构造器负责初始active=1。
因此不能据“再次Add”推定取消过的同一事件对象会自动重新激活。

```text
AddUpdateEvent(event):
    if event is null: return
    kind = event.IsA()
    if normal kind in [1, 25]:
        if slot[kind] exists:
            slot[kind].active = false
            release entity reference
            slot[kind] = null
        slot[kind] = event
        retain entity reference
    else:
        list.append(retained event)
    Framework.PushRealTimeEvent(event)
```

`GetUpdateEvent@0x9C4FF0 / RVA0x5C4FF0`使用32位无符号`type−1<=24`判断快槽；
其他类型从列表头顺序调用`IsA()`，返回第一个同类型对象，未查`active`。
快槽也直接返回指针，未查`active`或deadline。

## 已确认：取消包含按类型与按指针两种路径

`RemoveUpdateEvent(enum)@0x9D9380 / RVA0x5D9380`：

- 普通快槽：有对象时先清`active(+0x22)`、释放实体引用，再清槽。
- 类型2特殊分支：先释放槽引用/清槽，然后将该旧对象`+0x28`的qword清零、`active`清零；
  最后清角色`+0x35A`的word。本批保留偏移名，没有恢复类型2及这两个额外字段的业务语义。
- 其他类型：遍历列表，所有匹配类型写`active=0`；将不匹配者保留到临时列表，交换列表，
  清旧列表释放引用。取消的是所有匹配类型，不只第一个。

`RemoveUpdateEvent(ptr)@0x9D6580 / RVA0x5D6580`先读输入对象的类型：
快槽分支按类型取消槽中现有对象，并未比较槽中指针是否等于输入对象；类型2沿上述特殊路径。
列表分支按输入AutoPtr值执行`list.remove`，再将输入对象`active`清零。
不能把该重载统一描述为“只取消指定对象身份”。

以上函数未直接操作框架实时队列。`CUpdateEvent::IsValid@0x644310 / RVA0x244310`
实际是`movzx eax,byte ptr[event+0x22]`，使实体取消结果能由框架执行消费者读取。
本批确认的虚表来自手里剑恢复事件，地址点`0x1177BD0`：
`+0x20→IsValid@644310`、`+0x28→Execute@D0DC50`、`+0x48→Continue@644320`、`+0x50→IsA@D0DEB0`。
这是该样本实际虚槽证据，不是当前客户端接口。

## 已确认：普通生物容器使用另一组固定类型

`CBiology::AddUpdateEvent@0x93D5A0 / RVA0x53D5A0`实际先调用`IsA()`，
以16位`type−35<=1`选择类型35/36的两个快槽；其他类型添加到生物`+0x28`的AutoPtr列表。
快槽重复登记先输出AssertLog，随后将旧事件`active`清零、释放引用/清槽，再保存新事件并增加引用；
两条路径最后在`0x93D629`尾跳转到`CSJFramework::PushRealTimeEvent`。
该方法没有角色Add的入口空指针检查；本批不将两者统一为同一原生实现。

`CBiology::RemoveUpdateEvent(ptr)@0x93D410 / RVA0x53D410`：

- 空指针返回。
- 类型2只按日志开关输出`Monster [%d] has a ActionDelay Event`并返回；本函数没有取消该事件的写入。
  这证明此移除入口特殊处理该类型，尚不能据日志证明它在其他消费者中的完成/取消方式。
- 类型35/36按类型找槽，清槽内事件active、释放实体引用并清槽；同样不比较输入对象身份。
- 其他类型在列表查找输入指针，卸链并释放第一个匹配节点，再清输入事件active；
  即使没有找到节点，`0x93D484`仍会清输入事件active。

因此角色1..25与生物35/36的固定类型是V15容器优化，不能当成当前Impact通用事件枚举。

## 实时队列与执行循环

`CEventQueue::PushRealTime@0xD1F2E0 / RVA0x91F2E0`先`AddRef(event)`，
将裸指针加入vector并沿父节点上浮；比较对象`+0x10`秒，秒相等时比较`+0x18`微秒，
较早时间成为堆顶。`TopRealTime@0xD1F080 / RVA0x91F080`只返回非空堆第一个指针，不弹出。
Push没有在此方法中检查active或对象重复；没有看到等时序号作为比较键，不能承诺同deadline按登记顺序执行。

`CSJFramework::RunRealtime@0xD1E3B0 / RVA0x91E3B0`更新时间，复制Timer秒/微秒快照，
在`0xD1E52B`调用`CEventQueue::Dispatch`；之后清无效会话并进行网络EPoll。
所以RunRealtime自己没有遍历角色容器调用Execute。
真正Dispatch入口已离线从既有`batch-01/survey-full.json`确定为`0xD1F760 / RVA0x91F760`；
最后补读有限反编译前280行及汇编前320条。汇编总410条，尾部320..409未读；
下面将已闭合的到期扫描/续期回插与尾部释放缺口分别记录，不补推整个调度器生命周期。

### 已确认：到期判断含等号，使用传入快照

`0xD1F91D..D1F932`从堆顶取deadline与传入`CTime`比较：
秒不同时用signed `setle`；秒相同时在`0xD1FC00..D1FC0B`比较微秒并用signed `setle`。
因此是完整时间`deadline<=nowSnapshot`，等号会执行；不是`deadline<now`。
这里使用调用方传入的同一时间快照，没有在每次弹出事件时重新读墙钟。
晚到事件不会因deadline已经过去而被丢弃，但是否有效仍由虚拟`IsValid`决定。

### 已确认：先出堆，再调用Execute，续期暂存

1. `0xD1FA00..D1FA30`保存堆顶、调整堆并缩短vector；事件在Execute前已从当前堆弹出。
   弹出计数在`0xD1FA10`增加，先于有效性检查；不能把该计数当成有效Execute次数。
2. `0xD1FA38`调用虚槽`+0x20`的`IsValid()`；false不调用Execute，转入`queue+0x50`待处理链表。
3. 有效事件先保存原deadline秒/微秒；`0xD1FA67`调用虚槽`+0x28`的`Execute()`。
4. `0xD1FAEE`调用虚槽`+0x48`的`Continue()`。本批CUpdateEvent的IsValid和Continue均实际读取`active(+0x22)`；
   其他实时事件可覆盖这些虚方法，本批没有恢复全部子类。
5. Continue false同样转入`queue+0x50`的待处理链表；true先做deadline推进检查，
   然后保存到独立vector`queue+0x38..0x48`，在`0xD1FBCE`返回当前堆的到期扫描。
6. 堆为空或下一个事件未到期后，`0xD1F938`才遍历续期vector，将对象回插原堆；
   `0xD1F9BA..D1F9F4`实际按signed秒/微秒上浮，`0xD1FC64..D1FC79`随后进入待处理链表阶段。

**已读这一到期扫描对一个由Continue续期的对象至多调用一次Execute。**
即使其新deadline仍早于nowSnapshot，也不会在该扫描中立即重新弹出；续期对象尚在缓冲vector。
这与“Execute把deadline加上周期，所以调度器一定同轮补完所有欠下周期”的推断不同。
本批未读完整Dispatch尾段，严格保留结论为这一已闭合扫描，不据此保证
异常重复入队、Execute主动再次Push自身或其他特殊调用路径的整轮执行上限。
同一对象重复登记没有由已读Push方法去重，本批也没有证明所有调用者都不会重复Push。

```text
DispatchRealtimeScan(nowSnapshot):
    pendingReschedule = []
    while heap not empty and heap.peek.deadline <= nowSnapshot:
        event = heap.pop()        // 先出堆，队列引用仍保持
        poppedCount += 1
        if not event.IsValid():
            retiredList.append(event)
            continue
        oldDeadline = event.deadline
        event.Execute()
        if not event.Continue():
            retiredList.append(event)
            continue
        check whether event.deadline strictly advanced
        pendingReschedule.append(event)
    for event in pendingReschedule:
        heap.insert(event)        // 已读回插路径未再次AddRef
    pendingReschedule.clear logically by resetting vector end
    process retiredList          // 具体释放/延期消费者尾段未读
```

pending vector是原有队列持有引用的转移，不是通过公共Push再增加一个队列引用：
已读回插路径直接写vector/调整堆，未调用`Ref::AddRef`。
取消事件因此可以仍留在实时堆中，等该条目到期被弹出后由IsValid跳过Execute。
未恢复最终ReleaseRef/析构消费者，不能把“移出实体容器”概括为“立刻析构”。

### 已确认：不推进deadline会报警，500不是单轮执行配额

Continue true后，`0xD1FAFE..D1FB0D`及`0xD1FC38..D1FC3F`比较原时间与新时间：
原deadline大于等于新deadline都属于没有严格前进。
该分支dynamic_cast到CUpdateEvent并检查`IsA()`；类型1在`0xD1FB38`直接跳过告警，
其他更新事件或非CUpdateEvent实时事件输出`has not increase ReadyTime`警告。
本批未恢复类型1的具体业务消费者，保留编号及例外，不给它命名。

告警路径增加函数静态`NumberOfFailed`；`0xD1FB8E..D1FB9A`是signed `>500`分支到断言路径。
已推进时间路径在`0xD1FC18`把该静态计数清零；取消/Continue false/类型1例外没有经过此清零。
所以它不是每个对象自己的失败计数，也不是每Dispatch最多执行500次的限制。
本批反编译已覆盖断言调用`0xD1FD95`，但对应尾部汇编未读；记录为反编译证据而非完整汇编补证。

## 实际消费者与地址索引

| 方法 | VA / RVA | 本批原始证据 |
| --- | --- | --- |
| 角色Add / Get | `0x9D6430 / 0x5D6430`、`0x9C4FF0 / 0x5C4FF0` | 角色Add/Get汇编；Get反编译 |
| 角色Remove(enum) / Remove(ptr) | `0x9D9380 / 0x5D9380`、`0x9D6580 / 0x5D6580` | enum完整反编译/汇编；ptr完整反编译 |
| 生物Add / Remove(ptr) | `0x93D5A0 / 0x53D5A0`、`0x93D410 / 0x53D410` | 完整74条/71条汇编 |
| 更新事件IsValid / Continue | `0x644310 / 0x244310`、`0x644320 / 0x244320` | 各完整2条汇编 |
| 实时堆Push / Top | `0xD1F2E0 / 0x91F2E0`、`0xD1F080 / 0x91F080` | 完整反编译 |
| 框架RunRealtime | `0xD1E3B0 / 0x91E3B0` | 完整反编译及实际Dispatch调用站点 |
| 队列Dispatch | `0xD1F760 / 0x91F760` | 有限反编译280行及汇编0..319 / 共410条 |

## 当前实现与适配边界

当前`ZoneSceneRuntime.cs:70`使用场景PeriodicTimer；`ZoneSession.cs:452`使用250ms恢复检查，
`462–463`以`now>=nextRecovery`调用持久化药水恢复。
`ItemUseStore.cs:161–165`明确按迟到时间计算`due`，一次提交多段恢复；`182`保持原NextTick轴推进。
这是一条已实现的药水业务规则：一次事务聚合欠下的恢复段数。
V15已读普通调度扫描则每个自身续期对象先执行一次后暂存回插；两者的迟到聚合行为不是同一规则。
这不代表当前药水实现必然错误：本批尚未核对V15具体药水消费者是否自己聚合恢复量，
也未获取当前Impact对此的官服时间序列。本地药水持久化/到期行为应保留单独业务验证。

可以参考已读普通链建立C#场景级调度职责：

1. 事件持有明确的OwnerId、deadline、有效状态及完成/续期结果；场景统一比较一个now快照。
2. 到期堆、实体登记索引和续期缓冲区分工；取消标记有效性并移出实体登记，
   过期队列项由有效性检查跳过；对象身份/代际校验由新接口明确约束，避免旧槽重载语义混用。
3. 扫描结束后统一回插续期对象，检查deadline推进；迟到是否聚合由具体业务处理器选择并记录，
   不在通用框架未经确认地补跑所有周期。

这是Impact候选基础设计，未接入当前源码。资料仍经现有只读ClientDataCatalog / ClientResourceCatalog获取，
当前client_id/client_key、消息线格式与效果字段映射另行核对；不把V15编号1/2/24/35/36写成当前协议枚举。

## 原始结果索引与失败边界

- `discovery-job.json`：健康/身份、角色Add/Remove/Get、调用引用及初步符号。
- `scheduler-discovery-job.json`：三个角色容器函数汇编、候选符号、事件虚槽。
- `framework-discovery-job.json`：框架实时事件符号、Remove(ptr)、IsValid、生物容器函数。
- `scheduler-consumer-job.json`：实际RunRealtime/Push/Top消费者、Continue及生物容器汇编。
- `dispatch-final-job.json`：Dispatch有限反编译及0/160两页汇编，结束后不再查询MCP。
- `dispatch-discovery-job.json`是未执行计划，入口已由既有survey归档离线确定；保留该文件，
  最终`evidence-final.json`将它列入notExecutedJobs，而非伪装为已完成查询。
- `event-queue-dispatch.json`正常分页游标为`next:280`，汇编两页分别`next:160 / next:320`、总410条；
  没有`output_truncated`标记，但**正常分页也不等于完整函数**。未读反编译280行之后及汇编320..409。
- `evidence-manifest.json`保存本分项归档文件SHA-256及失败/分页元数据；
  `evidence-final.json`记录已执行与未执行计划、普通链冻结状态和具体未读边界。
- `character-add-update-event.json`在`0x9D64DB`反编译失败，由完整汇编补证。
- `biology-add-update-event.json`在`0x93D678`、`biology-remove-update-event.json`在`0x93D502`
  反编译失败，保留初始输出，另行补汇编；失败不构成未知函数没有行为。
- `scheduler-symbol-candidates.json`的py_eval因执行作用域导致generator变量NameError；
  保留失败后用普通循环的`framework-scheduler-symbols.json`恢复发现，不把空stdout当无符号。

迁移/离线/析构特殊生命周期暂未闭合。前批已定位
`CCharacter::OnMigrationDone@0xA19690`对恢复事件设置器的调用，
本批不由这一条调用概括跨服事件携带、取消或重新登记的完整规则。
Dispatch尾部进入待处理链表的路径已定位至`0xD1FC64..0xD1FC79`，下一具体入口为`0xD1FD05`；
其ReleaseRef、删除、延期再释放规则仍待补。实际框架其他`Run`变体未读，
不能把本批RunRealtime外层运行方式概括为所有服务模式。
