using System.Text.Json;
using GameAi.AiBotNeon;
using GameAi.AiBotNeon.Air;
using GameAi.AiBotNeon.Strategy;
using GameAi.BuildOrder;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;

namespace NeonComparison;

/// <summary>Observes transport transitions and strategy inputs without changing orders or bot state.</summary>
internal sealed class MissionDiagnosticPlayer(NeonPlayerAi player, string path)
    : IPlayerAi, IAiStateSource, IPersistentPlayerAi
{
    private bool _incomeReported;
    /// <inheritdoc/>
    public int PlayerId => player.PlayerId;

    /// <inheritdoc/>
    public AiSkillProfile Profile => player.Profile;

    /// <inheritdoc/>
    public void Prepare(AiWorldView world) => player.Prepare(world);

    /// <inheritdoc/>
    public IReadOnlyList<AiStateEntry> DescribeState() => player.DescribeState();

    /// <inheritdoc/>
    public string SaveState() => player.SaveState();

    /// <inheritdoc/>
    public void RestoreState(string state) => player.RestoreState(state);

    /// <inheritdoc/>
    public void Think(AiWorldView world, AiCommandIssuer commands)
    {
        if (!_incomeReported && world.CurrentTick >= 71900)
        {
            _incomeReported = true;
            RecordIncomeState(world);
        }
        var manager = player.Commander.Managers.OfType<AirMissionManager>().FirstOrDefault();
        var previous = manager?.Transport;
        var before = Capture(world, previous);
        player.Think(world, commands);
        var current = manager?.Transport;
        var after = Capture(world, current);
        if (before?.Phase == after?.Phase && before?.Aborted == after?.Aborted &&
            before?.Delivered == after?.Delivered && ReferenceEquals(previous, current)) return;

        string line = JsonSerializer.Serialize(new
        {
            tick = world.CurrentTick, before, after,
            endedAborted = current is null ? previous?.Aborted : null,
            endedDelivered = current is null ? previous?.Delivered : null,
            endedReturned = current is null ? previous?.Returned : null,
        });
        File.AppendAllText(path, line + Environment.NewLine);
    }

    /// <summary>Recomputes the strategy's source interpretation with a detached observer near minute sixty.</summary>
    private void RecordIncomeState(AiWorldView world)
    {
        var definitions = GameEconomyDefinitions.Capture(world.Faction);
        var observation = new GameStrategyObservation().Capture(world, definitions);
        int extractor = definitions.Roles[BuildOrderRoles.OilExtractor];
        string line = JsonSerializer.Serialize(new
        {
            kind = "incomeDiagnostic", tick = world.CurrentTick,
            activeSources = observation.ActiveSources, hasIncomeChain = observation.HasIncomeChain(definitions),
            sources = observation.Sources.Where(source => source.Own),
            extractors = world.OwnStructureObservations.Where(building => building.DefinitionId == extractor)
                .Select(building => new { building.Id, building.OilContent }),
            candidates = StrategyCandidates.Create(observation, definitions).Select(choice => choice.Kind.ToString()),
        });
        File.AppendAllText(path, line + Environment.NewLine);
    }

    /// <summary>Captures only facts visible to the player before the next simulation tick.</summary>
    private static TransportObservation? Capture(AiWorldView world, AirTransportMission? mission)
    {
        if (mission is null) return null;
        var carrier = world.OwnUnitObservations.FirstOrDefault(unit => unit.Id == mission.Carrier);
        var target = world.VisibleEnemyStructureObservations.FirstOrDefault(building => building.Id == mission.Target);
        int surviving = world.OwnUnitObservations.Count(unit => mission.Passengers.Contains(unit.Id));
        return new(mission.Phase.ToString(), mission.Target, target is not null, mission.Carrier,
            carrier?.HitPoints, carrier?.MaximumHitPoints, world.CurrentTick - mission.Since,
            surviving, carrier is null ? null : world.Transport.GetState(carrier.Id)?.UsedCapacity,
            mission.Aborted, mission.Delivered);
    }

    /// <summary>Stores detached observations for attributing a transport transition.</summary>
    private sealed record TransportObservation(string Phase, Guid Target, bool TargetVisible, Guid Carrier,
        int? CarrierHealth, int? CarrierMaximumHealth, int PhaseAgeTicks, int SurvivingPassengers,
        int? UsedCapacity, bool Aborted, int Delivered);
}
