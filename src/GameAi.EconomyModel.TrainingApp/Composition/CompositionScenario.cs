using System.Security.Cryptography;
using System.Text.Json;
using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Composition;
using GameAi.AiBotNeon.Managers.Economy;
using GameAi.AiBotNeon.Managers.Strategy;
using GameAi.AiBotNeon.Models;
using GameAi.BuildOrder;
using GameAi.EconomyModel.Game;
using GameAi.EconomyModel.Validation;
using GameCoreLib.Ai;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;

namespace GameAi.EconomyModel.TrainingApp.Composition;

/// <summary>Exercises NN4 production changes through the ordinary factory, with fixed NN2 and NN3 models.</summary>
internal sealed class CompositionScenario : IPlayerAiFactory
{
    private NeonModelBundle _bundle = null!;
    private bool _teacher;
    public string Id { get; } = "neon-composition-" + Guid.NewGuid().ToString("N");
    public string DisplayName => "Neon composition training";
    /// <summary>Registers an isolated scenario factory with the normal 100 percent production factors.</summary>
    internal CompositionScenario() => PlayerAiCatalog.Register(this);
    /// <inheritdoc/>
    public IPlayerAi Create(AiPlayerSetup setup, string? configurationId)
    {
        var player = (NeonPlayerAi)new NeonPlayerAiFactory(_bundle).Create(setup, configurationId);
        player.Commander.Managers.OfType<StrategyManager>().Single().Composition!.TrainingPolicy = _teacher ? CompositionTeacher.Select : null;
        return player;
    }

    /// <summary>Executes visible funding/threat changes and real losses; no schedule enters actor observations.</summary>
    internal CompositionResult Run(CompositionEpisode episode, CompositionConfiguration config, NeonModelBundle bundle,
        bool teacher, List<RankingImitationSample>? samples, CancellationToken token)
    {
        _bundle = bundle;
        _teacher = teacher;
        var definitions = GameEconomyDefinitions.Capture(episode.Faction);
        int[] products = CompositionCandidates.Roles.Select(role => definitions.Resolve(role)!.Id).ToArray();
        var level = new GameLevel(new GameMap(128 + episode.MapFamily * 8, 128 + episode.MapFamily * 8));
        foreach (int home in new[] { 20, 100 + episode.MapFamily * 4 })
        {
            level.AddStartPosition(new StartPosition { PosX = home * 32, PosY = home * 32 });
            level.Map.AddEntity(new OilPatch(FixedVector2.FromPixels((home + 12) * 32, (home + 6) * 32), 0, 16,
                new Guid(episode.Seed, (short)home, 0, new byte[8])));
        }
        var match = HeadlessMatch.Create(new HeadlessMatchSetup(level,
        [ new HeadlessPlayerSetup(1, episode.Faction, 1, aiSelection: new(Id)), new HeadlessPlayerSetup(2, episode.Faction, 2) ])
        {
            Resources = config.InitialResources, RandomSeed = episode.Seed, StartingForce = HeadlessStartingForce.DeployedBase,
            FogOfWarMode = MultiplayerFogOfWarMode.LineOfSight,
            StartPositionIndices = new Dictionary<int, int> { [1] = 0, [2] = 1 },
        });
        var account = match.State.Production.Players[1];
        if (account.ProductionCostPercent != 100 || account.ProductionTimePercent != 100)
            throw new InvalidOperationException("NN4 exercises require ordinary production factors.");
        match.State.Map.AddEntity(CompositionScenarioSetup.Building(definitions.Resolve(BuildOrderRoles.PowerStation)!.Id, 18, 30, 10001));
        match.State.Map.AddEntity(CompositionScenarioSetup.Building(definitions.Resolve(BuildOrderRoles.InfantryFactory)!.Id, 26, 38, 10002));
        if (episode.Kind == "vehicles") Threat();
        var player = (NeonPlayerAi)match.ComputerPlayers.Single();
        var strategy = player.Commander.Managers.OfType<StrategyManager>().Single();
        var economy = player.Commander.Managers.OfType<EconomyManager>().Single();
        var composition = strategy.Composition!;
        var history = new List<CompositionSample>();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        composition.DecisionObserver = (observation, choices, selected) =>
        {
            hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(new { observation.Economy.Tick, selected,
                Features = choices.Select(choice => choice.Features), Scores = composition.Scores }));
            history.Add(Sample());
            if (samples is not null && choices.Count > 1)
                samples.Add(new(choices.Select(choice => choice.Features), CompositionTeacher.Select(observation, choices)));
        };
        CompositionSample beforeChange = Sample(), beforeLoss = beforeChange;
        int losses = 0;
        bool duplicate = false;
        var maximumTargets = new Dictionary<int, int>();
        while (!match.IsComplete && match.CurrentTick < config.MaximumTicks)
        {
            token.ThrowIfCancellationRequested();
            if (match.CurrentTick == config.ChangeTick)
            {
                beforeChange = Sample();
                if (episode.Kind == "scarcity")
                {
                    CompositionScenarioSetup.SetFunds(account, 0);
                    foreach (var building in match.State.Map.Entities.OfType<Building>().Where(building => building.OwnerId == 1 &&
                        building.DefinitionId == definitions.Resolve(BuildOrderRoles.PowerStation)!.Id).ToArray())
                        new DamageResolver(match.State.Map, match.State.Production.Players, match.State.Match).Apply(building, int.MaxValue);
                }
                else account.AddResources(config.FundingIncrease, isIncome: false);
                if (episode.Kind is "switch" or "vehicles") Threat();
            }
            if (match.CurrentTick == config.LossTick)
            {
                beforeLoss = Sample();
                if (episode.Kind != "scarcity")
                    foreach (int product in composition.Current!.Plan.Demand.Goals.OfType<EconomyUnitGoal>().Where(goal => goal.Count > 0).Select(goal => goal.ProductId))
                        foreach (var unit in match.State.Map.Entities.OfType<MobileEntity>().Where(unit => unit.OwnerId == 1 &&
                            unit.DefinitionId == product && !unit.IsDestroyed).OrderBy(unit => unit.Id).Take(2).ToArray())
                        {
                            new DamageResolver(match.State.Map, match.State.Production.Players, match.State.Match).Apply(unit, int.MaxValue);
                            losses++;
                        }
            }
            match.AdvanceTick();
            foreach (var goal in composition.Current?.Plan.Demand.Goals.OfType<EconomyUnitGoal>() ?? [])
                maximumTargets[goal.ProductId] = Math.Max(maximumTargets.GetValueOrDefault(goal.ProductId), goal.Count);
            if (match.CurrentTick % 400 == 0 && economy.LastContext is { } context)
                foreach (var (product, maximum) in maximumTargets)
                    duplicate |= context.Observation.UnitCount(product, queued: true) > Math.Max(
                        product == products[0] ? 16 : product == products[1] ? 8 : 4, maximum);
        }
        var final = Sample();
        bool small = beforeChange.Basic >= 8 && (episode.Kind == "vehicles" ? beforeChange.Vehicles >= 2 : beforeChange.Secondary >= 4);
        bool large = beforeLoss.Basic >= 16 && (episode.Kind == "infantry" ? beforeLoss.Secondary >= 8 : beforeLoss.Vehicles >= 4);
        bool replenished = final.Basic >= beforeLoss.BasicTarget && final.Secondary >= beforeLoss.SecondaryTarget &&
            final.Vehicles >= beforeLoss.VehicleTarget;
        bool passed = economy.RejectedActions == 0 && !duplicate && match.CreateResult().AiFailures.Count == 0 &&
            (episode.Kind == "scarcity" ? small && history.Any(sample => sample.Tick > config.ChangeTick && sample.Action == "Wait")
                : small && large && losses >= 4 && replenished && history.Any(sample => sample.Action == "Replenish"));
        return new(episode, match.CreateResult(), beforeChange, beforeLoss, final, losses, economy.RejectedActions,
            duplicate, Convert.ToHexString(hash.GetHashAndReset()), history, passed);

