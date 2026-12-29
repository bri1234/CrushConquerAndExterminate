/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.BuildingPlacement.Common;
using GameAi.BuildingPlacement.Headquarters;
using GameAi.BuildingPlacement.Oil;
using GameCoreLib.Ai;
using GameCoreLib.Entity;
using GameCoreLib.Headless;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.SpriteFiles;
using Xunit;
using static GameAi.AiBotArgon.Tests.ArgonTestMatch;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies which oil sources count as the camp's edge and how the edge ranks.</summary>
/// <remarks>
/// The camp lies above a cliff line whose only gap, at columns 30 to 32 of the cliff row, is the camp's entrance.
/// </remarks>
public sealed class CampEdgeOilSourcesTests
{
    /// <summary>A source beside the entrance is the edge; one inside or one cutting off the entrance is not.</summary>
    [Theory]
    [InlineData(28, 30, true)]
    [InlineData(34, 31, true)]
    [InlineData(31, 30, false)]
    [InlineData(28, 27, false)]
    public void FindsSourcesBesideTheEntranceThatKeepItOpen(int tileX, int tileY, bool expected)
    {
        HeadlessMatch match = Create(cliff: true);
        var patch = new OilPatch(FixedVector2.FromPixels(tileX * MapTile.WidthInPixels,
            tileY * MapTile.HeightInPixels), 0, 16);
        patch.RestorePersistentState(new Guid(tileX * 1000 + tileY, 0, 0, [0, 0, 0, 0, 0, 0, 0, 0xED]));
        match.State.Map.AddEntity(patch);
        var world = new AiWorldView(match.State, match.State.Production.Players[ArgonPlayerId],
            new AiDecisionScope());

        IReadOnlySet<Guid> edge = CampEdgeOilSources.Find(world, Opening(match).Regions!,
            CampBuildingSet.Resolve(GameSpriteFaction.Remnants), Opening(match).Site!,
            PlacementMapSnapshot.Create(world, ignoreFogOfWar: true).OilPatches, HeadquartersSiteOptions.Default);

        Assert.Equal(expected, edge.Contains(patch.Id));
    }

    /// <summary>The edge ranks after inside sources but before a foreign region with a better defense rating.</summary>
    [Fact]
    public void EdgeRanksBetweenInsideAndForeignRegions()
    {
        var inside = new OilPatchSafety(IsThreatened: false, IsInsideCamp: true, IsAtCampEdge: false, 0.2);
        var edge = new OilPatchSafety(IsThreatened: false, IsInsideCamp: false, IsAtCampEdge: true, 0.49);
        var foreign = new OilPatchSafety(IsThreatened: false, IsInsideCamp: false, IsAtCampEdge: false, 0.63);
        var threatenedEdge = new OilPatchSafety(IsThreatened: true, IsInsideCamp: false, IsAtCampEdge: true, 0.49);

        Assert.Equal([inside, edge, foreign, threatenedEdge],
            new[] { threatenedEdge, foreign, edge, inside }.Order());
    }
}
