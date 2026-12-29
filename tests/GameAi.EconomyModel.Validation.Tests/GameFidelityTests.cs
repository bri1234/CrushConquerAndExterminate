using GameAi.EconomyModel;
using GameAi.EconomyModel.Game;
using GameAi.EconomyModel.Validation;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Checks economic projections against production executed inside real lockstep games.</summary>
public sealed class GameFidelityTests
{
    /// <summary>Verifies sequential copies, parallel products, scarce resources and construction multipliers.</summary>
    [Theory]
    [InlineData(10000, 1)]
    [InlineData(101, 1)]
    [InlineData(10000, 3)]
    public void ScriptedProductionMatchesGame(int resources, int speed)
    {
        var definitions = GameEconomyDefinitions.Capture();
        var scenario = new EconomyScenario
        {
            InitialResources = resources,
            BuildingSpeed = speed,
            MaximumTicks = 1400,
            Buildings = [new(72), new(75), new(99)],
        };
        var policy = new ScriptedEconomyPolicy([
            new(0, new(EconomyActionKind.Produce, 6, 2, 3)),
            new(0, new(EconomyActionKind.Produce, 21, 2, 2)),
            new(0, new(EconomyActionKind.Produce, 78, 1)),
            new(0, new(EconomyActionKind.Upgrade, ProducerId: 3, TargetId: 3)),
        ]);
        var model = new EconomySimulation(definitions, scenario, policy).Run();
        var replay = GameEconomyReplay.Validate(definitions, scenario, model);
        Assert.True(replay.Matches, System.Text.Json.JsonSerializer.Serialize(replay));
        Assert.True(model.SkippedTicks > 0);
        Assert.Equal(scenario.MaximumTicks, model.FinalTick);
    }

    /// <summary>Builds a camp with free and paid tankers, upgrades and infantry production.</summary>
    [Fact]
    public void CompleteCampMatchesControlledGameReplay()
    {
        var definitions = GameEconomyDefinitions.Capture();
        var scenario = new EconomyScenario
        {
            Buildings = [new(72), new(87, Source: 1)],
        };
        // Building identifiers: 1 outpost, 2 extractor, 3 machine shop, 4 research lab, 5 power station, 6 and 7 barracks.
        (int Tick, EconomyAction Action)[] script =
        [
            (0, new(EconomyActionKind.Produce, 84, 1)),
            (10, new(EconomyActionKind.Produce, 78, 1)),
            (1210, new(EconomyActionKind.Produce, 99, 1)),
            (2410, new(EconomyActionKind.Upgrade, ProducerId: 4, TargetId: 3)),
            (2800, new(EconomyActionKind.Produce, 75, 1)),
            (2910, new(EconomyActionKind.Upgrade, ProducerId: 4, TargetId: 3)),
            (3400, new(EconomyActionKind.Produce, 75, 1)),
            (3410, new(EconomyActionKind.Produce, 48, 3)),
            (4000, new(EconomyActionKind.Produce, 48, 3)),
            (4010, new(EconomyActionKind.Upgrade, ProducerId: 4, TargetId: 4)),
            .. new[] { 4510, 4710, 4910, 5110, 5310, 5620, 5820, 6240 }.Select(tick => (tick, new EconomyAction(EconomyActionKind.Produce, 6, 6))),
            (8200, new(EconomyActionKind.Upgrade, ProducerId: 4, TargetId: 4)),
        ];
        var result = new EconomySimulation(definitions, scenario,
            new ScriptedEconomyPolicy(script.Select(s => new EconomyScriptStep(s.Tick, s.Action)))).Run();
        Assert.Equal(2, result.Buildings.Count(b => b.DefinitionId == 75));
        Assert.Equal(2, result.Buildings.Single(b => b.DefinitionId == 99).Level);
        Assert.Equal(3, result.Units[48].Available);
        Assert.Equal(script.Length, result.Commands.Count);
        Assert.Equal(1, result.Units[48].Granted);
        Assert.Equal(2, result.Units[48].Produced);
        Assert.Equal(8, result.Units[6].Produced);
        var replay = GameEconomyReplay.Validate(definitions, scenario, result);
        Assert.True(replay.Matches, System.Text.Json.JsonSerializer.Serialize(replay));
    }

