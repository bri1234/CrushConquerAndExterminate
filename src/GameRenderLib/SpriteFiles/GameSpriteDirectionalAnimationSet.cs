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

namespace GameCoreLib.SpriteFiles;

/// <summary>Contains the directional animation definitions for one object definition.</summary>
public sealed class GameSpriteDirectionalAnimationSet
{
    /// <summary>
    /// Creates a definition-specific directional animation set.
    /// </summary>
    /// <param name="definitionId">The stable object-definition identifier.</param>
    /// <param name="primary">The primary sprite layer.</param>
    /// <param name="secondary">The optional attached sprite layer.</param>
    public GameSpriteDirectionalAnimationSet(
        int definitionId,
        GameSpriteDirectionalAnimationLayer primary,
        GameSpriteDirectionalAnimationLayer? secondary)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(definitionId);
        ArgumentNullException.ThrowIfNull(primary);
        DefinitionId = definitionId;
        Primary = primary;
        Secondary = secondary;
    }

    /// <summary>Gets the stable object-definition identifier.</summary>
    public int DefinitionId
    {
        get;
    }

    /// <summary>Gets the primary sprite layer.</summary>
    public GameSpriteDirectionalAnimationLayer Primary
    {
        get;
    }

    /// <summary>Gets the optional attached sprite layer.</summary>
    public GameSpriteDirectionalAnimationLayer? Secondary
    {
        get;
    }
}
