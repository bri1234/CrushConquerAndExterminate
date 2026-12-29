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

namespace GameCoreLib.Entity;

/// <summary>
/// Represents the visible bolt of a beam weapon for the short time it stands.
/// </summary>
/// <remarks>
/// Unlike every other shot this one is not a sprite. It is a polyline the simulation builds
/// and the renderer draws as a run of coloured lines, so the nodes live here rather than in
/// the renderer, and a saved game contains the bolt in full.
/// </remarks>
public sealed class BeamEffectEntity : GameEntity
{
    /// <summary>The number of ticks a bolt stands on a regular target.</summary>
    public const int DefaultDurationTicks = 2;

    /// <summary>The number of ticks a bolt stands on a building.</summary>
    public const int BuildingDurationTicks = 7;

    private readonly FixedVector2[] _nodes;

    /// <summary>Gets the polyline nodes, ending on the impact point.</summary>
    public IReadOnlyList<FixedVector2> Nodes => _nodes;

    /// <summary>Gets the colour style from zero through three.</summary>
    public int Style
    {
        get;
    }

    /// <summary>Gets the total number of ticks the bolt is visible.</summary>
    public int DurationTicks
    {
        get;
    }

    /// <summary>Gets the number of completed ticks.</summary>
    public int ElapsedTicks
    {
        get; private set;
    }

    /// <summary>Gets whether the bolt has faded and can be removed.</summary>
    public bool IsComplete => ElapsedTicks >= DurationTicks;

    /// <summary>
    /// Creates the bolt of one beam shot.
    /// </summary>
    /// <param name="position">The position the bolt starts at, in world pixels.</param>
    /// <param name="ownerId">The player that fired.</param>
    /// <param name="nodes">The polyline nodes, at least one, ending on the impact point.</param>
    /// <param name="style">The colour style from zero through three.</param>
    /// <param name="durationTicks">The positive number of ticks the bolt stays visible.</param>
    public BeamEffectEntity(
        FixedVector2 position,
        int ownerId,
        FixedVector2[] nodes,
        int style,
        int durationTicks)
        : base(position, ownerId, spriteId: 0)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        if (nodes.Length == 0)
        {
            throw new ArgumentException("A beam needs at least one node.", nameof(nodes));
        }

        if ((uint)style >= Combat.WeaponDefinition.BeamStyleCount)
        {
            throw new ArgumentOutOfRangeException(nameof(style));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(durationTicks);
        _nodes = nodes;
        Style = style;
        DurationTicks = durationTicks;
        DirectionTableIndex = -1;
    }

    /// <summary>
    /// Advances the bolt by one deterministic simulation tick.
    /// </summary>
    internal void AdvanceTick()
    {
        if (!IsComplete)
        {
            ElapsedTicks++;
        }
    }

    /// <summary>
    /// Restores the elapsed time read from persisted state.
    /// </summary>
    /// <param name="elapsedTicks">The elapsed ticks from zero through the duration.</param>
    internal void RestoreElapsedTicks(int elapsedTicks)
    {
        if ((uint)elapsedTicks > (uint)DurationTicks)
        {
            throw new ArgumentOutOfRangeException(nameof(elapsedTicks));
        }

        ElapsedTicks = elapsedTicks;
    }
}
