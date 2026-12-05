# 当前Impact武器专精开启条件（2026-10-13）

本文保存首次条件研究的结果；后续18列字段及业务已接线，当前状态见
[专精实现与缺口](weapon-expert-integration-20261013.md)，下文首次调查的“未接线”不是最新实现状态。

## 已确认

武器专精主页面的角色等级门槛为 **5级**：
`C_Parameter.ini`原始client_key1166／numeric_value_raw=5。
当前客户端`140CACCC0`读取参数1166，与角色`1403E2310()+12`等级比较，
达到后显示主页面背景及Page1Components，隐藏左右两块等级锁。
构造器`140CACF50`确认窗口+512/+520为Static/BG和Static1/BG1，
+528/+552为Static/Lock和Static1/Lock；不能把同窗口另一页的任务条件当作主页面条件。

**源神注魂页**另需完成主线 **3251「Lv10.受伤的猎手」**：
`C_Parameter.ini`client_key1173／numeric_value_raw=3251。
`140CB2840`读取该参数，在当前角色任务状态树中查原任务ID，要求状态值1；
未满足时禁用窗口+648组件，并设置T_TextIndex_cn原key11202提示：
“需完成「Lv10.受伤的猎手」后开启”。参数为0时该函数直接放行。
已由`140CACF50`确认+648是 **/Page2**，文本key10259为“源神注魂”，
不是主专精选择按钮；初始化还检查功能开关170是否显示此页。
Page3是武器宝玉（文本10287），另受功能开关171控制，不在本次完整条件结论内。

3251当前任务标题虽含Lv10，任务接纳脚本实际是前置3250完成，
本次不据标题推断另一个硬编码10级判断。
任务奖励包含RewardAddElf4，与源神相关；没有专精主页面的显式开启命令。

## 证据与范围

开始先读README及目录规划，资料使用只读SQLite MCP，确认表、字段字典与来源后查询原client_key。
规范库`work/runtime/sqlite/impact_client_18_0_1_58.db`：
game.bin SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，
资源索引SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
当前C_WeaponExpert已入库66行／18列，字段语义大部分仍未确认，本批没有改名或据样例推断整表布局。

IDA按要求先执行`uv run --frozen task ida:check`，13336握手正常，并核对上述game.bin输入哈希。
本机默认uv缓存／TEMP访问被拒，改用该调用进程的workspace work/cache/uv与work/tmp/uv-session后doctor及ida:check正常；未改系统设置。
MCP原件`work/exports/weapon-expert-opening-20261013/`：
`140CACCC0.json`、`140CB2840.json`、`page-identities.json`、`main-locked-components.json`。
所有地址仅适用于当前Impact样本，没有使用V15或旧版开启等级作为证据。

源码只读核对：当前有相关静态定义，但未找到武器专精选择、专精经验／等级、点数配置的独立业务接线。
GlobalPropertyPackets当前也未发布源神注魂／宝玉的170／171开关。
等级／任务条件达成与本地服完整功能实现需分别判断。

本次是条件研究，没有改服务端实现、静态库或运行副本，没有编译／回归测试。
待集中测试：主页面4／5级锁切换；Page2任务3251未完成／完成及开关170；
本地专精状态及相关请求接入后再检查初始页面、选择、经验、点数和重登恢复。
