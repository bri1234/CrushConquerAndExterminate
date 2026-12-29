/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program. If not, see <http://www.gnu.org/licenses/>.
*/

using System.Text.Json;
using GameRecordingLib;

namespace GameReviewLib;

/// <summary>Provides default thresholds for reviewing recorded matches.</summary>
/// <remarks>
/// A JSON file can override any subset of the values; missing properties keep these defaults. The
/// values are starting points and are meant to be calibrated on reference runs.
/// </remarks>
public sealed record ReviewThresholds
{
    /// <summary>Gets the defaults.</summary>
    public static ReviewThresholds Default { get; } = new();

    /// <summary>Gets the build time of the first power station, as a multiple of its nominal time, that triggers.</summary>
    public double FirstIncomeBuildTimeFactor { get; init; } = 1.3;

    /// <summary>Gets the delivery gap, as a multiple of the median interval before it, that triggers.</summary>
    public double IncomeGapMedianFactor { get; init; } = 2.0;

    /// <summary>Gets the window before a gap whose delivery intervals form the median.</summary>
    public int IncomeGapWindowTicks { get; init; } = 6000;

    /// <summary>Gets the number of delivery intervals a median needs.</summary>
    public int IncomeGapMinimumIntervals { get; init; } = 3;

    /// <summary>Gets how long an extractor with oil may stay without a tanker.</summary>
    public int IdleSourceTicks { get; init; } = 600;

    /// <summary>Gets the largest tanker route between an extractor and its power station, in tiles of path cost, that does not trigger.</summary>
    public double RouteDistanceTiles { get; init; } = 8;

    /// <summary>Gets the route cost, as a multiple of the cheapest route to another own power station, that triggers.</summary>
    public double RouteAlternativeFactor { get; init; } = 2.0;

    /// <summary>Gets the route changes of one tanker within <see cref="RouteChangeWindowTicks"/> that do not trigger.</summary>
    public int RouteChangesPerWindow { get; init; } = 1;

    /// <summary>Gets the window in which route changes are counted.</summary>
    public int RouteChangeWindowTicks { get; init; } = 1200;

    /// <summary>Gets the route cost of a chosen source, as a multiple of the cheapest safe free source, that triggers.</summary>
    public double ExpansionCostFactor { get; init; } = 1.5;

    /// <summary>Gets the unspent resources that count as hoarding.</summary>
    public int UnspentResources { get; init; } = 2000;

    /// <summary>Gets how long hoarding may last.</summary>
    public int UnspentTicks { get; init; } = 2400;

    /// <summary>Gets the share of samples with zero resources that counts as income-bound play.</summary>
    public double ZeroResourceShare { get; init; } = 0.5;

    /// <summary>Gets the reference income per minute; income-bound play above it does not trigger.</summary>
    public double? ReferenceIncomePerMinute
    {
        get; init;
    }

    /// <summary>Gets how long the last damage counts as a known threat.</summary>
    public int ThreatMemoryTicks { get; init; } = 1200;

    /// <summary>Gets how long a producer may stay idle while a product is affordable.</summary>
    public int IdleProducerTicks { get; init; } = 600;

    /// <summary>Gets the number of cancelled copies of one order that counts as thrashing.</summary>
    public int ThrashCount { get; init; } = 3;

    /// <summary>Gets the window in which cancelled orders are counted.</summary>
    public int ThrashWindowTicks { get; init; } = 1200;

    /// <summary>Gets the build time of a building, as a multiple of its nominal time, that triggers.</summary>
    public double BuildTimeFactor { get; init; } = 1.3;

    /// <summary>Gets how long a unit may stay blocked.</summary>
    public int BlockedTicks { get; init; } = 200;

    /// <summary>Gets the radius around the headquarters that the bot defends.</summary>
    public double DefendedRadiusTiles { get; init; } = 40;

    /// <summary>
    /// Gets the shortest weapon range of an enemy ground unit, in tiles, that the defense checks test the camp against.
    /// </summary>
    /// <remarks>Units with a shorter range have to come so close that a gap in the towers matters less.</remarks>
    public double DefenseAttackerMinimumRangeTiles { get; init; } = 7;

