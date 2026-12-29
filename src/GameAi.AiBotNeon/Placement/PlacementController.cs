using GameAi.AiBotNeon.Combat;
using GameAi.BuildingPlacement.CampLayout;
using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Headquarters;
using GameAi.EconomyModel.Game;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotNeon.Placement;

/// <summary>Ranks legal shared placement shortlists; owns no spending or mobile-unit orders.</summary>
public sealed class PlacementController(NeuralPlacementModel model)
{
    /// <summary>Optionally selects a legal alternative for a matched offline trial.</summary>
    public Func<IReadOnlyList<PlacementChoice>, int, int>? DecisionOverride { get; set; }

    /// <summary>Gets this player's rally experience; shared neural weights remain frozen.</summary>
    public RallyLearning Learning { get; } = new();
    public int Decisions { get; private set; }
    public int AlternativeDecisions { get; private set; }
    public IReadOnlyList<PlacementChoice> LastCandidates { get; private set; } = [];
    public IReadOnlyList<double> LastScores { get; private set; } = [];
    /// <summary>Explicit offline demonstration policy; never set by the ordinary factory.</summary>
    public Func<IReadOnlyList<PlacementChoice>, int>? TrainingPolicy { get; set; }
    /// <summary>Receives complete detached selections, including preparation-time opening choices.</summary>
    public Action<IReadOnlyList<PlacementChoice>, int>? DecisionObserver { get; set; }

    /// <summary>Ranks complete headquarters/extractor/station layouts before the economy can operate.</summary>
    public HeadquartersSite? Opening(AiWorldView world, IReadOnlyList<HeadquartersSite> sites)
    {
        var legal = sites.Where(site => site.KeepsEntrancesOpen).Take(8).ToArray();
        var choices = new List<PlacementChoice> { Wait(PlacementKind.Opening) };
        foreach (var site in legal)
        {
            var choice = Encode(world, PlacementKind.Opening, site.HeadquartersAnchor, site.HeadquartersAnchor);
            choice.Features[PlacementFeatures.Travel] = Math.Clamp(site.TravelDistanceInTiles / 64, 0, 1);
            choice.Features[PlacementFeatures.Space] = site.Rating.ReserveScore;
            choice.Features[PlacementFeatures.TankerRoute] = Math.Clamp(site.TankerDistanceInTiles / 64, 0, 1);
            choices.Add(choice with { Source = site.OilPatchId, Extractor = site.OilExtractorAnchor });
        }
        int selected = Select(world, choices);
        return selected == 0 ? null : legal[selected - 1];
    }

    /// <summary>Ranks actual construction alternatives and an explicit wait; clearance remains deterministic.</summary>
    public Point? Building(AiWorldView world, IReadOnlyList<CampSiteChoice> sites, int definitionId)
    {
        var camp = CampBuildingSet.Resolve(world.Faction);
        var home = world.OwnStructureObservations.First(building => building.DefinitionId == camp.HeadquartersDefinitionId);
        Point origin = AiGeometry.GetTile(home.Position);
        var routes = definitionId == camp.PowerStationDefinitionId ? new TankerRoutes(world,
            GameEconomyDefinitions.Capture(world).Roles[GameAi.BuildOrder.BuildOrderRoles.Tanker],
            world.OwnStructureObservations.Where(building => building.DefinitionId == camp.OilExtractorDefinitionId)) : null;
        var choices = new List<PlacementChoice> { Wait(PlacementKind.Building) };
        foreach (var site in sites)
        {
            var choice = Encode(world, PlacementKind.Building, site.Anchor, origin);
            var position = CampSiteFinder.GetPosition(definitionId, site.Anchor);
            choice.Features[PlacementFeatures.NeedsClearance] = world.Spatial.EvaluateBuildingPlacement(definitionId, position) == AiBuildingPlacementStatus.CanPlace ? 0 : 1;
            if (routes is not null)
                choice.Features[PlacementFeatures.TankerRoute] = Math.Clamp((routes.Distance(position) ?? 64) / 64, 0, 1);
            choices.Add(choice);
        }
        return choices[Select(world, choices)].Anchor;
    }

