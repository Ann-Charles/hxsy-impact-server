# 客户端资源修订重新导入（2026-10-17）

用户要求更新游戏后重新导入资源。本批生成新资源修订库，不改PG、不更新或重启服务、不覆盖旧库或已登记样本。客户端C表仍不作为准确S端定义。

## 身份与产物

官方安装`F:/GAME/hxsy/AuraKingdom_Impact`只读；PE版本仍为18.0.1.58。

| 项目 | 实际身份 |
| --- | --- |
| game.bin（未变） | `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2` |
| 新packageindex | `f6ca849d0efe10b99191cbc3f2f9f9b5eda0c4d9db233ece7275035798600997` |
| 旧packageindex | `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388` |
| 新库 | `work/runtime/sqlite/impact_client_18_0_1_58_idx_f6ca849d0efe.db` |
| 库大小 | 1,993,736,192字节 |
| 本次完成时库SHA-256 | `2638a2e1c4d4db526a4560b71342a1eb69189cf00c95a6148ac7a4b64d0a3c6b` |

文件SHA不是后续合法扩展后的永久身份。完整样本/索引/来源哈希保存在dataset和原始清单；前12位只用于文件命名。

主快照：`work/samples/18.0.1.58_21b311448cd9_idx_f6ca849d0efe_20261017/`；完整模型快照：`work/samples/18.0.1.58_21b311448cd9_idx_f6ca849d0efe_models-20261017/`。原文和最终核对：`work/exports/client-update-20261017-f6ca849d0efe/`；模型清单：`work/exports/client-update-models-20261017-f6ca849d0efe/models.json`。均是追溯原件，不是并行运行定义。

## 入库结果

| 类别 | 数量 |
| --- | ---: |
| 资料、配置、场景来源 | 1,167（180资料/文本、11配置、976场景） |
| 主资料/配置/场景分节表 | 206 |
| 原始记录 | 1,157,678 |
| 地图节点关联 | 990 |
| KFM模型 | 1,181 |
| 独立SQL动作 | 25,101 |
| SMP/FSMP碰撞原件 | 896 |
| 图标包索引事实 | 10,519（命中10,202、未命中317） |

C_Item26,796、C_ItemMall14,527、C_Biology27,008、C_Spell18,135、C_Mission3,391、C_Node990。1,124份来源原字节未变、43份变化；新增`S3054.ini`，未删除旧来源。数量不表示玩法开放或已实现。原始client_id/client_key、重复记录、前导零和长字段保留；跨修订不保证库内自增id相同。

## 实现与证据边界

新增`snapshot_client_update.py`/`client:reference:update:snapshot`，旧库只提供已登记名称及引用线索，payload全部从新安装的当前索引重新提取。额外扫描C表分桶、核中文更新清单，场景从新C_Node重新关联。复制前后及提取结束核安装/快照哈希；资源头完整64位键、索引位置、zlib EOF/长度/Adler32均核对，自定义checksum仅保存原值。

`ClientResourceNaming.DatabaseFile`及CLI允许与样本完整索引对应的修订路径，原版本路径兼容。不同索引不混入原库；新库不是当前服务的自动替代。现有样本/来源限定、字段确认及业务Catalog资格没有全局放宽。新增命名/参数验证的集中回归待安排。

模型按BiologyList实际KFM文件名关联，不能用C_Biology外观键直接猜文件名。首轮703份模型计划仅是中间覆盖，未作为最终模型清单导入；实际导入`--models-only`的1,181份清单，全部动作解析状态confirmed。相较旧700份的增加包含覆盖扩大，不表示游戏新增481个模型；9个BiologyList文件名不在新索引，保留缺口。静态登记不等于live动画已加载。

原`collision-append`同时迁移绑定旧索引的字段证据，新索引首次调用因此拒绝并回滚。新增显式`collision-archive`/`client:collision:archive`，完整核样本、NFS位置/容器/解压字节及SMP2.0后只归档原件/来源，不提升场景字段confirmed。旧调用默认组合行为不变。缺失的几何引用保留清单，不声称896份资源覆盖每张地图。

图标仅导入索引事实，不复制纹理，不把命中当成功显示。旧官服抓包的动态礼包快照不是新客户端包内资料，本批没有新抓包，不复制或重新绑定为新官服数据。新字段及变化来源的语义/消费者复核、服务切换与实机分别待安排。

## 核对、失败与待测

C#导入器临时构建、逐来源/原字段/键/长字段/关联读回后原子发布新路径；模型公共事务核原字节及SQL动作；碰撞、图标核新身份后事务追加。最终quick_check为ok、foreign_key_check为空，结果在`database-final.json`。没有写业务PG或运行库。

工具必要增量编译0警告0错误，修改服务端文件reuse及指定文件轻量格式/静态检查通过。未编译测试项目、未执行模块/全量回归。待集中测试：同PE多索引命名/非法哈希、旧路径兼容、跨索引覆盖拒绝、损坏/缺失NFS、BiologyList别名、碰撞原件与字段迁移分离，以及新版本Catalog和实机。

指定文件pre-commit整套钩子因用户缓存权限及隔离环境依赖安装长时间未完成而停止本任务自己的安装进程；不记作整套钩子通过。实际完成的是直接执行的Ruff、C# whitespace、server reuse、产物guard、YAML解析及git diff空白检查，说明保存在`optional-hook-install-note.txt`。

日志位于`work/logs/20261017/client-resource-update/`。保留uv缓存/TEMP拒绝、NFS连续扫描假设、场景编码及碰撞字段样本拒绝的原失败；最终采用工作区私有缓存/TEMP、活动索引定位、CP950编码选择及显式原件归档完成。本批未启动IDA，没有规避MCP获取新反汇编证据。旧库/快照未覆盖或删除，未建立额外数据库备份；改写前正文在`docs/history/snapshots/20261017/client-resource-update/`。
