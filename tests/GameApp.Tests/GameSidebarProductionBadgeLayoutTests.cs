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

using System.Text;
using GameApp.Sidebar;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies geometry of the queue counter and progress bar drawn on sidebar product icons.
/// </summary>
public sealed class GameSidebarProductionBadgeLayoutTests
{
    /// <summary>
    /// Runs the bar down the left icon edge and places the counter to its right at the bottom.
    /// </summary>
    [Fact]
    public void VerticalBarSitsLeftWithCounterBottomRightOfIt()
    {
        var tileBounds = new Rectangle(600, 120, 40, 40);

        Rectangle bar = GameSidebarProductionBadgeLayout.GetProgressBarBounds(tileBounds, 1f);
        Rectangle counter = GameSidebarProductionBadgeLayout.GetCounterBounds(tileBounds, 1f);

        Assert.Equal(new Rectangle(602, 122, 4, 36), bar);
        Assert.Equal(new Rectangle(608, 145, 30, 13), counter);
        Assert.True(bar.Height > bar.Width);
        Assert.True(counter.Left > bar.Right);
        Assert.True(tileBounds.Contains(bar));
        Assert.True(tileBounds.Contains(counter));
    }

    /// <summary>
    /// Uses the queue-counter text size for the column number at the upper right icon corner.
    /// </summary>
    [Fact]
    public void ColumnNumberIsRightAlignedAboveTheCounter()
    {
        var tileBounds = new Rectangle(600, 120, 40, 40);

        Rectangle counter = GameSidebarProductionBadgeLayout.GetCounterBounds(tileBounds, 1f);
        Rectangle columnNumber = GameSidebarProductionBadgeLayout.GetColumnNumberBounds(
            tileBounds,
            1f);
        Point textPosition = GameSidebarProductionBadgeLayout.GetColumnNumberTextPosition(
            columnNumber,
            textWidthInPixels: 8);
        Rectangle background = GameSidebarProductionBadgeLayout.GetColumnNumberBackgroundBounds(
            columnNumber,
            textWidthInPixels: 8,
            1f);

        Assert.Equal(new Rectangle(608, 122, 30, 13), columnNumber);
        Assert.Equal(counter.Width, columnNumber.Width);
        Assert.Equal(counter.Height, columnNumber.Height);
        Assert.True(columnNumber.Bottom < counter.Top);
        Assert.Equal(new Point(630, 122), textPosition);
        Assert.Equal(new Rectangle(629, 121, 10, 15), background);
        Assert.True(tileBounds.Contains(columnNumber));
        Assert.True(tileBounds.Contains(background));
    }

    /// <summary>
    /// Keeps the badge inside the icon after scaling both to a high-DPI display.
    /// </summary>
    [Fact]
    public void ScaledBadgeStaysInsideScaledIcon()
    {
        var tileBounds = new Rectangle(1200, 240, 80, 80);

        Rectangle bar = GameSidebarProductionBadgeLayout.GetProgressBarBounds(tileBounds, 2f);
        Rectangle counter = GameSidebarProductionBadgeLayout.GetCounterBounds(tileBounds, 2f);

        Assert.Equal(new Rectangle(1204, 244, 8, 72), bar);
        Assert.Equal(new Rectangle(1216, 290, 60, 26), counter);
        Assert.True(tileBounds.Contains(bar));
        Assert.True(tileBounds.Contains(counter));
    }

    /// <summary>
    /// Enlarges the counter row by twenty percent over one reference text row.
    /// </summary>
    [Fact]
    public void CounterRowIsTwentyPercentTallerThanOneReferenceRow()
    {
        var tileBounds = new Rectangle(600, 120, 40, 40);

        int height = GameSidebarProductionBadgeLayout.GetCounterBounds(tileBounds, 1f).Height;

        Assert.Equal(1.2f, GameSidebarProductionBadgeLayout.CounterScale);
        Assert.Equal(
            (int)MathF.Round(
                GameSidebarProductionBadgeLayout.CounterHeight *
                GameSidebarProductionBadgeLayout.CounterScale),
            height);
    }

    /// <summary>
    /// Wraps the dark counter panel around the drawn text without leaving the icon.
    /// </summary>
    [Fact]
    public void CounterPanelWrapsTextAndStaysInsideIcon()
    {
        var tileBounds = new Rectangle(600, 120, 40, 40);
        Rectangle counter = GameSidebarProductionBadgeLayout.GetCounterBounds(tileBounds, 1f);

        Rectangle panel = GameSidebarProductionBadgeLayout.GetCounterBackgroundBounds(
            counter,
            textWidthInPixels: 9,
            1f);

        Assert.Equal(new Rectangle(607, 144, 11, 15), panel);
        Assert.True(panel.Contains(counter with
        {
            Width = 9
        }));
        Assert.True(tileBounds.Contains(panel));
        Assert.True(
            panel.Left >
            GameSidebarProductionBadgeLayout.GetProgressBarBounds(tileBounds, 1f).Right);
    }

