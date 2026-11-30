CREATE TABLE mutations (
    id                 INTEGER PRIMARY KEY AUTOINCREMENT,
    feature            TEXT    NOT NULL,
    kind               TEXT    NOT NULL,   -- Intercept / Remediate / Operate
    subject            TEXT    NOT NULL,
    description        TEXT    NOT NULL,
    undo_type          TEXT    NULL,
    undo_payload_json  TEXT    NULL,
    status             TEXT    NOT NULL,   -- Pending / Applied / Failed / Unknown / Reverted / RevertFailed
    error              TEXT    NULL,
    trigger            TEXT    NOT NULL,   -- auto / user / panic
    correlation_id     TEXT    NULL,
    actor_sid          TEXT    NULL,
    created_at         INTEGER NOT NULL,
    applied_at         INTEGER NULL,
    reverted_at        INTEGER NULL
);
CREATE INDEX ix_mutations_status_id ON mutations (status, id);
