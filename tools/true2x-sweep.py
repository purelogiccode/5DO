#!/usr/bin/env python3
"""Paired native vs true-2x validation sweep for VID-20.

For every canonical title, run the CLI twice with the same disc, BIOS, input
script, and frame count: once at native 320x240 and once with ``--true-2x``.
Record hashes/PC/audio and compare the captured frames with a nearest-neighbor
2x upscale of the native capture.

The runner is resumable: a completed ``result.json`` is reused unless ``--force``
is passed. It never writes to the disc corpus.
"""

from __future__ import annotations

import argparse
import concurrent.futures
import csv
import hashlib
import json
import os
import re
import subprocess
import sys
import threading
import time
from datetime import datetime, timezone
from pathlib import Path

from PIL import Image

LOG_LOCK = threading.Lock()
DEFAULT_CAPTURES = "60,300,1000,3000"
DEFAULT_SCRIPT = "tierb-10min.txt"


def utc_now() -> str:
    return datetime.now(timezone.utc).isoformat(timespec="seconds")


def slugify(value: str) -> str:
    slug = re.sub(r"[^A-Za-z0-9]+", "-", value).strip("-").lower()
    return slug[:96] or "title"


def log(message: str, log_path: Path | None = None) -> None:
    line = f"{utc_now()} {message}"
    with LOG_LOCK:
        print(line, flush=True)
        if log_path is not None:
            with log_path.open("a", encoding="utf-8") as handle:
                handle.write(line + "\n")


def atomic_write(path: Path, text: str) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    temporary = path.with_suffix(path.suffix + ".tmp")
    temporary.write_text(text, encoding="utf-8")
    os.replace(temporary, path)


def read_csv(path: Path) -> list[dict[str, str]]:
    with path.open("r", encoding="utf-8-sig", newline="") as handle:
        return list(csv.DictReader(handle))


def parse_kinds(value: str) -> set[str]:
    return {part.strip().lower() for part in value.split(",") if part.strip()}


def cli_command(value: str) -> list[str]:
    path = Path(value)
    return ["dotnet", str(path)] if path.suffix.lower() == ".dll" else [str(path)]


def load_titles(args: argparse.Namespace) -> list[dict[str, object]]:
    ledger: dict[str, dict[str, str]] = {}
    if args.ledger.is_file():
        ledger = {
            row["title"].strip(): row
            for row in read_csv(args.ledger)
            if row.get("title")
        }

    kinds = parse_kinds(args.kind) if args.kind else set()
    titles: list[dict[str, object]] = []
    for row in read_csv(args.unique_csv):
        title = (row.get("title") or "").strip()
        kind = (row.get("kind") or "").strip().lower()
        disc = (row.get("canonical_file") or "").strip()
        if not title or not disc:
            continue
        if kinds and kind not in kinds:
            continue
        previous = ledger.get(title, {})
        titles.append(
            {
                "title": title,
                "kind": kind,
                "file": disc,
                "slug": slugify(title),
                "gameId": (row.get("gameId") or "").strip(),
                "input_script": (previous.get("inputScript") or "").strip(),
            }
        )

    if args.title:
        patterns = [pattern.lower() for pattern in args.title]
        titles = [
            item
            for item in titles
            if any(pattern in str(item["title"]).lower() for pattern in patterns)
        ]

    seen: dict[str, int] = {}
    for item in titles:
        base = str(item["slug"])
        count = seen.get(base, 0) + 1
        seen[base] = count
        if count > 1:
            item["slug"] = f"{base}-{count}"

    if args.limit:
        titles = titles[: args.limit]
    return titles


def resolve_script(scripts: Path, value: str) -> Path | None:
    candidates: list[Path] = []
    if value:
        candidates.append(scripts / Path(value).name)
    candidates.append(scripts / DEFAULT_SCRIPT)
    for candidate in candidates:
        if candidate.is_file():
            return candidate
    return None


def capture_frames(args: argparse.Namespace) -> list[int]:
    configured = [
        int(part)
        for part in args.captures.split(",")
        if part.strip().isdigit()
    ]
    return sorted({frame for frame in configured if 0 < frame <= args.frames})


