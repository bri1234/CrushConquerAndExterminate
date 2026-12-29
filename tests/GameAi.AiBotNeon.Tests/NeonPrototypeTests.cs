using GameAi.AiBotNeon.Managers.Economy;
using GameAi.AiBotNeon.Managers.Strategy;
using GameAi.AiBotNeon.Models;
using GameAi.AiBotNeon.Strategy;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.AiBotNeon.Tests;

/// <summary>Exercises the frozen NN2 bundle through the ordinary factory and real player lifecycle.</summary>
public sealed class NeonPrototypeTests
{
    private static readonly Lazy<PrototypeFactory> Factory = new(Register);

    /// <summary>Every supported faction establishes production and restores income using neural choices under both sight rules.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants, MultiplayerFogOfWarMode.Off)]
    [InlineData(GameSpriteFaction.Ashborn, MultiplayerFogOfWarMode.Off)]
    [InlineData(GameSpriteFaction.Mechanoids, MultiplayerFogOfWarMode.Off)]
    [InlineData(GameSpriteFaction.Remnants, MultiplayerFogOfWarMode.LineOfSight)]
    [InlineData(GameSpriteFaction.Ashborn, MultiplayerFogOfWarMode.LineOfSight)]
    [InlineData(GameSpriteFaction.Mechanoids, MultiplayerFogOfWarMode.LineOfSight)]
    public void OrdinaryFactoryProducesAndRecovers(GameSpriteFaction faction, MultiplayerFogOfWarMode fog)
    {
        var episode = new EconomyHeadlessEpisode("nn2-factory", faction, 20261119, 22000, 12,
            SourceDistance: 10) { MapFamily = 2 };
        var observer = new OpeningObserver();
        var match = HeadlessMatch.Create(new HeadlessMatchSetup(episode.CreateLevel(),
        [
            new HeadlessPlayerSetup(1, faction, 1, aiSelection: new(Factory.Value.Id)),
            new HeadlessPlayerSetup(2, faction, 2),
        ])
        {
            Resources = episode.Resources, RandomSeed = episode.Seed, FogOfWarMode = fog,
            StartingForce = HeadlessStartingForce.Standard,
            StartPositionIndices = new Dictionary<int, int> { [1] = 0, [2] = 1 },
        }, observer);
        var player = Assert.IsType<NeonPlayerAi>(Assert.Single(match.ComputerPlayers));
        var strategy = player.Commander.Managers.OfType<StrategyManager>().Single();
        var economy = player.Commander.Managers.OfType<EconomyManager>().Single();
        Assert.Equal(nameof(NeuralStrategyPolicy), strategy.Controller.PolicyName);
        Assert.Null(economy.TrainingPolicy);
        Assert.NotNull(player.ModelBundleId);
        Assert.True(NeonTestMatch.AdvanceUntil(match, () =>
            match.State.Production.Players[1].EarnedResources > 0 && Army() >= 12, 20000));

        int stationId = economy.LastContext!.Definitions.Roles["PowerStation"];
        var station = match.State.Map.Entities.OfType<Building>().First(building => building.OwnerId == 1 &&
            building.DefinitionId == stationId && building.State == StructureState.Operational);
        long income = match.State.Production.Players[1].EarnedResources;
        new DamageResolver(match.State.Map, match.State.Production.Players, match.State.Match).Apply(station, int.MaxValue);
        Assert.True(NeonTestMatch.AdvanceUntil(match, () =>
            match.State.Map.Entities.OfType<Building>().Any(building => building.OwnerId == 1 &&
                building.Id != station.Id && building.DefinitionId == stationId && building.State == StructureState.Operational) &&
            match.State.Production.Players[1].EarnedResources > income, 36000));
        Assert.True(strategy.Controller.SwitchCount > 0);
        Assert.Contains(observer.Decisions, decision => decision.Source == nameof(StrategyManager) && decision.Decision == "Recovery");
        Assert.Equal(0, economy.RejectedActions);
        Assert.Empty(match.CreateResult().AiFailures);

        /// <summary>Counts living infantry so initial starting units alone cannot satisfy production.</summary>
        int Army() => match.State.Map.Entities.OfType<Infantry>().Count(unit => unit.OwnerId == 1 && !unit.IsDestroyed);
    }

    /// <summary>Registers an isolated identifier while delegating creation to the production factory.</summary>
    private static PrototypeFactory Register()
    {
        var factory = new PrototypeFactory(NeonModelBundle.Load(Path.Combine(AppContext.BaseDirectory, "NN2", "bundle.json")));
        PlayerAiCatalog.Register(factory);
        return factory;
    }
}
