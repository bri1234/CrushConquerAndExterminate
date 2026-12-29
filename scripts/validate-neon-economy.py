#!/usr/bin/env python3
"""Evaluate every prespecified NN1 training seed on one frozen Release runtime."""

import argparse
import hashlib
import json
from pathlib import Path
import shutil
import statistics
import subprocess


def read_json(path):
    """Read an experiment artifact."""
    return json.loads(path.read_text())


def write_json(path, value):
    """Write complete readable experiment evidence."""
    path.write_text(json.dumps(value, indent=2) + "\n")


def outcomes(report):
    """Keep final states, goals, losses and timelines while removing only variable timing."""
    rows = []
    for row in report["Episodes"]:
        if row["HeldOut"]:
            fixed = {key: row[key] for key in ("Episode", "Reference", "Neural")}
            fixed = json.loads(json.dumps(fixed))
            for policy in ("Reference", "Neural"):
                fixed[policy].pop("Seconds")
            rows.append(fixed)
    if not rows:
        raise ValueError("Final-test outcomes are missing.")
    return rows


def summarize(runs, seeds):
    """Report all planned seeds and uncertainty without choosing on final-test results."""
    complete = {run["Seed"] for run in runs} == set(seeds)
    differences = [run["Difference"] for run in runs]
    deviation = statistics.stdev(differences) if len(runs) > 1 else None
    mean = statistics.mean(differences) if differences else None
    interval = None
    if len(runs) == 3:
        half = 4.3026527299 * deviation / 3**0.5
        interval = [mean - half, mean + half]
    return {
        "Format": "neon-economy-seeds-1", "Seeds": seeds,
        "Complete": complete, "CompletedSeeds": [run["Seed"] for run in runs],
        "MeanDifference": mean, "SeedStandardDeviation": deviation,
        "SeedMean95PercentTInterval": interval,
        "NN1Accepted": complete and len(runs) >= 3 and all(run["NN1ChecksPassed"] and run["ReloadPassed"] for run in runs),
        "AllCurrentRuntimeScreensPassed": complete and len(runs) >= 3 and all(run.get("CurrentRuntimeScreenPassed", False) for run in runs),
        "Promoted": False,
        "Selection": "Checkpoints and any subsequent seed selection use validation only; report every final test.",
        "Runs": runs,
    }


def development_screen(report, manifest, registration):
    """Keep final tests sealed when the registered development prerequisites fail."""
    expected = {row["Episode"]["Name"]: row for row in manifest if row["Split"] in ("training", "validation")}
    rows = report["Episodes"]
    validation = [row for row in rows if row["Validation"]]
    expected_validation = {name for name, row in expected.items() if row["Split"] == "validation"}
    gate = registration["DevelopmentGate"]
    checks = {
        "DevelopmentOnly": report.get("Split") == "development" and not any(row["HeldOut"] for row in rows),
        "CompletePartitions": len(rows) == len(expected) and {row["Episode"] for row in rows} == set(expected)
            and {row["Episode"] for row in validation} == expected_validation,
        "RegisteredArchitecture": report.get("Encoder") == registration["Architecture"]["Encoder"]
            and report.get("ParameterCount") == registration["Architecture"]["Parameters"]
            and report.get("HiddenUnits") == registration["Architecture"]["HiddenUnits"],
        "NoExecutionFailures": all(row[policy]["AiFailures"] == 0 and row[policy]["Evaluation"]["Rejections"] == 0
            for row in rows for policy in ("Reference", "Neural")),
    }
    mean = statistics.mean(row["Neural"]["Evaluation"]["Fitness"] for row in validation) if validation else None
    checks["ValidationMean"] = mean is not None and mean >= gate["MinimumValidationMeanVersusPreviousSeed1729"]
    deadline_regressions = []
    for row in validation:
        episode = expected.get(row["Episode"], {}).get("Episode", {})
        if episode.get("Category") in ("saving-urgent", "expansion-scarcity"):
            difference = row["Neural"]["DeadlineSatisfaction"] - row["Reference"]["DeadlineSatisfaction"]
            if difference < -gate["MaximumValidationUrgentOrScarcityDeadlineRegressionVersusReference"]:
                deadline_regressions.append({"Episode": row["Episode"], "Difference": difference})
    checks["UrgentAndScarceDeadlines"] = not deadline_regressions
    return {"Passed": all(checks.values()), "Checks": checks, "ValidationMean": mean,
            "DeadlineRegressions": deadline_regressions, "FinalTestsAuthorizedByDevelopmentScreen": all(checks.values())}