    /// <summary>Gets the unanswered firing positions outside the camp's region that make a building exposed.</summary>
    public int DefenseGapOutsideCells { get; init; } = 5;

    /// <summary>Gets the unanswered firing positions outside the camp at which an exposed income building is a major finding.</summary>
    public int DefenseGapMajorCells { get; init; } = 20;

    /// <summary>Gets how long a building has to stay exposed before a defense check fires.</summary>
    public int DefenseGapMinimumTicks { get; init; } = 1200;

    /// <summary>Gets the share of its enemy positions a tower fires at downhill up to which it counts as not using a cliff.</summary>
    public double CliffAdvantageMaximumShare { get; init; } = 0.5;

    /// <summary>Gets how far from a tower better sites on a cliff are searched, in tiles.</summary>
    public int CliffAdvantageRadiusTiles { get; init; } = 4;

    /// <summary>Gets the share of a tower's enemy positions that a site on a cliff has to reach as well.</summary>
    public double CliffAdvantageCoverageShare { get; init; } = 0.8;

    /// <summary>Gets the additional enemy positions a site has to fire at downhill before it counts as better.</summary>
    public int CliffAdvantageExtraDownhillCells { get; init; } = 20;

    /// <summary>Gets the path cost, as a multiple of the cost without a new building, that counts as a detour.</summary>
    public double TrafficDetourFactor { get; init; } = 1.25;

    /// <summary>Gets the extra tiles a detour has to add before it counts.</summary>
    public double TrafficDetourMinimumTiles { get; init; } = 3;

    /// <summary>Gets the number of returns to a previous extractor that counts as oscillation.</summary>
    public int OscillationReturns { get; init; } = 2;

    /// <summary>Gets the window in which returns are counted.</summary>
    public int OscillationWindowTicks { get; init; } = 2400;

    /// <summary>Gets how long a player may make no progress at all.</summary>
    public int StallTicks { get; init; } = 6000;

    /// <summary>Gets the median reference time to defeat a passive opponent, or <see langword="null"/> when unknown.</summary>
    public int? ReferenceVictoryTicks
    {
        get; init;
    }

    /// <summary>Gets the victory time, as a multiple of the reference, that triggers.</summary>
    public double VictoryFactor { get; init; } = 2.0;

    /// <summary>Gets how long an enemy start may stay unknown: 3 min.</summary>
    public int ScoutingUnknownTicks { get; init; } = 3600;

    /// <summary>Gets how long an enemy start may stay unknown before the finding counts as major: 6 min.</summary>
    public int ScoutingMajorUnknownTicks { get; init; } = 7200;

    /// <summary>Gets the age of the information about an attacked enemy start that triggers: 2 min.</summary>
    public int ScoutingStaleTicks { get; init; } = 2400;

    /// <summary>Gets the distance from an enemy start within which an attack target counts as that start's.</summary>
    public int ScoutingStartRadiusTiles { get; init; } = 20;

    /// <summary>Gets the spread of the members' arrivals at a fight against a stronger force that triggers: 10 s.</summary>
    public int TricklingSpreadTicks { get; init; } = 200;

    /// <summary>Gets the time after the start of a fight within which members count as arriving: 1 min.</summary>
    public int TricklingWindowTicks { get; init; } = 1200;

    /// <summary>Gets the own lost value, as a multiple of the enemy's, that triggers in a self-started engagement.</summary>
    public double TradesLossFactor { get; init; } = 1.5;

    /// <summary>Gets the share of the squad's value whose loss makes a bad trade major.</summary>
    public double TradesMajorLossShare { get; init; } = 0.5;

    /// <summary>
    /// Reads thresholds from a JSON file; missing values keep their defaults.
    /// </summary>
    /// <param name="path">The thresholds file, or <see langword="null"/> for the defaults.</param>
    /// <returns>The thresholds.</returns>
    public static ReviewThresholds Load(string? path)
    {
        if (path is null)
        {
            return Default;
        }

        try
        {
            return JsonSerializer.Deserialize<ReviewThresholds>(File.ReadAllText(path), RecordingJson.Options)
                ?? Default;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"The thresholds file '{path}' is invalid: {exception.Message}", exception);
        }
    }
}
