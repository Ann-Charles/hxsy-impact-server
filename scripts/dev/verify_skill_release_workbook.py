"""Read the saved XLSX ZIP/XML and compare cached results with the ledger view."""
import hashlib
import json
import re
import zipfile
from collections import Counter
from datetime import datetime, timedelta, timezone
from decimal import Decimal, InvalidOperation
from pathlib import Path
from xml.etree import ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
NS = {"s": "http://schemas.openxmlformats.org/spreadsheetml/2006/main"}
SHEET_NAMES = ["职业进度", "技能验收", "联动来源"]
SURVEY_HEADERS = ["检查时间", "本轮结果", "问题原因", "实际输入", "证据", "巡检批次"]
SURVEY_RESULTS = ["沿用已通过", "已施放，待审核", "失败", "未执行：*", "未巡检", "已发送，释放未证"]


def bound_file(binding, *, snapshot=False):
    assert isinstance(binding, dict) and isinstance(binding.get("Path"), str)
    assert re.fullmatch(r"[0-9a-fA-F]{64}", binding.get("Sha256", ""))
    path = (ROOT / binding["Path"]).resolve()
    assert not Path(binding["Path"]).is_absolute() and path.is_relative_to(ROOT.resolve())
    if snapshot:
        assert path.is_relative_to((ROOT / "work/tmp").resolve())
    data = path.read_bytes()
    assert hashlib.sha256(data).hexdigest() == binding["Sha256"].lower(), binding["Path"]
    return path, data


def normalized_formula(text):
    return (text or "").removeprefix("=").replace("_xlfn.", "")


def column_number(address):
    name = re.fullmatch(r"([A-Z]+)[1-9][0-9]*", address)[1]
    result = 0
    for character in name:
        result = result * 26 + ord(character) - ord("A") + 1
    return result


def formula_map(sheets):
    return {(index, cell.get("r")): normalized_formula(cell.find("s:f", NS).text)
            for index, sheet in enumerate(sheets) for cell in sheet.findall(".//s:c", NS)
            if cell.find("s:f", NS) is not None}


def sheet_names(archive):
    workbook = ET.fromstring(archive.read("xl/workbook.xml"))
    return [sheet.get("name") for sheet in workbook.findall("s:sheets/s:sheet", NS)]


def table_map(archive):
    tables = {}
    for name in archive.namelist():
        if name.startswith("xl/tables/") and name.endswith(".xml"):
            table = ET.fromstring(archive.read(name))
            assert table.get("name") not in tables
            tables[table.get("name")] = {field: table.get(field) for field in ("id", "displayName", "ref")}
    return tables


def decoded_text(text):
    return re.sub(r"_x([0-9a-fA-F]{4})_", lambda match: chr(int(match[1], 16)), text)


def archive_cells(archive, sheets):
    strings = []
    if "xl/sharedStrings.xml" in archive.namelist():
        strings = [decoded_text("".join(item.itertext()))
                   for item in ET.fromstring(archive.read("xl/sharedStrings.xml"))]
    result = []
    for sheet in sheets:
        values = {}
        for cell in sheet.findall(".//s:c", NS):
            assert cell.get("t") != "e", (cell.get("r"), ET.tostring(cell).decode())
            raw = cell.find("s:v", NS)
            value = raw.text if raw is not None else None
            if cell.get("t") == "s":
                value = strings[int(value)]
            elif cell.get("t") == "inlineStr":
                value = decoded_text("".join(cell.find("s:is", NS).itertext()))
            values[cell.get("r")] = value
        result.append(values)
    return result


def same_saved_value(left, right):
    if left in (None, "") or right in (None, ""):
        return left in (None, "") and right in (None, "")
    try:
        return abs(Decimal(left) - Decimal(right)) <= Decimal("0.00000001")
    except InvalidOperation:
        return left == right


