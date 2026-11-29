#!/usr/bin/env python3
"""Build contact sheets from a full-library soak result directory."""

from __future__ import annotations

import argparse
import csv
import json
from pathlib import Path

from PIL import Image, ImageDraw, ImageFont

TILE_WIDTH = 256
TILE_HEIGHT = 192
LABEL_HEIGHT = 30
COLUMNS = 8
ROWS = 5


def font(size: int) -> ImageFont.ImageFont:
    try:
        return ImageFont.load_default(size=size)
    except TypeError:  # older Pillow
        return ImageFont.load_default()


def best_capture(run_dir: Path, result: dict[str, object]) -> Path | None:
    captures = result.get("captures")
    best: tuple[tuple[float, int], Path] | None = None
    if isinstance(captures, dict):
        for name, metrics in captures.items():
            if not isinstance(metrics, dict) or "error" in metrics:
                continue
            score = (float(metrics.get("nonBlack", 0)), int(metrics.get("colors", 0)))
            path = run_dir / "captures" / str(name)
            if path.is_file() and (best is None or score > best[0]):
                best = (score, path)
    if best is not None:
        return best[1]
    final = run_dir / "final.png"
    return final if final.is_file() else None


def load_rows(results: Path) -> list[dict[str, object]]:
    rows: list[dict[str, object]] = []
    with (results / "results.csv").open("r", encoding="utf-8-sig", newline="") as handle:
        for row in csv.DictReader(handle):
            slug = str(row.get("evidenceDir") or "").replace("runs/", "").replace("\\", "/")
            run_dir = results / "runs" / slug
            result_path = run_dir / "result.json"
            result: dict[str, object] = {}
            if result_path.is_file():
                try:
                    result = json.loads(result_path.read_text(encoding="utf-8"))
                except json.JSONDecodeError:
                    result = {}
            image = best_capture(run_dir, result)
            if image is None:
                continue
            rows.append(
                {
                    "title": row.get("title") or "",
                    "kind": row.get("kind") or "",
                    "renders": row.get("renders") or "",
                    "status": row.get("status") or "",
                    "image": image,
                }
            )
    rows.sort(
        key=lambda row: (
            0 if row["renders"] != "yes" else 1,
            0 if row["status"] != "ok" else 1,
            str(row["title"]).lower(),
        )
    )
    return rows


def build_sheet(rows: list[dict[str, object]], path: Path) -> None:
    width = COLUMNS * TILE_WIDTH
    height = ROWS * (TILE_HEIGHT + LABEL_HEIGHT)
    sheet = Image.new("RGB", (width, height), (16, 16, 20))
    draw = ImageDraw.Draw(sheet)
    label_font = font(13)
    for index, row in enumerate(rows):
        column = index % COLUMNS
        line = index // COLUMNS
        x = column * TILE_WIDTH
        y = line * (TILE_HEIGHT + LABEL_HEIGHT)
        try:
            with Image.open(row["image"]) as handle:
                image = handle.convert("RGB")
            image.thumbnail((TILE_WIDTH, TILE_HEIGHT), Image.Resampling.NEAREST)
            offset_x = x + (TILE_WIDTH - image.width) // 2
            offset_y = y + (TILE_HEIGHT - image.height) // 2
            sheet.paste(image, (offset_x, offset_y))
        except Exception as error:  # noqa: BLE001 - keep the sheet useful
            draw.text((x + 4, y + 4), f"image error: {error}", fill=(255, 80, 80), font=label_font)
        label = f"{row['renders']} | {row['title']}"
        draw.rectangle(
            (x, y + TILE_HEIGHT, x + TILE_WIDTH, y + TILE_HEIGHT + LABEL_HEIGHT),
            fill=(24, 24, 30),
        )
        draw.text((x + 4, y + TILE_HEIGHT + 4), label[:42], fill=(230, 230, 230), font=label_font)
    path.parent.mkdir(parents=True, exist_ok=True)
    sheet.save(path, quality=88)


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--results", type=Path, default=Path("results"))
    parser.add_argument("--out", type=Path, default=None)
    parser.add_argument("--per-sheet", type=int, default=COLUMNS * ROWS)
    args = parser.parse_args()

    output = args.out or args.results / "contact-sheets"
    rows = load_rows(args.results)
    for index in range(0, len(rows), args.per_sheet):
        batch = rows[index:index + args.per_sheet]
        name = f"renders-{index // args.per_sheet + 1:03d}.jpg"
        build_sheet(batch, output / name)
        print(f"{name}: {len(batch)} tiles")
    print(f"{len(rows)} images from {args.results}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
