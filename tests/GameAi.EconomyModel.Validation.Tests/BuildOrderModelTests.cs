using GameAi.EconomyModel.Game;
using System.Text.Json;
using GameAi.BuildOrder;
using GameAi.EconomyModel;
using GameAi.EconomyModel.Validation;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Runs build orders with the Remnants catalog in the economy model and replays them in the game.</summary>
public sealed class BuildOrderModelTests
{
    private static readonly EconomyDefinitions Definitions = GameEconomyDefinitions.Capture();

    /// <summary>
    /// In the full economy simulation, one power station reaches level 2 before an upgrade of two stations
    /// raises the other initial station to level 1.
    /// </summary>
    [Fact]
    public void UpgradesReachLevelsOnSeveralPowerStations()
    {
        int headquarters = Definitions.Roles[BuildOrderRoles.Headquarters];
        int station = Definitions.Roles[BuildOrderRoles.PowerStation];
        int research = Definitions.Roles[BuildOrderRoles.ResearchBuilding];
        var scenario = new EconomyScenario
        {
            Buildings = [new(headquarters), new(station), new(station), new(research)],
        };
        var catalog = BuildOrderEconomyPolicy.Catalog(Definitions, scenario.MaximumTechnologyLevel);
        const string json = """
            { "Schema": "build-order-2", "Steps": [
              { "Upgrade": "PowerStation", "ToLevel": 2 },
              { "Upgrade": "PowerStation", "ToLevel": 1, "Buildings": 2 }
            ] }
            """;
        var policy = new BuildOrderEconomyPolicy(BuildOrderFormat.Read(json, catalog));
        var result = new EconomySimulation(Definitions, scenario, policy).Run();
        Assert.Equal([2, 2, 3], result.Commands.Where(c => c.Action.Kind == EconomyActionKind.Upgrade)
            .Select(c => c.Action.TargetId));
        Assert.Equal(2, result.Buildings.Single(b => b.Id == 2).Level);
        Assert.Equal(1, result.Buildings.Single(b => b.Id == 3).Level);
    }

    /// <summary>Each faction resolves its own repair building for construction and upgrade tokens.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants, 96)]
    [InlineData(GameSpriteFaction.Ashborn, 97)]
    [InlineData(GameSpriteFaction.Mechanoids, 98)]
    public void RepairBuildingRoleResolvesForEveryFaction(GameSpriteFaction faction, int definitionId)
    {
        var definitions = GameEconomyDefinitions.Capture(faction);
        var catalog = BuildOrderEconomyPolicy.Catalog(definitions, 5);

        Assert.Equal(definitionId, catalog.Roles[BuildOrderRoles.RepairBuilding]);
        Assert.True(catalog.Products[definitionId].Upgradeable);
        Assert.Equal(new BuildStep(BuildStepKind.Building, definitionId), BuildOrderFormat.ParseToken("RepairBuilding", catalog));
        Assert.Equal(new BuildStep(BuildStepKind.Upgrade, definitionId), BuildOrderFormat.ParseToken("Upgrade:RepairBuilding", catalog));
        Assert.Equal("RepairBuilding", BuildOrderFormat.WriteToken(new(BuildStepKind.Building, definitionId), catalog));
        Assert.Equal("Upgrade:RepairBuilding", BuildOrderFormat.WriteToken(new(BuildStepKind.Upgrade, definitionId), catalog));
    }

    /// <summary>Passive-income and tower roles resolve to the corresponding products of each faction.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants, 90, 93, 103, 106, 109, 112)]
    [InlineData(GameSpriteFaction.Ashborn, 91, 94, 104, 107, 110, 113)]
    [InlineData(GameSpriteFaction.Mechanoids, 92, 95, 105, 108, 111, 114)]
    public void IncomeAndTowerRolesResolveForEveryFaction(GameSpriteFaction faction, int highYield, int lowYield,
        int tower1, int tower2, int tower3, int tower4)
    {
        var definitions = GameEconomyDefinitions.Capture(faction);
        var catalog = BuildOrderEconomyPolicy.Catalog(definitions, 5);
        var expected = new Dictionary<string, int>
        {
            [BuildOrderRoles.HighYieldBuilding] = highYield,
            [BuildOrderRoles.LowYieldBuilding] = lowYield,
            [BuildOrderRoles.TowerLevel1] = tower1,
            [BuildOrderRoles.TowerLevel2] = tower2,
            [BuildOrderRoles.TowerLevel3] = tower3,
            [BuildOrderRoles.TowerLevel4] = tower4,
        };

        foreach (var (role, id) in expected)
        {
            Assert.Equal(id, catalog.Roles[role]);
            Assert.Equal(new BuildStep(BuildStepKind.Building, id), BuildOrderFormat.ParseToken(role, catalog));
            Assert.Equal(role, BuildOrderFormat.WriteToken(new(BuildStepKind.Building, id), catalog));
        }

        Assert.True(definitions.Products[highYield].PassiveIncome!.Amount > definitions.Products[lowYield].PassiveIncome!.Amount);
        Assert.Equal([1, 2, 3, 4], new[] { tower1, tower2, tower3, tower4 }
            .Select(id => definitions.Products[id].RequiredLevel));
    }

