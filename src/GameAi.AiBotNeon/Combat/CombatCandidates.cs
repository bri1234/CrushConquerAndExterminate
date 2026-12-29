using GameAi.AiBotNeon.Exploration;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotNeon.Combat;

/// <summary>Builds bounded, fog-safe alternatives and encodes group and target statistics.</summary>
public static class CombatCandidates
{
    /// <summary>Offers reachable movement and combat choices without strategic strength filters.</summary>
    public static IReadOnlyList<CombatChoice> Create(AiWorldView world, IReadOnlyList<AiMobileObservation> units,
        FixedVector2 home, CombatChoice? previous, IReadOnlyDictionary<Guid, int> postponed, EnemyKnowledge? knowledge = null, FixedVector2? rallyDestination = null, bool usesPlacement = false,
        CombatSituation? situation = null)
    {
        if (units.Count == 0) return [];
        var choices = new List<CombatChoice>();
        var center = FixedVector2.FromPixels((int)units.Average(unit => (unit.Position.X.RawValue >> Fixed64.FractionalBits)),
            (int)units.Average(unit => (unit.Position.Y.RawValue >> Fixed64.FractionalBits)));
        var enemies = world.VisibleEnemyUnitObservations.Cast<IAiObservation>()
            .Concat(world.VisibleEnemyStructureObservations).OrderBy(enemy => enemy.Id).ToArray();
        var nearby = enemies.Where(enemy => units.Any(unit => Distance(enemy.Position, unit.Position) <= 16)).ToArray();
        var engaged = units.Where(unit => nearby.Any(enemy => Distance(unit.Position, enemy.Position) <= 16)).ToArray();
        double own = CombatStrength.Against(engaged.Length == 0 ? units : engaged, nearby);
        double pressure = CombatStrength.Against(nearby, engaged);
        var anchor = units.OrderBy(unit => Distance(unit.Position, center)).ThenBy(unit => unit.Id).First();
        var reachability = new CombatReachability(world, anchor);
        var homeCell = AiGeometry.GetCell(home);
        var rally = FixedVector2.FromPixels(Math.Clamp(homeCell.X + 10, 2, world.MapView.WidthInTiles - 3) * 32,
            Math.Clamp(homeCell.Y + 12, 2, world.MapView.HeightInTiles - 3) * 32);
        var reachableRally = usesPlacement ? rallyDestination : reachability.Reach(rally);
        if (reachableRally is { } rallyPoint)
        {
            Add(CombatAction.Gather, null, rallyPoint);
            Add(CombatAction.Retreat, null, rallyPoint);
        }
        // A camp rally can itself be under attack. Offer escape points away from visible pressure.
        if (nearby.Length > 0)
        {
            var nearest = nearby.MinBy(enemy => Distance(enemy.Position, center))!;
            var from = AiGeometry.GetCell(center);
            var threat = AiGeometry.GetCell(nearest.Position);
            int dx = Math.Sign(from.X - threat.X), dy = Math.Sign(from.Y - threat.Y);
            if (dx == 0 && dy == 0) dx = 1;
            foreach (var offset in new[] { new Point(dx * 10, dy * 10), new Point(-dy * 10, dx * 10), new Point(dy * 10, -dx * 10) })
            {
                var point = new Point(Math.Clamp(from.X + offset.X, 2, world.MapView.WidthInTiles - 3),
                    Math.Clamp(from.Y + offset.Y, 2, world.MapView.HeightInTiles - 3));
                if (reachability.Reach(AiGeometry.GetPosition(point)) is { } escape &&
                    nearby.All(enemy => Distance(enemy.Position, escape) > Distance(enemy.Position, center)))
                    Add(CombatAction.Retreat, null, escape);
            }
        }
        // Wait is always legal; continuing an order is offered only while its original alternative is legal.
        Add(CombatAction.Continue, null, center);
        foreach (var enemy in CombatTargets.Select(world, enemies, center))
        {
            if (postponed.TryGetValue(enemy.Id, out int until) && world.CurrentTick < until) continue;
            if (!units.Any(unit => world.Spatial.EvaluateAttack(unit.Id, enemy.Id).CanIssueOrder)) continue;
            var approach = reachability.Reach(enemy.Position);
            if (approach is null && units.FirstOrDefault(unit => unit.Kind == GameCoreLib.Production.ProductionProductKind.Aircraft &&
                world.Spatial.EvaluateAttack(unit.Id, enemy.Id).CanIssueOrder) is { } aircraft)
                approach = Reach(world, aircraft, enemy.Position);
            if (approach is null) continue;
            Add(enemy is AiMobileObservation ? CombatAction.AttackUnit : CombatAction.AttackStructure, enemy, approach.Value);
            // A compact group already at the approach cannot make progress by repeating that movement.
            if (Distance(center, approach.Value) > 3 || units.Average(unit => Distance(unit.Position, center)) > 4.8)
                Add(CombatAction.Move, enemy, approach.Value);
            if (world.OwnStructureObservations.Any(building => Distance(building.Position, enemy.Position) <= 20))
                Add(CombatAction.Defend, enemy, approach.Value);
        }
        if (knowledge is not null)
            foreach (var contact in knowledge.Contacts.Where(contact => contact.Building && contact.SeenTick != world.CurrentTick).Take(4))
                if (reachability.Reach(contact.Position) is { } remembered)
                    Add(CombatAction.Move, null, remembered, Math.Pow(0.5, (world.CurrentTick - contact.SeenTick) / 1200.0));
        if (previous is not null && units.All(unit => previous.Action is CombatAction.AttackUnit or CombatAction.AttackStructure or CombatAction.Defend
                ? unit.TargetEntityId == previous.Target
                : Distance(unit.Position, previous.Destination) <= 3 ||
                    unit.PendingActionKind is not null && Distance(unit.Destination, previous.Destination) <= 3) &&
            units.All(unit => unit.BlockedMovementTicks < 400))
        {
            var active = choices.FirstOrDefault(choice => choice.Action == previous.Action && choice.Target == previous.Target &&
                Distance(choice.Destination, previous.Destination) < 4);
            if (active is not null)
            {
                var features = (double[])active.Features.Clone();
                features[(int)active.Action] = 0;
                features[(int)CombatAction.Continue] = 1;
                features[CombatFeatures.ContinuationOffset + (int)active.Action] = 1;
                choices.Add(new(CombatAction.Continue, active.Target, active.Destination, features, active.Action));
            }
        }
        return choices;

        /// <summary>Encodes an alternative using only current permitted observations.</summary>
        void Add(CombatAction action, IAiObservation? target, FixedVector2 destination, double confidence = 1)
        {
            var localEnemies = target is null ? nearby : enemies.Where(enemy => Distance(enemy.Position, target.Position) <= 16).ToArray();
            // Reinforcements far behind the front must not justify sending a small vanguard into a larger force.
            double nearest = target is null ? 0 : units.Min(member => Distance(member.Position, target.Position));
            var front = target is null ? units.ToArray() : units.Where(unit =>
                Distance(unit.Position, target.Position) <= nearest + 12).ToArray();
            double localOwn = CombatStrength.Against(front, localEnemies);
            double local = CombatStrength.Against(localEnemies, front);
            double[] features = new double[NeuralCombatModel.FeatureCount];
            features[(int)action] = 1;
            features[CombatFeatures.GroupSize] = Math.Min(1, units.Count / 32.0);
            features[CombatFeatures.GroupHealth] = units.Average(unit => CombatStrength.HealthFraction(unit));
            features[CombatFeatures.LocalPowerShare] = localOwn / (localOwn + local + 1);
            features[CombatFeatures.NearbyEnemyShare] = pressure / (own + pressure + 1);
            features[CombatFeatures.TravelDistance] = Math.Min(1, Distance(center, destination) / 128);
            features[CombatFeatures.HomeDistance] = Math.Min(1, Distance(home, destination) / 128);
            features[CombatFeatures.ThreatensHome] = target is not null && CombatStrength.Power(target) > 0 &&
                world.OwnStructureObservations.Any(building => Distance(building.Position, target.Position) <= 20) ? 1 : 0;
            double targetPower = target is null
                ? CombatStrength.Against(enemies.Where(enemy => Distance(enemy.Position, destination) <= 16), units)
                : CombatStrength.Against([target], units);
            features[CombatFeatures.TargetPowerShare] = targetPower / (own + targetPower + 1);
            features[CombatFeatures.TargetHealth] = target is null ? 0 : CombatStrength.HealthFraction(target);
            features[CombatFeatures.Armor] = units.Average(unit => unit.ArmorPercent) / 100;
            features[CombatFeatures.WeaponRange] = Math.Min(1, units.Average(unit => CombatStrength.Definition(unit)?.MaximumRangeInPixels ?? 0) / 512);
            features[CombatFeatures.TargetRange] = Math.Min(1, (target is null ? 0 : CombatStrength.Definition(target)?.MaximumRangeInPixels ?? 0) / 512.0);
            features[CombatFeatures.GroupSpread] = Math.Min(1, units.Average(unit => Distance(unit.Position, center)) / 32);
            features[CombatFeatures.SameOrder] = previous?.Action == action && previous.Target == target?.Id ? 1 : 0;
            features[CombatFeatures.EnemyVisible] = enemies.Length > 0 ? 1 : 0;
            features[CombatFeatures.RecentDamage] = situation?.RecentDamage ?? 0;
            features[CombatFeatures.RecentLosses] = situation?.RecentLosses ?? 0;
            double count = Math.Max(1, localEnemies.Length);
            features[CombatFeatures.EnemyInfantry] = localEnemies.Count(enemy => enemy is AiMobileObservation { Kind: GameCoreLib.Production.ProductionProductKind.Infantry }) / count;
            features[CombatFeatures.EnemyVehicles] = localEnemies.Count(enemy => enemy is AiMobileObservation { Kind: GameCoreLib.Production.ProductionProductKind.Vehicle }) / count;
            features[CombatFeatures.EnemyAircraft] = localEnemies.Count(enemy => enemy is AiMobileObservation { IsAirborne: true }) / count;
            features[CombatFeatures.TargetValue] = target is null ? 0 : CombatTargets.Value(target);
            features[CombatFeatures.EconomicTarget] = target is null ? 0 : CombatTargets.EconomicValue(target);
            features[CombatFeatures.ContactConfidence] = confidence;
            double destinationPressure = CombatStrength.Against(enemies.Where(enemy => Distance(enemy.Position, destination) <= 16), units);
            features[CombatFeatures.DestinationPressure] = destinationPressure / (localOwn + destinationPressure + 1);
            choices.Add(new(action, target?.Id, destination, features));
        }
    }

