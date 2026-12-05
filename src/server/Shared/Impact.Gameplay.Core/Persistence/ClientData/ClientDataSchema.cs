namespace Impact.Server.Persistence.ClientData;

internal static class ClientDataSchema
{
    public const int Version = 4;
    public const int ApplicationId = 0x48585344;
    public const string Migration1 = """
        PRAGMA application_id=1213748036;
        PRAGMA user_version=1;
        CREATE TABLE dataset (
            singleton INTEGER PRIMARY KEY CHECK(singleton=1),
            sample TEXT NOT NULL,
            game_sha256 TEXT NOT NULL CHECK(length(game_sha256)=64),
            packageindex_sha256 TEXT NOT NULL CHECK(length(packageindex_sha256)=64),
            source_summary_json TEXT NOT NULL CHECK(json_valid(source_summary_json)),
            imported_utc TEXT NOT NULL
        );
        CREATE TABLE source_tables (
            table_name TEXT PRIMARY KEY,
            table_version TEXT NOT NULL,
            column_count INTEGER NOT NULL CHECK(column_count>0),
            record_count INTEGER NOT NULL CHECK(record_count>=0),
            table_sha256 TEXT NOT NULL CHECK(length(table_sha256)=64)
        ) WITHOUT ROWID;
        CREATE TABLE records (
            table_name TEXT NOT NULL REFERENCES source_tables(table_name),
            client_id INTEGER NOT NULL CHECK(client_id BETWEEN 0 AND 4294967295),
            source_row INTEGER NOT NULL CHECK(source_row>=0),
            fields_json TEXT NOT NULL CHECK(json_valid(fields_json) AND json_type(fields_json)='array'),
            PRIMARY KEY(table_name, client_id),
            UNIQUE(table_name, source_row),
            CHECK(CAST(json_extract(fields_json, '$[0]') AS INTEGER)=client_id)
        ) WITHOUT ROWID;
        CREATE VIEW items AS
            SELECT base.client_id AS id,
                json_extract(base.fields_json, '$[7]') AS name_base,
                json_extract(translated.fields_json, '$[1]') AS name_cn,
                json_extract(translated.fields_json, '$[2]') AS description_cn,
                base.fields_json AS raw_fields_json
            FROM records AS base LEFT JOIN records AS translated
                ON translated.table_name='T_Item_cn.ini' AND translated.client_id=base.client_id
            WHERE base.table_name='C_Item.ini';
        CREATE VIEW biology AS
            SELECT base.client_id AS id,
                json_extract(base.fields_json, '$[5]') AS name_base,
                json_extract(translated.fields_json, '$[1]') AS name_cn,
                json_extract(base.fields_json, '$[6]') AS category_raw,
                base.fields_json AS raw_fields_json
            FROM records AS base LEFT JOIN records AS translated
                ON translated.table_name='T_Biology_cn.ini' AND translated.client_id=base.client_id
            WHERE base.table_name='C_Biology.ini';
        CREATE VIEW item_text_cn AS
            SELECT client_id AS id, json_extract(fields_json, '$[1]') AS name,
                json_extract(fields_json, '$[2]') AS description, fields_json AS raw_fields_json
            FROM records WHERE table_name='T_Item_cn.ini';
        CREATE VIEW biology_text_cn AS
            SELECT client_id AS id, json_extract(fields_json, '$[1]') AS name,
                fields_json AS raw_fields_json
            FROM records WHERE table_name='T_Biology_cn.ini';
        """;

    public const string Migration2 = """
        PRAGMA user_version=2;
        CREATE TABLE source_layouts (
            table_name TEXT PRIMARY KEY REFERENCES source_tables(table_name),
            encoding TEXT NOT NULL CHECK(encoding IN ('utf-8-sig','big5')),
            translation_layout_json TEXT CHECK(translation_layout_json IS NULL OR
                (json_valid(translation_layout_json) AND json_type(translation_layout_json)='array'))
        ) WITHOUT ROWID;
        CREATE VIEW missions AS
            SELECT base.client_id AS id,
                json_extract(base.fields_json, '$[2]') AS name_base,
                json_extract(translated.fields_json, '$[1]') AS name_cn,
                base.fields_json AS raw_fields_json
            FROM records AS base LEFT JOIN records AS translated
                ON translated.table_name='T_Mission_cn.ini' AND translated.client_id=base.client_id
            WHERE base.table_name='C_Mission.ini';
        CREATE VIEW maps AS
            SELECT base.client_id AS id,
                json_extract(base.fields_json, '$[1]') AS name_base,
                json_extract(translated.fields_json, '$[1]') AS name_cn,
                json_extract(base.fields_json, '$[11]') AS scene_key,
                base.fields_json AS raw_fields_json
            FROM records AS base LEFT JOIN records AS translated
                ON translated.table_name='T_Node_cn.ini' AND translated.client_id=base.client_id
            WHERE base.table_name='C_Node.ini';
        CREATE VIEW partners AS
            SELECT base.client_id AS id,
                json_extract(base.fields_json, '$[4]') AS name_base,
                json_extract(translated.fields_json, '$[2]') AS name_cn,
                json_extract(base.fields_json, '$[3]') AS title_base,
                json_extract(translated.fields_json, '$[1]') AS title_cn,
                base.fields_json AS raw_fields_json
            FROM records AS base LEFT JOIN records AS translated
                ON translated.table_name='T_Partner_cn.ini' AND translated.client_id=base.client_id
            WHERE base.table_name='C_Partner.ini';
        """;
}