    /// <summary>Shared unit roles name the corresponding infantry, vehicle, and aircraft in every faction.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants, 6, 21, 52, 124)]
    [InlineData(GameSpriteFaction.Ashborn, 7, 22, 59, 125)]
    [InlineData(GameSpriteFaction.Mechanoids, 8, 23, 66, 126)]
    public void UnitRolesResolveForEveryFaction(GameSpriteFaction faction, int firstInfantry, int technician,
        int secondVehicle, int firstAircraft)
    {
        var catalog = BuildOrderEconomyPolicy.Catalog(GameEconomyDefinitions.Capture(faction), 5);

        Assert.Equal(firstInfantry, catalog.Roles[BuildOrderRoles.InfantryType1]);
        Assert.Equal(technician, catalog.Roles[BuildOrderRoles.InfantryType6]);
        Assert.Equal(secondVehicle, catalog.Roles[BuildOrderRoles.VehicleType2]);
        Assert.Equal(firstAircraft, catalog.Roles[BuildOrderRoles.AircraftType1]);

        Assert.Equal(new BuildStep(BuildStepKind.Unit, technician), BuildOrderFormat.ParseToken("InfantryType6", catalog));
        Assert.Equal(new BuildStep(BuildStepKind.Unit, secondVehicle), BuildOrderFormat.ParseToken("VehicleType2", catalog));
        Assert.Equal("InfantryType6", BuildOrderFormat.WriteToken(new(BuildStepKind.Unit, technician), catalog));
        Assert.Equal("VehicleType2", BuildOrderFormat.WriteToken(new(BuildStepKind.Unit, secondVehicle), catalog));
        Assert.Equal("AircraftType1", BuildOrderFormat.WriteToken(new(BuildStepKind.Unit, firstAircraft), catalog));
    }

    /// <summary>A camp with extractor deployment, tankers and infantry reaches its target; missing producers are inserted.</summary>
    [Fact]
    public void BuildOrderBuildsCamp()
    {
        var scenario = new EconomyScenario();
        var (result, policy) = Run(scenario, ["PowerStation", "OilExtractor", "Tanker", "InfantryFactory", "6*4"], limit: 2);
        Assert.Equal(4, result.Units[6].Produced);
        Assert.Equal(["PowerStation", "VehicleFactory", "OilExtractor", "Tanker", "InfantryFactory", "InfantryType1*4"],
            Tokens(policy.Normalized!));
        Assert.All(policy.Progress, step => Assert.NotNull(step.StartTick));
        Assert.NotEqual(0, Assert.Single(result.Sources).ExtractorId);
        Assert.Contains(result.Commands, c => c.Action.Kind == EconomyActionKind.Deploy);
    }

    /// <summary>The producer limit and Wait decide whether the barracks starts together with the power station or after it.</summary>
    [Fact]
    public void LimitAndWaitControlStartTicks()
    {
        var scenario = new EconomyScenario { MaximumTicks = 4000 };
        var parallel = Run(scenario, ["PowerStation", "InfantryFactory"], limit: 2).Policy.Progress;
        var sequential = Run(scenario, ["PowerStation", "InfantryFactory"], limit: 1).Policy.Progress;
        var waiting = Run(scenario, ["PowerStation", "Wait", "InfantryFactory"], limit: 2).Policy.Progress;
        Assert.Equal(0, parallel[1].StartTick);
        Assert.True(sequential[1].StartTick >= sequential[0].CompletionTick);
        Assert.Equal(waiting[0].CompletionTick, waiting[1].StartTick);
    }

    /// <summary>Sustained units keep being produced after the list; without Sustain nothing more is produced.</summary>
    [Fact]
    public void SustainKeepsProducing()
    {
        var scenario = new EconomyScenario { MaximumTicks = 6000 };
        var sustained = Run(scenario, ["InfantryFactory"], sustain: ["6"]).Result;
        var idle = Run(scenario, ["InfantryFactory"]).Result;
        Assert.True(sustained.Units[6].Produced > 10);
        Assert.False(idle.Units.ContainsKey(6));
    }

    /// <summary>The accepted commands of a build order reproduce the same run as a timed script.</summary>
    [Fact]
    public void CommandsReproduceTheRun()
    {
        var scenario = new EconomyScenario();
        var built = Run(scenario, ["PowerStation", "OilExtractor", "Tanker*2", "InfantryFactory", "6*4"], limit: 2).Result;
        var scripted = new EconomySimulation(Definitions, scenario,
            new ScriptedEconomyPolicy(built.Commands.Select(c => new EconomyScriptStep(c.Tick, c.Action)))).Run();
        Assert.Equal(built.FinalTick, scripted.FinalTick);
        Assert.Equal(built.Resources, scripted.Resources);
        Assert.Equal(built.Completions, scripted.Completions);
    }

