using GameAi.EconomyModel.Game;

namespace GameAi.EconomyModel.TrainingApp;

/// <summary>Applies the registered NN1 execution, delivery and per-task regression checks.</summary>
internal static class HeadlessRecoveryAcceptance
{
    /// <summary>Preserves every failed requirement; scores cannot hide missed losses or absent recovery.</summary>
    internal static IReadOnlyList<string> Issues(IReadOnlyList<EconomyHeadlessEpisode> episodes,
        IReadOnlyList<EconomyHeadlessEvaluation> reference, IReadOnlyList<EconomyHeadlessEvaluation> neural)
    {
        var issues = new List<string>();
        foreach (var faction in episodes.Select(episode => episode.Faction).Distinct())
        {
            var indices = Enumerable.Range(0, episodes.Count).Where(index => episodes[index].Faction == faction).ToArray();
            if (indices.Select(index => episodes[index].Category).Distinct().Count() < EconomyHeadlessRecoveryCurriculum.CaseCount)
            {
                issues.Add($"{faction}: the twelve NN1 categories are not covered.");
            }
            if (indices.Average(index => neural[index].Evaluation.Fitness - reference[index].Evaluation.Fitness) < -0.02)
            {
                issues.Add($"{faction}: mean regression exceeds 0.02.");
            }
        }
        if (episodes.Select(episode => episode.Faction).Distinct().Count() != 3)
        {
            issues.Add("All three factions are required.");
        }
        for (int index = 0; index < episodes.Count; index++)
        {
            issues.AddRange(CaseIssues(episodes[index], reference[index], neural[index]));
        }
        foreach (var category in episodes.Select(episode => episode.Category).Distinct())
        {
            var indices = Enumerable.Range(0, episodes.Count).Where(index => episodes[index].Category == category).ToArray();
            if (indices.Average(index => neural[index].Evaluation.Fitness - reference[index].Evaluation.Fitness) < -0.02)
            {
                issues.Add($"{category}: category mean regression exceeds 0.02.");
            }
        }
        return issues.AsReadOnly();
    }

    /// <summary>Checks one case; partition coverage and aggregate regression checks remain in Issues.</summary>
    internal static IReadOnlyList<string> CaseIssues(EconomyHeadlessEpisode episode,
        EconomyHeadlessEvaluation teacher, EconomyHeadlessEvaluation actor)
    {
        var issues = new List<string>();
        foreach (var (name, result) in new[] { ("reference", teacher), ("neural", actor) })
        {
            if (result.AiFailures != 0 || result.Evaluation.Rejections != 0)
            {
                issues.Add($"{episode.Name}/{name}: execution failed; inspect ExecutionIssues.");
            }
            if (result.FirstIncomeTick is null)
            {
                issues.Add($"{episode.Name}/{name}: no first delivery.");
            }
            if (result.LossResults.Count != episode.Disruptions.Count || result.LossResults.Any(loss =>
                loss.DestroyedIds.Count != loss.Disruption.Count || loss.ReplacementTick is null ||
                loss.IncomeAfterReplacement <= 0 ||
                loss.Disruption.Role is "InfantryFactory" or "ResearchBuilding" && loss.NewUnitsAfterReplacement == 0))
            {
                issues.Add($"{episode.Name}/{name}: actual loss, operational replacement or useful post-replacement effects are missing.");
            }
            if (episode.InitialPrimaryOil is not null && (result.Depletion.DepletionTick is null ||
                result.Depletion.RestorationTick is null || result.Depletion.IncomeAfterRestoration <= 0 ||
                result.Depletion.FreshOilDelivered <= 0))
            {
                issues.Add($"{episode.Name}/{name}: guaranteed depletion/restoration/delivery was not demonstrated.");
            }
            if (episode.Category is "mixed-technology" or "research-recovery" && result.FinalGoalProgress.Values.Any(progress => progress < 1))
            {
                issues.Add($"{episode.Name}/{name}: requested technology/composition is incomplete.");
            }
        }
        if (actor.Evaluation.Fitness - teacher.Evaluation.Fitness < -0.05 ||
            actor.DeadlineSatisfaction < teacher.DeadlineSatisfaction - 0.05 ||
            teacher.FinalGoalProgress.Any(goal => actor.FinalGoalProgress.GetValueOrDefault(goal.Key) < goal.Value - 0.05))
        {
            issues.Add($"{episode.Name}: case, deadline or per-goal regression exceeds 0.05.");
        }
        if (teacher.FirstIncomeTick is int first && (actor.FirstIncomeTick is null || actor.FirstIncomeTick > first + 1200))
        {
            issues.Add($"{episode.Name}: first delivery delayed by more than 1200 ticks.");
        }
        return issues.AsReadOnly();
    }
}
