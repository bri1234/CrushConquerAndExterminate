using System.Security.Cryptography;
using System.Text.Json;
using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Models;
using GameAi.AiBotNeon.Placement;
using GameAi.AiBotNeon.Managers.Opening;
using GameAi.AiBotNeon.Managers.Economy;
using GameAi.AiBotNeon.Managers.Demand;
using GameAi.BuildOrder;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;

namespace GameAi.EconomyModel.TrainingApp.Placement;

/// <summary>Runs actual mobile openings, transport and supported factory construction through the normal lifecycle.</summary>
internal sealed class PlacementScenario : IPlayerAiFactory
{
    private NeonModelBundle _bundle = null!;
    private bool _teacher;
    private Action<IReadOnlyList<PlacementChoice>, int>? _observer;
    public string Id { get; } = "neon-placement-" + Guid.NewGuid().ToString("N");
    public string DisplayName => "Neon placement training";
    /// <summary>Registers a private normal-cost training factory.</summary>
    internal PlacementScenario() => PlayerAiCatalog.Register(this);
    /// <inheritdoc/>
    public IPlayerAi Create(AiPlayerSetup setup, string? configurationId)
    {
        var player = (NeonPlayerAi)new NeonPlayerAiFactory(_bundle).Create(setup, configurationId);
        var placement = player.Commander.Managers.OfType<OpeningManager>().Single().Placement!;
        placement.TrainingPolicy = _teacher ? PlacementTeacher.Select : null;
        player.SetOnlineLearning(false);
        placement.DecisionObserver = _observer;
        return player;
    }

