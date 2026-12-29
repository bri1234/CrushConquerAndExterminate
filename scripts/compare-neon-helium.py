"""Run reproducible, equal-production Neon/Helium matches in isolated processes.

Build GameHeadlessApp in Release first. The runtime copy keeps the normal game
settings untouched. Recordings contain proprietary map data and stay in artifacts.
"""

import argparse
import concurrent.futures
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import time


MAPS = {"MLTI_01": (0, 7), "MLTI_03": (0, 6), "MLTI_15": (1, 7)}
FACTIONS = ("remnants", "ashborn", "mechanoids")
SEEDS = (101, 202, 303, 404, 505)


def write_json(path, value):
    """Write human-readable UTF-8 data."""
    path.write_text(json.dumps(value, indent=2) + "\n", encoding="utf-8")


def prepare(root):
    """Freeze the built runtime and normalize only its normal production factors."""
    runtime = root / "runtime"
    if (root / "manifest.json").exists():
        manifest = json.loads((root / "manifest.json").read_text(encoding="utf-8"))
        for name, expected in manifest["runtimeSha256"].items():
            if hashlib.sha256((runtime / name).read_bytes()).hexdigest() != expected:
                raise SystemExit(f"Frozen runtime changed: {name}")
        return runtime
    source = Path("src/GameHeadlessApp/bin/Release/net10.0")
    shutil.copytree(source, runtime, dirs_exist_ok=True)
    original = {}
    for bot in ("neon", "helium"):
        path = runtime / "AiSettings" / f"{bot}.json"
        settings = json.loads(path.read_text(encoding="utf-8-sig"))
        original[bot] = dict(settings["normal"])
        settings["normal"].update(costPercent=100, timePercent=100)
        write_json(path, settings)
    hashes = {str(p.relative_to(runtime)): hashlib.sha256(p.read_bytes()).hexdigest()
              for p in sorted(runtime.rglob("*")) if p.is_file()}
    write_json(root / "manifest.json", {
        "revision": subprocess.check_output(["git", "rev-parse", "HEAD"], text=True).strip(),
        "originalNormalSettings": original,
        "effectiveNormalSettings": {"thinkMs": 1000, "commands": 8,
                                    "costPercent": 100, "timePercent": 100},
        "runtimeSha256": hashes,
        "maps": MAPS, "seeds": SEEDS, "maximumTicks": 72000,
        "fog": "lineofsight", "workers": 4,
    })
    return runtime


def run_one(runtime, root, installation, stage, spec, maximum_ticks=72000):
    """Record one match, retaining failures separately from draws and wins."""
    map_name, faction, seed, reverse = spec
    run_id = f"{map_name}-{faction}-seed{seed}-swap{reverse}"
    directory = root / stage / run_id
    directory.mkdir(parents=True, exist_ok=True)
    measurement = directory / "measurement.json"
    if measurement.exists():
        previous_command = json.loads((directory / "command.json").read_text(encoding="utf-8"))
        if int(previous_command[previous_command.index("--max-ticks") + 1]) != maximum_ticks:
            raise ValueError(f"Cached run {run_id} has a different time limit; use a new stage/output.")
        return json.loads(measurement.read_text(encoding="utf-8"))
    starts = MAPS[map_name][:: -1 if reverse else 1]
    entrypoint = "NeonComparison.dll" if stage in ("control", "learning-off") else "GameHeadlessApp.dll"
    command = ["dotnet", str(runtime / entrypoint),
               "--kknd2-dir", installation, "--map", map_name,
               "--players", f"1:{faction}:normal:1:neon,2:{faction}:normal:2:helium",
               "--start-positions", f"1:{starts[0]},2:{starts[1]}",
               "--seed", str(seed), "--max-ticks", str(maximum_ticks),
               "--resources", "5000", "--tech-level", "5", "--oil", "normal",
               "--fog", "lineofsight", "--victory", "deathmatch",
               "--sample-interval", "400", "--record", str(directory), "--json"]
    if stage in ("pilot", "control"):
        command.append("--verify-determinism")
    if stage == "learning-off":
        command.append("--learning-off")
    if maximum_ticks > 72000:
        command.extend(["--snapshot-ticks", "72000,144000"])
    write_json(directory / "command.json", command)
    start = time.monotonic()
    with (directory / "stdout.json").open("w", encoding="utf-8") as stdout, \
            (directory / "stderr.txt").open("w", encoding="utf-8") as stderr:
        process = subprocess.run(command, stdout=stdout, stderr=stderr)
    row = {"id": run_id, "map": map_name, "faction": faction, "seed": seed,
           "reverse": reverse, "wallSeconds": round(time.monotonic() - start, 3),
           "exitCode": process.returncode, "recording": str(directory), "maximumTicks": maximum_ticks}
    try:
        result = json.loads((directory / "stdout.json").read_text(encoding="utf-8"))
        valid = process.returncode in (0, 2) and not result["aiFailures"] and not result["disabledPlayerIds"]
        row.update(valid=valid, result=result)
        if stage.startswith("extended") and valid:
            def prefix_hashes(path):
                """Read the original first hour's sampled simulation hashes."""
                hashes = []
                with path.open(encoding="utf-8") as stream:
                    for line in stream:
                        sample = json.loads(line)
                        if sample["tick"] > 72000:
                            break
                        hashes.append((sample["tick"], sample["stateHash"]))
                return hashes
            baseline_hashes = prefix_hashes(root / "main" / run_id / "timeseries.jsonl")
            actual_hashes = prefix_hashes(directory / "timeseries.jsonl")
            row["firstHourMatchesBaseline"] = actual_hashes == baseline_hashes
            row["comparedFirstHourHashes"] = len(baseline_hashes)
            if not row["firstHourMatchesBaseline"]:
                row.update(valid=False, error="The first hour differs from the frozen baseline.")
    except (ValueError, KeyError) as error:
        row.update(valid=False, error=str(error))
    write_json(measurement, row)
    return row


