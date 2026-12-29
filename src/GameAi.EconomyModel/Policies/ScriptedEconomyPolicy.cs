namespace GameAi.EconomyModel;

/// <summary>One scripted command and its earliest decision tick.</summary>
public sealed record EconomyScriptStep(int EarliestTick, EconomyAction Action);

/// <summary>Submits an explicit, reproducible schedule used for fidelity tests.</summary>
public sealed class ScriptedEconomyPolicy(IEnumerable<EconomyScriptStep> steps) : IEconomyPolicy
{
    private readonly Queue<EconomyScriptStep> _steps = new(steps.OrderBy(s => s.EarliestTick));

    /// <inheritdoc/>
    public IEnumerable<EconomyAction> Decide(EconomyObservation state, EconomyDefinitions definitions, EconomyScenario scenario)
    {
        while (_steps.TryPeek(out var step) && step.EarliestTick <= state.Tick)
        {
            _steps.Dequeue();
            yield return step.Action;
        }
    }
}
