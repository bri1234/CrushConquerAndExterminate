namespace GameAi.BuildOrder;

/// <summary>A resolved build order: steps, continuous production and initial parameters.</summary>
public sealed class BuildOrderStrategy
{
    /// <summary>Ordered entries; the list order is the start order.</summary>
    public IReadOnlyList<BuildStep> Steps
    {
        get;
    }

    /// <summary>Unit definitions produced continuously once every step is started.</summary>
    public IReadOnlyList<int> Sustain
    {
        get;
    }

    /// <summary>Initial amount by which running orders may exceed the available resources.</summary>
    public int Credit
    {
        get;
    }

    /// <summary>Initial maximum number of orders running at the same time at one producer.</summary>
    public int MaxOrdersPerProducer
    {
        get;
    }

    /// <summary>Copies the entries and checks the parameter ranges and building counts.</summary>
    public BuildOrderStrategy(IEnumerable<BuildStep> steps, IEnumerable<int> sustain, int credit, int maxOrdersPerProducer)
    {
        Steps = Array.AsReadOnly(steps.ToArray());
        Sustain = Array.AsReadOnly(sustain.ToArray());
        if (maxOrdersPerProducer < 1 || Steps.Any(s => s.Kind == BuildStepKind.Limit && s.Value < 1))
        {
            throw new ArgumentException("Producer limits must be at least one.");
        }

        if (Steps.Any(s => s.Kind == BuildStepKind.Upgrade ? s.Buildings < 1 : s.Buildings != 1))
        {
            throw new ArgumentException("Upgrades need at least one building, and other entries exactly one.");
        }

        Credit = credit;
        MaxOrdersPerProducer = maxOrdersPerProducer;
    }
}