def verify_survey(archive, sheets, values, proof, view, view_bytes):
    survey = proof["SurveyColumns"]
    assert survey["Columns"] == "M:R" and survey["SurveySummaryColumns"] == "I:N"
    assert survey["AddedSurveyFormulaCount"] == 132 and survey["SurveyRows"] == len(view["Skills"])
    assert survey["Module"]["Path"] == "scripts/dev/skill_release_survey_columns.mjs"
    bound_file(survey["Module"])
    _, descriptor_bytes = bound_file(survey["Descriptor"], snapshot=True)
    descriptor = json.loads(descriptor_bytes.decode("utf-8-sig"))
    _, derived_bytes = bound_file(survey["Derived"], snapshot=True)
    derived = json.loads(derived_bytes.decode("utf-8-sig"))
    assert derived["SchemaVersion"] == 1 and derived["Kind"] == "derived-native-skill-survey-columns"
    assert derived["Descriptor"] == survey["Descriptor"]
    assert derived["Baseline"] == survey["Baseline"] == descriptor["Baseline"]
    baseline_book, _ = bound_file(survey["Baseline"]["Workbook"], snapshot=True)
    _, baseline_view_bytes = bound_file(survey["Baseline"]["View"], snapshot=True)
    bound_file(survey["Baseline"]["Ledger"], snapshot=True)
    baseline_view = json.loads(baseline_view_bytes.decode("utf-8-sig"))
    assert [row["Key"] for row in baseline_view["Skills"]] == [row["Key"] for row in view["Skills"]]
    if proof["Mode"] == "SURVEY_COLUMNS":
        assert baseline_view_bytes == view_bytes, "Survey-only save changed the strict acceptance view"
    assert sheet_names(archive) == SHEET_NAMES
    last = len(view["Skills"]) + 5
    actual_formulas = formula_map(sheets)
    expected_new = {}
    for row in range(6, 27):
        for column, status in zip("IJKLMN", SURVEY_RESULTS):
            expected_new[(0, f"{column}{row}")] = (
                f"COUNTIFS('技能验收'!$A$6:$A${last},$A{row})-SUM(I{row}:K{row},M{row}:N{row})"
                if column == "L" else
                f"COUNTIFS('技能验收'!$A$6:$A${last},$A{row},"
                f"'技能验收'!$N$6:$N${last},\"{status}\")")
    expected_new.update({(0, f"{column}28"): f"SUM({column}6:{column}26)" for column in "IJKLMN"})
    assert len(expected_new) == 132
    with zipfile.ZipFile(baseline_book) as baseline_archive:
        assert sheet_names(baseline_archive) == SHEET_NAMES
        baseline_sheets = [ET.fromstring(baseline_archive.read(f"xl/worksheets/sheet{i}.xml")) for i in (1, 2, 3)]
        all_baseline_formulas = formula_map(baseline_sheets)
        original_formulas = {key: value for key, value in all_baseline_formulas.items()
                             if column_number(key[1]) <= (8, 12, 7)[key[0]]}
        assert len(original_formulas) == 133, "Immutable baseline lacks the original 133 formulas"
        assert all(actual_formulas.get(key) == value for key, value in original_formulas.items()), "An original formula changed"
        assert actual_formulas == {**original_formulas, **expected_new}, "Unexpected, missing or changed survey formula"
        tables, baseline_tables = table_map(archive), table_map(baseline_archive)
        assert set(tables) == set(baseline_tables) == {"SkillAcceptance", "SkillSources"}
        for name in tables:
            assert tables[name]["id"] == baseline_tables[name]["id"]
            assert tables[name]["displayName"] == baseline_tables[name]["displayName"] == name
        assert tables["SkillAcceptance"]["ref"] == f"A5:R{last}"
        assert tables["SkillSources"] == baseline_tables["SkillSources"]
        assert tables["SkillSources"]["ref"] == f"A5:G{len(view['Sources']) + 5}"
        if proof["Mode"] == "SURVEY_COLUMNS":
            baseline_values = archive_cells(baseline_archive, baseline_sheets)
            limits = ((8, 31), (12, last), (7, len(view["Sources"]) + 5))
            for index, (max_column, max_row) in enumerate(limits):
                addresses = set(baseline_values[index]) | set(values[index])
                for address in addresses:
                    if column_number(address) <= max_column and int(re.search(r"[0-9]+$", address)[0]) <= max_row:
                        assert same_saved_value(values[index].get(address), baseline_values[index].get(address)), ("Original value changed", index, address)
    progress, detail, _ = values
    assert [detail[f"{column}5"] for column in "MNOPQR"] == SURVEY_HEADERS
    assert progress["I3"] == "本轮巡检（含专项及未登记，先记录问题）"
    assert [progress[f"{column}5"] for column in "IJKLMN"] == ["沿用已通过", "已施放待审核", "失败", "未执行", "待巡检", "已发送待核"]
    rows = derived["Rows"]
    assert len(rows) == len(view["Skills"])
    by_key = {row["Key"]: row for row in rows}
    assert len(by_key) == len(rows) and set(by_key) == {row["Key"] for row in view["Skills"]}
    detail_cells = {cell.get("r"): cell for cell in sheets[1].findall(".//s:c", NS)}
    counts = Counter()
    xml_eol_normalized_cells = 0
    date_types = Counter()
    date_quantized_rows = 0
    for index, skill in enumerate(view["Skills"], 6):
        row = by_key[skill["Key"]]
        assert detail[f"L{index}"] == row["Key"]
        status = row["Result"]
        assert isinstance(status, str) and (status in ("沿用已通过", "已施放，待审核", "失败", "未巡检", "已发送，释放未证")
                                             or (status.startswith("未执行：") and len(status) > 4)), status
        for column, field in zip("NOPQR", ("Result", "Reason", "Input", "Evidence", "Batch")):
            expected = str(row[field] or "")
            # XML 1.0 normalizes literal CRLF/CR in shared text to LF.
            # Preserve the raw diagnostic in Derived/native originals and
            # compare only this specified serialization normalization here.
            normalized = expected.replace("\r\n", "\n").replace("\r", "\n")
            xml_eol_normalized_cells += normalized != expected
            expected = normalized
            if expected.startswith(("=", "+", "@")):
                expected = "'" + expected
            assert (detail.get(f"{column}{index}") or "") == expected, (skill["Key"], column)
        saved_date = detail.get(f"M{index}")
        if row["CheckedAt"]:
            timestamp = datetime.fromisoformat(row["CheckedAt"].replace("Z", "+00:00"))
            assert timestamp.tzinfo is not None
            cell_type = detail_cells[f"M{index}"].get("t")
            date_types[cell_type or "n"] += 1
            if cell_type == "d":
                assert isinstance(saved_date, str)
                saved_timestamp = datetime.fromisoformat(saved_date.replace("Z", "+00:00"))
                assert saved_timestamp.tzinfo is not None, (skill["Key"], saved_date)
                expected_timestamp = timestamp.astimezone(timezone.utc) + timedelta(hours=8)
                difference = saved_timestamp.astimezone(timezone.utc) - expected_timestamp
                # The actual Artifact export roundtrip emits typed OOXML dates
                # exactly or one millisecond earlier after serial conversion.
                # Keep that measured one-sided precision bound; do not accept
                # text dates, timezone drift, or a general timing tolerance.
                assert -timedelta(milliseconds=1) <= difference <= timedelta(0), (skill["Key"], saved_date, expected_timestamp.isoformat())
                date_quantized_rows += difference != timedelta(0)
            else:
                assert cell_type in (None, "n"), (skill["Key"], cell_type)
                serial = timestamp.astimezone(timezone.utc).timestamp() / 86400 + 25569 + 8 / 24
                assert saved_date is not None and abs(float(saved_date) - serial) < 1e-8, (skill["Key"], saved_date, serial)
        else:
            assert saved_date in (None, ""), (skill["Key"], saved_date)
        group = "未执行：*" if status.startswith("未执行：") else status
        counts[(skill["Profession"], group)] += 1
    totals = [0] * 6
    for index, profession in enumerate(view["Summary"], 6):
        expected = [counts[(profession["Profession"], status)] for status in SURVEY_RESULTS]
        assert [int(float(progress[f"{column}{index}"])) for column in "IJKLMN"] == expected
        totals = [left + right for left, right in zip(totals, expected)]
    assert [int(float(progress[f"{column}28"])) for column in "IJKLMN"] == totals
    assert sum(totals) == len(rows)
    return {"SurveyRows": len(rows), "SurveyTotals": dict(zip(SURVEY_RESULTS, totals)),
            "PreservedOriginalFormulaCount": 133, "AddedSurveyFormulaCount": 132,
            "SurveyDerivedSha256": survey["Derived"]["Sha256"],
            "SurveyTextXmlEolNormalizedCells": xml_eol_normalized_cells,
            "SurveyDateTypes": dict(date_types), "SurveyDateQuantizedRows": date_quantized_rows,
            "SurveyDateVerification": "Every nonempty typed OOXML date or numeric serial matches Derived UTC+8; typed d allows only the observed 0..1 millisecond downward export quantization. Text dates are rejected."}

