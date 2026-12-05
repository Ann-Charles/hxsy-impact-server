-- Account-wide quotas and immutable order policy snapshots, in the debit/order transaction.
CREATE TABLE IF NOT EXISTS item_mall_purchase_limit_usage(
    account_id BIGINT NOT NULL REFERENCES accounts(id),quota_key TEXT NOT NULL CHECK(length(quota_key) BETWEEN 1 AND 80),
    period_kind INTEGER NOT NULL CHECK(period_kind IN(1,2,3)),period_start TEXT NOT NULL CHECK(length(period_start)=10),
    purchased_units BIGINT NOT NULL CHECK(purchased_units BETWEEN 1 AND 65535),updated_utc_ms BIGINT NOT NULL,
    PRIMARY KEY(account_id,quota_key,period_kind,period_start));
CREATE TABLE IF NOT EXISTS item_mall_order_limits(
    order_id BIGINT PRIMARY KEY REFERENCES item_mall_orders(id) ON DELETE CASCADE,
    quota_key TEXT NOT NULL CHECK(length(quota_key) BETWEEN 1 AND 80),period_kind INTEGER NOT NULL CHECK(period_kind IN(1,2,3)),
    period_start TEXT NOT NULL CHECK(length(period_start)=10),
    purchase_units INTEGER NOT NULL CHECK(purchase_units BETWEEN 1 AND 65535),
    maximum_units INTEGER NOT NULL CHECK(maximum_units BETWEEN 1 AND 65535));
