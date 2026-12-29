using GameAi.EconomyModel.Game;

namespace GameAi.EconomyModel.TrainingApp;

/// <summary>Reports paired final-test checks without promoting weights or selecting on test outcomes.</summary>
internal static class HeadlessTrainingAcceptance
{
    /// <summary>Checks execution, income bootstrap, curriculum coverage and regressions before a multi-seed quality study.</summary>
    public static object Assess(IReadOnlyList<EconomyHeadlessEpisode> episodes,
        IReadOnlyList<EconomyHeadlessEvaluation> reference, IReadOnlyList<EconomyHeadlessEvaluation> neural,
        IReadOnlyList<EconomyHeadlessEvaluation>? baseline)
    {
        bool execution = neural.All(result => result.AiFailures == 0 && result.Evaluation.Rejections == 0);
        bool income = Enumerable.Range(0, neural.Count).All(index =>
            reference[index].FirstIncomeTick is null || neural[index].FirstIncomeTick is not null);
        bool coverage = episodes.Select(episode => episode.Category).Distinct().Count() >= 7 &&
            episodes.Select(episode => episode.Faction).Distinct().Count() == 3;
        double difference = neural.Average(result => result.Evaluation.Fitness) - reference.Average(result => result.Evaluation.Fitness);
        double? baselineDifference = baseline is null ? null : neural.Average(result => result.Evaluation.Fitness) -
            baseline.Average(result => result.Evaluation.Fitness);
        bool factions = episodes.Select(episode => episode.Faction).Distinct().All(faction =>
        {
            var indices = Enumerable.Range(0, episodes.Count).Where(index => episodes[index].Faction == faction).ToArray();
            return indices.Average(index => neural[index].Evaluation.Fitness - reference[index].Evaluation.Fitness) >= -0.02;
        });
        var recoveryIssues = HeadlessRecoveryAcceptance.Issues(episodes, reference, neural);
        return new
        {
            ReadyForExtendedValidation = execution && income && coverage && factions && difference > 0 && baselineDifference > 0,
            NoExecutionFailures = execution, EstablishedIncomeWhereReferenceDid = income, CompleteCurriculumCoverage = coverage,
            NoMaterialFactionRegression = factions, PairedReferenceDifference = difference, PairedBaselineDifference = baselineDifference,
            RecoveryIssues = recoveryIssues,
            CurrentRuntimeScreenPassed = recoveryIssues.Count == 0 && difference > 0.005,
            BaselineComparisonAvailable = baseline is not null,
            NN1ChecksPassed = recoveryIssues.Count == 0 && difference > 0.005 && baselineDifference > 0,
            Notes = "Preliminary single-run checks. Require multiple training seeds, useful-versus-saturated tanker cases and timeline review before deployment. Test results never select checkpoints.",
        };
    }
}
