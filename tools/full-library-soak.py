#!/usr/bin/env python3
"""Resumable unique-title soak for 5DO.

Runs one canonical disc per unique title, writes a JSON record and screenshots
per title, and rebuilds ``results.csv``/``progress.json`` after every completed
title. Re-running the same command resumes at the first unfinished title.

The corpus is normally a read-only CIFS mount; nothing is written there.
"""

from __future__ import annotations

import argparse
import concurrent.futures
import csv
import json
import os
import re
import subprocess
import sys
import threading
import time
from datetime import datetime, timezone
from pathlib import Path

DEFAULT_CAPTURES = (120, 600, 1200, 2400, 3600, 6000, 10000, 20000)
DEFAULT_SCRIPT = "tierb-10min.txt"
LOG_LOCK = threading.Lock()


def utc_now() -> str:
    return datetime.now(timezone.utc).isoformat(timespec="seconds")


def slugify(value: str) -> str:
    slug = re.sub(r"[^A-Za-z0-9]+", "-", value).strip("-").lower()
    return slug[:96] or "title"


def cli_command(value: object) -> list[str]:
    path = Path(str(value))
    return ["dotnet", str(path)] if path.suffix.lower() == ".dll" else [str(path)]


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
        try:
            previous_seconds = float(previous.get("elapsedSeconds") or 0)
        except ValueError:
            previous_seconds = 0.0
        frames = args.slow_frames if previous_seconds >= args.slow_seconds else args.frames
        titles.append(
            {
                "title": title,
                "kind": kind,
                "file": disc,
                "slug": slugify(title),
                "frames": frames,
                "ledger_status": (previous.get("status") or "").strip(),
                "input_script": (previous.get("inputScript") or "").strip(),
                "previous_seconds": previous_seconds,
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


def image_metrics(path: Path) -> dict[str, object]:
    try:
        from PIL import Image
    except ImportError as error:  # pragma: no cover - PIL is present on the soak host
        return {"error": f"PIL is unavailable: {error}"}

    try:
        with Image.open(path) as handle:
            image = handle.convert("RGB")
    except Exception as error:  # noqa: BLE001 - a bad capture must not stop the soak
        return {"error": str(error)}

    width, height = image.size
    pixels = image.tobytes()
    count = width * height
    non_black = 0
    colored = 0
    colors: set[int] = set()
    luma_total = 0
    for offset in range(0, len(pixels), 3):
        red = pixels[offset]
        green = pixels[offset + 1]
        blue = pixels[offset + 2]
        if (red | green | blue) > 16:
            non_black += 1
        high = max(red, green, blue)
        low = min(red, green, blue)
        if high > 40 and high - low > 40:
            colored += 1
        colors.add(((red >> 3) << 10) | ((green >> 3) << 5) | (blue >> 3))
        luma_total += (red * 299 + green * 587 + blue * 114) // 1000

    return {
        "width": width,
        "height": height,
        "nonBlack": round(non_black / count, 5),
        "colored": round(colored / count, 5),
        "colors": len(colors),
        "lumaMean": round(luma_total / count, 2),
    }


def analyze_captures(work: Path, final_png: Path) -> dict[str, object]:
    captures_dir = work / "captures"
    paths: list[Path] = []
    if captures_dir.is_dir():
        paths.extend(sorted(captures_dir.glob("*.png")))
    if final_png.is_file():
        paths.append(final_png)

    metrics: dict[str, dict[str, object]] = {}
    for path in paths:
        metrics[path.name] = image_metrics(path)

    max_non_black = max(
        (float(item.get("nonBlack", 0)) for item in metrics.values() if "error" not in item),
        default=0.0,
    )
    max_colors = max(
        (int(item.get("colors", 0)) for item in metrics.values() if "error" not in item),
        default=0,
    )
    if not metrics:
        renders = "unknown"
    elif max_non_black >= 0.005 and max_colors > 2:
        renders = "yes"
    elif max_non_black > 0 and max_colors > 2:
        renders = "minimal"
    else:
        renders = "no"
    return {
        "renders": renders,
        "maxNonBlack": max_non_black,
        "maxColors": max_colors,
        "captures": metrics,
    }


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


def build_command(
    args: argparse.Namespace,
    item: dict[str, object],
    disc: Path,
    script: Path | None,
    work: Path,
) -> list[str]:
    frames = int(item["frames"])
    configured = [
        int(part)
        for part in args.captures.split(",")
        if part.strip().isdigit()
    ]
    capture_frames = sorted(
        {
            frame
            for frame in (*configured, frames)
            if 0 < frame <= frames
        }
    )
    command = [
        *cli_command(args.cli),
        "run",
        str(disc),
        "--bios-auto",
        str(args.bios),
        "--frames",
        str(frames),
        "--audio",
        args.audio,
        "--json",
        "--checkpoints",
        ",".join(str(frame) for frame in capture_frames),
        "--capture-dir",
        str(work / "captures"),
        "--capture-frames",
        ",".join(str(frame) for frame in capture_frames),
        "--frame-out",
        str(work / "final.png"),
        "--nvram",
        str(work / "nvram.bin"),
    ]
    if args.audio == "wav":
        command.extend(["--wav-out", str(work / "audio.wav")])
    if script is not None:
        command.extend(["--input-script", str(script)])
    return command


def run_title(
    args: argparse.Namespace,
    item: dict[str, object],
    log_path: Path,
) -> dict[str, object]:
    work = args.out / "runs" / str(item["slug"])
    work.mkdir(parents=True, exist_ok=True)
    result_path = work / "result.json"
    disc = args.corpus / str(item["file"])
    script = resolve_script(args.scripts, str(item["input_script"]))
    started = utc_now()
    start_clock = time.time()
    command = build_command(args, item, disc, script, work)

    if not disc.is_file():
        result = {
            **item,
            "status": "missing",
            "renders": "unknown",
            "error": f"disc not found: {disc}",
            "started_utc": started,
            "finished_utc": utc_now(),
            "wallSeconds": 0.0,
            "command": command,
        }
        atomic_write(result_path, json.dumps(result, indent=2, ensure_ascii=False) + "\n")
        return result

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
        (work / "stdout.json").write_text(
            json.dumps(payload, indent=2, ensure_ascii=False) + "\n" if payload else completed.stdout,
            encoding="utf-8",
        )
        (work / "stderr.txt").write_text(stderr, encoding="utf-8")
        if payload is None and completed.returncode != 0:
            error = (stderr.strip().splitlines() or ["no stderr output"])[-1]
    except subprocess.TimeoutExpired as timeout:
        timed_out = True
        error = f"timed out after {args.timeout} s"
        if timeout.stderr:
            stderr = timeout.stderr if isinstance(timeout.stderr, str) else timeout.stderr.decode("utf-8", "replace")
            (work / "stderr.txt").write_text(stderr, encoding="utf-8")
    except Exception as exception:  # noqa: BLE001 - one title must not stop the soak
        error = str(exception)
    finally:
        audio = work / "audio.wav"
        if audio.exists() and not args.keep_wav:
            audio.unlink(missing_ok=True)

    wall_seconds = round(time.time() - start_clock, 3)
    status = "ok" if return_code == 0 and payload is not None and payload.get("ok") else "error"
    if timed_out:
        status = "timeout"
    if status != "ok" and not error:
        if payload is None:
            error = (stderr.strip().splitlines() or ["no JSON result"])[-1]
        else:
            error = "; ".join(str(value) for value in payload.get("warnings") or []) or "run failed"

    final_png = work / "final.png"
    render = analyze_captures(work, final_png)
    warnings = payload.get("warnings") if payload else None
    notes = payload.get("notes") if payload else None
    result = {
        **item,
        "status": status,
        "exitCode": return_code,
        "error": error,
        "renders": render["renders"],
        "maxNonBlack": render["maxNonBlack"],
        "maxColors": render["maxColors"],
        "frameHash": format_hash(payload.get("frameHash") if payload else None),
        "pc": format_hash(payload.get("pc") if payload else None),
        "vdlModulo": payload.get("vdlModulo") if payload else None,
        "vdlMaxModulo": payload.get("vdlMaxModulo") if payload else None,
        "vdlWideLines": payload.get("vdlWideLines") if payload else None,
        "sportOperations": payload.get("sportOperations") if payload else None,
        "highResolutionVramReads": payload.get("highResolutionVramReads") if payload else None,
        "discHash": payload.get("discHash") if payload else None,
        "gameId": payload.get("gameId") if payload else None,
        "biosSelection": payload.get("biosSelection") if payload else None,
        "audioPeak": payload.get("audioPeak") if payload else None,
        "audioRms": payload.get("audioRms") if payload else None,
        "audioHash": format_hash(payload.get("audioHash") if payload else None),
        "audioClipped": payload.get("audioClippedFrames") if payload else None,
        "audioSilent": payload.get("audioSilentFrames") if payload else None,
        "elapsedSeconds": payload.get("elapsedSeconds") if payload else None,
        "wallSeconds": wall_seconds,
        "warnings": warnings if isinstance(warnings, list) else [],
        "notes": notes if isinstance(notes, list) else [],
        "checkpoints": payload.get("checkpoints") if payload else None,
        "captureFrames": sorted(
            int(path.stem[1:]) for path in (work / "captures").glob("*.png") if path.stem[1:].isdigit()
        ) if (work / "captures").is_dir() else [],
        "finalPng": str(final_png.relative_to(args.out)) if final_png.is_file() else None,
        "evidenceDir": str(work.relative_to(args.out)),
        "script": str(script) if script else None,
        "started_utc": started,
        "finished_utc": utc_now(),
        "command": command,
    }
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
    if existing.get("status") == "ok" and existing.get("frames") == item["frames"]:
        return True
    return existing.get("status") != "ok" and not args.retry_failed


def write_results_csv(path: Path, results: dict[str, dict[str, object]]) -> None:
    columns = [
        "title",
        "kind",
        "file",
        "status",
        "renders",
        "frames",
        "exitCode",
        "frameHash",
        "pc",
        "discHash",
        "gameId",
        "biosSelection",
        "audioPeak",
        "audioRms",
        "audioHash",
        "audioClipped",
        "audioSilent",
        "elapsedSeconds",
        "wallSeconds",
        "maxNonBlack",
        "maxColors",
        "ledger_status",
        "warnings",
        "error",
        "finalPng",
        "evidenceDir",
        "started_utc",
        "finished_utc",
    ]
    path.parent.mkdir(parents=True, exist_ok=True)
    temporary = path.with_suffix(".csv.tmp")
    with temporary.open("w", encoding="utf-8", newline="") as handle:
        writer = csv.DictWriter(handle, fieldnames=columns, extrasaction="ignore")
        writer.writeheader()
        for result in sorted(results.values(), key=lambda value: str(value.get("title", "")).lower()):
            row = dict(result)
            row["warnings"] = " | ".join(str(value) for value in row.get("warnings") or [])
            writer.writerow(row)
    os.replace(temporary, path)


def write_progress(
    path: Path,
    results: dict[str, dict[str, object]],
    total: int,
    pending: int,
    started: float,
    jobs: int,
) -> dict[str, object]:
    completed = len(results)
    ok = sum(1 for result in results.values() if result.get("status") == "ok")
    failed = sum(1 for result in results.values() if result.get("status") in ("error", "timeout", "missing"))
    renders_yes = sum(1 for result in results.values() if result.get("renders") == "yes")
    renders_no = sum(1 for result in results.values() if result.get("renders") == "no")
    renders_minimal = sum(1 for result in results.values() if result.get("renders") == "minimal")
    wall = sum(float(result.get("wallSeconds") or 0) for result in results.values())
    average = wall / ok if ok else 0.0
    eta = average * pending / max(1, jobs) if pending else 0.0
    progress = {
        "total": total,
        "completed": completed,
        "pending": pending,
        "ok": ok,
        "failed": failed,
        "rendersYes": renders_yes,
        "rendersNo": renders_no,
        "rendersMinimal": renders_minimal,
        "averageWallSeconds": round(average, 1),
        "etaSeconds": round(eta, 0),
        "elapsedSeconds": round(time.time() - started, 0),
        "updatedUtc": utc_now(),
    }
    atomic_write(path, json.dumps(progress, indent=2) + "\n")
    return progress


def write_report(out: Path, results: dict[str, dict[str, object]]) -> None:
    ordered = sorted(
        results.values(),
        key=lambda value: (
            0 if value.get("renders") == "no" else 1,
            0 if value.get("status") != "ok" else 1,
            str(value.get("title", "")).lower(),
        ),
    )
    lines = [
        "# Unique-title soak — render report",
        "",
        f"Generated {utc_now()} from {len(ordered)} title results.",
        "",
        "## Summary",
        "",
        "| Metric | Count |",
        "|---|---|",
        f"| Titles | {len(ordered)} |",
        f"| Runs ok | {sum(1 for value in ordered if value.get('status') == 'ok')} |",
        f"| Runs failed | {sum(1 for value in ordered if value.get('status') != 'ok')} |",
        f"| Renders | {sum(1 for value in ordered if value.get('renders') == 'yes')} |",
        f"| Minimal render | {sum(1 for value in ordered if value.get('renders') == 'minimal')} |",
        f"| No render | {sum(1 for value in ordered if value.get('renders') == 'no')} |",
        "",
        "## Results",
        "",
        "| Title | Kind | Status | Renders | Frames | Frame hash | PC | Audio RMS | Ledger | Evidence |",
        "|---|---|---|---|---|---|---|---|---|---|",
    ]
    for value in ordered:
        evidence = value.get("evidenceDir") or ""
        final = value.get("finalPng")
        link = f"[final]({final})" if final else ""
        lines.append(
            "| {title} | {kind} | {status} | {renders} | {frames} | {hash} | {pc} | {rms} | {ledger} | {link} |".format(
                title=str(value.get("title", "")).replace("|", "\\|"),
                kind=value.get("kind") or "",
                status=value.get("status") or "",
                renders=value.get("renders") or "",
                frames=value.get("frames") or "",
                hash=value.get("frameHash") or "",
                pc=value.get("pc") or "",
                rms=value.get("audioRms") if value.get("audioRms") is not None else "",
                ledger=value.get("ledger_status") or "",
                link=link or evidence,
            )
        )
    atomic_write(out / "render-report.md", "\n".join(lines) + "\n")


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
            "{status:7} {renders:7} {title} ({frames} frames, {hash})".format(
                status=result.get("status", ""),
                renders=result.get("renders", ""),
                title=result.get("title", ""),
                frames=result.get("frames", ""),
                hash=result.get("frameHash", ""),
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
    parser.add_argument("--bios", type=Path, default=default_root / "bios")
    parser.add_argument("--cli", type=Path, default=default_root / "5do-1.21.0" / "FiveDo.Cli")
    parser.add_argument("--out", type=Path, default=default_root / "results")
    parser.add_argument("--frames", type=int, default=30000)
    parser.add_argument("--slow-frames", type=int, default=60000)
    parser.add_argument("--slow-seconds", type=float, default=60.0)
    parser.add_argument(
        "--captures",
        default=",".join(str(frame) for frame in DEFAULT_CAPTURES),
        help="Comma-separated checkpoint/capture frames; the final frame is always added.")
    parser.add_argument("--audio", choices=("null", "wav"), default="null")
    parser.add_argument("--kind", default="", help="Comma-separated kind filter; empty runs every unique kind.")
    parser.add_argument("--title", action="append", default=[], help="Only titles containing this text; repeatable.")
    parser.add_argument("--jobs", type=int, default=4)
    parser.add_argument("--timeout", type=int, default=900)
    parser.add_argument("--limit", type=int, default=0)
    parser.add_argument("--force", action="store_true", help="Rerun even completed titles.")
    parser.add_argument("--retry-failed", action="store_true", help="Retry titles whose previous result was not ok.")
    parser.add_argument("--dry-run", action="store_true")
    parser.add_argument("--status", action="store_true")
    parser.add_argument("--keep-wav", action="store_true")
    parser.add_argument("--no-report", action="store_true")
    return parser.parse_args()


def main() -> int:
    args = parse_args()
    if args.status:
        return print_status(args.out)

    args.out.mkdir(parents=True, exist_ok=True)
    log_path = args.out / "soak.log"
    titles = load_titles(args)
    existing = load_results(args.out)
    pending = [
        item
        for item in titles
        if not should_skip(args, item, existing.get(str(item["slug"])))
    ]
    skipped = len(titles) - len(pending)
    log(
        f"unique titles={len(titles)} pending={len(pending)} skipped={skipped} "
        f"frames={args.frames}/{args.slow_frames} jobs={args.jobs}",
        log_path,
    )

    if args.dry_run:
        for item in pending[: args.limit or 10]:
            disc = args.corpus / str(item["file"])
            script = resolve_script(args.scripts, str(item["input_script"]))
            command = build_command(args, item, disc, script, args.out / "runs" / str(item["slug"]))
            print(" ".join(command))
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
                except Exception as exception:  # noqa: BLE001 - keep the soak alive
                    result = {
                        **item,
                        "status": "error",
                        "renders": "unknown",
                        "error": str(exception),
                        "wallSeconds": 0.0,
                    }
                results[str(item["slug"])] = result
                completed += 1
                write_results_csv(args.out / "results.csv", results)
                progress = write_progress(
                    args.out / "progress.json",
                    results,
                    len(titles),
                    len(pending) - completed,
                    started,
                    args.jobs,
                )
                log(
                    f"[{completed}/{len(pending)}] {result.get('status')} "
                    f"{result.get('renders')} {item['title']} "
                    f"({result.get('frameHash') or 'no-hash'}, {result.get('wallSeconds')} s, "
                    f"eta {progress['etaSeconds']} s)",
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
