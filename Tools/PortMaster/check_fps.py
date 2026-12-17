"""Check an FPS player CSV against enabled scenes and the frame budget."""
import argparse
import csv
import math
from pathlib import Path
import re

ROOT = Path(__file__).resolve().parents[2]


def scenes(selection):
    settings = (ROOT / "ProjectSettings/EditorBuildSettings.asset").read_text(encoding="utf-8-sig")
    enabled = re.findall(r"enabled: 1\s+path: .*/([^/\n]+)\.unity", settings)
    enabled = [label for name in enabled for label in (
        [f"{name}#{room}" for room in range(1, 4)] if name.startswith("Stage_3-") else [name])]
    if "Stage_World3Hall" in enabled:
        after_hall = enabled.index("Stage_World3Hall") + 1
        enabled[after_hall:after_hall] = ["Stage_3-7", "Stage_3-8"]
    if selection == "rooms":
        return [name for name in enabled if name.startswith("Stage_3-")]
    if selection == "all":
        return enabled
    groups = {"campaign": ("Stage_",), "battle": ("BattleMode_",), "gameplay": ("Stage_", "BattleMode_")}
    if selection in groups:
        return [scene for scene in enabled if scene.startswith(groups[selection])]
    if selection == "quick":
        selection = "Stage_1-1,BattleMode_1"
    names = {name.strip() for name in selection.split(",")}
    names = {label for name in names for label in (
        [f"{name}#{room}" for room in range(1, 4)] if f"{name}#1" in enabled else [name])}
    unknown = names.difference(enabled)
    if unknown:
        raise ValueError(f"Unknown scenes {sorted(unknown)}")
    return [name for name in enabled if name in names]


def check(report, selection, retry=None, verbose=False):
    expected = scenes(selection)
    with report.open(encoding="utf-8-sig", newline="") as stream:
        rows = list(csv.DictReader(stream))
    problems = []
    passed = set()
    actual = [row["scene"] for row in rows]
    if not expected or actual != expected:
        problems.append("Incomplete or unexpected scene list")
    for row in rows:
        scene = row["scene"]
        mode, players, bots = ("4P", 4, 0) if scene.startswith("Stage_") else (
            ("6P", 6, 5) if scene.startswith("BattleMode_") else ("idle", 0, 0))
        try:
            frames, seconds = int(row["frames"]), float(row["seconds"])
            fps, p95, p99, worst = (float(row[k]) for k in ("fps", "p95_ms", "p99_ms", "max_ms"))
            pan, travel = int(row["pan"]), float(row["travel_px"])
            valid = (row["status"] == "OK" and mode == row["mode"] and seconds >= 2.25 and
                     pan in (0, 1) and math.isfinite(travel) and travel >= pan and
                     int(row["players"]) == players and int(row["hard_com"]) == bots and
                     # Both seconds and FPS are independently rounded to three decimals.
                     frames > 0 and math.isfinite(seconds) and math.isfinite(fps) and
                     abs(frames - seconds * fps) <= .0005 * (seconds + fps) + .00000025 and
                     59.5 <= fps and 0 < p95 <= p99 <= worst <= 25 and p99 <= 20 and
                     int(row["over_25ms"]) == 0 and 0 <= int(row["over_budget"]) <= frames)
        except (KeyError, TypeError, ValueError):
            problems.append(f"{scene} malformed sample")
            continue
        detail = f"{scene} {row['mode']} {row['status']} {fps:.2f} FPS p99 {p99:.2f} ms max {worst:.2f} ms camera {travel:.1f} px"
        if valid and actual.count(scene) == 1:
            passed.add(scene)
            if verbose:
                print(detail)
        else:
            problems.append(detail)
    if retry is not None:
        remaining = [name for name in expected if name not in passed]
        if remaining:
            retry.write_text(",".join(remaining), encoding="utf-8")
    return problems


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("report", type=Path)
    parser.add_argument("selection", nargs="?", default="quick")
    parser.add_argument("--retry", type=Path, help="Write names of failed or missing scenes for another run")
    args = parser.parse_args()
    failures = check(args.report, args.selection, args.retry, verbose=True)
    print(f"{len(scenes(args.selection))} expected scenes, {len(failures)} problems")
    for problem in failures:
        print(problem)
    raise SystemExit(bool(failures))
