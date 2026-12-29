using GameCoreLib.Multiplayer;
using GameCoreLib.Actions;
using GameAi.AiBotNeon.Combat;
using GameAi.BuildOrder;
using GameAi.EconomyModel;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Enums;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotNeon.Exploration;

/// <summary>Bounds spatial search while keeping risk, distance and information as learned preferences.</summary>
public static class ExplorationCandidates
{
    /// <summary>Offers two possible scout assignments, nearby regions, rotating distant regions and remembered buildings.</summary>
    public static IReadOnlyList<ExplorationChoice> Scouts(AiWorldView world, EnemyKnowledge knowledge,
        IReadOnlyList<AiMobileObservation> units, IReadOnlyDictionary<Point, int> seen, int cursor,
        ExplorationChoice? previous, IReadOnlyDictionary<Point, int> postponed, Guid? selectedSource = null, IReadOnlyList<AiMobileObservation>? group = null, IEnumerable<AiOilPatchObservation>? knownSources = null)
    {
        var choices = new List<ExplorationChoice> { Make(world, knowledge, ExplorationAction.Wait, null, null, default, false) };
        var regions = new List<Point>();
        for (int y = 6; y < world.MapView.HeightInTiles - 2; y += 12)
            for (int x = 6; x < world.MapView.WidthInTiles - 2; x += 12)
                regions.Add(new(x, y));
        // Once the camp's surroundings are explored, its local frontier can be empty. Offer
        // reachable, previously revealed boundaries elsewhere instead of only unknown destinations.
        var revealedFrontiers = new List<Point>();
        for (int y = 4; y < world.MapView.HeightInTiles - 2; y += 8)
            for (int x = 4; x < world.MapView.WidthInTiles - 2; x += 8)
                if (world.MapView.GetVisibility(x, y) != FogOfWarTileState.Unexplored && Information(world, new(x, y)) > 0)
                    revealedFrontiers.Add(new(x, y));
        foreach (var unit in units.Take(2))
        {
            var start = AiGeometry.GetCell(unit.Position);
            var costs = world.Spatial.FindPathCosts(unit.DefinitionId, start, 4096);
            var eligible = regions.Where(point => world.MapView.GetVisibility(point.X, point.Y) != FogOfWarTileState.Visible &&
                (!postponed.TryGetValue(point, out int until) || until <= world.CurrentTick)).ToArray();
            var nearby = eligible.OrderBy(point => Math.Abs(point.X - start.X) + Math.Abs(point.Y - start.Y)).Take(8);
            var rotating = eligible.Skip(eligible.Length == 0 ? 0 : cursor % eligible.Length).Take(4);
            var frontier = new List<Point>();
            for (int y = -12; y <= 12; y += 4)
                for (int x = -12; x <= 12; x += 4)
                {
                    var point = new Point(start.X + x, start.Y + y);
                    if (world.MapView.IsInside(point.X, point.Y) &&
                        world.MapView.GetVisibility(point.X, point.Y) != FogOfWarTileState.Unexplored && Information(world, point) > 0)
                        frontier.Add(point);
                }
            var distantFrontier = revealedFrontiers.OrderBy(point => Math.Abs(point.X - start.X) + Math.Abs(point.Y - start.Y)).Take(4)
                .Concat(revealedFrontiers.Skip(revealedFrontiers.Count == 0 ? 0 : cursor % revealedFrontiers.Count).Take(4));
            var targets = nearby.Concat(rotating).Concat(frontier.OrderByDescending(point => Information(world, point)).Take(8))
                .Concat(knowledge.SearchContacts
                .Take(4).Select(contact => AiGeometry.GetCell(contact.Position)));
            var sourceTargets = (knownSources ?? world.VisibleOilPatchObservations).Where(source =>
                source.Id == selectedSource || selectedSource is null && !source.IsBurning && !source.IsOccupied && source.OilContent > 0 &&
                IncomeNeed(world) > 0).OrderBy(source => source.Id).Take(4).ToArray();
            targets = targets.Concat(sourceTargets.Select(source => AiGeometry.GetCell(source.Position)));
            if (previous?.Unit == unit.Id) targets = targets.Append(AiGeometry.GetCell(previous.Destination));
            AddTargets(targets);
            // Extend the search only when the ordinary shortlist contains no reachable information.
            // This preserves existing scouting commitments while preventing an empty local frontier.
            if (!choices.Any(choice => choice.Unit == unit.Id &&
                (choice.Features[ExplorationFeatures.Information] > 0 || choice.Features[ExplorationFeatures.KnownContact] > 0)))
                AddTargets(distantFrontier);

            /// <summary>Offers reachable observations without selecting an action for the neural policy.</summary>
            void AddTargets(IEnumerable<Point> points)
            {
                foreach (var point in points.Distinct())
                {
                    if (postponed.TryGetValue(point, out int until) && until > world.CurrentTick) continue;
                    bool observingSource = sourceTargets.Any(source => point == AiGeometry.GetCell(source.Position));
                    var destination = observingSource ? SourceObservationPosition(world, point, costs)
                        : CombatCandidates.Reach(world, unit, AiGeometry.GetPosition(point), costs);
                    if (destination is null || !observingSource && CombatCandidates.Distance(unit.Position, destination.Value) < 2) continue;
                    if (unit.Kind == GameCoreLib.Production.ProductionProductKind.Aircraft &&
                        !Air.AirMissionPlanner.SafeFlight(world, unit.Position, destination.Value)) continue;
                    if (postponed.TryGetValue(AiGeometry.GetCell(destination.Value), out int postponedUntil) && postponedUntil > world.CurrentTick) continue;
                    bool continuation = previous?.Unit == unit.Id && CombatCandidates.Distance(previous.Destination, destination.Value) < 2;
                    var choice = Make(world, knowledge, continuation ? ExplorationAction.Continue : ExplorationAction.Scout,
                        unit, null, destination.Value, false);
                    choice.Features[ExplorationFeatures.Information] = Information(world, AiGeometry.GetCell(destination.Value));
                    choice.Features[ExplorationFeatures.Staleness] = seen.TryGetValue(point, out int tick) ? Math.Clamp((world.CurrentTick - tick) / 4800.0, 0, 1) : 1;
                    choice.Features[ExplorationFeatures.KnownContact] = observingSource || knowledge.SearchContacts.Any(contact =>
                        CombatCandidates.Distance(contact.Position, destination.Value) <= 6) ? 1 : 0;
                    choice.Features[ExplorationFeatures.Continuation] = continuation ? 1 : 0;
                    choice.Features[ExplorationFeatures.ObserveSource] = observingSource ? 1 : 0;
                    choices.Add(choice);
                }
            }

        }
        // A remembered contact can be approached with the supported army when no attack is executing.
        if (group is { Count: > 1 } && !group.Any(unit => unit.TargetEntityId is not null))
        {
            var leader = group[0];
            var costs = world.Spatial.FindPathCosts(leader.DefinitionId, AiGeometry.GetCell(leader.Position), 4096);
            foreach (var contact in knowledge.SearchContacts.Take(4))
            {
                var destination = CombatCandidates.Reach(world, leader, contact.Position, costs);
                if (destination is null || group.Average(unit => CombatCandidates.Distance(unit.Position, destination.Value)) <= 12 ||
                    postponed.TryGetValue(AiGeometry.GetCell(destination.Value), out int until) && until > world.CurrentTick) continue;
                var choice = Make(world, knowledge, ExplorationAction.Scout, leader, null, destination.Value, false);
                choice.Features[ExplorationFeatures.KnownContact] = 1;
                choice.Features[ExplorationFeatures.ObservedRisk] = contact.Building || world.CurrentTick - contact.SeenTick < 2400
                    ? Math.Min(1, contact.Power / Math.Max(1, group.Sum(CombatStrength.Power))) : 0;
                choice.Features[ExplorationFeatures.Health] = group.Average(CombatStrength.HealthFraction);
                choice.Features[ExplorationFeatures.GroupSize] = Math.Min(1, group.Count / 32.0);
                choice.Features[ExplorationFeatures.Continuation] = previous is { Group: true } && CombatCandidates.Distance(previous.Destination, destination.Value) < 2 ? 1 : 0;
                choices.Add(choice with { Group = true });
            }
        }
        return choices;
    }

