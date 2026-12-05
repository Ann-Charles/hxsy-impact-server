"""Report this workspace's file sizes without following filesystem links."""

from __future__ import annotations

import argparse
import json
import os
import stat
import sys
from collections import defaultdict
from decimal import Decimal, InvalidOperation
from pathlib import Path
from typing import Any

DEFAULT_BUDGET_BYTES = 70_000_000_000
DEFAULT_WARNING_BYTES = 60_000_000_000
REPARSE_POINT = getattr(stat, "FILE_ATTRIBUTE_REPARSE_POINT", 0x400)
WORKSPACE = Path(__file__).absolute().parents[2]


def is_link(info: os.stat_result) -> bool:
    return stat.S_ISLNK(info.st_mode) or bool(
        getattr(info, "st_file_attributes", 0) & REPARSE_POINT
    )


def budget_bytes(value: str) -> int:
    try:
        amount = Decimal(value)
    except InvalidOperation as exc:
        raise argparse.ArgumentTypeError("预算必须是正数（GB，十进制）。") from exc
    if not amount.is_finite() or amount <= 0:
        raise argparse.ArgumentTypeError("预算必须是正数（GB，十进制）。")
    converted = int(amount * 1_000_000_000)
    if converted < 1:
        raise argparse.ArgumentTypeError("预算不能小于 1 字节。")
    return converted


def ranked(groups: dict[str, int]) -> list[dict[str, Any]]:
    return [
        {"path": name, "bytes": size}
        for name, size in sorted(groups.items(), key=lambda item: (-item[1], item[0]))
    ]


def scan_workspace(root: Path, budget: int) -> dict[str, Any]:
    total = 0
    files = 0
    links = 0
    errors: list[dict[str, str]] = []
    top_level: dict[str, int] = defaultdict(int)
    work_level: dict[str, int] = defaultdict(int)

    def record_error(path: Path, operation: str, exc: OSError) -> None:
        errors.append(
            {
                "path": path.relative_to(root).as_posix(),
                "operation": operation,
                "error": str(exc),
            }
        )

    pending = [root]
    while pending:
        directory = pending.pop()
        try:
            info = directory.lstat()
            if is_link(info):
                links += 1
                continue
            with os.scandir(directory) as entries:
                for entry in entries:
                    path = Path(entry.path)
                    try:
                        info = entry.stat(follow_symlinks=False)
                    except OSError as exc:
                        record_error(path, "stat", exc)
                        continue
                    if is_link(info):
                        links += 1
                        continue
                    if stat.S_ISDIR(info.st_mode):
                        pending.append(path)
                        continue
                    if not stat.S_ISREG(info.st_mode):
                        continue
                    size = info.st_size
                    parts = path.relative_to(root).parts
                    total += size
                    files += 1
                    top_level[parts[0] if len(parts) > 1 else "."] += size
                    if parts[0] == "work" and len(parts) > 1:
                        work_level[parts[1] if len(parts) > 2 else "."] += size
        except OSError as exc:
            record_error(directory, "scandir", exc)

    errors.sort(key=lambda item: (item["path"], item["operation"], item["error"]))
    warning_bytes = min(DEFAULT_WARNING_BYTES, budget)
    return {
        "workspace": str(root),
        "budget_bytes": budget,
        "total_bytes": total,
        "within_budget": total <= budget,
        "warningBytes": warning_bytes,
        "warning": total >= warning_bytes,
        "remainingBytes": budget - total,
        "files": files,
        "skipped_links": links,
        "error_count": len(errors),
        "errors": errors,
        "top_level": ranked(top_level),
        "work_level": ranked(work_level),
    }


def report_path(value: str, root: Path) -> Path:
    requested = Path(value)
    target = Path(os.path.abspath(requested if requested.is_absolute() else root / requested))
    temporary = root / "work" / "tmp"
    try:
        relative = target.relative_to(temporary)
    except ValueError as exc:
        raise ValueError("报告只能写入本工作区的 work/tmp/ 内。") from exc
    if not relative.parts or target.suffix.lower() != ".json":
        raise ValueError("报告必须是 work/tmp/ 内的 .json 文件。")
    root_info = root.lstat()
    if is_link(root_info) or not stat.S_ISDIR(root_info.st_mode):
        raise ValueError("工作区根路径必须是普通目录，不能是链接或重解析点。")
    current = root
    for part in target.relative_to(root).parts:
        current /= part
        try:
            info = current.lstat()
        except FileNotFoundError:
            continue
        if is_link(info):
            raise ValueError(f"报告路径不能包含链接或重解析点：{current}")
        if current != target and not stat.S_ISDIR(info.st_mode):
            raise ValueError(f"报告父路径不是目录：{current}")
        if current == target and not stat.S_ISREG(info.st_mode):
            raise ValueError(f"报告目标不是普通文件：{current}")
    return target


def print_summary(result: dict[str, Any]) -> None:
    size = result["total_bytes"]
    budget = result["budget_bytes"]
    state = "预算内" if result["within_budget"] else "超出预算"
    print(
        f"项目占用：{size / 1e9:.2f} GB / {size / 2**30:.2f} GiB；"
        f"预算：{budget / 1e9:g} GB（{state}）"
    )
    print(
        f"文件：{result['files']:,}；跳过链接/重解析点：{result['skipped_links']:,}；"
        f"扫描错误：{result['error_count']:,}"
    )
    if result["warning"]:
        print(
            f"容量提醒：已达到提醒阈值（{result['warningBytes'] / 1e9:g} GB），请清理可重建产物。"
        )
    for title, key in (("一级目录", "top_level"), ("work 二级目录", "work_level")):
        print(f"{title}（按大小降序，. 表示直属文件）：")
        for group in result[key]:
            print(f"  {group['path']}: {group['bytes'] / 1e9:.2f} GB")
    for error in result["errors"][:5]:
        print(f"  错误 {error['path']} ({error['operation']}): {error['error']}")


def main() -> int:
    parser = argparse.ArgumentParser(
        description="统计本工作区文件大小，跳过全部链接/重解析点，不读取文件内容。"
    )
    parser.add_argument("--check", action="store_true", help="超预算或扫描有错误时返回非零。")
    parser.add_argument("--json", action="store_true", help="输出精简 JSON。")
    parser.add_argument(
        "--budget-gb",
        type=budget_bytes,
        default=DEFAULT_BUDGET_BYTES,
        metavar="GB",
        help="十进制 GB 预算（默认 70，即 70,000,000,000 字节；默认 60 GB 提醒）。",
    )
    parser.add_argument("--report", metavar="PATH", help="另存 JSON，仅允许 work/tmp/ 内。")
    arguments = parser.parse_args()
    destination = None
    if arguments.report:
        try:
            destination = report_path(arguments.report, WORKSPACE)
        except (OSError, ValueError) as exc:
            parser.error(str(exc))

    result = scan_workspace(WORKSPACE, arguments.budget_gb)
    serialized = json.dumps(result, ensure_ascii=False, separators=(",", ":"))
    if arguments.json:
        print(serialized)
    else:
        print_summary(result)
    if destination is not None:
        try:
            # Recheck immediately before writing; a report may never follow a link.
            destination = report_path(str(destination), WORKSPACE)
            destination.parent.mkdir(parents=True, exist_ok=True)
            destination.write_text(serialized + "\n", encoding="utf-8")
        except (OSError, ValueError) as exc:
            print(f"报告写入失败：{exc}", file=sys.stderr)
            return 2
    return int(arguments.check and (not result["within_budget"] or result["error_count"] > 0))


if __name__ == "__main__":
    raise SystemExit(main())
