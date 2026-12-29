namespace GameAi.EconomyModel;

/// <summary>A caller-owned episode specification; training and evaluation must receive disjoint collections.</summary>
public sealed record EconomyLearningEpisode(string Name, EconomyDefinitions Definitions, EconomyScenario Scenario,
    EconomyDemand Demand, EconomyConstraints Constraints);

/// <summary>Comparable measurements from one complete episode, without retaining its large history.</summary>
public sealed record EconomyPolicyEvaluation(string Episode, double Fitness, double Fulfillment,
    double MeanFulfillment, long Income, long Resources, int Actions, int Rejections);

/// <summary>Executes policies with identical admission, decision interval and evaluation semantics.</summary>
public static class EconomyPolicyEvaluator
{
    /// <summary>Scores final fulfillment, fulfillment over time and capped income; policies never see this objective.</summary>
    public static EconomyPolicyEvaluation Evaluate(EconomyLearningEpisode episode, IEconomyDecisionPolicy policy,
        CancellationToken cancellationToken = default)
    {
        var environment = new EconomyTrainingEnvironment(episode.Definitions, maximumActions: 1);
        var step = environment.Reset(episode.Scenario, episode.Demand, episode.Constraints);
        double integral = 0;
        int actions = 0, rejected = 0;
        while (!step.IsTruncated)
        {
            int tick = step.Context.Observation.Tick;
            double fulfillment = step.Fulfillment;
            var decision = policy.Decide(step.Context);
            actions += decision.Actions.Count;
            step = environment.Step(decision, cancellationToken);
            rejected += step.Context.Feedback.Count(feedback => feedback.Status != EconomyActionStatus.Accepted);
            integral += fulfillment * (step.Context.Observation.Tick - tick);
        }

        double mean = integral / episode.Scenario.MaximumTicks;
        double income = Math.Min(1, (double)step.Result!.TotalIncome / Math.Max(1, episode.Scenario.InitialResources));
        double fitness = 0.6 * step.Fulfillment + 0.35 * mean + 0.05 * income;
        return new(episode.Name, fitness, step.Fulfillment, mean, step.Result.TotalIncome, step.Result.Resources, actions, rejected);
    }
}
