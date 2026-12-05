# 2026-10-08 入城闪退：时装初始化缺少 group7

状态：异常指令、空指针来源及 S4480 容器依赖已确认；修正后的真实客户端入城待验收。
范围仅为 Aura Kingdom Impact / 源神启动 18.0.1.58。

## 样本与证据

- 模块：`game.bin`，首选基址 `0x140000000`。
- SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- 崩溃转储 SHA-256：`914739090a059d3f523e34e7eb9ddea601b8a9a7f280dfe2770f38bc8a7c31bc`。
- 安全异常摘要：`work/exports/18.0.1.58_21b311448cd9/client-town-crash-20261008-113527.json`。
- 本轮开始前 `uv run --frozen task ida:check` 通过；全部 IDA 读取使用
  `http://127.0.0.1:13336/mcp`，并通过 `server_health` 和输入 SHA-256 再次核对样本。
- 原始 MCP 导出：`work/exports/18.0.1.58_21b311448cd9/town-crash-20261008/`。
  未改写客户端、IDA 数据库或正在运行的进程。

以下 VA 均属于上述样本，RVA 为 VA 减去基址，不能用于其他版本。

## 已确认：故障读的是 r15 对应的空装备组

异常 `0xC0000005` 发生在 VA `0x1403CAC7B` / RVA `0x003CAC7B`，读地址 `0x8`。
该地址所属函数为 `0x1403CABB0`，准确指令为：

```asm
1403CAC44  call sub_1404B3610  ; edx=7，查找装备 group7
1403CAC51  mov  r15, rax
1403CAC54  call sub_1404B3610  ; edx=1，查找时装 group1
1403CAC5C  test rbp, rbp       ; 检查当前选择的普通装备组
1403CAC65  test rax, rax       ; 检查 group1
1403CAC6E  mov  rcx, [rax+8]
1403CAC77  mov  rdx, [rcx+8]
1403CAC7B  mov  rcx, [r15+8]   ; 此处未检查 group7
```

转储中 `r15=0`，与该指令读取 `0+8` 完全对应。转储中 `r9=0` 并不是此指令的寻址寄存器。
`rbp` 和 `rax` 非零，对应普通装备组与 group1 已经存在。

`sub_1404B3610` / RVA `0x004B3610` 按 signed16 组号查询 Inventory 对象 `+32` 的树映射，
缺少组时返回0。因此直接原因是 **group1 存在而 group7 缺失**；新增时装容器使代码越过
此前 group1 为空时的短路分支，暴露了该本地初始化缺项。

## 已确认：S4480 空位图仍会创建完整装备组

1. S4480 reader `0x141168AF0` / RVA `0x01168AF0` 读取 signed-byte 组号和 u32 LSB 位图。
   在 `0x141168C44`–`0x141168CB8` 将每个声明的组调整为固定 **32 条 DataItem**。
   位图仅决定读取哪些非空实例，不决定该组是否创建。
2. callback `0x141082B30` / RVA `0x01082B30` 在 `0x141082BED` 复制组映射到 builder `+1048`。
3. 玩家初始化 `0x1403C3970` / RVA `0x003C3970` 在 `0x1403C3F86` 调用
   `0x1404BC3D0` / RVA `0x004BC3D0`；后者遍历 builder `+1048` 的组，
   为各槽创建 runtime DataItem，并将组对象存到 Inventory `+32`。
4. `0x1404BC3D0` 末尾只为缺少的 **group2** 建立11槽兜底；没有 group7 自动兜底。
5. 玩家初始化在 `0x1403C47D3` 调用故障函数 `0x1403CABB0`。
   所以崩溃发生在模型初始化期间，尚未进入后续客户端 ready 阶段。

S4480 中额外声明 `group=7, bitmap=0` 可以建立客户端所需的32个空槽；
无需赠送物品或伪造 DataItem 实例，也不应把该原生展示组当成用户可以交易、移动的业务容器。

## 已确认：group7 参与显示覆盖与普通装备回退

