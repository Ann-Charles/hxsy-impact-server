# 冒险之路现代加点与重置入口修复

2026-10-17。用户反馈选择四个节点、剩余0，点击确定配点保存失败。现场Map日志`work/logs/20261017/services/map/573cb2e662524e91a6aee6ee03cdebf4/stderr.log:42`为角色2807、routeGeneration1、message56332、inputPrefix170，明确拒绝`business handler is not migrated; no success was published`；此前1ec5实例也有同样拒绝。这是现代路由缺口，请求尚未进入Game提案/Archive，不是已经提交后落库失败。旧ZoneSession已有处理器不代表五服务支持。

## 变更与职责

MapGameBusinessMessages增加C56332/C5233，沿冻结真实来源的公共资产通道进入GameMapBridge。新增GameAdventureRoadBusiness复用现行协议与CharacterAdventureRoadStore.PlanMemory：全批验证节点、预算、连通、整组效果，永久来源和重置金币在同一提案中；未知购买效果仍拒绝，不按鞭或节点ID放行。没有新增DB连接/独立事务、同步Flush或保存白名单。

成功发布S52112全量节点和必要金币余额，失败S1978＋原S52112＋定位文字撤销客户端预览。Map安装已有统一属性BuildPlan，保留其实时HP/Buff/职业资源；技能显示继续走公共最终快照出口。节点持久事实由Game保留，Map只收编译来源，后台保存复用Archive普通资产前缀和既有角色排序/防重。未改变Received/Queued与Committed边界。

最小复现额外发现PlanMemory即使整批重放/空重置也会创建新的节点列表，记录相等比较因此误判变更。修复为无节点变化时保留原事实对象；不虚增该项资产版本，也不重复扣重置费用。首个失败日志保留，未通过放宽断言消除故障。

## 验证

- GameHost生产增量编译0警告/0错误。4个生产修改文件server:reuse:check通过，无静态字段确认、无结构迁移或全量检查。
- 独立最小宿主只链接GameAdventureRoadBusinessTests，不编译整个测试项目。使用源码当前ClientResourceIdentity、同一只读f6ca索引规范库和真实Catalog，13级鞭的中心40及截图位置49/58/57/66整批成功，剩余0；无修改原始角色事实；Map/Game路由与非观察通道、S52112全量成功/失败恢复、五个独立来源及Map序列化后中心+3/新节点贡献、Archive节点值序列化边界通过。
- 整批重放不重复变更、重复节点/不连通/超预算/非法包长拒绝；重置资料费用、来源撤销至中心、空重置幂等、金币不足拒绝通过。规划全过程未创建业务DB；没有修改在线角色或PG测试数据。
- 首次最小复现因重放误增版本失败，修复生产PlanMemory后通过。原件`work/tmp/adventure-road-modern-business-20261017/repro-replay-failure.log`，最终repro.log、build-final.log及reuse.log保留同目录。测试已登记主入口，其余历史/模块测试未运行。

未调用IDA或研究V15，沿用已有当前Impact协议/资料映射，既有候选算法未冒称官服。未重启/部署服务。跨进程共同完成、Archive实际Committed/重启恢复、客户端确定/失败预览/重登及Buff/副武组合待集中/实机；内存序列化通过不能写成PG落库通过。修改前正文保存在`docs/history/snapshots/20261017/adventure-road-modern-business/`。
