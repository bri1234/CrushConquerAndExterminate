"""Precompute queued revised games in isolated processes and publish only complete recordings."""

import argparse
import concurrent.futures
import importlib.util
import json
from pathlib import Path
import time


def main():
    """Use spare CPU capacity without changing rules or overwriting an active primary recording."""
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", default="artifacts/neon-helium-fixes")
    parser.add_argument("--workers", type=int, default=4)
    parser.add_argument("--count", type=int, default=8)
    parser.add_argument("--stage", choices=("supplemental", "supplemental-next"), default="supplemental")
    args = parser.parse_args()
    spec = importlib.util.spec_from_file_location("comparison", Path(__file__).with_name("compare-neon-helium.py"))
    runner = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(runner)
    root = Path(args.root).resolve()
    runtime = runner.prepare(root)
    plan = json.loads((root / "revised-plan.json").read_text())
    if not 1 <= args.workers <= 12 - plan["workers"] or args.count < 1:
        parser.error("Use a positive case count and keep the combined worker count at most twelve.")
    previously_scheduled = set()
    previous_workers = 0
    if args.stage != "supplemental":
        previous_plan = json.loads((root / "supplemental-plan.json").read_text())
        previous_results = json.loads((root / "supplemental-results.json").read_text())
        previously_scheduled = {tuple(case) for case in previous_plan["cases"]}
        remaining = len(previous_plan["cases"]) - len(previous_results)
        previous_workers = min(previous_plan["extraWorkers"], remaining)
        if plan["workers"] + previous_workers + args.workers > 12:
            parser.error("Wait for enough first-stage cases to finish before reusing their worker slots.")

    def identity(case):
        """Keep the primary runner's exact map/faction/seed/start identity."""
        return f"{case[0]}-{case[1]}-seed{case[2]}-swap{case[3]}"

    cases = [case for case in reversed(plan["cases"]) if tuple(case) not in previously_scheduled and
             not (root / "revised" / identity(case)).exists()][:args.count]
    runner.write_json(root / f"{args.stage}-plan.json", {"cases": cases, "extraWorkers": args.workers,
                      "previousStageRemainingWorkersBound": previous_workers,
                      "maximumConcurrentWorkers": plan["workers"] + previous_workers + args.workers,
                      "maximumTicks": plan["maximumTicks"]})
    started = time.monotonic()

    def run(case):
        """Move a finished, validated directory atomically only if the primary has not started that case."""
        name = identity(case)
        destination = (root / "revised" / name).resolve()
        if destination.exists():
            return {"id": name, "skipped": True, "published": False}
        row = runner.run_one(runtime, root, plan["installation"], args.stage, case, plan["maximumTicks"])
        if not row["valid"]:
            raise RuntimeError(f"Invalid supplemental run: {name}")
        source = (root / args.stage / name).resolve()
        if source.parent != (root / args.stage).resolve() or destination.parent != (root / "revised").resolve():
            raise ValueError("Publication escaped the experiment directory.")
        published = False
        if not destination.exists():
            row.update(recording=str(destination), supplementalWorker=True)
            runner.write_json(source / "measurement.json", row)
            try:
                source.rename(destination)
                published = True
            except OSError:
                if not destination.exists():
                    raise
                row["recording"] = str(source)
                runner.write_json(source / "measurement.json", row)
        return {"id": name, "published": published, "wallSeconds": row["wallSeconds"], "result": row["result"]}

    results = []
    with concurrent.futures.ThreadPoolExecutor(max_workers=args.workers) as pool:
        for future in concurrent.futures.as_completed([pool.submit(run, case) for case in cases]):
            row = future.result()
            results.append(row)
            runner.write_json(root / f"{args.stage}-results.json", results)
            print(f"[{len(results)}/{len(cases)}] {row['id']}: published={row['published']}", flush=True)
    runner.write_json(root / f"{args.stage}-timing.json", {"wallSeconds": time.monotonic() - started})


if __name__ == "__main__":
    main()
