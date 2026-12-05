# 定目标斧技能的怒气：当前字段、通知与 V15 候选状态

> 2026-10-09 文档校正：本页当时“待主链集成”“未接范围技能”等交接已部分由[B23](four-request-chain-b23-20261009.md)与[B28](combat-live-fixes-b28-20261009.md)推进。仍按51501/51502、四档怒气和已资格效果分别登记，不扩成全部技能、复杂烙印或21职业战斗实现；移动无敌候选另见[全模式巡逻](../scene/scene-patrol-all-modes-adaptation-20261009.md)。

当前51501/51502产生怒气是V15已支持的施法资源业务。本轮闭合当前资料key0与自身S8034通知，提供共用候选状态/调度API；目标技能、tier effects及SharedScene/Session整合由主代理和玩家效果代理完成，不能将本组件单独计为全部C59811业务完成。

## 来源与边界

当前模块 `work/database/gamebin/game.bin`，imagebase `0x140000000`，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。当前规范库 `work/runtime/sqlite/impact_client_18_0_1_58.db` 绑定packageindex SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。

本轮开始执行 `uv run --frozen task ida:check`，实际13336 MCP握手成功；`skill-fury-chain-20261009/impact-identity.json` 检查模块与上述输入哈希，后续均经MCP。输出目录 `work/exports/18.0.1.58_21b311448cd9/skill-fury-chain-20261009/`。未修改或直读IDA数据库，未启停服务/游戏/IDA，未写账号库或规范库。

V15参考模块与完整链见 [施法资源还原](../../research/v15/v15-cast-resource-interruption-reconstruction.md)，模块SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，基址 `0x400000`。其GetFury/定时器算法用于C#候选，旧selector、原生对象偏移、消息号和tier ID不直接视为当前证据。

## 当前 C_Spell 原80与整数变量map

当前 `C_Spell.ini` V.16/87列，源SHA-256 `aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`。`0x1411EC750` 完整parser此前已读，本轮初始decompile只返回500/1706行，不使用截断结果证明尾部；本轮另以MCP尾部ctree和实际调用汇编核对。

原80..83被逐项读为字符串，loop key0..3调用 `0x1411EC390`；其以 `';'` 分段，由 `0x140201E08` 转成native DWORD，写入definition+752的 `map<ushort,vector<int>>`，并在+768保留字符串map。当前 `0x1411F5170` 确认空原字符串不产生entry、分隔符产生片段、不产生空尾片段。V15消费者按key0读首个有符号int，C#保留DWORD的有符号解释；不把整列当统一技能MP消耗。

| 当前技能 | source row | 原80 / key0 first | 原32 / 原33 / 原34 |
| --- | --- | --- | --- |
| 51501 | 9500 | 20 | 1 / 4 / 4 |
| 51502 | 9501 | 25 | 1 / 4 / 4 |

原32为DefinitionSelectorRaw，当前parser `1411EC750` 完整cpp1108写definition+376；原33在1116/1119/1123单独归一化写+380，是目标模式，保留为TargetModeRaw；原34为weapon class mask。此前将原33标为selector是列错位，已修正。当前51501/51502的原32=1可以用于V15已读selector1/key0怒气业务候选，不能用targetMode4代替selector。

`ClientSpellVariableCatalog` 按原始client_id查询当前规范库，保留key0..3与全部signed DWORD值，来源hash和source row；`.First(0)`供已通过施法资格的消费者使用，不授予学习/武器/目标/冷却资格。没有新增CSV/JSON运行资料源。

## 当前自身通知已闭合

详细协议见 [S8034](../../snapshots/20261016/protocols/class-resource-fury.md)。链为注册Zone:782→reader141129850→callback141175120→14041DC20 mask4→AxeTacticWnd event1078→1409793B0 signed低16→140979450 tooltip与怒气/100进度条。桥斧分支不写Actor属性缓存，没有借用S53742属性key。

