"""Protect completeness and deterministic-outcome checks in the NN1 experiment runner."""

import importlib.util
from pathlib import Path
import unittest

SPEC = importlib.util.spec_from_file_location("neon_economy", Path(__file__).parents[1] / "validate-neon-economy.py")
RUNNER = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(RUNNER)


class NeonEconomyRunnerTests(unittest.TestCase):
    """Reject partial or failed quality experiments and preserve more than aggregate scores."""

    def test_partial_or_failed_experiment_cannot_pass(self):
        """Every prescribed seed must pass the acceptance and reload checks."""
        seeds = [1729, 2718, 31415]
        runs = [{"Seed": seed, "Difference": 0.01, "NN1ChecksPassed": True, "ReloadPassed": True} for seed in seeds]
        self.assertFalse(RUNNER.summarize(runs[:2], seeds)["NN1Accepted"])
        self.assertTrue(RUNNER.summarize(runs, seeds)["NN1Accepted"])
        runs[-1]["ReloadPassed"] = False
        self.assertFalse(RUNNER.summarize(runs, seeds)["NN1Accepted"])
        runs[-1]["ReloadPassed"] = True
        runs[0]["NN1ChecksPassed"] = False
        self.assertFalse(RUNNER.summarize(runs, seeds)["NN1Accepted"])

    def test_replay_preserves_recovery_and_states(self):
        """Only elapsed time is excluded; a changed recovery result must break replay equality."""
        report = {"Episodes": [{"Episode": "test", "HeldOut": True,
            "Reference": {"Seconds": 1, "StateHash": 10, "LossResults": [{"ReplacementTick": 400}]},
            "Neural": {"Seconds": 2, "StateHash": 20, "LossResults": [{"ReplacementTick": 440}]}}]}
        before = RUNNER.outcomes(report)
        report["Episodes"][0]["Neural"]["Seconds"] = 9
        self.assertEqual(before, RUNNER.outcomes(report))
        report["Episodes"][0]["Neural"]["LossResults"][0]["ReplacementTick"] = 480
        self.assertNotEqual(before, RUNNER.outcomes(report))

    def test_failed_or_contaminated_development_cannot_unlock_final_tests(self):
        """Reject deadline failures, exposed final rows and incomplete validation even with a high mean."""
        registration = {"Architecture": {"Encoder": "test", "Parameters": 4, "HiddenUnits": 2},
            "DevelopmentGate": {"MinimumValidationMeanVersusPreviousSeed1729": 0.7,
                "MaximumValidationUrgentOrScarcityDeadlineRegressionVersusReference": 0.05}}
        manifest = [{"Split": "validation", "Episode": {"Name": "valid", "Category": "saving-urgent"}}]
        policy = {"AiFailures": 0, "Evaluation": {"Rejections": 0, "Fitness": 0.9}, "DeadlineSatisfaction": 1.0}
        report = {"Split": "development", "Encoder": "test", "ParameterCount": 4, "HiddenUnits": 2,
            "Episodes": [{"Episode": "valid", "Validation": True, "HeldOut": False,
                "Reference": dict(policy), "Neural": dict(policy)}]}
        self.assertTrue(RUNNER.development_screen(report, manifest, registration)["Passed"])
        report["Episodes"][0]["Neural"]["DeadlineSatisfaction"] = 0.9
        self.assertFalse(RUNNER.development_screen(report, manifest, registration)["Passed"])
        report["Episodes"][0]["Neural"]["DeadlineSatisfaction"] = 1.0
        report["Episodes"][0]["HeldOut"] = True
        self.assertFalse(RUNNER.development_screen(report, manifest, registration)["Passed"])
        report["Episodes"][0]["HeldOut"] = False
        report["Episodes"][0]["Validation"] = False
        self.assertFalse(RUNNER.development_screen(report, manifest, registration)["Passed"])


if __name__ == "__main__":
    unittest.main()
