using GameAi.BuildOrder;

namespace GameAi.EconomyModel;

/// <summary>
/// Settings of the build-order search, a (μ+λ) evolution with tournament selection, one-point crossover,
/// adaptive mutation and soft restarts. The tokens define the search space; prerequisites need not be
/// listed, because normalization inserts them.
/// </summary>
public sealed record BuildOrderSearchSettings
{
    /// <summary>Seed of the random sequence; equal seeds give equal searches.</summary>
    public int Seed { get; init; } = 1;

    /// <summary>Number of generations.</summary>
    public int Generations { get; init; } = 200;

    /// <summary>Number of candidates that survive each generation (μ).</summary>
    public int Parents { get; init; } = 10;

    /// <summary>Number of children created per generation (λ).</summary>
    public int Children { get; init; } = 40;

    /// <summary>Number of candidates drawn for a parent tournament; the best of them becomes a parent, and one draws uniformly.</summary>
    public int TournamentSize { get; init; } = 2;

    /// <summary>Probability with which a child starts as the crossover of two parents instead of a copy of one.</summary>
    public double CrossoverRate { get; init; } = 0.3;

    /// <summary>
    /// Maximum number of steps, without <c>Wait</c> and parameter entries, in a normalized candidate;
    /// longer candidates are cut at the end.
    /// </summary>
    public int MaximumSteps { get; init; } = 40;

    /// <summary>Amount by which mutations change a credit; zero disables credit mutations.</summary>
    public int CreditStep { get; init; } = 500;

    /// <summary>Generations without improvement after which the search stops, or null to run every generation.</summary>
    public int? Stagnation
    {
        get; init;
    }

    /// <summary>
    /// Generations without improvement after which the weaker half of the population is replaced by strongly
    /// mutated copies of the better half, or null to never restart; improvements and restarts reset the count.
    /// </summary>
    public int? RestartAfter { get; init; } = 15;

    /// <summary>Step tokens that mutations insert, such as <c>Tanker</c> or <c>Upgrade:VehicleFactory</c>; units among them may also be sustained.</summary>
    public string[] Tokens { get; init; } = [];

    /// <summary>Checks the settings and resolves the tokens; every token must be buildable from the initial state.</summary>
    public IReadOnlyList<BuildStep> Resolve(BuildOrderCatalog catalog, BuildOrderInitialState initial)
    {
        if (Generations < 0 || Parents < 1 || Children < 1 || TournamentSize < 1 || !(CrossoverRate is >= 0 and <= 1) ||
            MaximumSteps < 1 || CreditStep < 0 || Stagnation < 1 || RestartAfter < 1)
        {
            throw new ArgumentException("Invalid generation, population, selection, crossover, step, credit, stagnation or restart setting.");
        }

        if (Tokens.Length == 0)
        {
            throw new ArgumentException("A build-order search needs at least one token.");
        }

        var steps = new List<BuildStep>();
        foreach (string token in Tokens)
        {
            BuildStep step;
            try
            {
                step = BuildOrderFormat.ParseToken(token, catalog);
            }
            catch (InvalidDataException error) { throw new ArgumentException(error.Message, error); }
            if (!step.IsStep)
            {
                throw new ArgumentException($"Only steps can be search tokens: {token}.");
            }

            if (BuildOrderValidator.Validate(new([step], [], 0, 1), catalog, initial).Diagnostics.Any(d => d.Kind == BuildOrderDiagnosticKind.Unreachable))
            {
                throw new ArgumentException($"The search token {token} can never be built.");
            }

            steps.Add(step);
        }
        return steps;
    }
}
