#!/usr/bin/env python3
"""Collect the best render capture for each soak result."""

from __future__ import annotations

import argparse
import csv
import json
import shutil
from pathlib import Path


def best_capture(run_dir: Path, result: dict[str, object]) -> Path | None:
    captures = result.get("captures")
    best: tuple[tuple[float, int], Path] | None = None
    if isinstance(captures, dict):
        for name, metrics in captures.items():
            if not isinstance(metrics, dict) or "error" in metrics:
                continue
            path = run_dir / "captures" / str(name)
            if not path.is_file():
                continue
            score = (float(metrics.get("nonBlack", 0)), int(metrics.get("colors", 0)))
            if best is None or score > best[0]:
                best = (score, path)
    if best is not None and best[0][0] > 0:
        return best[1]

    candidates = list((run_dir / "captures").glob("*.png")) if (run_dir / "captures").is_dir() else []
    final = run_dir / "final.png"
    if final.is_file():
        candidates.append(final)
    if not candidates:
        return None
    return max(candidates, key=lambda path: path.stat().st_size)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--results", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args()

    with (args.results / "results.csv").open("r", encoding="utf-8-sig", newline="") as handle:
        rows = list(csv.DictReader(handle))
    args.out.mkdir(parents=True, exist_ok=True)
    copied = 0
    for row in rows:
        evidence = (row.get("evidenceDir") or "").replace("\\", "/").strip("/")
        if not evidence:
            continue
        run_dir = args.results / evidence
        result: dict[str, object] = {}
        result_path = run_dir / "result.json"
        if result_path.is_file():
            try:
                result = json.loads(result_path.read_text(encoding="utf-8"))
            except json.JSONDecodeError:
                result = {}
        image = best_capture(run_dir, result)
        if image is None:
            continue
        slug = evidence.split("/")[-1]
        shutil.copyfile(image, args.out / f"{slug}.png")
        copied += 1
    print(f"copied {copied} images to {args.out}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
