/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.BuildingPlacement.CampLayout;
using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Headquarters;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Headless;
using GameCoreLib.Map.Analysis;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;
using static GameAi.AiBotArgon.Tests.ArgonTestMatch;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies the construction sites of the camp once a planned anchor is lost to another building.</summary>
public sealed class CampSiteFinderTests
{
    private static readonly CampBuildingSet Camp = CampBuildingSet.Resolve(GameSpriteFaction.Mechanoids);

    /// <summary>
    /// The case of MLTI_02 at start 0 for Mechanoids: the power station of an expansion stands in front of the door of
    /// the planned infantry factory. The lost anchor failed the traffic check of every other site, so the factory went
    /// to the nearest permitted position beside the headquarters, between the headquarters and the first power
    /// station. It has to go to a regular, spaced site of the camp instead.
    /// </summary>
    [Fact]
    public void LostPlannedAnchorLeavesTheCampSearchWorking()
    {
        HeadlessMatch match = Create(HeadlessStartingForce.DeployedBase, argonFaction: GameSpriteFaction.Mechanoids);
        HeadquartersSite site = Opening(match).Site!;
        RegionMap regions = Opening(match).Regions!;
        CampLayoutBuilding factory = PlannedInfantryFactory(site);
        AddBuilding(match, Camp.PowerStationDefinitionId, InFrontOfTheDoor(factory, Camp.PowerStationDefinitionId, 0));

        var scope = new AiDecisionScope();
        var world = new AiWorldView(match.State, match.State.Production.Players[ArgonPlayerId], scope);
        CampSiteChoice? choice = CampSiteFinder.Find(world, Camp, site, regions, [], [],
            Camp.InfantryFactoryDefinitionId, allowOwnUnits: true);

        Assert.Equal(CampSiteRule.CampSearch, choice?.Rule);
        var sites = new BuildingSiteChecker(world.Spatial, regions, HeadquartersSiteOptions.Default.BuildingSpacingInTiles, 0);
        BuildingArea area = BuildingSiteChecker.GetArea(Camp.InfantryFactoryDefinitionId, choice!.Value.Anchor);
        Assert.All(world.OwnStructureObservations, structure => Assert.False(sites.AreTooClose(
            BuildingSiteChecker.GetArea(structure.DefinitionId, AiGeometry.GetTile(structure.Position)), area)));
        scope.Invalidate();
    }

    /// <summary>
    /// A building that keeps its distance to the planned infantry factory but stands on the apron in front of its door
    /// makes the planned anchor useless. The factory goes to a regular site of the camp instead of a door it could
    /// not leave through.
    /// </summary>
    [Fact]
    public void PlannedFactoryWithABlockedDoorIsGivenUp()
    {
        HeadlessMatch match = Create(HeadlessStartingForce.DeployedBase, argonFaction: GameSpriteFaction.Mechanoids);
        HeadquartersSite site = Opening(match).Site!;
        RegionMap regions = Opening(match).Regions!;
        CampLayoutBuilding factory = PlannedInfantryFactory(site);
        Assert.Equal(new CampSiteChoice(factory.Anchor, CampSiteRule.PlannedAnchor), FindInfantryFactorySite(match));

        // The research building reserves no room around its cells, so one free row keeps it apart from the factory.
        AddBuilding(match, Camp.ResearchBuildingDefinitionId,
            InFrontOfTheDoor(factory, Camp.ResearchBuildingDefinitionId, 1));
        CampSiteChoice? choice = FindInfantryFactorySite(match);

        Assert.Equal(CampSiteRule.CampSearch, choice?.Rule);
        Assert.NotEqual(factory.Anchor, choice!.Value.Anchor);
    }

    /// <summary>Asks the camp layout for the site of the infantry factory.</summary>
    /// <param name="match">The match.</param>
    /// <returns>The chosen site.</returns>
    private static CampSiteChoice? FindInfantryFactorySite(HeadlessMatch match)
    {
        var scope = new AiDecisionScope();
        var world = new AiWorldView(match.State, match.State.Production.Players[ArgonPlayerId], scope);
        CampSiteChoice? choice = CampSiteFinder.Find(world, Camp, Opening(match).Site, Opening(match).Regions, [], [],
            Camp.InfantryFactoryDefinitionId, allowOwnUnits: true);
        scope.Invalidate();
        return choice;
    }

    /// <summary>Gets the planned infantry factory of the trial layout.</summary>
    /// <param name="site">The chosen headquarters site.</param>
    /// <returns>The planned factory.</returns>
    private static CampLayoutBuilding PlannedInfantryFactory(HeadquartersSite site) =>
        site.Layout.Single(building => building.BuildingDefinitionId == Camp.InfantryFactoryDefinitionId);

    /// <summary>Gets the anchor of a building whose occupied cells start below a factory's door.</summary>
    /// <param name="factory">The planned factory.</param>
    /// <param name="definitionId">The building in front of the door.</param>
    /// <param name="gap">The free rows between the factory and the building.</param>
    /// <returns>The anchor that puts the building's occupied cells under the door column.</returns>
    private static Point InFrontOfTheDoor(CampLayoutBuilding factory, int definitionId, int gap)
    {
        Rectangle occupied = BuildingSiteChecker.GetArea(factory.BuildingDefinitionId, factory.Anchor).Occupied;
        Point door = AiGeometry.GetTile(BuildingDoorCatalog.GetDoorPosition(factory.BuildingDefinitionId,
            CampSiteFinder.GetPosition(factory.BuildingDefinitionId, factory.Anchor)));
        Rectangle atOrigin = BuildingSiteChecker.GetArea(definitionId, Point.Zero).Occupied;
        return new Point(door.X - 1 - atOrigin.Left, occupied.Bottom + gap - atOrigin.Top);
    }

    /// <summary>Adds an operational own building on an anchor.</summary>
    /// <param name="match">The match.</param>
    /// <param name="definitionId">The building.</param>
    /// <param name="anchor">The anchor tile.</param>
    private static void AddBuilding(HeadlessMatch match, int definitionId, Point anchor)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        match.State.Map.AddEntity(new Building(CampSiteFinder.GetPosition(definitionId, anchor),
            definition.MaximumHitPoints, ArgonPlayerId, definition.Id, definition.SpriteId)
        {
            State = StructureState.Operational,
        });
    }
}
