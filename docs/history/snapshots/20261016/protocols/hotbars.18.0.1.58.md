# 快捷栏保存与登录恢复

> 2026-10-09 文档校正：本批“运行服尚未更新”和全量失败只描述当时快照；本次未重新核实快捷栏部署或实机重登。保留失败日志，不以其他批次统一通过自动改写为本批通过；当前交接见[状态](../project/status.md)。

状态：当前Impact请求、初始化布局和栏位调用链已确认；SQLite保存与重连恢复已接入，专项自动验证通过，实机重登待验。当前运行服尚未更新。

样本：Aura Kingdom Impact / 源神启动18.0.1.58，模块`game.bin`，基址`0x140000000`，
SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
地址均为此样本VA；13336 MCP检查及`identity.json`已核对实际模块和完整哈希。
原始查询在`work/exports/18.0.1.58_21b311448cd9/hotbars-b28-20261009/`，原始包留在`work/captures/20261009/local-server/6/`。

## 已确认：技能栏位

18:04:27和18:04:30的两份C28526分别是bar0/slot0和bar0/slot1，技能51501、51502。
客户端`0x1405C9F10`按界面格号计算bar0..3、slot0..7；有内容取完整u64引用，无内容发送`UINT64_MAX`。
调用`0x1403ABC70`构造对象，`0x140399440`写入实际消息号28526，
body writer `0x140389390`依次写两个u16和一个u64。

| Body偏移 | 线类型 | 含义 |
| --- | --- | --- |
| 0 | u16le | 栏编号0..3 |
| 2 | u16le | 栏内格位0..7 |
| 4 | u64le | 完整客户端UI引用；全1为空格 |

UI引用的高byte为类型，技能类型6；28..55位为技能ID，低28位在本轮两份包中也等于该技能ID。
高byte和两段28位由当前快捷栏UI代码消费；低28位的全部家族语义尚未完整命名。
本地保存完整8字节，不把它缩成技能ID，也不因此授予技能或施法资格。
当前实测包长度含消息号为14B；无账号、角色字段，保存角色由已认证Zone会话绑定。

入场C32821请求S42299；读取器`0x141092D60`/`0x141090590`为
`u16 bars + 每栏(u16 slots + slots个u64)`。
处理器`0x141084DC0`把收到的向量复制到初始化缓存，缺失栏补至四栏、每栏八个全1空格。
本地无记录时沿用空外集合；有记录时下发4×8完整状态，未修改格用全1。
原先每次发送空集合，正是重登栏位丢失的实现缺口。

## 已确认：锁定开关是客户端本地配置

`0x140305FB0`的`0x1403078FA`读取配置对象byte+417，
`0x140307902`用`ShortcutLock=%d`格式写文件。
快捷栏创建`0x1405C3AA0`读同一byte+417，选择LockBtn/UnLockBtn图片，
复制到界面byte+1888，并设置移动/转向按钮可用性。
当前独立运行副本`client.ini`已有`ShortcutLock=0`；未修改客户端配置或安装目录。
这项配置与服务器保存的栏位向量分开，不把本地开关加入S42299。
完整点击回调与异常退出时写文件时机仍待展开，不能仅凭旁边一条网络包认定解锁上报。

同轮C49721为`u16 0 + u16 22`；其构造/消费者链
`0x1403A5D70`、`0x1405D5240`、`0x1403CDD10`操作另一套玩家状态，未认定为快捷栏解锁。
C22457也不能仅因同轮出现就解释为解锁；保持独立未命名业务。

## 本地实现与验证范围

`HotbarPackets`严格检查12B body、栏/格范围及精确末尾。
`HotbarStore`在SQLite事务中检查账号角色归属，逐格upsert；BLOB保留unsigned64全部位，空格同样持久化。
业务schema11只增加`character_hotbar_slots`，不改技能资料、物品实例或角色进度。
`LocalServer`注入存储，`ZoneSession`在场景ready后保存C28526，在原队列C32821恢复S42299。
拖拽即时显示由客户端执行，本批没有依据另造成功ACK或重复发送入场包。

自动验证包含固定线fixture、全64位保存、角色/账号隔离、非法输入不写库、删除和重连恢复；
TCP会话检查实际两格修改、重连S42299内容及清空后再次重连。
本批编译0警告/0错误，源码检查通过；六项相关验证HotbarTests、CharacterLocationTests、
CharacterLocationSessionTests、RmiCatalogTests、EidolonStoreTests、ItemMallStoreTests全部通过，
日志`work/logs/20261009/hotbar-b28-core-final.log`。
统一`task check`已执行但退出1：ZoneSceneRuntimeTests、SharedScenePlayerTargetSkillTests、
ZoneEffectDamageRuntimeTests的战斗死亡通知断言失败，不登记全量通过。
独立复核中ZoneSceneRuntimeTests通过，目标技能组另有当前结果metadata断言失败；
这些失败尚未在本批归因或修正，完整日志为`hotbar-b28-check.log`及`hotbar-b28-focused.log`。
实机验收：更新本地服后重新拖入技能，正常退出并重新登录，检查两格；
再移除其中一格、重登检查该格为空。现有旧运行服收到的操作只被归档，没有补写成新数据库记录。

V15：既有注册对照中的`CNE_CZ_ZoneServerEnterNodeShortcut`和`CNC_CZ_ClientEnterNodeShortcut`
只是业务候选；本批未读取新的V15算法或地址，不以旧端消息、结构作为当前实现证据。

## 2026-10-10：schema12降级夹具兼容

按集成方迁移请求，`HotbarTests`在schema10降级夹具的`connection.Open()`后、
原有DROP/PRAGMA前调用共享`MigrationTestSupport.RemoveModulesAfterVersion11(connection)`。
先清理schema12的任务目标及事件回执表，再回降10并重新执行生产迁移，避免残留表重复CREATE。
本轮只改快捷栏测试夹具和本节记录，不改生产逻辑、共享helper或公共测试入口。

独立构建输出为`work/build/hotbar-schema12-20261010/`，编译0警告/0错误；
只执行`HotbarTests.Run`，通过schema10→当前schema12迁移、角色身份保留、
栏位全64位保存/清空、账号角色隔离和初始化线格式检查。
日志为`work/logs/20261010/hotbar-schema12-build.log`和`hotbar-schema12-directed.log`。
未执行全量检查、全量服务端测试、运行库迁移或服务更新；迁移集成由“逆向总负责人”核对。
