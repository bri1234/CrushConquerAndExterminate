/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.BuildingPlacement.Common;
using GameCoreLib.Actions;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;
using static GameAi.AiBotNeon.Tests.NeonTestMatch;

namespace GameAi.AiBotNeon.Tests;

/// <summary>Exercises Neon's opening against real movement, placement and transformation in headless matches.</summary>
public sealed class OpeningManagerTests
{
    /// <summary>Each faction deploys both starting buildings and spends no resources on further construction.</summary>
    /// <param name="faction">The faction controlled by Neon.</param>
    /// <param name="force">Whether the headquarters starts on wheels or already standing.</param>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants, HeadlessStartingForce.Standard)]
    [InlineData(GameSpriteFaction.Ashborn, HeadlessStartingForce.Standard)]
    [InlineData(GameSpriteFaction.Mechanoids, HeadlessStartingForce.Standard)]
    [InlineData(GameSpriteFaction.Remnants, HeadlessStartingForce.DeployedBase)]
    [InlineData(GameSpriteFaction.Ashborn, HeadlessStartingForce.DeployedBase)]
    [InlineData(GameSpriteFaction.Mechanoids, HeadlessStartingForce.DeployedBase)]
    public void DeploysOnlyTheOpeningBuildings(GameSpriteFaction faction, HeadlessStartingForce force)
    {
        var observer = new OpeningObserver();
        HeadlessMatch match = Create(faction, force, observer);
        CampBuildingSet camp = CampBuildingSet.Resolve(faction);
        var opening = Opening(match);
        Assert.NotNull(opening.Site);
        Assert.False(opening.IsCompleted);
        bool sawTransformation = false;

        Assert.True(AdvanceUntil(match, () =>
        {
            if (OwnBuildings(match).Any(building => building.State == StructureState.Transforming))
            {
                sawTransformation = true;
                Assert.False(opening.IsCompleted);
            }
            return opening.IsCompleted;
        }), "The opening never completed.");

        Assert.True(sawTransformation);
        Building[] buildings = OwnBuildings(match);
        Assert.Equal(2, buildings.Length);
        Building headquarters = Assert.Single(buildings, building => building.DefinitionId == camp.HeadquartersDefinitionId);
        Building extractor = Assert.Single(buildings, building => building.DefinitionId == camp.OilExtractorDefinitionId);
        Assert.All(buildings, building => Assert.Equal(StructureState.Operational, building.State));
        if (force == HeadlessStartingForce.Standard)
        {
            Assert.Equal(opening.Site!.HeadquartersAnchor, AiGeometry.GetTile(headquarters.Position));
        }
        OilPatch source = match.State.Map.Entities.OfType<OilPatch>().Single(patch => patch.Id == opening.Site!.OilPatchId);
        Assert.Equal(extractor.Id, source.OccupyingExtractorId);
        Assert.Equal(HeadlessMatchSetup.DefaultResources, match.State.Production.Players[PlayerId].Resources);
        Assert.Empty(match.State.Production.Orders);
        Assert.All(observer.Commands, command => Assert.True(command.Kind is
            GameCommandKind.Move or GameCommandKind.DeployHeadquarters or GameCommandKind.DeployOilExtractor));
        Assert.Contains(observer.Decisions, decision => decision is { Source: "OpeningManager", Decision: "OpeningComplete" });
        Assert.Contains(match.ComputerPlayers.OfType<NeonPlayerAi>().Single().DescribeState(), entry =>
            entry is { Source: "OpeningManager", Name: "Opening" } && entry.Values["completed"] is true);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Own blockers are moved beyond the footprint margin while the extractor keeps its deployment order.</summary>
    [Fact]
    public void ClearsOwnUnitsWithoutOverwritingExtractorDeployment()
    {
        var observer = new OpeningObserver();
        HeadlessMatch match = Create(observer: observer);
        var opening = Opening(match);
        Rectangle footprint = HeadquartersFootprint(match);
        Infantry blocker = match.State.Map.Entities.OfType<Infantry>().First(unit => unit.OwnerId == PlayerId);
        blocker.Position = AiGeometry.GetPosition(footprint.Center);
        Vehicle extractor = match.State.Map.Entities.OfType<Vehicle>().Single(vehicle =>
            vehicle.OwnerId == PlayerId && AiDeployableVehicles.IsMobileOilExtractor(vehicle.DefinitionId));

        for (int tick = 0; tick < 20; tick++)
        {
            match.AdvanceTick();
        }

        Assert.Contains(observer.Commands, command => command.UnitId == blocker.Id && command.Kind == GameCommandKind.Move);
        Rectangle margin = new(footprint.X - 2, footprint.Y - 2, footprint.Width + 4, footprint.Height + 4);
        Assert.False(margin.Contains(AiGeometry.GetTile(blocker.Destination)));
        Assert.Equal(UnitActionKind.DeployOilExtractor, extractor.PendingActionKind);
        Assert.Equal(opening.Site!.OilPatchId, extractor.TargetEntityId);
        Assert.DoesNotContain(observer.Commands, command => command.UnitId == extractor.Id && command.Kind == GameCommandKind.Move);
        Assert.True(AdvanceUntil(match, () => opening.IsCompleted), "The blocked opening never completed.");
        Assert.False(footprint.Contains(AiGeometry.GetTile(blocker.Position)));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>A foreign structure added after planning makes the headquarters use a nearby free anchor.</summary>
    [Fact]
    public void UsesAnAlternativeAnchorWhenThePlannedSiteIsBlocked()
    {
        HeadlessMatch match = Create();
        Point planned = Opening(match).Site!.HeadquartersAnchor;
        CampBuildingSet enemy = CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids);

        // The obstacle covers the anchor and extends away from the start, so it cannot enclose a vehicle that
        // still stands in the start formation.
        int offset = BuildingDefinitionCatalog.Get(enemy.PowerStationDefinitionId).Footprint.XOffsetInTiles;
        match.State.Map.AddEntity(CreateBuilding(enemy.PowerStationDefinitionId, planned.X - offset, planned.Y, ownerId: 2));

        Assert.True(AdvanceUntil(match, () => Opening(match).IsCompleted), "No alternative headquarters site was used.");

        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        Building headquarters = OwnBuildings(match).Single(building => building.DefinitionId == camp.HeadquartersDefinitionId);
        Point actual = AiGeometry.GetTile(headquarters.Position);
        Assert.NotEqual(planned, actual);
        Assert.InRange(BuildingSiteChecker.GetChebyshevDistance(planned, actual), 1, 4);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>The mobile extractor chooses the next safest usable source after its planned source disappears.</summary>
    [Fact]
    public void UsesTheNextRankedSourceWhenThePlannedSourceDisappears()
    {
        HeadlessMatch match = Create();
        var opening = Opening(match);
        match.State.Map.RemoveEntity(match.State.Map.Entities.OfType<OilPatch>().Single(patch => patch.Id == opening.Site!.OilPatchId));

        Assert.True(AdvanceUntil(match, () => opening.IsCompleted), "The replacement oil source was never used.");

        OilPatch[] patches = match.State.Map.Entities.OfType<OilPatch>().ToArray();
        OilPatch used = patches.Single(patch => patch.OccupyingExtractorId is { } id &&
            match.State.Map.Entities.Single(entity => entity.Id == id).OwnerId == PlayerId);
        Assert.NotEqual(opening.Site!.OilPatchId, used.Id);
        Assert.Equal(patches.Min(patch => opening.OilSafety[patch.Id]), opening.OilSafety[used.Id]);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>A source occupied by the opponent is abandoned even when it was chosen during preparation.</summary>
    [Fact]
    public void UsesAnotherSourceWhenTheOpponentTakesThePlannedSource()
    {
        HeadlessMatch match = Create();
        var opening = Opening(match);
        OilPatch source = match.State.Map.Entities.OfType<OilPatch>().Single(patch => patch.Id == opening.Site!.OilPatchId);
        CampBuildingSet enemy = CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids);
        Vehicle enemyExtractor = AddVehicle(match, enemy.MobileOilExtractorDefinitionId, source.Position, ownerId: 2);
        GameCommand deploy = GameCommand.DeployOilExtractor(2, 1, enemyExtractor.Id, source.Id);
        Assert.True(match.State.IsCommandValid(deploy));
        match.State.ApplyTick(match.CurrentTick + 1, [deploy]);
        Assert.True(AdvanceUntil(match, () => source.IsOccupied), "The opponent never occupied the planned source.");
        Assert.Equal(2, match.State.Map.Entities.Single(entity => entity.Id == source.OccupyingExtractorId).OwnerId);

        Assert.True(AdvanceUntil(match, () => opening.IsCompleted), "Neon never switched away from the occupied source.");
        Assert.Contains(match.State.Map.Entities.OfType<OilPatch>(), patch => patch.Id != source.Id &&
            patch.OccupyingExtractorId is { } id && match.State.Map.Entities.Single(entity => entity.Id == id).OwnerId == PlayerId);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>The absence of a suitable camp site still permits deployment near the start and at the nearest source.</summary>
    [Fact]
    public void FallsBackToTheStartAndNearestSourceWithoutACampSite()
    {
        HeadlessMatch match = Create(farOil: true);
        Assert.Null(Opening(match).Site);

        Assert.True(AdvanceUntil(match, () => Opening(match).IsCompleted), "The fallback opening never completed.");

        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        Building headquarters = OwnBuildings(match).Single(building => building.DefinitionId == camp.HeadquartersDefinitionId);
        Assert.InRange(BuildingSiteChecker.GetChebyshevDistance(new Point(20, 20), AiGeometry.GetTile(headquarters.Position)), 0, 4);
        OilPatch used = Assert.Single(match.State.Map.Entities.OfType<OilPatch>(), patch => patch.IsOccupied);
        Assert.Equal(new Point(95, 20), AiGeometry.GetTile(used.Position));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>A starting vehicle lost before deployment does not count as a successful opening.</summary>
    /// <param name="headquartersLost">Whether the headquarters vehicle or the oil extractor is removed.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MissingStartingVehicleDoesNotCompleteOpening(bool headquartersLost)
    {
        HeadlessMatch match = Create();
        Vehicle removed = match.State.Map.Entities.OfType<Vehicle>().Single(vehicle => vehicle.OwnerId == PlayerId &&
            (headquartersLost ? AiDeployableVehicles.IsMobileHeadquarters(vehicle.DefinitionId) :
                AiDeployableVehicles.IsMobileOilExtractor(vehicle.DefinitionId)));
        match.State.Map.RemoveEntity(removed);

        Assert.False(AdvanceUntil(match, () => Opening(match).IsCompleted, maximumTicks: 1000));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>The absence of starting vehicles does not count as successful deployment.</summary>
    /// <param name="force">The incomplete initial force.</param>
    [Theory]
    [InlineData(HeadlessStartingForce.UnitsWithoutProducers)]
    [InlineData(HeadlessStartingForce.ProducersWithoutHeadquarters)]
    public void IncompleteStartingForceDoesNotCompleteOpening(HeadlessStartingForce force)
    {
        HeadlessMatch match = Create(startingForce: force);

        Assert.False(AdvanceUntil(match, () => Opening(match).IsCompleted, maximumTicks: 100));
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Preparation adopts an already operational headquarters and extractor without further deployment commands.</summary>
    [Fact]
    public void StandingCampIsAlreadyCompleteDuringPreparation()
    {
        var observer = new OpeningObserver();
        HeadlessMatch match = Create(observer: observer, standingCamp: true);

        Assert.True(Opening(match).IsCompleted);
        for (int tick = 0; tick < 100; tick++)
        {
            match.AdvanceTick();
        }
        Assert.DoesNotContain(observer.Commands, command => command.Kind is GameCommandKind.DeployHeadquarters or GameCommandKind.DeployOilExtractor);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>Once complete, the opening issues no commands even if both buildings are lost and new vehicles appear.</summary>
    [Fact]
    public void CompletionIsPermanentAndStopsAllOpeningCommands()
    {
        var observer = new OpeningObserver();
        HeadlessMatch match = Create(observer: observer);
        Assert.True(AdvanceUntil(match, () => Opening(match).IsCompleted), "The opening never completed.");
        int count = observer.Commands.Count;
        foreach (Building building in OwnBuildings(match))
        {
            match.State.Map.RemoveEntity(building);
        }
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        AddVehicle(match, camp.MobileHeadquartersDefinitionId, AiGeometry.GetPosition(new Point(20, 20)));
        AddVehicle(match, camp.MobileOilExtractorDefinitionId, AiGeometry.GetPosition(new Point(24, 20)));

        for (int tick = 0; tick < 200; tick++)
        {
            match.AdvanceTick();
        }

        Assert.True(Opening(match).IsCompleted);
        Assert.Equal(count, observer.Commands.Count);
        Assert.Empty(match.CreateResult().AiFailures);
    }

    /// <summary>The same seed and initial map reproduce the selected site, completion tick and simulation state.</summary>
    [Fact]
    public void SeededOpeningIsRepeatable()
    {
        HeadlessMatch first = Create();
        HeadlessMatch second = Create();

        Assert.True(AdvanceUntil(first, () => Opening(first).IsCompleted));
        Assert.True(AdvanceUntil(second, () => Opening(second).IsCompleted));

        Assert.Equal(Opening(first).Site!.HeadquartersAnchor, Opening(second).Site!.HeadquartersAnchor);
        Assert.Equal(Opening(first).Site!.OilPatchId, Opening(second).Site!.OilPatchId);
        Assert.Equal(first.CurrentTick, second.CurrentTick);
        Assert.Equal(first.CreateResult().StateHash, second.CreateResult().StateHash);
    }

    /// <summary>Gets the living buildings owned by Neon.</summary>
    /// <param name="match">The running match.</param>
    private static Building[] OwnBuildings(HeadlessMatch match) => match.State.Map.Entities.OfType<Building>()
        .Where(building => building.OwnerId == PlayerId && !building.IsDestroyed).ToArray();

    /// <summary>Gets the footprint of the headquarters at the planned anchor.</summary>
    /// <param name="match">The prepared match with a selected site.</param>
    private static Rectangle HeadquartersFootprint(HeadlessMatch match)
    {
        Point anchor = Opening(match).Site!.HeadquartersAnchor;
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        return BuildingDefinitionCatalog.Get(camp.HeadquartersDefinitionId).Footprint.GetTileBounds(anchor.X, anchor.Y);
    }

    /// <summary>Adds a vehicle to the simulation for obstacle, source-occupation or post-opening exercises.</summary>
    /// <param name="match">The running match receiving the vehicle.</param>
    /// <param name="definitionId">The vehicle definition.</param>
    /// <param name="position">The vehicle's initial position.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <returns>The inserted vehicle.</returns>
    private static Vehicle AddVehicle(HeadlessMatch match, int definitionId, FixedVector2 position, int ownerId = PlayerId)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(definitionId);
        var vehicle = new Vehicle(position, definition.MaximumHitPoints, ownerId, definitionId, definition.SpriteId);
        match.State.Map.AddEntity(vehicle);
        return vehicle;
    }
}
