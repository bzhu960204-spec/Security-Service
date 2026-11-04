CREATE TABLE schema_migrations (
    version     INTEGER PRIMARY KEY,
    name        TEXT    NOT NULL,
    checksum    TEXT    NOT NULL,      -- 脚本的 SHA-256（十六进制小写）
    applied_at  INTEGER NOT NULL
);

CREATE TABLE settings (
    key         TEXT    PRIMARY KEY,   -- 小写点分，例如 feature.autostart.guard.mode
    value_json  TEXT    NOT NULL,
    updated_at  INTEGER NOT NULL,
    updated_by  TEXT    NULL           -- 操作者 SID；系统写入时为 NULL
);

CREATE TABLE events (
    id              INTEGER PRIMARY KEY AUTOINCREMENT,
    occurred_at     INTEGER NOT NULL,
    category        TEXT    NOT NULL,  -- system / audit / mutation / autostart / process / network ...
    kind            TEXT    NOT NULL,  -- 点分小写，例如 service.started、admin.panic
    severity        INTEGER NOT NULL,  -- 10 Info / 20 Warning / 30 Critical
    feature         TEXT    NULL,      -- FeatureId
    effective_mode  TEXT    NULL,      -- 事件发生时的有效模式
    outcome         TEXT    NOT NULL,  -- Observed / Allowed / Blocked / Simulated / Reverted / Failed
    subject         TEXT    NULL,      -- 事件对象：路径、注册表键等
    summary         TEXT    NOT NULL,  -- 面向用户的中文摘要
    data_json       TEXT    NULL,      -- 结构化细节
    correlation_id  TEXT    NULL,
    actor_sid       TEXT    NULL       -- 触发者 SID（管理员操作、用户申请）
);
CREATE INDEX ix_events_occurred_at          ON events (occurred_at);
CREATE INDEX ix_events_category_occurred_at ON events (category, occurred_at);