def build_command(
    args: argparse.Namespace,
    disc: Path,
    script: Path | None,
    work: Path,
    true2x: bool,
) -> list[str]:
    frames = args.frames
    checkpoints = capture_frames(args)
    capture_dir = work / ("captures-true2x" if true2x else "captures-native")
    command = [
        *cli_command(str(args.cli)),
        "run",
        str(disc),
        "--bios-auto",
        str(args.bios),
        "--frames",
        str(frames),
        "--audio",
        "null",
        "--json",
        "--checkpoints",
        ",".join(str(frame) for frame in checkpoints),
        "--capture-dir",
        str(capture_dir),
        "--capture-frames",
        ",".join(str(frame) for frame in checkpoints),
        "--frame-out",
        str(work / ("final-true2x.png" if true2x else "final-native.png")),
        "--nvram",
        str(work / ("nvram-true2x.bin" if true2x else "nvram-native.bin")),
    ]
    if true2x:
        command.append("--true-2x")
    if script is not None:
        command.extend(["--input-script", str(script)])
    command.extend(args.extra_args)
    return command


def json_payload(stdout: str) -> dict[str, object] | None:
    text = stdout.strip()
    if not text:
        return None
    try:
        value = json.loads(text)
        return value if isinstance(value, dict) else None
    except json.JSONDecodeError:
        for line in reversed(text.splitlines()):
            line = line.strip()
            if not line.startswith("{"):
                continue
            try:
                value = json.loads(line)
            except json.JSONDecodeError:
                continue
            return value if isinstance(value, dict) else None
    return None


def format_hash(value: object) -> str:
    if isinstance(value, int):
        return f"0x{value:08X}"
    if isinstance(value, str) and value:
        return value
    return ""


def file_identity(path: object, include_hash: bool = False) -> dict[str, object] | None:
    if path is None:
        return None
    value = Path(str(path))
    try:
        stat = value.stat()
    except OSError:
        return {"path": str(value.resolve(strict=False))}
    identity: dict[str, object] = {
        "path": str(value.resolve(strict=False)),
        "size": stat.st_size,
        "mtime_ns": stat.st_mtime_ns,
    }
    if include_hash and value.is_file():
        try:
            identity["sha256"] = hashlib.sha256(value.read_bytes()).hexdigest()
        except OSError:
            pass
    return identity


def run_config(
    args: argparse.Namespace,
    disc: Path,
    script: Path | None,
    frames: list[int],
    true2x: bool,
) -> dict[str, object]:
    return {
        "mode": "true2x" if true2x else "native",
        "disc": file_identity(disc),
        "script": file_identity(script, include_hash=True),
        "frames": args.frames,
        "captures": frames,
        "bios": file_identity(args.bios),
        "cli": file_identity(args.cli),
        "extraArgs": [str(value) for value in args.extra_args],
    }


