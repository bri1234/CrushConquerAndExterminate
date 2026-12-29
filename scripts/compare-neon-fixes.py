"""Freeze and evaluate Neon fixes against the same 90 equal-production Helium setups."""

import argparse
import concurrent.futures
import hashlib
import importlib.util
import json
import math
from pathlib import Path
import statistics
import subprocess
import time
import zipfile


def module(name, filename):
    """Reuse the established runner and metric definitions without changing the frozen baseline."""
    spec = importlib.util.spec_from_file_location(name, Path(__file__).with_name(filename))
    result = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(result)
    return result


runner = module("comparison_runner", "compare-neon-helium.py")
metrics = module("comparison_metrics", "summarize-neon-helium.py")
diagnostics = module("comparison_diagnostics", "analyze-neon-extended.py")
SMOKE = [("MLTI_01", "remnants", 202, 0), ("MLTI_03", "remnants", 505, 1), ("MLTI_15", "ashborn", 101, 0)]


def analyze(root, output, baseline_path):
    """Require all paired games and compare scores, activity and successful deliveries with the 180-minute baseline."""
    raw = json.loads((root / "revised-results.json").read_text())
    if len(raw) != 90 or len({row["id"] for row in raw}) != 90 or not all(row["valid"] for row in raw):
        raise SystemExit("The complete valid 90-game revised suite is required.")
    rows, evidence = [], []
    for row in raw:
        cache = Path(row["recording"]) / "metrics.json"
        if cache.exists():
            stats = json.loads(cache.read_text())
        else:
            stats = metrics.inspect(row)
            runner.write_json(cache, stats)
        rows.append(stats)
        evidence.append(diagnostics.diagnose(row, metrics))
    baseline = json.loads(baseline_path.read_text())
    before = {row["id"]: row for row in baseline}
    if set(before) != {row["id"] for row in rows}:
        raise SystemExit("The compared case identities differ.")
    pairs = {}
    changes = []
    for row in rows:
        old = before[row["id"]]
        if old["mapHash"] != row["mapHash"]:
            raise SystemExit("A compared map changed.")
        score = lambda r: 1 if r["winner"] == 1 else 0 if r["winner"] == 2 else 0.5
        delta = score(row) - score(old)
        pairs.setdefault((row["map"], row["faction"], row["seed"]), []).append(delta)
        changes.append({"id": row["id"], "before": old["winner"], "after": row["winner"], "scoreDelta": delta})
    differences = [statistics.mean(values) for values in pairs.values()]
    mean = statistics.mean(differences)
    margin = 2.0167 * statistics.stdev(differences) / math.sqrt(45)
    final_hours = [item["hours"][-1] for item in evidence if next(row for row in rows if row["id"] == item["id"])["winner"] == 0]
    totals = ("neon_income", "helium_income", "neon_damage", "helium_damage", "raidStarts", "transportStarts", "delivered",
              "neon_bunkerRewards", "helium_bunkerRewards", "neon_aircraftCreated", "helium_aircraftCreated", "rejectedCommands")
    summary = {
        "complete": True, "maximumGameMinutes": 180, "before": metrics.aggregate(baseline), "after": metrics.aggregate(rows),
        "pairedScoreDelta": {"pairs": 45, "mean": mean, "approximate95PercentInterval": [mean - margin, mean + margin],
                             "note": "Descriptive paired t interval for this fixed suite; not an estimate for unseen maps."},
        "maps": {name: {"before": metrics.aggregate([r for r in baseline if r["map"] == name]),
                        "after": metrics.aggregate([r for r in rows if r["map"] == name])} for name in runner.MAPS},
        "totals": {key: {"before": sum(r[key] for r in baseline), "after": sum(r[key] for r in rows)} for key in totals},
        "airOutcomes": {key: sum(r[key] for r in rows) for key in
                        ("successfulRaids", "abortedRaids", "successfulTransports", "abortedTransports")},
        "unresolvedFinalHour": {"games": len(final_hours), "neonNoDamage": sum(h["damage"]["1"] == 0 for h in final_hours),
                                "bothNoDamage": sum(h["damage"]["1"] == h["damage"]["2"] == 0 for h in final_hours),
                                "neonNoIncome": sum(h["income"]["1"] == 0 for h in final_hours),
                                "neonNoCompletedProduction": sum(h["productsCompleted"]["1"] == 0 for h in final_hours)},
        "runtimeManifestSha256": hashlib.sha256((root / "manifest.json").read_bytes()).hexdigest(),
        "baselineMatchesSha256": hashlib.sha256(baseline_path.read_bytes()).hexdigest(),
    }
    output.mkdir(parents=True, exist_ok=True)
    for name, data in (("summary.json", summary), ("matches.json", rows), ("changes.json", changes),
                       ("diagnosis.json", [{k: v for k, v in item.items() if k != "checkpoints"} for item in evidence])):
        runner.write_json(output / name, data)
    print(json.dumps(summary, indent=2), flush=True)


