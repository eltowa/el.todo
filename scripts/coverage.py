#!/usr/bin/env python3
"""Merge unit + integration cobertura reports and enforce line/branch thresholds.

Usage:
    python3 scripts/coverage.py unit.cobertura.xml integration.cobertura.xml \
        --line-threshold 80 --branch-threshold 70 [--area Api]

Generated code (EF migrations and obj/ source generators) is excluded from the totals.
Exits non-zero when a threshold is not met.
"""
from __future__ import annotations

import argparse
import sys
import xml.etree.ElementTree as ET
from pathlib import Path


def is_generated(filename: str) -> bool:
    return "/Migrations/" in filename or "/obj/" in filename


def collect(path: str, area: str) -> dict[str, dict]:
    root = ET.parse(path).getroot()
    files: dict[str, dict] = {}
    marker = f"/{area}/"
    for cls in root.iter("class"):
        filename = cls.get("filename", "")
        if marker not in filename or is_generated(filename):
            continue
        entry = files.setdefault(filename, {"hits": {}, "br": {}})
        for line in cls.findall("lines/line"):
            number = line.get("number")
            entry["hits"][number] = max(entry["hits"].get(number, 0), int(line.get("hits", "0")))
            condition = line.get("condition-coverage")
            if condition and "(" in condition:
                covered, total = condition.split("(")[1].rstrip(")").split("/")
                prev = entry["br"].get(number, (0, 0))
                entry["br"][number] = (max(prev[0], int(covered)), max(prev[1], int(total)))
    return files


def merge(a: dict[str, dict], b: dict[str, dict]) -> dict[str, dict]:
    out = {fn: {"hits": dict(v["hits"]), "br": dict(v["br"])} for fn, v in a.items()}
    for fn, v in b.items():
        entry = out.setdefault(fn, {"hits": {}, "br": {}})
        for number, hits in v["hits"].items():
            entry["hits"][number] = max(entry["hits"].get(number, 0), hits)
        for number, (covered, total) in v["br"].items():
            prev = entry["br"].get(number, (0, 0))
            entry["br"][number] = (max(prev[0], covered), max(prev[1], total))
    return out


def totals(files: dict[str, dict]) -> tuple[int, int, int, int]:
    line_hit = line_valid = branch_hit = branch_valid = 0
    for entry in files.values():
        line_hit += sum(1 for hits in entry["hits"].values() if hits > 0)
        line_valid += len(entry["hits"])
        branch_hit += sum(covered for covered, _ in entry["br"].values())
        branch_valid += sum(total for _, total in entry["br"].values())
    return line_hit, line_valid, branch_hit, branch_valid


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("reports", nargs="+", help="cobertura report paths")
    parser.add_argument("--area", default="src/Api")
    parser.add_argument("--line-threshold", type=float, default=80.0)
    parser.add_argument("--branch-threshold", type=float, default=70.0)
    args = parser.parse_args()

    reports = []
    for path in args.reports:
        if Path(path).exists():
            reports.append(path)
        else:
            print(f"Skipping missing coverage report: {path}", file=sys.stderr)

    if not reports:
        print("ERROR: no coverage reports found", file=sys.stderr)
        return 1

    merged: dict[str, dict] = {}
    for path in reports:
        merged = merge(merged, collect(path, args.area))

    line_hit, line_valid, branch_hit, branch_valid = totals(merged)
    line_pct = 100.0 * line_hit / line_valid if line_valid else 0.0
    branch_pct = 100.0 * branch_hit / branch_valid if branch_valid else 0.0

    print(f"Combined coverage for {args.area} (generated code excluded)")
    print(f"  lines    {line_hit}/{line_valid} = {line_pct:.1f}%  (threshold {args.line_threshold:.0f}%)")
    print(f"  branches {branch_hit}/{branch_valid} = {branch_pct:.1f}%  (threshold {args.branch_threshold:.0f}%)")

    failed = False
    if line_pct < args.line_threshold:
        print(f"ERROR: line coverage {line_pct:.1f}% is below {args.line_threshold:.0f}%")
        failed = True
    if branch_pct < args.branch_threshold:
        print(f"ERROR: branch coverage {branch_pct:.1f}% is below {args.branch_threshold:.0f}%")
        failed = True
    return 1 if failed else 0


if __name__ == "__main__":
    sys.exit(main())
