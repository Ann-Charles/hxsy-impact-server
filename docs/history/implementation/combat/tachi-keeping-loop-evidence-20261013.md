# 我流动作仍停顿：V15通知续接与当前循环字段复核

2026-10-14[其它持续施放技能对照](continuous-skill-comparison-20261014.md)找到说明明确按住持续攻击的五类、六条当前记录：异域魔能、狂莲华、魔翼速射、魔狱蝙蝠、快鞭乱舞。它们都含bit36，保持动作44/45均为空；我流缺bit36，快鞭乱舞缺bit40/41。可作为登记模式差异的后续取证入口，仍不把共现直接命名为循环开关；没有新增动作修复或部署。

2026-10-14[bit40消费者扩大复核](../../validation/spell-bit40-consumer-review-20261014.md)已补组合掩码、字节/高DWORD、直接QWORD来源及V15加载边界；当前表97条带bit40，仍无合格业务位义，不能命名为循环或建立V15 bit47映射。本轮只读研究，无新部署。

后续[每轮退出动作状态取证](tachi-keeping-exit-chain-20261013.md)已闭合完整起手的无条件上下文清理与自然结束撤销动作登记两条链，补充bit36/41区别，并收窄“队列每轮固定空一帧”的未验证推断；仍未部署新的连续性修复。

2026-10-14数据来源边界补充：本地V15包的 `S_Spell.ini`（V.11/80列，SHA-256 `da70a23823f8acf3be7bc3bd6fc3f53780f25fdfbc2b8147131fc4ee817cd6ff`）中我流52409原31为 `422212465065984`，原文展开是bit47/48。当前Impact `C_Spell.ini` 同ID原31为 `3298534883328`，展开是bit40/41。此比较同时跨版本及C/S表类型；尚无同版V15 `C_Spell.ini` 配对，不把差异归因于版本位移动，也不据此建立旧新bit映射。V15保持入口消费runtime bit36的函数证据，不自动证明V15我流原31的47/48与该入口存在映射；需要旧解析/运行消费者闭合。

2026-10-13，用户确认21:47版本我流仍在每轮间站住再出招。本轮为只读研究，未修好人物连续性，没有新代码、编译、测试、资料迁移或部署。上一轮flag41免命中顿帧只解释了一个局部差异，不能继续当作完整根因。

## 身份与原始证据

两端分别执行ida:check并通过MCP核对模块、基址、完整输入SHA-256：

| 样本 | 当前端点 | 基址与SHA-256 |
| --- | --- | --- |
| Impact game.bin | 192.168.1.9:13336 | 0x140000000；21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2 |
| V15 ZoneServer | 192.168.1.9:13338 | 0x400000；363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f |

MCP原件、反编译及汇编在`work/exports/tachi-keeping-loop-20261013/`。V15 OnBlast/OnHitLife反编译失败，使用同端点有地址的汇编；不把失败或截断内容当完整反编译。

## V15已确认的业务流程

`ISpell::OnBlast@0xAA0C40`在`0xAA0FAB..0xAA0FCB`调用首次自身/他人出招通知，再建立保持事件。保持入口检查旧SSpellData flags bit36。`CCharKfm::GetBlastID@0x567A80`与`GetBlastIDCut@0x569FF0`使用旧结构spell+260的动作ID；该旧字段布局不直接映射当前Impact。

`CEventSpellKeepingCut::Execute@0xD0F820`每轮重置命中序号并续排事件，经OnFly/NotifyHitToOthers处理命中，不重新调用NotifyBlastToSelf。方向族首次通知链为`CSpellToDirectionKeep::NotifyBlastToSelf@0xAB1F30 → CSpellToDirection::NotifyBlastToSelf@0xAAC790`；保持命中仍用方向族`NotifyHitToOthers@0xAAD090`。因此V15业务保持事件没有像当前候选实现一样每轮新发完整起手。

`GetMotionEndTime@0x5675A0`返回旧SMotion+8的整数，保持排期以0.1秒单位使用它；不能仅凭当前Motion的0.566711秒便宣布与V15整数时序完全相同。具体整数构造与当前动画运行速度对应仍有缺口，本轮未猜一个0.5秒或提前量改运行。

