using System.Collections.Concurrent;
using GameAi.BuildOrder;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using GameCoreLib.Numerics;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameAi.EconomyModel.Validation.Tests;

/// <summary>Exercises command latency, reservations, queue extensions and deployment through the actual tick pipeline.</summary>
[Collection("Headless economy")]
public sealed class GameEconomyAdapterTests
{
    private static readonly ProbeFactory Factory = RegisterFactory();

    /// <summary>Registers the isolated probe style once before parallel test matches start.</summary>
    private static ProbeFactory RegisterFactory()
    {
        var factory = new ProbeFactory();
        PlayerAiCatalog.Register(factory);
        return factory;
    }

    /// <summary>A retransmitted building intent is not repeated, and its reservation is replaced by the actual order.</summary>
    [Fact]
    public void BuildingReservationsAreReconciledWithoutRepeatingCommands()
    {
        var definitions = GameEconomyDefinitions.Capture();
        var adapter = new GameEconomyAdapter(1, definitions);
        int station = definitions.Roles[BuildOrderRoles.PowerStation];
        var demand = new EconomyDemand([new EconomyBuildingGoal(Guid.NewGuid(), station, 1)]);
        int decisions = 0;
        Run((world, commands) =>
        {
            var context = adapter.Capture(world, demand, new(0, []), 40);
            if (decisions++ == 0)
            {
                var headquarters = context.Observation.Buildings.Single();
                var intent = new EconomyActionIntent(Guid.NewGuid(), new(EconomyActionKind.Produce, station, headquarters.Id));
                var decision = new EconomyDecision([intent]);
                Assert.Single(adapter.Execute(world, commands, context, decision), result => result.Status == EconomyActionStatus.Accepted);
                Assert.Single(adapter.Execute(world, commands, context, decision), result => result.Status == EconomyActionStatus.Accepted);
                Assert.Throws<ArgumentException>(() => adapter.Execute(world, commands, context,
                    new([intent with { Action = intent.Action with { Quantity = 2 } }])));
                var pending = adapter.Capture(world, demand, new(0, []), 40);
                Assert.Single(pending.PendingActions);
                Assert.Equal(definitions.Products[station].Cost, pending.CommittedResources);
                Assert.Equal(1, pending.GetProgress(demand.Goals[0].Id).Covered);
            }
            else
            {
                Assert.Empty(context.PendingActions);
                Assert.Single(context.Observation.Orders);
                Assert.Equal(1, context.GetProgress(demand.Goals[0].Id).Covered);
            }
        }, ticks: 81);
        Assert.Equal(3, decisions);
    }

    /// <summary>Adding copies to the same production queue reconciles the added quantity once and preserves unpaid-copy costs.</summary>
    [Fact]
    public void MergedQueuesReleaseOnlyObservedReservations()
    {
        var definitions = GameEconomyDefinitions.Capture();
        var adapter = new GameEconomyAdapter(1, definitions);
        int infantry = definitions.Roles[BuildOrderRoles.InfantryType1];
        var demand = new EconomyDemand([new EconomyUnitGoal(Guid.NewGuid(), infantry, 20)]);
        int decisions = 0;
        Run((world, commands) =>
        {
            var context = adapter.Capture(world, demand, new(0, []), 40);
            var producer = context.Observation.Buildings.Single(building => building.DefinitionId == definitions.Products[infantry].ProducerId);
            Assert.Empty(context.PendingActions);
            if (decisions < 2)
            {
                var intent = new EconomyActionIntent(Guid.NewGuid(), new(EconomyActionKind.Produce, infantry, producer.Id, Quantity: decisions + 2));
                Assert.True(adapter.Execute(world, commands, context, new([intent])).Single().Status == EconomyActionStatus.Accepted);
            }
            else
            {
                Assert.Single(context.Observation.Orders);
                Assert.Equal(7, context.GetProgress(demand.Goals[0].Id).Covered);
                Assert.Equal(context.Observation.Orders[0].RemainingCost +
                    (context.Observation.Orders[0].RemainingCount - 1L) * definitions.Products[infantry].Cost, context.CommittedResources);
            }
            decisions++;
        }, ticks: 81, startingForce: HeadlessStartingForce.ProducersWithoutHeadquarters);
    }