    /// <summary>
    /// Limits an unexpectedly wide counter panel to the reserved counter area.
    /// </summary>
    [Fact]
    public void CounterPanelNeverExceedsTheCounterArea()
    {
        var tileBounds = new Rectangle(600, 120, 40, 40);
        Rectangle counter = GameSidebarProductionBadgeLayout.GetCounterBounds(tileBounds, 1f);

        Rectangle panel = GameSidebarProductionBadgeLayout.GetCounterBackgroundBounds(
            counter,
            textWidthInPixels: 500,
            1f);

        Assert.Equal(counter.Width + 2, panel.Width);
        Assert.True(tileBounds.Contains(panel));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            GameSidebarProductionBadgeLayout.GetCounterBackgroundBounds(counter, -1, 1f));
    }

    /// <summary>
    /// Grows the orange fill upwards from an empty bar to the complete bar height.
    /// </summary>
    [Fact]
    public void ProgressFillGrowsUpwardsToFullBarHeight()
    {
        var tileBounds = new Rectangle(600, 120, 40, 40);
        Rectangle bar = GameSidebarProductionBadgeLayout.GetProgressBarBounds(tileBounds, 1f);

        Rectangle empty = GameSidebarProductionBadgeLayout.GetProgressFillBounds(
            tileBounds,
            1f,
            Fixed64.Zero);
        Rectangle half = GameSidebarProductionBadgeLayout.GetProgressFillBounds(
            tileBounds,
            1f,
            Fixed64.FromRaw(Fixed64.OneRaw / 2));

        Assert.Equal(0, empty.Height);
        Assert.Equal(bar.Bottom, empty.Bottom);
        Assert.Equal(bar.Height / 2, half.Height);
        Assert.Equal(bar.Bottom, half.Bottom);
        Assert.Equal(bar.Width, half.Width);
        Assert.Equal(
            bar,
            GameSidebarProductionBadgeLayout.GetProgressFillBounds(
                tileBounds,
                1f,
                Fixed64.FromRaw(Fixed64.OneRaw)));
    }

    /// <summary>
    /// Rejects progress values outside the normalized deterministic range.
    /// </summary>
    [Fact]
    public void ProgressFillRejectsValuesOutsideNormalizedRange()
    {
        var tileBounds = new Rectangle(600, 120, 40, 40);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            GameSidebarProductionBadgeLayout.GetProgressFillBounds(
                tileBounds,
                1f,
                Fixed64.FromRaw(Fixed64.OneRaw + 1)));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            GameSidebarProductionBadgeLayout.GetProgressFillBounds(
                tileBounds,
                1f,
                Fixed64.FromRaw(-1)));
    }

    /// <summary>
    /// The sidebar draws its counters with the resource font, which must know the continuous one.
    /// </summary>
    /// <remarks>
    /// A missing glyph does not merely look wrong: the sprite font throws while measuring the
    /// text, and that interrupts the running match. The compiled font lists its characters in
    /// ascending order, so the glyph directly follows the last Latin-1 character.
    /// </remarks>
    [Fact]
    public void ResourceFontKnowsTheContinuousCounter()
    {
        byte[] font = File.ReadAllBytes(
            Path.Combine(AppContext.BaseDirectory, "Content", "ResourceFont.xnb"));
        byte[] lastCharacters = Encoding.UTF8.GetBytes(
            "\u00FF" + GameSidebarProductionBadgeLayout.ContinuousProductionText);

        Assert.True(font.AsSpan().IndexOf(lastCharacters) >= 0);
    }

    /// <summary>
    /// Displays only positive counters as plain decimal text.
    /// </summary>
    [Fact]
    public void CounterTextShowsOnlyPositiveCounts()
    {
        Assert.Equal("1", GameSidebarProductionBadgeLayout.GetCounterText(1));
        Assert.Equal("99", GameSidebarProductionBadgeLayout.GetCounterText(99));
        Assert.Equal(
            GameSidebarProductionBadgeLayout.ContinuousProductionText,
            GameSidebarProductionBadgeLayout.GetCounterText(ProductionSystem.ContinuousProductionCount));
        Assert.Equal(
            GameSidebarProductionBadgeLayout.ContinuousProductionText,
            GameSidebarProductionBadgeLayout.GetCounterText(ProductionSystem.MaximumProductQueueCount + 1));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            GameSidebarProductionBadgeLayout.GetCounterText(0));
    }
}
