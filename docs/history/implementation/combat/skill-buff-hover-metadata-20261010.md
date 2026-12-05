# 普通 buff 悬停的公式等级与周期字段

日期：2026-10-10。范围：当前 Impact 普通 group0 buff 的显示消费者与候选实例通知适配。
本批补上此前仅检查图标/单记录 getter 时遗漏的多来源悬停路径；正式技能 root 提供器及实机仍未完成。

## 样本与核对

Impact `18.0.1.58`，模块 `game.bin`，base `0x140000000`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
先执行规定 `uv run --frozen task ida:check`，实际 MCP 为 `http://127.0.0.1:13336/mcp`；
每项 py_eval 再断言模块及完整 SHA。以下全部地址仅属于该当前样本。

规范资料继续使用 `work/runtime/sqlite/impact_client_18_0_1_58.db` 的只读 Catalog。
C_Enchant V.3/63 SHA-256
`a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4`；
C_SpellFormula V.4/22 SHA-256
`8147472d8618b78e6ed386c9137e53607fea5c9fe0757e74ec2ee7d28c856bdc`。
没有另建运行资料副本，没有把 SQLite 自增行号用作效果或公式 key。

## 已确认：按来源选择的悬停记录

此前 `BuffWnd@1407481B0` 只直接读取时间、层数和来源，不读取辅助 WORD，
单记录 getter `1404CD420` 的有限调用窗口也未定位它们；这些有限结论不等于辅助字段没有消费者。

1. 图标 setter `140F59BC0` 完整17行，将效果 ID 写组件 DWORD `+516`。
   BuffWnd 随后把缓存节点 sourceKey `+48` 写组件 QWORD `+520`。
2. 真实 buff 悬停 `1407499B0` 完整337行，用 `1404CD690` 取得 group0 的同 ID 记录向量，
   并按组件来源键与记录 DWORD `+16` 相等来选择准确记录。
3. `1404CD690` 完整106行证明每个返回指针为树节点 `+32`；故数据 WORD `+4/+6/+12`
   分别是线层数、Field58、Field60，DWORD `+16` 是来源键。
4. 悬停第99..106行将 signed Field60 单独放入提示参数，
   将 `signed(Field58) + 1000 * signed(stack)` 放入 type5 的参数 DWORD `+8`，剩余时间放 `+12`。
   当前 `1407E9000` 的 type5 分支调用 `1407C5710`，不是此前检查的其它提示类型。

因此多来源的显示记录不能仅用同 ID 的单记录 getter 替代；来源变化需要保留准确区分键。

## 已确认：Field58 查询效果 Formula

`1407C5710` 完整837行分三页读取。第185..190行用 packed/1000 得到 stack，
packed%1000 得到 Field58；小于1000时 stack 显式置1，保留 Field58=0。
第493行调用 `1407B7490`，把 Field58 作为 a5、stack 作为 a6。

`1407B7490` 完整函数长度1541行，本次只读首280行及全部 a5/a6 引用窗口：
第670..672行在对应数值分支按多层相乘；第692行用 a5 查询 singleton vslot1528。
这不是该1541行函数的全部控制流还原。

