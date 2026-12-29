/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Managers.CampDefense;
using GameAi.BuildingPlacement.CampLayout;
using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Headquarters;
using GameCoreLib.Actions;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;
using static GameAi.AiBotArgon.Tests.ArgonTestMatch;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Checks the positions prepared for camp defenders.</summary>
public sealed class CampDefensePositionTests
{
    /// <summary>Finds positions above a cliff gap without placing units in the passage.</summary>
    [Fact]
    public void PositionsIncludeTheCampSideOfTheCliffGap()
    {
        HeadlessMatch match = Create(cliff: true);
        CampDefenseManager defense = Player(match).Commander.Managers.OfType<CampDefenseManager>().Single();

        Assert.NotEmpty(defense.AvailablePositions);
        Assert.Contains(defense.AvailablePositions, position =>
            position.Kind == DefensePositionKind.Passage &&
            Math.Abs(position.Anchor.X - CliffGapColumns[1]) <= 8 &&
            position.Anchor.Y >= CliffRow - 8 && position.Anchor.Y < CliffRow);
        Assert.Contains(defense.AvailablePositions, position =>
            position.Kind == DefensePositionKind.OpenRoute);
        Assert.Contains(defense.AvailablePositions, position => position.Kind == DefensePositionKind.Cliff);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Posts starting defenders in one decision unless they must first clear a construction site.</summary>
    [Fact]
    public void StartingDefendersReceivePositionsOrClearConstructionSitesInOneDecision()
    {
        HeadlessMatch match = Create();
        CampDefenseManager defense = Player(match).Commander.Managers.OfType<CampDefenseManager>().Single();

        Assert.Equal(2, defense.AssignedUnitIds.Count);
        Assert.NotEmpty(defense.AvailablePositions);

        AdvanceDecision(match);
        Assert.NotEmpty(defense.AssignedPositions);
        Assert.All(defense.AssignedUnitIds, unitId => Assert.True(
            defense.AssignedPositions.ContainsKey(unitId) || Opening(match).UnitsClearingSites.Contains(unitId)));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Keeps several defenders at the same approach and a separate reserve.</summary>
    [Fact]
    public void LargeForceStaffsApproachesAndReserve()
    {
        HeadlessMatch match = Create(extraDefenders: 12);
        CampDefenseManager defense = Player(match).Commander.Managers.OfType<CampDefenseManager>().Single();

        for (int decision = 0; decision < 8; decision++)
        {
            AdvanceDecision(match);
        }

        Assert.Contains(defense.AssignedPositions.Values
            .GroupBy(position => position.SectorId), group =>
                group.Key >= 0 && group.Count() >= 2);
        Assert.Contains(defense.AssignedPositions.Values, position =>
            position.Kind == DefensePositionKind.Reserve);

        Vehicle injured = match.State.Map.Entities.OfType<Vehicle>().First(vehicle =>
            defense.AssignedPositions.TryGetValue(vehicle.Id, out DefensePosition position) &&
            position.Kind != DefensePositionKind.Reserve);
        injured.ApplyDamage(injured.MaximumHitPoints * 7 / 10);
        AdvanceDecision(match);
        Assert.Equal(DefensePositionKind.Reserve, defense.AssignedPositions[injured.Id].Kind);
        Assert.NotEmpty(defense.ActiveThreats);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Pulls an injured defender back when several enemies overwhelm its approach.</summary>
    [Fact]
    public void DamagedDefenderRetreatsFromAnOverwhelmedApproach()
    {
        HeadlessMatch match = Create(extraDefenders: 12);
        CampDefenseManager defense = Player(match).Commander.Managers.OfType<CampDefenseManager>().Single();
        for (int decision = 0; decision < 8; decision++)
        {
            AdvanceDecision(match);
        }

        Vehicle defender = match.State.Map.Entities.OfType<Vehicle>().First(vehicle =>
            defense.AssignedPositions.TryGetValue(vehicle.Id, out DefensePosition position) &&
            position.SectorId >= 0);
        int sectorId = defense.AssignedPositions[defender.Id].SectorId;
        DefenseSector sector = new(defense.AvailablePositions
            .Where(position => position.SectorId == sectorId).ToArray());
        UnitDefinition definition = UnitDefinitionCatalog.Get(
            CampBuildingSet.Resolve(GameSpriteFaction.Remnants).LightAssaultVehicleDefinitionId);
        for (int attacker = 0; attacker < 3; attacker++)
        {
            match.State.Map.AddEntity(new Vehicle(AiGeometry.GetPosition(sector.Center),
                100_000, ArgonPlayerId + 1, definition.DefinitionId, definition.SpriteId));
        }

        defender.ApplyDamage(defender.MaximumHitPoints * 45 / 100);
        AdvanceDecision(match);

        Assert.Equal(DefensePositionKind.Reserve, defense.AssignedPositions[defender.Id].Kind);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Moves defenders from the reserve toward a newly observed camp attacker.</summary>
    [Fact]
    public void ObservedAttackDrawsReserveToThreatenedApproach()
    {
        HeadlessMatch match = Create(extraDefenders: 12);
        CampDefenseManager defense = Player(match).Commander.Managers.OfType<CampDefenseManager>().Single();
        for (int decision = 0; decision < 8; decision++)
        {
            AdvanceDecision(match);
        }

        Dictionary<int, int> before = defense.AssignedPositions.Values
            .GroupBy(position => position.SectorId)
            .ToDictionary(group => group.Key, group => group.Count());
        Assert.True(before.GetValueOrDefault(-1) > 0);

        DefensePosition approach = defense.AvailablePositions.First(position =>
            position.Kind != DefensePositionKind.Reserve);
        UnitDefinition definition = UnitDefinitionCatalog.Get(
            CampBuildingSet.Resolve(GameSpriteFaction.Remnants).LightAssaultVehicleDefinitionId);
        var enemy = new Vehicle(AiGeometry.GetPosition(approach.Anchor), 100_000,
            ArgonPlayerId + 1, definition.DefinitionId, definition.SpriteId);
        match.State.Map.AddEntity(enemy);

        AdvanceDecision(match);
        Assert.NotEmpty(defense.ActiveThreats);
        Assert.Contains(match.State.Map.Entities.OfType<MobileEntity>(), unit =>
            unit.OwnerId == ArgonPlayerId && unit.TargetEntityId == enemy.Id);
        int attackedSector = defense.ActiveThreats.Keys.First();

        for (int decision = 0; decision < 2; decision++)
        {
            AdvanceDecision(match);
        }

        int after = defense.AssignedPositions.Values.Count(position => position.SectorId == attackedSector);
        Assert.True(after > before.GetValueOrDefault(attackedSector));

        Assert.True(match.State.Map.RemoveEntity(enemy));
        for (int decision = 0; decision < 20; decision++)
        {
            AdvanceDecision(match);
        }

        Assert.True(defense.ActiveThreats.Count == 0,
            string.Join(", ", defense.ActiveThreats.Select(threat =>
                $"{threat.Key}: power={threat.Value.Power}, visible={threat.Value.VisibleEnemies.Count}")));
        int minimum = new DefenseSector(defense.AvailablePositions
            .Where(position => position.SectorId == attackedSector).ToArray()).Minimum;
        Assert.True(defense.AssignedPositions.Values.Count(position =>
            position.SectorId == attackedSector) <= Math.Max(before.GetValueOrDefault(attackedSector), minimum),
            $"after={defense.AssignedPositions.Values.Count(position => position.SectorId == attackedSector)}, before={before.GetValueOrDefault(attackedSector)}, min={minimum}, reserve={defense.AssignedPositions.Values.Count(position => position.SectorId == -1)}");
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Reinforces two distant approaches when both are attacked.</summary>
    [Fact]
    public void SimultaneousAttacksReceiveSeparateReinforcements()
    {
        HeadlessMatch match = Create(extraDefenders: 20);
        CampDefenseManager defense = Player(match).Commander.Managers.OfType<CampDefenseManager>().Single();
        for (int decision = 0; decision < 10; decision++)
        {
            AdvanceDecision(match);
        }

        var sectors = defense.AvailablePositions
            .Where(position => position.SectorId >= 0)
            .GroupBy(position => position.SectorId)
            .Select(group => new DefenseSector(group.ToArray()))
            .Where(sector => sector.Capacity > defense.AssignedPositions.Values.Count(position =>
                position.SectorId == sector.Id))
            .ToArray();
        Assert.True(sectors.Length >= 2);
        var first = sectors.OrderByDescending(sector => sector.Capacity -
            defense.AssignedPositions.Values.Count(position => position.SectorId == sector.Id)).First();
        var second = sectors.Where(sector => sector.Id != first.Id)
            .OrderByDescending(sector => sector.Capacity -
                defense.AssignedPositions.Values.Count(position => position.SectorId == sector.Id))
            .ThenByDescending(sector => Math.Max(Math.Abs(sector.Center.X - first.Center.X),
                Math.Abs(sector.Center.Y - first.Center.Y))).First();

        int firstBefore = defense.AssignedPositions.Values.Count(position => position.SectorId == first.Id);
        int secondBefore = defense.AssignedPositions.Values.Count(position => position.SectorId == second.Id);
        UnitDefinition definition = UnitDefinitionCatalog.Get(
            CampBuildingSet.Resolve(GameSpriteFaction.Remnants).LightAssaultVehicleDefinitionId);
        foreach (Point center in new[] { first.Center, second.Center })
        {
            match.State.Map.AddEntity(new Vehicle(AiGeometry.GetPosition(center), 100_000,
                ArgonPlayerId + 1, definition.DefinitionId, definition.SpriteId));
        }

        for (int decision = 0; decision < 3; decision++)
        {
            AdvanceDecision(match);
        }

        Assert.Contains(first.Id, defense.ActiveThreats.Keys);
        Assert.Contains(second.Id, defense.ActiveThreats.Keys);
        Assert.True(defense.AssignedPositions.Values.Count(position => position.SectorId == first.Id) > firstBefore,
            $"first={first.Id} before={firstBefore} after={defense.AssignedPositions.Values.Count(position => position.SectorId == first.Id)} capacity={first.Capacity} reserve={defense.AssignedPositions.Values.Count(position => position.SectorId == -1)} threat={defense.ActiveThreats[first.Id].Power}");
        Assert.True(defense.AssignedPositions.Values.Count(position => position.SectorId == second.Id) > secondBefore);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Reassigns a defender when a newly known building occupies its post.</summary>
    [Fact]
    public void NewBuildingInvalidatesAnAssignedPost()
    {
        HeadlessMatch match = Create(extraDefenders: 12);
        CampDefenseManager defense = Player(match).Commander.Managers.OfType<CampDefenseManager>().Single();
        for (int decision = 0; decision < 8; decision++)
        {
            AdvanceDecision(match);
        }

        (Guid unitId, DefensePosition oldPost) = defense.AssignedPositions
            .First(assignment => assignment.Value.SectorId >= 0 &&
                match.State.Map.Entities.OfType<Vehicle>().Any(vehicle =>
                    vehicle.Id == assignment.Key));
        Vehicle defender = Assert.Single(match.State.Map.Entities.OfType<Vehicle>(), vehicle =>
            vehicle.Id == unitId);
        defender.Position = AiGeometry.GetPosition(new Point(10, 10));

        BuildingDefinition definition = BuildingDefinitionCatalog.Get(
            CampBuildingSet.Resolve(GameSpriteFaction.Remnants).PowerStationDefinitionId);
        match.State.Map.AddEntity(new Building(AiGeometry.GetPosition(oldPost.Anchor),
            definition.MaximumHitPoints, ArgonPlayerId, definition.Id, definition.SpriteId)
        {
            State = StructureState.Operational,
        });

        for (int decision = 0; decision < 3; decision++)
        {
            AdvanceDecision(match);
        }

        Assert.True(defense.AssignedPositions.TryGetValue(unitId, out DefensePosition newPost));
        Assert.NotEqual(oldPost.Anchor, newPost.Anchor);
        Assert.False(BuildingSiteChecker.GetBounds(definition.Id, oldPost.Anchor)
            .Intersects(AiGeometry.GetFootprintBounds(newPost.Anchor,
                UnitDefinitionCatalog.Get(defender.DefinitionId).NavigationSizeInTiles)));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// In a cramped camp the posts of the four approaches keep every reserve post out of spacing, so the reserve
    /// takes nobody. The defenders beyond the approaches' minimum hold their free posts instead. Without a post they
    /// would wait wherever they stood, in the way of the camp's traffic, and never fight.
    /// </summary>
    [Fact]
    public void DefendersBeyondAFullReserveHoldApproachPosts()
    {
        HeadlessMatch match = Create(extraDefenders: 13, isRock: IsCrampedCampRock, farOil: true,
            extraOil: [CrampedCampOil]);
        CampDefenseManager defense = Player(match).Commander.Managers.OfType<CampDefenseManager>().Single();
        Assert.Equal(CrampedHeadquarters, Opening(match).Site!.HeadquartersAnchor);

        for (int decision = 0; decision < 10; decision++)
        {
            AdvanceDecision(match);
        }

        Assert.Equal(defense.AssignedUnitIds.Count, defense.AssignedPositions.Count);
        Assert.Contains(defense.AssignedPositions.Values.GroupBy(position => position.SectorId), group =>
            group.Key >= 0 && group.Count() > new DefenseSector(defense.AvailablePositions
                .Where(position => position.SectorId == group.Key).ToArray()).Minimum);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>The headquarters anchor Argon chooses in the cramped camp.</summary>
    private static readonly Point CrampedHeadquarters = new(26, 21);

    /// <summary>The only oil source of the cramped camp; the start itself has none nearby.</summary>
    private static readonly Point CrampedCampOil = new(33, 26);

    /// <summary>Walls in a camp of 27 × 19 tiles with one passage to the south and shrinks its reserve.</summary>
    /// <param name="tile">The tile.</param>
    /// <returns>Whether the tile becomes rock.</returns>
    private static bool IsCrampedCampRock(Point tile)
    {
        var camp = new Rectangle(9, 8, 27, 19);
        if (!camp.Contains(tile))
        {
            bool isPassage = tile.Y >= camp.Bottom && tile.X >= 31 && tile.X <= 33;
            return tile.X < 48 && tile.Y < 48 && !isPassage;
        }

        int column = tile.X - CrampedHeadquarters.X;
        int row = tile.Y - CrampedHeadquarters.Y;
        return column % 3 == 0 && row % 3 == 0 && Math.Max(Math.Abs(column), Math.Abs(row)) > 6;
    }

    /// <summary>
    /// An infantryman whose position lies a sub-cell left of a free navigation cell, inside the tile of a building,
    /// still finds a new post: routes start at the navigation cell, never inside the building.
    /// </summary>
    [Fact]
    public void InfantryBesideABuildingFindsANewPost()
    {
        HeadlessMatch match = Create();
        CampDefenseManager defense = Player(match).Commander.Managers.OfType<CampDefenseManager>().Single();
        while (!Opening(match).IsDeploymentComplete && match.CurrentTick < 3000)
        {
            AdvanceDecision(match);
        }

        (Guid unitId, DefensePosition oldPost) = defense.AssignedPositions
            .First(assignment => match.State.Map.Entities.OfType<Infantry>().Any(unit => unit.Id == assignment.Key));
        Infantry infantry = Assert.Single(match.State.Map.Entities.OfType<Infantry>(), unit => unit.Id == unitId);
        Point cell = FindCellRightOfABuilding(match, infantry.DefinitionId);
        FixedVector2 corner = AiGeometry.GetPosition(cell);
        infantry.Position = FixedVector2.FromPixels(
            (int)(corner.X.RawValue >> Fixed64.FractionalBits) - 8, (int)(corner.Y.RawValue >> Fixed64.FractionalBits));
        Assert.Equal(cell, AiGeometry.GetCell(infantry.Position));
        Assert.NotEqual(cell, AiGeometry.GetTile(infantry.Position));

        BuildingDefinition definition = BuildingDefinitionCatalog.Get(
            CampBuildingSet.Resolve(GameSpriteFaction.Remnants).PowerStationDefinitionId);
        match.State.Map.AddEntity(new Building(AiGeometry.GetPosition(oldPost.Anchor),
            definition.MaximumHitPoints, ArgonPlayerId, definition.Id, definition.SpriteId)
        {
            State = StructureState.Operational,
        });

        for (int decision = 0; decision < 3; decision++)
        {
            AdvanceDecision(match);
        }

        Assert.True(defense.AssignedPositions.TryGetValue(unitId, out DefensePosition newPost));
        Assert.NotEqual(oldPost.Anchor, newPost.Anchor);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Finds a free navigation cell whose left neighbor tile belongs to one of Argon's buildings.</summary>
    /// <param name="match">The match.</param>
    /// <param name="infantryDefinitionId">The infantry that has to stand on the cell.</param>
    /// <returns>The cell.</returns>
    private static Point FindCellRightOfABuilding(HeadlessMatch match, int infantryDefinitionId)
    {
        var scope = new AiDecisionScope();
        var world = new AiWorldView(match.State, match.State.Production.Players[ArgonPlayerId], scope);
        AiSpatialQueries spatial = world.CreateSpatialQueries(ignoreFogOfWar: true);
        foreach (AiStructureObservation structure in world.OwnStructureObservations.OrderBy(structure => structure.Id))
        {
            Point anchor = AiGeometry.GetTile(structure.Position);
            Rectangle bounds = BuildingDefinitionCatalog.Get(structure.DefinitionId).Footprint
                .GetOccupiedTileBounds(anchor.X, anchor.Y);
            for (int row = bounds.Top; row < bounds.Bottom; row++)
            {
                var cell = new Point(bounds.Right, row);
                var inside = new Point(bounds.Right - 1, row);
                if (spatial.FindPathCosts(infantryDefinitionId, cell, 0).GetCost(cell) is not null &&
                    spatial.FindPathCosts(infantryDefinitionId, inside, 0).GetCost(inside) is null)
                {
                    scope.Invalidate();
                    return cell;
                }
            }
        }

        scope.Invalidate();
        throw new InvalidOperationException("No building has a free cell to its right.");
    }

    /// <summary>Ignores a visible ground unit when a cliff blocks every path to the camp.</summary>
    [Fact]
    public void UnreachableGroundEnemyDoesNotThreatenAnApproach()
    {
        HeadlessMatch match = Create(cliff: true);
        foreach (int column in CliffGapColumns)
        {
            match.State.Map.Tiles[column, CliffRow].Terrain = TerrainAttribute.CliffSouth;
        }

        UnitDefinition definition = UnitDefinitionCatalog.Get(
            CampBuildingSet.Resolve(GameSpriteFaction.Remnants).TankerDefinitionId);
        var enemy = new Vehicle(AiGeometry.GetPosition(new Point(20, CliffRow + 3)),
            definition.MaximumHitPoints, ArgonPlayerId + 1,
            definition.DefinitionId, definition.SpriteId);
        match.State.Map.AddEntity(enemy);

        AdvanceDecision(match);

        Assert.Contains(Player(match).Commander.WorldModel.Current!.VisibleEnemyUnits,
            observed => observed.Id == enemy.Id);
        CampDefenseManager defense = Player(match).Commander.Managers.OfType<CampDefenseManager>().Single();
        Assert.True(defense.ActiveThreats.Count == 0, string.Join(", ", defense.ActiveThreats.Select(threat =>
            $"{threat.Key}: ground={threat.Value.GroundPower}, air={threat.Value.AirPower}, " +
            $"visible={threat.Value.VisibleEnemies.Count}, unseen={threat.Value.UnseenAttack}")));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// A defender leaves its post once a mobile extractor sets off on a route across it, because a defender idling
    /// on a post never steps aside for the camp's own traffic.
    /// </summary>
    [Fact]
    public void DefenderLeavesAPostOnTheRouteOfADrivingExtractor()
    {
        HeadlessMatch match = Create(extraDefenders: 12);
        CampDefenseManager defense = Player(match).Commander.Managers.OfType<CampDefenseManager>().Single();
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        for (int decision = 0; decision < 8; decision++)
        {
            AdvanceDecision(match);
        }

        (Guid unitId, DefensePosition post) = defense.AssignedPositions
            .First(assignment => assignment.Value.SectorId >= 0 &&
                match.State.Map.Entities.OfType<Vehicle>().Any(vehicle => vehicle.Id == assignment.Key));
        (Point start, Point end, IReadOnlyList<Point> route) = FindRouteAcross(match,
            camp.MobileOilExtractorDefinitionId, post.Anchor);

        UnitDefinition definition = UnitDefinitionCatalog.Get(camp.MobileOilExtractorDefinitionId);
        var source = new OilPatch(AiGeometry.GetPosition(end), 0, 16);
        var extractor = new Vehicle(AiGeometry.GetPosition(start), definition.MaximumHitPoints, ArgonPlayerId,
            definition.DefinitionId, definition.SpriteId);
        match.State.Map.AddEntity(source);
        match.State.Map.AddEntity(extractor);
        extractor.AssignAction(UnitActionKind.DeployOilExtractor, source.Id, source.Position);

        for (int decision = 0; decision < 3; decision++)
        {
            AdvanceDecision(match);
        }

        Assert.True(defense.AssignedPositions.TryGetValue(unitId, out DefensePosition newPost));
        Assert.NotEqual(post.Anchor, newPost.Anchor);
        Assert.DoesNotContain(route, tile =>
            Math.Max(Math.Abs(tile.X - newPost.Anchor.X), Math.Abs(tile.Y - newPost.Anchor.Y)) <= 1);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// A defender leaves its post once a mobile headquarters drives across it, as on MLTI_04 under fog, where the
    /// opening's headquarters never got past a defender in a passage three tiles wide.
    /// </summary>
    [Fact]
    public void DefenderLeavesAPostOnTheRouteOfADrivingHeadquarters()
    {
        HeadlessMatch match = Create(extraDefenders: 12);
        CampDefenseManager defense = Player(match).Commander.Managers.OfType<CampDefenseManager>().Single();
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        for (int decision = 0; decision < 8; decision++)
        {
            AdvanceDecision(match);
        }

        (Guid unitId, DefensePosition post) = defense.AssignedPositions
            .First(assignment => assignment.Value.SectorId >= 0 &&
                match.State.Map.Entities.OfType<Vehicle>().Any(vehicle => vehicle.Id == assignment.Key));
        (Point start, Point end, IReadOnlyList<Point> route) = FindRouteAcross(match,
            camp.MobileHeadquartersDefinitionId, post.Anchor);

        UnitDefinition definition = UnitDefinitionCatalog.Get(camp.MobileHeadquartersDefinitionId);
        var headquarters = new Vehicle(AiGeometry.GetPosition(start), definition.MaximumHitPoints, ArgonPlayerId,
            definition.DefinitionId, definition.SpriteId);
        match.State.Map.AddEntity(headquarters);
        headquarters.AssignDestination(AiGeometry.GetPosition(end));

        for (int decision = 0; decision < 3; decision++)
        {
            AdvanceDecision(match);
        }

        Assert.True(defense.AssignedPositions.TryGetValue(unitId, out DefensePosition newPost));
        Assert.NotEqual(post.Anchor, newPost.Anchor);
        Assert.DoesNotContain(route, tile =>
            Math.Max(Math.Abs(tile.X - newPost.Anchor.X), Math.Abs(tile.Y - newPost.Anchor.Y)) <= 1);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Finds a straight route for a vehicle that passes a post, eight tiles to each side.</summary>
    /// <param name="match">The match.</param>
    /// <param name="unitDefinitionId">The vehicle.</param>
    /// <param name="post">The post the route has to pass.</param>
    /// <returns>The start, the end and the route's tiles.</returns>
    private static (Point Start, Point End, IReadOnlyList<Point> Route) FindRouteAcross(HeadlessMatch match,
        int unitDefinitionId, Point post)
    {
        var scope = new AiDecisionScope();
        var world = new AiWorldView(match.State, match.State.Production.Players[ArgonPlayerId], scope);
        AiSpatialQueries spatial = world.CreateSpatialQueries(ignoreFogOfWar: true);
        foreach (Point step in new[] { new Point(1, 0), new Point(0, 1) })
        {
            var start = new Point(post.X - step.X * 8, post.Y - step.Y * 8);
            var end = new Point(post.X + step.X * 8, post.Y + step.Y * 8);
            AiPathResult route = spatial.FindPath(unitDefinitionId, start, end, 8192);
            if (route.Status == AiSpatialQueryStatus.Reachable && route.Tiles.Any(tile =>
                    Math.Max(Math.Abs(tile.X - post.X), Math.Abs(tile.Y - post.Y)) <= 1))
            {
                scope.Invalidate();
                return (start, end, route.Tiles);
            }
        }

        scope.Invalidate();
        throw new InvalidOperationException("No straight route passes the post.");
    }

    /// <summary>
    /// A tanker that sets off to its extractor from off the lane of its route gets a lane for that trip, and a defender
    /// leaves a post on it, as on MLTI_04, where a new tanker came out on the far side of the power station.
    /// </summary>
    [Fact]
    public void DefenderLeavesAPostOnTheTripOfATanker()
    {
        HeadlessMatch match = Create(extraDefenders: 12);
        CampDefenseManager defense = Player(match).Commander.Managers.OfType<CampDefenseManager>().Single();
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        Assert.True(AiDocking.TryGetApproachTile(camp.OilExtractorDefinitionId, Opening(match).Site!.OilExtractorAnchor,
            out Point extractor));
        Vehicle? tanker = null;
        while (tanker is null)
        {
            Assert.True(match.CurrentTick < 6000, "The opening's tanker never appeared.");
            match.AdvanceTick();
            tanker = match.State.Map.Entities.OfType<Vehicle>().FirstOrDefault(vehicle =>
                vehicle.OwnerId == ArgonPlayerId && vehicle.DefinitionId == camp.TankerDefinitionId);
        }

        (Guid unitId, Point post, Point start, IReadOnlyList<Point> route) = FindTripAcrossAPost(match, defense, camp,
            extractor);
        tanker.Position = AiGeometry.GetPosition(start);
        for (int decision = 0; decision < 3; decision++)
        {
            AdvanceDecision(match);
        }

        Assert.True(defense.AssignedPositions.TryGetValue(unitId, out DefensePosition newPost));
        Assert.NotEqual(post, newPost.Anchor);
        Assert.DoesNotContain(route, tile =>
            Math.Max(Math.Abs(tile.X - newPost.Anchor.X), Math.Abs(tile.Y - newPost.Anchor.Y)) <= 1);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Finds a defender's post and a start eight tiles beyond it from which a tanker's trip passes it.</summary>
    /// <param name="match">The match.</param>
    /// <param name="defense">The camp defense with its assigned posts.</param>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <param name="extractor">The approach tile of the extractor the trip ends at.</param>
    /// <returns>The defender, its post, the start and the trip's tiles.</returns>
    private static (Guid UnitId, Point Post, Point Start, IReadOnlyList<Point> Route) FindTripAcrossAPost(
        HeadlessMatch match, CampDefenseManager defense, CampBuildingSet camp, Point extractor)
    {
        var scope = new AiDecisionScope();
        var world = new AiWorldView(match.State, match.State.Production.Players[ArgonPlayerId], scope);
        AiSpatialQueries spatial = world.CreateSpatialQueries(ignoreFogOfWar: true);
        foreach ((Guid unitId, DefensePosition post) in defense.AssignedPositions.OrderBy(assignment => assignment.Key))
        {
            var start = new Point(post.Anchor.X + 8 * Math.Sign(post.Anchor.X - extractor.X),
                post.Anchor.Y + 8 * Math.Sign(post.Anchor.Y - extractor.Y));
            AiPathResult route = spatial.FindPath(camp.TankerDefinitionId, start, extractor, 8192);
            if (post.SectorId >= 0 && route.Status == AiSpatialQueryStatus.Reachable && route.Tiles.Any(tile =>
                    Math.Max(Math.Abs(tile.X - post.Anchor.X), Math.Abs(tile.Y - post.Anchor.Y)) <= 1))
            {
                scope.Invalidate();
                return (unitId, post.Anchor, start, route.Tiles);
            }
        }

        scope.Invalidate();
        throw new InvalidOperationException("No tanker trip passes a post.");
    }

    /// <summary>Keeps every post off the tanker route between the first extractor and power station.</summary>
    [Fact]
    public void PostsLeaveTheTankerRouteFree()
    {
        HeadlessMatch match = Create();
        CampDefenseManager defense = Player(match).Commander.Managers.OfType<CampDefenseManager>().Single();
        HeadquartersSite site = Opening(match).Site!;
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        Assert.True(AiDocking.TryGetApproachTile(camp.OilExtractorDefinitionId, site.OilExtractorAnchor, out Point start));
        Assert.True(AiDocking.TryGetApproachTile(camp.PowerStationDefinitionId, site.PowerStationAnchor, out Point end));
        var scope = new AiDecisionScope();
        var world = new AiWorldView(match.State, match.State.Production.Players[ArgonPlayerId], scope);
        AiPathResult route = world.CreateSpatialQueries(ignoreFogOfWar: true)
            .FindPath(camp.TankerDefinitionId, start, end, 8192);
        scope.Invalidate();

        Assert.Equal(AiSpatialQueryStatus.Reachable, route.Status);
        Assert.DoesNotContain(defense.AvailablePositions, position => route.Tiles.Any(tile =>
            Math.Max(Math.Abs(tile.X - position.Anchor.X), Math.Abs(tile.Y - position.Anchor.Y)) <= 1));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// A free tile beside the headquarters that rock encloses is no origin of the camp's traffic: the posts are planned
    /// from routes that reach the camp's entrances.
    /// </summary>
    /// <remarks>
    /// The rock stands for a camp grown around its headquarters, as on MLTI_02, where the first free tile beside the
    /// headquarters reached 9 tiles and the camp defense found no entrance.
    /// </remarks>
    [Fact]
    public void EnclosedTileBesideTheHeadquartersIsNoTrafficOrigin()
    {
        HeadlessMatch match = Create(isRock: IsPocketRock);
        int definitionId = CampBuildingSet.Resolve(GameSpriteFaction.Remnants).MobileHeadquartersDefinitionId;
        var scope = new AiDecisionScope();
        var world = new AiWorldView(match.State, match.State.Production.Players[ArgonPlayerId], scope);
        AiSpatialQueries spatial = world.CreateSpatialQueries(ignoreFogOfWar: true);

        AiPathCostMap first = ExistingCampBuildings.FindTrafficReach(spatial, definitionId, PocketHeadquarters);
        AiPathCostMap open = ExistingCampBuildings.FindTrafficReach(spatial, definitionId, PocketHeadquarters,
            skipEnclosedOrigins: true);
        scope.Invalidate();

        var far = new Point(PocketHeadquarters.X + 20, PocketHeadquarters.Y);
        Assert.Null(first.GetCost(far));
        Assert.NotNull(open.GetCost(far));
        Assert.Null(open.GetCost(first.Start));
    }

    /// <summary>The headquarters tile of <see cref="IsPocketRock"/>, the lower right corner of its pocket.</summary>
    private static readonly Point PocketHeadquarters = new(60, 64);

    /// <summary>Encloses the eight by eight tiles up to <see cref="PocketHeadquarters"/> with a wall of rock.</summary>
    private static bool IsPocketRock(Point tile)
    {
        var wall = new Rectangle(PocketHeadquarters.X - 8, PocketHeadquarters.Y - 8, 10, 10);
        return wall.Contains(tile) && (tile.X == wall.Left || tile.X == wall.Right - 1 || tile.Y == wall.Top ||
            tile.Y == wall.Bottom - 1);
    }
}
