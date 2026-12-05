# 玩家普攻动作与武器显示复核（2026-10-10）

用户实机反馈：源核炮“没有用武器，直接用手触发了一个像是小竖琴的攻击特效”，双手斧“像是挥拳”。前次击杀/debuff确认仅证明那次战斗效果可见，不代表武器动作与外观也已验收。

本轮没有修改源码、武器动作表、真实账号数据库或运行服。已将实际表现与下述证据交给“武器、防具、饰品等装备负责人”，由其追初始化穿戴/武器外观绑定及刷新；战斗模块继续负责动作、时序与表现入口。未知原因不靠替换动作编号消除。

## 样本与验证

Impact `game.bin` 18.0.1.58，base140000000，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；索引SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。V15 `ZoneServer`，base400000，SHA-256 `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f`，参考包SHA-256 `ff7e039fe3300050d85f1d2c6c3abcdda2f84c076217343a82246ad3953f2b0d`。

先执行默认13336及独立13338的`ida:check`，所有新查询断言实际模块和完整输入哈希。V15只作业务控制流程参考；当前动作/模型/消息仍取Impact。IDA原件在`work/exports/v15-server_ff7e039fe330/ordinary-action-review-20261010/`、`work/exports/18.0.1.58_21b311448cd9/ordinary-action-review-20261010/`，首批当前导航原件另在`work/exports/gamebin_21b311448cd9/ordinary-action-review-20261010/`。

## V15玩家普攻路径：第一项与随机入口分开

本轮再次完整读取`CCharKfm::GetAttackIDCut@56A2D0`（123行）和`GetAttackID@5675E0`（70行），并有界核对玩家工厂`MeleeAttack@57C370`的实际虚槽调用和起手写入。

普通多命中切片路径：

```text
请求Execute764600 → CPlayerFactory.MeleeAttack57C370
  → 当前Kfm虚+24 / CCharKfm.GetAttackIDCut56A2D0
  → GetWeaponItem(slot5) → 武器模板type → 已集成动作vector第一项
  → 同动作TextKey → 空key时换默认vector第一项与motion_id
  → budget=max(5,AttackSpeed-4)，需要时按budget/end缩放key
  → GetMotionEndTime → 创建延迟伤害事件 → 下发最终motion_id
```

`57C77C`是实际虚+24调用；`57C7A8`读取所选末时间；`57C81C`创建事件；`57C847/57C881`把最终motion_id写入原起手动作WORD，`57C886`尾WORD清零。关联Kfm可委托其它实例，其输入不可用普通角色默认值冒充。

另一条`GetAttackID@5675E0`会在所选vector中随机挑一项，它不是上述实际cut入口。本轮没有证明普通多命中路径会按连击序号轮换，不新增base+1/base+2规则，也不把V15编号填入Impact表。大型`Integration@56A510`本轮未全文读取，继续复用已有[B26回退研究](../research/v15/v15-player-kfm-fallback-b26-20261009.md)的限定证据。

## 当前Impact的显式动作与移动改写

当前S219显式起手链完整重读：`1404235E0`（283行）→`1404736B0`（22行）→`14052B790`（137行）→`140471710`（24行）→`140457A80`（48行）。当前reader`141136600`重读确认3个DWORD、3个WORD。桥接给动作命令传尾参数-1，不用线包尾WORD作为动画播放速率。

**已确认**：自身来源且模型wrapper+209非零时，桥接先调用`140472290`（160行）改写动作：8301→8401、1420→1421、1220→1221；未匹配值会落1021。因此不能提前把服务端8301替换为8401，第二次改写会落到默认1021。

wrapper+209的移动关联已找到实际生产/清除：

- `140457700`（46行）：目标XY与当前位置不同，保存目标、写byte+209=1并推进`1404596E0`；相同且原值非零则调用停止。
- `1404596E0`（122行）：仅该byte非零时处理当前位置向保存目标的插值，到达后按实例条件停止。
- `140458AC0`：已选行确认清目标、byte+209=0及动作分支；210行函数本轮未全文展开。

因此可以称为移动关联状态及移动攻击改写，不称为随机连击、职业或变身标志。当前actor实际是否处于该状态仍须实机证据，静态MCP不读取游戏进程实例。

selector`140471710`仅在action=-1或manager DWORD+120的0x200位存在时调用默认getter`1404E6230`；否则使用显式动作并查模型实际登记。此DWORD与wrapper+209、登记mask QWORD+112不同，不混为同一状态。默认getter的0x200/0x20000位完整业务名称本轮仍未恢复。

## 真实小兔子与规范模型资料

使用固定运行DLL SHA-256 `2dfe70c7a1ac786b02965cdcb40fabf3a0e0f0a8c4fd5d37577da37fd021f654` 的独立Catalog探针，业务SQLite `Mode=ReadOnly;Pooling=False`、读事务回滚。角色2、class1048576、实例22/模板110196资格仍为8301；外观原24..31的bits36..37为2、攻击时钟14，对应当前`char/l.kfm`。

