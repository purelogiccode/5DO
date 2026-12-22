#!/usr/bin/env python3
"""Render the unique-title soak results into a Markdown report."""

from __future__ import annotations

import argparse
import csv
from collections import Counter
from pathlib import Path


def load_rows(path: Path) -> list[dict[str, str]]:
    with path.open("r", encoding="utf-8-sig", newline="") as handle:
        return list(csv.DictReader(handle))


def slug(row: dict[str, str]) -> str:
    evidence = (row.get("evidenceDir") or "").replace("\\", "/").strip("/")
    return evidence.split("/")[-1] if evidence else ""


def table(rows: list[dict[str, str]], assets: str, limit: int | None = None) -> list[str]:
    lines = [
        "| Title | Kind | Ledger | Soak | Frames | Frame hash | Evidence |",
        "|---|---|---|---|---:|---|---|",
    ]
    for row in rows[:limit] if limit else rows:
        slug_value = slug(row)
        image = f"{assets}/{slug_value}.png" if slug_value else ""
        link = f"[render]({image})" if image else ""
        lines.append(
            "| {title} | {kind} | {ledger} | {renders} | {frames} | {hash} | {link} |".format(
                title=(row.get("title") or "").replace("|", "\\|"),
                kind=row.get("kind") or "",
                ledger=row.get("ledger_status") or "",
                renders=row.get("renders") or "",
                frames=row.get("frames") or "",
                hash=row.get("frameHash") or "",
                link=link,
            )
        )
    return lines


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--results", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    parser.add_argument("--assets", default="assets/soak")
    args = parser.parse_args()

    rows = load_rows(args.results)
    ordered = sorted(rows, key=lambda row: (row.get("title") or "").lower())
    kinds = Counter(row.get("kind") or "" for row in rows)
    renders = Counter(row.get("renders") or "" for row in rows)
    statuses = Counter(row.get("status") or "" for row in rows)
    special = [row for row in ordered if row.get("renders") != "yes" or row.get("status") != "ok"]
    slow = sorted(rows, key=lambda row: float(row.get("wallSeconds") or 0), reverse=True)[:20]

    lines = [
        "# Render capabilities — unique-title soak",
        "",
        f"Generated from `{args.results.name}` with {len(rows)} unique titles.",
        "",
        "## Summary",
        "",
        "| Metric | Count |",
        "|---|---:|",
        f"| Unique titles | {len(rows)} |",
        f"| Runs ok | {statuses.get('ok', 0)} |",
        f"| Runs failed | {len(rows) - statuses.get('ok', 0)} |",
        f"| Timeouts | {statuses.get('timeout', 0)} |",
        f"| Renders | {renders.get('yes', 0)} |",
        f"| Minimal render | {renders.get('minimal', 0)} |",
        f"| No render | {renders.get('no', 0)} |",
        "",
        "### By kind",
        "",
        "| Kind | Titles |",
        "|---|---:|",
    ]
    for kind, count in sorted(kinds.items()):
        lines.append(f"| {kind} | {count} |")

    lines += ["", "## Non-rendering, minimal, or failed", ""]
    if special:
        lines += table(special, args.assets)
    else:
        lines.append("None.")
    lines += ["", "## Slowest titles", ""]
    lines += table(slow, args.assets)
    sheet_dir = args.out.parent / args.assets / "contact-sheets"
    sheets = sorted(sheet_dir.glob("renders-*.jpg")) if sheet_dir.is_dir() else []
    if sheets:
        lines += ["", "## Contact sheets", ""]
        for sheet in sheets:
            name = sheet.name
            lines.append(f"- [{name}]({args.assets}/contact-sheets/{name})")
    lines += ["", "## All titles", ""]
    lines += table(ordered, args.assets)
    lines += [
        "",
        "The pass used the 5DO 1.21.0 Linux x64 CLI on the `linuxgpu` host, the shared",
        "1,366-image corpus, automatic BIOS selection, the `tierb-10min.txt` input script,",
        "and 30,000 frames per title (60,000 for the known-slow set). Screenshots are",
        "best-effort render evidence, not full-game completion proof.",
        "",
    ]
    args.out.parent.mkdir(parents=True, exist_ok=True)
    args.out.write_text("\n".join(lines), encoding="utf-8")
    print(f"wrote {args.out} ({len(ordered)} titles)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
