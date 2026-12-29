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

namespace GameCoreLib.Render;

/// <summary>
/// Describes one resolved, state-dependent building sprite layer.
/// </summary>
internal sealed class BuildingVisualLayer
{
    /// <summary>
    /// Creates a direct or direction-dependent building visual layer.
    /// </summary>
    internal BuildingVisualLayer(
        BuildingVisualLayerKind kind,
        int spriteId,
        int animationIndex,
        int directionTableIndex = -1,
        int direction = 0,
        int frameIndex = 0,
        bool isAnimated = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(spriteId);
        ArgumentOutOfRangeException.ThrowIfNegative(animationIndex);
        ArgumentOutOfRangeException.ThrowIfLessThan(directionTableIndex, -1);
        ArgumentOutOfRangeException.ThrowIfNegative(direction);
        ArgumentOutOfRangeException.ThrowIfNegative(frameIndex);
        Kind = kind;
        SpriteId = spriteId;
        AnimationIndex = animationIndex;
        DirectionTableIndex = directionTableIndex;
        Direction = direction;
        FrameIndex = frameIndex;
        IsAnimated = isAnimated;
    }

    /// <summary>Gets the layer role.</summary>
    internal BuildingVisualLayerKind Kind
    {
        get;
    }

    /// <summary>Gets the stable CCS sprite identifier.</summary>
    internal int SpriteId
    {
        get;
    }

    /// <summary>Gets the direct animation index.</summary>
    internal int AnimationIndex
    {
        get;
    }

    /// <summary>Gets the direction-table index, or minus one.</summary>
    internal int DirectionTableIndex
    {
        get;
    }

    /// <summary>Gets the direction passed to the selected table.</summary>
    internal int Direction
    {
        get;
    }

    /// <summary>Gets the initial or explicitly selected frame index.</summary>
    internal int FrameIndex
    {
        get;
    }

    /// <summary>Gets whether elapsed visual time advances the layer animation.</summary>
    internal bool IsAnimated
    {
        get;
    }
}