    /// <summary>Checks that the captured values and shared rate calculations follow current game data.</summary>
    [Fact]
    public void CatalogUsesCurrentGameRules()
    {
        var catalog = GameEconomyDefinitions.Capture();
        foreach (var product in catalog.Products.Values.Where(p => p.GameDefinitionId != 0))
        {
            var game = ProductionDefinitionCatalog.Get(product.Id);
            Assert.Equal(game.Cost, product.Cost);
            Assert.Equal(ProductionTiming.BaseRate(game.Cost, game.ProductionTimeSeconds), product.BaseRate);
        }
        Assert.Equal(GameEconomyDefinitions.Capture().Identity, catalog.Identity);
    }

    /// <summary>Exercises retained upgrade accumulators across pause and resume decisions.</summary>
    [Fact]
    public void PausedUpgradeMatchesGame()
    {
        var definitions = GameEconomyDefinitions.Capture();
        var scenario = new EconomyScenario { Buildings = [new(72), new(99)], MaximumTicks = 1500 };
        var result = new EconomySimulation(definitions, scenario, new ScriptedEconomyPolicy([
            new(0, new(EconomyActionKind.Upgrade, ProducerId: 2, TargetId: 2)),
            new(100, new(EconomyActionKind.PauseUpgrade, TargetId: 2)),
            new(300, new(EconomyActionKind.ResumeUpgrade, ProducerId: 2, TargetId: 2)),
        ])).Run();
        Assert.Equal(1, result.Buildings.Single(b => b.DefinitionId == 99).Level);
        Assert.True(GameEconomyReplay.Validate(definitions, scenario, result).Matches);
    }

    /// <summary>
    /// Fits source travel times on one-tanker traces and exposes the error of further tanker layouts. One tanker
    /// and the dock limit of four tankers must match closely; two or three tankers on one source deviate more,
    /// because the model ignores road obstruction and the queue-free rhythm the game can fall into.
    /// </summary>
    [Fact]
    public void CalibrationMatchesMeasuredDeliveries()
    {
        var report = TankerCalibration.Measure(GameEconomyDefinitions.Capture());
        Assert.Equal(2, report.Sources.Length);
        Assert.Equal(8, report.Samples.Length);
        Assert.All(report.Samples, sample =>
        {
            Assert.True(sample.GameResources > 0);
            bool exact = sample.TankersPerSource.Sum() == 1 || sample.TankersPerSource.Max() == 4;
            Assert.InRange(Math.Abs(sample.RelativeError), 0, exact ? 0.05 : 0.3);
            Assert.InRange(Math.Abs(sample.GameFirstDeliveryTick!.Value - sample.ModelFirstDeliveryTick!.Value), 0, 200);
        });
    }

    /// <summary>Checks saved-design component prices, unlock levels and distinct produced-unit identities.</summary>
    [Fact]
    public void PrototypeDesignMatchesGameProduction()
    {
        int weapon = PrototypeUnlockService.GetWeaponModules(1, GameSpriteFaction.Remnants).First();
        var design = new PrototypeConfiguration(PrototypeChassisSize.Small, weapon);
        var definitions = GameEconomyDefinitions.Capture(designs: new Dictionary<int, PrototypeConfiguration> { [1001] = design });
        var product = definitions.Products[1001];
        var scenario = new EconomyScenario
        {
            Buildings = [new(72), new(78, product.RequiredLevel), new(81, product.RequiredWeaponsLevel)],
            MaximumTicks = 5000
        };
        var result = new EconomySimulation(definitions, scenario, new ScriptedEconomyPolicy([new(0, new(EconomyActionKind.Produce, 1001, 2, 2))])).Run();
        Assert.Equal(2, result.Units[1001].Produced);
        var replay = GameEconomyReplay.Validate(definitions, scenario, result);
        Assert.True(replay.Matches, System.Text.Json.JsonSerializer.Serialize(replay));
    }
}
