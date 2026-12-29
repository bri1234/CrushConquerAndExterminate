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
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameApp.Sidebar;

/// <summary>
/// Calculates the queue counter and progress bar drawn on one sidebar product icon.
/// </summary>
internal static class GameSidebarProductionBadgeLayout
{
    /// <summary>The distance between the badge and the icon edges in reference pixels.</summary>
    internal const int Margin = 2;

    /// <summary>The width of the vertical progress bar in reference pixels.</summary>
    internal const int ProgressBarWidth = 4;

    /// <summary>The reference height of one counter text row.</summary>
    internal const int CounterHeight = 11;

    /// <summary>The reference distance between the counter text and its dark panel.</summary>
    internal const int CounterBackgroundPadding = 1;

    /// <summary>The factor by which the counter text exceeds one reference text row.</summary>
    internal const float CounterScale = 1.2f;

    /// <summary>The counter text of continuous production.</summary>
    internal const string ContinuousProductionText = "\u221E";

    /// <summary>The fill color of the production progress bar.</summary>
    internal static readonly Color ProgressColor = new(255, 148, 0);

    /// <summary>The unfilled background color of the production progress bar.</summary>
    internal static readonly Color ProgressBackgroundColor = new(24, 20, 12, 220);

    /// <summary>The color of the queue counter text.</summary>
    internal static readonly Color CounterColor = new(255, 214, 148);

    /// <summary>The dark panel color drawn behind the queue counter text.</summary>
    internal static readonly Color CounterBackgroundColor = new(6, 8, 6, 235);

    /// <summary>The color of the producer-column number text.</summary>
    internal static readonly Color ColumnNumberColor = new(236, 236, 236);

    /// <summary>
    /// Creates the text of one queue counter.
    /// </summary>
    /// <param name="count">The positive number of queued copies.</param>
    /// <returns>The counter text drawn on the product icon; continuous production has no count.</returns>
    internal static string GetCounterText(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        return count > ProductionSystem.MaximumProductQueueCount
            ? ContinuousProductionText
            : count.ToString();
    }