当前L.kfm SHA-256 `958e887c9a5d66750f4b23fb6cebb72e0846868533d292bd200508d8a89cd1f1`：

| 动作 | 原KF路径 | 当前Motion关键节点 |
| --- | --- | --- |
| 8301 | `animation/L_attack22.kf` | gun0.293334、hit0.461334、end1.333334 |
| 8401 | `animation/L_mattack22.kf` | gun0.293333、hit0.461333、end1.333333 |
| 1020 | `animation/L_attack01.kf` | hit0.627868、end1.133335 |

其它三种体型也各自有8301/8401并指向对应attack22/mattack22，原件日志`work/tmp/skill-live-qualification-20261010/readonly-action-result.log`。独立探针编译0警告/0错误，运行exit0。此为静态登记与时序证据，不证明真实KF已加载、客户端武器已绑定或画面确实播放8301。

**推测**：源核炮和斧类均表现为空手，使初始化武器显示、family绑定或加载/回退成为优先排查方向。**待验证**：实际客户端执行动作及武器模型绑定状态、空手/竖琴特效的具体来源，以及装备负责人修复后的站立/移动普攻实机对照。现有战斗测试只断言当前动作与HP提交，不包含客户端KF播放验收。

## 装备侧取证后的动作判别补充

装备负责人新增[初始化与穿脱只读取证](../implementation/items/weapon-visual-binding-20261010.md)：
真实库存槽5、模型引用及固定09:35 DLL生成的S4480解析均一致，成功S45251会刷新武器绑定；
这些仍不能证明实机actor最终绑定成功。下一次复现先记录站立是否可见武器、
卸下再穿回是否改变；站立可见而攻击异常时继续追实际selector，而不直接归因于未绑定。

本模块在源码冻结窗口重新执行13336 MCP检查并断言相同Impact完整哈希，
重读getter/selector/登记入口及`1404763A0`（完整79行）。**已确认**默认动作表
`1414CBCD8`两项是1020、1120；manager DWORD+120的0x200位会令selector忽略显式
8301/1320，改走该默认表。因此线包动作号正确不等于实机实际动作正确，
但没有实机该位的值，不能据此宣布它就是本次挥拳根因。

`1404763A0(manager,action,512)`把action与512登记至manager+96的map，
并对**QWORD+112**执行OR 512；它不直接给**DWORD+120**设置0x200。
不能把起手调用中的512误认为默认攻击覆盖分支的状态位来源，
也不能混淆模型登记对象的+120（当前动作ID）与manager+120（条件位）。

有界扫描`140470000..140478800`共8773个Heads，只选取匹配DWORD+78h访问的
函数窗口；其中包含另一对象的字段和字符串缓冲区，不能全部命名为manager状态。
本轮未确认该0x200位的生产链及业务名，未更改动作、客户端状态、源码或运行服。
原件为同一`ordinary-action-review-20261010/`目录下`current-action-selector-r2.json`、
`current-action-state-r2.json`、`current-manager-state-writers-r2.json`，均isError=false且END完整；
最后一份是标明SELECTION_ONLY的导航窗口，不作全函数或全模块写入者审计。

## 当前角色动作数量（规范资料库只读统计）

使用现有`ClientResourceCatalog`/`ClientModelActionCatalog`读取规范库原始KFM payload，
校验相同Impact与索引身份、逐资源哈希及完整解析。四体型合并去重为1150个动作ID，
四者共同登记1138个；这不是服务端已接入数量或实机成功播放数量。

| 资源 | 动作ID数量 | 资源SHA-256 |
| --- | ---: | --- |
| char/g.kfm | 1150 | 7fb01ddb7648256c24998cf973bc99d2a9650e67dacee0f2fa3390b4678fab90 |
| char/b.kfm | 1150 | 88ed63b19b90836f6fb828f1c210c133781358b172067a7a1fa4ec5889c2cd2f |
| char/l.kfm（小兔子） | 1138 | 958e887c9a5d66750f4b23fb6cebb72e0846868533d292bd200508d8a89cd1f1 |
| char/s.kfm | 1138 | 9025ab0c0ec332cba4be0eff6d3d4ce208c32ba9f44976cb0117d60402e74165 |

各模型登记的KF路径去重数量与该模型动作ID数量相同。现有`CurrentMainWeaponActions`
只映射21个武器family的基础普攻动作；移动攻击、默认动作、技能及其他表现不只这21项。
当前C_Spell原004正值去重为542个selector，其中534个在至少一个上述角色模型登记，
其余不能仅据缺登记判定为错误，因为表内还含非玩家技能及其他角色模型范围。
私有只读工具`work/tmp/action-count-20261010/`引用当前固定运行DLL，
构建0警告/0错误，统计exit0，`count.log`保存结果；没有改业务库或运行副本。