    /// <summary>A casualty between submission and observation cannot make an accepted queue extension disappear.</summary>
    [Fact]
    public void ExistingUnitLossDoesNotInvalidateAcceptedProduction()
    {
        var definitions = GameEconomyDefinitions.Capture();
        var adapter = new GameEconomyAdapter(1, definitions);
        int infantry = definitions.Roles[BuildOrderRoles.InfantryType1];
        var demand = new EconomyDemand([new EconomyUnitGoal(Guid.NewGuid(), infantry, 20)]);
        Run((world, commands) =>
        {
            var context = adapter.Capture(world, demand, new(0, []), 40);
            if (world.CurrentTick == 0)
            {
                var producer = context.Observation.Buildings.Single(building => building.DefinitionId == definitions.Products[infantry].ProducerId);
                var intent = new EconomyActionIntent(Guid.NewGuid(), new(EconomyActionKind.Produce, infantry, producer.Id, Quantity: 2));
                Assert.Equal(EconomyActionStatus.Accepted, Assert.Single(adapter.Execute(world, commands, context, new([intent]))).Status);
            }
            else
            {
                Assert.Empty(context.PendingActions);
                Assert.DoesNotContain(context.Feedback, feedback => feedback.Status == EconomyActionStatus.Rejected);
                Assert.Equal(3, context.GetProgress(demand.Goals[0].Id).Covered);
            }
        }, ticks: 41, startingForce: HeadlessStartingForce.ProducersWithoutHeadquarters,
            beforeTick: match =>
            {
                if (match.CurrentTick == 39)
                {
                    var unit = match.State.Map.Entities.OfType<GameCoreLib.Entity.MobileEntity>().First(unit => unit.OwnerId == 1 && unit.DefinitionId == infantry);
                    unit.ApplyDamage(unit.HitPoints);
                }
            });
    }

    /// <summary>Reserve enforcement rejects a new commitment even when raw game resources permit it.</summary>
    [Fact]
    public void ReservesAndPlayerOwnershipAreEnforced()
    {
        var definitions = GameEconomyDefinitions.Capture();
        var adapter = new GameEconomyAdapter(1, definitions);
        Run((world, commands) =>
        {
            var context = adapter.Capture(world, new([]), new(world.Resources, []), 40);
            int station = definitions.Roles[BuildOrderRoles.PowerStation];
            var action = new EconomyAction(EconomyActionKind.Produce, station, context.Observation.Buildings.Single().Id);
            var feedback = adapter.Execute(world, commands, context, new([new(Guid.NewGuid(), action)]));
            Assert.Equal(EconomyActionStatus.Rejected, feedback.Single().Status);
            Assert.Empty(world.OwnOrders);
            Assert.Throws<ArgumentException>(() => new GameEconomyAdapter(2, definitions).Capture(world, new([]), new(0, []), 40));
        }, ticks: 1);
    }

    /// <summary>Real upgrades can pause and resume without paying or reserving their full cost twice.</summary>
    [Fact]
    public void UpgradesPauseResumeAndComplete()
    {
        var definitions = GameEconomyDefinitions.Capture();
        var adapter = new GameEconomyAdapter(1, definitions);
        int researchDefinition = definitions.Roles[BuildOrderRoles.ResearchBuilding];
        bool completed = false;
        Run((world, commands) =>
        {
            var headquarters = world.OwnStructureObservations.Single(building => building.DefinitionId == definitions.Roles[BuildOrderRoles.Headquarters]);
            var research = world.OwnStructureObservations.Single(building => building.DefinitionId == researchDefinition);
            int target = adapter.Observations.Identify(headquarters.Id);
            var demand = new EconomyDemand([new EconomyUpgradeGoal(new Guid(3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1), target, 1)]);
            var context = adapter.Capture(world, demand, new(0, []), 40);
            Assert.DoesNotContain(context.Feedback, feedback => feedback.Status == EconomyActionStatus.Rejected);
            EconomyAction? action = world.CurrentTick switch
            {
                0 => new(EconomyActionKind.Upgrade, ProducerId: adapter.Observations.Identify(research.Id), TargetId: target),
                40 => new(EconomyActionKind.PauseUpgrade, TargetId: target),
                80 => new(EconomyActionKind.ResumeUpgrade, TargetId: target),
                _ => null,
            };
            if (world.CurrentTick == 80)
            {
                Assert.True(context.Observation.Orders.Single().Paused);
            }
            if (action is not null)
            {
                var feedback = adapter.Execute(world, commands, context, new([new(Guid.NewGuid(), action)]));
                Assert.Equal(EconomyActionStatus.Accepted, feedback.Single().Status);
            }
            completed |= context.GetProgress(demand.Goals[0].Id).IsComplete;
        }, ticks: 3001, initialize: match =>
        {
            var definition = BuildingDefinitionCatalog.Get(researchDefinition);
            match.State.Map.AddEntity(new Building(FixedVector2.FromPixels(8 * 32, 16 * 32), definition.MaximumHitPoints,
                1, definition.Id, definition.SpriteId));
        });
        Assert.True(completed);
    }

