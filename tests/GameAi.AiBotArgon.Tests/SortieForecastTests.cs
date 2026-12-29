/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameAi.AiBotArgon.Managers.Strategy;
using GameCoreLib;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameAi.AiBotArgon.Tests;

/// <summary>Verifies the sortie forecast, its correction during the match and the projection of the growth.</summary>
public sealed class SortieForecastTests
{
    /// <summary>A stronger army and an army that reaches the towers are forecast to trade better.</summary>
    [Fact]
    public void StrengthAndReachRaiseTheForecast()
    {
        var withoutReach = new SortieFeatures(TowerValue: 3600, TowerRange: 320, ArmyValue: 10000, OutrangingShare: 0);
        var withReach = withoutReach with { OutrangingShare = 1 };

        double weak = SortieForecast.LogTrade(10000, 8000, 4000, 30, withoutReach);
        double strong = SortieForecast.LogTrade(30000, 8000, 4000, 30, withoutReach);
        double reaching = SortieForecast.LogTrade(10000, 8000, 4000, 30, withReach);

        Assert.True(strong > weak);
        Assert.True(reaching > weak);
    }

    /// <summary>The correction moves toward the mean error of the sorties against an enemy, slowly at first.</summary>
    [Fact]
    public void TheCorrectionFollowsTheObservedTrades()
    {
        var calibration = new SortieCalibration();
        double lossOnly = SortieForecast.ObservedLogTrade(killed: 0, lost: 4500);

        calibration.Record(ownerId: 2, forecast: 0, killed: 0, lost: 4500);
        double afterOne = calibration.Correction(2);
        calibration.Record(ownerId: 2, forecast: 0, killed: 0, lost: 4500);
        calibration.Record(ownerId: 2, forecast: 0, killed: 0, lost: 4500);

        Assert.Equal(lossOnly / (1 + SortieCalibration.PriorSorties), afterOne, 6);
        Assert.True(calibration.Correction(2) < afterOne);
        Assert.Equal(0, calibration.Correction(3));
        Assert.True(calibration.Correction(2) >= -SortieCalibration.MaximumCorrection);
    }

    /// <summary>A place whose defense rises is projected stronger; the army's losses do not project it weaker.</summary>
    [Fact]
    public void TheProjectionExtendsTheGrowthOfTheLastMinutes()
    {
        var timing = new SortieTiming();
        var place = new Point(40, 40);
        int minute = 60 * GameRules.TicksPerSecond;

        timing.Observe(0, 10000, [new AttackCandidate(place, 2, 1000, 4000, 30)]);
        int tick = minute;
        Assert.Equal(8000, timing.ProjectDefense(tick, new AttackCandidate(place, 2, 1000, 6000, 30)));
        Assert.Equal(8000, timing.ProjectDefense(tick, new AttackCandidate(place, 2, 1000, 6000, 30)));
        Assert.Equal(14000, timing.ProjectArmy(tick, 12000));
        Assert.Equal(6000, timing.ProjectArmy(tick, 6000));
    }
}
