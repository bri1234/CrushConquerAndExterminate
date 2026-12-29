using GameCoreLib.SpriteFiles;

namespace GameAi.EconomyModel.OptimizationApp.Gui;

/// <summary>
/// Owns the selected objective, faction, scenario and start strategy files, and independent search settings.
/// </summary>
internal sealed class SearchGuiSettings
{
    /// <summary>Stores the path of the objective file.</summary>
    public string ObjectiveFile = Path.Combine(AppContext.BaseDirectory, "Configuration", "economy-objective.json");
    /// <summary>Stores the required standalone scenario path; the default is the Mechanoids example scenario.</summary>
    public string ScenarioFile = Path.Combine(AppContext.BaseDirectory, "Configuration", "economy-scenario-variant1.json");
    /// <summary>Stores the faction whose definitions the search uses; the scenarios must use its definition identifiers.</summary>
    public GameSpriteFaction Faction = GameSpriteFaction.Mechanoids;
    /// <summary>Stores an optional second standalone scenario path; empty means a single-scenario search.</summary>
    public string SecondScenarioFile = "";
    /// <summary>Stores the paths of the start strategy files; an empty list starts from an empty build order.</summary>
    public List<string> StrategyFiles = [];
    /// <summary>Stores the seed of the random sequence.</summary>
    public int Seed;
    /// <summary>Stores the number of generations.</summary>
    public int Generations;
    /// <summary>Stores the number of surviving candidates (μ).</summary>
    public int Parents;
    /// <summary>Stores the number of children per generation (λ).</summary>
    public int Children;
    /// <summary>Stores the number of candidates drawn for a parent tournament.</summary>
    public int TournamentSize;
    /// <summary>Stores the probability of creating a child by crossover.</summary>
    public double CrossoverRate;
    /// <summary>Stores the maximum number of steps of a candidate.</summary>
    public int MaximumSteps;
    /// <summary>Stores the amount by which mutations change a credit.</summary>
    public int CreditStep;
    /// <summary>Stores whether the search stops after generations without improvement.</summary>
    public bool UseStagnation;
    /// <summary>Stores the number of generations without improvement that stops the search.</summary>
    public int Stagnation;
    /// <summary>Stores whether the weaker half of the population is replaced after generations without improvement.</summary>
    public bool UseRestart;
    /// <summary>Stores the number of generations without improvement that triggers a soft restart.</summary>
    public int RestartAfter;
    /// <summary>Stores the selected search tokens.</summary>
    public HashSet<string> Tokens = [];

    /// <summary>Gets the loaded objective, or null before loading.</summary>
    public EconomyObjective? Objective
    {
        get; private set;
    }

    /// <summary>Creates a form with usable search defaults independent of any objective file.</summary>
    public SearchGuiSettings() => SetSearch(new BuildOrderSearchSettings
    {
        Generations = 100,
        MaximumSteps = 30,
        Stagnation = 30,
        Tokens = ["PowerStation", "VehicleFactory", "InfantryFactory", "OilExtractor", "Tanker",
            "ResearchBuilding", "Upgrade:VehicleFactory", "InfantryType1"],
    });

    /// <summary>Snapshots the selected scenario paths, omitting an unused second slot.</summary>
    public string[] ScenarioFiles() => string.IsNullOrWhiteSpace(SecondScenarioFile)
        ? [ScenarioFile] : [ScenarioFile, SecondScenarioFile];

    /// <summary>Loads an objective without changing search settings or scenario selections.</summary>
    public void Load(string path)
    {
        Objective = EconomyConfigurationFormat.ReadObjective(File.ReadAllText(path));
        ObjectiveFile = Path.GetFullPath(path);
    }

    /// <summary>Saves every editable Optimization tab value to a JSON file.</summary>
    public void SaveSettings(string path) => OptimizationSettingsFormat.Write(this, path);

    /// <summary>Loads settings and their objective before replacing any current form values.</summary>
    public void LoadSettings(string path)
    {
        OptimizationSettingsData data = OptimizationSettingsFormat.Read(path);
        EconomyObjective objective = EconomyConfigurationFormat.ReadObjective(File.ReadAllText(data.ObjectiveFile));

        ObjectiveFile = data.ObjectiveFile;
        Objective = objective;
        Faction = Enum.Parse<GameSpriteFaction>(data.Faction);
        ScenarioFile = data.ScenarioFile;
        SecondScenarioFile = data.SecondScenarioFile;
        StrategyFiles = [.. data.StrategyFiles];
        Seed = data.Seed;
        Generations = data.Generations;
        Parents = data.Parents;
        Children = data.Children;
        TournamentSize = data.TournamentSize;
        CrossoverRate = data.CrossoverRate;
        MaximumSteps = data.MaximumSteps;
        CreditStep = data.CreditStep;
        UseStagnation = data.UseStagnation;
        Stagnation = data.Stagnation;
        UseRestart = data.UseRestart;
        RestartAfter = data.RestartAfter;
        Tokens = [.. data.Tokens];
    }

    /// <summary>Combines the loaded objective with the current form parameters for one runtime search.</summary>
    public EconomySearchConfiguration Create()
    {
        var objective = Objective ?? throw new InvalidOperationException("Load an objective first.");
        return new()
        {
            Scenarios = [],
            Objective = objective,
            Search = CreateSearch()
        };
    }

    /// <summary>Snapshots the current search parameters and selected tokens.</summary>
    public BuildOrderSearchSettings CreateSearch() => new()
    {
        Seed = Seed,
        Generations = Generations,
        Parents = Parents,
        Children = Children,
        TournamentSize = TournamentSize,
        CrossoverRate = CrossoverRate,
        MaximumSteps = MaximumSteps,
        CreditStep = CreditStep,
        Stagnation = UseStagnation ? Stagnation : null,
        RestartAfter = UseRestart ? RestartAfter : null,
        Tokens = SelectedTokens(),
    };

    /// <summary>Copies search settings into the form fields.</summary>
    private void SetSearch(BuildOrderSearchSettings search)
    {
        Seed = search.Seed;
        Generations = search.Generations;
        Parents = search.Parents;
        Children = search.Children;
        TournamentSize = search.TournamentSize;
        CrossoverRate = search.CrossoverRate;
        MaximumSteps = search.MaximumSteps;
        CreditStep = search.CreditStep;
        UseStagnation = search.Stagnation is not null;
        Stagnation = search.Stagnation ?? 30;
        UseRestart = search.RestartAfter is not null;
        RestartAfter = search.RestartAfter ?? 15;
        Tokens = [.. search.Tokens];
    }

    /// <summary>Gets the selected tokens that the faction offers, in the order of its token list.</summary>
    public string[] SelectedTokens() => SearchTokenCatalog.For(Faction).Where(Tokens.Contains).ToArray();
}
