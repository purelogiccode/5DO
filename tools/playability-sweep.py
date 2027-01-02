#!/usr/bin/env python3
"""Run a 5DO-only playability pass for a Tier B title list.

This is deliberately not the differential harness: the first Tier B question is
"does 5DO reach and sustain gameplay?", and Opera is real-time paced. The script
runs one CLI process per title, captures a few checkpoints as PNGs, and records
the CLI JSON so a human can grade the title.

Only the Python standard library is required.
"""

from __future__ import annotations

import argparse
import csv
import json
import os
import re
import struct
import subprocess
import sys
import time
import zlib
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

DEFAULT_CLI = "src/FiveDo.Cli/bin/Release/net11.0/FiveDo.Cli.dll"
DEFAULT_OUT = "artifacts/tierb"


def expand(value: str, roots: dict[str, str]) -> str:
    for key, root in roots.items():
        value = value.replace("${" + key + "}", root)
    return value


def load_manifest(path: Path, only: set[str]) -> tuple[dict, list[dict]]:
    data = json.loads(path.read_text(encoding="utf-8"))
    defaults = data.get("defaults", {})
    roots = {key: str(value) for key, value in data.get("roots", {}).items()}
    if not roots:
        roots["root"] = str(Path(defaults.get("root", ".")))
    titles = []
    for title in data.get("titles", []):
        merged = {**defaults, **{key: value for key, value in title.items() if value is not None}}
        if only and merged["id"] not in only:
            continue
        titles.append(merged)
    return defaults, titles


def cli_command(value: str) -> list[str]:
    path = Path(value)
    return ["dotnet", str(path)] if path.suffix.lower() == ".dll" else [str(path)]


def read_png_rgb(path: Path) -> tuple[int, int, bytes] | None:
    try:
        data = path.read_bytes()
    except OSError:
        return None
    if not data.startswith(b"\x89PNG\r\n\x1a\n"):
        return None
    offset = 8
    width = height = bit_depth = color_type = interlace = 0
    idat = bytearray()
    while offset + 8 <= len(data):
        length = struct.unpack(">I", data[offset : offset + 4])[0]
        kind = data[offset + 4 : offset + 8]
        payload = data[offset + 8 : offset + 8 + length]
        offset += 12 + length
        if kind == b"IHDR":
            width, height, bit_depth, color_type, _, _, interlace = struct.unpack(
                ">IIBBBBB", payload
            )
        elif kind == b"IDAT":
            idat.extend(payload)
        elif kind == b"IEND":
            break
    if width <= 0 or height <= 0 or bit_depth != 8 or color_type != 2 or interlace != 0:
        return None
    try:
        raw = zlib.decompress(bytes(idat))
    except zlib.error:
        return None
    stride = width * 3
    rows = []
    previous = bytearray(stride)
    position = 0
    for _ in range(height):
        if position >= len(raw):
            return None
        filter_type = raw[position]
        position += 1
        line = bytearray(raw[position : position + stride])
        position += stride
        if filter_type == 1:
            for index in range(3, stride):
                line[index] = (line[index] + line[index - 3]) & 0xFF
        elif filter_type == 2:
            for index in range(stride):
                line[index] = (line[index] + previous[index]) & 0xFF
        elif filter_type == 3:
            for index in range(stride):
                left = line[index - 3] if index >= 3 else 0
                line[index] = (line[index] + ((left + previous[index]) >> 1)) & 0xFF
        elif filter_type == 4:
            for index in range(stride):
                left = line[index - 3] if index >= 3 else 0
                upper = previous[index]
                upper_left = previous[index - 3] if index >= 3 else 0
                estimate = left + upper - upper_left
                pa = abs(estimate - left)
                pb = abs(estimate - upper)
                pc = abs(estimate - upper_left)
                predictor = (
                    left if pa <= pb and pa <= pc else (upper if pb <= pc else upper_left)
                )
                line[index] = (line[index] + predictor) & 0xFF
        elif filter_type != 0:
            return None
        rows.append(bytes(line))
        previous = line
    return width, height, b"".join(rows)


def capture_metrics(work: Path) -> tuple[str, str]:
    max_non_black = 0.0
    max_colors = 0
    found = False
    for path in sorted(work.glob("f*.png")):
        image = read_png_rgb(path)
        if image is None:
            continue
        width, height, pixels = image
        count = width * height
        non_black = 0
        colors: set[int] = set()
        for offset in range(0, len(pixels), 3):
            red = pixels[offset]
            green = pixels[offset + 1]
            blue = pixels[offset + 2]
            if (red | green | blue) > 16:
                non_black += 1
            colors.add(((red >> 3) << 10) | ((green >> 3) << 5) | (blue >> 3))
        found = True
        max_non_black = max(max_non_black, non_black / count)
        max_colors = max(max_colors, len(colors))
    if not found:
        return "", ""
    return f"{max_non_black:.5f}", str(max_colors)


