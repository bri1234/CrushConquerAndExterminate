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

using GameApp.UI;
using Microsoft.Xna.Framework.Input;

namespace GameApp.GameScreen;

/// <summary>
/// Holds the ten numbered unit groups a player builds during a match.
/// </summary>
/// <remarks>
/// The groups are local to the player at this machine, like the current selection: nothing in
/// the deterministic simulation depends on them, they are never sent to another peer, and they
/// go away with the match rather than being written into a save.
/// </remarks>
internal sealed class UnitControlGroups
{
    /// <summary>The number of groups, addressed by the digits zero through nine.</summary>
    internal const int GroupCount = 10;

    private readonly List<Guid>[] _groups =
        [.. Enumerable.Range(0, GroupCount).Select(_ => new List<Guid>())];

    /// <summary>
    /// Stores one set of units as a group, replacing whatever the group held before.
    /// </summary>
    /// <param name="group">The group number from zero through nine.</param>
    /// <param name="unitIds">The units to store, in selection order.</param>
    internal void Assign(int group, IEnumerable<Guid> unitIds)
    {
        ArgumentNullException.ThrowIfNull(unitIds);
        List<Guid> members = Require(group);
        members.Clear();
        foreach (Guid unitId in unitIds)
        {
            if (unitId != Guid.Empty && !members.Contains(unitId))
            {
                members.Add(unitId);
            }
        }
    }

    /// <summary>
    /// Gets the members of one group.
    /// </summary>
    /// <param name="group">The group number from zero through nine.</param>
    /// <returns>The stored units, which is empty for a group that was never filled.</returns>
    internal IReadOnlyList<Guid> Get(int group) => Require(group);

    /// <summary>
    /// Drops every member that is no longer among the living units.
    /// </summary>
    /// <param name="livingUnitIds">The units that are still alive on the map.</param>
    internal void RemoveMissing(IReadOnlyCollection<Guid> livingUnitIds)
    {
        ArgumentNullException.ThrowIfNull(livingUnitIds);
        foreach (List<Guid> members in _groups)
        {
            members.RemoveAll(unitId => !livingUnitIds.Contains(unitId));
        }
    }

    /// <summary>
    /// Finds the group one unit belongs to.
    /// </summary>
    /// <param name="unitId">The unit to look up.</param>
    /// <returns>The lowest group holding the unit, or <see langword="null"/> for none.</returns>
    /// <remarks>
    /// A unit may be stored in several groups. The overlay has room for one digit, and the
    /// lowest one is the answer that does not change when a later group is rebuilt.
    /// </remarks>
    internal int? FindGroup(Guid unitId)
    {
        for (int group = 0; group < GroupCount; group++)
        {
            if (_groups[group].Contains(unitId))
            {
                return group;
            }
        }

        return null;
    }

    /// <summary>Empties every group.</summary>
    internal void Clear()
    {
        foreach (List<Guid> members in _groups)
        {
            members.Clear();
        }
    }

    /// <summary>
    /// Reads a control-group key press.
    /// </summary>
    /// <param name="keyboard">The current keyboard edge and modifier state.</param>
    /// <param name="group">Receives the addressed group number.</param>
    /// <param name="isAssignment">Receives whether the press stores instead of recalls.</param>
    /// <returns>Whether a control-group key was newly pressed.</returns>
    /// <remarks>
    /// Control stores the selection, the bare digit recalls it. Alt and Shift are the modifiers
    /// of the forced attack and the gathering point, so a digit pressed with either of them held
    /// is left alone rather than throwing the selection away mid-gesture.
    /// </remarks>
    internal static bool TryGetControlGroupInput(
        KeyboardEdge keyboard,
        out int group,
        out bool isAssignment)
    {
        group = -1;
        isAssignment = keyboard.IsControlDown;
        if (keyboard.IsAltDown || keyboard.IsShiftDown)
        {
            return false;
        }

        for (int digit = 0; digit < GroupCount; digit++)
        {
            if (keyboard.IsNewPress(Keys.D0 + digit) ||
                keyboard.IsNewPress(Keys.NumPad0 + digit))
            {
                group = digit;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Gets the members of one validated group.
    /// </summary>
    /// <param name="group">The group number from zero through nine.</param>
    /// <returns>The stored members.</returns>
    private List<Guid> Require(int group)
    {
        if ((uint)group >= GroupCount)
        {
            throw new ArgumentOutOfRangeException(nameof(group));
        }

        return _groups[group];
    }
}
