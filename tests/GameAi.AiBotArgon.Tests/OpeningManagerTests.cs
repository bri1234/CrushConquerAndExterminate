/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Managers.Opening;
using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Headquarters;
using GameCoreLib.Actions;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;
using static GameAi.AiBotArgon.Tests.ArgonTestMatch;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies the opening manager's deployment and start of camp construction.</summary>
public sealed class OpeningManagerTests
{
    private static readonly CampBuildingSet Camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);

    /// <summary>At the regular start both vehicles still have to deploy.</summary>
    [Fact]
    public void RegularStartIsNotComplete()
    {
        HeadlessMatch match = Create();

        AdvanceDecision(match);

        Assert.Empty(match.CreateResult().AiFailures);
        Assert.False(Opening(match).IsDeploymentComplete);
    }

    /// <summary>Camp construction waits for the extractor after the headquarters becomes operational.</summary>
    [Fact]
    public void CampConstructionWaitsForDeployment()
    {
        HeadlessMatch match = Create();

        Assert.True(AdvanceUntil(match, () => match.State.Map.Entities.OfType<Building>().Any(building =>
                building.OwnerId == ArgonPlayerId && building.DefinitionId == Camp.HeadquartersDefinitionId &&
                building.State == StructureState.Operational)),
            "The headquarters never became operational.");

        Assert.False(Opening(match).IsDeploymentComplete);
        Assert.Contains(match.State.Map.Entities.OfType<Building>(), building =>
            building.OwnerId == ArgonPlayerId && building.DefinitionId == Camp.HeadquartersDefinitionId &&
            building.State == StructureState.Operational);
        Assert.DoesNotContain(match.State.Production.Orders, order =>
            order.PlayerId == ArgonPlayerId && order.DefinitionId == Camp.PowerStationDefinitionId);

        Assert.True(AdvanceUntil(match, () => Opening(match).IsDeploymentComplete), "The opening never completed.");
        Assert.True(AdvanceUntil(match, () => match.State.Map.Entities.OfType<StructureEntity>().Any(structure =>
            structure.OwnerId == ArgonPlayerId && structure.DefinitionId == Camp.PowerStationDefinitionId) ||
            match.State.Production.Orders.Any(order =>
                order.PlayerId == ArgonPlayerId && order.DefinitionId == Camp.PowerStationDefinitionId)),
            "The first building never started.");
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>A standing headquarters alone is not enough while the mobile extractor still has to deploy.</summary>
    [Fact]
    public void StandingHeadquartersWaitsForTheExtractor()
    {
        HeadlessMatch match = Create(HeadlessStartingForce.DeployedBase);

        AdvanceDecision(match);

        Assert.False(Opening(match).IsDeploymentComplete);
    }

    /// <summary>Deployment stays complete after a standing camp loses its extractor.</summary>
    [Fact]
    public void StandingCampDeploymentIsCompleteForGood()
    {
        HeadlessMatch match = Create(HeadlessStartingForce.DeployedBase);
        Building extractor = AddOperationalExtractor(match, 32, 26);

        AdvanceDecision(match);
        Assert.True(Opening(match).IsDeploymentComplete);

        match.State.Map.RemoveEntity(extractor);
        AdvanceDecision(match);
        Assert.True(Opening(match).IsDeploymentComplete);
    }

    /// <summary>Without a headquarters or extractor to deploy the deployment stage ends immediately.</summary>
    [Fact]
    public void NothingToDeployCompletesDeployment()
    {
        HeadlessMatch match = Create(HeadlessStartingForce.UnitsWithoutProducers);

        AdvanceDecision(match);

        Assert.Empty(match.CreateResult().AiFailures);
        Assert.True(Opening(match).IsDeploymentComplete);
    }

    /// <summary>The first decision sends the mobile extractor to the site's oil source.</summary>
    [Fact]
    public void FirstDecisionSendsTheExtractorToTheSiteSource()
    {
        HeadlessMatch match = Create();

        AdvanceDecision(match);

        Vehicle extractor = match.State.Map.Entities.OfType<Vehicle>().Single(vehicle =>
            vehicle.OwnerId == ArgonPlayerId && AiDeployableVehicles.IsMobileOilExtractor(vehicle.DefinitionId));
        Assert.Equal(UnitActionKind.DeployOilExtractor, extractor.PendingActionKind);
        Assert.Equal(Opening(match).Site!.OilPatchId, extractor.TargetEntityId);
    }

    /// <summary>The extractor deploys on the site's oil source.</summary>
    [Fact]
    public void ExtractorDeploysOnTheSiteSource()
    {
        HeadlessMatch match = Create();
        OilPatch source = match.State.Map.Entities.OfType<OilPatch>().Single(patch => patch.Id == Opening(match).Site!.OilPatchId);

        Assert.True(AdvanceUntil(match, () => source.OccupyingExtractorId is not null), "The extractor never deployed.");
        Assert.Equal(ArgonPlayerId, match.State.Map.Entities.Single(entity => entity.Id == source.OccupyingExtractorId).OwnerId);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>With the headquarters already standing, the opening is complete once the extractor has deployed.</summary>
    [Fact]
    public void StandingHeadquartersCompletesWithTheExtractor()
    {
        HeadlessMatch match = Create(HeadlessStartingForce.DeployedBase);

        Assert.True(AdvanceUntil(match, () => Opening(match).IsDeploymentComplete), "The opening never completed.");
        Assert.Contains(match.State.Map.Entities.OfType<Building>(), building =>
            building.OwnerId == ArgonPlayerId && building.DefinitionId == Camp.OilExtractorDefinitionId);
    }

    /// <summary>An own unit standing on the headquarters site is sent off it, with the margin kept free.</summary>
    [Fact]
    public void OwnUnitIsSentOffTheSite()
    {
        HeadlessMatch match = Create();
        Rectangle site = HeadquartersFootprint(match);
        Infantry infantry = match.State.Map.Entities.OfType<Infantry>().First(unit => unit.OwnerId == ArgonPlayerId);
        Point previousDestination = AiGeometry.GetTile(infantry.Destination);
        infantry.Position = AiGeometry.GetPosition(site.Center);

        AdvanceDecision(match);

        Point destination = AiGeometry.GetTile(infantry.Destination);
        Assert.NotEqual(previousDestination, destination);
        Assert.False(new Rectangle(site.X - 2, site.Y - 2, site.Width + 4, site.Height + 4).Contains(destination),
            $"The unit is sent to {destination}, too close to the site {site}.");
        Assert.True(AdvanceUntil(match, () => !site.Contains(AiGeometry.GetTile(infantry.Position))),
            "The unit never left the site.");
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// An own unit on the site of the extractor's source makes the extractor wait while it is sent off, instead of
    /// giving the source up after three lost orders, as on MLTI_11.
    /// </summary>
    [Fact]
    public void ExtractorWaitsForOwnUnitsToLeaveItsSite()
    {
        HeadlessMatch match = Create();
        HeadquartersSite site = Opening(match).Site!;
        OilPatch source = match.State.Map.Entities.OfType<OilPatch>().Single(patch => patch.Id == site.OilPatchId);
        Vehicle extractor = match.State.Map.Entities.OfType<Vehicle>().Single(vehicle =>
            vehicle.OwnerId == ArgonPlayerId && AiDeployableVehicles.IsMobileOilExtractor(vehicle.DefinitionId));
        Infantry infantry = match.State.Map.Entities.OfType<Infantry>().First(unit => unit.OwnerId == ArgonPlayerId);
        Rectangle footprint = BuildingDefinitionCatalog.Get(Camp.OilExtractorDefinitionId).Footprint
            .GetTileBounds(site.OilExtractorAnchor.X, site.OilExtractorAnchor.Y);
        Point start = AiGeometry.GetTile(extractor.Position);
        Point blocked = new[]
            {
                new Point(footprint.Left, footprint.Top), new Point(footprint.Right - 1, footprint.Top),
                new Point(footprint.Left, footprint.Bottom - 1), new Point(footprint.Right - 1, footprint.Bottom - 1),
            }
            .MinBy(corner => BuildingSiteChecker.GetChebyshevDistance(corner, start));
        while (BuildingSiteChecker.GetChebyshevDistance(AiGeometry.GetTile(extractor.Position), site.OilExtractorAnchor) > 2)
        {
            Assert.True(match.CurrentTick < 3600, "The extractor never came near its source.");
            match.AdvanceTick();
        }

        for (int tick = 0; tick < 200; tick++)
        {
            infantry.Position = AiGeometry.GetPosition(blocked);
            match.AdvanceTick();
        }

        Assert.Null(source.OccupyingExtractorId);
        Assert.True(AdvanceUntil(match, () => source.OccupyingExtractorId is not null, match.CurrentTick + 1200),
            "The extractor never deployed on the site's source.");
        Assert.Equal(extractor.Id, source.OccupyingExtractorId);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>The mobile extractor starting on the site is not moved off it but leaves on its way to its source.</summary>
    [Fact]
    public void ExtractorLeavesTheSiteByItself()
    {
        HeadlessMatch match = Create();
        Rectangle site = HeadquartersFootprint(match);
        Vehicle extractor = match.State.Map.Entities.OfType<Vehicle>().Single(vehicle =>
            vehicle.OwnerId == ArgonPlayerId && AiDeployableVehicles.IsMobileOilExtractor(vehicle.DefinitionId));
        Assert.True(site.Contains(AiGeometry.GetTile(extractor.Position)), "The test expects the extractor to start on the site.");

        Assert.True(AdvanceUntil(match, () =>
        {
            Assert.True(match.CurrentTick == 0 || extractor.TargetEntityId == Opening(match).Site!.OilPatchId,
                "The extractor was given another order.");
            return !site.Contains(AiGeometry.GetTile(extractor.Position));
        }), "The extractor never left the site.");
    }

    /// <summary>
    /// The headquarters does not deploy while the mobile extractor stands right beside its site: deployed next to the
    /// passing extractor, it trapped the extractor in a gap of its footprint on 7 converted maps.
    /// </summary>
    [Fact]
    public void HeadquartersWaitsWhileTheExtractorDrivesPast()
    {
        HeadlessMatch match = Create();
        Rectangle site = HeadquartersFootprint(match);
        FixedVector2 beside = AiGeometry.GetPosition(new Point(site.Right, site.Top));
        Vehicle extractor = match.State.Map.Entities.OfType<Vehicle>().Single(vehicle =>
            vehicle.OwnerId == ArgonPlayerId && AiDeployableVehicles.IsMobileOilExtractor(vehicle.DefinitionId));
        while (match.CurrentTick < 500)
        {
            extractor.Position = beside;
            AdvanceDecision(match);
        }

        Assert.False(HeadquartersStands(match), "The headquarters deployed beside the extractor.");
        Assert.True(AdvanceUntil(match, () => HeadquartersStands(match)), "The headquarters never deployed.");
        Assert.Empty(match.CreateResult().AiFailures);

        static bool HeadquartersStands(HeadlessMatch match) => match.State.Map.Entities.OfType<Building>().Any(
            building => building.OwnerId == ArgonPlayerId && building.DefinitionId == Camp.HeadquartersDefinitionId);
    }

    /// <summary>
    /// Without a chosen site, the extractor passes over a nearer source on whose extractor's approach cell no tanker
    /// can stand: on 17 converted runs without a site the extractor stood on such a source, and the camp never got a
    /// delivery.
    /// </summary>
    [Fact]
    public void WithoutSiteTheExtractorSkipsASourceWithoutTankerApproach()
    {
        var near = new Point(60, 20);
        Assert.True(AiDocking.TryGetApproachTile(Camp.OilExtractorDefinitionId, near, out Point approach));
        HeadlessMatch match = Create(farOil: true, extraOil: [near], isRock: tile => tile == approach);
        Assert.Null(Opening(match).Site);

        Assert.True(AdvanceUntil(match, () => Opening(match).IsDeploymentComplete, maximumTicks: 6000),
            "The opening never completed.");
        OilPatch used = match.State.Map.Entities.OfType<OilPatch>()
            .Single(patch => patch.OccupyingExtractorId is not null);
        Assert.Equal(new Point(95, 20), AiGeometry.GetTile(used.Position));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>The corner of an anchor tile, where the mobile headquarters is sent, lies in that tile.</summary>
    [Theory]
    [InlineData(0, 0)]
    [InlineData(25, 19)]
    [InlineData(127, 127)]
    public void AnchorCornerLiesInTheAnchorTile(int x, int y)
    {
        var anchor = new Point(x, y);

        Assert.Equal(anchor, AiGeometry.GetTile(AiGeometry.GetPosition(anchor)));
    }

    /// <summary>At the regular start the headquarters deploys exactly on the chosen anchor and the opening completes.</summary>
    [Fact]
    public void RegularStartDeploysTheCampOnTheSite()
    {
        HeadlessMatch match = Create();

        Assert.True(AdvanceUntil(match, () => Opening(match).IsDeploymentComplete), "The opening never completed.");
        Building headquarters = match.State.Map.Entities.OfType<Building>().Single(building =>
            building.OwnerId == ArgonPlayerId && building.DefinitionId == Camp.HeadquartersDefinitionId);
        Assert.Equal(Opening(match).Site!.HeadquartersAnchor, AiGeometry.GetTile(headquarters.Position));
        Assert.Equal(StructureState.Operational, headquarters.State);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>The same start deploys the camp at the same tick into the same places.</summary>
    /// <remarks>
    /// The state hashes of two test matches differ from the first tick, because the oil sources of the test map get
    /// new identifiers each time, so the test compares Argon's entities instead.
    /// </remarks>
    [Fact]
    public void OpeningIsDeterministic()
    {
        HeadlessMatch first = Create();
        HeadlessMatch second = Create();

        Assert.True(AdvanceUntil(first, () => Opening(first).IsDeploymentComplete), "The opening never completed.");
        Assert.True(AdvanceUntil(second, () => Opening(second).IsDeploymentComplete), "The opening never completed.");
        Assert.Equal(first.CurrentTick, second.CurrentTick);
        Assert.Equal(ArgonEntities(first), ArgonEntities(second));
    }

    /// <summary>Describes every entity of the Argon player by type, definition, tile and lifecycle state.</summary>
    private static string[] ArgonEntities(HeadlessMatch match) =>
        match.State.Map.Entities.Where(entity => entity.OwnerId == ArgonPlayerId)
            .Select(entity => $"{entity.GetType().Name} {(entity as MobileEntity)?.DefinitionId ?? (entity as StructureEntity)?.DefinitionId} " +
                $"{AiGeometry.GetTile(entity.Position)} {(entity as StructureEntity)?.State}")
            .Order(StringComparer.Ordinal)
            .ToArray();

    /// <summary>A foreign building on the anchor makes the headquarters deploy on a free anchor nearby.</summary>
    [Fact]
    public void ForeignObstacleMovesTheHeadquartersNearby()
    {
        HeadlessMatch match = Create();
        Point anchor = Opening(match).Site!.HeadquartersAnchor;
        BuildingDefinition obstacle = BuildingDefinitionCatalog.Get(CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids).PowerStationDefinitionId);

        // The obstacle covers the anchor and extends away from the start, so it cannot enclose a vehicle that
        // still stands in the start formation.
        Point obstacleAnchor = new(anchor.X - obstacle.Footprint.XOffsetInTiles, anchor.Y);
        match.State.Map.AddEntity(new Building(AiGeometry.GetPosition(obstacleAnchor), obstacle.MaximumHitPoints,
            ArgonPlayerId + 1, obstacle.Id, obstacle.SpriteId) { State = StructureState.Operational });

        Assert.True(AdvanceUntil(match, () => Opening(match).IsDeploymentComplete), "The opening never completed.");
        Point deployed = AiGeometry.GetTile(match.State.Map.Entities.OfType<Building>().Single(building =>
            building.OwnerId == ArgonPlayerId && building.DefinitionId == Camp.HeadquartersDefinitionId).Position);
        Assert.NotEqual(anchor, deployed);
        Assert.InRange(BuildingSiteChecker.GetChebyshevDistance(anchor, deployed), 1, 4);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>When the site's source disappears, the extractor deploys on the safest remaining source.</summary>
    [Fact]
    public void LostSourceSendsTheExtractorToTheNextSafestSource()
    {
        HeadlessMatch match = Create();
        OpeningManager opening = Opening(match);
        AdvanceDecision(match);
        match.State.Map.RemoveEntity(match.State.Map.Entities.OfType<OilPatch>().Single(patch => patch.Id == opening.Site!.OilPatchId));

        Assert.True(AdvanceUntil(match, () => opening.IsDeploymentComplete), "The opening never completed.");
        OilPatch[] patches = match.State.Map.Entities.OfType<OilPatch>().ToArray();
        OilPatch used = patches.Single(patch => patch.OccupyingExtractorId is { } extractor &&
            match.State.Map.Entities.Single(entity => entity.Id == extractor).OwnerId == ArgonPlayerId);
        Assert.Equal(patches.Min(patch => opening.OilSafety[patch.Id]), opening.OilSafety[used.Id]);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// Without a chosen site, the headquarters deploys at its start and the extractor goes to the nearest source.
    /// </summary>
    [Fact]
    public void WithoutSiteTheCampDeploysAtTheStart()
    {
        HeadlessMatch match = Create(farOil: true);
        Assert.Null(Opening(match).Site);

        Assert.True(AdvanceUntil(match, () => Opening(match).IsDeploymentComplete, maximumTicks: 6000), "The opening never completed.");
        Point deployed = AiGeometry.GetTile(match.State.Map.Entities.OfType<Building>().Single(building =>
            building.OwnerId == ArgonPlayerId && building.DefinitionId == Camp.HeadquartersDefinitionId).Position);
        Assert.InRange(BuildingSiteChecker.GetChebyshevDistance(new Point(20, 20), deployed), 0, 4);
        OilPatch used = match.State.Map.Entities.OfType<OilPatch>().Single(patch => patch.OccupyingExtractorId is not null);
        Assert.Equal(new Point(95, 20), AiGeometry.GetTile(used.Position));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>
    /// When no site passes the selection rules, the opening still takes the best supply of the relaxed rules, without
    /// a layout of the other buildings, and the headquarters deploys there, as on MLTI_09 for the Ashborn at start 2.
    /// Here the start lies in a closed pocket that no camp can be left from.
    /// </summary>
    [Fact]
    public void WithoutACompleteLayoutTheCampTakesTheBestSupply()
    {
        HeadlessMatch match = Create(isRock: IsClosedPocketRock, extraOil: [new Point(15, 25)]);
        HeadquartersSite? site = Opening(match).Site;

        Assert.NotNull(site);
        Assert.False(site.KeepsEntrancesOpen);
        Assert.Equal([Camp.HeadquartersDefinitionId, Camp.PowerStationDefinitionId, Camp.OilExtractorDefinitionId],
            site.Layout.Select(building => building.BuildingDefinitionId));
        Assert.True(AdvanceUntil(match, () => Opening(match).IsDeploymentComplete, maximumTicks: 6000),
            "The opening never completed.");
        Point deployed = AiGeometry.GetTile(match.State.Map.Entities.OfType<Building>().Single(building =>
            building.OwnerId == ArgonPlayerId && building.DefinitionId == Camp.HeadquartersDefinitionId).Position);
        Assert.InRange(BuildingSiteChecker.GetChebyshevDistance(site.HeadquartersAnchor, deployed), 0, 4);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Selects the rock around a closed pocket of 16 by 16 tiles at Argon's start.</summary>
    private static bool IsClosedPocketRock(Point tile) =>
        tile.X < 40 && tile.Y < 40 && !(tile.X is >= 12 and <= 27 && tile.Y is >= 12 and <= 27);

    /// <summary>Gets the tiles of the headquarters at the chosen site.</summary>
    private static Rectangle HeadquartersFootprint(HeadlessMatch match)
    {
        Point anchor = Opening(match).Site!.HeadquartersAnchor;
        return BuildingDefinitionCatalog.Get(Camp.HeadquartersDefinitionId).Footprint.GetTileBounds(anchor.X, anchor.Y);
    }

    /// <summary>Advances decision by decision until a condition holds or a time limit passes.</summary>
    /// <param name="match">The match to advance.</param>
    /// <param name="condition">The condition to wait for.</param>
    /// <param name="maximumTicks">The tick after which the condition is given up.</param>
    /// <returns>Whether the condition held within the limit.</returns>
    private static bool AdvanceUntil(HeadlessMatch match, Func<bool> condition, int maximumTicks = 3600)
    {
        while (!condition())
        {
            if (match.CurrentTick >= maximumTicks)
            {
                return false;
            }

            AdvanceDecision(match);
        }

        return true;
    }

    /// <summary>Adds an operational oil extractor of the Argon player on a tile.</summary>
    private static Building AddOperationalExtractor(HeadlessMatch match, int x, int y)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(Camp.OilExtractorDefinitionId);
        var extractor = new Building(FixedVector2.FromPixels(x * MapTile.WidthInPixels, y * MapTile.HeightInPixels),
            definition.MaximumHitPoints, ArgonPlayerId, definition.Id, definition.SpriteId)
        {
            State = StructureState.Operational,
        };
        match.State.Map.AddEntity(extractor);
        return extractor;
    }
}