| 证据 | 内容 |
| --- | --- |
| `fury-registration-window.json` + `rmi-registration-returns-input-id.json` +既有全registry map | native base1F62注册为8034，完整模拟排collision |
| `fury-native-generator-ctor.json` / `fury-message-factory.json` / `fury-native-message-vtables.json` | factory与native callback/reader归属 |
| `fury-native-reader.json` | 两个dword本体 |
| `fury-notify-bridge.json` / `fury-callback-channel3.json` | classMask4的Zone桥与UI事件 |
| `fury-ui-control.json` / `fury-ui-refresh.json` | signed低16 tooltip |
| `fury-progress-scale.json` / `fury-progress-refresh-asm.json` / `fury-progress-scale-value.json` | 补证decompile遗漏float寄存器；正值乘0.01实际进入progress setter |
| `fury-official-message-observations.json` | 同版已授权Zone capture58条S8034，全部mask4，含cap100与下降6至0 |

## V15参数6作为明确候选

读取已授权V15 ZIP中原始经营参数，不读IDA数据库：

- ZIP `work/samples/aurakingdom-v15-server_ff7e039fe330/hxsy.zip`，实际重新SHA-256核对 `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。
- member `hxsy/Data/db/S_Parameter.ini`，SHA-256 `1bea464421691d5558d6619f19356b0e32dcc0db8dbeebdea571e2e0d8dc4086`。
- 旧键384值6，中文说明每秒下降的怒气值；385..388值51241/51242/51243/51244，说明依次怒气21..40/41..60/61..80/81..100给自身BUFF。
- 原始记录 `v15-fury-parameter-source.json`。当前规范参数不存在对应384..388，**不把这些旧键、旧ID或参数6补写为当前已确认字段**。

可将6作为集中且标来源的V15业务候选输入，当前58条官服结果与其一致。当前EF override及动态修正来源仍由共用效果链映射；它们不能被一条观察替代。tier IDs必须由当前C_Enchant宏族/同group/档序resolver取得；当前效果代理正闭合其互斥替代与复杂reactor。

## CandidateFuryState 契约

`CandidateFuryPolicy(decayPerTick, fourCurrentTierEffectIds, decayEvidence, tierEvidence)` 要求4个不同的非零当前ID及明确来源；状态组件内没有旧tier ID或默认6常量。主代理以玩家lease持有此对象并同步调用：

```text
成功CastTest后：OnCast(key0 first signed delta, actualNow)
  signed加入当前Value，仅截上限100
  首次创建NextTickAt=actualNow+1s
  已有deadline时不推迟，也不以存在事件拒绝后续cast
  普通增加不立即通知；越cap的实际变化立即通知

到期：Tick(actualNow, actualPresentEffectIds, actorDecayOverride)
  先按pre-decay值选档（21..40/41..60/61..80/81..100）
  当前档缺失 -> 请求Add；unsigned0..20仅请求移除tier1
  signed低16值>0 -> 优先非零actor EF override，否则policy衰减
  减后<0设0；实际值改变请求S8034
  下一deadline=actualNow+1s，延迟时不补跑所有错过的秒

生命周期：Reset -> Value=0 / deadline=null
```

输出 `CandidateFuryTransition` 包含PreviousValue/CurrentValue、NotifyCurrentValue、NextTickAt及AddTierEffectId/RemoveTierEffectId指令；它不自行发网络包、持久化或创建buff。主代理应用共用效果消费者和通知。<=20不会擅自移除全部旧tier；跨档由已读当前effects组/替代规则处理。

本地小差异明确标注：V15越上限分支可在100→100时重复通知；当前候选依据本轮要求抑制未变化数值重复通知，仍执行成功cast和后续状态链。V15入口没有统一lower clamp，OnCast保留signed负值；本次admitted51501/51502 key0分别为正20/25。死亡/新lease重置与tier清理由SharedScene生命周期负责，未猜测持久化恢复策略。

## 必要验证

`dotnet build src/server/Impact.Server/Impact.Server.csproj --no-restore` 0错误/警告。

`dotnet run --project work/tmp/fury-chain-smoke/FuryChainSmoke.csproj` 通过：只读当前规范key0=20/25、真实S8034字节；连续cast不拒绝或推迟timer；pre-decay选档；迟到仅执行一次；cap与无变化通知；EF override优先；<=20仅tier1移除；衰减至0、idle重排与reset。fake tier IDs只存在忽略的短检查程序，不作为运行资料。

未写账号或当前规范SQLite，未以短检查登记实机验收。当前tier复杂效果、互斥替代和C59811整体整合仍由并行模块完成。
