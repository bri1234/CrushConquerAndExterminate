namespace GameAi.EconomyModel;

/// <summary>Operational structure present at the beginning of a scenario; extractors name their one-based source.</summary>
public sealed record InitialBuilding(int DefinitionId, int Level = 0, int Source = 0);

/// <summary>Initial state and simulation conditions, independent of objectives and optimization.</summary>
public sealed record EconomyScenario
{
    public string Name { get; init; } = "camp";
    public int InitialResources { get; init; } = 6000;
    public int MaximumTicks { get; init; } = 24000;
    public int DecisionIntervalTicks { get; init; } = 10;
    public int BuildingSpeed { get; init; } = 1;
    public int MaximumTechnologyLevel { get; init; } = 5;
    public InitialBuilding[] Buildings { get; init; } = [new(72)];
    public Dictionary<int, int> Units { get; init; } = [];
    public EconomyOilSource[] Sources { get; init; } = [new()];

    /// <summary>Checks all external inputs before creating mutable run state.</summary>
    public void Validate(EconomyDefinitions definitions)
    {
        if (string.IsNullOrWhiteSpace(Name) || InitialResources < 0 || MaximumTicks <= 0 ||
            DecisionIntervalTicks <= 0 || BuildingSpeed <= 0 || MaximumTechnologyLevel < 0 ||
            MaximumTechnologyLevel >= definitions.Upgrades.Count)
        {
            throw new ArgumentException("Invalid scenario settings.");
        }

        if (Sources.Any(s => s.Oil < 0 || s.Oil > int.MaxValue || s.TravelTicks < 1))
        {
            throw new ArgumentException("Invalid oil source stock or travel time.");
        }

        foreach (var b in Buildings)
        {
            if (!definitions.Products.TryGetValue(b.DefinitionId, out var p) || !p.IsBuilding ||
                b.Level < 0 || b.Level > MaximumTechnologyLevel || p.IsExtractor != (b.Source != 0) || b.Source < 0 || b.Source > Sources.Length)
            {
                throw new ArgumentException($"Scenario {Name}: initial building {b.DefinitionId} is not a building of these definitions or has an invalid level or source.");
            }
        }

        if (Buildings.Where(b => b.Source != 0).GroupBy(b => b.Source).Any(g => g.Count() > 1))
        {
            throw new ArgumentException("A source can hold only one extractor.");
        }

        foreach (var u in Units)
        {
            if (!definitions.Products.TryGetValue(u.Key, out var p) || p.IsBuilding || u.Value < 0)
            {
                throw new ArgumentException($"Scenario {Name}: initial unit {u.Key} is not a unit of these definitions or has a negative count.");
            }
        }
    }
}
