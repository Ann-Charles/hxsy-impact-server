# 当前客户端聊天历史容量

2026-10-13，通过Impact IDA MCP13336与只读规范资料库确认：**每个聊天子窗口/分页保留最多100条消息记录**。
战斗文字同样受该上限控制，不会因为一直在线就保留全部历史；长消息折行不改变“消息记录”计数。
不同分类进入同一个分页时共用100条，不是造成伤害100条、受到伤害再100条。
这与服务端每角色64条待发送队列是两个不同的容量。

## 已确认的当前样本与调用链

模块 `game.bin`，Impact18.0.1.58，imagebase `0x140000000`，SHA-256
`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
先执行 `uv run --frozen task ida:check`，13336握手成功，查询实际模块/完整hash/base一致。
本机uv缓存及系统TEMP发生访问拒绝，按工作区约定执行doctor，并仅在命令进程中将UV缓存/TEMP指定到work后检查通过；未绕过MCP。

1. ChannelWnd构造器 `0x1405958A0`，指令 `0x140595D29`将原始资料键1417（0x589）送至GameData虚槽1048，
   `0x140595D34`把AX存入窗口u16+3632（0xE30）。当前GameData vtable `0x1415952E8`的+1048是
   `0x1411DC200`，经+1064 `0x1411DC180`按原始uint32参数键读取record+8 double，再转换整数。
2. 当前规范库 `data_parameter`的`client_key='1417'`、`numeric_value_raw='100'`。
   字段字典已确认numeric_value_raw为C_Parameter原2数值；本次没有给原3未知字段命名。
   来源为`data/db/C_Parameter.ini`，表SHA-256
   `d9dbcb6ee6a39fc888d191c113b9da02a8942288fa6af455abf2ef84ef8fd831`。
   资料库game/packageindex hash分别与当前样本及
   `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`一致；先核对表列、来源布局、字段字典，再查原始键。
3. 消息显示 `0x1405AFBF0`遍历各子窗口，先按+328频道mask及+341启用标志过滤。
   对符合条件的窗口，比较其deque count（+384）与主窗口u16+3632。
   当前count>=100时，先取最旧front，经`0x1405B3EE0`撤销旧UI片段，减少deque计数、推进front，
   `0x140598F40`清理旧文本对象供复用，再把新消息对象追加deque并增加count。
   因此第101条消息进入一个分页时淘汰最早的一条，后续维持最近100条。
4. 战斗分类15/16通过同一`1405AFBF0`进入窗口，没有无限历史的单独存储出口。
   打开哪些经验/物品/系统/伤害分类，决定哪些消息参与该分页的100条容量。

## 清理与待验证边界

`0x1405B7990`会逐条释放该子窗口历史并清空deque/map；窗口删除事件及
子窗口销毁 `0x1405971F0`调用它。ChannelWnd析构 `0x140596440`销毁所有子窗口；
新构造窗口的相关集合为空。已确认的是内存历史随实际窗口删除/销毁清空。

本次没有实机执行普通切图、返回选人和同客户端重登，也没有把这些动作都等同于ChannelWnd销毁；
这些特定生命周期是否保留最后100条仍待验证。但任何不销毁窗口的在线时段也只有最近100条，
不会成为整段会话的无限历史。未修改客户端、服务端或资料库，没有编译、运行测试或部署。

原始IDA查询在`work/exports/impact58_21b311448cd9/chat-retention-20261013/`：
`identity-display.json`、`append-prune.json`、`limit-users.json`、`limit-initialization.json`、
`parameter-clear.json`、`getter-lifecycle.json`、`clear-reset.json`、`reset-callers.json`。
大函数使用有界切片读取；最初查询/终端展示截断处不作完整函数证明，容量判断依据已完整打印的关键分支。
