# 当前REVIVE区域与死亡重登入场解析

## 实际故障与当前来源

真实持久角色5537/2969在S11074自然战斗死亡后，第22轮正常重登入场在S12767之前EOF。Game原诊断为`Entry preparation refused`，root `d4ede74ad1804390b97c93e4d616d867`，栈到`ClientPlayerReviveCatalog.Resolve`和`LocalServer.MapBridge`。该角色仍正常Released/Archive Confirmed；没有清owner、修改HP/位置或跳过死亡资格来恢复登录。原运行证据保留在`work/logs/20261018/quest-holy-city-completion/`的第22轮与`resume-fault-status7.json`，后续运行更新集中引用[本轮部署记录](../../deployments/quest-holy-city-completion-20261018.md)。

规范库身份仍为Impact18.0.1.58，game SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，packageindex SHA-256 `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。S11074.ini SHA-256 `c21e09d8c3aa5b8659b8a0defbade32751fc682a74398c8e09f319d3cc64588a`。

其`revive_area`原行是`1,11,4`，`position`分节为空，`event_area`原4行是`4,138.055,93.7764,66.333,4,4,REVIVE,3.92699,`。原实现错误地取revive_area原2列11查询position。S002同族是`1,11,13`，真正复活几何是REVIVE13；position11用途编号830、XY466.198/437.207，是另外的原生位置，不应因为同号就用来复活。

当前规范库共有900条revive_area，全部3列；889条第三列能关联唯一REVIVE种类几何，余11条缺少关联几何。这个数字仅为原值关系统计，不是角色复活、完整解析或实机通过数；同逻辑键重复、无效键或坐标仍须单独资格检查。原2列880条为11，少量为其他键或-1哨兵。原2/3列字典仍为unverified；未因本地业务映射而改名为confirmed。

## 公共映射与变更范围

`ClientPlayerReviveCatalog`现在把原2列作为既有QuestRevivePoint.NodeId逻辑键，原3列关联独立REVIVE种类的event_area，落点取其有限、可编码XY中心。这是当前同类原值和已有NORMAL关联形状支持的显式服务端候选，不宣称官服选择算法。没有新增地图/角色白名单，也没有绕过正常死亡、入场或复活事务。

本人同地图保存点存在时，必须完整验证该逻辑键的唯一引用及REVIVE几何；未知逻辑键、坏布局、坏引用或重复不偷偷换点，缺失键明确报告missing-saved-revive-reference。没有保存点或保存点属于其他地图时，按源行顺序选择首个完整合格逻辑点；首个只有布局合格但几何无效时继续检查后续候选。没有任何合格点则保留可定位诊断并拒绝。NORMAL/GATEWAY同号属于原生不同种类的几何表，不构成REVIVE歧义；相同REVIVE种类重复仍拒绝。

独立`ClientScenePositionCatalog`仍供真正position业务使用；不凭空发明revive_area的第二种布局，也不在显式REVIVE缺失时回退到碰巧同号position。`LocalServer.MapBridge`及在线PlayerReviveServices沿原公共Resolve入口消费，不新增PG字段/迁移、角色修补或新的资产提交路径。

生产仅修改`ClientPlayerReviveCatalog.cs`；测试新增`FiveServiceLiveProtocolTests.ReviveGeometry.cs`并在Program登记`--player-revive-geometry-proposal`。运行时显式指定`HXSY_REVIVE_EXPECT_ACCOUNT`、`HXSY_REVIVE_EXPECT_CHARACTER`和`HXSY_EXISTING_QUEST_EVIDENCE`。该入口只读实际Released/Confirmed的profile/location，要求当时真实HP0及S11074，以原输入复现；关闭PG读取后才执行分离解析器，不登录或写角色。

同期[怪物范围受击初始化门](../combat/monster-initializing-victims-20261018.md)只涉及玩家受击资格：主目标、圆/线收集和逐切片执行排除尚未ready或正在退休的玩家；已发布玩家的正常Map预约只等待，保留原NextSlice，释放后继续一次。它不改变脚本生物演员职责，也不把本次HP0入场组扩大成活人并发战斗验收。

## 必要验证边界

最小组覆盖本人死后重登输入、Map2/609/613同族、普通position与REVIVE几何区别、错scene、缺失/重复逻辑引用与几何、错误种类、坏布局、NaN及超出编码坐标，另有坏首行/合法次行和显式保存坏点不切换。它不执行真实复活扣物/资产提交、不连接客户端、不将四张地图定义解析当完整玩法验收。

修改文件的生产轻静态检查已通过：1个源码、未改字段语义，`git diff --check`无实质错误。首次uv运行被用户目录cache/Temp权限拒绝，切工作区cache/Temp恢复；检查器拒绝tests文件后按其生产源码范围缩小到Catalog并通过。没有为了轻检构建或运行全量组。

同批唯一私有构建52首次因新Node文件缺少既有Protocol命名空间失败，原日志保留；只补using后的52b零警告零错误（44.82秒）。本Revive最小组实际通过：真实5537/2969 Released/Confirmed、HP0输入，4张规范地图及13项负例，无持久改动。原件为`work/logs/20261018/quest-holy-city-completion/revive-geometry-proposal1.log`。同DLL的Node组另有失败，单独保留并继续定位，不能以本组通过宣称整批或真实重登入场已经通过。生产构建及运行更新尚未完成。