    /// <summary>Keeps source observers within sight while leaving the future extractor footprint and its approaches free.</summary>
    private static FixedVector2? SourceObservationPosition(AiWorldView world, Point source, AiPathCostMap costs)
    {
        int extractor = GameAi.BuildingPlacement.Common.CampBuildingSet.Resolve(world.Faction).OilExtractorDefinitionId;
        var footprint = GameAi.BuildingPlacement.Common.BuildingSiteChecker.GetBounds(extractor, source);
        footprint.Inflate(1, 1);
        Point[] offsets = [new(-6, 0), new(6, 0), new(0, -6), new(0, 6), new(-4, -4), new(4, -4), new(-4, 4), new(4, 4)];
        var locations = offsets.Select(offset => source + offset).Where(point => !footprint.Contains(point) && costs.GetCost(point) is not null)
            .OrderBy(point => costs.GetCost(point)).ThenBy(point => point.Y).ThenBy(point => point.X).ToArray();
        return locations.Length == 0 ? null : AiGeometry.GetPosition(locations[0]);
    }

    /// <summary>Offers visible legal land sources, without the old radius or danger exclusions.</summary>
    public static IReadOnlyList<ExplorationChoice> Sources(AiWorldView world, EnemyKnowledge knowledge,
        EconomyDefinitions definitions, Guid? selected, int cursor, IReadOnlyDictionary<Guid, int>? postponed = null)
    {
        var choices = new List<ExplorationChoice> { Make(world, knowledge, ExplorationAction.Wait, null, null, default, true) };
        var headquarters = world.OwnStructureObservations.FirstOrDefault(building =>
            building.DefinitionId == definitions.Roles[BuildOrderRoles.Headquarters] && building.State == StructureState.Operational);
        if (headquarters is null) return choices;
        int extractor = definitions.Roles[BuildOrderRoles.OilExtractor];
        var vehicle = definitions.Products.Values.First(product => product.DeploymentTarget == extractor);
        var mobile = world.OwnUnitObservations.FirstOrDefault(unit => unit.DefinitionId == vehicle.Id);
        var start = AiGeometry.GetCell(mobile?.Position ?? headquarters.Position);
        var sources = world.VisibleOilPatchObservations.Where(source => !source.IsBurning && source.OilContent > 0 && !source.IsOccupied &&
            (postponed is null || !postponed.TryGetValue(source.Id, out int until) || until <= world.CurrentTick))
            .OrderBy(source => source.Id).ToArray();
        var stations = world.OwnStructureObservations.Where(building => building.DefinitionId == definitions.Roles[BuildOrderRoles.PowerStation]).ToArray();
        var haul = stations.Length == 0 ? null : new Placement.TankerRoutes(world, definitions.Roles[BuildOrderRoles.Tanker], stations);
        var shortlist = sources.OrderBy(source => CombatCandidates.Distance(headquarters.Position, source.Position)).Take(8)
            .Concat(sources.Skip(sources.Length == 0 ? 0 : cursor % sources.Length).Take(4))
            .Concat(sources.Where(source => source.Id == selected)).DistinctBy(source => source.Id);
        foreach (var source in shortlist)
        {
            var starts = mobile is null ? new[] { new Point(-6, 0), new Point(6, 0), new Point(0, -6), new Point(0, 6) }
                .Select(offset => start + offset) : [start];
            var route = starts.Select(origin => world.Spatial.FindPathCost(vehicle.Id, origin, AiGeometry.GetCell(source.Position), 8192))
                .FirstOrDefault(result => result.Status == AiSpatialQueryStatus.Reachable);
            if (route.Status != AiSpatialQueryStatus.Reachable || route.Cost is null) continue;
            var choice = Make(world, knowledge, source.Id == selected ? ExplorationAction.Continue : ExplorationAction.Expand,
                null, source.Id, source.Position, true);
            double deployment = (route.Cost ?? 8192) / 4096.0;
            double transport = Math.Min(1, (haul?.Distance(source.Position) ?? 64) / 64);
            choice.Features[ExplorationFeatures.TravelCost] = Math.Min(1, haul is null ? deployment : 0.25 * deployment + 0.75 * transport);
            choice.Features[ExplorationFeatures.Continuation] = source.Id == selected ? 1 : 0;
            choice.Features[ExplorationFeatures.OilStock] = Math.Min(1, source.OilContent / 10000.0);
            choices.Add(choice);
        }
        return choices;
    }

