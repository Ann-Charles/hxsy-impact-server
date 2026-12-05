# 源神姿态、自动技能与掉队拉回修复（2026-10-18）

## 触发问题与定位

用户真实客户端截图显示“源神攻击”按钮切成防御仍攻击，技能关自动仍释放，跟随缺少超距回传。仅使用当前Impact证据，不新增V15查询/对照。当前Map原日志`work/logs/20261018/services/map/50c52a9db83541ab8edc1a4c6d7f57e2/stdout.log`的459/608/612/626行均拒绝owner2970的C33936/op1/mode1；461行接收101/mode0，462行又排队101/mode2。587..589行显示客户端逐项开启三技能。这是原故障输入事实，不能把462的mode2直接判成自动轮询，因为手动也发相同包。

源码原问题：C41931根本未进入Map玩法入口；C33936先查101..103的技能映射，导致op1拒绝；源神服务器自动列表默认三招全开，未收到某技能设置也主动选技；mode0只清QueuedAction，没有清Forced和未提交的Cast切片。距离跟随仅按速度/碰撞推进，缺少主人距离上限及超距拉回；NoAttack/NoMagic同时停止跟随。

## 当前证据与映射

远程192.168.1.9:13336/mcp先预检，identity再次确认模块game.bin、base0x140000000、SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。输出在`work/exports/18.0.1.58_21b311448cd9/eidolon-ai-controls-20261018/`，read1..11分别保留身份、发送/虚表/注册/body/按钮分支。最初uv临时目录拒绝发生在请求执行前，改用工作区TEMP后成功；无远程MCP故障或端点切换。read3的列表推导输出地址异常，未据其认定虚表；read4/read8/read9用固定地址逐项读取接续，原异常保留。

- 当前14083ABA0关闭按钮标记调用1403A6680(2,slot)，开启调用(3,slot)后C33936/op1/mode1。
- sender1403A6680对象WORD+8为operation、WORD+10为slot；body writer140385670按两个u16写出。虽然C13189也复用同形writer，这里字段语义顺序不同。
- Zone147/C41931，factory1410C28C0，getter140382F38→14174C3A8；注册14114D972原值0xA3CB，写入14114D98B。完整其它操作枚举没有开放。
- C33936/Zone148维持已核13B布局；0/1自动关/开，2手动或客户端自动轮询。没有伪造一个能区分二者的新mode。

当前规范静态SQLite通过只读查询检索C_Parameter的当前行，未找到已命名的伙伴跟随/传送距离参数；这不能证明官服没有此参数。字段字典、导入、SQL列名均未有新语义确认，本批无数据库迁移。

## 实现与本地策略

Map接C41931/op2防御、op3攻击。状态挂准确角色owner和0..3槽的内存偏好，允许未召唤时先配置，同槽收起/替换继续使用；退出或换图不作为持久偏好保留，不由Game/Archive另写PG。初始攻击姿态为开启是本地初始策略；各技能自动集合初始为空，只有客户端mode1启用。不能把原十账号无按钮配置的自动战斗结果套到新默认值。

C33936/op1/mode1确认攻击姿态；mode2选择准确可见、存活且代次有效的敌方目标，需攻击姿态和有已启用技能。尚无独立普通攻击算法，全部技能关闭时不把op1伪称为成功普攻；104/105仍未开放。普通连携kind4继续C59811公共角色链。

mode0取消该技能QueuedAction、Forced/ForcedTarget和Cast未提交切片，防御取消所有普通宠技待执行切片及手动目标。实际取消复用公共MonsterSkill Cancelled/S63186；已提交HP、效果和已起手CD不退。自动关闭仅约束服务端选技及旧排队，后续明确mode2仍可手动释放该技能；防御拒绝敌向mode2，保留友方辅助mode2。按协议不能证明其手动/自动来源。客户端按钮已先改变本地标志，不虚构姿态成功包。

实战源神超过`LocalScenePolicy.EidolonRecallDistance=30`场景单位后，取消旧普通动作/目标并回到主人当前位置；同一距离作为主人周围追击界限，避免旧选中远目标反复引出。30是**显式本地候选**，未确认官服阈值，不引用V15。只作用EidolonOwner的真实源神，不给职业召唤/陷阱套距离白名单。主人与宠物预约、退休、存活及原代次照旧；出场动作和连携持有期间不抢动作。NoMove、浮空、已有强制位移、无碰撞或无安全落点则延后；单NoAttack/NoMagic仍允许合法跟随。

落点先量化到当前S44113的1/16精度并检查碰撞/坐标范围；传送不执行穿墙步行线段检查。准确源神actor/incarnation不变，更新权威位置、静止PatrolMotion与MovementStopSequence，复用RecordWorldEffect公共有序journal的AuthoritativeRelocation标记，通过既有mode101权威定位发布；新AOI观察者直接出生在最终位置，不移除重生、不重播出场、不另造移动速度/技能/效果。记录`eidolon follow recall`含准确actor/owner代次、起止和本地阈值。

## 必要检查、运行与待测

两次生产增量构建分别保留build-services.log与build-services-final.log：第二次纳入审阅后追击界限及公共journal收口，最终0警告/0错误。未编译测试项目；11修改源码的server:reuse:check通过（reuse-source.log），没有运行全量检查/新数据库探针/玩法回归或创建夹具。RMI台账与模块正文同步；本批不提交整个共享工作区。

首次完整复制后启动失败：新增RMI147 evidence误加加载器不支持的rawDirectory，缺少其必需Addresses，Game的RmiCatalog.Load严格反序列化拒绝，Map等待Game配置超时，Gateway未启动。原deploy.log、fleet-start-failed.json、service-manager failure-1539244472596-baf6d22fa45b4a77bfece94025a0bd6b.json与原进程日志均保留。删除非法字段并补规范addresses，未放宽加载器；直接调用实际生产RmiCatalog.Load最小复现确认218条（含EidolonAttackStance）成功，rmi-loader-repro.log。首次PowerShell调用把null转为空串误触expectedMapHash门，改用NullString传真实null后成功，不能视作第二个业务故障。JSON由运行时从工作区读入，无需重新编译。仅通过公共dev-stop准确停止失败的Map/Game，再up all恢复依赖，不重复构建/复制和重启已Ready的Archive/Login。

最终健康核对：archive PID14932、login PID10280、game PID6232、map PID45456、gateway PID35552，均authenticated/Ready，Pending与Unresolved均0，各运行build hash与最新完整构建相等；6545..6548由当前Gateway监听。43项deps.json实际引用副本/17种程序集无跨服务哈希分歧，未把目录内不被引用的旧兼容DLL当成已加载依赖。证据为fleet-after-update.json和dependency-health-check.json；原失败不回填为成功。发布前重新核实实际五服务，原批次PID已变化，未沿用旧PID；使用公共dev-stop/完整复制/启动和健康核对，不按名字杀进程、不删除owner/业务根/Committed回执，不动GM、客户端或IDA。

待集中实测：真实客户端防御→攻击/右键目标；逐项关闭三技及关闭发生在排队/已起手/多切片中；关闭后手动mode2；同槽收起/替换与不同槽偏好；30内走路/超距回传/远目标不重追；墙边、碰撞失效、NoMove/NoMagic/浮空及强制位移；出场/连携持有/取消/死亡/迁图/断线；双观察者AOI/迟到包和旧代次拒绝。协议驱动集中战斗应先显式配置姿态和101..103所需自动项。源神自动关闭/姿态、拉回图形、真实伤害及客户端接受本批未验，不以构建或端口健康代替。
