"""Audit independent RMI research/adapter progress axes without inventing completion."""

from __future__ import annotations

import argparse
import csv
import hashlib
import json
import re
from collections import Counter, defaultdict
from pathlib import Path

from annotate_rmi_map import join_rows

ROOT = Path(__file__).resolve().parents[2]
DEFAULT_COMPARISON = "work/exports/v15-server_ff7e039fe330/rmi-comparison-20261009/comparison-v11"
AXIS_LABELS = {
    "registryInventory": ("登记清单", "只计注册清单覆盖"),
    "v15PcConfirmedBusiness": ("已确认业务对应", "职责对应不等于实现完成"),
    "v15PcBusinessResearch": ("业务研究含候选", "排除结构顺序候选及未知项"),
    "currentAnnotated": ("当前注解", "包括各种确认状态"),
    "currentConfirmedWire": ("线格式确认", "不授权相应游戏业务"),
    "currentDeclaredCodec": ("codec声明", "以每项实现范围为准"),
    "currentConfirmedClientSubset": ("实机子集", "仅限已登记验收范围"),
    "currentPacketObserved": ("报文观察", "不等于界面或业务验收"),
}
CATEGORIES = {
    "authentication": ("login", "authenticate", "authentication", "receiveticket"),
    "character": ("character", "charcreation", "charname"),
    "npc_shop_dialog": ("npc", "dialog", "shop", "store"),
    "quest_event": ("quest", "mission", "event", "trigger"),
    "scene_spawn": ("reborn", "monster", "biology", "scene", "node", "transport"),
    "combat_skill": ("attack", "damage", "hurt", "skill", "spell", "combat", "buff"),
    "inventory_equipment": ("inventory", "bag", "item", "equip", "mall", "processing"),
    "movement": ("movement", "move", "jump", "position", "airmotion"),
    "eidolon_pet": ("eidolon", "eudemon", "guardian", "pet"),
    "social": ("friend", "family", "guild", "party", "team", "chat", "mail"),
}


def require(condition: bool, message: str) -> None:
    if not condition:
        raise ValueError(message)


def read_json(path: Path) -> object:
    return json.loads(path.read_text(encoding="utf-8-sig"))


