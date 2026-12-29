#!/usr/bin/env python3
"""Run a paired network-width experiment against one frozen application build."""

import argparse
import json
from pathlib import Path
import shutil
import statistics
import subprocess


def read_json(path):
    """Read one completed run artifact."""
    return json.loads(path.read_text())


def write_json(path, value):
    """Preserve exact configuration and aggregated measurements as readable JSON."""
    path.write_text(json.dumps(value, indent=2) + "\n")


def run_comparison(output):
    """Train every prespecified width/seed pair and require identical episode inputs."""
    root = Path(__file__).resolve().parent.parent
    project = root / "src/GameAi.EconomyModel.TrainingApp"
    if output.exists() and any(output.iterdir()):
        raise ValueError("Choose a new or empty comparison directory.")
    subprocess.run(
        ["dotnet", "build", str(project), "-c", "Release", "--nologo"],
        cwd=root, check=True,
    )
    output.mkdir(parents=True, exist_ok=True)
    runtime = output / "runtime"
    shutil.copytree(project / "bin/Release/net10.0", runtime)
    executable = runtime / "GameAi.EconomyModel.TrainingApp.dll"
    configuration = read_json(project / "Configuration/default.json")
    configuration.update(ScenarioSeed=20261009, EvaluationPerFaction=20)
    widths = [16, 64, 256, 1024]
    seeds = [1729, 2718, 31415]
    write_json(output / "experiment.json", {
        "Widths": widths, "Seeds": seeds, "BaseConfiguration": configuration,
        "Selection": "Every run is reported; held-out results never select weights.",
        "Timing": "Sequential runs, four training workers, one frozen Release build.",
    })
    runs = []
    manifest = None
    reference = None
    for width in widths:
        for seed in seeds:
            name = f"hidden-{width}-seed-{seed}"
            config = json.loads(json.dumps(configuration))
            config["Training"].update(HiddenUnits=width, Seed=seed)
            config_path = output / f"{name}.json"
            write_json(config_path, config)
            print(f"Training {name} ...", flush=True)
            with (output / f"{name}.log").open("w") as log:
                subprocess.run([
                    "dotnet", str(executable), "train", "--config", str(config_path),
                    "--output", str(output / name),
                ], cwd=root, stdout=log, stderr=subprocess.STDOUT, check=True)
            directory = output / name
            report = read_json(directory / "report.json")
            episodes = read_json(directory / "episodes.json")
            baseline = [row["Reference"] for row in report["Episodes"]]
            if manifest is None:
                manifest, reference = episodes, baseline
                write_json(output / "episodes.json", manifest)
            if episodes != manifest or baseline != reference:
                raise ValueError("Episode inputs, catalogs or reference outcomes changed between runs.")
            if any(row[policy]["Rejections"] for row in report["Episodes"]
                   for policy in ["Reference", "Neural", "Imitation"]):
                raise ValueError("A policy submitted rejected commands.")
            training = read_json(directory / "training.json")
            run = {
                "HiddenUnits": width, "Seed": seed, "Parameters": report["ParameterCount"],
                "TrainingSeconds": report["TrainingSeconds"],
                "DecisionMicroseconds": report["Inference"]["MicrosecondsPerDecision"],
                "InitialLoss": training["InitialLoss"], "FinalLoss": training["FinalLoss"],
                "TrainingFitness": training["TrainingFitness"], "Samples": training["Samples"],
                "HeldOutFitness": report["HeldOutNeural"], "ReferenceFitness": report["HeldOutReference"],
                "ModelPath": f"{name}/model.json", "Episodes": report["Episodes"],
                "Runtime": report["Runtime"], "ProcessorCount": report["ProcessorCount"],
            }
            runs.append(run)
            write_json(output / "measurements.json", runs)
            print(f"  held-out={run['HeldOutFitness']:.6f}, "
                  f"train={run['TrainingSeconds']:.1f}s, decision={run['DecisionMicroseconds']:.1f}us", flush=True)

    summary = summarize(runs, widths)
    write_json(output / "summary.json", summary)
    print(json.dumps(summary, indent=2), flush=True)


def summarize(runs, widths):
    """Aggregate paired episode outcomes and report variability across training seeds."""
    summary = []
    for width in widths:
        group = [run for run in runs if run["HiddenUnits"] == width]
        held_out = [row for run in group for row in run["Episodes"] if row["HeldOut"]]
        scores = [run["HeldOutFitness"] for run in group]
        summary.append({
            "HiddenUnits": width, "Parameters": group[0]["Parameters"],
            "MeanFitness": statistics.mean(scores), "SeedStdDev": statistics.stdev(scores),
            "MinSeedFitness": min(scores), "MaxSeedFitness": max(scores),
            "ReferenceFitness": group[0]["ReferenceFitness"],
            "MeanFulfillment": statistics.mean(row["Neural"]["Fulfillment"] for row in held_out),
            "ReferenceFulfillment": statistics.mean(row["Reference"]["Fulfillment"] for row in held_out),
            "Wins": sum(row["Neural"]["Fitness"] > row["Reference"]["Fitness"] + 1e-12 for row in held_out),
            "Ties": sum(abs(row["Neural"]["Fitness"] - row["Reference"]["Fitness"]) <= 1e-12 for row in held_out),
            "Losses": sum(row["Neural"]["Fitness"] < row["Reference"]["Fitness"] - 1e-12 for row in held_out),
            "MeanTrainingSeconds": statistics.mean(run["TrainingSeconds"] for run in group),
            "MedianDecisionMicroseconds": statistics.median(run["DecisionMicroseconds"] for run in group),
            "MeanImitationLoss": statistics.mean(run["FinalLoss"] for run in group),
            "MeanTrainingFitness": statistics.mean(run["TrainingFitness"] for run in group),
        })
    return summary


def main():
    """Require an explicit artifact directory and leave existing experiments intact."""
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", required=True, type=Path)
    args = parser.parse_args()
    run_comparison(args.output.resolve())


if __name__ == "__main__":
    main()
