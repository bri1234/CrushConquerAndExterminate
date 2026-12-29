using GameAi.AiBotNeon.Strategy;
using GameAi.EconomyModel.Game;
using GameCoreLib.SpriteFiles;

namespace GameAi.EconomyModel.TrainingApp.Strategy;

/// <summary>Prevents mean improvements and scenario labels from hiding economic regressions or untested behavior.</summary>
internal static class StrategyAcceptance
{
    /// <summary>Assesses frozen final-test outcomes only; these checks never select a model or change rewards.</summary>
    internal static StrategyAcceptanceResult Evaluate(IReadOnlyList<StrategyComparison> comparisons, StrategyAcceptanceSettings settings)
    {
        settings.Validate();
        var final = comparisons.Where(row => row.Split == "final-test").ToArray();
        if (final.Length == 0)
        {
            throw new ArgumentException("Strategy screening requires untouched final-test cases.");
        }
        var issues = new List<StrategyQualityIssue>();
        GameSpriteFaction[] factions = [GameSpriteFaction.Remnants, GameSpriteFaction.Ashborn, GameSpriteFaction.Mechanoids];
        bool coverage = true;
        foreach (var faction in factions)
        {
            foreach (string category in StrategyCurriculum.Categories)
            {
                if (!final.Any(row => row.Episode.Faction == faction && row.Episode.Category == category))
                {
                    coverage = false;
                    issues.Add(new($"{faction}/{category}", "missing-scenario"));
                }
            }
        }
        bool strategyCoverage = true;
        foreach (var kind in Enum.GetValues<StrategyKind>())
        {
            if (!final.SelectMany(row => row.ReferenceDecisions).Any(decision => decision.Kind == kind) ||
                !final.SelectMany(row => row.NeuralDecisions).Any(decision => decision.Kind == kind))
            {
                strategyCoverage = false;
                issues.Add(new(kind.ToString(), "unobserved-strategy"));
            }
        }
        bool execution = true, income = true, realized = true, recovery = true, cases = true;
        foreach (var row in final)
        {
            string name = row.Episode.Name;
            if (row.Neural.AiFailures > 0 || row.Neural.Evaluation.Rejections > 0)
            {
                execution = false;
                issues.Add(new(name, "execution-failure"));
            }
            if (row.Reference.FirstIncomeTick is not int referenceIncome)
            {
                income = false;
                realized = false;
                issues.Add(new(name, "reference-never-earned-income"));
            }
            else if (row.Neural.FirstIncomeTick is not int neuralIncome || (long)neuralIncome - referenceIncome > settings.MaximumFirstIncomeDelayTicks)
            {
                income = false;
                issues.Add(new(name, "missing-or-late-income"));
            }
            int expectedLosses = row.Episode.Disruptions.Sum(loss => loss.Count);
            if (row.Reference.LossesApplied != expectedLosses || row.Neural.LossesApplied != expectedLosses)
            {
                realized = false;
                issues.Add(new(name, "loss-exercise-not-applied"));
            }
            foreach (var goal in row.Episode.PhaseAt(row.Episode.MaximumTicks).Goals.Where(goal =>
                goal.Target > 0 && goal.Kind == EconomyHeadlessGoalKind.Upgrade))
            {
                string key = $"{goal.Kind}:{goal.Role}";
                double reference = row.Reference.FinalGoalProgress.GetValueOrDefault(key);
                double neural = row.Neural.FinalGoalProgress.GetValueOrDefault(key);
                if (reference == 0)
                {
                    realized = false;
                    issues.Add(new(name, "reference-technology-unfulfilled"));
                }
                if (neural < reference)
                {
                    cases = false;
                    issues.Add(new(name, "technology-regression"));
                }
            }
            foreach (var goal in row.Episode.PhaseAt(row.Episode.MaximumTicks).Goals.Where(goal => goal.Target > 0))
            {
                double reference = row.Reference.FinalGoalProgress.GetValueOrDefault($"{goal.Kind}:{goal.Role}");
                if (goal.Kind == EconomyHeadlessGoalKind.Buildings && goal.Target > 1 && reference < 1)
                {
                    realized = false;
                    issues.Add(new(name, "reference-capacity-unfulfilled"));
                }
                if (goal.Kind == EconomyHeadlessGoalKind.Units && goal.Role is "InfantryType2" or "VehicleType1" && reference == 0)
                {
                    realized = false;
                    issues.Add(new(name, "reference-composition-unfulfilled"));
                }
            }
            if (row.Episode.Disruptions.Any(loss => loss.Role == "PowerStation"))
            {
                int lossTick = row.Episode.Disruptions.Last(loss => loss.Role == "PowerStation").Tick;
                bool referenceRestored = Restored(row.Reference, lossTick);
                bool neuralRestored = Restored(row.Neural, lossTick);
                if (!referenceRestored)
                {
                    realized = false;
                    issues.Add(new(name, "reference-income-not-restored"));
                }
                if (!neuralRestored)
                {
                    recovery = false;
                    issues.Add(new(name, "income-not-restored"));
                }
            }
            if (Difference(row) < -settings.MaximumCaseRegression)
            {
                cases = false;
                issues.Add(new(name, "case-regression"));
            }
            if (row.Neural.DeadlineSatisfaction < row.Reference.DeadlineSatisfaction - settings.MaximumCaseRegression)
            {
                cases = false;
                issues.Add(new(name, "deadline-regression"));
            }
            if (row.Reference.FinalGoalProgress.Any(goal =>
                row.Neural.FinalGoalProgress.GetValueOrDefault(goal.Key) < goal.Value - settings.MaximumCaseRegression))
            {
                cases = false;
                issues.Add(new(name, "goal-regression"));
            }
        }
        var groups = final.GroupBy(row => (row.Episode.Faction, row.Episode.Category)).Select(group => new StrategyGroupResult(
            group.Key.Faction, group.Key.Category, group.Count(), group.Average(row => row.Reference.Evaluation.Fitness),
            group.Average(row => row.Neural.Evaluation.Fitness), group.Average(Difference))).ToArray();
        bool grouped = groups.All(group => group.Difference >= -settings.MaximumGroupRegression);
        foreach (var group in groups.Where(group => group.Difference < -settings.MaximumGroupRegression))
        {
            issues.Add(new($"{group.Faction}/{group.Category}", "group-regression"));
        }
        double difference = final.Average(Difference);
        bool improvement = difference > settings.MinimumMeanImprovement;
        if (!improvement)
        {
            issues.Add(new("final-test", "insufficient-mean-improvement"));
        }
        return new(difference, execution, income, coverage, strategyCoverage, realized, recovery, cases, grouped,
            improvement && execution && income && coverage && strategyCoverage && realized && recovery && cases && grouped,
            groups, issues.AsReadOnly());
    }

