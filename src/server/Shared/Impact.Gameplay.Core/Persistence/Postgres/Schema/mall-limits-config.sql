-- Explicit operational rules; capture LimitRaw has no inferred cycle semantics.
CREATE TABLE IF NOT EXISTS mall_purchase_limit_rules(
    quota_key TEXT PRIMARY KEY CHECK(length(quota_key) BETWEEN 1 AND 80),
    period_kind INTEGER NOT NULL CHECK(period_kind IN(1,2,3)),
    maximum_units INTEGER NOT NULL CHECK(maximum_units BETWEEN 1 AND 65535));
CREATE TABLE IF NOT EXISTS mall_product_limit_bindings(
    category BIGINT NOT NULL,position BIGINT NOT NULL,
    quota_key TEXT NOT NULL REFERENCES mall_purchase_limit_rules(quota_key),
    PRIMARY KEY(category,position),
    FOREIGN KEY(category,position) REFERENCES mall_products(category,position) ON DELETE CASCADE);