def run_once(
    args: argparse.Namespace,
    item: dict[str, object],
    disc: Path,
    script: Path | None,
    work: Path,
    true2x: bool,
) -> dict[str, object]:
    mode = "true2x" if true2x else "native"
    config = run_config(args, disc, script, capture_frames(args), true2x)
    command = build_command(args, disc, script, work, true2x)
    started = utc_now()
    start_clock = time.time()
    payload: dict[str, object] | None = None
    stderr = ""
    return_code: int | None = None
    timed_out = False
    error = ""
    try:
        completed = subprocess.run(
            command,
            capture_output=True,
            text=True,
            timeout=args.timeout,
            check=False,
        )
        return_code = completed.returncode
        stderr = completed.stderr
        payload = json_payload(completed.stdout)
        (work / f"stdout-{mode}.json").write_text(
            json.dumps(payload, indent=2, ensure_ascii=False) + "\n" if payload else completed.stdout,
            encoding="utf-8",
        )
        (work / f"stderr-{mode}.txt").write_text(stderr, encoding="utf-8")
        if payload is None and completed.returncode != 0:
            error = (stderr.strip().splitlines() or ["no stderr output"])[-1]
    except subprocess.TimeoutExpired as timeout:
        timed_out = True
        error = f"timed out after {args.timeout} s"
        if timeout.stderr:
            stderr = timeout.stderr if isinstance(timeout.stderr, str) else timeout.stderr.decode("utf-8", "replace")
            (work / f"stderr-{mode}.txt").write_text(stderr, encoding="utf-8")
    except Exception as exception:  # noqa: BLE001 - one title must not stop the sweep
        error = str(exception)

    wall_seconds = round(time.time() - start_clock, 3)
    status = "ok" if return_code == 0 and payload is not None and payload.get("ok") else "error"
    if timed_out:
        status = "timeout"
    if status != "ok" and not error:
        if payload is None:
            error = (stderr.strip().splitlines() or ["no JSON result"])[-1]
        else:
            error = "; ".join(str(value) for value in payload.get("warnings") or []) or "run failed"

    return {
        "status": status,
        "exitCode": return_code,
        "error": error,
        "frames": args.frames,
        "frameHash": format_hash(payload.get("frameHash") if payload else None),
        "pc": format_hash(payload.get("pc") if payload else None),
        "sourceWidth": payload.get("sourceWidth") if payload else None,
        "sourceHeight": payload.get("sourceHeight") if payload else None,
        "vdlModulo": payload.get("vdlModulo") if payload else None,
        "vdlMaxModulo": payload.get("vdlMaxModulo") if payload else None,
        "vdlWideLines": payload.get("vdlWideLines") if payload else None,
        "sportOperations": payload.get("sportOperations") if payload else None,
        "sportHighResolutionMirrors": payload.get("sportHighResolutionMirrors") if payload else None,
        "highResolutionVramReads": payload.get("highResolutionVramReads") if payload else None,
        "audioHash": format_hash(payload.get("audioHash") if payload else None),
        "audioRms": payload.get("audioRms") if payload else None,
        "discHash": payload.get("discHash") if payload else None,
        "gameId": payload.get("gameId") if payload else None,
        "biosSelection": payload.get("biosSelection") if payload else None,
        "warnings": payload.get("warnings") if payload else None,
        "elapsedSeconds": payload.get("elapsedSeconds") if payload else None,
        "wallSeconds": wall_seconds,
        "config": config,
        "started_utc": started,
        "finished_utc": utc_now(),
        "command": command,
    }


