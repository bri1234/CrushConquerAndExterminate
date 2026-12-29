using System.Text.Json;
using GameAi.EconomyModel.Game;

namespace GameAi.AiBotNeon.Air;

/// <summary>Persists reservations, mission phases, cooldowns and independent outcome memory.</summary>
public sealed partial class AirMissionManager
{
    /// <summary>Captures detached state in deterministic order, without retaining world queries.</summary>
    public override JsonElement SaveState() => AiStateJson.Write(new State(Raid, Transport, _claimed.Order().ToArray(),
        _nextPlan, _raidAfter, _transportAfter, _raidProduct, _transportProduct, CompletedRaids, CompletedTransports,
        DeliveredUnits, Experience.SaveState()));

    /// <summary>Restores the bounded mission contract before the next ordinary decision.</summary>
    public override void RestoreState(JsonElement state)
    {
        var saved = AiStateJson.Read<State>(state);
        if (saved.Claimed is null || saved.Claimed.Length > 11 || saved.NextPlan < 0 || saved.RaidAfter < 0 || saved.TransportAfter < 0 ||
            saved.CompletedRaids < 0 || saved.CompletedTransports < 0 || saved.DeliveredUnits < 0 ||
            saved.Raid is { } raid && (raid.Members is null || raid.Members.Length is < 1 or > 4 || !Enum.IsDefined(raid.Phase) || raid.Since < 0) ||
            saved.Transport is { } transport && (transport.Passengers is null || transport.Passengers.Length is < 1 or > 6 ||
                !Enum.IsDefined(transport.Phase) || transport.Since < 0)) throw new InvalidDataException("Invalid Neon air mission state.");
        Raid = saved.Raid;
        Transport = saved.Transport;
        _claimed.Clear();
        _claimed.UnionWith(saved.Claimed);
        _nextPlan = saved.NextPlan;
        _raidAfter = saved.RaidAfter;
        _transportAfter = saved.TransportAfter;
        _raidProduct = saved.RaidProduct;
        _transportProduct = saved.TransportProduct;
        CompletedRaids = saved.CompletedRaids;
        CompletedTransports = saved.CompletedTransports;
        DeliveredUnits = saved.DeliveredUnits;
        Experience.RestoreState(saved.Experience);
    }

    /// <summary>The complete host-only air controller snapshot.</summary>
    private sealed record State(AirRaidMission? Raid, AirTransportMission? Transport, Guid[] Claimed, int NextPlan,
        int RaidAfter, int TransportAfter, int? RaidProduct, int? TransportProduct, int CompletedRaids,
        int CompletedTransports, int DeliveredUnits, JsonElement Experience);
}