def sha256(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


def record(path: Path) -> dict:
    return {"path": path.relative_to(ROOT).as_posix(), "sha256": sha256(path)}


def workspace_path(value: str | Path) -> Path:
    path = Path(value)
    path = (ROOT / path).resolve() if not path.is_absolute() else path.resolve()
    require(path.is_relative_to(ROOT), "Path must remain inside the workspace.")
    return path


def primary(row: dict) -> tuple[str, int]:
    return row["channel"].lower(), row["ordinal"]


def category(name: str) -> dict:
    text = name.lower()
    matches = [
        {"category": label, "terms": [term for term in terms if term in text]}
        for label, terms in CATEGORIES.items()
        if any(term in text for term in terms)
    ]
    return {
        "name": matches[0]["category"] if matches else "unknown",
        "basis": "name_lexical_candidate" if matches else "unknown",
        "matches": matches,
    }


def validate_annotations(current: list[dict], catalog: dict) -> dict:
    registry = {primary(row): row for row in current}
    require(len(registry) == len(current), "Duplicate current channel/ordinal primary key.")
    wire_keys = {(row["channel"].lower(), row["wire_id"]) for row in current}
    require(len(wire_keys) == len(current), "Duplicate current scoped wire ID.")
    result = {}
    for annotation in catalog["annotations"]:
        key = primary(annotation)
        require(key not in result, "Duplicate annotation primary key.")
        require(key in registry, "Unmatched annotation; refusing to count it as progress.")
        row = registry[key]
        require(
            annotation["wireId"] == row["wire_id"]
            and annotation["direction"] == row["direction"]
            and int(annotation["factoryRva"], 16) == int(row["factory_rva"], 16),
            "Annotation wire/factory/direction identity drift.",
        )
        result[key] = annotation
    return result


def validate_crosswalk(current: list[dict], old: list[dict], crosswalk: list[dict]) -> dict:
    old_keys = {(row["table"], row["ordinal"]) for row in old}
    require(len(old_keys) == len(old), "Duplicate V15 table/ordinal primary key.")
    pc = {(row["direction"], row["template_index"]): row for row in old if row["table"] == "PC"}
    require(len(pc) == sum(row["table"] == "PC" for row in old), "Duplicate PC template key.")
    zone = {row["ordinal"]: row for row in current if row["channel"] == "Zone"}
    result = {}
    statuses = {"confirmed_business", "business_candidate", "sequence_candidate", "unmapped"}
    for row in crosswalk:
        key = row["v15_direction"], row["v15_template_index"]
        require(key not in result and key in pc, "Duplicate/unmatched crosswalk PC identity.")
        source = pc[key]
        require(
            row["v15_wire_id"] == source["wire_id"]
            and row["v15_factory_va"].lower() == source["factory_va"].lower()
            and row["v15_class"] == source["class_name"],
            "Crosswalk V15 identity drift.",
        )
        require(row["mapping_status"] in statuses, "Unknown crosswalk status.")
        candidates = row["impact_ordinals"]
        require(
            len(candidates)
            == row["impact_candidate_count"]
            == len(row["impact_wire_ids"])
            == len(row["impact_factory_vas"])
            and len(set(candidates)) == len(candidates),
            "Crosswalk candidate cardinality mismatch.",
        )
        for index, ordinal in enumerate(candidates):
            require(ordinal in zone, "Crosswalk references an unknown current Zone ordinal.")
            target = zone[ordinal]
            require(
                target["wire_id"] == row["impact_wire_ids"][index]
                and target["factory_va"].lower() == row["impact_factory_vas"][index].lower()
                and target["direction"] == source["direction"],
                "Crosswalk candidate current identity/direction drift.",
            )
        result[key] = row
    require(set(result) == set(pc), "Crosswalk does not cover the complete V15 PC registry.")
    return result


def axis(numerator: int, denominator: int, scope: str) -> dict:
    return {
        "numerator": numerator,
        "denominator": denominator,
        "percent": round(100 * numerator / denominator, 4) if denominator else None,
        "scope": scope,
    }


def progress_axes(current: list[dict], old: list[dict], crosswalk: list[dict], catalog: dict):
    annotations = catalog["annotations"]
    statuses = Counter(row["mapping_status"] for row in crosswalk)
    pc_count = sum(row["table"] == "PC" for row in old)
    return {
        "registryInventory": axis(len(current), len(current), "Inventory coverage, not handlers."),
        "v15PcConfirmedBusiness": axis(
            statuses["confirmed_business"], pc_count, "Business correspondence, not implementation."
        ),
        "v15PcBusinessResearch": axis(
            statuses["confirmed_business"] + statuses["business_candidate"],
            pc_count,
            "Confirmed plus business candidates; excludes sequence candidates and unknowns.",
        ),
        "currentAnnotated": axis(len(annotations), len(current), "Annotated entries, any status."),
        "currentConfirmedWire": axis(
            sum(row["wireStatus"] == "confirmed" for row in annotations),
            len(current),
            "Confirmed wire layout only; does not authorize gameplay.",
        ),
        "currentDeclaredCodec": axis(
            sum(row["implementation"]["codecImplemented"] for row in annotations),
            len(current),
            "Catalog codec declarations; exact implementation.scope applies.",
        ),
        "currentConfirmedClientSubset": axis(
            sum(row["clientValidation"]["status"] == "confirmedSubset" for row in annotations),
            len(current),
            "Only the recorded clientValidation.scope; not whole feature acceptance.",
        ),
        "currentPacketObserved": axis(
            sum(row["clientValidation"]["status"] == "packetObserved" for row in annotations),
            len(current),
            "Packet observed, not UI acceptance or successful business.",
        ),
        "wholeMigration": {
            "percent": None,
            "reason": "No whole-message completion contract; independent axes are not averaged.",
        },
    }


def dispatch_inventory() -> dict:
    """Bounded C# syntax observation; records explicit routes, never full feature support."""
    # Client wire primitives/codecs have one compile owner outside the legacy
    # application. Include both source regions without inventing new RMI support.
    protocol_dirs = (
        ROOT / "src/server/Shared/Impact.Gameplay.Core/Protocol",
        ROOT / "src/server/Shared/Impact.Client.Protocol",
    )
    files = [path for directory in protocol_dirs for path in directory.rglob("*.cs")]
    paths = {
        "LocalServer": ROOT / "src/server/Services/Impact.Game/Composition/LocalServer.cs",
        "ZoneSession": ROOT / "src/server/Services/Impact.Game/SceneCompatibility/ZoneSession.cs",
        "CharacterSession": ROOT / "src/server/Services/Impact.Game/Characters/CharacterSession.cs",
    }
    text = {path.stem: path.read_text(encoding="utf-8-sig") for path in files}
    text.update({name: path.read_text(encoding="utf-8-sig") for name, path in paths.items()})
    constants = {}
    for name, code in text.items():
        for token, value in re.findall(r"const ushort (\w+)\s*=\s*([^;]+);", code):
            constants[f"{name}.{token}"] = value.strip()

    def resolve(token: str, owner: str | None = None, seen: frozenset = frozenset()) -> int:
        token = token.strip()
        if token.isdecimal():
            return int(token)
        key = token if "." in token else f"{owner}.{token}"
        require(key in constants and key not in seen, f"Unresolved source dispatch token: {key}")
        return resolve(constants[key], owner, seen | {key})

    def conditions(code: str) -> set[int]:
        expressions = re.findall(r"if\s*\(\s*message\s+(?:==|is)\s+([^)]*)\)", code)
        return {
            resolve(token)
            for expr in expressions
            for token in re.split(r"\s+or\s+", expr.split("&&", 1)[0])
            if token.strip()
        }

    server = text["LocalServer"]
    login_start = server.index("switch (message)")
    world_start = server.index("else if (endpoint == Endpoint.World)", login_start)
    zone_start = server.index("if (message == ZonePackets.LoginMessage", world_start)
    login = {int(value) for value in re.findall(r"case (\d+)\b", server[login_start:world_start])}
    world = conditions(server[world_start:zone_start])
    world |= {int(value) for value in re.findall(r"case (\d+)\b", text["CharacterSession"])}
    zone_core = text["ZoneSession"].split("private async Task HandleNpcInteractionAsync", 1)[0]
    zone = conditions(zone_core) | {resolve("ZonePackets.LoginMessage")}
    sequence = re.search(r"RequestSequence.*?\[([^]]+)\]", text["ZoneInitializationPackets"], re.S)
    require(sequence is not None, "Scene initialization dispatch sequence was not found.")
    zone |= {int(value) for value in re.findall(r"\d+", sequence[1])}
    eidolon = re.search(
        r"IsMessage\(ushort message\)\s*=>\s*message is (.*?);", text["EidolonRequests"], re.S
    )
    require(eidolon is not None, "Eidolon request predicate was not found.")
    zone |= {resolve(token, "EidolonRequests") for token in re.split(r"\s+or\s+", eidolon[1])}
    return {
        "basis": "Bounded current C# syntax observation, not compiler or whole-business proof.",
        "recognized": {"Login": sorted(login), "World": sorted(world), "Zone": sorted(zone)},
        "defaultPaths": {
            "Login": "Unsupported or repeated local login request: exception/disconnect.",
            "World": "ArchiveUnknownAsync: opaque capture only, no successful business reply.",
            "Zone": "ArchiveUnknownAsync after ZoneSession returns false: opaque capture only.",
        },
        "sourceFiles": [record(path) for path in sorted(files + list(paths.values()))],
    }


def build_tables(current, old, crosswalk, catalog, dispatch):
    annotations = validate_annotations(current, catalog)
    mappings = validate_crosswalk(current, old, crosswalk)
    inbound = defaultdict(list)
    for mapping in crosswalk:
        for ordinal in mapping["impact_ordinals"]:
            inbound[("zone", ordinal)].append(mapping)
    impact_rows = []
    for row in current:
        key = primary(row)
        annotation = annotations.get(key)
        implementation = annotation["implementation"] if annotation else {}
        validation = annotation["clientValidation"] if annotation else {}
        related = inbound.get(key, [])
        name = annotation["analysisName"] if annotation else ""
        recognized = row["wire_id"] in dispatch.get("recognized", {}).get(row["channel"], [])
        impact_rows.append(
            {
                **row,
                "annotationStatus": "annotated" if annotation else "unknown",
                "analysisName": name,
                "businessCategory": category(name),
                "v15ConfirmedBusiness": [
                    r["v15_class"] for r in related if r["mapping_status"] == "confirmed_business"
                ],
                "v15BusinessCandidates": [
                    r["v15_class"] for r in related if r["mapping_status"] == "business_candidate"
                ],
                "v15SequenceCandidateCount": sum(
                    r["mapping_status"] == "sequence_candidate" for r in related
                ),
                "v15Mappings": [
                    {
                        k: mapping[k]
                        for k in (
                            "v15_direction",
                            "v15_template_index",
                            "v15_wire_id",
                            "v15_class",
                            "v15_factory_va",
                            "mapping_status",
                            "mapping_reason",
                            "evidence",
                        )
                    }
                    for mapping in related
                ],
                "wireStatus": annotation["wireStatus"] if annotation else "unknown",
                "semanticStatus": annotation["semanticStatus"] if annotation else "unknown",
                "codecImplemented": implementation.get("codecImplemented"),
                "handling": implementation.get("handling", "unknown"),
                "implementationScope": implementation.get("scope", ""),
                "localPolicies": implementation.get("localPolicies", []),
                "clientValidation": validation.get("status", "unknown"),
                "clientValidationScope": validation.get("scope", ""),
                "fieldAnnotations": annotation.get("fields", []) if annotation else [],
                "evidence": annotation.get("evidence", {}) if annotation else {},
                "sourceDispatch": "explicit_branch"
                if recognized and row["direction"] == "c2s"
                else "fallback_only"
                if row["direction"] == "c2s"
                else "not_inbound_dispatch",
            }
        )
    v15_rows = []
    for row in old:
        mapping = (
            mappings.get((row["direction"], row["template_index"]))
            if row["table"] == "PC"
            else None
        )
        targets = []
        if mapping:
            by_ordinal = {r["ordinal"]: r for r in impact_rows if r["channel"] == "Zone"}
            targets = [by_ordinal[ordinal] for ordinal in mapping["impact_ordinals"]]
        v15_rows.append(
            {
                **row,
                "scope": "client_PC"
                if row["table"] == "PC"
                else "internal_interface_separate_denominator",
                "businessCategory": category(row["class_name"]),
                "mappingStatus": mapping["mapping_status"]
                if mapping
                else "not_current_client_comparison",
                "mappingReason": mapping["mapping_reason"]
                if mapping
                else "Internal V15 table; old wire ID is not a current protocol.",
                "mappingEvidence": mapping.get("evidence", {}) if mapping else {},
                "currentCandidates": [
                    {
                        k: target[k]
                        for k in (
                            "channel",
                            "ordinal",
                            "wire_id",
                            "factory_va",
                            "direction",
                            "analysisName",
                            "codecImplemented",
                            "handling",
                            "implementationScope",
                            "clientValidation",
                            "clientValidationScope",
                        )
                    }
                    for target in targets
                ],
                "migrationComplete": None,
            }
        )
    return impact_rows, v15_rows


def write_json(path: Path, value: object) -> None:
    with path.open("x", encoding="utf-8", newline="") as stream:
        json.dump(value, stream, ensure_ascii=False, indent=2)
        stream.write("\n")


def write_csv(path: Path, rows: list[dict]) -> None:
    with path.open("x", encoding="utf-8-sig", newline="") as stream:
        writer = csv.DictWriter(stream, fieldnames=list(rows[0]))
        writer.writeheader()
        for row in rows:
            writer.writerow(
                {
                    key: json.dumps(value, ensure_ascii=False)
                    if isinstance(value, (list, dict))
                    else value
                    for key, value in row.items()
                }
            )


def render_report(progress: dict) -> str:
    def cell(value: object) -> str:
        if value is None or value == "":
            return "unknown"
        text = json.dumps(value) if isinstance(value, bool) else str(value)
        return text.replace("|", "\\|").replace("\r", "").replace("\n", "<br>")

    lines = [
        "# RMI全量归类与独立进度轴",
        "",
        "日期：2026-10-09。",
        "本报告由 `task rmi:progress` 重复计算。全量表保留当前身份及精确scope；"
        "候选、codec、拒绝处理和实机子集不合并成整体移植完成率。",
        "",
        "## 独立分母与百分比",
        "",
        "| 轴 | 分子/分母 | 百分比 | 含义 |",
        "| --- | ---: | ---: | --- |",
    ]
    for name, value in progress["axes"].items():
        if "numerator" in value:
            label, explanation = AXIS_LABELS[name]
            lines.append(
                f"| {label} | {value['numerator']}/{value['denominator']} | "
                f"{value['percent']:.2f}% | {explanation}；{value['scope']} |"
            )
    lines += [
        "",
        "整体移植完成率：**未定义**。业务对应只证明职责匹配；结构顺序候选不能用于生成当前消息编号、codec或处理器。",
        "本次V15 corpus是ZoneServer内五张注册表，不代表全部V15服务端；"
        "独立MissionServer注册表研究不自动并入或扩大这里的分母。",
        "MissionServer新发现的Mission 287项与Central 7项暂记futureInputs/pending；"
        "前者的类名集合与Zone Mission表相同，仍待核对角色、方向、wire和完整样本身份。"
        "它们没有加入本次1212项，不按跨模块factory地址去重，也不预先宣称全服务端已登记。",
        "",
        "## 精确登记状态",
        "",
    ]
    for name, values in progress["annotationCounts"].items():
        lines.append(f"- `{name}`：`{json.dumps(values, ensure_ascii=False, sort_keys=True)}`。")
    lines += [
        "",
        f"这些状态来自{progress['counts']['currentAnnotated']}项注解的精确scope，"
        "不是新的全业务完成声明。"
        f"未注解{progress['counts']['currentUnannotated']}项保留unknown，"
        "而非默认认定已有codec或安全回复。",
        "",
        "## 实际源码入口",
        "",
    ]
    for channel, value in progress["dispatchCoverage"].items():
        lines.append(
            f"- {channel}：显式入口 {value['numerator']}/{value['denominator']}"
            f"（{value['percent']:.2f}%）；只计分派覆盖，仍需看处理范围。"
        )
    overall = progress["dispatchOverall"]
    lines.append(
        f"- 全部当前C2S：{overall['numerator']}/{overall['denominator']}"
        f"（{overall['percent']:.2f}%）有显式分支；包含拒绝与只接收。"
    )
    lines += [
        "",
        "源码观察记录直接比较/is入口、初始化序列、CharacterSession与源神谓词；它不是完整C#语义分析。Login默认异常断连，World/Zone未处理项进入opaque归档，不能算业务处理。",
        "",
        "本轮四条Zone请求的处理与验证范围直接来自本次 `progress.impact` 登记：",
        "",
        "| 当前身份 | handling | codecImplemented | implementationScope |"
        " clientValidation | clientValidationScope | sourceDispatch |",
        "| --- | --- | --- | --- | --- | --- | --- |",
    ]
    request_rows = {
        row["wire_id"]: row
        for row in progress["impact"]
        if row["channel"] == "Zone" and row["direction"] == "c2s"
    }
    for wire_id in (31053, 59811, 56923, 5016):
        row = request_rows.get(wire_id, {})
        fields = [
            f"Zone:{row.get('ordinal', 'unknown')}/C{wire_id}",
            *(
                row.get(field)
                for field in (
                    "handling",
                    "codecImplemented",
                    "implementationScope",
                    "clientValidation",
                    "clientValidationScope",
                    "sourceDispatch",
                )
            ),
        ]
        lines.append("| " + " | ".join(cell(value) for value in fields) + " |")
    lines += [
        "",
        "上述声明按当前注解输出，不预设成功或拒绝。World38752及其他记录也以全量表中的"
        "handling、implementationScope、clientValidationScope与源码观察为准；"
        "工具不自动判定登记与源码的语义差异，也不把显式分派或partial登记计为整条业务完成。",
        "",
        "## 表与用途边界",
        "",
    ]
    lines.append(
        f"V15五表 {progress['counts']['v15Total']} 项，其中PC {progress['counts']['v15Pc']}；"
        f"其余 {progress['counts']['v15Internal']} 项单列内部接口分母："
        f"`{json.dumps(progress['counts']['v15Tables'], sort_keys=True)}`。"
        "内部接口不是当前客户端遗漏，也不能复刻旧ID直接接线。"
    )
    lines += [
        "",
        "B21已接的本地生成候选模块见[当前生成输入](impact-generator-adaptation-b21-20261009.md)与"
        "[Mission数量控制参考](v15-mission-spawn-population-b21-20261009.md)。"
        "本地模块复用业务不等于349项旧内部消息已经逐条移植，不能据此提高packet完成率。",
    ]
    lines += [
        "",
        "当前按channel+ordinal及channel+wire唯一身份登记，跨channel同wire允许；"
        "当前注册总1140不等于1129个全局不同wire编号。"
        "所有annotation必须匹配当前工厂、方向、ID、样本与原map hash；输入漂移即停止。",
        "",
        "业务分类仅按已有analysisName/V15 class_name词法产生候选，保留匹配term/basis；"
        "它不新增业务语义。未命名保持unknown。每个当前1140项及旧1212项保留身份、"
        "对应状态、codec/handling及clientValidation精确scope。",
        "",
        "产物目录：`"
        + progress["outputDirectory"]
        + "`。`impact-progress.csv`、`v15-progress.csv`可筛选；"
        "`progress.json`包含分母、来源SHA、全量记录及源码观察。新输出目录与报告均不得覆盖历史文件。",
        "",
        "本工具不执行IDA、SQLite写入、codec生成、网络发包、运行服务或部署；未实现消息需要当前独立映射及业务模块资格后再逐项接入。",
        "",
    ]
    return "\n".join(lines).rstrip() + "\n"


def run(comparison: Path, catalog_path: Path, output: Path, report_path: Path | None) -> dict:
    require(
        not output.exists() and output.is_relative_to(ROOT / "work/exports"),
        "Output must be a new work/exports directory.",
    )
    if report_path:
        require(
            not report_path.exists() and report_path.is_relative_to(ROOT / "docs/findings"),
            "Report must be a new docs/findings file.",
        )
    manifest_path = comparison / "manifest.json"
    manifest = read_json(manifest_path)
    bindings = [record(manifest_path)]
    for binding in manifest["inputs"].values():
        path = workspace_path(binding["path"])
        require(sha256(path) == binding["sha256"], f"Comparison input hash drift: {path.name}")
        bindings.append(record(path))
    require(
        catalog_path == workspace_path(manifest["inputs"]["annotations"]["path"]),
        "Catalog path differs from comparison binding.",
    )
    for name, expected in manifest["outputs"].items():
        path = comparison / name
        require(
            path.resolve().is_relative_to(comparison),
            "Output binding escaped comparison directory.",
        )
        require(sha256(path) == expected, f"Comparison output hash drift: {name}")
        bindings.append(record(path))
    current = read_json(comparison / "impact-registry.json")
    old = read_json(comparison / "v15-network-registry.json")
    crosswalk = read_json(comparison / "pc-sequence-crosswalk.json")
    catalog = read_json(catalog_path)
    raw_map = read_json(workspace_path(manifest["inputs"]["map"]["path"]))
    join_rows(raw_map, catalog, manifest["inputs"]["map"]["sha256"])
    require(catalog["gameSha256"] == manifest["impactSha256"], "Comparison module identity drift.")
    require(
        len(current) == manifest["impactScopedMessages"]
        and len(old) == manifest["v15ScopedMessages"],
        "Registry count drift.",
    )
    require(
        dict(Counter(row["mapping_status"] for row in crosswalk)) == manifest["crosswalkStatus"],
        "Crosswalk count drift.",
    )
    dispatch = dispatch_inventory()
    impact_rows, old_rows = build_tables(current, old, crosswalk, catalog, dispatch)
    directions = Counter(row["channel"] + "/" + row["direction"] for row in current)
    coverage = {}
    for channel, recognized in dispatch["recognized"].items():
        actual = {
            row["wire_id"]
            for row in current
            if row["channel"] == channel and row["direction"] == "c2s"
        }
        require(
            set(recognized) <= actual, "Source handler is absent from the current inbound registry."
        )
        coverage[channel] = axis(
            len(recognized), len(actual), "Explicit branch only, not successful business."
        )
    annotation_counts = {
        key: dict(Counter(row[key] for row in catalog["annotations"]))
        for key in ("wireStatus", "semanticStatus", "direction", "channel")
    }
    for parent, key in (
        ("implementation", "codecImplemented"),
        ("implementation", "handling"),
        ("clientValidation", "status"),
    ):
        annotation_counts[parent + "." + key] = dict(
            Counter(str(row[parent][key]) for row in catalog["annotations"])
        )
    pc_count = sum(row["table"] == "PC" for row in old)
    output.mkdir(parents=True, exist_ok=False)
    tool_source = Path(__file__).resolve()
    tool_snapshot = output / "audit_rmi_migration.py.snapshot"
    tool_snapshot.write_bytes(tool_source.read_bytes())
    validator_source = tool_source.with_name("annotate_rmi_map.py")
    validator_snapshot = output / "annotate_rmi_map.py.snapshot"
    validator_snapshot.write_bytes(validator_source.read_bytes())
    tool_binding = {
        **record(tool_snapshot),
        "sourcePath": tool_source.relative_to(ROOT).as_posix(),
        "recordedSha256": sha256(tool_source),
    }
    progress = {
        "schemaVersion": 1,
        "identity": {"impactSha256": manifest["impactSha256"], "v15Sha256": manifest["v15Sha256"]},
        "outputDirectory": output.relative_to(ROOT).as_posix(),
        "inputs": bindings,
        "tool": tool_binding,
        "toolDependencies": [record(validator_snapshot)],
        "corpusScope": {
            "current": "Impact game.bin Login/World/Zone scoped registry",
            "v15": "ZoneServer five registered tables only; not all V15 server modules",
            "crossModuleFactoryDeduplication": False,
        },
        "futureInputs": [
            {
                "module": "V15 MissionServer",
                "status": "pending_peer_registry_and_sample_identity_validation",
                "preliminaryTables": {"Mission": 287, "Central": 7},
                "includedInCurrentDenominators": False,
                "basis": "Separate B22 read-only investigation; not a verified input binding.",
                "nextComparisonMustUseNewDirectory": True,
            }
        ],
        "counts": {
            "currentTotal": len(current),
            "currentAnnotated": len(catalog["annotations"]),
            "currentUnannotated": len(current) - len(catalog["annotations"]),
            "currentScopedDirections": dict(directions),
            "v15Total": len(old),
            "v15Pc": pc_count,
            "v15Internal": len(old) - pc_count,
            "v15Tables": dict(Counter(row["table"] for row in old)),
            "crosswalkStatus": manifest["crosswalkStatus"],
        },
        "axes": progress_axes(current, old, crosswalk, catalog),
        "annotationCounts": annotation_counts,
        "dispatchCoverage": coverage,
        "dispatchOverall": axis(
            sum(len(values) for values in dispatch["recognized"].values()),
            sum(row["direction"] == "c2s" for row in current),
            "Explicit branches include rejection/opaque/subset paths; not successful business.",
        ),
        "dispatchObservation": dispatch,
        "impact": impact_rows,
        "v15": old_rows,
    }
    write_json(output / "progress.json", progress)
    write_csv(output / "impact-progress.csv", impact_rows)
    write_csv(output / "v15-progress.csv", old_rows)
    if report_path:
        report_path.parent.mkdir(parents=True, exist_ok=True)
        with report_path.open("x", encoding="utf-8", newline="") as stream:
            stream.write(render_report(progress))
    files = [
        record(output / name)
        for name in ("progress.json", "impact-progress.csv", "v15-progress.csv")
    ]
    if report_path:
        files.append(record(report_path))
    write_json(
        output / "manifest.json",
        {
            "schemaVersion": 1,
            "inputs": bindings,
            "sourceFiles": dispatch["sourceFiles"],
            "tool": progress["tool"],
            "toolDependencies": progress["toolDependencies"],
            "outputs": files,
        },
    )
    return {
        "counts": progress["counts"],
        "axes": progress["axes"],
        "dispatchCoverage": coverage,
        "manifest": record(output / "manifest.json"),
    }


def self_test() -> None:
    current = [
        {
            "channel": ch,
            "ordinal": 0,
            "wire_id": 1,
            "direction": "c2s",
            "factory_rva": "0x1",
            "factory_va": "0x140000001",
        }
        for ch in ("Login", "Zone")
    ]
    annotation = {
        "channel": "zone",
        "ordinal": 0,
        "wireId": 1,
        "direction": "c2s",
        "factoryRva": "0x1",
        "wireStatus": "confirmed",
        "clientValidation": {"status": "confirmedSubset"},
        "implementation": {"codecImplemented": True},
    }
    require(
        len(validate_annotations(current, {"annotations": [annotation]})) == 1,
        "Cross-channel wire ID collision was rejected.",
    )
    for field, value in (
        ("ordinal", 9),
        ("wireId", 9),
        ("direction", "s2c"),
        ("factoryRva", "0x2"),
    ):
        try:
            validate_annotations(current, {"annotations": [{**annotation, field: value}]})
        except ValueError:
            pass
        else:
            raise AssertionError("Annotation identity mismatch was accepted.")
    for rows, annotation_rows in (
        (current + current[:1], [annotation]),
        (current, [annotation, annotation]),
    ):
        try:
            validate_annotations(rows, {"annotations": annotation_rows})
        except ValueError:
            pass
        else:
            raise AssertionError("Duplicate primary key was accepted.")
    old_identity = {
        "table": "PC",
        "ordinal": 7,
        "direction": "c2s",
        "template_index": 5,
        "wire_id": 70,
        "factory_va": "0x695e60",
        "class_name": "CNE_CZ_ZoneServerMeleeAttack",
    }
    mapping = {
        "v15_direction": "c2s",
        "v15_template_index": 5,
        "v15_wire_id": 70,
        "v15_factory_va": "0x695e60",
        "v15_class": old_identity["class_name"],
        "mapping_status": "confirmed_business",
        "impact_candidate_count": 1,
        "impact_ordinals": [0],
        "impact_wire_ids": [1],
        "impact_factory_vas": ["0x140000001"],
    }
    require(
        len(validate_crosswalk(current, [old_identity], [mapping])) == 1,
        "A valid business identity was rejected.",
    )
    for field, value in (
        ("v15_factory_va", "0x1"),
        ("impact_factory_vas", ["0x1"]),
        ("impact_wire_ids", [9]),
        ("impact_candidate_count", 2),
    ):
        try:
            validate_crosswalk(current, [old_identity], [{**mapping, field: value}])
        except ValueError:
            pass
        else:
            raise AssertionError("Crosswalk identity/cardinality drift was accepted.")
    try:
        run(ROOT, ROOT, ROOT / "work/exports", None)
    except ValueError:
        pass
    else:
        raise AssertionError("Existing output directory was accepted for overwrite.")
    old = [{"table": "PC"} for _ in range(4)] + [{"table": "Mission"}]
    crosswalk = [
        {"mapping_status": status}
        for status in ("confirmed_business", "business_candidate", "sequence_candidate", "unmapped")
    ]
    axes = progress_axes(current, old, crosswalk, {"annotations": [annotation]})
    require(
        axes["v15PcBusinessResearch"]["numerator"] == 2
        and axes["v15PcBusinessResearch"]["denominator"] == 4,
        "Sequence/internal interfaces inflated the business axis.",
    )
    require(
        axes["currentConfirmedClientSubset"]["numerator"] == 1
        and axes["wholeMigration"]["percent"] is None,
        "Subset acceptance became whole-message completion.",
    )
    require(
        category("")["name"] == "unknown"
        and category("RequestNpcShop")["basis"] == "name_lexical_candidate",
        "Lexical business categories became confirmed semantics.",
    )
    report_progress = {
        "axes": {},
        "annotationCounts": {},
        "counts": {
            "currentAnnotated": 3,
            "currentUnannotated": 1,
            "v15Total": 0,
            "v15Pc": 0,
            "v15Internal": 0,
            "v15Tables": {},
        },
        "dispatchCoverage": {},
        "dispatchOverall": {"numerator": 0, "denominator": 0, "percent": 0.0},
        "outputDirectory": "work/exports/self-test",
        "impact": [
            {
                "channel": "Zone",
                "direction": "c2s",
                "ordinal": 5,
                "wire_id": 31053,
                "handling": "partial",
                "codecImplemented": True,
                "implementationScope": "supported subset | pending other modes",
                "clientValidation": "pending",
                "clientValidationScope": "await real client",
                "sourceDispatch": "explicit_branch",
            },
            {
                "channel": "Zone",
                "direction": "c2s",
                "ordinal": 9,
                "wire_id": 59811,
            },
            {
                "channel": "Zone",
                "direction": "c2s",
                "ordinal": 12,
                "wire_id": 56923,
                "handling": "rejectOnly",
                "codecImplemented": False,
                "implementationScope": "still rejected",
            },
            {"channel": "World", "direction": "c2s", "wire_id": 31053},
            {"channel": "Zone", "direction": "s2c", "wire_id": 31053},
        ],
    }
    report = render_report(report_progress)
    require(
        "| Zone:5/C31053 | partial | true | supported subset \\| pending other modes |"
        " pending | await real client | explicit_branch |"
        in report
        and "| Zone:12/C56923 | rejectOnly | false | still rejected |" in report
        and "| Zone:9/C59811 | unknown | unknown | unknown |" in report
        and "| Zone:unknown/C5016 | unknown | unknown | unknown |" in report,
        "Report lost current scopes, unknown states or scoped request identity.",
    )
    report_progress["impact"][0]["implementationScope"] = "updated supported subset"
    require(
        "updated supported subset" in render_report(report_progress)
        and "四个源神请求仍拒绝" not in report
        and "五个源神请求仍拒绝" not in report
        and "注解partial包含strict解析和拒绝scope" not in report
        and "World38752注解handling=unimplemented" not in report
        and "（B22）" not in report,
        "Report retained a frozen implementation or batch declaration.",
    )
    print("RMI migration audit self-test PASS")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--comparison-dir", default=DEFAULT_COMPARISON)
    parser.add_argument("--catalog", default="docs/protocols/rmi-semantics.18.0.1.58.json")
    parser.add_argument("--output-dir")
    parser.add_argument("--report")
    parser.add_argument("--self-test", action="store_true")
    args = parser.parse_args()
    if args.self_test:
        self_test()
        return
    parser.error("--output-dir is required") if not args.output_dir else None
    try:
        result = run(
            workspace_path(args.comparison_dir),
            workspace_path(args.catalog),
            workspace_path(args.output_dir),
            workspace_path(args.report) if args.report else None,
        )
    except (ValueError, KeyError, OSError, TypeError) as error:
        parser.error(str(error))
    print(json.dumps(result, ensure_ascii=False))


if __name__ == "__main__":
    main()