    /// <summary>Ranks reachable rally points on every side of the camp, including approach exposure and route detours.</summary>
    public FixedVector2? Rally(AiWorldView world, FixedVector2 home, int unitDefinition, FixedVector2 start)
    {
        Point origin = AiGeometry.GetTile(home);
        var costs = world.Spatial.FindPathCosts(unitDefinition, AiGeometry.GetCell(start), int.MaxValue);
        var choices = new List<PlacementChoice> { Wait(PlacementKind.Rally) };
        foreach (var anchor in RallySites.Create(world, origin))
        {
            if (!world.MapView.IsInside(anchor.X, anchor.Y) || costs.GetCost(anchor) is not { } cost ||
                world.OwnStructureObservations.Any(building => CombatCandidates.Distance(building.Position, AiGeometry.GetPosition(anchor)) < 7)) continue;
            var choice = Encode(world, PlacementKind.Rally, anchor, origin);
            choice.Features[PlacementFeatures.Travel] = Math.Clamp(cost / 640.0, 0, 1);
            choice.Features[PlacementFeatures.RouteDetour] = Math.Clamp(cost / Math.Max(10, CombatCandidates.Distance(start, AiGeometry.GetPosition(anchor)) * 10) - 1, 0, 1);
            var middle = FixedVector2.FromPixels((int)((start.X.RawValue + AiGeometry.GetPosition(anchor).X.RawValue) >> (Fixed64.FractionalBits + 1)),
                (int)((start.Y.RawValue + AiGeometry.GetPosition(anchor).Y.RawValue) >> (Fixed64.FractionalBits + 1)));
            choice.Features[PlacementFeatures.RouteExposure] = Math.Min(1, world.VisibleEnemyUnitObservations.Count(enemy => CombatCandidates.Distance(enemy.Position, middle) < 16) / 8.0);
            choices.Add(choice);
        }
        var selected = choices[Select(world, choices, unitDefinition)].Anchor;
        return selected is { } point ? AiGeometry.GetPosition(point) : null;
    }

    /// <summary>Registers an accepted rally movement with the conditions observed at submission.</summary>
    public void TrackRally(AiWorldView world, AiMobileObservation unit, FixedVector2 destination, bool formation = false)
    {
        if (TrainingPolicy is not null || !Learning.Enabled) return;
        var anchor = AiGeometry.GetCell(destination);
        var features = new double[NeuralPlacementModel.FeatureCount];
        features[(int)PlacementKind.Rally] = 1;
        EncodeConditions(world, destination, features);
        Learning.Track(world, unit, new(PlacementKind.Rally, anchor, features), formation);
    }

    /// <summary>Ranks revalidated headquarters recovery positions without a nearest-site policy fallback.</summary>
    public Point? Recovery(AiWorldView world, IReadOnlyList<Point> anchors, Point origin)
    {
        var choices = new List<PlacementChoice> { Wait(PlacementKind.Recovery) };
        choices.AddRange(anchors.Take(8).Select(anchor => Encode(world, PlacementKind.Recovery, anchor, origin)));
        return choices[Select(world, choices)].Anchor;
    }

    /// <summary>Encodes route distance, own congestion, visible threats and locally available future space.</summary>
    private static PlacementChoice Encode(AiWorldView world, PlacementKind kind, Point anchor, Point origin)
    {
        var features = new double[NeuralPlacementModel.FeatureCount];
        features[(int)kind] = 1;
        features[PlacementFeatures.Travel] = Math.Clamp((Math.Abs(anchor.X - origin.X) + Math.Abs(anchor.Y - origin.Y)) / 64.0, 0, 1);
        var position = AiGeometry.GetPosition(anchor);
        EncodeConditions(world, position, features);
        int free = 0, total = 0;
        int factory = CampBuildingSet.Resolve(world.Faction).InfantryFactoryDefinitionId;
        for (int y = -8; y <= 8; y += 4)
            for (int x = -8; x <= 8; x += 4)
            {
                total++;
                Point point = anchor + new Point(x, y);
                if (world.MapView.IsInside(point.X, point.Y) && world.Spatial.EvaluateBuildingPlacementAfterMovingOwnUnits(factory,
                    CampSiteFinder.GetPosition(factory, point)) == AiBuildingPlacementStatus.CanPlace) free++;
            }
        features[PlacementFeatures.Space] = free / (double)total;
        return new(kind, anchor, features);
    }

