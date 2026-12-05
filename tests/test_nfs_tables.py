"""Small synthetic checks for NFS decoding and multiline table boundaries."""

import struct
import tempfile
import unittest
import zlib
from io import BytesIO
from pathlib import Path

from src.tools.nfs_tables import (
    name_hash,
    parse_records,
    parse_table,
    read_index,
    read_resource,
    read_table,
)


class NfsTablesTests(unittest.TestCase):
    def test_known_resource_hash(self):
        self.assertEqual(name_hash("c_item.inidata/db"), 0xDEA86BB82828017C)
        self.assertEqual(name_hash("c_it", 32), 0xA9691D75)

    def test_index_and_zlib_payload(self):
        key = 0xDEA86BB82828017C
        raw = b"|V.1|2|\r\n10001|name|\r\n"
        compressed = zlib.compress(raw)
        prefix = b"padding"
        blob = prefix + struct.pack("<QII", key, 123, len(compressed) ^ (key & 0xFFFFFFFF))
        blob += compressed + b"next resource"
        index_data = struct.pack(
            "<IQIIII",
            0x20190503,
            key,
            len(prefix) ^ (key & 0xFFFFFFFF),
            len(raw) ^ (key & 0xFFFFFFFF),
            123,
            456,
        )
        with tempfile.TemporaryDirectory(dir="work/tmp") as directory:
            path = Path(directory) / "packageindex"
            path.write_bytes(index_data)
            offset, size, checksum, stamp = read_index(path)[key]
        self.assertEqual((offset, size, checksum, stamp), (len(prefix), len(raw), 123, 456))
        self.assertEqual(read_table(blob, offset, key, size), (raw, len(compressed)))
        self.assertEqual(
            read_resource(BytesIO(blob), offset, key, size, len(blob)), (raw, len(compressed))
        )
        with self.assertRaises(ValueError):
            read_table(blob, offset, key + 1, size)
        with self.assertRaises(ValueError):
            read_table(blob, offset, key, size - 1)
        with self.assertRaises(ValueError):
            read_table(blob[: offset + 16 + len(compressed) - 1], offset, key, size)
        with self.assertRaises(ValueError):
            read_resource(BytesIO(blob[: offset + 16]), offset, key, size, len(blob))

    def test_multiline_fields_and_bom(self):
        raw = "\ufeffV.1|2|\r\n10001|title\nname\r\ndescription|\r\n10002|second|\r\n"
        version, columns, rows = parse_records(raw.encode())
        self.assertEqual((version, columns), ("V.1", 2))
        self.assertEqual(rows, [["10001", "title\nname\r\ndescription"], ["10002", "second"]])
        with self.assertRaises(ValueError):
            parse_records(b"|V.1|2|\r\n10001|name|extra|\r\n")

    def test_translation_layout_is_not_id_one(self):
        raw = b"V.1|3|\r\n1|4|5|\r\n1|title|name|\r\n"
        _, _, records, layout = parse_table(raw, translation=True)
        self.assertEqual(layout, ["1", "4", "5"])
        self.assertEqual(records, [["1", "title", "name"]])
        with self.assertRaises(ValueError):
            parse_table(raw)
        with self.assertRaises(ValueError):
            parse_table(b"V.1|2|1|A|", translation=True)

    def test_explicit_big5_and_numeric_duplicates(self):
        raw = "V.1|2|7|任務|".encode("big5")
        self.assertEqual(parse_table(raw, "big5")[2], [["7", "任務"]])
        with self.assertRaises(UnicodeDecodeError):
            parse_table(raw)
        with self.assertRaises(ValueError):
            parse_table(b"V.1|2|7|A|007|B|")


if __name__ == "__main__":
    unittest.main()
