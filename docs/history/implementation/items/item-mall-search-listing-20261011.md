# 商城关键词检索、体型筛选与无效商品下架

日期：2026-10-11。范围为 Aura Kingdom Impact / 源神启动 18.0.1.58。

## 当前证据

通过 MCP 13336 验证模块 `work/database/gamebin/game.bin`，ImageBase `0x140000000`，
SHA-256 `21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
本轮端点最初超时，已停止依赖分析；用户恢复后重新执行 `ida:check` 并核对输入哈希。
原始作业及结果位于 `work/exports/18.0.1.58_21b311448cd9/mall-search-20261011/`。
以下地址只属于该样本，没有使用 V15 作为当前协议证据。

| 地址 / RVA | 已确认消费者 |
| --- | --- |
| `0x140515D30` / `0x515D30` | 将 S362 行保存到分类/位置映射，无模板零值排除；body filter 保存到记录 `+102` |
| `0x14073ACC0` / `0x73ACC0` | S362 的 category/page 登记为分类与子页签可用状态 |
| `0x140729570` / `0x729570` | category9 构建两个子页签，文本 11564/11565；第二个控件才写入窗口 `+600` |
| `0x1407230B0`、`0x140723190` / `0x7230B0`、`0x723190` | 输入提交及搜索按钮进入 `0x140733AF0` |
| `0x140733AF0` / `0x733AF0` | 没有 category9 的布局或 `+600` 控件时直接返回；否则复制输入到 `+568` 并调用名称检索 |
| `0x14073B880` / `0x73B880` | 遍历当前币种目录，以模板定义 `+344` 名称做字节子串匹配；没有模板的登记行跳过 |
| `0x14073B0E0`、`0x14073B880` / `0x73B0E0`、`0x73B880` | `+102=FFFF` 无条件通过；其它值按四个勾选框检查 bit1/0/3/2，未勾选时全显示 |
| `0x140719600` / `0x719600` | 四个 GenderChecks 控件按 AllCheck2/1/4/3 绑定到 `+536/+544/+552/+560` |
| `0x1411E6360` / `0x11E6360` | C_Item/C_ItemMall 共享读取器，第 2 列写入定义 `+168` 字符串 |
| `0x140735B50` → `0x14057A9C0` / `0x735B50` → `0x57A9C0` | 商城商品图标虚调用 slot104；把 `+168` 加 `.dds` 交给 itemicon 资源组。type36 使用另一个动态模板，商城当前传入该 ID 为 0 |
| `0x14058FE20`、`0x140568C40` / `0x58FE20`、`0x568C40` | itemicon 资源组路径为 `ui/itemicon/` |

关键词检索不是独立的 151–153 商品目录；这些目录属于另一个窗口流程。
`0x1407380C0` 从 99/199 等行读取的文字属于 `Frame/Marquee/Run` 跑马灯，
也不是“选择分类”的商品数据。没有按这两种早期推测生成重复商品或虚构分类。

## 实现与资料变更

- 普通商品目录额外发送 category109/page1、page2 的零模板登记行，位置分别为 1、2。
  两行只用于客户端建立商品筛选控件，不进入 `ItemMallCatalog.Products` 和购买授权映射。
  客户端名称搜索继续使用现有商品目录与客户端译名，没有新增服务器关键词协议。
- 每个实际商品及其新品上架入口发送物品第 13 列的原始四体型 mask，目录版本摘要包含该 mask。
  bit1/0/3/2 分别对应截图中的女性、男性、萝莉、正太；FFFF 仍是全适用。
- 新的上架资格检查同时查看译名与原始名，排除包含废弃/廢棄/弃用/棄用的记录。
  排除空图标引用、当前索引中不存在的图标，以及尚未具备动态外观选择能力的 type36。
  这是整类本地上架策略，没有按截图商品 ID 加例外。
- `MallItems` 与 `GetItem` 保留所有可解析定义；`ListableMallItems` 只影响新上架。
  原资料、已有背包定义与已购买待领取记录没有删除。
- 同批确认并迁移 C_Item 与 C_ItemMall 第 2 列为 `icon_reference_raw`：物理 SQL 列、字段字典、
  新导入语义映射、Catalog 和定向迁移验证同步更新；第 3 列没有按名称臆测语义。
- canonical SQLite 新增 `package_resource_index`，保存被物品引用的虚拟路径、资源 key、索引哈希、
  是否存在、容器 offset、解压大小 `uncompressed_size` 与证据。存在与缺失都有可定位记录；服务端只从只读 ResourceCatalog 查询。
  没有另外维护硬编码商品表或 CSV/JSON 资料源。

索引来自不可变样本 `work/samples/18.0.1.58_21b311448cd9/packageindex`，
SHA-256 `0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。
源表哈希：C_Item `908273c8e15d92cec1c472dfa61404400fde543d284a01a128dbfba55ad5987e`；
C_ItemMall `1a2074453ec2b54a184bd3cb6e01b89b4bf282ecc7877f512a9a1a7dc09a14a1`；
T_ItemMall_cn `d36a670f0d0d297309b396145039834ffd226836241125b83518e2f32aff6114`。

## 本地审计与验证

本轮规范库仅重命名两列并追加 10,512 个被引用图标路径的索引事实。
当前商城原始 14,509 行，14,507 个有效定义，2 个原始解析问题；可上架 13,867 个定义。
640 个下架诊断按优先级互斥统计：废弃名 26、动态外观未映射 42、空图标 59、图标索引缺失 513。
索引存在表示 packageindex 有对应资源记录，不宣称验证了每个 DDS 的像素或客户端实际加载结果。

常用入口：

```powershell
uv run --frozen task client:fields:rename -- work/runtime/sqlite/impact_client_18_0_1_58.db work/samples/18.0.1.58_21b311448cd9
uv run --frozen task client:item-icons:append -- work/runtime/sqlite/impact_client_18_0_1_58.db work/samples/18.0.1.58_21b311448cd9
uv run --frozen task client:mall-listings:audit -- work/runtime/sqlite/impact_client_18_0_1_58.db work/samples/18.0.1.58_21b311448cd9
uv run --frozen task server:mall:check
```

首次建立或重新发布规范库后需重新 materialize 图标索引事实；缺少事实会返回上架诊断，不能猜测有效资源。
仅执行商城、资料列迁移及直接受影响链路的定向检查，不执行全量 check。
本轮 `server:mall:check` 七项全部通过：协议严格布局、分类/体型 mask、图标索引与定义保留、
购买/领取事务、资料行身份、语义列原子迁移，以及 World/Zone TCP 交易联测。
最终索引大小列修正后重新编译并复跑图标索引定向验证通过；编译零警告、零错误。
`server:reuse:check` 指定本轮 9 个服务端文件并增加 `--database` 通过。
日志分别为 `work/tmp/mall-search-20261011-check.log` 与本轮工具输出，审计结果为本轮导出目录的 `listing-audit.json`。
当前索引事实含 10,195 个存在路径及 317 个缺失路径；这是全部被两张物品表引用的路径数，
不能与商城商品行数一一对应。已保存索引大小列修正前的规范库备份
`work/runtime/sqlite/backups/mall-search-20261011/icon-facts-before-size-rename.db`。
待验证：新源码部署后的真实客户端关键词输入、四类勾选、无效商品不再显示及图标视觉结果。
遵循用户“暂不重启”的选择，本轮没有替换运行服务或重启。
