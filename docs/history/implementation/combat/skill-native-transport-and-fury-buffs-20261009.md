# 当前技能日志传输与怒气图标证据

日期2026-10-09。负责当前普通51501技能从共享日志到原生通知、定时dispatch以及怒气永久图标codec。
业务planner/施法资源/效果消费者整合由主任务负责；本页不将独立codec或短检计为C59811全部完成。

## 来源和当前映射

Impact18.0.1.58模块`F:/AI/hxsy/work/database/gamebin/game.bin`，imagebase140000000，
SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`；
当前packageindex `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
本轮先`uv run --frozen task ida:check`，实际13336 MCP握手后核module/input hash。
原始输出在`work/exports/18.0.1.58_21b311448cd9/targeted-skill-transport-20261009/`。
已授权官服capture为`official-initialization-222611-609`，pcap SHA-256
`7255a9f7664229ba540ac77b5f375a7c9ea2886763311dda8200917512aa0217`；
stream2477 JSONL SHA-256 `ce2abe42db3bed5ce976f013470ece61ea801caa0baf9cb23f5e0a540ab7b777`。

S8941 reader目标在前/来源在后的布局复用[普通结果协议](../../snapshots/20261016/protocols/ordinary-skill-results.md)。
本轮重新MCP核bridge140438860完整路径与target1404D7830可见前缀：反应0回退当前spell+180，
Field57==1只在自身来源且flags400条件文字分支生效。8条官服51501全部0/0/1。
`CurrentSkillResultPresentation`保存ReactionSelector/Field56/Field57；资料catalog只填已观察51501，
51502保持缺口。Started为40994→16863，Cut为8941；伤害不从结果包再写HP。

## 共享场景与连接传输

LocalServer场景timer独立调用`DispatchPlayerTargetSkills()`，与玩家普攻一样由实例提交hit key。
ZoneSceneRuntime从与HP同一次snapshot读取技能journal，使用独立cursor；只接受原source lease，
目标须为已经发送出生的known ID，并仍可见或terminal/retired且incarnation匹配。
先发final-minus-sent S53742，再发技能结果，最后移除terminal目标；没有从raw damage再生成第二个HP包。
新连接以journal边界开始，裁剪历史只同步当前HP，不补放不完整动作。

## 当前 C_Enchant 原列宽度和独立业务语义

当前完整parser14121AFC0旧MCP原件1042行已归档；本轮重新MCP保存1057行完整ctree，
变量名/inline变化不改变字段顺序。原38之前完整四组宏为原10..37，每组kind加六参数。

| 当前原列 | 当前record存储 | 已确认/候选 |
| --- | --- | --- |
| 38 | DWORD+184 | 当前布局已确认；V15 Periodic间隔消费为独立候选，不称duration |
| 39 | WORD+190 | 当前布局已确认；旧互斥组业务由效果代理独立映射 |
| 40 | BYTE+192 | 当前布局已确认；旧优先级业务独立候选 |
| 41 | WORD+188 | 当前布局已确认，完整业务待验证 |
| 42 | string，以1-based slot移出普通macro vector，放入record+304 map | 当前真实parser控制流已确认 |
| 43 | DWORD+320 | 当前布局已确认，具体触发业务由效果代理映射 |
| 44 | BYTE+324 | 当前布局已确认，具体触发概率业务由效果代理映射 |
| 45/46 | DWORD+328/+376 | 当前布局已确认，本次不扩展未知消费 |

当前规范库C_Enchant V.3/63 SHA-256
`a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4`。
复用current-fury-tier-effect-rows.json的规范只读查询：51241..44原38=10、原39=11241；
51244额外原42=3、原43=1、原44=100。第3个宏被移入事件map，不能作为普通Periodic宏全部执行。
不把旧对象偏移当当前布局，不用导出的JSON作运行定义。

## 当前永久怒气图标

详见[Buff协议](../../snapshots/20261016/protocols/buffs.md)新永久分支。同版官服当前四档51241/42/43/44各add4/4/3/1次，
duration=-2永久、group0、stack1、Field58=1、Field60=10、sourceKey自身、flags0/optional0。
替档先Remove旧档再Add新档，安全研究JSON保留身份关系别名；没有输出或复制账号信息或session key。
当前3EB810/4CC4F0完整consumer分别256/337行把wire参数存入effect缓存，定义原38不会替代wire时长。
`BuffPackets.AddPermanent`写-2并要求明确CurrentBuffPresentation输入；有限药水原codec维持原行为。

## 短检查与边界

`dotnet build tests/Impact.Server.Tests/Impact.Server.Tests.csproj --no-restore`成功，0 warnings/errors。
`work/tmp/targeted-skill-transport-smoke/TargetedSkillTransportSmoke.csproj`独立Run通过，
正式入口已注册SharedScenePlayerTargetSkillTests.Run。覆盖：迟到hit相对实际执行时刻，
每次dispatch仅一个cut和完成后不重复；CD相等允许与actor gate严格大于；资源拒绝无start/无gate保留，
callback不可重入；stale source lease/target incarnation/offensive cache；
原生TCP自身lease/他人仅HP、S8941目标来源顺序/显式metadata、terminal退休身份及致死实际HP一次，
迟到新视图不重放；只读规范selector/key0与永久-2字节。
未写账号库、规范库，未重启服务或游戏；技能资格/效果/怒气调度的整体实机反馈仍待主链完成后试用。
