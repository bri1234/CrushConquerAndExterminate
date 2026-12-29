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

using System.Globalization;
using GameCoreLib.Ai;

namespace GameAi.AiBotArgon;

/// <summary>The settings of one Argon player, read from the configuration identifier of its lobby slot.</summary>
/// <remarks>
/// A configuration names a preset or gives a <c>priorities:D:A:E</c> literal with the relative priorities of
/// defense, attack and economy, each from 0 to 1. Without a configuration the <see cref="DefaultId"/> preset applies.
/// <para>
/// The strategy weighs them (<see cref="Managers.Strategy.StrategyManager"/>): the attack priority sets the
/// superiority the army needs before it attacks. An attack priority above the defense priority forms the army from the
/// opening's first delivery and keeps one long-range tower instead of two. A defense priority above the attack
/// priority adds a defender to the minimum of every camp approach and lets the army attack only with more units, up
/// to the full army. An economy priority above both adds an oil route, which does not wait for the other routes'
/// tankers and may lie a third farther from the camp.
/// </para>
/// </remarks>
public sealed record ArgonConfiguration
{
    /// <summary>The preset used when a slot names no configuration.</summary>
    public const string DefaultId = "balanced";

    /// <summary>The prefix of a literal with explicit priorities.</summary>
    private const string PrioritiesPrefix = "priorities:";

    /// <summary>The presets in display order with their priorities of defense, attack and economy.</summary>
    private static readonly (string Id, string DisplayName, ArgonConfiguration Configuration)[] Presets =
    [
        (DefaultId, "Balanced", new(defense: 1, attack: 1, economy: 1)),
        ("economy", "Economy", new(defense: 0, attack: 0, economy: 1)),
        ("defensive", "Defensive", new(defense: 1, attack: 0, economy: 1)),
        ("aggressive", "Aggressive", new(defense: 0, attack: 1, economy: 1)),
    ];

    /// <summary>Creates a configuration and checks that every priority lies between 0 and 1.</summary>
    /// <param name="defense">The relative priority of the camp defense.</param>
    /// <param name="attack">The relative priority of attacks.</param>
    /// <param name="economy">The relative priority of the income.</param>
    /// <exception cref="ArgumentOutOfRangeException">A priority lies outside 0 to 1.</exception>
    public ArgonConfiguration(double defense, double attack, double economy)
    {
        foreach (double value in new[] { defense, attack, economy })
        {
            if (!(value is >= 0 and <= 1))
            {
                throw new ArgumentOutOfRangeException(nameof(defense), "Priorities must lie between 0 and 1.");
            }
        }

        Defense = defense;
        Attack = attack;
        Economy = economy;
    }

    /// <summary>Gets the relative priority of the camp defense.</summary>
    public double Defense
    {
        get;
    }

    /// <summary>Gets the relative priority of attacks.</summary>
    public double Attack
    {
        get;
    }

    /// <summary>Gets the relative priority of the income.</summary>
    public double Economy
    {
        get;
    }

    /// <summary>Gets the presets a lobby offers, in display order.</summary>
    public static IReadOnlyList<PlayerAiConfiguration> Configurations { get; } = Array.AsReadOnly(
        Presets.Select(preset => new PlayerAiConfiguration(preset.Id, preset.DisplayName)).ToArray());

    /// <summary>Reads a configuration identifier.</summary>
    /// <param name="configurationId">A preset, a priorities literal, or null for the default.</param>
    /// <returns>The configuration.</returns>
    /// <exception cref="ArgumentException">The identifier is not a supported configuration.</exception>
    public static ArgonConfiguration Parse(string? configurationId)
    {
        string id = configurationId ?? DefaultId;
        foreach (var preset in Presets)
        {
            if (preset.Id == id)
            {
                return preset.Configuration;
            }
        }

        if (!id.StartsWith(PrioritiesPrefix, StringComparison.Ordinal))
        {
            throw new ArgumentException($"Unknown Argon configuration '{id}'.", nameof(configurationId));
        }

        string[] values = id[PrioritiesPrefix.Length..].Split(':');
        var priorities = new double[3];
        for (int i = 0; i < values.Length; i++)
        {
            if (values.Length != priorities.Length || !double.TryParse(values[i], NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out priorities[i]))
            {
                throw new ArgumentException(
                    $"The Argon configuration '{id}' needs three numbers as {PrioritiesPrefix}D:A:E.", nameof(configurationId));
            }
        }

        return new ArgonConfiguration(priorities[0], priorities[1], priorities[2]);
    }
}
