CREATE TABLE process_activity (
    id                  INTEGER PRIMARY KEY AUTOINCREMENT,
    record_id           INTEGER NOT NULL,          -- Sysmon EventRecordID
    occurred_at         INTEGER NOT NULL,          -- UtcTime 字段
    process_guid        TEXT    NOT NULL,
    process_id          INTEGER NOT NULL,
    image               TEXT    NOT NULL,
    command_line        TEXT    NULL,
    current_directory   TEXT    NULL,
    user_name           TEXT    NULL,              -- 域\名称
    integrity_level     TEXT    NULL,
    hashes              TEXT    NULL,
    company             TEXT    NULL,
    description         TEXT    NULL,
    parent_process_guid TEXT    NULL,
    parent_image        TEXT    NULL
);
CREATE INDEX ix_process_activity_occurred_at ON process_activity (occurred_at);
CREATE INDEX ix_process_activity_image ON process_activity (image);

CREATE TABLE network_activity (
    id                   INTEGER PRIMARY KEY AUTOINCREMENT,
    record_id            INTEGER NOT NULL,
    occurred_at          INTEGER NOT NULL,
    process_guid         TEXT    NOT NULL,
    process_id           INTEGER NOT NULL,
    image                TEXT    NOT NULL,
    user_name            TEXT    NULL,
    protocol             TEXT    NOT NULL,          -- tcp / udp
    initiated            INTEGER NOT NULL,          -- 1：本机发起
    source_ip            TEXT    NOT NULL,
    source_port          INTEGER NOT NULL,
    destination_ip       TEXT    NOT NULL,
    destination_hostname TEXT    NULL,
    destination_port     INTEGER NOT NULL
);
CREATE INDEX ix_network_activity_occurred_at ON network_activity (occurred_at);
CREATE INDEX ix_network_activity_image ON network_activity (image);
