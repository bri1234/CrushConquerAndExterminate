/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Managers.Base;
using GameAi.BuildingPlacement.Defense;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies the order in which the base manager hands out the planned tower sites.</summary>
public sealed class BaseManagerTests
{
    /// <summary>
    /// The camp of MLTI_02 at start 0: a pair of flanks at the near north entrance, a single site at the far south
    /// entrance that the tankers pass, and two cliff sites. The opening's two towers go to both entrances, the
    /// north one to the flank nearer to its passage.
    /// </summary>
    [Fact]
    public void EveryEntranceGetsOneTowerBeforeAnySecondOne()
    {
        CampEntrance north = Entrance(8, new Point(12, 39));
        CampEntrance south = Entrance(14, new Point(11, 63));
        TowerSite[] plan =
        [
            new(new Point(4, 37), TowerSiteKind.Entrance, north),
            new(new Point(15, 42), TowerSiteKind.Entrance, north),
            new(new Point(11, 57), TowerSiteKind.Entrance, south),
            new(new Point(19, 54), TowerSiteKind.Cliff),
            new(new Point(19, 46), TowerSiteKind.Cliff),
        ];

        IReadOnlyList<TowerSite> order = BaseManager.SpreadOverEntrances(plan);

        Assert.Equal(
            [new Point(15, 42), new Point(11, 57), new Point(4, 37), new Point(19, 54), new Point(19, 46)],
            order.Select(site => site.Anchor));
    }

    /// <summary>Creates an entrance with the given identity and passage center.</summary>
    /// <param name="id">The chokepoint identity.</param>
    /// <param name="center">The passage center.</param>
    /// <returns>The entrance.</returns>
    private static CampEntrance Entrance(int id, Point center) =>
        new(id, center, Vector2.UnitX, Vector2.UnitY, [center]);
}
