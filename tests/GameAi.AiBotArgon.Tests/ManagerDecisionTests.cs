/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Managers.CampDefense;
using GameAi.AiBotArgon.Managers.Opening;
using GameAi.AiBotArgon.Managers.Strategy;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Exercises the boundaries of independent camp decisions.</summary>
public sealed class ManagerDecisionTests
{
    /// <summary>Opening, replacement, station and skill limits apply in that order.</summary>
    [Theory]
    [InlineData(false, true, true, 4, 4, 1)]
    [InlineData(true, false, false, 4, 4, 2)]
    [InlineData(true, false, true, 4, 4, 3)]
    [InlineData(true, true, true, 3, 4, 3)]
    [InlineData(true, true, true, 4, 2, 2)]
    public void OilRoutesRespectBothLimits(bool ready, bool attacked, bool replacing, int stations, int skill, int expected)
    {
        var demand = OilRouteDemand.Evaluate(ready, attacked, false, 0, replacing, stations, skill);
        Assert.Equal(expected, demand.Routes);
    }

    /// <summary>A resumed extractor uses the nearest station with row then column breaking ties.</summary>
    [Fact]
    public void StandingCampChoosesTheStationByDistanceThenTile()
    {
        Point extractor = new(10, 10);
        Point[] stations = [new(7, 7), new(10, 11), new(11, 9), new(9, 9)];
        Assert.Equal(new Point(9, 9), StandingCamp.NearestStation(stations, extractor));
        Assert.Equal(new Point(9, 9), StandingCamp.NearestStation(stations.Reverse(), extractor));
    }

    /// <summary>A lost camp releases every candidate even when the regular army is full.</summary>
    [Theory]
    [InlineData(false, 4, 2, 4, 0)]
    [InlineData(false, 5, 2, 4, 1)]
    [InlineData(false, 8, 2, 2, 2)]
    [InlineData(true, 4, 2, 0, 4)]
    public void DefenderReleaseKeepsAMarginUntilCampLoss(bool lost, int available, int demand, int room, int expected)
    {
        Assert.Equal(expected, DefenderRelease.Count(lost, available, demand, room));
    }
}
