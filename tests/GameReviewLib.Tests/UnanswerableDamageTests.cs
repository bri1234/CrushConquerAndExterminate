/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Combat;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameReviewLib.Triggers;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameReviewLib.Tests;

/// <summary>Verifies which hits count as dealt from positions the target could not answer.</summary>
public sealed class UnanswerableDamageTests
{
    /// <summary>
    /// A shot down a cliff cannot be answered from below; the shot up the cliff does not pass, and on flat ground
    /// both sides can answer.
    /// </summary>
    [Fact]
    public void OnlyTheShotDownACliffIsUnanswerable()
    {
        var map = new GameMap(20, 20);
        var flat = new LineOfSight(map);
        Assert.False(UnanswerableDamage.IsUnanswerable(flat, new Point(10, 10), new Point(10, 14)));

        map.Tiles[10, 12].Terrain = TerrainAttribute.CliffSouth;
        var cliff = new LineOfSight(map);

        Assert.True(UnanswerableDamage.IsUnanswerable(cliff, new Point(10, 10), new Point(10, 14)));
        Assert.False(UnanswerableDamage.IsUnanswerable(cliff, new Point(10, 14), new Point(10, 10)));
    }
}
