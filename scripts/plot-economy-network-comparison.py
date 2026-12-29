#!/usr/bin/env python3
"""Plot completed paired capacity measurements and bootstrap their observed differences."""

import argparse
import json
from pathlib import Path

import matplotlib
matplotlib.use("Agg")
import matplotlib.pyplot as plt
import numpy as np


def analyze(directory):
    """Compare each width with the smallest network and reference on paired seeds and cases."""
    runs = json.loads((directory / "measurements.json").read_text())
    summary = json.loads((directory / "summary.json").read_text())
    widths = [row["HiddenUnits"] for row in summary]
    seeds = sorted({run["Seed"] for run in runs})
    lookup = {(run["HiddenUnits"], run["Seed"]): run for run in runs}
    rows = [row for row in runs[0]["Episodes"] if row["HeldOut"]]
    names = [row["Episode"] for row in rows]
    scores = np.array([
        [[row["Neural"]["Fitness"] for row in lookup[width, seed]["Episodes"] if row["HeldOut"]]
         for seed in seeds] for width in widths
    ])
    reference = np.array([row["Reference"]["Fitness"] for row in rows])
    strata = [np.array([i for i, name in enumerate(names) if f"-{faction}-" in name])
              for faction in ["Remnants", "Ashborn", "Mechanoids"]]
    assert sum(len(group) for group in strata) == len(rows)
    differences = np.empty((10000, len(widths), 2))
    random = np.random.default_rng(54803)
    for iteration in range(len(differences)):
        selected_seeds = random.integers(len(seeds), size=len(seeds))
        selected_cases = np.concatenate([random.choice(group, len(group), replace=True) for group in strata])
        means = scores[:, selected_seeds][:, :, selected_cases].mean(axis=(1, 2))
        differences[iteration, :, 0] = means - means[0]
        differences[iteration, :, 1] = means - reference[selected_cases].mean()
    analysis = {
        "Method": "10,000 paired bootstrap resamples of training seeds and test cases, stratified by faction; seed 54803.",
        "Caution": "Exploratory percentile intervals; only three training seeds and one fixed task distribution. No checkpoint selection uses these results.",
        "DistinctTestCases": len(rows), "TrainingSeeds": seeds, "Widths": [],
    }
    for i, width in enumerate(widths):
        analysis["Widths"].append({
            "HiddenUnits": width,
            "DifferenceVsSmallest": float(scores[i].mean() - scores[0].mean()),
            "IntervalVsSmallest": np.quantile(differences[:, i, 0], [0.025, 0.975]).tolist(),
            "DifferenceVsReference": float(scores[i].mean() - reference.mean()),
            "IntervalVsReference": np.quantile(differences[:, i, 1], [0.025, 0.975]).tolist(),
            "ByFaction": {
                faction: {"Neural": float(scores[i][:, group].mean()), "Reference": float(reference[group].mean())}
                for faction, group in zip(["Remnants", "Ashborn", "Mechanoids"], strata)
            },
        })
    (directory / "analysis.json").write_text(json.dumps(analysis, indent=2) + "\n")
    plot(directory, runs, summary)
    print(json.dumps(analysis, indent=2))


def plot(directory, runs, summary):
    """Create standalone quality and runtime figures with raw seed outcomes and clear error-bar semantics."""
    parameters = [row["Parameters"] for row in summary]
    figure, axes = plt.subplots(1, 3, figsize=(13, 4.5), constrained_layout=True)
    quality, training, latency = axes
    for run in runs:
        quality.scatter(run["Parameters"], run["HeldOutFitness"], color="#2463a0", alpha=0.65, s=24)
        training.scatter(run["Parameters"], run["TrainingSeconds"], color="#9a641d", alpha=0.65, s=24)
        latency.scatter(run["Parameters"], run["DecisionMicroseconds"], color="#287b57", alpha=0.65, s=24)
    quality.errorbar(parameters, [row["MeanFitness"] for row in summary],
                     yerr=[row["SeedStdDev"] for row in summary], color="#2463a0", marker="o", capsize=4,
                     label="Mean +/- seed SD")
    quality.axhline(summary[0]["ReferenceFitness"], color="#555555", linestyle="--", label="Reference controller")
    quality.set(title="Held-out quality (higher is better)", ylabel="Mean composite fitness")
    quality.legend(fontsize=8)
    training.plot(parameters, [row["MeanTrainingSeconds"] for row in summary], color="#9a641d", marker="o")
    training.set(title="Training cost", ylabel="Seconds per run (mean)")
    latency.plot(parameters, [row["MedianDecisionMicroseconds"] for row in summary], color="#287b57", marker="o")
    latency.set(title="Warm decision cost", ylabel="Microseconds per decision (median)")
    for axis in axes:
        axis.set_xscale("log", base=4)
        axis.set_xticks(parameters, [f"{value:,}" for value in parameters], fontsize=8)
        axis.set_xlabel("Network parameters")
        axis.grid(axis="y", alpha=0.2)
    figure.suptitle("Network width comparison: 3 seeds, 60 shared test cases, fixed training budget", fontsize=12)
    figure.savefig(directory / "comparison.png", dpi=180)
    figure.savefig(directory / "comparison.svg")
    plt.close(figure)


def main():
    """Analyze only a completed experiment, preserving raw measurements."""
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    analyze(parser.parse_args().directory.resolve())


if __name__ == "__main__":
    main()
