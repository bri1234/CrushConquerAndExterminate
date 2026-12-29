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

using GameCoreLib.Numerics;
using Microsoft.Xna.Framework;

namespace GameApp.BuildingInteraction;

/// <summary>
/// Calculates the beveled, segmented progress bar shown beside an upgrading building.
/// </summary>
internal static class BuildingUpgradeProgressBarLayout
{
    internal const int Width = 80;
    internal const int Height = 12;
    internal const int SegmentCount = 18;
    internal const int ProgressStateCount = 20;
    private const int EntityGap = 3;
    private const int FirstChevronX = 4;
    private const int ChevronStride = 4;
    private const int ChevronThickness = 2;

    /// <summary>
    /// Gets the complete bar bounds relative to the visible world area.
    /// </summary>
    /// <param name="buildingWorldBounds">The target building bounds in world pixels.</param>
    /// <param name="visibleWorldArea">The visible map rectangle in world pixels.</param>
    /// <returns>The bar bounds used inside the map sprite batch.</returns>
    internal static Rectangle GetBounds(
        Rectangle buildingWorldBounds,
        Rectangle visibleWorldArea) =>
        new(
            buildingWorldBounds.Center.X - Width / 2 - visibleWorldArea.X,
            buildingWorldBounds.Top - EntityGap - Height - visibleWorldArea.Y,
            Width,
            Height);

    /// <summary>
    /// Gets one beveled horizontal frame row.
    /// </summary>
    /// <param name="row">The row from zero through eleven.</param>
    /// <returns>The frame row inside the complete bar bounds.</returns>
    internal static Rectangle GetFrameRowBounds(Rectangle bounds, int row)
    {
        ValidateRow(row);
        int edgeDistance = Math.Min(row, Height - 1 - row);
        int inset = Math.Max(0, 4 - edgeDistance);
        return new Rectangle(
            bounds.X + inset,
            bounds.Y + row,
            bounds.Width - inset * 2,
            1);
    }

    /// <summary>
    /// Gets the dark interior of one beveled horizontal frame row.
    /// </summary>
    /// <param name="bounds">The complete bar bounds.</param>
    /// <param name="row">The zero-based horizontal pixel row.</param>
    /// <returns>The interior row, or an empty rectangle on the top and bottom edges.</returns>
    internal static Rectangle GetInteriorRowBounds(Rectangle bounds, int row)
    {
        Rectangle frame = GetFrameRowBounds(bounds, row);
        return row is 0 or Height - 1
            ? Rectangle.Empty
            : new Rectangle(frame.X + 1, frame.Y, frame.Width - 2, 1);
    }

    /// <summary>
    /// Gets one two-pixel chevron stroke for a progress segment and bar row.
    /// </summary>
    /// <param name="bounds">The complete bar bounds.</param>
    /// <param name="row">The zero-based horizontal pixel row.</param>
    /// <param name="segment">The zero-based chevron segment.</param>
    /// <returns>The chevron stroke, or an empty rectangle outside the six content rows.</returns>
    internal static Rectangle GetChevronBounds(Rectangle bounds, int row, int segment)
    {
        ValidateRow(row);
        if ((uint)segment >= SegmentCount)
        {
            throw new ArgumentOutOfRangeException(nameof(segment));
        }

        if (row is < 3 or > 8)
        {
            return Rectangle.Empty;
        }

        int[] rowOffsets = [0, 1, 2, 2, 1, 0];
        return new Rectangle(
            bounds.X + FirstChevronX + segment * ChevronStride + rowOffsets[row - 3],
            bounds.Y + row,
            ChevronThickness,
            1);
    }

    /// <summary>Maps normalized progress to the twenty visual states of the bar.</summary>
    /// <param name="progress">The normalized deterministic upgrade progress.</param>
    /// <returns>A state from zero through nineteen.</returns>
    internal static int GetProgressState(Fixed64 progress)
    {
        ValidateProgress(progress);
        return (int)((Int128)progress.RawValue * (ProgressStateCount - 1) / Fixed64.OneRaw);
    }

    /// <summary>
    /// Gets how many right-pointing segments use the active progress color.
    /// </summary>
    /// <param name="progress">The normalized deterministic upgrade progress.</param>
    /// <returns>The number of active segments from zero through eighteen.</returns>
    internal static int GetFilledSegmentCount(Fixed64 progress) =>
        Math.Min(GetProgressState(progress), SegmentCount);

    /// <summary>
    /// Validates one horizontal bar row.
    /// </summary>
    private static void ValidateRow(int row)
    {
        if ((uint)row >= Height)
        {
            throw new ArgumentOutOfRangeException(nameof(row));
        }
    }

    /// <summary>
    /// Validates normalized deterministic progress.
    /// </summary>
    private static void ValidateProgress(Fixed64 progress)
    {
        if (progress.RawValue < 0 || progress.RawValue > Fixed64.OneRaw)
        {
            throw new ArgumentOutOfRangeException(nameof(progress));
        }
    }
}
