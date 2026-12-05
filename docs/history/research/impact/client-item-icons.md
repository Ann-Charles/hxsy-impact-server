# 当前客户端物品图标位置

记录日期：2026-10-08。范围为 Aura Kingdom Impact / 源神启动 18.0.1.58。

## 已确认

只读核对安装目录 `F:/GAME/hxsy/AuraKingdom_Impact`：

- game.bin SHA-256：`21b311448cd9daa31ac7dccf3c31446b053709ea0b178e523f02d568080897d2`。
- packageindex SHA-256：`0431e1d50d560187623aab5d0661660fd77ef2fdc22cb6409193840025d43388`。

两者与当前资料库及 `work/samples/18.0.1.58_21b311448cd9_all-data-20261008/` 的登记身份一致。
物品图标使用虚拟目录 `ui/itemicon/`，实际字节存放在 `nfs/` 容器内，
通过 `packageindex` 定位；安装目录无需存在明文 `ui/itemicon/` 文件夹。

本次使用既有 `src/tools/nfs_tables.py` 的索引与定位函数，只读读取资源头及 zlib 压缩体，
校验资源哈希、解压长度和 DDS 文件头；没有修改客户端，也没有批量导出图片。

| 虚拟路径 | 实际容器 | 资源哈希 | 资源头偏移（字节） | 解压大小（字节） | DDS 尺寸 |
| --- | --- | --- | ---: | ---: | --- |
| `ui/itemicon/w20101.dds` | `nfs/d/d969da3e` | `cb4ad1e429295431` | 826480 | 8320 | 64 × 64 |
| `ui/itemicon/i00001.dds` | `nfs/d/dd166473` | `b5c2285bc826788a` | 484032 | 8320 | 64 × 64 |
| `item/texture/w20101.dds` | `nfs/d/d969da3e` | `50d8ea5dc96a02f3` | 266320 | 524416 | 1024 × 512 |

同名 `w20101.dds` 同时存在于图标目录与物品纹理目录，查询资源不能只按文件名匹配。

容器 SHA-256：

- `nfs/d/d969da3e`：`d1a6f6ffc261bf36d3a86da14aa11af88af8d1419983a0557e1367b625b16683`。
- `nfs/d/dd166473`：`9afc2fb929bd7b91c7f48c8225791b51d2ac50c65642643fa309c6b0924e474a`。

解压资源 SHA-256（按上表顺序）：

- `f63a1b480cd9c32864ac19ed0fa3269b234c47a647c08b6b4f2b6bc04f4b6905`。
- `cd3984e0c5dff161f67ed2b9f1083ce0438e40bd67d6076b8ad4322274e2f463`。
- `9efab97388a823b9b979fe2b2d429b3b98e9c4dca2df526eff30d999e1599286`。

## 推测与待验证

2026-10-11 更新：通过当前样本 MCP 的商城图标消费者确认第 2 列是图标引用，
已将 C_Item 与 C_ItemMall 同批迁移为 `icon_reference_raw`，并在规范库追加图标索引事实。
第 3 列仍未以该样例确认用途。新证据与无效上架清理见
[商城检索与图标清理](../../implementation/items/item-mall-search-listing-20261011.md)。以下保留 10-08 的初始研究状态。

先查询当前资料库 `work/runtime/sqlite/impact_client_18_0_1_58.db` 的
`source_tables`、`field_dictionary` 与 `data_item`。
`C_Item.ini` 中客户端 ID `10001` 的名称为“學徒劍盾(限定)”，
原始第 2、第 3 字段均为 `W20101`，与上述资源名吻合。
这支持这些字段与物品表现资源有关，但该样例无法区分第 2、第 3 字段各自的用途。
当前字段字典尚未确认图标字段，因此不把其中任意一列标记为已确认的图标引用。

接入 GM 前需要继续核对两列不同的记录、缺失图标与商城表的引用规则，
并将确认后的字段证据补充到资料库与文档。图标解码后的浏览器缓存应放在 `work/`，
现有 SQLite 资料库仍作为物品定义来源，不另建并行物品数据副本。
