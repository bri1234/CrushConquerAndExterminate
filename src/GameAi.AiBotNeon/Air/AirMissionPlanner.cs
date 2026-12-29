using GameAi.AiBotNeon.Combat;
using GameAi.AiBotNeon.Composition;
using GameAi.AiBotNeon.Planning;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Combat;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotNeon.Air;

/// <summary>Finds bounded, fog-safe flight lanes and useful drops using existing spatial queries.</summary>
public static class AirMissionPlanner
{
    /// <summary>Checks the whole straight flight segment against currently observed anti-air ranges.</summary>
    public static bool SafeFlight(AiWorldView world, FixedVector2 start, FixedVector2 end)
    {
        var a = AiGeometry.GetCell(start);
        var b = AiGeometry.GetCell(end);
        double dx = b.X - a.X, dy = b.Y - a.Y;
        foreach (var enemy in world.VisibleEnemyUnitObservations.Cast<IAiObservation>().Concat(world.VisibleEnemyStructureObservations))
        {
            var combat = CombatStrength.Definition(enemy);
            if (combat is null || !combat.HasUsableRange || !combat.WeaponIds.Select(WeaponCatalog.Get).Any(weapon =>
                (weapon.Flags.HasFlag(WeaponFlags.CanTargetAir) || weapon.Flags.HasFlag(WeaponFlags.AirTargetsOnly)) &&
                AiCombatBalance.Current.GetBaseDamage(weapon.WeaponId, DamageClass.Aircraft) > 0)) continue;
            var point = AiGeometry.GetCell(enemy.Position);
            double t = Math.Clamp(((point.X - a.X) * dx + (point.Y - a.Y) * dy) / Math.Max(1, dx * dx + dy * dy), 0, 1);
            double x = point.X - a.X - t * dx, y = point.Y - a.Y - t * dy;
            double radius = combat.MaximumRangeInPixels / 32.0 + 4;
            if (x * x + y * y <= radius * radius) return false;
        }
        return true;
    }

    /// <summary>Tries the direct flight and eight deterministic single-waypoint detours.</summary>
    public static FixedVector2? Lane(AiWorldView world, FixedVector2 start, FixedVector2 end)
    {
        if (SafeFlight(world, start, end)) return end;
        var a = AiGeometry.GetCell(start);
        var b = AiGeometry.GetCell(end);
        foreach (int offset in new[] { 12, 24 })
            foreach (var direction in Directions)
            {
                var tile = new Point((a.X + b.X) / 2 + direction.X * offset, (a.Y + b.Y) / 2 + direction.Y * offset);
                if (!world.MapView.IsInside(tile.X, tile.Y)) continue;
                var point = AiGeometry.GetPosition(tile);
                if (SafeFlight(world, start, point) && SafeFlight(world, point, end)) return point;
            }
        return null;
    }

    /// <summary>Finds a visible landing site clear of structures, ground threats and known anti-air.</summary>
    public static FixedVector2? Landing(AiWorldView world, int aircraft, FixedVector2 center, Guid? carrier = null)
    {
        foreach (var tile in Sites(center))
        {
            var point = AiGeometry.GetPosition(tile);
            if (world.Spatial.EvaluateLandingSite(aircraft, tile, carrier) != AiLandingSiteStatus.CanLand ||
                !SafeFlight(world, point, point) || GroundThreat(world, point)) continue;
            if (world.OwnStructureObservations.Any(building => CombatCandidates.Distance(building.Position, point) < 6)) continue;
            return point;
        }
        return null;
    }

    /// <summary>Rejects drops close to armed ground defenders, including enemy structures.</summary>
    public static bool GroundThreat(AiWorldView world, FixedVector2 point) =>
        world.VisibleEnemyUnitObservations.Cast<IAiObservation>().Concat(world.VisibleEnemyStructureObservations)
            .Any(enemy => CombatStrength.Power(enemy) > 0 && CombatCandidates.Distance(enemy.Position, point) <
                Math.Max(10, (CombatStrength.Definition(enemy)?.MaximumRangeInPixels ?? 0) / 32.0 + 4));

