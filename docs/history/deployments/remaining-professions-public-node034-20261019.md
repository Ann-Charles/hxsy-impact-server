# 十一职业公共数据能力 node034（2026-10-19）

本节点部署的是当前施法警告时间整数转换、2162/2163属性身份、3001负值端点及星天球3036/3037与有限附加End图候选。必要production034初次编译发现三处类型/可空流错误，原失败日志保留；修正后production034b成功，0警告、0错误。构建不代表玩法验收。

35个选定服务端文件通过轻量reuse及差异检查，累计126项服务端源码和196个完整构建文件冻结。沿用公共管理器准确身份核对、dev-stop、实际退出/crash-retired、停服pin刷新、完整复制、启动及认证健康检查。五服务Ready、47项目依赖与Gateway四监听一致，发布时各队列Pending/UnresolvedOperations均0。没有数据库结构升级、备份、全量测试或删除账号/角色/库存。

## 功能范围

- [当前施法警告时间整数转换](../../findings/preparation-warning-base-integer-prefix-20261019.md)：当前Impact同端点MCP读取确认原值`1.5`经整数前缀得到1t。实现保留原文，尚需真实太刀准备及松键验证。
- [2162/2163附加属性身份](../../findings/current-element-additions-2162-2163-20261019.md)：准确来源的受体/攻击集合、公共条件及单次元素结算，未增加伤害次数。集合并入的数值策略仍是本地候选。
- [3001负端点](../../findings/periodic-health-negative-endpoints-candidate-20261019.md)：保留原负值、仅在完整敌对周期形状下对运算后的抽取端点排序；不将友方治疗符号翻转，52321合法授予缺口仍在。
- [星天球资源终端](../../findings/starball-resource-terminal-20261019.md)及[有限附加End资格](../../findings/remaining-finite-owner-end-20261019.md)：完整当前图的单次恢复/冷却候选与主释放资格。缺合法来源的独立重置不执行人为注入。

## 实际运行身份

| 服务 | PID | 主DLL SHA-256 |
| --- | ---: | --- |
| Archive | 3264 | 20d340b418fdaa7f50b3b0f1306656f8ec7addbdbccfe048430ccd6f83ec1555 |
| Login | 19320 | 3866a320a1e190dc573156dfadfb7580535ced796c656789b9f8ef0689df31a7 |
| Game | 4848 | 08f06a44e0ef4500badf5f9c7eaf450543873b1aba4c31a4cf1369e1f15f91fb |
| Map | 8436 | ffd98f700091aae6204d4c9533a582983204307831394f415c16380ad3e25b7f |
| Gateway | 23804 | fb801f34dc0fb470605695a15994529d21f6d9328bae54af6cbbbccf4146bffe |

Map实例`0b7d8fdc-f59f-4a14-9550-b66c94141cd9`。旧五个准确进程的`terminationRequested/processExited/crashRetired`均为true，`safelyStopped=false`；保留运行租约及原业务回执，没有伪造正常排空成功或清除owner。

原件：`work/tmp/remaining-public-mechanisms-{selected,reuse,diff}-034.*`、`remaining-professions-production-build-034.log`及`034b.log`、`remaining-professions-public-source-files-034.json`、`remaining-professions-production034-{source-files,fixed-artifacts}.json`、`remaining-professions-before-development-stop-034.json`、`remaining-professions-development-stop-034.log`、`remaining-professions-published-034-{pins,copy,start,verify}.log`及`{fleet,ports,dependency-hashes}.json`。包装`remaining-professions-deploy-034.ps1`只调用公共入口。

## 原生驱动与首轮边界

036仍使用冻结harness024，单释放无新held或有序驱动依赖。随后harness035仅编译测试驱动并复用已完成的production034项目引用（`BuildProjectReferences=false`），0警告、0错误；没有执行测试程序集的全量测试。它补上S40994目标context核对、37551原帧捕获及[有序真实临时输入](../../findings/remaining-ordered-mode-inputs-20261019.md)。原件为`remaining-professions-test-harness-build-035.log`及`remaining-professions-harness035-final-source-files.json`。

- **036**：保留角色2980的53319已越过旧11133拒绝门，发出一次动作，但实际效果提交被公共`past-due finite addition`拒绝；不是释放效果通过。静态追到普通子duration=-3被误算成过去期限，详见[定位及候选](../../findings/starball-past-due-child-lifetime-036-20261019.md)。正常Confirmed，epoch6/version169，owner absent。
- **037**：保留角色2981按52347父→当前typed图推导的52341/42/43顺序规划。实际父输入被120751/2115消费者缺口拒绝，未收到合法临时正登记，依赖子输入停止。正常Confirmed，epoch7/version160。
- **038**：同角色左侧52333..52338六个普通输入均有实际结果与目标HP变化。逐源、准确Buff及窗口尾段由独立审计核算；不能凭六次接纳证明元素数值因果或完整模式通过。正常Confirmed，epoch8/version164。

发布后在途的ordinary/event命名空间、newborn源首帧S8941、负三子期限及2115池转移属于后续源码节点，不能用本次Ready或038普通攻击替代其实际验收。此前030/031、032/033的原失败、遗漏和HP差额继续保留。角色与业务数据保留，三队装备/源神/Boss及稳定性目标继续进行。
