using GameAi.AiBotNeon.Combat;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Entity;
using GameCoreLib.Numerics;

namespace GameAi.AiBotNeon.Air;

/// <summary>Loads one capacity-bounded group, delivers it, orders its attack and returns the carrier.</summary>
public sealed class AirTransportMission
{
    /// <summary>The single reserved transport aircraft.</summary>
    public Guid Carrier { get; set; }
    /// <summary>The assigned passengers; capacity is reserved before any boarding commands.</summary>
    public Guid[] Passengers { get; set; } = [];
    /// <summary>The enemy building the delivered group should attack.</summary>
    public Guid Target { get; set; }
    /// <summary>The last observed enemy position, used only for reconnaissance and movement while hidden.</summary>
    public FixedVector2 TargetPosition { get; set; }
    /// <summary>The tick of the last permitted sighting.</summary>
    public int LastSeenTick { get; set; }
    /// <summary>The loading and return site.</summary>
    public FixedVector2 Home { get; set; }
    /// <summary>The checked destination landing site.</summary>
    public FixedVector2 Landing { get; set; }
    /// <summary>The current outbound waypoint.</summary>
    public FixedVector2 Lane { get; set; }
    /// <summary>The current mission phase.</summary>
    public AirTransportPhase Phase { get; set; }
    /// <summary>The current phase's start tick.</summary>
    public int Since { get; set; }
    /// <summary>Whether the mission is returning without completing the intended delivery.</summary>
    public bool Aborted { get; set; }
    /// <summary>The number of living passengers successfully delivered.</summary>
    public int Delivered { get; set; }
    /// <summary>Whether the surviving carrier completed its return.</summary>
    public bool Returned { get; set; }
    /// <summary>The bounded learning context for this route type and target role.</summary>
    public string Context { get; set; } = "";

    /// <summary>Replace pending boarding actions with a move in place. StopMovement preserves entity actions.</summary>
    private bool CancelBoarding(AiCommandIssuer commands, AiMobileObservation[] cargo)
    {
        bool pending = false;
        foreach (var unit in cargo)
        {
            if (unit.ContainerEntityId is not null || unit.TargetEntityId != Carrier) continue;
            pending = true;
            if (commands.RemainingBudget > 0) commands.Move(unit.Id, unit.Position);
        }
        return pending;
    }