    /// <summary>Finds a drop only when a complete ground route is absent or substantially longer than flight.</summary>
    public static AirDropPlan? Drop(AiWorldView world, int aircraft, AiMobileObservation passenger, AiStructureObservation target)
    {
        double distance = CombatCandidates.Distance(passenger.Position, target.Position);
        if (distance < 24) return null;

        // A remote landing site may be across a barrier even when the target is on our side.
        var approaches = CombatCandidates.ApproachCells(world, passenger, target.Position).ToArray();
        var costs = world.Spatial.FindPathCosts(passenger.DefinitionId, AiGeometry.GetCell(passenger.Position),
            RouteEvidence.DetourThreshold(distance), approaches);
        if (costs.Any(cost => cost.HasValue)) return null;

        foreach (var tile in Sites(target.Position).Skip(1))
        {
            var landing = AiGeometry.GetPosition(tile);
            if (world.Spatial.EvaluateLandingSite(aircraft, tile) != AiLandingSiteStatus.CanLand ||
                GroundThreat(world, landing) || !SafeFlight(world, landing, landing)) continue;
            // The dropped unit must actually reach a firing approach on the destination landmass.
            if (!CanAttackFrom(world, passenger, landing, target.Position)) continue;
            var ground = world.Spatial.FindPathCost(passenger.DefinitionId, AiGeometry.GetCell(passenger.Position), tile, 16384);
            double direct = CombatCandidates.Distance(passenger.Position, landing);
            bool blocked = ground.Status == AiSpatialQueryStatus.Unreachable;
            // A distant, observed landing zone is useful even when fog prevents proving ground connectivity.
            // Unknown terrain is not recorded as a confirmed barrier; budget exhaustion never justifies a flight.
            bool noKnownConnection = ground.Status == AiSpatialQueryStatus.Unknown && direct >= 32;
            if (!blocked && !noKnownConnection && !(ground.Status == AiSpatialQueryStatus.Reachable && ground.Cost > RouteEvidence.DetourThreshold(direct))) continue;
            var lane = Lane(world, passenger.Position, landing);
            if (lane is not null) return new(target.Id, landing, lane.Value, blocked);
        }
        return null;
    }

    /// <summary>Verifies a passenger-specific path from the drop to a bounded firing approach.</summary>
    public static bool CanAttackFrom(AiWorldView world, AiMobileObservation unit, FixedVector2 start, FixedVector2 target) =>
        CombatCandidates.ApproachCells(world, unit, target).Any(tile =>
            world.Spatial.FindPathCost(unit.DefinitionId, AiGeometry.GetCell(start), tile, 4096).Status == AiSpatialQueryStatus.Reachable);

    /// <summary>Identifies healthy available combat passengers, excluding producers, repair visits and other containers.</summary>
    public static bool Passenger(AiMobileObservation unit) => unit.Kind != ProductionProductKind.Aircraft &&
        ArmyCapabilities.IsCombatUnit(unit.DefinitionId) && !unit.IsLeavingProducer && !unit.IsDormant &&
        unit.ContainerEntityId is null && unit.RepairBayState == GameCoreLib.Entity.RepairBayState.None &&
        CombatStrength.HealthFraction(unit) >= 0.7 && UnitDefinitionCatalog.Get(unit.DefinitionId).TransportCost > 0;

    /// <summary>Enumerates a small stable ring of landing alternatives around a target or home.</summary>
    private static IEnumerable<Point> Sites(FixedVector2 center)
    {
        var tile = AiGeometry.GetCell(center);
        yield return tile;
        foreach (int radius in new[] { 8, 12, 16 })
            foreach (var direction in Directions) yield return tile + new Point(direction.X * radius, direction.Y * radius);
    }

    private static readonly Point[] Directions = [new(-1, 0), new(1, 0), new(0, -1), new(0, 1), new(-1, -1), new(1, 1), new(-1, 1), new(1, -1)];
}

/// <summary>A detached landing choice; the route is rechecked before flight and landing.</summary>
public sealed record AirDropPlan(Guid Target, FixedVector2 Landing, FixedVector2 Lane, bool Blocked);