    /// <summary>Prototype queues either enter ordinary commitments or protect their costs as external reservations.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PrototypeQueuesCannotDisappearFromTheBudget(bool includeDesign)
    {
        var design = new PrototypeConfiguration(PrototypeChassisSize.Small, 9);
        var definitions = GameEconomyDefinitions.Capture(designs: includeDesign ? new Dictionary<int, PrototypeConfiguration> { [1001] = design } : null);
        var adapter = new GameEconomyAdapter(1, definitions);
        int decisions = 0;
        Run((world, commands) =>
        {
            decisions++;
            var context = adapter.Capture(world, new([]), new(250, []), 40);
            long cost = world.OwnOrders.Single().RemainingCost + world.OwnOrders.Single().TotalCost;
            Assert.Equal(Math.Max(0, world.Resources - cost - 250), context.SpendableResources);
            if (includeDesign)
            {
                Assert.Equal(cost, context.CommittedResources);
                Assert.Equal(250, context.Constraints.ResourceReserve);
                Assert.Equal(1001, context.Observation.Orders.Single().ProductId);
            }
            else
            {
                Assert.Empty(context.Observation.Orders);
                Assert.Equal(0, context.CommittedResources);
                Assert.Equal(250 + cost, context.Constraints.ResourceReserve);
            }
        }, ticks: 41, initialize: match =>
        {
            var buildings = new List<Building>();
            foreach (int id in new[] { definitions.Roles[BuildOrderRoles.VehicleFactory], definitions.Roles[BuildOrderRoles.WeaponsBuilding],
                definitions.Roles[BuildOrderRoles.ResearchBuilding] })
            {
                var definition = BuildingDefinitionCatalog.Get(id);
                var building = new Building(FixedVector2.FromPixels((8 + buildings.Count * 10) * 32, 42 * 32),
                    definition.MaximumHitPoints, 1, definition.Id, definition.SpriteId);
                match.State.Map.AddEntity(building);
                buildings.Add(building);
            }
            // Prepare unlocked designs through public game behavior, without exposing private engine setters.
            foreach (var target in buildings.Take(2))
            {
                match.State.Production.StartBuildingUpgrade(Guid.NewGuid(), 1, buildings[2].Id, target.Id);
                while (target.UpgradeLevel == 0)
                {
                    match.State.ApplyTick(match.State.CurrentTick + 1, []);
                }
            }
            match.State.Production.SavePrototypeDesign(1, buildings[0].Id, 0, design);
            match.State.Production.StartPrototypeProduct(Guid.NewGuid(), 1, buildings[0].Id, 0, quantity: 2);
        });
        Assert.True(decisions > 0);
    }