    /// <summary>Searches a bounded ring of legal firing/arrival tiles using the player's permitted navigation view.</summary>
    public static FixedVector2? Reach(AiWorldView world, AiMobileObservation unit, FixedVector2 target, AiPathCostMap? costs = null)
    {
        var start = AiGeometry.GetCell(unit.Position);
        foreach (var point in ApproachCells(world, unit, target))
        {
            if (costs is not null ? costs.GetCost(point) is not null :
                world.Spatial.FindPathCost(unit.DefinitionId, start, point, 4096) is { Status: AiSpatialQueryStatus.Reachable, Cost: not null })
                return AiGeometry.GetPosition(point);
        }
        return null;
    }

    /// <summary>Preserves the nine approach offsets and stable nearest-first tie order for both search implementations.</summary>
    internal static IEnumerable<Point> ApproachCells(AiWorldView world, AiMobileObservation unit, FixedVector2 target)
    {
        var tile = AiGeometry.GetCell(target);
        var start = AiGeometry.GetCell(unit.Position);
        var offsets = new[] { new Point(0, 0), new Point(-4, 0), new Point(4, 0), new Point(0, -4), new Point(0, 4),
            new Point(-4, -4), new Point(4, -4), new Point(-4, 4), new Point(4, 4) };
        foreach (var offset in offsets.OrderBy(offset => Math.Abs(tile.X + offset.X - start.X) + Math.Abs(tile.Y + offset.Y - start.Y)))
        {
            var point = tile + offset;
            if (world.MapView.IsInside(point.X, point.Y)) yield return point;
        }
    }

    /// <summary>Measures tile distance without exposing live entities.</summary>
    public static double Distance(FixedVector2 first, FixedVector2 second) => Math.Sqrt(AiGeometry.GetSquaredTileDistance(first, second));
}
