/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.BuildingPlacement.CampLayout;
using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Headquarters;
using GameCoreLib.Ai;
using GameCoreLib.Headless;
using GameCoreLib.Map.Analysis;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;
using static GameAi.AiBotArgon.Tests.ArgonTestMatch;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies that the camp layout leaves every vehicle a factory releases a way out.</summary>
public sealed class VehicleReleaseTests
{
    /// <summary>
    /// The camp of MLTI_05 at its second start, moved onto open ground: the headquarters, the vehicle factory and the
    /// weapons building leave a corridor beside the factory, where the game releases its vehicles. A tower at the
    /// corridor's open end walls it off, so every later vehicle would be trapped.
    /// </summary>
    [Fact]
    public void TowerThatWallsOffTheFactorySideIsRejected()
    {
        HeadlessMatch match = Create();
        CampBuildingSet camp = CampBuildingSet.Resolve(GameSpriteFaction.Remnants);
        RegionMap regions = Opening(match).Regions!;
        var scope = new AiDecisionScope();
        var world = new AiWorldView(match.State, match.State.Production.Players[ArgonPlayerId], scope);
        AiSpatialQueries spatial = world.CreateSpatialQueries(ignoreFogOfWar: true);
        HeadquartersSiteOptions options = HeadquartersSiteOptions.Default;
        var sites = new BuildingSiteChecker(spatial, regions, options.BuildingSpacingInTiles,
            options.ChokepointClearanceInTiles);
        var headquarters = new Point(60, 64);
        AiPathCostMap traffic = ExistingCampBuildings.FindTrafficReach(spatial, camp.MobileHeadquartersDefinitionId,
            headquarters);
        AiPathCostMap tankers = spatial.FindPathCosts(camp.TankerDefinitionId, traffic.Start, int.MaxValue);
        var probe = new CampLayoutProbe(sites, regions, tankers, traffic, world.MapView.GetTerrain, camp, options);

        CampLayoutBuilding[] standing =
        [
            new(camp.HeadquartersDefinitionId, headquarters),
            new(camp.VehicleFactoryDefinitionId, new Point(64, 61)),
            new(camp.WeaponsBuildingDefinitionId, new Point(59, 60)),
        ];
        var tower = new CampLayoutBuilding(camp.LongRangeTowerDefinitionId, new Point(56, 64));

        Assert.True(probe.KeepsVehicleReleasesOpen(standing));
        Assert.False(probe.KeepsVehicleReleasesOpen([.. standing, tower]));
        scope.Invalidate();
    }
}
