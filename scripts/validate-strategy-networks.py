#!/usr/bin/env python3
"""Train prespecified strategy seeds on one frozen host and report every final result."""

import argparse
import json
from pathlib import Path
import shutil
import statistics
import subprocess


def read_json(path):
    """Read a complete run artifact."""
    return json.loads(path.read_text())


def write_json(path, value):
    """Preserve readable experiment inputs and results."""
    path.write_text(json.dumps(value, indent=2) + "\n")


def final_outcomes(report):
    """Remove variable elapsed time while preserving paired states, goals, traces and timelines."""
    rows = []
    for row in report["Episodes"]:
        if row["Split"] != "final-test":
            continue
        fixed = json.loads(json.dumps(row))
        for policy in ("Reference", "Neural"):
            fixed[policy].pop("Seconds", None)
        rows.append(fixed)
    if not rows:
        raise ValueError("The strategy report contains no final-test outcomes.")
    return rows


def require_same_inputs(first_manifest, first_report, manifest, report):
    """Reject comparisons across changed catalogs, episodes, frozen economics or reference behavior."""
    if first_manifest != manifest or first_report["FrozenEconomySha256"] != report["FrozenEconomySha256"]:
        raise ValueError("Strategy episodes, catalogs or economic weights changed between seeds.")
    before = [(row["Episode"], row["Reference"], row["ReferenceDecisions"]) for row in final_outcomes(first_report)]
    after = [(row["Episode"], row["Reference"], row["ReferenceDecisions"]) for row in final_outcomes(report)]
    if before != after:
        raise ValueError("Reference strategy outcomes changed between seeds.")


def summarize(runs, expected_seeds=None):
    """Report seed variability and every economic screen without selecting the best final-test seed."""
    if not runs or len({run["Seed"] for run in runs}) != len(runs):
        raise ValueError("Provide distinct completed training seeds.")
    expected_seeds = expected_seeds if expected_seeds is not None else [run["Seed"] for run in runs]
    if not {run["Seed"] for run in runs}.issubset(set(expected_seeds)):
        raise ValueError("An unplanned training seed was included.")
    complete = {run["Seed"] for run in runs} == set(expected_seeds)
    differences = [run["Difference"] for run in runs]
    passed = all(run["EconomicScreenPassed"] and run["ReloadPassed"] for run in runs)
    return {
        "Format": "neon-strategy-seed-summary-1", "Seeds": expected_seeds,
        "CompletedSeeds": [run["Seed"] for run in runs], "AllSeedsCompleted": complete,
        "MeanDifference": statistics.mean(differences),
        "SeedStandardDeviation": statistics.stdev(differences) if len(runs) > 1 else None,
        "MinimumSeedDifference": min(differences), "MaximumSeedDifference": max(differences),
        "AllEconomicScreensPassed": passed, "MultipleSeedsPassed": len(runs) >= 3,
        "ReadyForOpponentValidation": passed and len(runs) >= 3 and complete,
        "Promoted": False, "ModelSelection": "No final-test seed selection; every prespecified seed is reported.",
        "Limitations": "Passive opponents and synthetic economic tasks; active-opponent and full-game assessment remain required.",
        "Runs": runs,
    }