    /// <summary>Encodes the same local context for candidate scoring and accepted-order feedback.</summary>
    private static void EncodeConditions(AiWorldView world, FixedVector2 position, double[] features)
    {
        features[PlacementFeatures.Congestion] = Math.Min(1, world.OwnUnitObservations.Count(unit => CombatCandidates.Distance(unit.Position, position) < 6) / 12.0);
        features[PlacementFeatures.Exposure] = Math.Min(1, world.VisibleEnemyUnitObservations.Count(unit => CombatCandidates.Distance(unit.Position, position) < 24) / 8.0 +
            world.VisibleEnemyStructureObservations.Count(building => CombatCandidates.Distance(building.Position, position) < 24) / 4.0);
        var enemies = world.VisibleEnemyUnitObservations.Cast<IAiObservation>().Concat(world.VisibleEnemyStructureObservations).ToArray();
        double enemyPower = enemies.Where(enemy => CombatCandidates.Distance(enemy.Position, position) < 24).Sum(CombatStrength.Power);
        double ownPower = world.OwnUnitObservations.Where(unit => CombatCandidates.Distance(unit.Position, position) < 24).Sum(CombatStrength.Power);
        features[PlacementFeatures.LocalThreatPower] = enemyPower / (ownPower + enemyPower + 1);
        features[PlacementFeatures.FrontDistance] = enemies.Length == 0 ? 1 : Math.Min(1, enemies.Min(enemy => CombatCandidates.Distance(enemy.Position, position)) / 128);
    }

    /// <summary>Offers waiting whenever sites are absent, blocked or strategically unattractive.</summary>
    private static PlacementChoice Wait(PlacementKind kind)
    {
        var features = new double[NeuralPlacementModel.FeatureCount];
        features[(int)kind] = 1;
        features[PlacementFeatures.Wait] = 1;
        return new(kind, null, features);
    }

    /// <summary>Scores legal alternatives with frozen weights, applies rally experience and records the selection.</summary>
    private int Select(AiWorldView world, IReadOnlyList<PlacementChoice> choices, int? rallyUnitDefinition = null)
    {
        double[] neuralScores = choices.Select(choice => model.Score(choice.Features)).ToArray();
        double[] scores = (double[])neuralScores.Clone();
        bool learn = rallyUnitDefinition is not null && TrainingPolicy is null;
        if (learn)
            for (int index = 0; index < choices.Count; index++)
                scores[index] += Learning.Correction(choices[index], rallyUnitDefinition!.Value, world.CurrentTick);
        int selected = TrainingPolicy?.Invoke(choices) ?? (learn
            ? Learning.Select(choices, scores, world.CurrentTick) : Array.IndexOf(scores, scores.Max()));
        selected = DecisionOverride?.Invoke(choices, selected) ?? selected;
        if ((uint)selected >= (uint)choices.Count) throw new InvalidOperationException("Invalid placement policy selection.");
        LastCandidates = choices;
        LastScores = scores;
        Decisions++;
        if (choices.Count(choice => choice.Anchor is not null) >= 2) AlternativeDecisions++;
        DecisionObserver?.Invoke(choices, selected);
        world.Decisions.Record(nameof(PlacementController), choices[selected].Kind.ToString(), "neural legal-site ranking",
            values: new Dictionary<string, object?> { ["policy"] = TrainingPolicy is null ? NeuralPlacementModel.Schema : "explicit-teacher",
                ["seed"] = model.Seed, ["selected"] = selected, ["choices"] = choices, ["scores"] = scores,
                ["neuralScores"] = neuralScores, ["rallyLearning"] = learn && Learning.Enabled,
                ["rallyOutcomes"] = Learning.Outcomes });
        return selected;
    }
}