    /// <summary>
    /// Creates the text of one producer-column number.
    /// </summary>
    /// <param name="columnNumber">The positive one-based column number.</param>
    /// <returns>The label drawn in the upper icon corner.</returns>
    internal static string GetColumnNumberText(int columnNumber)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(columnNumber);
        return columnNumber.ToString();
    }

    /// <summary>
    /// Gets the producer-column number area at the icon top, above the queue counter.
    /// The number itself is right-aligned inside this area.
    /// </summary>
    /// <param name="tileBounds">The complete product-icon bounds in screen pixels.</param>
    /// <param name="displayScale">The current DPI scale.</param>
    /// <returns>The column-number bounds right of the progress bar in screen pixels.</returns>
    internal static Rectangle GetColumnNumberBounds(Rectangle tileBounds, float displayScale)
    {
        Rectangle bar = GetProgressBarBounds(tileBounds, displayScale);
        int margin = GameDisplayScale.ScalePixels(Margin, displayScale);
        int height = GameDisplayScale.ScalePixels(CounterHeight, displayScale * CounterScale);
        int left = bar.Right + margin;
        return new Rectangle(
            left,
            tileBounds.Y + margin,
            Math.Max(0, tileBounds.Right - margin - left),
            height);
    }

    /// <summary>
    /// Gets the right-aligned column-number text position inside its area.
    /// </summary>
    /// <param name="columnNumberBounds">The complete column-number area.</param>
    /// <param name="textWidthInPixels">The drawn column-number text width in screen pixels.</param>
    /// <returns>The upper left corner of the drawn text in screen pixels.</returns>
    internal static Point GetColumnNumberTextPosition(
        Rectangle columnNumberBounds,
        int textWidthInPixels)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(textWidthInPixels);
        return new Point(
            columnNumberBounds.Right - Math.Min(columnNumberBounds.Width, textWidthInPixels),
            columnNumberBounds.Y);
    }

    /// <summary>
    /// Gets the dark panel that separates the right-aligned column number from the icon.
    /// </summary>
    /// <param name="columnNumberBounds">The complete column-number area.</param>
    /// <param name="textWidthInPixels">The drawn column-number text width in screen pixels.</param>
    /// <param name="displayScale">The current DPI scale.</param>
    /// <returns>The panel bounds covering the text and its padding.</returns>
    internal static Rectangle GetColumnNumberBackgroundBounds(
        Rectangle columnNumberBounds,
        int textWidthInPixels,
        float displayScale)
    {
        int padding = GameDisplayScale.ScalePixels(CounterBackgroundPadding, displayScale);
        Point position = GetColumnNumberTextPosition(columnNumberBounds, textWidthInPixels);
        return new Rectangle(
            position.X - padding,
            position.Y - padding,
            Math.Min(columnNumberBounds.Width, textWidthInPixels) + 2 * padding,
            columnNumberBounds.Height + 2 * padding);
    }

    /// <summary>
    /// Gets the complete vertical progress bar along the left icon edge.
    /// </summary>
    /// <param name="tileBounds">The complete product-icon bounds in screen pixels.</param>
    /// <param name="displayScale">The current DPI scale.</param>
    /// <returns>The progress-bar bounds in screen pixels.</returns>
    internal static Rectangle GetProgressBarBounds(Rectangle tileBounds, float displayScale)
    {
        int margin = GameDisplayScale.ScalePixels(Margin, displayScale);
        return new Rectangle(
            tileBounds.X + margin,
            tileBounds.Y + margin,
            GameDisplayScale.ScalePixels(ProgressBarWidth, displayScale),
            Math.Max(0, tileBounds.Height - 2 * margin));
    }

    /// <summary>
    /// Gets the counter area that starts directly right of the progress bar at the icon bottom.
    /// </summary>
    /// <param name="tileBounds">The complete product-icon bounds in screen pixels.</param>
    /// <param name="displayScale">The current DPI scale.</param>
    /// <returns>The counter bounds right of the progress bar in screen pixels.</returns>
    internal static Rectangle GetCounterBounds(Rectangle tileBounds, float displayScale)
    {
        Rectangle bar = GetProgressBarBounds(tileBounds, displayScale);
        int margin = GameDisplayScale.ScalePixels(Margin, displayScale);
        int height = GameDisplayScale.ScalePixels(CounterHeight, displayScale * CounterScale);
        int left = bar.Right + margin;
        return new Rectangle(
            left,
            tileBounds.Bottom - margin - height,
            Math.Max(0, tileBounds.Right - margin - left),
            height);
    }

    /// <summary>
    /// Gets the dark panel that separates the queue counter from the icon behind it.
    /// </summary>
    /// <param name="counterBounds">The counter bounds in screen pixels.</param>
    /// <param name="textWidthInPixels">The drawn counter text width in screen pixels.</param>
    /// <param name="displayScale">The current DPI scale.</param>
    /// <returns>The panel bounds covering the text and its padding.</returns>
    internal static Rectangle GetCounterBackgroundBounds(
        Rectangle counterBounds,
        int textWidthInPixels,
        float displayScale)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(textWidthInPixels);
        int padding = GameDisplayScale.ScalePixels(CounterBackgroundPadding, displayScale);
        int width = Math.Min(counterBounds.Width, textWidthInPixels);
        return new Rectangle(
            counterBounds.X - padding,
            counterBounds.Y - padding,
            width + 2 * padding,
            counterBounds.Height + 2 * padding);
    }

    /// <summary>
    /// Gets the filled part of the progress bar, which grows upwards from the bar bottom.
    /// </summary>
    /// <param name="tileBounds">The complete product-icon bounds in screen pixels.</param>
    /// <param name="displayScale">The current DPI scale.</param>
    /// <param name="progress">The normalized progress of the current copy.</param>
    /// <returns>The filled bar part, which is empty at zero progress.</returns>
    internal static Rectangle GetProgressFillBounds(
        Rectangle tileBounds,
        float displayScale,
        Fixed64 progress)
    {
        if (progress.RawValue < 0 || progress.RawValue > Fixed64.OneRaw)
        {
            throw new ArgumentOutOfRangeException(nameof(progress));
        }

        Rectangle bar = GetProgressBarBounds(tileBounds, displayScale);
        int height = (int)((Int128)bar.Height * progress.RawValue / Fixed64.OneRaw);
        return new Rectangle(bar.X, bar.Bottom - height, bar.Width, height);
    }
}