    /// <summary>Advances only after observing actual loading, landing and unloading in the simulation.</summary>
    public bool Advance(AiWorldView world, AiCommandIssuer commands, Func<Guid, bool> reserved)
    {
        var carrier = world.OwnUnitObservations.FirstOrDefault(unit => unit.Id == Carrier);
        if (carrier is null || reserved(Carrier)) { Aborted = true; return true; }
        var cargo = world.OwnUnitObservations.Where(unit => Passengers.Contains(unit.Id) && !reserved(unit.Id)).ToArray();
        var state = world.Transport.GetState(Carrier)!;
        var target = world.VisibleEnemyStructureObservations.FirstOrDefault(building => building.Id == Target);
        if (target is not null) { LastSeenTick = world.CurrentTick; TargetPosition = target.Position; }
        bool returning = Phase == AirTransportPhase.Returning;
        bool unsafeDrop = !AirMissionPlanner.SafeFlight(world, Landing, Landing) || AirMissionPlanner.GroundThreat(world, Landing) ||
            Phase == AirTransportPhase.Flying && !AirMissionPlanner.SafeFlight(world, carrier.Position, Lane);
        bool expired = world.CurrentTick - Since > 60 * GameRules.TicksPerSecond;
        if (!returning && (AirTargetMemory.Expired(world, Target, TargetPosition, LastSeenTick) || unsafeDrop || CombatStrength.HealthFraction(carrier) < 0.55 ||
            cargo.Length == 0 || expired && Phase != AirTransportPhase.Loading))
        {
            Aborted = true;
            Change(AirTransportPhase.Returning, world.CurrentTick);
        }

        switch (Phase)
        {
            case AirTransportPhase.Gathering:
                AirMissionOrders.Move(commands, [carrier], Home);
                if (CombatCandidates.Distance(carrier.Position, Home) <= 3 && carrier.FlightState == AircraftFlightState.Parked)
                    Change(AirTransportPhase.Loading, world.CurrentTick);
                break;
            case AirTransportPhase.Loading:
                if (expired)
                {
                    var aboard = cargo.Where(unit => unit.ContainerEntityId == Carrier).ToArray();
                    if (aboard.Length * 2 < Passengers.Length || world.CurrentTick - Since > 65 * GameRules.TicksPerSecond)
                    {
                        Aborted = true;
                        Change(AirTransportPhase.Returning, world.CurrentTick);
                        goto case AirTransportPhase.Returning;
                    }

                    // Wait for observed cancellation before releasing stragglers to other managers.
                    if (CancelBoarding(commands, cargo)) break;
                    Passengers = aboard.Select(unit => unit.Id).ToArray();
                    cargo = aboard;
                }
                if (cargo.All(unit => unit.ContainerEntityId == Carrier))
                {
                    var lane = AirMissionPlanner.Lane(world, carrier.Position, Landing);
                    if (lane is null) { Aborted = true; Change(AirTransportPhase.Returning, world.CurrentTick); }
                    else { Lane = lane.Value; Change(AirTransportPhase.Flying, world.CurrentTick); }
                    break;
                }
                var boarding = cargo.Where(unit => unit.ContainerEntityId is null && unit.TargetEntityId != Carrier &&
                    world.Transport.EvaluateBoarding(unit.Id, Carrier) == AiTransportBoardingStatus.CanBoard).Select(unit => unit.Id).ToArray();
                if (boarding.Length > 0 && commands.RemainingBudget > 0) commands.EnterTransportGroup(boarding, Carrier);
                break;
            case AirTransportPhase.Flying:
                AirMissionOrders.Move(commands, [carrier], Lane);
                if (CombatCandidates.Distance(carrier.Position, Lane) <= 2)
                {
                    if (Lane != Landing) Lane = Landing;
                    else Change(AirTransportPhase.Landing, world.CurrentTick);
                }
                break;
            case AirTransportPhase.Landing:
                if (world.Spatial.EvaluateLandingSite(carrier.DefinitionId, AiGeometry.GetCell(Landing), Carrier) != AiLandingSiteStatus.CanLand)
                {
                    Aborted = true;
                    Change(AirTransportPhase.Returning, world.CurrentTick);
                    break;
                }
                if (state.PassengerIds.Count > 0 && !carrier.IsUnloadRequested && commands.RemainingBudget > 0)
                    commands.UnloadTransport(Carrier);
                if (carrier.FlightState == AircraftFlightState.Parked) Change(AirTransportPhase.Unloading, world.CurrentTick);
                break;
            case AirTransportPhase.Unloading:
                if (state.UsedCapacity > 0)
                {
                    if (state.PassengerIds.Count > 0 && !carrier.IsUnloadRequested && commands.RemainingBudget > 0)
                        commands.UnloadTransport(Carrier);
                    break;
                }
                Delivered = cargo.Length;
                if (target is not null && !AirMissionOrders.Attack(world, commands, cargo, Target) && commands.RemainingBudget == 0) break;
                if (target is null && !AirMissionOrders.Move(commands, cargo, TargetPosition) && commands.RemainingBudget == 0) break;
                Change(AirTransportPhase.Returning, world.CurrentTick);
                break;
            case AirTransportPhase.Returning:
                bool waiting = CancelBoarding(commands, cargo);
                if (world.Spatial.EvaluateLandingSite(carrier.DefinitionId, AiGeometry.GetCell(Home), Carrier) == AiLandingSiteStatus.CannotLand ||
                    world.CurrentTick - Since > 90 * GameRules.TicksPerSecond)
                {
                    var fallback = AirMissionPlanner.Landing(world, carrier.DefinitionId, carrier.Position, Carrier);
                    if (fallback is not null) Home = fallback.Value;
                }
                if (CombatCandidates.Distance(carrier.Position, Home) > 3)
                {
                    AirMissionOrders.Move(commands, [carrier], AirMissionPlanner.Lane(world, carrier.Position, Home) ?? Home);
                    break;
                }
                if (state.UsedCapacity > 0 || carrier.FlightState != AircraftFlightState.Parked)
                {
                    if (state.PassengerIds.Count > 0 && !carrier.IsUnloadRequested && commands.RemainingBudget > 0)
                        commands.UnloadTransport(Carrier);
                    break;
                }
                if (waiting) break;
                Returned = true;
                return true;
        }
        return false;
    }

    /// <summary>Starts a new observation timeout only when the phase actually changes.</summary>
    private void Change(AirTransportPhase phase, int tick) { Phase = phase; Since = tick; }
}

/// <summary>The observable stages of a ground-unit airlift.</summary>
public enum AirTransportPhase
{
    /// <summary>The aircraft parks at the loading site.</summary>
    Gathering,
    /// <summary>Assigned passengers board within the reserved capacity.</summary>
    Loading,
    /// <summary>The loaded aircraft follows its checked lane.</summary>
    Flying,
    /// <summary>The aircraft lands before transferring passengers.</summary>
    Landing,
    /// <summary>The delivered group disembarks and receives its attack order.</summary>
    Unloading,
    /// <summary>The carrier returns, unloading any aborted cargo before release.</summary>
    Returning,
}
