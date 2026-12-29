using GameAi.AiBotNeon.Combat;
using GameCoreLib.Ai;
using GameCoreLib.Numerics;

namespace GameAi.AiBotNeon.Air;

/// <summary>Submits idempotent movement and legal attacks without consuming an exhausted command budget.</summary>
internal static class AirMissionOrders
{
    /// <summary>Moves only members lacking the current destination, including members with an old attack order.</summary>
    internal static bool Move(AiCommandIssuer commands, IEnumerable<AiMobileObservation> units, FixedVector2 destination)
    {
        var ids = units.Where(unit => unit.TargetEntityId is not null ||
            CombatCandidates.Distance(unit.Position, destination) > 2 &&
            (CombatCandidates.Distance(unit.Destination, destination) > 1 || unit.BlockedMovementTicks > 100))
            .Select(unit => unit.Id).ToArray();
        return ids.Length == 0 || commands.RemainingBudget > 0 && commands.MoveGroup(ids, destination).RejectedCount == 0;
    }

    /// <summary>Attacks only with members whose current legal target differs from the requested one.</summary>
    internal static bool Attack(AiWorldView world, AiCommandIssuer commands, IEnumerable<AiMobileObservation> units, Guid target)
    {
        var eligible = units.Where(unit => world.Spatial.EvaluateAttack(unit.Id, target).CanIssueOrder).ToArray();
        if (eligible.Length == 0) return false;
        var pending = eligible.Where(unit => unit.TargetEntityId != target).Select(unit => unit.Id).ToArray();
        return pending.Length == 0 || commands.RemainingBudget > 0 && commands.AttackGroup(pending, target).RejectedCount == 0;
    }
}
