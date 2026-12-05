# 当前菜单退出倒计时与回到角色选择

适用Impact `18.0.1.58`，`game.bin` SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，image base `0x140000000`。正文偏移不含消息ID；多字节数值按已核codec解释，未知字段/枚举不扩大命名。

本页维护当前线格式和消费者边界。实现职责与成功范围见[模块说明](../modules/accounts.md)，运行、测试和实机分别见[模块状态](../project/status.md)。新IDA查询使用[当前LAN端点](../project/ida-mcp-endpoints.md)，历史端点/样本不回填。

## 样本与证据

模块 `game.bin`，Impact `18.0.1.58`，image base `0x140000000`，SHA-256：
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
下文地址均为该样本 VA，RVA=VA−image base。分析前执行 `uv run --frozen task ida:check`，通过 `历史MCP端点127.0.0.1:13336` 核对实际模块、完整哈希与基址。

原始输出分别位于 `work/exports/18.0.1.58_21b311448cd9/session-exit-rmi-20261009/` 与 `session-exit-return-ui-20261009/`。后者 phase13–27 闭合倒计时链，phase5–12 闭合连接身份、S23181 和 HUD 清理分支。详见[研究与纠正记录](../history/implementation/character/session-exit-rmi-20261009.md)。本协议没有用 V15 地址、消息编号或字段布局充当当前证据。

## 已确认：当前线格式

正文长度不包含两字节消息 ID；所有本地读取器检查 EOF。

| 注册身份 / 消息 | 正文 | 当前消费与范围 |
| --- | --- | --- |
| Zone ordinal29 / C25499 | u32 Field8 + u8 Operation + u32 Field16，9字节 | 两项菜单都发送自身资料 DWORD+152、1、FFFFFFFF；Type2 为频道选择，另有参数与流程 |
| Zone ordinal472 / S41293 | u16 Field32，2字节 | 回调忽略该字段，触发 OptionMenu event166，再触发 LogoutWnd 倒计时；本地发送0仅是候选值 |
| Zone ordinal33 / C45423 | 空正文 | 客户端取消退出准备；本地回复 S23117 恢复等待状态 |
| Zone ordinal471 / S23117 | 空正文 | 清 actor 本地等待位，隐藏 LogoutWnd |
| Zone ordinal34 / C80 | u16 归一化 bool，2字节 | false=菜单退出到期确认，true=频道切换；本地只接入 false |
| World ordinal95 / S23181 | u16 Field32 + u32 Field36 + u16 Field40 + u16 Field42 + u16 Field44，12字节 | Field42=0 进入场景/HUD/Zone清理分支；其余完整迁移语义未恢复 |
| World ordinal60 / S60647 | 既有角色列表及能力结构 | stage0 重建列表，stage2 完成及角色界面处理，见[角色列表协议](login-characters.md) |

C25499 的 Field8 生产来源已确认，但不扩大命名为通用角色ID或授权字段。菜单 `140610BE0` 写本地标志 `141F5DFBA=0`（选人），`140611410` 写1（登录界面）；两者网络正文相同。服务端不能从 Type1 正文区别这两项菜单。flag1 的 Native_Login、SDK、重新鉴权与续票仍在本轮范围外。

## 已确认：倒计时生产与取消链

```text
菜单按钮点击 1406104A0 → 140610BE0
  → 14038DF80 → C25499，actor 等待位=1
S41293 → 14116D880 → primary UI slot288 / 140412C20
  → OptionMenu event166 / 140610060
  → LogoutWnd event166 → event1001 / 14060F9E0
  → deadline = globalNow + 11.0
LogoutWnd tick 140610930
  → remaining=max(deadline-now,0)，界面显示 int(remaining)
  → remaining==0.0 时 14038FBC0 → C80(false)
取消 14038DD80 → C45423
S23117 → 14116D850 → primary slot280 / 140412B90
  → actor 等待位=0，LogoutWnd event1002
```

原生 deadline 在 `14060FF71` 加 **11.0**，界面按整数截断显示，因此可能从10开始显示；发送 C80 的判断是浮点剩余值等于0，不能写成“显示0便发送”。C80 对象 byte+8 经 `1403885E8 → 141022E40` 写为 **两字节**归一化 bool；不是单字节正文。C45423 的空正文读取器为 `140321CBC`。

