# 十职业公共修复第七次发布 2026-10-18

CUT6实测已确认52015本体和八次52868环绕扣血，但固定发射体虽真实出生却未进入公共出生效果队列，不能据自然消失宣布拉动或1092退休通过。本次在真实固定发射体安装后补接`QueueScriptBirthEffects(born)`；复用既有incarnation去重和提交后推进，不在预提交中执行效果。

一次必要生产增量`work/tmp/ten-profession-native007-production-build.log`为0警告0错误、4.76秒。相关源码及47项完整构建分别固定在`...-source-cut.json`、`...-build-fixed.json`。`...-deploy.ps1`按正常排空、停服后刷新pins、完整复制依赖、启动及核对执行；原`normal-down/configure/copy/start`日志保留。无强杀、owner清理、回执伪造、DDL或全量测试。

| 服务 | PID | 实例 |
| --- | --- | --- |
| Archive | 12688 | 20485a81-738f-4c51-bb9c-38d2443b00af |
| Login | 41988 | 6a6c2f67-ffd1-421f-beed-56e3dc915ce4 |
| Game | 18184 | ca9a15b6-b385-4b8e-942f-068d236005fb |
| Map | 8564 | 48d77b33-ee71-400f-9782-a06a7a06d634 |
| Gateway | 11960 | 4891bdec-e950-4ba1-a3b7-57ca31c2be05 |

五宿主主DLL与CUT6相同，不能仅凭主DLL哈希区分本次Core修复。当前Map的`Impact.Gameplay.Core.dll` SHA-256为`2f3016bb9449502999e3b95a6e97f76a873ce198b7ee8710de258330c39fc890`；`work/tmp/ten-profession-native007-deployed-{fleet,dependency-hashes,ports}.json`及verify日志保留完整运行目录和主DLL/依赖身份。实际五服务认证Ready、47项构建和运行依赖一致、Gateway6545–6548归准确PID监听、UnresolvedOperations为0。部署快照Archive Pending=1，其余0，不将瞬时Pending写成全部归零。

测试只作本范围必要增量并引用本次固定生产输出。首版`...-harness-build.log`为0/0、5.28秒；补BookOrbitPull入口及盾墙/范围受击的各受害者本人观察流后，`...-harness002-build.log`为0/0、5.53秒。完整输出分别保留在`work/build/ten-profession-cut7-wire/`、`...-wire002/`，后者Core与当前Map一致，不覆盖旧测试证据。

真实`book-orbit-pull-cut7-001`单次52015已完成：原生接受，两个47941目标各有52868实际结果和准确HP总账；偏离中心5米目标五次mode102位移逐步收敛至0.0625米；真实39762有120558/120569出生根，准确incarnation的提交后退休日志、HP归零及Remove顺序齐全。Book2965 epoch13/version186准确Confirmed、owner=false、lease=0，账号角色及目标数据保留。后置fleet核对仍Ready、依赖/端口一致且Unresolved=0。数值与位移算法仍是当前资料映射的本地候选；未由此证明官服公式、概率、完整源神技能或两支五人队Boss验收。
