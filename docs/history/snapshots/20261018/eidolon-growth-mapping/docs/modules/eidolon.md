# 源神出战、召唤与收起

## 当前业务链

现代五服务的C13189已接入公共Game/Map共同操作：Gateway保留连接/接收序号，Map冻结真实角色与旧源神演员，Game核对账号拥有和角色四格编队，双方共同完成后发布S2962状态属性、S554当前槽位与场景AOI变化。失败仍走S1978，不把解析完成当成功。

Game在角色入场时通过既有Archive入口读取一次源神拥有/编队快照；普通召唤不逐次读PG，不写旧60秒召唤租约。Game使用现有ingress顺序维护有界在线owner的账号源神占用；未知共同结果保留原根，确定Abort才撤销新占用，准确owner退休才清理对应占用。当前没有源神拥有/编队在线写入口，因此这份快照只在本owner生命周期使用。入场Ready链从同一快照发送已编队源神的S62569、S2962等级/待机状态和S554收起状态，先建立槽对象再更新状态；未编队完整拥有库、银行及在线调队没有因此开放。

Map创建具有新actor ID/incarnation的源神演员、替换/收起旧演员，复用公共出生隐藏、预约、Finalize/Release、AOI出生/移除和碰撞跟随。替换时旧演员保留至共同完成，新演员在同一释放场景turn揭示；发送失败不重做召唤。源神使用当前客户端的特殊biology模板63500，按当前资源映射模型，保留真实等级和owner。

召唤/收起复用Map技能冷却字典，基础值读取当前C_Spell/62029的具名冷却字段。死亡后的场景帧移除源神并清理界面状态；退出、断线、切图沿公共角色退休移除准确代次，不跨图自动重召，也不在新角色代次释放旧会话资源。死亡/失效退休事实经Map独占恢复来源进入共同操作，Game在共同完成后按准确owner及原召唤根释放账号占用并发布旧槽收起；迟到旧事实不能删除新召唤占用或清掉已替换槽状态。[单owner真实协议](../history/validation/eidolon-real-combat-20261018.md)已验证主人死亡退休和复活重召；跨角色同账号占用竞争仍待验证。

## 当前出战与公共战斗链

2026-10-18新增`ClientEidolonCatalog.GetCombatAppearance`。原始C_Partner第60..62列取三组基础技能，当前Impact MCP的`1404F3AF0`确认该定义的五组技能向量按熟练度/10选择成员；当前没有持久熟练度，明确使用各组首项。每项须通过公共技能定义、当前模型KFM动作、Motion实际hit/end及完整效果宏预检，缺失时返回原始源神/技能/字段诊断，不偷偷丢失该技能。

源神使用C_PartnerGrow对应真实等级行和C_Partner星级段的六个等级选择值，映射HP、暴击、速度、攻击、防御、闪避。这是当前原值量级与布局支持的显式本地候选，未还原官服成长公式，未知字段不升级为confirmed。当前公共生物伤害范围限制等级1..100、星1..4。暴伤/命中参数复用当前`ClientParameterCatalog`键10/11；源神演员以这些基线进入公共生物属性工厂。

[CUT9追踪边界排查与C10公共修复](../history/implementation/character/eidolon-owned-approach-cut10-20261018.md)保留源神仍活、无AOI移除却未起手的原失败。公共移动终点按实际世界坐标float精度向技能合法距离内缩，原实打范围、碰撞、owner/代次和冷却门保持，无进展输出去重定位诊断。修复已统一发布；[C10同保留源神2重放](../history/validation/boss-a43680-cut10-001-independent-audit-20261018.md)取得准确54001结果22914及Boss等值负HP，并随五人五原宠完成该场自然胜利。量化原帧仍不能反推出旧场准确权威float，原CUT9未起手失败不回填为成功。

Map把源神装入既有友方OwnedSummon路径，复用目标选择、碰撞接近、伤害/暴击、技能根效果、护盾、HP提交、Buff发布、击杀归属和场景动作包。通用自动技能表按来源顺序选择已结束单技能与共享组冷却的动作，动画end控制动作恢复；禁普攻/禁技能控制在同一入口阻止施放。当前源神自动使用这三组技能，独立普通攻击、手动技能与连携尚未接通。

[十种源神公共类别复核](../history/implementation/character/eidolon-ten-public-categories-20261018.md)确认当前2/3/4/5/6/7/103/106/109/112各有三项基础资料准入。mode3宠物自身圆心的同队玩家辅助、当前目标范围伤害与目标圆心7001精确来源已随统一发布接入公共链；友方关系经当前召唤实例的活owner lease和队伍权威投影，正向HP仍走公共内存事务。十只源神的实际出战与正伤按下述原生证据验收，不能由资料准入或发布替代全部三十招效果。未选敌的独立离战治疗轮转、所有友方NPC/宠物受益与未支持几何不在此范围。