def run_experiment(output, config_path, seeds, economy_path):
    """Freeze a Release host, train sequentially, verify reloads and persist paired multi-seed evidence."""
    if not seeds or len(set(seeds)) != len(seeds) or any(seed < -2147483648 or seed > 2147483647 for seed in seeds):
        raise ValueError("Choose distinct 32-bit training seeds.")
    if output.exists() and any(output.iterdir()):
        raise ValueError("Choose a new or empty strategy experiment directory.")
    root = Path(__file__).resolve().parent.parent
    project = root / "src/GameAi.EconomyModel.TrainingApp"
    configuration = read_json(config_path or project / "Configuration/strategy.json")
    if economy_path is not None and not economy_path.is_file():
        raise ValueError("The frozen economic model file is missing.")
    subprocess.run(["dotnet", "build", str(project), "-c", "Release", "--nologo"], cwd=root, check=True)
    output.mkdir(parents=True, exist_ok=True)
    runtime = output / "runtime"
    shutil.copytree(project / "bin/Release/net10.0", runtime)
    executable = runtime / "GameAi.EconomyModel.TrainingApp.dll"
    economy_options = []
    if economy_path is not None:
        frozen_economy = output / "input-economy.json"
        shutil.copyfile(economy_path, frozen_economy)
        economy_options = ["--economy-model", str(frozen_economy)]
    write_json(output / "experiment.json", {
        "Seeds": seeds, "Configuration": configuration,
        "Selection": "Validation selects checkpoints within each seed; final tests never select seeds or weights.",
        "Timing": "Sequential seeds using one frozen Release build.",
    })
    runs = []
    first_manifest = first_report = None
    for seed in seeds:
        name = f"seed-{seed}"
        config = json.loads(json.dumps(configuration))
        config.setdefault("Training", {})["Seed"] = seed
        path = output / f"{name}.json"
        write_json(path, config)
        print(f"Training {name} ...", flush=True)
        with (output / f"{name}.log").open("w") as log:
            subprocess.run(["dotnet", str(executable), "strategy-train", "--config", str(path),
                            "--output", str(output / name), *economy_options],
                           cwd=root, stdout=log, stderr=subprocess.STDOUT, check=True)
        directory = output / name
        report = read_json(directory / "report.json")
        manifest = read_json(directory / "episodes.json")
        if first_manifest is None:
            first_manifest, first_report = manifest, report
            write_json(output / "episodes.json", manifest)
        require_same_inputs(first_manifest, first_report, manifest, report)
        reloaded = output / f"{name}-reloaded"
        with (output / f"{name}-reloaded.log").open("w") as log:
            subprocess.run(["dotnet", str(executable), "strategy-evaluate", "--config", str(directory / "configuration.json"),
                            "--model", str(directory / "model.json"), "--economy-model", str(directory / "frozen-economy.json"),
                            "--split", "final-test", "--output", str(reloaded)],
                           cwd=root, stdout=log, stderr=subprocess.STDOUT, check=True)
        reload_report = read_json(reloaded / "report.json")
        require_same_inputs(manifest, report, read_json(reloaded / "episodes.json"), reload_report)
        if final_outcomes(report) != final_outcomes(reload_report):
            raise ValueError(f"Model reload changed outcomes for {name}.")
        runs.append({
            "Seed": seed, "Difference": report["FinalTestDifference"],
            "EconomicScreenPassed": report["ReadyForExtendedValidation"], "ReloadPassed": True,
            "ModelPath": f"{name}/model.json", "Acceptance": report["Acceptance"],
        })
        write_json(output / "summary.json", summarize(runs, seeds))
        print(f"  difference={report['FinalTestDifference']:.6f}; economic screening={report['ReadyForExtendedValidation']}", flush=True)
    summary = summarize(runs, seeds)
    print(f"Mean difference: {summary['MeanDifference']:.6f}; ready for opponent validation: {summary['ReadyForOpponentValidation']}", flush=True)


def main():
    """Require an explicit experiment directory and accept only prespecified seeds and frozen inputs."""
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", required=True, type=Path)
    parser.add_argument("--config", type=Path)
    parser.add_argument("--economy-model", type=Path)
    parser.add_argument("--seeds", type=int, nargs="+", default=[1729, 2718, 31415])
    parser.add_argument("--report", type=Path, help="Assess an existing prototype report without training.")
    parser.add_argument("--replay", type=Path, help="Exact saved-model final replay report for --report.")
    args = parser.parse_args()
    if args.report or args.replay:
        if not args.report or not args.replay or args.config or args.economy_model:
            parser.error("Use --report and --replay together, without training inputs.")
        if args.output.exists():
            parser.error("Choose a new summary file.")
        report, replay = read_json(args.report), read_json(args.replay)
        require_same_inputs(read_json(args.report.parent / "episodes.json"), report,
                            read_json(args.replay.parent / "episodes.json"), replay)
        summary = prototype_summary(report, replay)
        write_json(args.output, summary)
        print(json.dumps(summary, indent=2))
        return
    run_experiment(args.output.resolve(), args.config.resolve() if args.config else None, args.seeds,
                   args.economy_model.resolve() if args.economy_model else None)


