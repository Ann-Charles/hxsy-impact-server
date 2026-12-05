# 剩余职业原生序列尾窗观察

2026-10-19，独立测试驱动节点；没有修改server、构建、运行、PG或服务。进行中的049及后续使用旧harness的真实批次不回填本能力。

新增可选`HXSY_REMAINING_TAIL_OBSERVE_MS`，缺省/0不启动，正值1..90000毫秒。仅允许一个真实持久职业、ordered-only模式、一个当前Catalog父及其依赖子序列；已有ordered入口继续排除其它resource、repeat、held等混合输入。全部计划步骤必须实际发送并接纳、无Failure/Cancel/输入异常/登记观察丢失，子步骤必须保留真实正值登记证据。缺步骤或前序拒绝只记录`not-started-prior-sequence-incomplete`，不靠尾窗补验。

尾窗在全部序列输入后、清理dummy/Role.Close前运行；现有全局wire观察器仍在同一真实连接上更新状态。新增只观察的Native.Observe复用同一接收循环，不发送、重发、选择目标或写登记/资源/业务状态；不额外读写PG，不制造场景推进。等待分段不超过500毫秒。接收通道关闭、zone wire改变、尾窗收到原生Failure、状态快照异常或捕获缓冲溢出均记录不完整并按现有finally关闭/释放；失败不转成生命周期成功。

证据文件`tail-observation-<character>.json`记录实际起止Stopwatch/UTC、实际经过时长、前后CasterNativeState/BossHealth、每个真实目标的可空HP/MaxHP、实际完整登记快照，以及所有收到包的逐opcode计数、原始帧和丢失数。快照各有自己的采集时间，不能视为原子服务端视图。原始帧最多16384，超过会明确计数并中断；正常无帧的安静窗口也不能证明效果撤销。没有state轮询替代原生移除帧，已广告到期的图标仍须实际Remove/登记撤销证据判断。

setup写入配置时长，matrix及complete列出尾窗状态；原技能receipt、请求覆盖和失败分类不因尾窗改变。没有新入包、持久真值或借登记。

源核炮600t模式的后续示例：选择真实源核炮职业，`HXSY_REMAINING_INPUT_SEQUENCE=52347:grants`（右分支用实际52348），`HXSY_REMAINING_INPUT_SEQUENCE_ONLY=1`，每步`HXSY_REMAINING_OBSERVE_MS=4000`，独立尾窗`HXSY_REMAINING_TAIL_OBSERVE_MS=65000`。父及三个临时子实际成功后才启动额外65秒，同一连接覆盖父真实加入后60秒以外；仍须核准确Buff/临时登记/属性及End移除，不以理论4+12+65秒替代实际起止和原生清理帧。父或任一子失败则本例不能宣布模式通过。

本节点仅轻量差异与静态边界检查，未编译、未真实运行。待集中核准：默认0、合法65秒、父拒绝/子缺登记、连接中断、帧溢出、实际60秒End/临时替换撤销及观测后Confirmed释放。