本次修复此前出战的资格误用：特殊模板63500关联当前AI的原值walk=5/run=0，普通敌对AI要求两者均为正，导致所有源神出生前被拒绝。友方源神明确在run=0时采用该关联行有效walk值作为跟随速度；缺失/无效原值仍拒绝，不写固定速度或瞬移补偿。

## 协议与候选边界

当前布局、编号与消费者见[源神协议](../protocols/eidolon-requests.md)。C13189原值0/1、S554布局与S2962属性3消费已经当前Impact MCP核对；既有0=收起、1=召唤映射曾参考V15的ToWork分支并结合当前按钮状态1/2，仍属待复核业务候选，不冒称官服服务端枚举或完整规则。[V15已停用](../project/server-reference-policy.md#v15参考停用-2026-10-17)，后续不据其补充未闭合服务端门。

C_Partner原列3的模型关联仍是候选，字典保留未确认状态；按原client_id查规范资料库，没有模型/HP/速度/冷却资料则给出来源诊断，不回退样本ID。旧非攻击演员入口仍保留特殊模板HP候选基线，现代Map使用上述成长基线。守护属性、合体和进化尚未接通，持久Guardians继续保留，不把拥有记录误报成实际战斗效果。

已编队槽初始对象与等级/待机同步已接通；完整拥有库/银行、星级/守护显示与编队编辑仍未接通，请求链仍要求数据库已有合法拥有与编队，不能据此宣称新账号源神UI可完整操作。地图禁止召唤、游泳、骑乘及连携等完整服务端门仍待当前映射与后续实现；当前核对技能注册、源神资格、冷却、存活、退休与真实演员身份。

## 其他内部原型

Game/Core已有钥匙资格与原子扣物、账号拥有、编队及洗炼两阶段事务，Archive已有prepared/固定执行路径。这些入口不因召唤接入而自动开放。C21783钥匙分支仍拒绝；洗炼相关请求仍保持拒绝范围，未知守护能力池继续在扣物前关闭。Archive不重新随机、不在不确定提交时退卷或再扣一次。

## 验证与依据

[真实首轮](../history/validation/eidolon-real-combat-20261018.md)确认源神2/80级准确出生、54001伤害30156与HP逐点相等、收起/同槽替换、主人死亡/复活、退选Confirmed释放与新代演员；[首批发布](../history/deployments/ten-profession-eidolon-20261018.md)及后续公共修复的运行边界分别保留。后续[A队](../history/validation/boss-a43680-cut10-001-independent-audit-20261018.md)与[B队](../history/validation/boss-b43680-cut10-003-independent-audit-20261018.md)的真实Boss原帧已覆盖十个保留账号各自源神的准确出生/主人、实际正伤和Boss负HP，各场五成员与五原宠贡献分别成立。账号、角色、库存和进度保留，正常断线与Confirmed释放继续走公共链。

[十源神三招覆盖核对](../history/validation/eidolon-ten-current-source-skill-coverage-20261018.md)区分三十项基础资料与已发生的真实技能：首招均可敌向伤害，但全部三招的伤害、范围、治疗、盾和队伍增益没有整体通过；一次cast多切片Miss也不是多次独立抽样。两队多类Boss的逐场机制与重复稳定性读[联合验收记录](../history/validation/ten-profession-eidolon-boss-20261018.md)，不由源神首招贡献替代整目标验收。

当前来源、实现和只读资料探针见[出战接入记录](../history/implementation/character/eidolon-combat-20261018.md)。必要增量编译、修改文件轻量检查、真实持久账号协议验证、部署和图形客户端验收分别记录；源码接通与资料无缺口不代表已造成伤害。未编队完整拥有库同步、守护、等级大于100和连携仍属未支持边界，全部技能、同账号跨角色占用竞争及图形表现未由本轮代表结果补验。最新集中结果见[模块状态](../project/status.md)；[本次改写前全文](../history/snapshots/20261018/ten-profession-module-close/modules/eidolon.md)保留原阶段状态。

- [召唤接入与待测记录](../history/implementation/character/eidolon-summon-20261016.md)
- [本次改写前模块正文](../history/implementation/character/eidolon-before-summon-20261016.md)
- [当前资源研究](../history/implementation/character/eidolon-system-20261008.md)
- [V15调用链与原始台账审计](../history/validation/eidolon-rmi-v15-audit-20261009.md)
- [Archive迁入记录](../history/implementation/services/archive-pg-execution-20261014.md)