def prototype_summary(report, replay):
    """Assess functional NN2 evidence without relabelling the original strength screen as passed."""
    rows = final_outcomes(report)
    issues = []
    observed = set()
    factions = set()
    for row in rows:
        episode, result = row["Episode"], row["Neural"]
        name = episode["Name"]
        factions.add(episode["Faction"])
        decisions = row["NeuralDecisions"]
        observed.update(decision["Kind"] for decision in decisions)
        if not decisions or any(decision.get("Policy") != "NeuralStrategyPolicy" or
                                not decision.get("Scores") for decision in decisions):
            issues.append(f"{name}: missing neural ranking evidence")
        if result["AiFailures"] or result["Evaluation"]["Rejections"]:
            issues.append(f"{name}: execution failure")
        if result["FirstIncomeTick"] is None or result["Evaluation"]["Income"] <= 0:
            issues.append(f"{name}: no income")
        if not any(decision["Army"] > decisions[0]["Army"] for decision in decisions):
            issues.append(f"{name}: no produced army growth")
        if not any(decision["Switches"] > 0 for decision in decisions):
            issues.append(f"{name}: no strategy change")
        goals = result["FinalGoalProgress"]
        category = episode["Category"]
        required = {"production": ["Buildings:InfantryFactory"],
                    "mixed-army": ["Units:InfantryType2", "Units:VehicleType1"],
                    "technology": ["Upgrade:InfantryFactory"]}.get(category, [])
        for goal in required:
            if goals.get(goal, 0) <= 0:
                issues.append(f"{name}: no realized {goal}")
        if category == "production" and goals.get("Buildings:InfantryFactory", 0) < 1:
            issues.append(f"{name}: parallel production not established")
        expected_losses = sum(loss["Count"] for loss in episode["Disruptions"])
        if result["LossesApplied"] != expected_losses:
            issues.append(f"{name}: scripted loss did not occur")
        if category == "recovery" and (expected_losses <= 0 or not result["LossResults"] or any(
                loss["ReplacementTick"] is None or loss["IncomeAfterReplacement"] <= 0
                for loss in result["LossResults"])):
            issues.append(f"{name}: income not restored after replacement")
    # Enums are serialized numerically by the existing strategy report contract.
    if len(factions) != 3:
        issues.append("Missing faction coverage")
    categories = {"opening", "growth", "production", "mixed-army", "technology", "replacement", "recovery", "scarcity"}
    for faction in factions:
        covered = {row["Episode"]["Category"] for row in rows if row["Episode"]["Faction"] == faction}
        if not categories.issubset(covered):
            issues.append(f"{faction}: missing functional scenarios")
    if observed != set(range(7)):
        issues.append(f"Unobserved enabled packages: {sorted(set(range(7)) - observed)}")
    reloaded = rows == final_outcomes(replay)
    if not reloaded:
        issues.append("Saved-model replay differs")
    return {"Format": "neon-nn2-prototype-screen-1", "ScenarioChecksPassed": not issues,
            "ReloadPassed": reloaded, "FinalCases": len(rows), "ObservedPackages": sorted(observed),
            "OriginalQualityScreenPassed": report["ReadyForExtendedValidation"],
            "OriginalAcceptance": report["Acceptance"], "Issues": issues, "Promoted": False,
            "Limitations": "Ordinary factory lifecycle tests and economic regression evidence are required separately; no combat-strength claim."}


if __name__ == "__main__":
    main()
