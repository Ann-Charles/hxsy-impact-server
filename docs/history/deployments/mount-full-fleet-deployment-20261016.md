# 坐骑接入后完整五服务发布

2026-10-16，用户明确要求完成后全量部署并启动服务。按现行五服务流程执行，完整产物包括宿主及全部依赖；未更新独立GM、登录器、客户端或IDA，未运行测试项目、模块回归或全量测试。坐骑实现依据见[接入记录](../implementation/scene/mount-integration-20261016.md)，功能及实机边界仍待集中验证。

## 构建、恢复及发布

`uv run --frozen task services:build`完成一次生产依赖图增量构建，0警告、0错误；没有因部署重编测试项目。构建后按实际完整五宿主产物刷新build pin，`services:deploy -- all`复制完整依赖快照。配置脚本经Windows PowerShell入口时无法解析Get-FileHash，同一脚本在现有PowerShell7.6.7下执行成功，保留原密钥、部署身份和PG目标。

起始状态查询报SocketException。五个旧进程均已退出，原Active/SafelyStopped=false记录早于本机OS启动时间（本地08:32:36），全部外部/内部端口空闲。持有五角色管理门及运行文件独占租约后，将原始进程记录和属于更早实例的已完成drain回执原样移存`work/runtime/services/recovery/preboot-mount-deployment-20261016-102338/`。原记录哈希核对一致，未把SafelyStopped改成true，未宣告旧实例最终保存已确认；没有删除业务数据、恢复根、快照或日志。此次按异常退出冷启动处理，当前Ready不代表上次进程退出前的未保存内存已恢复。

首次Game启动失败：`ClientKfmResourceStore.Read`发现规范库模型元数据证据仍指向旧docs/findings路径，当前源码已指向docs/history。精确迁移`model_resource_metadata`1行及`model_resource_fields`6行中的同一已知文档路径；随后Map报同类动作元数据不一致，精确迁移`model_action_metadata`1行及`model_action_fields`6行。每次迁移前后均使用正常认证drain/quiesce停Game/Map，pending/unresolved为0，未强杀。这两次只替换已知文档地址，原样本、地址证据、模型/动作字节和定义均未修改，未全库重新导入或追加PG结构升级。

使用已有完整快照按Archive→Login→Game+Map→Gateway启动，最终全部真实业务准入Ready。失败实例原始日志、正常停服根和后续实例身份继续保留；修复资料后没有重复构建或复制相同产物。

## 最终运行核对

观察本地时间2026-10-16 18:27，均通过管理器认证health，状态Ready且AdmitsNewWork=true，UnresolvedOperations=0。PID及进程启动时间一致；完整构建文件逐一核对运行副本SHA-256，不仅检查入口DLL。

| 角色 | PID | 完整文件一致数 | 宿主SHA-256 |
| --- | ---: | ---: | --- |
| Archive | 26300 | 54 | e9f49e7ddf8f0d1c36ef350dc39df2a96dee2a39f9319024ef013b2ca1e4de87 |
| Login | 29512 | 15 | be4bdc5fcbd1f6e0ec35a794461f9ad4ff4dc283e3b248fbe9eb2c1a0635e6e6 |
| Game | 26672 | 58 | bc3930e797159155602bd3366b8123ae6eefa06e919756258d8c0533fd3159b3 |
| Map | 5524 | 52 | 6fe61d5b3767a23b3bd1c3e55ba73cd5614d4fa09a87136418d0ca8139402039 |
| Gateway | 18112 | 17 | 59be31627ea3c59c3c45e020a1782e2eb83c4cb0d0d76f7c99d991739dc20771 |

Gateway监听127.0.0.1:6545–6548；Archive6590/6591、管理6601–6605及内部6622–6628均由预期PID监听。`GET http://127.0.0.1:6545/health`为HTTP200，`{"status":"ready","role":"Gateway"}`。最终五个当前实例stderr均为空。Archive报告现有SchemaRevision25，不另做数据库全库巡检或功能写入探针。

运行证据：`work/tmp/mount-deployment-20261016/`内的角色health、health-summary、ports、runtime-hashes、http-health、两次metadata迁移结果及启动日志。完整snapshot路径和instance保留在忽略证据中。服务健康、产物一致和端口开放不等于坐骑客户端画面、速度/模型生命周期、共乘或其它新功能验收。