    /// <summary>Measures actual income, construction and released units; hashes every neural spatial decision.</summary>
    internal PlacementResult Run(PlacementEpisode episode, PlacementConfiguration config, NeonModelBundle bundle,
        bool teacher, List<RankingImitationSample>? samples, CancellationToken token)
    {
        _bundle = bundle;
        _teacher = teacher;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var alternatives = new Dictionary<string, int>();
        _observer = (choices, selected) =>
        {
            hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(new { choices, selected }, new JsonSerializerOptions { IncludeFields = true }));
            if (choices.Count(choice => choice.Anchor is not null) >= 2)
                alternatives[choices[0].Kind.ToString()] = alternatives.GetValueOrDefault(choices[0].Kind.ToString()) + 1;
            if (samples is not null && choices.Count > 1)
                samples.Add(new(choices.Select(choice => choice.Features), PlacementTeacher.Select(choices)));
        };
        int size = 112 + episode.MapFamily * 8, far = size - 24;
        var level = new GameLevel(new GameMap(size, size));
        foreach (int start in new[] { 24, far })
        {
            level.AddStartPosition(new StartPosition { PosX = start * 32, PosY = start * 32 });
            int direction = start == 24 ? 1 : -1;
            foreach (int offset in new[] { 8, 14 })
                level.Map.AddEntity(new OilPatch(FixedVector2.FromPixels((start + direction * offset) * 32,
                    (start + direction * (4 + episode.MapFamily)) * 32), 0, 16,
                    new Guid(episode.Seed, (short)start, (short)offset, new byte[8])));
        }
        var match = HeadlessMatch.Create(new HeadlessMatchSetup(level,
            [new HeadlessPlayerSetup(1, episode.Faction, 1, aiSelection: new(Id)), new HeadlessPlayerSetup(2, episode.Faction, 2)])
        {
            Resources = config.InitialResources, RandomSeed = episode.Seed, StartingForce = HeadlessStartingForce.Standard,
            FogOfWarMode = episode.Fog ? MultiplayerFogOfWarMode.LineOfSight : MultiplayerFogOfWarMode.Off,
            StartPositionIndices = new Dictionary<int, int> { [1] = episode.Swapped ? 1 : 0, [2] = episode.Swapped ? 0 : 1 },
        });
        var player = (NeonPlayerAi)match.ComputerPlayers.Single();
        var opening = player.Commander.Managers.OfType<OpeningManager>().Single();
        var economy = player.Commander.Managers.OfType<EconomyManager>().Single();
        var feedback = new List<object>();
        economy.DecisionObserver = (context, _, _) =>
        {
            foreach (var item in context.Feedback.Where(item => item.Status == EconomyActionStatus.Rejected))
                feedback.Add(new { context.Observation.Tick, Item = item });
        };
        var account = match.State.Production.Players[1];
        if (account.ProductionCostPercent != 100 || account.ProductionTimePercent != 100) throw new InvalidOperationException("NN6 requires normal factors.");
        var definitions = GameEconomyDefinitions.Capture(episode.Faction);
        int infantry = definitions.Roles[BuildOrderRoles.InfantryType1], vehicle = definitions.Roles[BuildOrderRoles.VehicleType1];
        int infantryFactory = definitions.Roles[BuildOrderRoles.InfantryFactory], vehicleFactory = definitions.Roles[BuildOrderRoles.VehicleFactory];
        int? firstIncome = null, completedOpening = null;
        bool published = false;
        var released = new HashSet<Guid>();
        var factories = new HashSet<int>();
        int maximumBlockedTankers = 0;
        object? firstTrafficFailure = null;
        while (!match.IsComplete && match.CurrentTick < config.MaximumTicks)
        {
            token.ThrowIfCancellationRequested();
            // A declared capability exercise requests both factory types after autonomous bootstrap.
            // The other start assignment retains automatic strategy for the entire run.
            if (episode.Swapped && firstIncome is not null && !published)
            {
                player.Commander.Managers.OfType<DemandManager>().Single().Publish(new EconomyDemand([
                    new EconomyUnitGoal(new Guid(1, 0, 0, new byte[8]), infantry, 8),
                    new EconomyUnitGoal(new Guid(2, 0, 0, new byte[8]), vehicle, 2)]));
                published = true;
            }
            match.AdvanceTick();
            if (account.EarnedResources > 0) firstIncome ??= match.CurrentTick;
            if (opening.IsCompleted) completedOpening ??= match.CurrentTick;
            foreach (var building in match.State.Map.Entities.OfType<Building>().Where(building => building.OwnerId == 1 && building.State == StructureState.Operational))
                factories.Add(building.DefinitionId);
            foreach (var unit in match.State.Map.Entities.OfType<MobileEntity>().Where(unit => unit.OwnerId == 1 && !unit.IsLeavingProducer &&
                (unit.DefinitionId == infantry || unit.DefinitionId == vehicle))) released.Add(unit.Id);
            maximumBlockedTankers = Math.Max(maximumBlockedTankers, match.State.Map.Entities.OfType<Vehicle>()
                .Where(unit => unit.OwnerId == 1 && unit.IsTanker).Select(unit => unit.BlockedMovementTicks).DefaultIfEmpty(0).Max());
            if (maximumBlockedTankers >= 600 && firstTrafficFailure is null)
                firstTrafficFailure = new { Tick = match.CurrentTick, OtherUnits = match.State.Map.Entities.OfType<MobileEntity>().Where(u => u.OwnerId == 1).Select(u => new { u.Id, u.DefinitionId, u.Position, u.Destination, u.TargetEntityId, u.PendingActionKind, u.BlockedMovementTicks, u.IsLeavingProducer }).ToArray(), Tankers = match.State.Map.Entities.OfType<Vehicle>()
                    .Where(unit => unit.OwnerId == 1 && unit.IsTanker).Select(unit => new { unit.Id, unit.Position, unit.Destination,
                        unit.TankerState, unit.TankContent, unit.BlockedMovementTicks, unit.AutomaticOilExtractorId, unit.AutomaticPowerStationId }).ToArray() };
        }
        var result = match.CreateResult();
        bool passed = result.AiFailures.Count == 0 && completedOpening is not null && firstIncome is not null &&
            account.EarnedResources > 100 && factories.Contains(infantryFactory) && (!episode.Swapped || factories.Contains(vehicleFactory)) &&
            released.Count >= 6 && maximumBlockedTankers < 600 && economy.RejectedActions == 0 && alternatives.GetValueOrDefault("Opening") > 0 &&
            alternatives.GetValueOrDefault("Building") > 0 && alternatives.GetValueOrDefault("Rally") > 0;
        return new(episode, result, completedOpening, firstIncome, account.EarnedResources, released.Count,
            factories.Order().ToArray(), economy.RejectedActions, maximumBlockedTankers, alternatives,
            Convert.ToHexString(hash.GetHashAndReset()), passed ? null : JsonSerializer.Serialize(new { firstTrafficFailure, feedback, State = player.DescribeState(), Own = match.State.Map.Entities.OfType<MobileEntity>().Where(unit => unit.OwnerId == 1).Select(unit => new { unit.DefinitionId, unit.Position, unit.TargetEntityId, unit.PendingActionKind, unit.BlockedMovementTicks }), Structures = match.State.Map.Entities.OfType<Building>().Where(b => b.OwnerId == 1).Select(b => new { b.DefinitionId, b.Position, b.State }) }, new JsonSerializerOptions { IncludeFields = true }), passed);
    }
}

/// <summary>Actual execution metrics and deterministic identities for one registered placement case.</summary>
internal sealed record PlacementResult(PlacementEpisode Episode, HeadlessMatchResult Match, int? OpeningTick,
    int? FirstIncomeTick, long Income, int ReleasedUnits, int[] Buildings, int EconomyRejections, int MaximumBlockedTankerTicks,
    IReadOnlyDictionary<string, int> Alternatives, string Decisions, string? Diagnostic, bool Passed);

