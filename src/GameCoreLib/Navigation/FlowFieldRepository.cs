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

using GameCoreLib.Production;

namespace GameCoreLib.Navigation;

/// <summary>
/// Retains flow fields referenced by active deterministic movement groups.
/// </summary>
internal sealed class FlowFieldRepository
{
    private readonly Dictionary<FlowFieldKey, FlowField> _fields = [];

    /// <summary>Gets the number of currently retained fields.</summary>
    internal int Count => _fields.Count;

    /// <summary>Removes every cached field after replacing the gameplay map.</summary>
    internal void Clear() => _fields.Clear();

    /// <summary>
    /// Removes fields that no active unit profile can use during the current tick.
    /// </summary>
    /// <param name="activeKeys">The complete set of active field keys.</param>
    internal void Retain(IReadOnlySet<FlowFieldKey> activeKeys)
    {
        ArgumentNullException.ThrowIfNull(activeKeys);
        foreach (FlowFieldKey key in _fields.Keys.Where(key => !activeKeys.Contains(key)).ToArray())
        {
            _fields.Remove(key);
        }
    }

    /// <summary>
    /// Gets an existing field or builds it from the current static navigation snapshot.
    /// </summary>
    /// <param name="key">The deterministic field identity.</param>
    /// <param name="navigationMap">The current static navigation snapshot.</param>
    /// <param name="definition">A unit definition matching the key profile.</param>
    /// <returns>The reusable complete field.</returns>
    internal FlowField GetOrCreate(
        FlowFieldKey key,
        UnitNavigationMap navigationMap,
        UnitDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(navigationMap);
        ArgumentNullException.ThrowIfNull(definition);
        if (key.Profile != FlowFieldNavigationProfile.Create(definition))
        {
            throw new ArgumentException("The unit definition does not match the flow-field key.");
        }

        if (!_fields.TryGetValue(key, out FlowField? field))
        {
            field = FlowFieldBuilder.Build(navigationMap, definition, key.ApproachBounds);
            _fields.Add(key, field);
        }

        return field;
    }
}