def run_title(cli: list[str], title: dict, out_root: Path, roots: dict[str, str]) -> dict:
    title_id = title["id"]
    work = out_root / title_id
    work.mkdir(parents=True, exist_ok=True)
    result_path = work / "result.json"
    stderr_path = work / "stderr.txt"
    nvram = work / "nvram.ram"
    if nvram.exists():
        nvram.unlink()
    for stale in work.glob("f*.png"):
        stale.unlink()
    for stale in (result_path, stderr_path):
        if stale.exists():
            stale.unlink()

    disc = expand(title["disc"], roots)
    bios = title.get("bios") or ""
    if bios and not Path(bios).is_absolute():
        bios = str(Path(bios).resolve())
    bios_auto = title.get("biosAuto") or ""
    if bios_auto and not Path(bios_auto).is_absolute():
        bios_auto = str(Path(bios_auto).resolve())
    script = title.get("inputScript") or ""
    if script and not Path(script).is_absolute():
        script = str(Path(script).resolve())
    captures = ",".join(str(frame) for frame in title.get("captureFrames", []))

    args = [*cli, "run", disc]
    if bios_auto:
        args += ["--bios-auto", bios_auto]
    elif bios:
        args += ["--bios", bios]
    args += [
        "--frames", str(title.get("frames", 3600)),
        "--audio", str(title.get("audio", "null")),
        "--json",
        "--nvram", str(nvram),
        "--capture-dir", str(work),
    ]
    if captures:
        args += ["--capture-frames", captures]
    if script:
        args += ["--input-script", script]
    if title.get("prefetch"):
        args += ["--prefetch"]
    if title.get("allowUnsigned"):
        args += ["--allow-unsigned-discs"]
    if title.get("inputDevice"):
        args += ["--input-device", str(title["inputDevice"])]
    if title.get("fixMode") is not None:
        args += ["--fix-mode", str(title["fixMode"])]

    started = time.perf_counter()
    try:
        completed = subprocess.run(
            args,
            capture_output=True,
            text=True,
            encoding="utf-8",
            errors="replace",
            timeout=int(title.get("timeoutSeconds", 900)),
            check=False,
        )
        elapsed = time.perf_counter() - started
        result_path.write_text(completed.stdout, encoding="utf-8")
        stderr_path.write_text(completed.stderr, encoding="utf-8")
        payload = json.loads(completed.stdout) if completed.stdout.strip() else {}
        status = "Completed" if completed.returncode == 0 and payload.get("ok") else "Error"
        non_black, colors = capture_metrics(work)
        record = {
            "id": title_id,
            "name": title.get("name", title_id),
            "disc": Path(disc).name,
            "bios": Path(bios).name if bios else "",
            "inputDevice": title.get("inputDevice") or "",
            "frames": title.get("frames", 3600),
            "elapsedSeconds": f"{elapsed:.2f}",
            "exitCode": completed.returncode,
            "status": status,
            "pc": payload.get("pc", ""),
            "instructions": payload.get("instructions", ""),
            "frameHash": payload.get("frameHash", ""),
            "nonBlack": non_black,
            "colors": colors,
            "error": payload.get("error", ""),
            "note": title.get("note", ""),
        }
    except subprocess.TimeoutExpired:
        result_path.write_text("", encoding="utf-8")
        stderr_path.write_text("timeout", encoding="utf-8")
        record = {
            "id": title_id,
            "name": title.get("name", title_id),
            "disc": Path(disc).name,
            "bios": Path(bios).name if bios else "",
            "inputDevice": title.get("inputDevice") or "",
            "frames": title.get("frames", 3600),
            "elapsedSeconds": "",
            "exitCode": "",
            "status": "Timeout",
            "pc": "",
            "instructions": "",
            "frameHash": "",
            "nonBlack": "",
            "colors": "",
            "error": "timeout",
            "note": title.get("note", ""),
        }
    return record


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--manifest", required=True)
    parser.add_argument("--cli", default=DEFAULT_CLI)
    parser.add_argument("--out", default=DEFAULT_OUT)
    parser.add_argument("--jobs", type=int, default=3)
    parser.add_argument("--only", default="", help="Comma-separated title IDs.")
    args = parser.parse_args()

    manifest = Path(args.manifest)
    only = {item.strip() for item in args.only.split(",") if item.strip()}
    _defaults, titles = load_manifest(manifest, only)
    if not titles:
        print("no titles selected", file=sys.stderr)
        return 2

    cli = cli_command(args.cli)
    manifest_data = json.loads(manifest.read_text(encoding="utf-8"))
    roots = {key: str(value) for key, value in manifest_data.get("roots", {}).items()}
    if not roots and manifest_data.get("defaults", {}).get("root"):
        roots = {"root": str(manifest_data["defaults"]["root"])}

    out_root = Path(args.out)
    out_root.mkdir(parents=True, exist_ok=True)
    print(f"running {len(titles)} Tier B titles with {args.jobs} job(s)", file=sys.stderr)

    records = []
    with ThreadPoolExecutor(max_workers=max(1, args.jobs)) as pool:
        for index, record in enumerate(pool.map(lambda t: run_title(cli, t, out_root, roots), titles), start=1):
            records.append(record)
            print(f"  [{index}/{len(titles)}] {record['id']}: {record['status']} ({record['elapsedSeconds']}s)", file=sys.stderr)

    fields = [
        "id", "name", "disc", "bios", "inputDevice", "frames", "elapsedSeconds",
        "exitCode", "status", "pc", "instructions", "frameHash", "nonBlack", "colors",
        "error", "note",
    ]
    with (out_root / "summary.csv").open("w", encoding="utf-8-sig", newline="") as stream:
        writer = csv.DictWriter(stream, fieldnames=fields)
        writer.writeheader()
        for record in records:
            writer.writerow(record)

    completed = sum(1 for record in records if record["status"] == "Completed")
    print(f"wrote {out_root / 'summary.csv'}: {completed}/{len(records)} completed")
    return 0 if completed == len(records) else 1


if __name__ == "__main__":
    raise SystemExit(main())