        /// <summary>Captures actual survivors and the actual selected neural plan, independent of goal fulfillment claims.</summary>
        CompositionSample Sample()
        {
            /// <summary>Counts living units rather than promises or queued production.</summary>
            int Count(int product) => match.State.Map.Entities.OfType<MobileEntity>().Count(unit => unit.OwnerId == 1 && unit.DefinitionId == product && !unit.IsDestroyed);
            var current = composition.Current;
            return new(match.CurrentTick, current?.Action.ToString(), current?.Basic ?? 0, current?.Secondary ?? 0, current?.Vehicles ?? 0,
                Count(products[0]), Count(products[1]), match.State.Map.Entities.OfType<MobileEntity>().Count(unit =>
                    unit.OwnerId == 1 && !unit.IsDestroyed && ArmyCapabilities.IsCombatUnit(unit.DefinitionId) &&
                    GameCoreLib.Production.UnitDefinitionCatalog.Get(unit.DefinitionId).Kind == GameCoreLib.Production.ProductionProductKind.Vehicle), account.Resources,
                strategy.LastObservation?.Economy.Metrics.IncomePerSecond ?? 0, strategy.LastObservation?.VisibleEnemyStrength ?? 0,
                strategy.LastObservation?.RecentUnitLosses ?? 0);
        }

        /// <summary>Adds visible dormant enemy reserves to isolate production response from raid damage; normal unit stats apply.</summary>
        void Threat()
        {
            int enemy = definitions.Resolve(BuildOrderRoles.VehicleType6)!.Id;
            for (int i = 0; i < 16; i++)
            {
                var unit = CombatScenarioUnits.Create(enemy, 2, FixedVector2.FromPixels((36 + i % 4 * 2) * 32, (34 + i / 4 * 2) * 32),
                    new Guid(20000 + match.CurrentTick + i, 0, 0, new byte[8]));
                unit.SetDormant(int.MaxValue);
                match.State.Map.AddEntity(unit);
            }
        }
    }
}
