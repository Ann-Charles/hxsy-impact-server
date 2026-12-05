"""Directed lossless encoding recovery and atomic repair checks."""

import hashlib
import sqlite3
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "scripts/dev"))
from client_reference_encoding import detect_encoding, resolve_encoding  # noqa: E402
from repair_client_reference_encoding import repair  # noqa: E402
from verify_client_reference import parse  # noqa: E402

GAME, INDEX = "a" * 64, "b" * 64


def fixture() -> tuple[sqlite3.Connection, bytes]:
    connection = sqlite3.connect(":memory:")
    connection.executescript("""
        CREATE TABLE dataset(singleton,game_sha256,packageindex_sha256);
        CREATE TABLE source_tables(id,table_name,kind,table_sha256,encoding);
        CREATE TABLE source_payloads(source_id,payload);
        CREATE TABLE source_layouts(source_id,section_name,sql_table,record_count);
        CREATE TABLE field_dictionary(source_id,section_name,source_column,sql_table,sql_column);
        CREATE TABLE config_test(id,source_id,section_name,source_row,field_count,
            entry_key,value_raw,raw_text,client_key,field_002);
    """)
    payload = "[Table]\r\nDB0=紅/擊中/泛用\r\nDB1=裏\r\n".encode("cp950")
    connection.execute("INSERT INTO dataset VALUES(1,?,?)", (GAME, INDEX))
    connection.execute(
        "INSERT INTO source_tables VALUES(7,'Test.ini','config',?,'latin-1')",
        (hashlib.sha256(payload).hexdigest(),),
    )
    connection.execute("INSERT INTO source_payloads VALUES(7,?)", (payload,))
    connection.execute("INSERT INTO source_layouts VALUES(7,'Table','config_test',2)")
    for ordinal, column in enumerate(("client_key", "field_002"), 1):
        connection.execute(
            "INSERT INTO field_dictionary VALUES(7,'Table',?,'config_test',?)", (ordinal, column)
        )
    rows = parse({"name": "Test.ini", "kind": "config", "encoding": "latin-1"}, payload)
    for row, fields, key, value, raw in rows["Table"]:
        connection.execute(
            "INSERT INTO config_test VALUES(?,7,'Table',?,2,?,?,?,?,?)",
            (100 + row, row, key, value, raw, *fields),
        )
    connection.commit()
    return connection, payload


class ResourceEncodingTests(unittest.TestCase):
    def test_cp950_extension_and_unknown_bytes(self):
        payload = "裏".encode("cp950")
        with self.assertRaises(UnicodeError):
            payload.decode("big5")
        self.assertEqual(detect_encoding(payload), "big5")
        self.assertEqual(resolve_encoding("中文".encode(), "latin-1"), "utf-8-sig")
        self.assertEqual(resolve_encoding(b"\x81", "latin-1"), "latin-1")
        self.assertEqual(resolve_encoding(payload, "utf-8-sig"), "utf-8-sig")

    def test_repair_preserves_id_rows_and_bytes_and_is_idempotent(self):
        connection, payload = fixture()
        before = connection.execute("SELECT id,source_row,client_key FROM config_test").fetchall()
        result = repair(connection, GAME, INDEX)
        self.assertEqual(result[0]["rows"], 2)
        self.assertEqual(
            connection.execute("SELECT field_002 FROM config_test ORDER BY id").fetchall(),
            [("紅/擊中/泛用",), ("裏",)],
        )
        self.assertEqual(
            connection.execute("SELECT id,source_row,client_key FROM config_test").fetchall(),
            before,
        )
        self.assertEqual(
            connection.execute("SELECT payload FROM source_payloads").fetchone()[0], payload
        )
        self.assertEqual(repair(connection, GAME, INDEX), [])
        connection.close()

    def test_corrupt_row_rolls_back_preceding_changes(self):
        connection, _ = fixture()
        connection.execute("UPDATE config_test SET field_002='bad' WHERE client_key='DB1'")
        connection.commit()
        before = connection.execute("SELECT * FROM config_test").fetchall()
        with self.assertRaisesRegex(ValueError, "Stored fields differ"):
            repair(connection, GAME, INDEX)
        self.assertEqual(connection.execute("SELECT * FROM config_test").fetchall(), before)
        self.assertEqual(
            connection.execute("SELECT encoding FROM source_tables").fetchone()[0], "latin-1"
        )
        with self.assertRaisesRegex(ValueError, "identity"):
            repair(connection, "c" * 64, INDEX)
        connection.execute("UPDATE source_tables SET table_sha256='bad'")
        connection.commit()
        with self.assertRaisesRegex(ValueError, "hash"):
            repair(connection, GAME, INDEX)
        connection.close()


if __name__ == "__main__":
    unittest.main()
