# 法书幽能、虚空技能生成与解放公共链

2026-10-16。用户授权继续研究和实现，明确暂不更新服务端。本轮只读MCP/规范SQLite，修改源码和文档；未启动、停止、重启或复制运行服务，未改业务PG或静态库。

## 样本、来源和原件

| 样本 | 模块 / imagebase | 完整SHA-256 | 实际MCP |
| --- | --- | --- | --- |
| Impact18.0.1.58 | game.bin / `140000000` | `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` | `192.168.1.9:13336/mcp` |
| V15参考 | ZoneServer ELF64 / `400000` | `363784bd678708bfb54c767b7a2eb33e4313e0bb18a4bc28cebec051224bd42f` | `192.168.1.9:13338/mcp` |

均先执行 `uv run --frozen task ida:check`（V15加`--port 13338`），再在同端点读health、模块名、完整输入哈希和base。uv默认cache/TEMP拒绝访问后，只设置本进程 `UV_CACHE_DIR=work/cache/uv`、`TEMP/TMP=work/tmp` 重试，两个MCP预检通过；这不是MCP掉线或绕过。未移动、覆盖或关闭IDA数据库。

原件统一为 `work/exports/book-void-20261016/` 的job、JSON和log；各反编译/汇编保留完整返回和cursor。探索性大函数仅用于定位的分页/窗口不算完整函数还原。V15 `B37590`、`9C4590` 的Hex-Rays失败原文保留，分别以235、187条完整汇编补证；`v15-siphon-hp-vslot.json`确认虚表符号与治疗入口。

规范库为 `work/runtime/sqlite/impact_client_18_0_1_58.db`，dataset与完整game/索引哈希核对；索引SHA为`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。先核source/layout/dictionary/payload存在及列数，再以原始client_key查询，不使用库内自增ID。

| 来源 | 列数 | SHA-256 |
| --- | ---: | --- |
| C_Spell.ini | 87 | `aa94bfb13d93d007ff8e17f672219b970cb560f429656f1a95cff85beaa4bd04` |
| C_Enchant.ini | 63 | `a3573239eb099f00801f26212613ad35fc53e0eae695b09fc05a11cfed5bffb4` |
| C_Parameter.ini | 3 | `d9dbcb6ee6a39fc888d191c113b9da02a8942288fa6af455abf2ef84ef8fd831` |

Spell原32 selector、原80..83变量由既有当前消费者证据具名；本轮没有新确认未知列、改字典/语义列或建平行定义。旧参数412..416不能当作当前映射：当前C_Parameter没有这些条目。

## 当前Impact已确认

| 入口VA（RVA=VA−140000000） | 调用/作用 |
| --- | --- |
| `14112C070` | S37227对象reader：DWORD幽能后读vector |
| `140492B50` | WORD数量，每项DWORD，不是ushort技能数组 |
| `141175150 → 14041E5D0` | Zone783回调，BookTacticWnd event1080；vector拷入自身+2952 |
| `14097A020 → 14097A240` | 消息+32/+40，倒序显示、三个槽，清空未用槽 |
| `1403DB050 / 1403DB112..157` | selector3先取在线vector末项重查真实技能，空队列/缺定义拒绝 |

当前普通技能selector2的key0分别为：缚影箭/吸魂术/梦魇图腾/邪鬼图腾25，血之印/烈焰冲击15，魔之印/再生真言5；另一烈焰冲击变体10。实际实现从当前行读取，不以本表作为运行定义。selector3的五种非自身基础根为52010..52014；52009无动作/无根，52018..52022为自身领域族，后者五行共享根/组，不能当作五份等概率独立新技能。

## V15已确认，Impact候选

地址均是上述V15 ZoneServer VA，RVA=VA−400000。

| 入口 | 状态与副作用 |
| --- | --- |
| `ISpell.GetVoid A9DB80` | OnCast正常路径、selector2、角色，key0第一项低有符号WORD交AddVoidSpell |
| `CCharacter.AddVoidSpell 9E2E90` | 幽能相加；大于49时清0，随机5个公式项之一；缺定义时已清0且无后续通知 |
| 同上 | 原队列至少3项时先删最早项，再追加新技能；正常容量3；一次调用只生成一次、不保留阈值余量 |
| `GetVoidSpell 9D18B0 / CheckCanCast 5EE350` | 队尾读取；selector3要求实际请求等于队尾，先做资格，尚不Pop |
| `ISpell.OnCast AA47D0 / AA5072..5088` | 通过正常CastTest后才Pop并清使用标志 |
| `PopVoidSpell 9D46E0` | 删除最后一项、保留幽能，通知剩余状态 |

GetVoidSpell/CheckCanCast/OnCast已有完整历史证据，复用[资源与打断](../../research/v15/v15-cast-resource-interruption-reconstruction.md)、[队尾资格](../../research/v15/v15-profession-resource-reconstruction.md)，未把旧进程全局布尔标志复制到新实现。

采用的正常状态伪代码：

```text
prepare(request, exactLease):
    verify current definition, learning or queue temporary grant, weapon,
           target, full effects, timing, cooldown, cast gate
    capture current void revision; selector3 requires exact tail
    do not draw, add energy or pop

after common Map cast/resource admission succeeds:
    selector2: energy += actual current row key0
        if energy >= 50:
            energy = 0
            draw one basic current family entry
            if queue count == 3: erase first
            append drawn entry
    selector3: pop one captured tail
    increment per-owner void revision; publish immutable owner
    common self observer sends S37227, updates cursor only after send