def main():
    """Run the frozen comparison, learning controls, or longer versions of baseline timeouts."""
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("stage", choices=("pilot", "main", "control", "learning-off", "extended"))
    parser.add_argument("--installation", required=True)
    parser.add_argument("--output", default="artifacts/neon-helium")
    parser.add_argument("--max-minutes", type=int, help="Extension time limit (default 180); baseline stages remain at 60.")
    args = parser.parse_args()
    maximum_ticks = (args.max_minutes if args.max_minutes is not None else
                     (180 if args.stage == "extended" else 60)) * 1200
    if maximum_ticks <= 0 or args.stage == "extended" and maximum_ticks < 144000:
        parser.error("The limit must be positive; extended runs require at least 120 minutes.")
    if args.stage != "extended" and maximum_ticks != 72000:
        parser.error("Use the extended stage to increase the frozen baseline's time limit.")
    root = Path(args.output).resolve()
    root.mkdir(parents=True, exist_ok=True)
    runtime = prepare(root)
    if args.stage in ("control", "learning-off"):
        runtime = root / "evaluation-runtime"
        if not runtime.exists():
            shutil.copytree(root / "runtime", runtime)
            for suffix in ("dll", "deps.json", "runtimeconfig.json", "pdb"):
                name = f"NeonComparison.{suffix}"
                shutil.copy2(Path("scripts/neon-comparison/bin/Release/net10.0") / name, runtime / name)
        # The evaluator must run the same frozen game and bot assemblies.
        manifest = json.loads((root / "manifest.json").read_text(encoding="utf-8"))
        for name, expected in manifest["runtimeSha256"].items():
            if hashlib.sha256((runtime / name).read_bytes()).hexdigest() != expected:
                raise SystemExit(f"Evaluation runtime differs: {name}")
    installation_file = root / "installation.json"
    installation = str(Path(args.installation).resolve())
    if installation_file.exists():
        if json.loads(installation_file.read_text(encoding="utf-8"))["path"] != installation:
            raise SystemExit("Use a new output directory when changing the installation.")
    else:
        write_json(installation_file, {"path": installation})
    if args.stage == "main":
        pilots = json.loads((root / "pilot-results.json").read_text(encoding="utf-8"))
        if len(pilots) != 6 or not all(p["valid"] for p in pilots):
            raise SystemExit("All six replay-verified pilots must pass before the main matrix.")
    if args.stage == "learning-off":
        controls = json.loads((root / "control-results.json").read_text(encoding="utf-8"))
        main_rows = {r["id"]: r for r in json.loads((root / "main-results.json").read_text(encoding="utf-8"))}
        if len(controls) != 6 or not all(r["valid"] and r["result"]["stateHash"] ==
                                       main_rows[r["id"]]["result"]["stateHash"] for r in controls):
            raise SystemExit("All six evaluator controls must reproduce the main matrix exactly.")
    specs = [(m, f, s, r) for m in MAPS
             for f in (FACTIONS if args.stage == "main" else ("remnants",))
             for s in (SEEDS if args.stage == "main" else (909,) if args.stage == "pilot" else (101,))
             for r in (0, 1)]
    if args.stage == "extended":
        baseline_path = root / "main-results.json"
        baseline = json.loads(baseline_path.read_text(encoding="utf-8"))
        if len(baseline) != 90 or not all(row["valid"] for row in baseline):
            raise SystemExit("The complete valid 90-game baseline is required.")
        draws = [row for row in baseline if row["result"]["outcome"] == "undecided"]
        specs = [(r["map"], r["faction"], r["seed"], r["reverse"]) for r in draws]
        plan = {"maximumTicks": maximum_ticks, "workers": 4,
                "baselineSha256": hashlib.sha256(baseline_path.read_bytes()).hexdigest(),
                "cases": [row["id"] for row in draws]}
        plan_path = root / "extended-plan.json"
        if plan_path.exists() and json.loads(plan_path.read_text(encoding="utf-8")) != plan:
            raise SystemExit("The existing extension plan has different cases or settings.")
        write_json(plan_path, plan)
    started = time.monotonic()
    results = []
    with concurrent.futures.ThreadPoolExecutor(max_workers=4) as pool:
        jobs = [pool.submit(run_one, runtime, root, args.installation, args.stage, spec, maximum_ticks) for spec in specs]
        for job in concurrent.futures.as_completed(jobs):
            row = job.result()
            results.append(row)
            write_json(root / f"{args.stage}-results.json", sorted(results, key=lambda r: r["id"]))
            result = row.get("result", {})
            print(f"[{len(results)}/{len(specs)}] {row['id']}: valid={row['valid']} "
                  f"winners={result.get('winningPlayerIds')} ticks={result.get('completedTicks')} "
                  f"wall={row['wallSeconds']:.1f}s", flush=True)
    write_json(root / f"{args.stage}-timing.json", {"wallSeconds": time.monotonic() - started})
    if not all(row["valid"] for row in results):
        raise SystemExit("Invalid runs require investigation; they are not scored as losses.")


if __name__ == "__main__":
    main()