def main():
    """Run the three diagnosed setups with replay checks, then the complete 180-minute matrix in a new runtime."""
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("stage", choices=("smoke", "main", "analyze"))
    parser.add_argument("--installation")
    parser.add_argument("--root", default="artifacts/neon-helium-fixes")
    parser.add_argument("--baseline", type=Path, default=Path("artifacts/neon-helium/reports/extended-180/matches.json"),
                        help="Baseline matches.json produced by analyze-neon-extended.py.")
    parser.add_argument("--report", default="artifacts/neon-helium-fixes/reports")
    parser.add_argument("--workers", type=int, default=8)
    args = parser.parse_args()
    root = Path(args.root).resolve()
    if args.stage == "analyze":
        if not args.baseline.is_file():
            parser.error("Provide --baseline or run analyze-neon-extended.py first.")
        analyze(root, Path(args.report), args.baseline)
        return
    if not args.installation or not 1 <= args.workers <= 12:
        parser.error("A game installation and between one and twelve workers are required.")
    root.mkdir(parents=True, exist_ok=True)
    runtime = runner.prepare(root)
    if not (root / "source-hashes.json").exists():
        files = [p for folder in ("src/GameAi.AiBotNeon", "tests/GameAi.AiBotNeon.Tests") for p in Path(folder).rglob("*")
                 if p.is_file() and not {"bin", "obj"}.intersection(p.parts)]
        runner.write_json(root / "source-hashes.json", {str(p): hashlib.sha256(p.read_bytes()).hexdigest() for p in sorted(files)})
        with zipfile.ZipFile(root / "source.zip", "w", zipfile.ZIP_DEFLATED) as archive:
            for path in sorted(files):
                archive.write(path, str(path))
        (root / "source.patch").write_bytes(subprocess.check_output(["git", "diff", "--", "src/GameAi.AiBotNeon", "tests/GameAi.AiBotNeon.Tests"]))
    for name, expected in json.loads((root / "source-hashes.json").read_text()).items():
        if hashlib.sha256(Path(name).read_bytes()).hexdigest() != expected:
            raise SystemExit(f"Source differs from the frozen experiment: {name}; use a new root.")
    stage = "pilot" if args.stage == "smoke" else "revised"
    if args.stage == "main":
        smoke = json.loads((root / "pilot-results.json").read_text())
        if len(smoke) != len(SMOKE) or not all(row["valid"] for row in smoke):
            raise SystemExit("All diagnosed smoke games must pass replay verification first.")
    specs = SMOKE if args.stage == "smoke" else [(m, f, s, r) for m in runner.MAPS for f in runner.FACTIONS for s in runner.SEEDS for r in (0, 1)]
    ticks = 72000 if args.stage == "smoke" else 216000
    runner.write_json(root / f"{stage}-plan.json", {"maximumTicks": ticks, "workers": args.workers, "cases": specs,
                                                   "installation": str(Path(args.installation).resolve())})
    started, results = time.monotonic(), []
    with concurrent.futures.ThreadPoolExecutor(max_workers=args.workers) as pool:
        jobs = [pool.submit(runner.run_one, runtime, root, args.installation, stage, spec, ticks) for spec in specs]
        for job in concurrent.futures.as_completed(jobs):
            row = job.result()
            results.append(row)
            runner.write_json(root / f"{stage}-results.json", sorted(results, key=lambda item: item["id"]))
            result = row.get("result", {})
            print(f"[{len(results)}/{len(specs)}] {row['id']}: valid={row['valid']} winners={result.get('winningPlayerIds')} "
                  f"ticks={result.get('completedTicks')} wall={row['wallSeconds']:.1f}s", flush=True)
    runner.write_json(root / f"{stage}-timing.json", {"wallSeconds": time.monotonic() - started})
    if not all(row["valid"] for row in results):
        raise SystemExit("Invalid runs require investigation and are not scored as defeats.")


if __name__ == "__main__":
    main()