def run(output, config_path, seeds, runtime_path, baseline_path, registration_path=None, development_path=None):
    """Freeze all inputs before sequential fits and exact saved-model replay checks."""
    root = Path(__file__).resolve().parent.parent
    if len(set(seeds)) != len(seeds) or not seeds or any(seed < -2147483648 or seed > 2147483647 for seed in seeds):
        raise ValueError("Choose distinct 32-bit training seeds.")
    if output.exists() and any(output.iterdir()):
        raise ValueError("Choose a new or empty experiment directory.")
    configuration = read_json(config_path)
    if (registration_path is None) != (development_path is None):
        raise ValueError("Supply --registration and --development together.")
    screen = None
    if registration_path is not None:
        registration = read_json(registration_path)
        if registration["TrainingSeeds"] != seeds or hashlib.sha256(config_path.read_bytes()).hexdigest() != registration["ConfigurationSha256"]:
            raise ValueError("Quality seeds and configuration must match the registration exactly.")
        development_input = root / registration["DevelopmentConfiguration"]
        if hashlib.sha256(development_input.read_bytes()).hexdigest() != registration["DevelopmentConfigurationSha256"]:
            raise ValueError("The registered development configuration has changed.")
        expected_development = read_json(development_input)
        development_config = read_json(development_path / "configuration.json")
        for key, value in expected_development.items():
            actual = development_config.get(key)
            if isinstance(value, dict):
                matches = isinstance(actual, dict) and all(actual.get(name) == setting for name, setting in value.items())
            else:
                matches = actual == value
            if not matches:
                raise ValueError(f"The completed development run differs from the registered configuration: {key}")
        if not (development_path / "report.json").is_file():
            raise ValueError("The development run has no completed comparison report; final tests remain unplayed.")
        screen = development_screen(read_json(development_path / "report.json"),
            read_json(development_path / "episodes.json"), registration)
        if not screen["Passed"]:
            raise ValueError(f"Registered development screen failed; final tests remain unplayed: {screen}")
        screen["InputSha256"] = {name: hashlib.sha256((development_path / name).read_bytes()).hexdigest()
            for name in ("configuration.json", "episodes.json", "report.json", "model.json")}
    output.mkdir(parents=True, exist_ok=True)
    if registration_path is not None:
        shutil.copyfile(registration_path, output / "registered-experiment.json")
        write_json(output / "development-screen.json", screen)
    if runtime_path is None:
        project = root / "src/GameAi.EconomyModel.TrainingApp"
        subprocess.run(["dotnet", "build", str(project), "-c", "Release", "-m:1", "--nologo"], check=True)
        runtime_path = project / "bin/Release/net10.0"
    shutil.copytree(runtime_path, output / "runtime")
    executable = output / "runtime/GameAi.EconomyModel.TrainingApp.dll"
    write_json(output / "runtime-sha256.json", {
        str(path.relative_to(output / "runtime")): hashlib.sha256(path.read_bytes()).hexdigest()
        for path in sorted((output / "runtime").rglob("*")) if path.is_file()
    })
    baseline_options = []
    if baseline_path:
        shutil.copyfile(baseline_path, output / "input-baseline.json")
        baseline_options = ["--baseline", str(output / "input-baseline.json")]
    write_json(output / "experiment.json", {"Seeds": seeds, "Configuration": configuration,
        "BaselineProvided": baseline_path is not None,
        "Acceptance": "Existing checks plus NN1 recovery, deadlines, per-goal and regression screens; no threshold adjustment.",
        "Workers": configuration["Training"]["Workers"], "Execution": "Sequential seeds on one frozen host."})
    runs = []
    manifest = references = None
    for seed in seeds:
        name = f"seed-{seed}"
        config = json.loads(json.dumps(configuration))
        config["Training"]["Seed"] = seed
        config_file = output / f"{name}.json"
        write_json(config_file, config)
        directory = output / name
        print(f"Training {name}", flush=True)
        with (output / f"{name}.log").open("w") as log:
            subprocess.run(["dotnet", str(executable), "headless-train", "--config", str(config_file),
                            "--output", str(directory), *baseline_options], cwd=root, stdout=log, stderr=subprocess.STDOUT, check=True)
        report = read_json(directory / "report.json")
        current_manifest = read_json(directory / "episodes.json")
        current_references = [row["Reference"] for row in outcomes(report)]
        if manifest is None:
            manifest, references = current_manifest, current_references
            write_json(output / "episodes.json", manifest)
        if current_manifest != manifest or current_references != references:
            raise ValueError("Episode/catalog inputs or reference outcomes changed between seeds.")
        reloaded = output / f"{name}-reloaded"
        with (output / f"{name}-reloaded.log").open("w") as log:
            subprocess.run(["dotnet", str(executable), "headless-evaluate", "--config", str(config_file),
                            "--model", str(directory / "model.json"), "--split", "final-test", "--output", str(reloaded),
                            *baseline_options], cwd=root, stdout=log, stderr=subprocess.STDOUT, check=True)
        reload_passed = outcomes(report) == outcomes(read_json(reloaded / "report.json"))
        if not reload_passed:
            raise ValueError(f"Saved-model replay changed final outcomes for {seed}.")
        validation_mean = statistics.mean(row["Neural"]["Evaluation"]["Fitness"] for row in report["Episodes"] if row["Validation"])
        runs.append({"Seed": seed, "Difference": report["HeldOutNeural"] - report["HeldOutReference"],
            "ValidationMean": validation_mean, "ModelSha256": hashlib.sha256((directory / "model.json").read_bytes()).hexdigest(),
            "NN1ChecksPassed": report["Acceptance"]["NN1ChecksPassed"], "ReloadPassed": reload_passed,
            "CurrentRuntimeScreenPassed": report["Acceptance"]["CurrentRuntimeScreenPassed"],
            "Acceptance": report["Acceptance"]})
        write_json(output / "summary.json", summarize(runs, seeds))
        print(f"Completed {name}: difference={runs[-1]['Difference']:.6f}, accepted={runs[-1]['NN1ChecksPassed']}", flush=True)


def main():
    """Require explicit artifacts and optional already frozen runtime/baseline."""
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--config", type=Path, default=Path("src/GameAi.EconomyModel.TrainingApp/Configuration/neon-nn1.json"))
    parser.add_argument("--runtime", type=Path)
    parser.add_argument("--baseline", type=Path)
    parser.add_argument("--registration", type=Path, help="Require the exact registered configuration and a passed development screen.")
    parser.add_argument("--development", type=Path, help="Completed development directory for --registration.")
    parser.add_argument("--seeds", nargs="+", type=int, default=[1729, 2718, 31415])
    args = parser.parse_args()
    run(args.output.resolve(), args.config.resolve(), args.seeds,
        args.runtime.resolve() if args.runtime else None, args.baseline.resolve() if args.baseline else None,
        args.registration.resolve() if args.registration else None, args.development.resolve() if args.development else None)


if __name__ == "__main__":
    main()
