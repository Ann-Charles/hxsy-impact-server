# 任务主表字段语义与物理改名（2026-10-11）

后续结果见[续追与正式列名迁移](quest-field-semantics-continued-20261011.md)：首批后又新增主表7列及相关表41列，主表待确认列从18降为11。下文保留首批结果。

用户要求先澄清任务字段，不继续扩充任务执行能力。本批范围为当前 Impact .58 的 C_Mission.ini 全30列；其它任务分类表和文本表未据名称推测字段。

## 当前样本与证据

- 模块 game.bin，基址 `0x140000000`，SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- packageindex SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
- C_Mission.ini V.3 / 30列 / 3391行，SHA-256 `47c1e0726f7f0eabf9c2e0d33d10ada3a607edb650de24d7c6116191cf3696a0`。
- 开始执行 `uv run --frozen task ida:check`；MCP13336的server_health确认game.bin/输入路径，py_eval读取输入完整哈希。全部原始结果在 `work/exports/18.0.1.58_21b311448cd9/quest-field-semantics-20261011/`。
- 解析器 VA `0x141215740` / RVA `0x1215740`；转换器 VA `0x14120BEA0` / RVA `0x120BEA0`。`full-parsers.json`保留完整读取结果，不能以decompile默认500行截断版本替代完整转换器。
- UI调用链 `140924D90 → 1409254B0 → 140E3E460`；NPC呈现 `140E3AD20`；名称呈现 `140E38DD0`。NPC生物lookup `1411D9560`在manager+7744查原始生物键。
- 本批完全依据Impact，未使用V15给当前列命名。后续对白lookup查询时13336握手超时，停止依赖IDA的操作；不以UI或IDA数据库绕过。现有返回已足以支持下列10列改名。

## 已确认并改名

序号从1开始，SQL保留原始TEXT；`_raw`表示不把空值、负值、宏参数或分隔符强制转换成新业务值。已有第1列client_key及第3列name_base继续保留。

| 原列 | 新SQL列名 | 含义及当前消费证据 |
| --- | --- | --- |
| 10 | accept_npc_id_raw | 接取NPC模板引用；临时DWORD+136 → runtime WORD+128；140E3AD20接取分支用virtual1520查生物；解析器建立接取NPC索引 |
| 12 | accept_condition_script_raw | 接取条件脚本；临时string+144；转换器明确AcceptCondition标签，拆分#/:到runtime+264 |
| 13 | accept_dialogue_id_raw | 接取阶段对白引用；临时+176 → runtime+136；140E3E460在runtime+132非零、窗口状态1时选择；关联当前C_Dialogue原始键 |
| 15 | accept_command_script_raw | 接取命令脚本；临时string+184；AcceptCommand标签，调用141294C20形成runtime+288 |
| 16 | finish_condition_script_raw | 完成目标脚本；临时string+216；FinishCondition标签，拆分后保留runtime+544；后续141216B60/14120B9A0编译目标 |
| 17 | turn_in_npc_id_raw | 交付NPC模板引用；临时DWORD+248 → runtime WORD+432；140E3AD20交付分支用virtual1520查生物；解析器建立交付NPC索引 |
| 19 | ongoing_dialogue_id_raw | 进行中/交付窗口对白引用；临时+256 → runtime+440；窗口状态2/3选用 |
| 20 | reward_command_script_raw | 奖励命令脚本；临时string+264；RewardCommand/FinishRewardCommand标签，141294C20形成runtime+616 |
| 21 | completed_dialogue_id_raw | 完成窗口对白引用；临时+296 → runtime+444；窗口状态4选用 |
| 24 | default_dialogue_id_raw | 默认对白/任务说明引用；临时+408 → runtime+140；runtime+132为零时各窗口阶段共同选用，不命名为仅任务日志字段 |

对白分支是当前客户端窗口状态，不能据其编号解释角色持久化QuestStatus。特别是窗口状态4为收尾，角色任务交付状态为1。四阶段脚本命名不代表每种内部宏已实现。
NPC引用属于原始生物模板ID，不是场景布置key或网络actorId。客户端转换器压为WORD，不改动库中的原始TEXT，也不静默截断服务端输入。

## 仅布局确认、仍待验证

