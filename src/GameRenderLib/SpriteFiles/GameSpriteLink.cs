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

/// <summary>
/// Describes the primary and permanently attached secondary sprite of one object definition.
/// </summary>
public sealed class GameSpriteLink
{
    /// <summary>
    /// Creates a normalized primary-to-secondary sprite relationship.
    /// </summary>
    /// <param name="definitionId">The stable source object-definition identifier.</param>
    /// <param name="primarySpriteId">The primary sprite identifier.</param>
    /// <param name="secondarySpriteId">The permanently attached secondary sprite identifier.</param>
    public GameSpriteLink(
        int definitionId,
        int primarySpriteId,
        int secondarySpriteId)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(definitionId);
        ArgumentOutOfRangeException.ThrowIfNegative(primarySpriteId);
        ArgumentOutOfRangeException.ThrowIfNegative(secondarySpriteId);

        DefinitionId = definitionId;
        PrimarySpriteId = primarySpriteId;
        SecondarySpriteId = secondarySpriteId;
    }

    /// <summary>Gets the stable source object-definition identifier.</summary>
    public int DefinitionId
    {
        get;
    }

    /// <summary>Gets the primary sprite identifier.</summary>
    public int PrimarySpriteId
    {
        get;
    }

    /// <summary>Gets the permanently attached secondary sprite identifier.</summary>
    public int SecondarySpriteId
    {
        get;
    }
}
