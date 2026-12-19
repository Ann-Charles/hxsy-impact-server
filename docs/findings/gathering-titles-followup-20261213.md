# 采集后业务阻塞与历史称号补发

## 本次用户反馈

用户确认Lv11传单任务、空中R续飞已可用。纳维亚香草丛采集后模型消失、没有奖励，随后传送阵使用卡和返回登录均无响应；称号列表仍为空。保留“用户验证前不推送GitHub”的限制。

## 原因与修复

原Game实例`0f7adfe2f66b4ace892faaf1289d7013`的自然奖励源`ff2a30e9ed33829d18d77f28de912c79`在Map准备阶段被拒绝：`Map combat requires its Game-qualified permanent attribute baseline.`。后续重试复用同一失败来源，原角色的自然奖励/退出前缀无法收口。原始日志和部署前状态保留在`work/logs/20261213/services/`、`work/gather-followup-before.json`、`work/gather-title-before-deploy.json`，没有清除owner或伪造共同完成。

严格存储回执缺少typed inventory patch时，现有恢复路径会冷载入Game资产；`AttributeBuildPlan`为JSON忽略的运行输入，冷载入后为空。公会创建属于这类改变角色资产的回执，是本批新增的可达路径。`StrictInventoryAsync`现复用`MapWeapons.EnsurePermanentAttributeBaseline`在原角色命令中重新资格化；已有计划直接复用，仅冷owner调用完整装备重建。Map对计划的要求保持原约束，不接纳空计划替代正常战斗基线。

采集经验通知另有独立缺口：`GameRewardProgressBusiness`在没有普通战斗经验时提前返回，而生活采集本就不发普通经验。改为普通经验/技能帧按需发布，采集进度和经验提示独立随共同提案冻结、完成后发布。任务采集仍只发配置任务产物，生活采集仍按既有类别发材料、世界结晶和本地政策每次30采集经验。

`ClientAchievementCatalog.RestoreEarned`依据当前C_Achievement类型1、单任务目标1、需求次数1和角色真实Completed任务记录补发成就；重复任务次数型目标8不能由Completed集合证明，不补发。已存在成就记录缺少对应称号时修复称号集合而保留原时间/积分。登录资格化和公共任务目标刷新均复用同一catalog；新完成任务的成就增量和称号集合在同一公共提案发布。历史补发时间记录为实际补发时间，不冒称恢复了旧的完成时刻。

当前角色有32条已完成任务，读取资料可补成就1「踏出命运的旅程」和称号1「启源使者」，依据任务3257完成。实现不按该ID建立成功例外，不解锁未有历史依据的趣事/击杀/重复次数成就，也不把角色99级当成完成所有主线。个人称号佩戴及属性贡献仍待接入。

## 定向验证与运行

- 只读真实角色1的profile、库存、Completed记录，不创建账号/夹具、不写PG。最小复现确认冷JSON计划丢失、完整装备重建后Map获得39项属性来源；历史成就/称号补发幂等、缺称号修复不改变已完成记录。
- 当前Data纳维亚香草丛41128的纯奖励提案入材料/结晶、增加30采集经验、重复死亡不重复发奖；仅采集经验的提案能输出S51556及一条经验通知，不发普通战斗经验/新技能帧。原任务龙牙草49240仍只入35322，准备与完成均不入战斗。最小复现日志`work/gather-title-repro.log`；它不是客户端实机通过。
- 必要五服务增量编译0警告/0错误，7个修改服务端文件复用轻检通过。日志`work/gather-title-build.log`、`work/gather-title-reuse.log`，未运行全量回归、未改客户端、未执行DDL。
- 公共管理器dev-stop/完整复制/build pins/启动/健康核对完成；旧故障实例登记crash-retired，未伪造SafelyStopped或业务Committed。五服务Ready且认证，Pending/Unresolved均0，6545–6548监听；`work/gather-title-deploy.log`、`work/gather-title-after.json`记录真实结果。构建1,377,196,319字节，低于5GB。
- 没有为此前未共同完成的那次采集伪造补偿回执；重启后可重新采集。近期未保存普通内存结果按现有开发态重启约定处理。Git索引未变，未暂存、提交或推送。

待实机：完全退出旧客户端后重开，采集纳维亚香草丛检查材料/世界结晶/经验，再用传送阵使用卡并返回登录；检查启源使者称号出现、重登保持；后续严格存储操作后再采集不能再丢失基线。恢复后的原生操作和持久重登须用户确认，不以服务Ready代替。
