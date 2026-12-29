using GameAi.AiBotNeon.Combat;
using GameCoreLib;
using GameCoreLib.Ai;
using GameCoreLib.Numerics;

namespace GameAi.AiBotNeon.Air;

/// <summary>Runs one small synchronized raid and measures only witnessed damage and own losses.</summary>
public sealed class AirRaidMission
{
    /// <summary>The explicitly reserved aircraft.</summary>
    public Guid[] Members { get; set; } = [];
    /// <summary>The visible enemy selected by the neural combat scorer.</summary>
    public Guid Target { get; set; }
    /// <summary>The last known target position.</summary>
    public FixedVector2 Destination { get; set; }
    /// <summary>The observed building anchor, distinct from the nearby flight approach.</summary>
    public FixedVector2 TargetPosition { get; set; }
    /// <summary>The staging and return landing site.</summary>
    public FixedVector2 Home { get; set; }
    /// <summary>The optional outbound detour.</summary>
    public FixedVector2 Lane { get; set; }
    /// <summary>The current bounded phase.</summary>
    public AirRaidPhase Phase { get; set; }
    /// <summary>The start tick of the current phase.</summary>
    public int Since { get; set; }
    /// <summary>The observed target health at departure.</summary>
    public int InitialTargetHealth { get; set; }
    /// <summary>The lowest witnessed target health, without interpreting fog disappearance as destruction.</summary>
    public int TargetHealth { get; set; }
    /// <summary>The total own hit points at departure.</summary>
    public int InitialHealth { get; set; }
    /// <summary>The latest total hit points of surviving members.</summary>
    public int RemainingHealth { get; set; }
    /// <summary>The bounded online feedback context.</summary>
    public string Context { get; set; } = "";
    /// <summary>The most recent permitted target sighting, retained across mission phases and saves.</summary>
    public int LastSeenTick { get; set; }
    /// <summary>Whether danger, missing information or a timeout ended the attack prematurely.</summary>
    public bool Aborted { get; set; }

    /// <summary>Advances the raid, retaining ownership through retreat and timing out every phase.</summary>
    public bool Advance(AiWorldView world, AiCommandIssuer commands, Func<Guid, bool> reserved)
    {
        var units = world.OwnUnitObservations.Where(unit => Members.Contains(unit.Id) && !reserved(unit.Id)).ToArray();
        RemainingHealth = units.Sum(unit => unit.HitPoints);
        if (units.Length == 0) { Aborted = true; return true; }
        var target = world.VisibleEnemyStructureObservations.FirstOrDefault(building => building.Id == Target);
        if (target is not null)
        {
            TargetHealth = Math.Min(TargetHealth, target.HitPoints);
            LastSeenTick = world.CurrentTick;
            TargetPosition = target.Position;
        }
        if (world.ObservedDestroyedEntityIds.Contains(Target)) TargetHealth = 0;
        bool timeout = world.CurrentTick - Since > (Phase == AirRaidPhase.Attacking ? 90 : 60) * GameRules.TicksPerSecond;
        if (Phase != AirRaidPhase.Returning && (AirTargetMemory.Expired(world, Target, TargetPosition, LastSeenTick) || timeout || units.Length < Members.Length ||
            units.Any(unit => CombatStrength.HealthFraction(unit) < 0.5 ||
                !AirMissionPlanner.SafeFlight(world, unit.Position, Phase switch
                {
                    AirRaidPhase.Gathering => Home,
                    AirRaidPhase.Outbound => Lane,
                    _ => Destination,
                }))))
        {
            Aborted = TargetHealth > 0;
            Phase = AirRaidPhase.Returning;
            Since = world.CurrentTick;
        }

        switch (Phase)
        {
            case AirRaidPhase.Gathering:
                AirMissionOrders.Move(commands, units, Home);
                if (units.All(unit => CombatCandidates.Distance(unit.Position, Home) <= 5))
                {
                    Phase = AirRaidPhase.Outbound;
                    Since = world.CurrentTick;
                }
                break;
            case AirRaidPhase.Outbound:
                AirMissionOrders.Move(commands, units, Lane);
                if (units.All(unit => CombatCandidates.Distance(unit.Position, Lane) <= 5))
                {
                    if (Lane != Destination) Lane = Destination;
                    else { Phase = AirRaidPhase.Attacking; Since = world.CurrentTick; }
                }
                break;
            case AirRaidPhase.Attacking:
                if (target is null)
                {
                    AirMissionOrders.Move(commands, units, Destination);
                    break;
                }
                if (!AirMissionOrders.Attack(world, commands, units, Target))
                {
                    Aborted = true;
                    Phase = AirRaidPhase.Returning;
                    Since = world.CurrentTick;
                }
                break;
            case AirRaidPhase.Returning:
                if (units.All(unit => CombatCandidates.Distance(unit.Position, Home) <= 5 && unit.TargetEntityId is null)) return true;
                var lane = AirMissionPlanner.Lane(world, units[0].Position, Home) ?? Home;
                bool returning = AirMissionOrders.Move(commands, units, lane);
                // Movement remains a safe return order after ownership is released on a blocked return.
                if (returning && world.CurrentTick - Since > 90 * GameRules.TicksPerSecond) return true;
                break;
        }
        return false;
    }
}

/// <summary>The ordered stages of a single aircraft raid.</summary>
public enum AirRaidPhase
{
    /// <summary>The aircraft form a group near home.</summary>
    Gathering,
    /// <summary>The complete group flies over a checked lane.</summary>
    Outbound,
    /// <summary>The group attacks one observed target.</summary>
    Attacking,
    /// <summary>The surviving aircraft return before being released.</summary>
    Returning,
}