def main():
    folder = ROOT / "work/artifacts/skill-release-acceptance"
    proof = json.loads((folder / "export-proof.json").read_text(encoding="utf-8-sig"))
    view_bytes = (ROOT / "work/exports/skill-release-acceptance/current-view.json").read_bytes()
    view = json.loads(view_bytes.decode("utf-8-sig"))
    book = Path(proof["Output"])
    assert hashlib.sha256(book.read_bytes()).hexdigest() == proof["Sha256"]
    assert hashlib.sha256(view_bytes).hexdigest() == proof["ViewSha256"]
    with zipfile.ZipFile(book) as archive:
        sheets = [ET.fromstring(archive.read(f"xl/worksheets/sheet{i}.xml")) for i in (1, 2, 3)]
        values = archive_cells(archive, sheets)
        progress, detail, sources = values
        expected_totals = [0] * 7
        for index, row in enumerate(view["Summary"], 6):
            expected = [row[k] for k in ("TotalSkillRows", "InputContexts", "Passed", "Failed", "Pending", "Special", "Unresolved")]
            assert progress[f"A{index}"] == row["Profession"]
            assert [int(float(progress[f"{column}{index}"])) for column in "BCDEFGH"] == expected
            expected_totals = [left + right for left, right in zip(expected_totals, expected)]
        assert [int(float(progress[f"{column}28"])) for column in "BCDEFGH"] == expected_totals
        for index, row in enumerate(view["Skills"], 6):
            assert detail[f"L{index}"] == row["Key"]
            assert detail[f"C{index}"] == str(row["SkillId"])
            assert detail[f"F{index}"] == row["Status"]
            assert detail[f"E{index}"] == row["InputKind"]
            assert detail[f"K{index}"] == ("是" if row["Counted"] else "否")
        for index, row in enumerate(view["Sources"], 6):
            assert sources[f"A{index}"] == row["Profession"]
            assert sources[f"B{index}"] == str(row["SkillId"])
        formulas = sum(len(sheet.findall(".//s:f", NS)) for sheet in sheets)
        survey_result = None
        if "SurveyColumns" in proof:
            survey_result = verify_survey(archive, sheets, values, proof, view, view_bytes)
            assert formulas == 265
        else:
            assert formulas == 133
    result = {"WorkbookSha256": proof["Sha256"], "ViewSha256": proof["ViewSha256"],
              "SummaryRows": len(view["Summary"]), "SkillContexts": len(view["Skills"]),
              "SourceRows": len(view["Sources"]), "FormulaCount": formulas, "ErrorCells": 0,
              "Totals": expected_totals, "Passed": expected_totals[2],
              "Verification": "Saved ZIP/XML cached counts, every context key/status/input type/counting flag and every source identity match the current immutable view. Read only; native Excel UI not asserted."}
    if survey_result is not None:
        result.update(survey_result)
    target = folder / "saved-file-verification.json"
    target.write_text(json.dumps(result, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(result, ensure_ascii=False))

if __name__ == "__main__":
    main()
