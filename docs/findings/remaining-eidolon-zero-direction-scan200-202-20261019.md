# 200/202 全部原宠 cast 的零方向覆盖扫描

本技术子批只读两个已经闭合的真实 C 队43460场次：200/external repeat1 与202/external repeat2。各场原绑定身份、原 owner 自己的原生流和新 cast 分开，不混201或其他新代；189原失败保持原失败。通用战斗/稳定性独审由对应 validation 记录维护。

扫描每只原宠的全部准确 source S47988（保留Cast、Skill、Target、Aim、first/later），为每个cast取此前最新 source S36124 float出生/重入快照或S44113移动/stop，再分别列源伤害及同期own Boss负HP。200共12个cast，202共11个cast，各有4个原宠首cast。23个cast均未出现公开源点与Aim严格相等，不能从这些原件补成公共精确零方向已实测。

| 场次 | 贝卡萨斯原source | 首54010 cast | 准确源伤害 | 此前stop | Aim |
| --- | --- | --- | --- | --- | --- |
| 200 | 3221226330 | 26 | 两次39203 | 459.9375/650.625 | 459.25/651.3125 |
| 202 | 3221226335 | 47 | 两次35905 | 460.75/649.375 | 460.5625/648.5 |

两个首cast都实际完成直线双hit，公开方向都明确非零；其later动作独立列出，未拿后续结果替代任何原首cast。202的两个35905结果相对本observer收到Action约0.0614ms和1003.9932ms，仅为接收时差，不替代内部hit时间或客户端动画验收。

最接近的自用例为202夏娃cast57/54006：stop460.9375/649.0625，Aim460.93756103515625/649.0802612304688；原Plan分类Utility=true、TargetMode3，没有原pet→Boss直接正伤结果。它既不是严格相等，也不能替代54010的公共直线伤害路径。没有引入epsilon或按坐标接近升级通过。

原始服务端Origin不在S47988内，stop位置只有1/16量化，出生位置才是float。因此即使后续捕获stop==Aim，也须另核来源精度和同cast路径，不能单凭量化重合声称内部原值相等。本扫描另设“最后float快照且此后无移动”的严格候选，两个场次均为0。公开坐标扫描为覆盖检查，不是新的业务几何算法。

原件取证脚本 `work/tmp/audit-remaining-pet-zero-casts.py`；推导 `remaining-pet-zero-casts-200-derived.json` SHA-256=`E1247D596E469D471E772A484F1A3A647A025327920E577FF32184810DA1A539`，202推导 `remaining-pet-zero-casts-202-derived.json` SHA-256=`0D88F61D14002EADF4B2E550C2253D07CA5695090CB69EDECEB6986CDDA818D1`。两者均保存实际team原件SHA及每个准确cast的帧。本子批没有改源、构建、执行协议输入/native、读写PG或操作服务；未为制造零方向添加来源、移动或攻击。
