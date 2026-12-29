namespace GameAi.EconomyModel.OptimizationApp.Gui;

/// <summary>Stores the editable Optimization tab values in one JSON document.</summary>
internal sealed record OptimizationSettingsData
{
    /// <summary>Gets the format identifier.</summary>
    public required string Schema
    {
        get; init;
    }
    /// <summary>Gets the objective file path.</summary>
    public required string ObjectiveFile
    {
        get; init;
    }
    /// <summary>Gets the selected faction.</summary>
    public required string Faction
    {
        get; init;
    }
    /// <summary>Gets the first scenario file path.</summary>
    public required string ScenarioFile
    {
        get; init;
    }
    /// <summary>Gets the optional second scenario file path.</summary>
    public required string SecondScenarioFile
    {
        get; init;
    }
    /// <summary>Gets the starting build order file paths.</summary>
    public required string[] StrategyFiles
    {
        get; init;
    }
    /// <summary>Gets the random seed.</summary>
    public required int Seed
    {
        get; init;
    }
    /// <summary>Gets the generation limit.</summary>
    public required int Generations
    {
        get; init;
    }
    /// <summary>Gets the surviving candidate count.</summary>
    public required int Parents
    {
        get; init;
    }
    /// <summary>Gets the child candidate count.</summary>
    public required int Children
    {
        get; init;
    }
    /// <summary>Gets the parent tournament size.</summary>
    public required int TournamentSize
    {
        get; init;
    }
    /// <summary>Gets the crossover probability.</summary>
    public required double CrossoverRate
    {
        get; init;
    }
    /// <summary>Gets the build order step limit.</summary>
    public required int MaximumSteps
    {
        get; init;
    }
    /// <summary>Gets the mutation credit step.</summary>
    public required int CreditStep
    {
        get; init;
    }
    /// <summary>Gets whether the search stops on stagnation.</summary>
    public required bool UseStagnation
    {
        get; init;
    }
    /// <summary>Gets the stopping stagnation threshold.</summary>
    public required int Stagnation
    {
        get; init;
    }
    /// <summary>Gets whether the search performs soft restarts.</summary>
    public required bool UseRestart
    {
        get; init;
    }
    /// <summary>Gets the soft restart threshold.</summary>
    public required int RestartAfter
    {
        get; init;
    }
    /// <summary>Gets the selected search tokens.</summary>
    public required string[] Tokens
    {
        get; init;
    }
}