故障函数分别访问 group1、group7 及当前普通装备组的槽1、2、4、13、16。
group7 对应槽存在且模板非零时优先使用其记录，否则回退当前普通装备组；
后续还会并行遍历当前装备组与 group7 的槽向量。

自身时装模型更新 `0x1403D0830` / RVA `0x003D0830` 也会查询同一 group7，
因此不能只在入城时避开一次调用，必须保留这项客户端初始化依赖。
group7 的完整业务名称、非空记录来源及持久化规则仍未确认，本轮只要求空原生组。

## 官服与业务库交叉验证

当前版本已有官服 S4480（packetIndex24）首装备段按 `7,5,4,3,2,1,0` 声明，
group7 为32槽、零占用；绑定 PCAP SHA-256 为
`7b22b264666e499c141fdf15f2ff1c015a43d001d33e5be0ba0fe7a8f9878bce`。
参考解码为 `inventory-data-official-safe-items.json` 与 `inventory-data-empty-containers-summary.json`，
本轮独立审计为 `town-crash-20261008/state-audit.json`，均在上述样本导出目录。
本地业务库仅有背包 kind0/group0、普通装备 kind1/group0、时装 kind1/group1；
物品模板引用均有效。这里的装备 group7 与 S57168 的 runtime kind7 是不同集合。

## 实现

`InventoryPackets.EquipmentState` 发现 group1 存在且 group7 缺失时，
只在 S4480 首装备段追加 `byte7/u32zero`；显式已有 group7 的位图和物品保留且不重复。
不会修改业务快照、补发初始物品、重置角色进度或新增可移动的持久化容器。
没有 group1 的既有编码行为保持原样。能力向量及消息后缀仍在全部装备组之后。
穿脱/重登 TCP 回归检查此依赖，同时验证移入展示 group7 请求被拒绝且库存不变。

## 验证与部署（11:57）

- `uv run --frozen task check` 通过：41组C#回归、pre-commit及辅助工具；
  日志 `work/tmp/town-crash-fix-check.log`。新增回归独立解析完整S4480，检查空组依赖、
  显式非空group7保留、旧消息兼容、业务快照不变及技能/后缀边界。
- 重启前在线备份业务库到 `work/runtime/sqlite/backups/town-crash-20261008-115559.db`。
  只读逐表行内容哈希与数量核对部署前后相同，schema5、integrity_check=ok；
  结果 `town-crash-20261008/runtime-before.json`、`runtime-after.json`。
- 11:56启动最新独立服务快照，PID38288；三个本地端口6546/6547/6548正常监听，stderr为空。
  服务DLL SHA-256：`7b9cae5c561824bc780b224a3c74b052319a9647dabc1eadfb1caa18bf0c7ce1`。
  日志 `work/logs/20261008/local-server-115612-781.out.log`。
- 已正常关闭旧本地登录器并用AutoLaunch重开；11:57登录器PID19804，游戏PID40180，
  游戏仍从独立副本 `work/runtime/client-local-48ee607dab63/game.bin` 运行。
- S4480语义注解补充显示依赖及地址证据，完整标记表为
  `work/exports/18.0.1.58_21b311448cd9/rmi-marked-town-crash-fix-20261008.csv`，
  原始注册映射不改；1140项中96项注解。
- 真实客户端修正版入城及穿脱模型仍待用户复测，进程启动不算入城验收。

## 与初始技能的关系及待验收

此次异常准确落在装备组查找结果的空指针解引用处；现有6项技能登记不是该故障指令的输入。
修复应补齐 S4480 所需原生组，无需根据时间先后猜测回滚已核实的初始技能。
这不等于所有技能施放业务已完成。

- 服务端编码应确保声明 group1 时同时具有32槽的空 group7，并避免重复组号。
- 回归应检查空 group7 位图、原有 group0/group1 物品及技能数组均完整且可解析到结尾。
- 实机重进入城，确认不再出现上述 RVA；再验证时装穿入、换装、卸下及重登模型。
- 本文静态证据不替代修正版真实客户端验收。