18列保留field_XXX。每列布局和缺口同步写入field_dictionary，不把猜测当confirmed。

| 原列 | 临时记录布局 | 待补的消费证据 |
| --- | --- | --- |
| 2 | string+8 | 图标/资源引用选择路径 |
| 4 | BYTE+80 → runtime WORD+120 | 等级/分类的实际读取路径 |
| 5 | DWORD+84 → runtime+72 | 任务类别枚举；转换器值5/6分支不足以确认全枚举 |
| 6 | DWORD+92 → runtime+80 | flags整体语义；mask0x08控制复合字段及接取UI |
| 7 | BYTE+96 / WORD+98 | 分号复合字段的周期/时间/重复含义 |
| 8 | DWORD+100 | mask0x08控制的复合字段含义 |
| 9 | string+104 → runtime+88 | 分组/类别显示消费 |
| 11 | DWORD+140 → runtime+132 | virtual776引用的目标资料与接取NPC关联方式 |
| 14 | DWORD+368 → runtime+144 | 对话/选项消费 |
| 18 | DWORD+252 → runtime+436 | virtual776引用的目标资料与交付NPC关联方式 |
| 22 | DWORD+372 → runtime+448 | 对话/选项消费 |
| 23 | string+304 | 无直接转换器消费；不能凭个别内容命名为可选奖励 |
| 25 | DWORD+40 → runtime+1024 | 当前全部空值，缺消费者 |
| 26 | localized string+376 | 提示/追踪文本实际显示路径 |
| 27 | WORD+412 | WORD布局之外的业务消费 |
| 28 | WORD+414 → runtime+1032 | 实际消费者；不能凭0/1值猜布尔含义 |
| 29 | DWORD+416 | 141217130按context+8位索引检查；context含义未知，当前全部0 |
| 30 | string+424 | 引用关系与消费者 |

## 实现与验证

- ClientMissionFieldEvidence注册10个语义名、全30列状态/布局/缺口以及当前样本哈希。
- 复用ClientSemanticFieldNames.RefreshSources的来源payload重算、事务内DDL及字典更新；只处理C_Mission.ini。冲突、不完整字典或不同样本均拒绝，不能留下部分迁移。
- ClientResourceImporter新导入也使用同一映射。ClientResourceCatalog继续按字典原序号恢复30字段；QuestDefinition使用QuestSourceColumns具名序号，脚本文本与运行语义不变。
- 定向入口 `uv run --frozen task server:quest:fields:check`：新库导入、3391行原始值/原始键保持、旧匿名列迁移、幂等、错误哈希、后列冲突回滚，以及直接受影响任务事务。
- 通用语义字段夹具补入C_Mission来源，保持其它模块在途变更。没有运行全量检查。

## 交付结果

2026-10-11 18:18规范库事务提交10个物理改名，字典30行全部更新。现为1个source_key、11个confirmed（含已有名称）、18个unverified；已确认匿名列为0。

3391行（含库内ID、source_id、source_row、原始client_key及30字段）的迁移前后SHA-256均为 `65f6d15ca809848b18eb9642d826bba1d80068e8bf2e424262be819ab3522e34`；归档payload哈希仍为上述C_Mission哈希。`missions`视图读取3234的接取/交付NPC分别为10219/10213。

4组定向验证全部通过，4个修改服务端文件的`server:reuse:check --database`通过。定向构建0警告/错误。日志 `work/logs/20261011/quest-fields-check.log`，迁移日志 `quest-fields-migration.log`；前后字典、DDL与行摘要在本批原始证据目录的before/after-migration.json。

共享client-data-tools构建目录被另一工具进程占用，未终止该进程或覆盖其DLL；改用独立`work/build/quest-fields-tools/`完成定向构建，登记`client:quest:fields:rename`入口。常规工具入口仍为client:fields:rename。未恢复后续业务功能接线。

迁移期间核对实际PID和DLL后暂停本地服/GM，随后恢复原运行快照，未部署其它在途代码：服务PID32772、GM PID19404，服务SHA-256 `082111208A00C2E152940DA51DA3C7BB07D0DBDAC8129EEACFF6151F612A82F1`保持不变。两端均按字段字典投影原序号，不依赖旧匿名SQL列；服务health ready、GM local-resources，两端stderr为空。客户端可重新登录。