    /// <summary>A build order without deployments completes every step at the same tick in the game.</summary>
    [Fact]
    public void BuildOrderMatchesGameReplay()
    {
        var scenario = new EconomyScenario
        {
            Buildings = [new(72), new(87, Source: 1)],
        };
        var (result, _) = Run(scenario, ["PowerStation", "VehicleFactory", "Tanker*2", "InfantryFactory", "6*4", "ResearchBuilding",
            "Upgrade:VehicleFactory"], credit: 500, limit: 2);
        // The full run also completes the final upgrade after the prerequisite upgrade for tankers.
        Assert.Equal(2, result.Buildings.Single(b => b.DefinitionId == 78).Level);
        Assert.Equal(4, result.Units[6].Produced);
        var replay = GameEconomyReplay.Validate(Definitions, scenario, result);
        Assert.True(replay.Matches, JsonSerializer.Serialize(replay));
    }

    /// <summary>
    /// Skipping decisions without a change gives the identical run, including step times and history, with
    /// far fewer policy calls than deciding at every interval.
    /// </summary>
    [Fact]
    public void DecisionsOnChangesOnlyKeepTheRun()
    {
        var scenario = new EconomyScenario
        {
            MaximumTicks = 24000,
            Buildings = [new(72), new(87, Source: 1)],
            Sources = [new(50000, 35), new(50000, 105)],
        };
        var catalog = BuildOrderEconomyPolicy.Catalog(Definitions, scenario.MaximumTechnologyLevel);
        var strategy = BuildOrderFormat.Read(JsonSerializer.Serialize(new
        {
            Schema = BuildOrderFormat.Schema,
            Credit = 1000,
            MaxOrdersPerProducer = 2,
            Steps = new[] { "PowerStation", "VehicleFactory", "OilExtractor*2", "PowerStation", "ResearchBuilding",
                "Upgrade:Headquarters*3", "LowYieldBuilding*2", "InfantryFactory", "6*6", "Upgrade:PowerStation" },
            Sustain = new[] { "6" },
        }), catalog);
        var everyInterval = new CountingPolicy(new BuildOrderEconomyPolicy(strategy), onChangesOnly: false);
        var onChanges = new CountingPolicy(new BuildOrderEconomyPolicy(strategy), onChangesOnly: true);
        var expected = new EconomySimulation(Definitions, scenario, everyInterval).Run();
        var actual = new EconomySimulation(Definitions, scenario, onChanges).Run();

        Assert.Equal(JsonSerializer.Serialize(expected), JsonSerializer.Serialize(actual));
        Assert.Equal(JsonSerializer.Serialize(everyInterval.Progress), JsonSerializer.Serialize(onChanges.Progress));
        Assert.Equal(scenario.MaximumTicks / scenario.DecisionIntervalTicks, everyInterval.Calls);
        Assert.True(onChanges.Calls < everyInterval.Calls / 2, $"{onChanges.Calls} of {everyInterval.Calls} decisions");
    }

    /// <summary>Counts the decisions of a build-order policy and sets whether unchanged decisions may be skipped.</summary>
    private sealed class CountingPolicy(BuildOrderEconomyPolicy inner, bool onChangesOnly) : IEconomyPolicy
    {
        /// <summary>Gets the number of decisions so far.</summary>
        public int Calls
        {
            get; private set;
        }

        /// <summary>Gets the step times of the wrapped policy.</summary>
        public IReadOnlyList<BuildStepProgress> Progress => inner.Progress;

        /// <inheritdoc/>
        public bool DecidesOnChangesOnly => onChangesOnly;

        /// <inheritdoc/>
        public IEnumerable<EconomyAction> Decide(EconomyObservation state, EconomyDefinitions definitions, EconomyScenario scenario)
        {
            Calls++;
            return inner.Decide(state, definitions, scenario);
        }
    }

    /// <summary>Reads tokens with the scenario's catalog and runs the model.</summary>
    private static (EconomyResult Result, BuildOrderEconomyPolicy Policy) Run(EconomyScenario scenario, string[] steps,
        string[]? sustain = null, int credit = 0, int limit = 1)
    {
        var catalog = BuildOrderEconomyPolicy.Catalog(Definitions, scenario.MaximumTechnologyLevel);
        var strategy = BuildOrderFormat.Read(JsonSerializer.Serialize(new
        {
            Schema = BuildOrderFormat.Schema,
            Credit = credit,
            MaxOrdersPerProducer = limit,
            Steps = steps,
            Sustain = sustain ?? [],
        }), catalog);
        var policy = new BuildOrderEconomyPolicy(strategy);
        return (new EconomySimulation(Definitions, scenario, policy).Run(), policy);
    }

    /// <summary>Writes a normalized build order and returns its step tokens.</summary>
    private static string[] Tokens(BuildOrderStrategy strategy)
    {
        var catalog = BuildOrderEconomyPolicy.Catalog(Definitions, 5);
        var tokens = strategy.Steps.Select(step => BuildOrderFormat.WriteToken(step, catalog)).ToArray();
        var result = new List<string>();
        for (int i = 0; i < tokens.Length;)
        {
            int count = 1;
            while (strategy.Steps[i].IsStep && i + count < tokens.Length && tokens[i + count] == tokens[i])
            {
                count++;
            }

            result.Add(count > 1 ? $"{tokens[i]}*{count}" : tokens[i]);
            i += count;
        }
        return result.ToArray();
    }
}
