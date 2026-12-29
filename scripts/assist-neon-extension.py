"""Precompute eight queued extension cases in isolated directories, publishing only finished runs.

The primary runner already reuses completed measurements. Atomic directory publication
avoids concurrent writes: if it has started a case, the supplemental recording stays
separate and is never written over that case. Game rules and tick budgets are unchanged.
"""

import concurrent.futures
import importlib.util
import json
from pathlib import Path
import time


def main():
    """Assist the existing frozen experiment with four extra isolated processes."""
    spec = importlib.util.spec_from_file_location("comparison", Path(__file__).with_name("compare-neon-helium.py"))
    runner = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(runner)
    root = Path("artifacts/neon-helium").resolve()
    runtime = runner.prepare(root)
    plan = json.loads((root / "extended-plan.json").read_text())
    baseline = {r["id"]: r for r in json.loads((root / "main-results.json").read_text())}
    cases = [case for case in reversed(plan["cases"]) if not (root / "extended" / case).exists()][:8]
    installation = json.loads((root / "installation.json").read_text())["path"]
    started = time.monotonic()
    runner.write_json(root / "supplemental-plan.json", {"cases": cases, "extraWorkers": 4,
                      "maximumConcurrentWorkers": 8, "maximumTicks": plan["maximumTicks"]})

    def run(case):
        """Publish a completed verified directory only when the primary runner has not claimed it."""
        original = baseline[case]
        config = (original["map"], original["faction"], original["seed"], original["reverse"])
        row = runner.run_one(runtime, root, installation, "extended-parallel", config, plan["maximumTicks"])
        if not row["valid"]:
            raise RuntimeError(f"Invalid supplemental run: {case}")
        source = (root / "extended-parallel" / case).resolve()
        destination = (root / "extended" / case).resolve()
        # Validate both absolute paths before moving a directory on Windows.
        if source.parent != (root / "extended-parallel").resolve() or destination.parent != (root / "extended").resolve():
            raise ValueError("Publication escaped the experiment directory.")
        published = False
        if not destination.exists():
            row["recording"] = str(destination)
            row["supplementalWorker"] = True
            runner.write_json(source / "measurement.json", row)
            try:
                source.rename(destination)
                published = True
            except OSError:
                if not destination.exists():
                    raise
                row["recording"] = str(source)
                runner.write_json(source / "measurement.json", row)
        return {"id": case, "published": published, "result": row["result"], "wallSeconds": row["wallSeconds"]}

    results = []
    with concurrent.futures.ThreadPoolExecutor(max_workers=4) as pool:
        for future in concurrent.futures.as_completed([pool.submit(run, case) for case in cases]):
            row = future.result()
            results.append(row)
            runner.write_json(root / "supplemental-results.json", results)
            print(f"[{len(results)}/{len(cases)}] {row['id']}: published={row['published']} "
                  f"winners={row['result']['winningPlayerIds']}", flush=True)
    runner.write_json(root / "supplemental-timing.json", {"wallSeconds": time.monotonic() - started})


if __name__ == "__main__":
    main()