```

实现对缺定义、未知变量、负增量、非角色/非本职业、空/非队尾请求和过期revision明确拒绝。相较V15“先清零再发现缺定义”，当前资料在提交前核验并保留定位诊断；不沿用旧畸形负数/回绕行为。50、溢出归零及满队淘汰是明确V15候选；当前池以selector3+mask64+target3/4+bit37+根效果整类识别，等索引抽样为本地候选，不声称当前官服权重已恢复。自身领域族生成策略未确认，继续不进入基础池。

## 1021吸魂公共链

当前52011根含1021参数15/15与2085，说明吸收伤害15%恢复自身HP。V15 `CEC_SuckHP.Init B37470`读取两个有符号short并交换上下界；`CanExecute B371D0`检查双方存活；`Execute B37590`按命中参数取百分比，并按目标剩余HP、施法者缺失HP限幅。

关键复核：对象虚表符号`_ZTVN5lapis10CCharacterE=112FC60`，primary address point加16；调用槽+160对应symbol+170的`CCharacter.GetCure 9C4590`，不是GetHurt。汇编B37850..37882将施法者作this、目标作治疗来源调用；**1021不再额外扣目标一次HP**。此前仅凭函数名推测“额外窃取伤害”的中间理解已在落稿前纠正，最终实现只提交回血。

当前通过通用宏工厂生成Siphon命令，公共有序命中提供独立ActualDamage回执，保留其他追击宏使用原始整段ResolvedDamage的契约；1021不再次掷命中/暴击、不重复吸盾。回血与主击共用场景HP提案、奖励死亡预约及S53742/S219出口。当前采用实际扣血作为百分比基数、按post-hit HP及缺失HP限幅，是本地候选细化；V15 args+28到当前ActualDamage的精确同一性未证明。V15目标抗吸血/恢复修正、特殊怪物1HP和PVP支路没有当前字段映射，本轮只接玩家内存HP→普通敌对生物子集；其他上下文硬拒绝，不宣称全部1021场景等价。

## 实施与权威

- `ClientBookVoidCatalog`只读当前Catalog，检查来源SHA/布局，以资源类别解析生成族和唯一解放控制。无旧技能ID/公式槽常量、外部定义副本或单技能成功分支。
- `PlayerSkillBookVoidHook`注册selector2/3；Map与Compatibility共用资格/接线辅助。
- bit37技能不进入普通S4480已学登记。准确队尾临时授权，继承已登记解放控制的raw rank，调用现有AssessLearning/GetRegistered/Formula；不写Game已学资产。临时等级继承明确是候选。
- 状态放现有incarnation绑定的效果Owner，Fork保留不可变资源值，未建第二可变账本/独立线程/数据库连接；每次施法捕获资源revision，公共场景提交再核对。
- Map唯一实时权威，Game仅原有登记/装备资格，Archive不保存普通幽能。资源随当前场景lease退休，复活不凭空回滚已提交释放；跨图/断线后新owner初始化为空，观察者初次发空状态清缓存。是否应跨图/重登保留资源仍待官服实机；本轮没有新增持久恢复契约。
- 资格/目标/CD/图缺口失败不消费；成功OnCast之后的未命中/目标离开/中断不自动返还，这是阶段候选，不等于已验证所有打断类型。发送失败只重发状态，不重做随机或Pop。

## 验证与待集中测试

最终检查结果：

| 检查 | 本次结果 |
| --- | --- |
| `dotnet build src/server/Services/Impact.Map/Impact.Map.csproj --no-restore` | 通过，0警告/0错误；`work/exports/book-void-20261016/map-build-final.log` |
| `dotnet build src/server/Services/Impact.Game/Impact.Game.csproj --no-restore` | 通过，0警告/0错误；`work/exports/book-void-20261016/game-build-final.log`；覆盖Compatibility共享接线 |
| `server:reuse:check -- --files <本次20个服务端文件>` | 通过；文件选择见同目录`changed-server-files.json`；未新确认字段，不运行`--database` |
| 修改文件UTF-8/冲突标记、文档相对链接、RMI JSON及`git diff --check` | 通过；改前RMI分片重组SHA校验一致 |
| 功能/客户端/压力/恢复 | 未运行，待集中测试；源码未部署 |

没有编译或运行测试工程，没有执行全量检查、联测、压力、故障注入、PG探针或迁移。新增 `BookVoidResourceTests`登记到既有CombatEffectRuntime组，覆盖资格无副作用、阈值余量、满队淘汰/队尾消费、过期revision、职业隔离、不可变快照、隐藏技能未泄漏到普通登记、当前包体和1021解析；**待集中测试，不能写成测试通过**。1021只在本次公共有序主击提供ActualDamage的上下文开放，其他调用没有实际命中回执时明确拒绝。

集中验证至少包括：25+25与25+40阈值余量、连续填满第四项、倒序UI与LIFO、两项同ID/重放/过期revision、空/非队尾拒绝、主副法书与等级、隐藏技能临时授权/Formula、扣材失败/目标变化/CD失败不消费、命中失败与中断阶段、1021满血/残血/盾/致死/免疫及HP原子性、队伍再生与共享buff、换武器/副武重置、死亡复活、跨图/重登初始化、发送失败重试；极意生成策略及权重另补当前证据。

源码、静态检查和客户端验收分别记录。运行服保持用户指定状态，未部署。
