# GM光效、声音与动作ID测试

后续已补充GM网页“资源与动作”目录及统一HTTP/聊天播放入口，见[目录覆盖与验证](gm-resource-browser-20261010.md)。
下文“没有HTTP表现接口”和“两个对应组”为首次聊天接入时的历史状态，当前短检增加目录第三组。
2026-10-11用户授权更新并重启，正式GM6580及本地游戏服已更新到验证后的固定构建，接口连通；下文未部署为首次源码接入时的历史状态，实机播放仍待验。

2026-10-10完成源码接入，编译及对应加密TCP定向验证通过，未部署本轮源码，实机待验证。
当前Impact18.0.1.58的独立光效消息是**S18972**，独立声音消息是**S39132**。
动作复用S18972的可选动作字段，**要求同时明确一个光效ID**；独立无光效的任意人物动作RMI尚未确认。
完整当前样本SHA-256、地址、字段和排除路径见[协议证据](../../snapshots/20261016/protocols/gm-presentation.18.0.1.58.md)。

## 游戏内命令

| 命令 | 用途 |
| --- | --- |
| `/gm effect 90351 3` | 给自己挂载光效s90351，3秒；秒数可省略，默认3，范围1–30 |
| `/gm sound UI252` | 播放当前声音basename UI252；也接受UI252.ogg |
| `/gm soundstop` | 停止GM预览声音通道 |
| `/gm actions 1` | 分页列出当前体型模型的动作ID、KF文件、序列号，每页8项 |
| `/gm action 动作ID 90351 1` | 播放动作，并伴随1秒光效s90351；动作ID从上述列表选择 |
| `/gm help` | 查看包括本轮命令在内的游戏内帮助 |

先用`actions`查ID，再测试`action`，观察并记录ID对应表现。光效时长不限制动作时长。
动作ID按KFM原始值选择，序列号仅作资源定位，两者不能互换；不同体型同一个动作ID可能对应不同KF。
模型由当前外观body bits36–37选择`char/g.kfm`、`char/b.kfm`、`char/l.kfm`、`char/s.kfm`，
复用已有hash核对的`ClientResourceCatalog.GetModelActions()`与`ClientModelActionCatalog`。
当前规范库这四个模型各有1150、1150、1138、1138个动作；未新建静态资源副本。

光效ID转成原生`s%05d`资源名，GM允许探索正整数，不因某个已知示例加成功白名单。
声音消息接收资源名，**不是升级消息中的UI声音索引210**；未建立任意数字到声音名的猜测映射。
回执“已发送”只表示发送了原生消息，资源缺失、客户端静音或模型条件不满足时可能无表现。
支持任意当前KFM已有动作，不给动作臆造中文名称；动作自身text keys也可能播放附带效果/声音。

## 实现与验证

对应短检入口：`uv run --frozen task server:gm:presentation:check`，只编译并执行GM及RMI两个对应组。

- 公共聊天入口：`ZoneSession.Gm.cs`，复用C62137与S23855、已持有的operationGate。
- 表现预览：`ZoneSession.GmPresentation.cs`，使用当前认证actor，仅本人连接，入场后存活且脱战才能执行。
- codec：`GmPresentationPackets.cs`，S18972与S39132；动作选择不借移动消息，不更改服务器位置。
- `LocalServer`/`Program`一次创建并向Zone注入当前动作Catalog；本轮没有HTTP GM表现接口。
- `LocalGmCommandTests`覆盖真实加密TCP、资源名规范化/token停止、有限光效与浮点动作字段、
  当前体型分页、非法/额外参数零表现消息、另一连接隔离及profile/背包不变；保留已有HP/复活/物品发放回归。

跨模块处理范围为当前GM聊天、表现codec、动作资料注入及对应测试/协议登记。
最终编译额外修正工作区在途任务`PlayerLevel`验证的short→uint参数类型不匹配，
仅对`short.MaxValue`作显式无损转换，保留原有32767阈值和任务作者逻辑；补充直接任务链定向验证。
没有运行服重启、SQLite游戏状态迁移或全量检查；源码与实际客户端播放结果分开记录。
