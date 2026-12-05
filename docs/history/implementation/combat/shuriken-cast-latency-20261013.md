# 手里剑首次召唤、伙伴技能卡顿

## 已确认日志与定位

运行日志 `work/logs/20261013/local-server-214719-480.out.log`，角色18：

- 22:05:57普攻请求进入后，22:05:59返回；handler日志gate=2229.830ms、handler=16.555ms。这段间隔内首次出现biology39897召唤技能profile构建日志。
- 22:06:15请求52706，22:06:17开始；handler=1902.832ms、gate=5.021ms、asset_barrier=False。
- 这些施放成功，没有旧的42620资格拒绝。部分移动请求因技能权威控制状态被拒绝，不能单凭此认定卡顿来源。

源码对应：ClientOwnedSummonCatalog首查全量C_Biology组索引，随后独立ClientSceneCatalog懒构建Motion/KFM依赖；ClientCombatEffectCatalog伙伴动作首查懒建ClientMonsterSkillCatalog，后者再次构建技能和Motion目录。旧目录构造读取整张Spell/Formula、Motion/模型资源与动作。资料I/O与校验在共享场景推进/会话入口首次触发，其他请求可能等待。日志没有分阶段资料计时，故不能声称两次日志延迟的每个毫秒均已归属；下面最小复现独立确认相同冷路径的秒级耗时。

## 公共修复

- ClientTargetedSkillCatalog改为原始client_id按需读取、逐键共享Lazy缓存；保留唯一行、布局、学习/职业、公式资格和错误诊断，未知引用不回退。
- ClientOwnedSummonCatalog只查询实际原64组，不扫描/解析全体生物；仍按真实等级、唯一等级与替换定义校验，未使用ID算术。
- ClientMotionCatalog按原始模型键查KEY_INFO/KEY_Table、按m/n数字身份查选中图片，保留别名重复、文本键计数/时间、资源身份校验；显式Issues审计仍按全源生成完整诊断，战斗调用不自动执行该审计。
- ClientModelActionCatalog和ClientResourceCatalog只读取选中的KFM及物化动作；ClientKfmResourceStore/ClientModelActionStore增加可选参数化筛选，默认导入/审计全源路径保持原行为。选中资源仍核对原始payload SHA、prefix、动作计数、字典、来源SHA与派生digest，不因优化而信任未校验资料。
- 共用资源原列筛选通过field_dictionary解析并Quote SQL列；值使用参数，没有新增静态JSON/CSV副本、SQL语义命名或数据库结构/数据修改。缓存只保存当前已校验的静态定义，不缓存角色或事务状态。

修改7个生产文件，限于当前技能/召唤所需Catalog与公共资源读取。源码构建及临时最小工具在work中，未改实际运行副本或停服。

## 最小复现

同一规范库、直接引用生产DLL，单进程冷路径测量（包含JIT/文件缓存差异，不是客户端帧率）：

| 阶段 | 修改前ms | 最终ms |
| --- | ---: | ---: |
| 技能目录构造 | 522.2 | 49.2 |
| 首次召唤组与生物定义 | 2355.7 | 236.0 |
| 缓存后的召唤组 | 0.1 | 0.1 |
| 召唤技能目录构造 | 1706.1 | 41.9 |
| 召唤scene profile | 81.7 | 142.9 |
| 首次伙伴辅助动作 | 1.2 | 1.9 |

profile阶段现在包含原先在目录构造时提前完成的按需读取，因此该阶段单项增加；整个路径显著减少。实测保留85级召唤定义39897、HP221051、三个scene动作、伙伴辅助动作及八个手里剑主技能可映射。未用这些样本ID作为生产成功例外。

最终生产增量构建0警告/0错误，修改7文件server:reuse:check PASS。必要修复中两次局部变量名称冲突已更正后编译通过。产物 `work/exports/shuriken-cast-refusal-20261013/latency-build-complete.log`；最小工具 `work/tmp/shuriken-probe/`，参数cast-latency。

未编译测试项目、未执行模块/全量回归，未部署，未作客户端卡顿验收。待集中测试：首次召唤及各形态/伙伴动作、首次linked field、重复施放与多人同时按键、未知/缺失/重复/数字别名资料诊断、失败缓存重试、显式目录Issues审计与正常Get交错、KFM损坏/动作来源不符、技能学习和注册公式边界。

当前仍有首次逐键查询与JIT成本；本轮不把约236ms的冷召唤路径或profile的按需读取宣称为零延迟。启动预热与额外分阶段计时可按后续实机证据再决定，未启动全量资料预加载或压力测试。原有模型m345/action1001的伙伴技能时间键缺口仍单独保留，未用假动作消除诊断。
