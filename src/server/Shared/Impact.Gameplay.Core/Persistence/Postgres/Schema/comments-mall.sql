-- 商城原生 PG 注释；在目标商城 schema 的 search_path 下执行。
-- 已确认语义依据 ItemMallManagementStore、ItemMallConfigurationStore、ItemMallProduct、
-- MallConfiguration 与 MallActivityImport；Raw 成员只描述保留用途，不推断未确认算法。

COMMENT ON TABLE mall_audit IS '商城运营修改审计：记录商品、目录树和活动配置的修改原因及前后快照；与目录版本在同一事务中提交。';
COMMENT ON COLUMN mall_audit.id IS '商城审计记录的库内自增主键，不是客户端商品或配置 ID。';
COMMENT ON COLUMN mall_audit.revision IS '本次修改提交后的商城目录修订号，与 mall_meta.revision 同步，用于缓存刷新和编辑冲突检查。';
COMMENT ON COLUMN mall_audit.action IS '修改动作：save=保存商品，delete=删除商品，import=初次导入目录，configure-tree=修改目录树，configure-activities=修改活动配置。';
COMMENT ON COLUMN mall_audit.reason IS '操作人员填写的修改原因；管理入口要求非空且最多 200 个字符。';
COMMENT ON COLUMN mall_audit.before_json IS '修改前的审计 JSON 快照；新增或初次导入可为空。结构随 action 变化：商品对象或对应配置对象，不是运行读取权威。';
COMMENT ON COLUMN mall_audit.after_json IS '修改后的审计 JSON 快照；删除可为空。结构随 action 变化：ManagedMallProduct、目录树/活动配置，或导入版本、数量和来源摘要。';
COMMENT ON COLUMN mall_audit.created_utc IS '审计创建时刻，UTC ISO 8601 文本，默认格式 YYYY-MM-DDTHH:mm:ss.SSSZ。';

COMMENT ON TABLE mall_capture_packets IS '当前 Impact 样本已过滤的商城目录与活动服务端消息归档，按载荷 SHA-256 去重；保留原始字节作为采集来源证据。';
COMMENT ON COLUMN mall_capture_packets.sha256 IS 'payload 全部字节的 SHA-256，小写十六进制文本；作为归档主键及重复导入防重键。';
COMMENT ON COLUMN mall_capture_packets.message_id IS '载荷起始小端 UInt16 服务端消息 ID；当前归档允许 362/46230、64442、13481、46458、47484，具体限制由 section 决定。';
COMMENT ON COLUMN mall_capture_packets.section IS '归档类别：ordinary_mall=普通商城目录，dress_room=试衣间，alchemy=炼金/许愿池目录，hero_expedition=英雄远征，limited_offer=限时活动消息。';
COMMENT ON COLUMN mall_capture_packets.source IS '导入者提供的采集来源说明或路径，1 至 500 个字符；用于追溯，不作为运行文件读取路径。';
COMMENT ON COLUMN mall_capture_packets.client_sha256 IS '该采集关联的 Impact 客户端样本 SHA-256；活动导入要求匹配当前已登记样本，不能跨版本复用字段语义。';
COMMENT ON COLUMN mall_capture_packets.payload IS '已过滤的完整服务端消息原始字节，包含消息 ID，最大 4000000 字节；归档不接收账号、余额或角色状态。未解析字节保留原始含义待验证。';
COMMENT ON COLUMN mall_capture_packets.imported_utc IS '消息首次归档时刻，UTC ISO 8601 文本，默认格式 YYYY-MM-DDTHH:mm:ss.SSSZ；同消息的活动导入优先取最新时刻。';

COMMENT ON TABLE mall_configuration IS '独立商城运营配置按类别存储：目录树、活动奖励配置及布局版本标记。JSON 属于具有类型校验的配置对象，非玩家核心业务状态。';
COMMENT ON COLUMN mall_configuration.section IS '配置类别主键：tree=目录树，activities=炼金/许愿池/英雄远征奖励配置，tree-layout-version=目录树布局迁移版本标记。';
COMMENT ON COLUMN mall_configuration.value_json IS 'section 对应的 JSON 值：tree 为 MallTreeConfiguration（Shops/Nodes 标签、顺序、启用状态）；activities 为 MallActivityConfiguration（Alchemy/Wish/Hero 奖励及原始头字段）；tree-layout-version 为 JSON 数字。活动 Raw 字段仅保留已确认布局，详细业务语义待验证。';