    /// <summary>Samples a region's unexplored area using a fixed nine-point information estimate.</summary>
    private static double Information(AiWorldView world, Point center)
    {
        int unknown = 0, count = 0;
        for (int y = -4; y <= 4; y += 4)
            for (int x = -4; x <= 4; x += 4)
                if (world.MapView.IsInside(center.X + x, center.Y + y))
                {
                    count++;
                    if (world.MapView.GetVisibility(center.X + x, center.Y + y) == FogOfWarTileState.Unexplored) unknown++;
                }
        return count == 0 ? 0 : (double)unknown / count;
    }

    /// <summary>Encodes only public terrain, own state and remembered permitted sightings.</summary>
    private static ExplorationChoice Make(AiWorldView world, EnemyKnowledge knowledge, ExplorationAction action,
        AiMobileObservation? unit, Guid? source, FixedVector2 destination, bool expansion)
    {
        double[] features = new double[NeuralExplorationModel.FeatureCount];
        features[(int)action] = 1;
        features[ExplorationFeatures.IsExpansion] = expansion ? 1 : 0;
        features[ExplorationFeatures.TravelCost] = unit is null ? 0 : Math.Min(1, CombatCandidates.Distance(unit.Position, destination) / 128);
        features[ExplorationFeatures.ObservedRisk] = Math.Min(1, knowledge.Contacts.Where(contact => CombatCandidates.Distance(contact.Position, destination) < 16)
            .Sum(contact => contact.Power * Math.Max(0.1, 1 - (world.CurrentTick - contact.SeenTick) / 2400.0)) / 1000);
        features[ExplorationFeatures.Health] = unit is null ? 1 : CombatStrength.HealthFraction(unit);
        features[ExplorationFeatures.NeedsIncome] = IncomeNeed(world);
        features[ExplorationFeatures.Resources] = Math.Min(1, world.Resources / 10000.0);
        features[ExplorationFeatures.VisibleBuildings] = Math.Min(1, world.VisibleEnemyStructureObservations.Count / 4.0);
        features[ExplorationFeatures.Engaged] = unit?.TargetEntityId is not null ? 1 : 0;
        features[ExplorationFeatures.Blocked] = unit is null ? 0 : Math.Min(1, unit.BlockedMovementTicks / 400.0);
        features[ExplorationFeatures.GroupSize] = unit is null ? 0 : 1 / 32.0;
        features[ExplorationFeatures.ObserveSource] = expansion && features[ExplorationFeatures.NeedsIncome] == 0 ? 1 : 0;
        return new(action, unit?.Id, source, destination, features);
    }

    /// <summary>Starts replacement-source search before the owned extractors' remaining deposits run out.</summary>
    public static double IncomeNeed(AiWorldView world)
    {
        long oil = world.OwnStructureObservations.Sum(building => (long)building.OilContent);
        return Math.Clamp(1 - oil / 4000.0, 0, 1);
    }
}
