# 选人列表的已穿时装外观

日期：2026-10-09。范围仅 Aura Kingdom Impact / 源神启动 18.0.1.58。

状态：当前客户端的列表装备读取与选人模型消费链已确认；服务端源码已接入，模块定向验证通过。
总负责人已统一更新运行副本，用户确认选人时装显示正常；此项实机结果与下文自动验证分别登记。
切换角色仍失败，不能将选人外观通过扩展为会话切换已验收。

## 故障与样本

用户反馈入场后已穿时装，选人模型仍显示创建时的粉色内衣。
`CharacterPackets.List` 此前在32字节创建外观后的装备映射数量固定写零；库存保存了时装，也未被送入选人模型。

本次仅通过端口13336的 IDA MCP读取当前 `game.bin`，开始前执行 `uv run --frozen task ida:check`。
随后在同一端点核对模块、输入SHA-256和基址，没有读取正在打开的IDA数据库文件或修改客户端。

- 输入SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- 映像基址：`0x140000000`。下表为此样本VA，RVA为VA减去该基址。
- 新MCP原始记录：`work/exports/18.0.1.58_21b311448cd9/character-preview-20261009/`。
- 既有读取器记录：`work/exports/18.0.1.58_21b311448cd9/characters58-0x141192620.json`。

## 已确认：S60647装备映射与消费链

角色记录的32字节外观与后续byte标志之后，是独立的装备映射：

```text
byte equipmentGroupCount
repeat equipmentGroupCount:
    signed byte group
    byte itemCount
    repeat itemCount:
        u16 nativeSlot
        DataItem
u16 recordTail90
u16 recordTail144
u16 recordTail146
```

`DataItem` 使用当前 `0x14031F470` 的完整物品实例线格式；不是模板ID数组，也不是Zone S4480的位图格式。
创建外观、职业数组与三个尾部u16仍保留各自原来的位置。

| 当前VA | 已确认路径 |
| --- | --- |
| `0x14119280F`–`0x1411929FD` | S60647读映射组数、组号、项数、u16格号及嵌套DataItem，保存到角色记录`+104` |
| `0x140321CF0`，尤其`0x140321E9E`–`0x140321ED9` | 将角色记录的装备映射复制到选人角色缓存 |
| `0x14031DB00`，尤其`0x14031DC33` | 为每个选人角色建立Actor，调用`0x140321FA0`组成外观数据 |
| `0x140321FA0`，尤其`0x140322052`–`0x14032209C` | 先创建三个21格实例向量，分别位于`+176/+200/+224` |
| `0x1403220F0`–`0x14032241D` | 与当前装备组相符的记录复制到普通装备向量；本地角色尾部第二个u16仍为0 |
| `0x140322771`–`0x140322847` | 显式消费group1时装，按native格号与客户端显示偏好复制到`+224`外观向量 |
| `0x140323060` | 选择角色后使用缓存Actor，并将其交给`SelectCharacterActor`模型显示路径；武器外观也查询group1 |

group1的native格号继续使用已确认的时装映射：头1、身2、背4、武器5、脸13，见[时装穿脱](../implementation/items/costume-equipment.md)。
选人组合函数还读取客户端本地偏好字节`PlayerData+313`：这些部位分别检查bit2、bit5、bit6、bit7、bit3。
服务端发送已穿物品，不强行打开客户端外观显示开关。

该选人组合函数已自行分配三个向量，不套用Zone初始化中group7的空显示依赖记录。
group7在线记录另有分支，但当前展示只发送本地持久化的普通group0及时装group1，不把其它库存组解释成新外观规则。

## 当前实现

- `CharacterSession`新增可选`InventoryStore`依赖。每次发送列表或处理C38752都重新读取当前账号各角色库存。
- `InventoryStore.Get`已有账号归属校验和deferred只读事务；列表不生成初始背包、不补容器、不修耐久，也不修改装备状态。
- `CharacterPackets.List`按持久化容器的wire group编码group0/1的已穿装备；背包里的时装不发送为已穿外观。
  容器内部ID不充当wire group，native格号不重排；非法角色归属、重复装备组/格位或不合法数量在发包前拒绝。
- 复用`InventoryPackets.WriteItem`，共享改动仅`private`变为`internal`。
  耐久、最大耐久、绑定、品质和其它既有可选实例字段使用同一个编码器，字节布局没有另建副本。
- 保留32字节创建外观、姓名、完整职业位图、既有等级占位字段、尾部u16及独立完成/能力包。
  本次不改DB结构、穿戴资格或客户端隐藏外观偏好的持久化规则。
- 没有库存依赖的原调用继续发送零装备映射，兼容既有测试与只展示基础外观的调用；生产接线由Host负责人传入现有库存服务。

## 定向验证与边界

私有构建使用`HxsyBuildRoot=F:/AI/hxsy/work/build/character-preview-fix/`，编译零警告、零错误。
仅执行新增`CharacterPreviewTests.Run`及共享DataItem编码的`InventoryProtocolTests.Run`，没有运行全量服务端测试或`task check`。

新增用例通过真实RSA/RC4加密TCP和生产`CharacterSession`验证：

- 当前已穿头/身/背/武器/脸五个非连续时装格及普通武器编码，背包时装不进入外观映射；两个本地角色外观、职业和尾字段保持。
- 同一连接C38752重新取列表后，替换或脱下时装反映当前持久化格位。
- 新连接、重新构建Session和Store后读取相同已穿记录，原物品品质与库存状态不被列表改变。
- 未入场角色取列表不创建初始库存；其它账号角色与其时装不进入本账号列表。
- 外来角色的物品、重复格位及缺失编码依赖在编码阶段拒绝。
- 完成段能力包与旧库存DataItem编码回归通过。

日志：`work/logs/20261009/character-preview-build.log`、`character-preview-targeted.log`。
定向入口：`work/tmp/character-preview-runner/`，只反射调用上述两个测试入口，不运行测试主程序的全套。

一次指定文件的pre-commit调用仍触发了`pass_filenames:false`的全solution C#格式hook，
返回其它模块正在修改的格式问题及本测试格式问题。该进程已结束，不重跑或修改其它模块；
已交总负责人及Host负责人协调。随后仅以`dotnet format whitespace --folder --include <本次四个C#文件>`
修正并验证本模块格式，文档只做指定文件hooks。该失败日志为`character-preview-files-check.log`，
不能把它登记为全量检查通过。最终私有重编译及上述两个定向入口再次通过。

## 2026-10-09运行集成与实机反馈

总负责人交接的当前运行快照：服务PID `15108`，服务端DLL SHA-256
`ba06db70d43ada2995e934a5e952d17239fa139a23211588944afb5adb25864c`。
这是本地服务端运行DLL身份，不能与上文Impact客户端样本哈希混用；PID仅登记本次测试时的进程，不代表持续存活。

用户明确反馈“时装正常”，因此选人界面显示当前已穿时装这一故障已实机确认修复。
本次没有逐项确认所有时装部位、替换/脱下后切回列表、客户端隐藏偏好、染色或特殊模型，
这些仍按各自观察验收，不将五槽自动编码用例写成五部位均已实机通过。

同轮切换角色仍失败，表现为保留城镇HUD、角色消失；该会话/UI问题由主任务继续处理，
本报告不登记切换角色成功。此次追记只修改文档和做指定文档检查，未操作运行进程、业务数据库或协议代码。
