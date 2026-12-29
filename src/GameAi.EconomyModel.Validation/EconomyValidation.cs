namespace GameAi.EconomyModel.Validation;

/// <summary>Validates a script in a scenario without depending on a user interface or command-line host.</summary>
public static class EconomyValidation
{
    /// <summary>Runs a script in the scenario and compares the result with the normal game simulation.</summary>
    /// <param name="definitions">The captured game economy definitions.</param>
    /// <param name="scenario">The initial state and time limit.</param>
    /// <param name="script">The timed commands to execute; an empty script validates a run without actions.</param>
    /// <param name="cancellationToken">Cancels the model run or replay.</param>
    /// <returns>The model result and the detailed replay comparison.</returns>
    public static EconomyValidationResult Validate(EconomyDefinitions definitions, EconomyScenario scenario,
        IReadOnlyList<EconomyScriptStep> script, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var model = new EconomySimulation(definitions, scenario, new ScriptedEconomyPolicy(script)).Run(cancellationToken);
        return new(model, GameEconomyReplay.Validate(definitions, scenario, model, cancellationToken));
    }
}