    /// <summary>Requires an operational replacement and new authoritative income after the station loss.</summary>
    private static bool Restored(EconomyHeadlessEvaluation result, int lossTick)
    {
        var restored = result.Timeline.FirstOrDefault(sample => sample.Tick >= lossTick &&
            sample.GoalProgress.GetValueOrDefault("Buildings:PowerStation") >= 1);
        return restored is not null && result.FinalGoalProgress.GetValueOrDefault("Buildings:PowerStation") >= 1 &&
            result.Evaluation.Income > restored.EarnedResources;
    }

    /// <summary>Computes one paired difference, preserving the common external task.</summary>
    private static double Difference(StrategyComparison row) => row.Neural.Evaluation.Fitness - row.Reference.Evaluation.Fitness;
}

/// <summary>Economic screening evidence; competitive promotion requires additional active-opponent assessment.</summary>
internal sealed record StrategyAcceptanceResult(double FinalTestDifference, bool ExecutionPassed, bool IncomePassed,
    bool ScenarioCoveragePassed, bool StrategyCoveragePassed, bool ExercisesRealized, bool RecoveryPassed,
    bool CaseRegressionsPassed, bool GroupRegressionsPassed, bool ReadyForExtendedValidation,
    IReadOnlyList<StrategyGroupResult> Groups, IReadOnlyList<StrategyQualityIssue> Issues);

/// <summary>Preserves performance separately for each faction and exercise category.</summary>
internal sealed record StrategyGroupResult(GameSpriteFaction Faction, string Category, int Cases, double Reference, double Neural, double Difference);

/// <summary>Explains the concrete missing evidence or failing outcome that prevents screening approval.</summary>
internal sealed record StrategyQualityIssue(string Case, string Reason);
