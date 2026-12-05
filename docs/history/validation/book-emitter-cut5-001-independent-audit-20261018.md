# 法书图腾CUT5首批原帧独立审计（2026-10-18）

原批次 `work/logs/20261018/six-book-emitter-cut5-001` 为failure，未修改原件或补complete。实际4次52007输入均有S40994接纳、无拒绝或取消；第五次在定位准备阶段超时，尚未发送技能，不能统计为施法失败。cleanup socket10053原件保留，角色2965最终Confirmed，epoch10/version177、owner不存在、lease0，账号和业务数据保留。

9份批次JSON及所用CUT5 fleet报告在独立审计前后SHA全部一致。逐hex、每次输入、来源、原文件SHA和Map日志有限字节区间保存在 `work/tmp/book-emitter-cut5-001-independent-audit-20261018.json`。没有运行账号、构建或操作服务。

## 每次本体与图腾分开

目标为实际actor3221226314。四只不同原生actor均为template38288、owner2965、出生HP/Max142118；wireLevel=1独立保留，不冒称其为模板战斗等级。前三只各有本人HP−142118和随后的S34024真实移除；第四只在observer断链前没有完整死亡/移除证据。

| 实际输入序号 | 新图腾actor | 玩家52007本体结果/同目标独立HP | 120574时间相符的额外目标HP点 | 目标Buff来源 |
| --- | --- | --- | --- | --- |
| 1 | 3221226315 | 126147 / −126147 | −1917、−1917 | 481 |
| 2 | 3221226316 | 133781 / −133781 | −1918、−1918 | 482 |
| 3 | 3221226317 | 135105 / −135105 | −1918、−1918 | 483 |
| 4 | 3221226318 | 136430 / −136430 | −1918，之后捕获中断 | 484 |

四个玩家本体结果均为S8941/source2965/skill52007/target3221226314，分别有同值S53742负HP点，不与宠物tick、旧target根或宠物自己死亡HP混计。上表额外tick逐点列出，不用整个8秒窗口总HP冒充它们的来源或本体伤害。

**本批没有任何S45144**。因此无法从此批直接得到“120574/source为每只pet的原生效果HP帧”证据。前三只只有实际出生/owner、单一新图腾、目标51203及120574的准确来源区分值、约1秒间隔的S53742 tick和生命周期相符；SourceKey481..483是区分值，不是actor。它们与对应图腾的关系属于受控时序及公共原始caster绑定的解释，不能改写成包中直接携带了pet actor。第四只另有实际Map碰撞日志精确给出caster3221226318/incarnation及source484。

旧CUT5公共出口只为`effectJournal.Source == observerLease`发送S45144；真实periodic journal保留pet source，观察玩家不是自己的pet，所以只走后面的通用S53742同步。这是来源发布边界，不证明服务器未执行HP，也不允许把caster伪改为玩家。后续公共owned来源出口修复另有实现记录，尚未在本批运行，不回填为通过。

## 睡眠、入伤转换和故障

前三只的51203实际S17501来源分别481/482/483，TTL36/36/37；120574同源出现，并有独立增删/续期帧。原51203的S28356分别于本机UTC+8的03:51:29.822、37.348、45.378出现，与实际有限期限相符，没有观察到51280原生发布，不能把自然删除称为入伤随机转换成功。首轮sleep移除晚于该次8秒receipt，但存在于保留的完整原帧；审计按准确来源跟踪了该延后删除，没有仅因窗口结束判不存在。

第四只在03:51:49.433发布51203及120574/source484，03:51:50.435目标实际HP−1918后，03:51:50.4361687 Map observer发生BuffDisplay碰撞并断链。stderr保留两条相同owner/caster来源的51203：

- 原实例 `038d4243bc2e48a19d95f71fa56116d9`，eventProjection=false，appliedTicks1116827071，expiresTicks1156827071。
- 事件投影 `bf5b452b891a4cf3844df214364a9ea3`，eventProjection=true，appliedTicks同为1116827071，expiresTicks1316827071。

两者target incarnation为`a7265dcfdd6540279d22312c21fb13a3`，原caster3221226318/incarnation为`c5ce44e3fd87411e87aeefd40a76b7b3`，sourceKey484、groupCount2。它们以同native effect51203/source484并存造成碰撞。可确认事件替换推进至投影构造，但51280没有实际原生发布，后续120574续损与免疫行为在断链后均无观察，不能把这一异常当作转换验收成功。源配置20%不是这4次施法测得的概率；没有独立抽签日志，不统计随机成功率。

Map断链后下一次定位等待45秒超时，与第5条技能输入被拒绝是不同事实。后续effect-clock-admission记录和cleanup10053均保留，不把fleet `/health` Ready写成observer或该效果链健康。

## 当前样本与运行身份

本批setup绑定Impact game SHA `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`、index SHA `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`；当前C_Enchant源SHA `86e04218074444c677813a180f4b24a5bdb30588f564fc1248f76146f3edebaa`。原值7002和事件/期限保留为当前规范资料，不借旧版算法补证。

运行Map来自 `ten-profession-native005-deployed-fleet.json`：instance `54026763-cd12-4263-b3ef-502ce364607e`，deployment `3a7011a1-0afe-4edb-bb8a-93d5e36cf1a8`，PID27836，MapHost SHA `ef4c5b632966a0f69dfcfaccd18c5bc676a06b515eaa34247dcc0821abbcb364`。stdout/stderr都按该fleet准确路径读取，保存当时有限byte prefix的SHA和相关原文；不冒称持续追加的整份日志不可变，也不用未来CUT6源码替代本批结果。