`AddSelfKeepEffect@0xAA0090`及OnCast调用点`0xAA4CD1`证明自身效果的安装/移除业务，尚未证明该效果如何让当前客户端开启动作循环。旧记录将它概括为“动作连续性由keep效果维持”过度，已收窄。

## 当前技能表：已知字段不等于循环开关

先通过SQLite MCP核对data_spell与C_Spell字段字典，再按原始client_key=52409读取：

| 项 | 我流原文 | 当前结论 |
| --- | --- | --- |
| 原始4 skill_action_id_raw | 2160 | 当前基础动作 |
| 原始31 skill_flags_raw | 3298534883328，即bit40/41 | bit41写actor+508，跳过命中顿帧；bit40的完整语义仍未闭合，不命名为循环 |
| 原始44 action_hold_duration_tenths_raw | 空 | 已知限时保持动作入口，本技能未配置 |
| 原始45 action_hold_action_id_raw | 空 | 已知保持动作ID入口，本技能未配置 |
| 原始9 | E314221$70 | 完整资源/比例语法仍未资格确认，不能将70当循环次数 |

C_Spell来源仍为V.16/87列，SHA-256 `aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04`。当前原始44/45已存在正确语义列，本轮不改名、不改未知列；没有给空字段填保持时长。当前bit41加形态资格的服务端KeepingInterval仍属于候选业务映射，不能用flag41证明原版保持机制。

## 当前客户端动作结束与动作原件

MCP确认`0x1404590E0`按动作记录结束时间解除模型动作；结束回调`0x1403ED030`调用actor虚槽+232，玩家`0x1403CF3B0 → 0x1404E0360 → 0x1404E0430`清掉动作资源上下文，再调用controller虚槽+296。`0x140472B60`清default/active动作；`0x140476D60`每帧处理任务起止，当前结束的动作任务与新一轮任务之间存在回到站姿的路径。之前让S16863设置免顿帧标记，没有改变这条收尾路径。

规范库已有KFM动作登记，但尚无对应KF的循环属性。记录资料缺口后，按同版本原始packageindex提取`char/animation/g_shoot150.kf`，仅保存work研究原件，未修改客户端资源或建立运行数据副本：

- packageindex SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- KF SHA-256 `0244de7492e60cd465dc2dcf9e3b282308bdf0b7451ab062acf9cc55bdc841be`，148497字节。
- 容器`F:/GAME/hxsy/AuraKingdom_Impact/nfs/5/5ca576af`，SHA-256 `a16b344ed390bf64df11638eed2fa0ce2cd74f7001a75b85447fb6251b4207a5`；压缩偏移68295136，完整压缩流及解压长度校验通过。
- 文件版本20.3.1.2；块0类型hash `2b4f9d54`与NiControllerSequence的33乘法hash对应，末块hash `e47cb883`对应NiTextKeyExtraData，根序列名shoot150。
- 依据标准[NiControllerSequence布局与CycleType定义](https://raw.githubusercontent.com/niftools/nifxml/develop/nif.xml)，块0尾部读取weight=1、textkeys=671、CycleType=2/CLAMP、frequency=1、start=0、stop=0.56671142578125。末块文本键对应start/end。此为单份当前原件与公开格式的布局对照；当前原生加载器到运行时CycleType覆写入口尚未闭合，不将它晋升为已接入Catalog的完整KF语义。

这说明原件默认值并未提供自动无限循环；也不证明运行时不能覆写循环类型。动作资源有循环属性，但不能据此直接修改游戏资源、伪造技能flag或停止所有后续动作通知。此前只保留一次动作的实机“一刀”结果只否定当时那一条候选路径，不证明整个当前客户端不存在原生循环入口。

## 运行与待办

本轮末只读核对运行仍为PID9536、21:47版本SHA-256 `992A48857C431D6649DC0A0BB613CD4F674469E3D73F2B851AD069285C849C6B`，四端口及health ready。公共构建已被其它在途工作更新，本轮没有部署该构建。

尚未修好的核心缺口：当前客户端如何从保持输入/技能状态选择运行时循环或无停顿的续播；NiControllerSequence循环类型覆写的调用者；bit40的原生消费；业务KeepingInterval资格与当前原生保持资格是否一致。入口闭合后才决定单次原生循环与逐轮排队的适配，并同步停止/移动/形态结束/死亡清理，复现须覆盖动作任务收尾，不能仅测帧间隔或伤害段数。