客户端 tick 在 actor 状态虚调用非零时隐藏窗口并发送取消。规范资料库 `T_TextIndex_cn.ini` client_key297 明文为“进入战斗，无法登出”，299 为“倒数 %s1 秒”。本地在收到有效移动、攻击、目标技能或跳跃后取消准备；当前客户端完整的“移动→窗口隐藏→取消”路径尚未闭合，不能把本地策略写成原生代码已确认。

OptionMenu 的 `140470C90` 清理部分排队运动/动作状态，尚不足以证明坐下动作或动作ID；本轮没有猜测坐下编号。capability145 控制的立即返回/立即切换按钮走 `14038DE70`，并非 C80 到期分支；默认能力2/133未开放该按钮，本轮未实现其独立请求。S5945 的强制到期分支同样不作为正常倒计时回应。

## 已确认：清场前导与角色列表的职责

S23181 factory `1411849D0`，reader `141190670` 读取上述12字节，dispatch `1411A1380 → primary UI slot184 → 1404188A0`。Field42=0 时调用 `14054CEA0 → 1405849E0` 清理 HUD/UI，清理场景与自身演员，再通过 `14107DF90` 清理 manager+8 的 Zone 连接，清所选角色状态并转换界面阶段。

本地前导 codec 输出 `(worldId,0,mapId,0,0)`。Field32 有当前服务器标识消费者，Field40 与地图字段比较；Field36 在所用零分支未用于自动选人。Field44=0 是所用服务器状态更新分支。该编码是依据当前消费者选择的候选子集，尚无官服退出报文证实必需顺序或所有字段业务名。

S60647 factory `141186100`，reader `141192620`，dispatch `14119B5C0 → primary slot112 → 140418DF0`。stage0 清并存角色列表，stage2 应用能力及角色界面状态。**stage2 清的是 manager+16 的旧 Login 连接，不是 manager+8 的 Zone；角色列表自身没有完成上述 HUD/场景清理。** 所以本地候选在准确原 World 的同一发送序列中先发 S23181，再发 fresh stage0/stage2。

旧材料的 `140418D90` 不作为 S60647 wrapper：fresh MCP 实际归属 `140418C50`，为另一条 Login 错误文本消费。当前正确列表消费者是 `140418DF0`。

## 2026-10-11 自动任务传送分支

S23181采用u16 world/u32 character/u16 map/u16 mode/u16 reserved；mode1（对象+42非零）
进入1404188A0迁移分支。140330C80设置自动选择标志，S60647完成140418DF0读取它并
选择保留角色，申请新Zone票据。服务端仍先完成原World所属的旧Zone清理和新列表，
定向TCP验证无客户端帧的信号唤醒及新票据重进场；原生客户端自动跳转画面待实机。
样本、字段176/1045与当前证据见[任务传送续批](../history/implementation/quests/quest-transfer-eidolon-gender-20261011.md)。


## 五服务会话与切图

正常菜单退出是准备、倒计时、取消/确认两个阶段，不能收到C25499就立即清场。当前客户端11.0秒deadline和两字节C80 bool保持线格式事实；旧10秒最低资格、3秒传输drain只属于注明来源的本地策略，不作官服算法。

Gateway维护准确World/Zone连接代次；Game协调角色退出/选择与保存水位，Map取消/退休准确scene lease并捕获最终状态，Archive保存固定前缀/最终HP后确认归属释放。旧同进程World gate/Zone Dispose顺序保留在归档，不充当跨进程原子性或新旧权威并存许可。

S23181清旧场景/HUD/Zone，S60647 stage0/stage2重建列表；stage2清旧Login连接，不能拿列表替代清场。返回只送准确原World，不发给同账号替代连接。自动任务传送复用公共跨图退休/新票据/到达确认，不能越过共同完成。

旧单进程正常回选人及重入链曾有用户汇总验收，立即清理旧方案的失败原文保留；新的五服务协议/部署/实机分别看当前模块状态。返回登录后的SDK/重新鉴权、立即按钮、频道、坐下动作与未映射迁移模式不随正常菜单链计完成。

## 证据与历史

字段、地址、原始导出及未确认语义保留在本页与[整理前完整记录](../history/snapshots/20261016/protocols/session-exit.18.0.1.58.md)。原失败、旧验证、旧部署、历史实现与当前支持分开保存；本次整理没有重新执行IDA、业务测试或实机验收。