COMMENT ON TABLE mall_meta IS '独立商城数据库单例元数据：结构版本、目录修订号及当前客户端样本绑定；用于启动核对、缓存刷新和并发编辑保护。';
COMMENT ON COLUMN mall_meta.id IS '单例主键，固定为 1。';
COMMENT ON COLUMN mall_meta.schema_version IS '独立商城结构版本；当前基线为 1，不等同于业务 schema 的版本号。';
COMMENT ON COLUMN mall_meta.revision IS '商城运营目录单调递增修订号；商品或配置修改后递增，用作期望版本校验，客户端目录版本由此计算为 1 + revision % 65534。';
COMMENT ON COLUMN mall_meta.client_sha256 IS '商城目录所绑定的当前 Impact 客户端样本 SHA-256；启动时要求匹配 ItemMallManagementStore 已登记样本。';

COMMENT ON TABLE mall_products IS '独立商城上架清单；以客户端分类和商品位置组成业务键，物品定义仍按 TemplateId 从当前静态资料 Catalog 读取。';
COMMENT ON COLUMN mall_products.category IS '客户端商城分类码，组成复合主键；整数除以 100 为币种（1=AKP、2=GP、3=LP），余数为分类码，与 product_json.Category 一致。';
COMMENT ON COLUMN mall_products.position IS '客户端商品位置码，组成复合主键；当前应用校验为 1 至 32767，与 product_json.Position 一致，不是库内自增 ID。';
COMMENT ON COLUMN mall_products.label IS 'GM 管理备注，最多 200 个字符；不替代静态物品名称，也不是客户端目录树标签。';
COMMENT ON COLUMN mall_products.enabled IS '商品上架启用标记：0=停用，1=启用；实际目录还要求所属目录树节点启用，购买资格另由 product_json.Purchasable 等条件控制。';
COMMENT ON COLUMN mall_products.product_json IS 'ItemMallProduct 上架对象：分类/位置、原始物品 TemplateId、数量、Price、等级要求、页签和体型筛选掩码、Purchasable，以及促销和未确认 Raw 字段。Price 按分类所属币种计价；Page 是子页签而非列表分页。Raw 值保留采集布局与证据，不推断未知语义；当前普通购买仅接入 AKP 商品。';
COMMENT ON TABLE mall_purchase_limit_rules IS '商城显式本地限购规则；按稳定额度键定义账号永久/每周/每月限购份数，原始采集LimitRaw不自动映射。移分类、改价与下架不重置规则或购买记录。';
COMMENT ON COLUMN mall_purchase_limit_rules.quota_key IS '稳定限购额度键，1–80位ASCII字母数字或-_.:；可供多个商品共享。编辑保留此键，更换键表示新额度池，不能由商品位置或目录版本生成。';
COMMENT ON COLUMN mall_purchase_limit_rules.period_kind IS '限购周期：1永久不重置，2北京时间每周一00:00重置，3北京时间每月1日00:00重置。修改周期不会删除旧周期记录。';
COMMENT ON COLUMN mall_purchase_limit_rules.maximum_units IS '每账号每周期允许购买的商品份数，1–65535；按请求购买份数累加，不是订单笔数或最终交付物品数量。相同额度键的商品共享此上限。';
COMMENT ON TABLE mall_product_limit_bindings IS '商品分类/位置到稳定限购规则的绑定；未绑定表示不限购。删除商品只删除绑定，额度规则、已购计数与历史订单保留。';
COMMENT ON COLUMN mall_product_limit_bindings.category IS '当前客户端商城分类编号，与position关联mall_products；改分类时迁移绑定而不是新建额度键。';
COMMENT ON COLUMN mall_product_limit_bindings.position IS '分类内商品位置，与category关联mall_products；位置不是限购身份。';
COMMENT ON COLUMN mall_product_limit_bindings.quota_key IS '绑定的稳定限购规则键，关联mall_purchase_limit_rules.quota_key；跨商品复用时共享账号额度。';
