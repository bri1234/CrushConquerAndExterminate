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

using GameAssetFormatsLib.MobdFormat;

namespace GameCoreLib.SpriteFiles;

/// <summary>
/// Configures the conversion of a gamesprt LPK archive into CCS archive data.
/// </summary>
public sealed class GameSpriteImportOptions
{
    private const int Kknd2MovementDirectionCount = 8;

    /// <summary>Gets the sprite identifiers replaced by project assets in this import.</summary>
    public IReadOnlySet<int>? ExcludedSpriteIds { get; init; }

    /// <summary>
    /// Gets or sets the direction-table sizes recognized by the MOBD importer.
    /// </summary>
    public IReadOnlyList<int> DirectionCounts
    {
        get; set;
    } =
        [MobdSprite.Kknd2DirectionCount, Kknd2MovementDirectionCount];

    /// <summary>
    /// Gets or sets the classifier used for sprite categories.
    /// </summary>
    public SpriteClassifier SpriteClassifier { get; set; } = new();

    /// <summary>
    /// Gets or sets the largest permitted width or height of one sprite PNG.
    /// </summary>
    public int MaximumSheetDimension { get; set; } = 16384;
}