实际 singleton 由 `1411D3A80 → 1411AA380` 构造。对完整构造器的主 vptr 赋值扫描得到
初始 `141594988`、最终 `1415952E8`；最终表 `+1528` 的条目位于 `1415958E0`，
目标是 `1411E27F0`。该 getter 完整26行按输入 key 查询 singleton `+7856`。
这与已确认的当前 C_SpellFormula holder/加载器对应，见
[当前目标技能输入](targeted-skill-current-inputs-b23-20261009.md#已确认当前资料与伤害输入)。

**Field58 在普通 buff 提示中是效果公式等级输入。**
它不是图标层数，也不是剩余次数；该证据仍不证明所有分组/其它提示类型的统一语义。
实例等级如何从真实技能 master 取得仍须由 root owner 决定，不能由 codec 选角色等级或固定1。

## 已确认：Field60 为周期显示覆盖值

`1407C5710` 第529..537行在 showTime 分支将剩余计数乘0.1、舍入为秒，
并把 Field60 传给 `14055CDF0`。后者完整308行：

```text
if signed(Field60) > 0:
    displayedPeriodTenths = signed(Field60)
else:
    displayedPeriodTenths = currentEffectDefinition.period
if displayedPeriodTenths != 0:
    display integer seconds or one decimal from period * 0.1
append independently formatted positive remaining time
```

普通正效果取模板 DWORD `+184`，即当前原38；特殊负 ID 分支取另一个布局 `+376`，未接入本地正 ID 适配。
Field60=FFFF 以 signed -1 进入模板回退，而非65535次或6553.5秒。
它不能代替线上的剩余时长字段，也不能用作服务端周期调度器。

## 候选实现与验证

新增 `CurrentOrdinaryEffectBuffBindings.Resolve`，从已批准实例生成普通 group0/flags0 的绑定：
真实层数、实例公式等级（保留 native 子等级0）和候选实例周期，sourceKey 则由独立资格回调提供。
没有把任意来源统一推断为施法者 actor ID；缺少或零来源键拒绝。
等级须小于1000，避免溢入上述 packed stack；层数须处于正 signed WORD 域。
周期共享 `CurrentCombatEffectDefinition.CandidatePeriodTenths` 与现有 runtime 的原规则，
当前原始0映射 -1，其余低WORD按 signed16；非法非正周期拒绝。
此提取未改变 runtime 周期规则，生成系统效果或额外周期修正仍需其独立 owner；
不能据此把 V15 的生成标志规则假定为当前协议字段。

有序120678场景用例已消费该绑定器，直接检查实例等级及无周期哨兵，不再使用77作为该路径的辅助字段。
明确 source discriminator fixture 仍只是自动验证输入，不为真实技能赋予来源资格。
实际120675与51244定义验证普通回退、怒气1/10、等级0刷新及来源迁移；
独立 reader 检查生成后的 S17501 字段，另验证越界等级/层数/周期、未知来源和空 provenance 拒绝。

私有 `ordinary-buff-metadata-build-v4b.log` 为0警告/0错误；
`CombatEffectBuffNotificationTests`、`CombatEffectRuntimeTests`、`SharedScenePlayerTargetSkillTests` 均 PASS，
日志分别为 `ordinary-buff-metadata-{codec,runtime,shared-native}-v4b.log`，目录
`work/tmp/skill-element-formal-20261010/`。共享场景组保留原有多目标整批拒绝与普通/有序双路径 TCP 生命周期验证。
本批未重跑正式 Session 组（上一批 v3 已通过），未全量检查、部署、重启或修改真实账号。

**待完成：**正式 root master 输入、完整资格/数值宏、真实来源区分器、其它玩家实体及小兔子实机。
显示字段映射不等于全部技能已接入，更不能代替伤害/治疗/控制消费者。

## 原件与查询质量

当前样本 `work/exports/18.0.1.58_21b311448cd9/skill-general-20261009/`：

- `formal-buff-icon-dispatch-v4.json` 首次调用窗口列表被 MCP 全局截断；按同一13336 metadata URL 下载
  `formal-buff-icon-dispatch-v4-full.json`，只作为调用者定位，未把有限窗口计作全部调用者还原。
- `formal-buff-hover-v4.json`、`formal-buff-hover-dispatch-v4.json` 为真实悬停、向量 getter 及 type5 分派。
- `formal-buff-description-v4.json`、`formal-buff-description-middle-v4.json`、
  `formal-buff-description-tail-time-v4.json` 三页闭合837行提示函数，后者同时含完整周期格式器。
- `formal-buff-description-level-v4.json`、`formal-buff-description-level-uses-v4b.json` 为公式显示参数窗口。
- `formal-buff-formula-slot-v4b.json`、`formal-buff-data-singleton-v4.json`、
  `formal-buff-data-constructor-v4.json`、`formal-buff-formula-vtable-v4.json` 为真实表查询链。

上述有效后续输出均检查 isError=false、stderr空、metadata无全局截断及 END。
初次 `level-uses-v4` 的辅助脚本字符串错误转义导致空筛选，已用 raw string 的 v4b 修正，不引用空结果。
初次 `formula-slot-v4` 的读写操作数筛选错误且被全局截断；其所谓 write candidates 不作结论，
v4b 改为准确目的操作数核对，仅保留真实两处全局赋值。
