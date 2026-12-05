# 盾墙 CUT9-001 观察窗口修复 2026-10-18

原件 `work/logs/20261018/shield-line-cut9-001/` 保留；逐文件 SHA、完整基线与真实输入保存在 `work/tmp/shield-line-cut9-001-readonly-audit.json`。本轮前后正常释放，剑盾2962和小竖琴2963均进入第18代后 Confirmed；fleet事实由总负责人原件另行核对。本次只改本模块测试窗口，未修改生产、部署或运行真实账号。

首次开战基线为盾66,331/66,331、琴51,690/51,690。自然61103的58046 cast5在真实 origin `(512.8125,651.875)`、aim `(521.0625,651.875)` 同一条线上命中前盾 `(516.0625,651.875)` 和后琴 `(521.0625,651.875)`；前盾本人结果3,822与本人HP-3,822，后琴本人结果4,698与本人HP-4,698，原测试 baseline 确实通过。未完成部分不能抹去这条已取得的基线，也不能由此宣布盾墙阻挡通过。

随后51406请求 `89A0CEC8000000000000` 于 `2026-10-18T04:59:13.097983+08:00` 发送。此时盾仍62,509/66,331、琴46,992/51,690，未死亡。测试只观察701.4092毫秒，receipt 为 `Accepted=false/Rejected=false/Actions0/Failures0/Cancellations0`，却用笼统“rejected/cancelled”退出。Map `04:59:14.1399682` 在该角色 `presentation-lost` 后明确记录51406实际 pending cast2取消，source与target均 `0x00000B92`，reason为 `skill-cancellation-cause-unclassified`。该链说明实际计划已存在、短观察后正常断线截断了它；尚不能证明原生准入拒绝、死亡或正式51123/7014已提交。

最小修复只在 `FiveServiceLiveProtocolTests.ShieldLine.cs`：由真实角色 Appearance 选模型、当前技能定义选动作，读取完整当前 Motion hit/end、公共 hit expansion 和独立 cast gate；一次真实输入的观测改为三者最大值加1500毫秒本地发布/传输余量，setup记录模型和资源SHA。余量不改变51123期限，也不允许重新发同一输入。明确拒包/失败/取消仍失败；没有成功Ack且没有显式拒绝/取消的窗口单列 `observation-incomplete`。baseline、active、expired全部几何/HP/typed实例门和自然20% AI概率保留。

冻结测试 SHA `C647E6E6822B47207FDEEB00426416E0F0BC43083E798909FED0FA7E7C106264`。本次仅 `git diff --check`，按总负责人要求未自行编译或运行，待统一必要测试构建与真实复验。C9-001 的 active51123作用、准确7014后排排除及到期恢复受击仍未验收。