def image_diff(native_path: Path, true_path: Path) -> dict[str, object]:
    native = Image.open(native_path).convert("RGB")
    true = Image.open(true_path).convert("RGB")
    result: dict[str, object] = {
        "nativeSize": list(native.size),
        "trueSize": list(true.size),
    }
    if native.size == true.size:
        result["classification"] = "same-size"
        result["upscaleDiffPct"] = 0.0
        result["downsampleDiffPct"] = 0.0
        result["blockPurityPct"] = 100.0
        return result
    if true.width == native.width * 2 and true.height == native.height * 2:
        scale = "2x"
        reference = native.resize(true.size, Image.Resampling.NEAREST)
    elif true.height == native.height * 2:
        scale = "vertical-2x"
        reference = native.resize(true.size, Image.Resampling.NEAREST)
    elif true.width == native.width * 2:
        scale = "horizontal-2x"
        reference = native.resize(true.size, Image.Resampling.NEAREST)
    else:
        result["classification"] = "size-mismatch"
        return result

    reference_data = reference.tobytes()
    true_data = true.tobytes()
    changed = 0
    for i in range(0, len(true_data), 3):
        if (
            reference_data[i] != true_data[i]
            or reference_data[i + 1] != true_data[i + 1]
            or reference_data[i + 2] != true_data[i + 2]
        ):
            changed += 1
    pixels = true.width * true.height
    result["scale"] = scale
    result["upscaleDiffPct"] = round(changed * 100.0 / pixels, 3)

    native_data = native.tobytes()
    down_diff = 0
    for y in range(native.height):
        source_row = ((y * true.height) // native.height) * true.width * 3
        target_row = (y * native.width) * 3
        for x in range(native.width):
            source_x = (x * true.width) // native.width
            source = source_row + (source_x * 3)
            target = target_row + (x * 3)
            if (
                native_data[target] != true_data[source]
                or native_data[target + 1] != true_data[source + 1]
                or native_data[target + 2] != true_data[source + 2]
            ):
                down_diff += 1
    result["downsampleDiffPct"] = round(down_diff * 100.0 / (native.width * native.height), 3)

    pixels_true = true.load()
    pure = 0
    blocks = 0
    for y in range(0, true.height - 1, 2):
        for x in range(0, true.width - 1, 2):
            blocks += 1
            value = pixels_true[x, y]
            if (
                value == pixels_true[x + 1, y]
                and value == pixels_true[x, y + 1]
                and value == pixels_true[x + 1, y + 1]
            ):
                pure += 1
    result["blockPurityPct"] = round(pure * 100.0 / blocks, 3) if blocks else 0.0

    # A box-filtered downsample is a better "is this the same picture?" signal than
    # sampling one subpixel: high-resolution CEL edges average back toward the native
    # pixel, while a crop/offset or a corrupt frame does not.
    box = true.resize((native.width, native.height), Image.Resampling.BOX)
    box_data = box.tobytes()
    absolute_error = 0
    box_diff = 0
    for i in range(0, len(native_data), 3):
        red = abs(native_data[i] - box_data[i])
        green = abs(native_data[i + 1] - box_data[i + 1])
        blue = abs(native_data[i + 2] - box_data[i + 2])
        absolute_error += red + green + blue
        if max(red, green, blue) > 32:
            box_diff += 1
    result["boxDownsampleMae"] = round(absolute_error / (native.width * native.height * 3), 3)
    result["boxDownsampleDiffPct"] = round(
        box_diff * 100.0 / (native.width * native.height), 3
    )

    native_black = native.getbbox() is None
    true_black = true.getbbox() is None
    if native_black and true_black:
        result["classification"] = "black"
    elif native_black != true_black:
        result["classification"] = "black-mismatch"
    elif changed == 0:
        result["classification"] = "wide-native" if scale == "vertical-2x" else "exact-upscale"
    elif result["boxDownsampleMae"] <= 20.0 and result["boxDownsampleDiffPct"] <= 20.0:
        result["classification"] = "wide-native" if scale == "vertical-2x" else "cel-detail"
    elif result["boxDownsampleMae"] <= 30.0 and result["boxDownsampleDiffPct"] <= 30.0:
        result["classification"] = (
            "wide-shifted" if scale == "vertical-2x" else "cel-detail-shifted"
        )
    else:
        result["classification"] = "review"
    return result


def compare_captures(work: Path, frames: list[int]) -> dict[str, object]:
    comparisons: dict[str, object] = {}
    for frame in frames:
        name = f"f{frame:06d}.png"
        native_path = work / "captures-native" / name
        true_path = work / "captures-true2x" / name
        if not native_path.is_file() or not true_path.is_file():
            continue
        try:
            comparisons[name] = image_diff(native_path, true_path)
        except Exception as error:  # noqa: BLE001 - a bad capture must not stop the sweep
            comparisons[name] = {"error": str(error)}
    return comparisons


def classify_title(comparisons: dict[str, object]) -> str:
    order = [
        "size-mismatch",
        "black-mismatch",
        "review",
        "wide-shifted",
        "cel-detail-shifted",
        "wide-native",
        "cel-detail",
        "exact-upscale",
        "black",
        "same-size",
    ]
    worst = -1
    label = "no-captures"
    for value in comparisons.values():
        if not isinstance(value, dict):
            continue
        classification = str(value.get("classification") or "review")
        rank = order.index(classification) if classification in order else 0
        if worst < 0 or rank < worst:
            worst = rank
            label = classification
    return label


def run_title(args: argparse.Namespace, item: dict[str, object], log_path: Path) -> dict[str, object]:
    work = args.out / "runs" / str(item["slug"])
    work.mkdir(parents=True, exist_ok=True)
    result_path = work / "result.json"
    disc = args.corpus / str(item["file"])
    script = resolve_script(args.scripts, str(item["input_script"]))
    frames = capture_frames(args)

    if not disc.is_file():
        result = {
            **item,
            "status": "missing",
            "error": f"disc not found: {disc}",
            "frames": args.frames,
            "started_utc": utc_now(),
            "finished_utc": utc_now(),
            "wallSeconds": 0.0,
        }
        atomic_write(result_path, json.dumps(result, indent=2, ensure_ascii=False) + "\n")
        return result

    existed = result_path.is_file()
    previous: dict[str, object] = {}
    if existed:
        try:
            previous = json.loads(result_path.read_text(encoding="utf-8"))
        except json.JSONDecodeError:
            previous = {}

    result: dict[str, object] = {
        **item,
        "mode": args.mode,
        "frames": args.frames,
        "captures": frames,
        "script": str(script) if script else None,
        "started_utc": utc_now(),
    }
    if args.mode in ("pair", "native"):
        native_config = run_config(args, disc, script, frames, true2x=False)
        native = previous.get("native") if isinstance(previous.get("native"), dict) else None
        if native is None or args.force or native.get("config") != native_config:
            native = run_once(args, item, disc, script, work, true2x=False)
        result["native"] = native
    if args.mode in ("pair", "true2x"):
        true2x_config = run_config(args, disc, script, frames, true2x=True)
        true2x = previous.get("true2x") if isinstance(previous.get("true2x"), dict) else None
        if true2x is None or args.force or true2x.get("config") != true2x_config:
            true2x = run_once(args, item, disc, script, work, true2x=True)
        result["true2x"] = true2x

    if args.mode == "pair":
        result["comparisons"] = compare_captures(work, frames)
        result["classification"] = classify_title(result["comparisons"])
        native = result.get("native") or {}
        true2x = result.get("true2x") or {}
        result["hashMatch"] = bool(native.get("frameHash")) and native.get("frameHash") == true2x.get("frameHash")
        result["audioHashMatch"] = bool(native.get("audioHash")) and native.get("audioHash") == true2x.get("audioHash")
    else:
        payload = result.get(args.mode) or {}
        result["classification"] = "single-mode"
    result["status"] = "ok" if all(
        (result.get(key) or {}).get("status") == "ok"
        for key in ("native", "true2x")
        if key in result
    ) else "error"
    result["finished_utc"] = utc_now()
    atomic_write(result_path, json.dumps(result, indent=2, ensure_ascii=False) + "\n")
    return result


def load_results(out: Path) -> dict[str, dict[str, object]]:
    results: dict[str, dict[str, object]] = {}
    runs = out / "runs"
    if not runs.is_dir():
        return results
    for path in runs.glob("*/result.json"):
        try:
            value = json.loads(path.read_text(encoding="utf-8"))
        except (OSError, json.JSONDecodeError):
            continue
        if isinstance(value, dict) and value.get("slug"):
            results[str(value["slug"])] = value
    return results


def should_skip(
    args: argparse.Namespace,
    item: dict[str, object],
    existing: dict[str, object] | None,
) -> bool:
    if args.force or existing is None:
        return False
    if existing.get("mode") != args.mode:
        return False
    frames = capture_frames(args)
    if existing.get("frames") != args.frames or existing.get("captures") != frames:
        return False
    if existing.get("status") != "ok":
        return not args.retry_failed
    disc = args.corpus / str(item["file"])
    script = resolve_script(args.scripts, str(item["input_script"]))
    configs = {
        "native": run_config(args, disc, script, frames, true2x=False),
        "true2x": run_config(args, disc, script, frames, true2x=True),
    }
    required = {
        "pair": ("native", "true2x"),
        "native": ("native",),
        "true2x": ("true2x",),
    }.get(args.mode, ())
    return all(
        isinstance(existing.get(key), dict)
        and (existing.get(key) or {}).get("status") == "ok"
        and (existing.get(key) or {}).get("config") == configs[key]
        for key in required
    )


def write_results_csv(path: Path, results: dict[str, dict[str, object]]) -> None:
    columns = [
        "title",
        "kind",
        "file",
        "status",
        "classification",
        "frames",
        "hashMatch",
        "audioHashMatch",
        "nativeHash",
        "true2xHash",
        "nativePc",
        "true2xPc",
        "nativeAudioHash",
        "true2xAudioHash",
        "vdlMaxModulo",
        "wideLines",
        "sportOperations",
        "sportMirrors",
        "vramReads",
        "worstUpscaleDiffPct",
        "worstDownsampleDiffPct",
        "evidenceDir",
        "error",
    ]
    path.parent.mkdir(parents=True, exist_ok=True)
    temporary = path.with_suffix(".csv.tmp")
    with temporary.open("w", encoding="utf-8", newline="") as handle:
        writer = csv.DictWriter(handle, fieldnames=columns, extrasaction="ignore")
        writer.writeheader()
        for result in sorted(results.values(), key=lambda value: str(value.get("title", "")).lower()):
            native = result.get("native") or {}
            true2x = result.get("true2x") or {}
            comparisons = result.get("comparisons") or {}
            diffs = [
                float(value.get("upscaleDiffPct") or 0)
                for value in comparisons.values()
                if isinstance(value, dict)
            ]
            downs = [
                float(value.get("downsampleDiffPct") or 0)
                for value in comparisons.values()
                if isinstance(value, dict)
            ]
            row = {
                "title": result.get("title"),
                "kind": result.get("kind"),
                "file": result.get("file"),
                "status": result.get("status"),
                "classification": result.get("classification"),
                "frames": result.get("frames"),
                "hashMatch": result.get("hashMatch"),
                "audioHashMatch": result.get("audioHashMatch"),
                "nativeHash": native.get("frameHash"),
                "true2xHash": true2x.get("frameHash"),
                "nativePc": native.get("pc"),
                "true2xPc": true2x.get("pc"),
                "nativeAudioHash": native.get("audioHash"),
                "true2xAudioHash": true2x.get("audioHash"),
                "vdlMaxModulo": true2x.get("vdlMaxModulo") or native.get("vdlMaxModulo"),
                "wideLines": true2x.get("vdlWideLines"),
                "sportOperations": true2x.get("sportOperations"),
                "sportMirrors": true2x.get("sportHighResolutionMirrors"),
                "vramReads": true2x.get("highResolutionVramReads"),
                "worstUpscaleDiffPct": max(diffs) if diffs else "",
                "worstDownsampleDiffPct": max(downs) if downs else "",
                "evidenceDir": str((Path("runs") / str(result.get("slug")))),
                "error": result.get("error"),
            }
            writer.writerow(row)
    os.replace(temporary, path)


def write_report(out: Path, results: dict[str, dict[str, object]]) -> None:
    ordered = sorted(results.values(), key=lambda value: str(value.get("title", "")).lower())
    classifications: dict[str, int] = {}
    for value in ordered:
        key = str(value.get("classification") or "unknown")
        classifications[key] = classifications.get(key, 0) + 1
    review = [
        value
        for value in ordered
        if value.get("classification") in ("review", "black-mismatch", "size-mismatch", "wide-shifted")
        or (value.get("status") != "ok")
    ]
    lines = [
        "# VID-20 true 2x validation sweep",
        "",
        f"Generated {utc_now()} from {len(ordered)} title results.",
        "",
        "## Summary",
        "",
        "| Metric | Count |",
        "|---|---|",
        f"| Titles | {len(ordered)} |",
        f"| Paired runs ok | {sum(1 for value in ordered if value.get('status') == 'ok')} |",
        f"| Native/true2x frame hash equal | {sum(1 for value in ordered if value.get('hashMatch'))} (expected 0: frames have different dimensions) |",
        f"| Native/true2x audio hash equal | {sum(1 for value in ordered if value.get('audioHashMatch'))} |",
        f"| Videos using a wide VDL mode | {sum(1 for value in ordered if int((value.get('true2x') or {}).get('vdlMaxModulo') or 0) > 320)} |",
        f"| Videos with SPORT operations | {sum(1 for value in ordered if int((value.get('true2x') or {}).get('sportOperations') or 0) > 0)} |",
        f"| Videos reading VRAM | {sum(1 for value in ordered if int((value.get('true2x') or {}).get('highResolutionVramReads') or 0) > 0)} |",
        "",
        "### Classifications",
        "",
        "| Classification | Count |",
        "|---|---|",
    ]
    for key in sorted(classifications):
        lines.append(f"| {key} | {classifications[key]} |")

    lines.extend(
        [
            "",
            "## Review",
            "",
            "| Title | Classification | Status | Evidence |",
            "|---|---|---|---|",
        ]
    )
    for value in review:
        lines.append(
            "| {title} | {classification} | {status} | {evidence} |".format(
                title=str(value.get("title", "")).replace("|", "\\|"),
                classification=value.get("classification") or "",
                status=value.get("status") or "",
                evidence=str(Path("runs") / str(value.get("slug"))) if value.get("slug") else "",
            )
        )

    lines.extend(
        [
            "",
            "## Results",
            "",
            "| Title | Kind | Classification | Native hash | True2x hash | PC | Audio hash match | Wide | SPORT | VRAM reads | Evidence |",
            "|---|---|---|---|---|---|---|---|---|---|---|",
        ]
    )
    for value in ordered:
        native = value.get("native") or {}
        true2x = value.get("true2x") or {}
        lines.append(
            "| {title} | {kind} | {classification} | {native} | {true2x} | {pc} | {audio} | {wide} | {sport} | {reads} | {evidence} |".format(
                title=str(value.get("title", "")).replace("|", "\\|"),
                kind=value.get("kind") or "",
                classification=value.get("classification") or "",
                native=native.get("frameHash") or "",
                true2x=true2x.get("frameHash") or "",
                pc=true2x.get("pc") or "",
                audio=value.get("audioHashMatch"),
                wide=true2x.get("vdlMaxModulo") or "",
                sport=true2x.get("sportOperations") or "",
                reads=true2x.get("highResolutionVramReads") or "",
                evidence=str(Path("runs") / str(value.get("slug"))),
            )
        )
    atomic_write(out / "report.md", "\n".join(lines) + "\n")


def write_progress(
    path: Path,
    results: dict[str, dict[str, object]],
    total: int,
    pending: int,
    started: float,
    jobs: int,
) -> None:
    wall = sum(
        float((value.get("native") or {}).get("wallSeconds") or 0)
        + float((value.get("true2x") or {}).get("wallSeconds") or 0)
        for value in results.values()
    )
    average = wall / max(1, len(results))
    progress = {
        "total": total,
        "completed": len(results),
        "pending": pending,
        "ok": sum(1 for value in results.values() if value.get("status") == "ok"),
        "review": sum(
            1
            for value in results.values()
            if value.get("classification") in ("review", "black-mismatch", "size-mismatch", "wide-shifted")
        ),
        "averageWallSeconds": round(average, 1),
        "etaSeconds": round(average * pending / max(1, jobs), 0),
        "elapsedSeconds": round(time.time() - started, 0),
        "updatedUtc": utc_now(),
    }
    atomic_write(path, json.dumps(progress, indent=2) + "\n")


def print_status(out: Path) -> int:
    results = load_results(out)
    if not results:
        print("no completed results yet")
        return 0
    progress_path = out / "progress.json"
    progress = json.loads(progress_path.read_text(encoding="utf-8")) if progress_path.is_file() else {}
    print(json.dumps(progress, indent=2))
    for result in sorted(results.values(), key=lambda value: str(value.get("title", "")).lower()):
        print(
            "{status:7} {classification:20} {title} ({frames} frames)".format(
                status=result.get("status", ""),
                classification=result.get("classification", ""),
                title=result.get("title", ""),
                frames=result.get("frames", ""),
            )
        )
    return 0


def parse_args() -> argparse.Namespace:
    here = Path(__file__).resolve().parent
    default_root = here if (here / "unique-corpus.csv").is_file() else Path.home() / "5do-soak"
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unique-csv", type=Path, default=default_root / "unique-corpus.csv")
    parser.add_argument("--ledger", type=Path, default=default_root / "beyond-title-results.csv")
    parser.add_argument("--corpus", type=Path, default=Path("/home/user/3DO"))
    parser.add_argument("--scripts", type=Path, default=default_root / "scripts")
    parser.add_argument("--bios", type=Path, default=default_root / "bios", help="Folder passed to --bios-auto.")
    parser.add_argument("--cli", type=Path, default=default_root / "5do-vid20" / "FiveDo.Cli")
    parser.add_argument("--out", type=Path, default=default_root / "vid20-results")
    parser.add_argument("--frames", type=int, default=3000)
    parser.add_argument("--captures", default=DEFAULT_CAPTURES)
    parser.add_argument("--kind", default="game,homebrew", help="Comma-separated kind filter; empty runs every unique kind.")
    parser.add_argument("--title", action="append", default=[], help="Only titles containing this text; repeatable.")
    parser.add_argument("--jobs", type=int, default=4)
    parser.add_argument("--timeout", type=int, default=900)
    parser.add_argument("--limit", type=int, default=0)
    parser.add_argument("--mode", choices=("pair", "native", "true2x"), default="pair")
    parser.add_argument("--extra-args", nargs=argparse.REMAINDER, default=[], help="Extra CLI arguments for both runs.")
    parser.add_argument("--force", action="store_true", help="Rerun completed titles.")
    parser.add_argument("--retry-failed", action="store_true", help="Retry titles whose previous result was not ok.")
    parser.add_argument("--dry-run", action="store_true")
    parser.add_argument("--status", action="store_true")
    parser.add_argument("--no-report", action="store_true")
    return parser.parse_args()


def main() -> int:
    args = parse_args()
    if args.status:
        return print_status(args.out)

    args.out.mkdir(parents=True, exist_ok=True)
    log_path = args.out / "sweep.log"
    titles = load_titles(args)
    existing = load_results(args.out)
    pending = [
        item
        for item in titles
        if not should_skip(args, item, existing.get(str(item["slug"])))
    ]
    skipped = len(titles) - len(pending)
    log(
        f"titles={len(titles)} pending={len(pending)} skipped={skipped} "
        f"frames={args.frames} mode={args.mode} jobs={args.jobs}",
        log_path,
    )

    if args.dry_run:
        for item in pending[: args.limit or 10]:
            disc = args.corpus / str(item["file"])
            script = resolve_script(args.scripts, str(item["input_script"]))
            work = args.out / "runs" / str(item["slug"])
            print(" ".join(build_command(args, disc, script, work, true2x=False)))
            print(" ".join(build_command(args, disc, script, work, true2x=True)))
        return 0

    started = time.time()
    results = dict(existing)
    completed = 0
    try:
        with concurrent.futures.ThreadPoolExecutor(max_workers=max(1, args.jobs)) as pool:
            futures = {
                pool.submit(run_title, args, item, log_path): item
                for item in pending
            }
            for future in concurrent.futures.as_completed(futures):
                item = futures[future]
                try:
                    result = future.result()
                except Exception as exception:  # noqa: BLE001 - keep the sweep alive
                    result = {
                        **item,
                        "status": "error",
                        "error": str(exception),
                        "classification": "review",
                        "wallSeconds": 0.0,
                    }
                results[str(item["slug"])] = result
                completed += 1
                write_results_csv(args.out / "results.csv", results)
                write_progress(args.out / "progress.json", results, len(titles), len(pending) - completed, started, args.jobs)
                log(
                    f"[{completed}/{len(pending)}] {result.get('status')} "
                    f"{result.get('classification')} {item['title']} "
                    f"({(result.get('native') or {}).get('frameHash') or 'no-hash'})",
                    log_path,
                )
    except KeyboardInterrupt:
        log("interrupted; completed results are preserved", log_path)
        return 130

    write_results_csv(args.out / "results.csv", results)
    write_progress(args.out / "progress.json", results, len(titles), 0, started, args.jobs)
    if not args.no_report:
        write_report(args.out, results)
    log(f"done: {len(results)} result(s) in {round(time.time() - started)} s", log_path)
    return 0


if __name__ == "__main__":
    sys.exit(main())