    /// <summary>A travelling extractor remains pending across decisions and does not cause duplicated deployment.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants)]
    [InlineData(GameSpriteFaction.Ashborn)]
    [InlineData(GameSpriteFaction.Mechanoids)]
    public void DeploymentWaitsForActualGameCompletion(GameSpriteFaction faction)
    {
        var definitions = GameEconomyDefinitions.Capture(faction);
        var adapter = new GameEconomyAdapter(1, definitions);
        int vehicle = definitions.Roles[BuildOrderRoles.ExtractorVehicle];
        int extractor = definitions.Roles[BuildOrderRoles.OilExtractor];
        var demand = new EconomyDemand([new EconomyBuildingGoal(Guid.NewGuid(), extractor, 1)]);
        bool submitted = false, pendingSeen = false, completed = false;
        Run((world, commands) =>
        {
            var source = world.VisibleOilPatchObservations.First();
            int sourceId = adapter.Observations.Identify(source.Id);
            var context = adapter.Capture(world, demand, new(0, [sourceId]), 40);
            if (!submitted)
            {
                var action = new EconomyAction(EconomyActionKind.Deploy, vehicle, SourceId: sourceId);
                Assert.True(adapter.Candidates(world, context).Any(candidate => candidate.Action == action),
                    System.Text.Json.JsonSerializer.Serialize(new { context.Observation, Vehicle = vehicle,
                        RawCandidates = EconomyActionCandidates.Create(context),
                        Placement = world.Spatial.EvaluateDeploymentSite(world.OwnUnitObservations.First(u => u.DefinitionId == vehicle).Id, GameEconomyGeometry.BuildingAnchor(extractor, source.Position)),
                        Path = world.Spatial.FindPathCost(vehicle, GameCoreLib.Ai.Support.AiGeometry.GetCell(world.OwnUnitObservations.First(u => u.DefinitionId == vehicle).Position), GameCoreLib.Ai.Support.AiGeometry.GetCell(source.Position)),
                        Units = world.OwnUnitObservations.Select(u => new {u.DefinitionId, u.PrototypeConfigurationWord, u.Position, u.PendingActionKind}),
                        Sources = world.VisibleOilPatchObservations.Select(s => new {s.Position, s.IsOccupied}) }));
                var feedback = adapter.Execute(world, commands, context, new([new(Guid.NewGuid(), action)]));
                Assert.Equal(EconomyActionStatus.Accepted, feedback.Single().Status);
                submitted = true;
            }
            else
            {
                Assert.True(!context.Feedback.Any(feedback => feedback.Status == EconomyActionStatus.Rejected),
                    System.Text.Json.JsonSerializer.Serialize(new {context.Observation.Tick, context.Feedback,
                        Units = world.OwnUnitObservations.Select(u => new {u.DefinitionId, u.Position, u.PendingActionKind, u.Destination}),
                        Buildings = world.OwnStructureObservations.Select(b => new {b.DefinitionId, b.Position, b.State}) }));
                pendingSeen |= context.PendingActions.Count > 0;
                completed |= context.Observation.Sources.Single(source => source.Id == sourceId).ExtractorId != 0;
            }
        }, faction: faction, ticks: 801);
        Assert.True(pendingSeen);
        Assert.True(completed);
    }

    /// <summary>Bounded retries never turn a destroyed deployment vehicle into apparent success.</summary>
    [Fact]
    public void DestroyedDeploymentReleasesItsCommitmentWithAnExplicitReason()
    {
        var definitions = GameEconomyDefinitions.Capture();
        var adapter = new GameEconomyAdapter(1, definitions);
        int vehicle = definitions.Roles[BuildOrderRoles.ExtractorVehicle];
        Guid unitId = Guid.Empty;
        bool failureObserved = false;
        Run((world, commands) =>
        {
            int source = adapter.Observations.Identify(world.VisibleOilPatchObservations.First().Id);
            var context = adapter.Capture(world, new([]), new(0, [source]), 40);
            if (world.CurrentTick == 0)
            {
                unitId = world.OwnUnitObservations.Single(unit => unit.DefinitionId == vehicle).Id;
                var intent = new EconomyActionIntent(Guid.NewGuid(), new(EconomyActionKind.Deploy, vehicle, SourceId: source));
                Assert.Equal(EconomyActionStatus.Accepted, Assert.Single(adapter.Execute(world, commands, context, new([intent]))).Status);
            }
            else
            {
                Assert.Empty(context.PendingActions);
                var feedback = Assert.Single(context.Feedback, feedback => feedback.Status == EconomyActionStatus.Rejected);
                Assert.Contains("destroyed", feedback.Reason);
                failureObserved = true;
            }
        }, ticks: 41, beforeTick: match =>
        {
            if (match.CurrentTick == 39)
            {
                var unit = match.State.Map.Entities.OfType<GameCoreLib.Entity.MobileEntity>().Single(unit => unit.Id == unitId);
                new GameCoreLib.Combat.DamageResolver(match.State.Map).Apply(unit, int.MaxValue);
            }
        });
        Assert.True(failureObserved);
    }

