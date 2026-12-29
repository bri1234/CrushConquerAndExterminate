"""Verify paired multi-seed evidence and incomplete-experiment screening."""

import copy
import importlib.util
from pathlib import Path
import unittest


spec = importlib.util.spec_from_file_location("strategy_validation", Path(__file__).parents[1] / "validate-strategy-networks.py")
validation = importlib.util.module_from_spec(spec)
spec.loader.exec_module(validation)


class StrategyValidationTests(unittest.TestCase):
    """Prevent changed inputs, reload discrepancies and partial seed sets from passing validation."""

    @staticmethod
    def report():
        """Create compact final-test evidence with an actual state and strategy trace."""
        return {
            "FrozenEconomySha256": "frozen",
            "Episodes": [{"Split": "final-test", "Episode": {"Name": "test"},
                          "Reference": {"Seconds": 1, "StateHash": 42, "Evaluation": {"Income": 500}},
                          "Neural": {"Seconds": 2, "StateHash": 43, "Evaluation": {"Income": 600}},
                          "ReferenceDecisions": [{"Kind": 1}], "NeuralDecisions": [{"Kind": 2}]}],
        }

    def test_elapsed_time_is_ignored_but_actual_reload_outcomes_are_retained(self):
        """Compare simulation outcomes rather than wall-clock measurements."""
        first = self.report()
        second = copy.deepcopy(first)
        second["Episodes"][0]["Neural"]["Seconds"] = 9
        self.assertEqual(validation.final_outcomes(first), validation.final_outcomes(second))
        second["Episodes"][0]["Neural"]["Evaluation"]["Income"] = 0
        self.assertNotEqual(validation.final_outcomes(first), validation.final_outcomes(second))

    def test_changed_economy_or_reference_prevents_seed_comparison(self):
        """Require identical frozen economic policy and deterministic reference behavior."""
        first = self.report()
        for change in ("economy", "reference", "trace"):
            second = copy.deepcopy(first)
            if change == "economy":
                second["FrozenEconomySha256"] = "different"
            elif change == "reference":
                second["Episodes"][0]["Reference"]["StateHash"] = 99
            else:
                second["Episodes"][0]["ReferenceDecisions"] = []
            with self.assertRaises(ValueError):
                validation.require_same_inputs({}, first, {}, second)

    def test_changed_manifest_or_empty_final_report_is_rejected(self):
        """Require fixed task inputs and at least one real final result."""
        with self.assertRaises(ValueError):
            validation.require_same_inputs({"Seed": 1}, self.report(), {"Seed": 2}, self.report())
        with self.assertRaises(ValueError):
            validation.final_outcomes({"Episodes": []})

    def test_incomplete_prespecified_seed_set_cannot_pass(self):
        """A saved partial summary must remain unapproved even after three successful seeds."""
        runs = [{"Seed": seed, "Difference": 0.02, "EconomicScreenPassed": True, "ReloadPassed": True} for seed in [1, 2, 3]]
        partial = validation.summarize(runs, [1, 2, 3, 4])
        self.assertFalse(partial["AllSeedsCompleted"])
        self.assertFalse(partial["ReadyForOpponentValidation"])
        complete = validation.summarize(runs, [1, 2, 3])
        self.assertTrue(complete["ReadyForOpponentValidation"])
        self.assertFalse(complete["Promoted"])

    def test_all_seeds_are_reported_and_a_failed_seed_blocks_screening(self):
        """Do not select a favorable seed using final-test scores."""
        runs = [{"Seed": seed, "Difference": delta, "EconomicScreenPassed": delta > 0, "ReloadPassed": True}
                for seed, delta in [(1, 0.2), (2, 0.1), (3, -0.1)]]
        result = validation.summarize(runs)
        self.assertAlmostEqual(0.2 / 3, result["MeanDifference"])
        self.assertEqual(-0.1, result["MinimumSeedDifference"])
        self.assertFalse(result["ReadyForOpponentValidation"])
        self.assertEqual(3, len(result["Runs"]))
        with self.assertRaises(ValueError):
            validation.summarize([runs[0], runs[0]])

    def test_prototype_separates_strength_from_execution_and_replay(self):
        """A weak functional prototype may pass; missing income, missing tasks and changed replay cannot."""
        report = {"Episodes": [], "ReadyForExtendedValidation": False, "Acceptance": {"Improvement": False}}
        for faction in range(3):
            for category in ("opening", "growth", "production", "mixed-army", "technology", "replacement", "recovery", "scarcity"):
                report["Episodes"].append({
                    "Split": "final-test", "Episode": {"Name": f"{faction}-{category}", "Faction": faction,
                                                        "Category": category, "Disruptions": [{"Count": 1}] if category == "recovery" else []},
                    "Reference": {"Seconds": 1},
                    "Neural": {"Seconds": 1, "AiFailures": 0, "Evaluation": {"Income": 1000, "Rejections": 0},
                               "FirstIncomeTick": 100, "FinalGoalProgress": {"Buildings:InfantryFactory": 1,
                               "Units:InfantryType2": 1, "Units:VehicleType1": 1, "Upgrade:InfantryFactory": 1},
                               "LossesApplied": 1 if category == "recovery" else 0,
                               "LossResults": [{"ReplacementTick": 200, "IncomeAfterReplacement": 100}]},
                    "NeuralDecisions": [{"Kind": kind, "Policy": "NeuralStrategyPolicy", "Scores": {"0": 1},
                                         "Army": 2 + kind, "Switches": kind} for kind in range(7)]})
        self.assertTrue(validation.prototype_summary(report, report)["ScenarioChecksPassed"])
        self.assertFalse(validation.prototype_summary(report, report)["OriginalQualityScreenPassed"])
        broken = copy.deepcopy(report)
        broken["Episodes"][0]["Neural"]["FirstIncomeTick"] = None
        self.assertFalse(validation.prototype_summary(broken, broken)["ScenarioChecksPassed"])
        self.assertFalse(validation.prototype_summary(report, broken)["ReloadPassed"])
        incomplete = copy.deepcopy(report)
        incomplete["Episodes"].pop()
        self.assertFalse(validation.prototype_summary(incomplete, incomplete)["ScenarioChecksPassed"])


if __name__ == "__main__":
    unittest.main()
