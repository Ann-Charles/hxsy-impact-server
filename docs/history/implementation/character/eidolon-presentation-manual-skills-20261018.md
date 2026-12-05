# 源神出生身份、出场演出与手动技能修复

## 问题与范围

用户实机反馈：选择千玉后，场景演员显示“伙伴能力”，无出场动作/台词，技能点击没有反应。本批修复出生资料身份、增加资源限定的出场问候、接通三组基础技能命令和源神冷却发布。保留模板63500及已有成长、资产共同完成、自动战斗和退休链；不能据此宣布63500/63499的官服主副宠用途全部确认。

改写前模块正文明确记录“独立普通攻击、手动技能与连携尚未接通”。本批只推进手动基础技能，独立普攻/连携继续未支持。旧协议研究、来源标签和先前实战结果均保留，不把旧自动技能正伤当作本次手动点击验收。

## 当前证据

样本为 Impact18.0.1.58，game.bin SHA256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`，base `0x140000000`；资源索引SHA256 `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997`。本批已执行Impact预检/identity，使用远程 `192.168.1.9:13336/mcp`；下列VA只适用于本样本，没有新增V15研究或移植。

原始只读查询保留在 `work/exports/18.0.1.58_21b311448cd9/eidolon-presentation-20261018/`。

| 项目 | 当前证据与限制 |
| --- | --- |
| 出生身份 | S36124 →140425CE0 →14045A9C0，特殊63499/63500从消息对象+164查PartnerData并写actor+936，之后14045E080初始化模型、14045F200设置名称。原生产者该固定DWORD一直写0；本批传真实C_Partner client_id，包含AOI补出生。 |
| 千玉资源 | C_Partner/7原3为M979011，当前模型m979；原60..62三组首项41253/41254/41255。原列映射仍分别保留各自证据状态，原81及82..91不当成已确认出场台词。 |
| 问候动作 | 原生问候UI14084EBF0使用52；当前m979 KFM action52指向M979_trigger02.kf，Motion end=2.5s，m1键带m979t011.ogg。把问候用于场景出生是显式本地演出策略，不声称已恢复官服召唤脚本。 |
| 动作出口 | S25361 Zone620/factory1410E61D0，reader14112A4B0，dispatch141170D00 →主bridge1414C4BD0+952 →140410300 →14045F120；u32演员/u16动作。复用现有公共出口。 |
| 无效候选排除 | 旧标签ElfPetAction的S43083当前dispatch进入空虚函数，S8438对应槽同样为空；不因旧名称发送这两包。63499和63500在出生/通知消费者有不同分支，本批不靠标签互换模板。 |
| 技能入包 | C33936 Zone148/factory1410C7B90，注册14114D9B8写wire0x8490到14174C3AC；toolbar140841570 →1404F1760 →sender1403AC2B0，writer140388AF0。body=u16槽/u16操作/u32目标/u32模式/u8客户端状态，13B。 |
| 操作与模式 | toolbar slot1..5映射101..105，slot6映射1；14083E640确认mode0/1关闭/开启自动选择，mode2实际施放，客户端自动轮询也使用2。当前只接101..103到C_Partner原60..62基础组；104/105、攻击命令1等保留可定位拒绝。 |
| 冷却 | S3098 Zone647/factory1410E7560，注册1411544ED，reader141138AC0，dispatch141170EE0 →战斗bridge+176 →140436670。body=u16技能/u32剩余十分秒/u8伙伴标记/u8清旧标记。伙伴标记正值选择namespace3并刷新源神工具栏；S3857固定namespace0，不能替代。 |

其中 `manual-register-and-action-index.json`、`native-action-and-command-modes.json`、`motion-and-cooldown-exact-handlers.json`、`eidolon-cooldown-current-codec.json`、`eidolon-cooldown-body-reader.json`保留本次闭合链。

## 实现

Game资产/账号占用仍走原C13189共同操作；出生发布只补源神client_id。出场演出在真实Finalize/Release揭示时开始，时长来自当前模型Motion end；动作窗口内不推进源神跟随/施法，迟到AOI在窗口结束后不重播问候。客户端按自身动作音轨播放语音，服务端没有合成文本、单独重播音频或伪造泡泡台词。缺模型/动作/end保留GreetingIssue诊断，其他合法召唤能力不因此被抹除。

C33936在Map原生准入和场景调度中接入Combat(false)，不进入Game资产写入或Archive事务。槽位来自当前真实出战实例；客户端末尾状态仅记录，不授予出战身份。mode0/1只改变该实例的自动选择，原有默认三组自动轮转保留为本地策略，暂不持久化。mode2须核对活owner/出战槽/真实演员、控制、目标可见、单技能/共享组冷却及参与者预约；辅助技能按自身/同队/主人目标规则处理。普通三组保持原始组号到操作号的映射，不把空组压紧后错位。

接受只表示排队；原OwnedSummon执行器再次核对冷却、目标准确incarnation、距离与碰撞，随后产生实际Started/CutCommitted、根效果及HP。已起手的cast固定原目标，不随玩家换选或后到命令改绑；失效目标清除相应排队。公共自动动作也复用同一冷却准入。真正Started后才向准确owner发布S3098，时长扣除事件到发布的实际延迟；动作/结果继续复用S47988/S53742等公共战斗出口。

## 检查与待集中测试

必要Map增量编译通过；最终五服务生产依赖图构建0警告/0错误，16个修改服务端文件的`server:reuse:check --files`通过，没有执行全量检查。新增C33936截断/尾随拒绝与S3098独立线格式断言，按开发期约定没有编译或执行测试项目。

通过公共`local_services.ps1 -Mode deploy -Target all`执行准确目标dev-stop、完整构建/依赖复制及启动，原进程退出/crash-retired证据保留，不改写为SafelyStopped。发布后五服务认证Ready、四端口6545..6548由准确Gateway进程监听，健康快照各队列Pending/Unresolved均0。源神模块没有手动清owner、回执、账号或角色数据，也没有数据库结构升级。

运行快照Map的Core SHA256 `ad508b7473144a2e`（此前缀，完整值见manifest）、Protocol `6e48c14ec7826ad7`含本批命令、出生动作及伙伴冷却元数据。五宿主目录共有47份Impact程序集文件；首次按所有同名文件比较发现Archive旧Impact.Login.dll不同，记录在`runtime-dependencies-initial.json`。进一步核对各宿主实际`.deps.json`，该文件及另三份兼容程序集是未引用残留：实际依赖清单43份/17种程序集，同名哈希均一致，见`runtime-dependencies.json`。保留初次差异，不删除残留、不为无效依赖反复重启。随后共享work/build出现其他更新，其哈希不冒充本次运行快照或本批验收；本次未因此重复部署。

本批构建、复用检查、部署日志及发布前后健康分别保留`build-services.log`、`reuse-check.log`、`deploy-services.log`、`fleet-before-update.json`和`fleet-after-update.json`。这些证明源码可构建及开发服务接入，不证明客户端技能/演出已验收。

待集中实机：千玉名称/外形与owner关联；新召唤动作52及语音是否完整且只播放一次；三项按钮逐项施放、禁用/启用自动、技能转圈；对怪物实际正伤与等值HP、辅助效果和范围；施放中换选不改cast、失效目标/冷却拒绝、收起/替换后旧命令不作用新宠、其他玩家AOI及重登。连携、独立普攻、熟练度后续成员、全部官服限制和字幕泡泡未由本批实现或验收。