    /// <summary>An accepted deployment remains pending when its previously observed source leaves visibility.</summary>
    [Fact]
    public void FogDoesNotCancelAnAcceptedDeployment()
    {
        var definitions = GameEconomyDefinitions.Capture();
        var adapter = new GameEconomyAdapter(1, definitions);
        int vehicle = definitions.Roles[BuildOrderRoles.ExtractorVehicle];
        Guid sourceId = Guid.Empty;
        bool hiddenPending = false;
        Run((world, commands) =>
        {
            if (world.CurrentTick == 0)
            {
                sourceId = world.VisibleOilPatchObservations.First().Id;
                int source = adapter.Observations.Identify(sourceId);
                var context = adapter.Capture(world, new([]), new(0, [source]), 40);
                var intent = new EconomyActionIntent(Guid.NewGuid(), new(EconomyActionKind.Deploy, vehicle, SourceId: source));
                Assert.Equal(EconomyActionStatus.Accepted, Assert.Single(adapter.Execute(world, commands, context, new([intent]))).Status);
            }
            else
            {
                Assert.DoesNotContain(world.VisibleOilPatchObservations, patch => patch.Id == sourceId);
                var context = adapter.Capture(world, new([]), new(0, []), 40);
                Assert.Single(context.PendingActions);
                Assert.DoesNotContain(context.Feedback, feedback => feedback.Status == EconomyActionStatus.Rejected);
                hiddenPending = true;
            }
        }, ticks: 41, fog: true,
        initialize: match => match.State.Map.Entities.OfType<Infantry>().First(unit => unit.OwnerId == 1).Position = FixedVector2.FromPixels(28 * 32, 22 * 32),
        beforeTick: match =>
        {
            if (match.CurrentTick != 39) return;
            foreach (var unit in match.State.Map.Entities.OfType<MobileEntity>().Where(unit => unit.OwnerId == 1))
                unit.Position = FixedVector2.FromPixels(3 * 32, 3 * 32);
            foreach (var building in match.State.Map.Entities.OfType<Building>().Where(building => building.OwnerId == 1))
                building.Position = FixedVector2.FromPixels(3 * 32, 3 * 32);
        });
        Assert.True(hiddenPending);
    }

    /// <summary>Hosts a probe through normal AI commands and fails on any contained host exception.</summary>
    private static void Run(Action<AiWorldView, AiCommandIssuer> action, int ticks,
        HeadlessStartingForce startingForce = HeadlessStartingForce.DeployedBase, GameSpriteFaction faction = GameSpriteFaction.Remnants,
        Action<HeadlessMatch>? initialize = null, Action<HeadlessMatch>? beforeTick = null, bool fog = false)
    {
        string id = Factory.Add(action);
        try
        {
            var episode = new EconomyHeadlessEpisode("adapter-probe", faction, 77, 5000, 30, SourceDistance: 12);
            var match = HeadlessMatch.Create(new(episode.CreateLevel(),
            [
                new HeadlessPlayerSetup(1, faction, 1, aiSelection: new(Factory.Id, id)),
                new HeadlessPlayerSetup(2, faction, 2),
            ]) { StartingForce = startingForce, Resources = 5000, FogOfWarMode = fog ? MultiplayerFogOfWarMode.LineOfSight : MultiplayerFogOfWarMode.Off });
            initialize?.Invoke(match);
            for (int tick = 0; tick < ticks; tick++)
            {
                beforeTick?.Invoke(match);
                match.AdvanceTick();
            }
            Assert.True(match.CreateResult().AiFailures.Count == 0, string.Join("\n", match.CreateResult().AiFailures.Select(failure => failure.Message)));
        }
        finally
        {
            Factory.Remove(id);
        }
    }

    /// <summary>Creates one independent delegate probe per test match.</summary>
    private sealed class ProbeFactory : IPlayerAiFactory
    {
        private readonly ConcurrentDictionary<string, Action<AiWorldView, AiCommandIssuer>> _actions = new();
        public string Id => "economy-adapter-test-probe";
        public string DisplayName => Id;

        /// <summary>Registers a per-match test callback.</summary>
        public string Add(Action<AiWorldView, AiCommandIssuer> action)
        {
            string id = Guid.NewGuid().ToString();
            _actions[id] = action;
            return id;
        }

        /// <summary>Releases the completed test callback.</summary>
        public void Remove(string id) => _actions.TryRemove(id, out _);

        /// <inheritdoc/>
        public IPlayerAi Create(AiPlayerSetup setup, string? configurationId) => new ProbeAi(setup.PlayerId, _actions[configurationId!]);
    }

    /// <summary>Runs assertions inside synchronous host decisions.</summary>
    private sealed class ProbeAi(int playerId, Action<AiWorldView, AiCommandIssuer> action) : IPlayerAi
    {
        public int PlayerId => playerId;
        public AiSkillProfile Profile => new(MultiplayerAiSkill.Normal, 40, 8);

        /// <inheritdoc/>
        public void Think(AiWorldView world, AiCommandIssuer commands) => action(world, commands);
    }
}
