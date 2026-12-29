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

using GameApp.Sidebar;
using Microsoft.Xna.Framework;

namespace GameApp.GameScreen;

/// <summary>
/// Calculates selection health, tanker-content, and technology overlay geometry and colors.
/// </summary>
internal static class EntitySelectionOverlayLayout
{
    private const int MaximumBarWidth = 72;
    private const int MinimumBarWidth = 28;
    private const int BarHeight = 5;
    private const int FieldHeight = 10;
    private const int FieldCount = 5;
    private const int ElementGap = 1;
    private const int ProducerNumberHeight = (int)(
        GameSidebarProductionBadgeLayout.CounterHeight *
        GameSidebarProductionBadgeLayout.CounterScale);
    private const int ControlGroupWidth = 7;
    private const int BuildingEntityGap = 3;
    private const int UnitEntityGap = 9;

    /// <summary>
    /// Gets the blue color used for filled tanker-content bars.
    /// </summary>
    internal static Color TankFillColor => new(45, 132, 235);

    /// <summary>
    /// Gets the darkened yellow used for completed building technology levels.
    /// </summary>
    internal static Color TechnologyFillColor => new(214, 214, 0);

    /// <summary>
    /// Gets the framed health-bar bounds relative to the visible world area.
    /// </summary>
    /// <param name="status">The selected entity status.</param>
    /// <param name="visibleWorldArea">The visible world rectangle.</param>
    /// <param name="bottomReservedHeight">Additional vertical space reserved above the entity.</param>
    /// <returns>The health-bar bounds used inside the map sprite batch.</returns>
    internal static Rectangle GetHealthBarBounds(
        EntitySelectionStatus status,
        Rectangle visibleWorldArea,
        int bottomReservedHeight = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bottomReservedHeight);
        int width = Math.Clamp(
            status.WorldBounds.Width - 4,
            MinimumBarWidth,
            MaximumBarWidth);
        int fieldAreaHeight = status.IsBuilding
            ? ElementGap + (status.OilContent.HasValue ? BarHeight : FieldHeight)
            : 0;
        int entityGap = status.IsBuilding ? BuildingEntityGap : UnitEntityGap;
        int x = status.WorldBounds.Center.X - width / 2 - visibleWorldArea.X;
        int y = status.WorldBounds.Top - entityGap - BarHeight - fieldAreaHeight -
            bottomReservedHeight - visibleWorldArea.Y;
        return new Rectangle(x, y, width, BarHeight);
    }

    /// <summary>
    /// Gets the producer-number label bounds directly above a selected building's health bar.
    /// The label uses the same text height as the sidebar queue counter.
    /// </summary>
    /// <param name="healthBarBounds">The complete health-bar bounds.</param>
    /// <returns>The label bounds used inside the map sprite batch.</returns>
    internal static Rectangle GetProducerNumberBounds(Rectangle healthBarBounds) =>
        new(
            healthBarBounds.X,
            healthBarBounds.Y - ElementGap - ProducerNumberHeight,
            healthBarBounds.Width,
            ProducerNumberHeight);

    /// <summary>
    /// Gets the group-digit label bounds directly left of a selected unit's health bar.
    /// The label uses the same text height as the producer number above it.
    /// </summary>
    /// <param name="healthBarBounds">The health bar the label is placed beside.</param>
    /// <returns>The label bounds inside the map sprite batch.</returns>
    internal static Rectangle GetControlGroupBounds(Rectangle healthBarBounds) =>
        new(
            healthBarBounds.X - ElementGap - ControlGroupWidth,
            healthBarBounds.Center.Y - ProducerNumberHeight / 2,
            ControlGroupWidth,
            ProducerNumberHeight);

    /// <summary>
    /// Gets the colored portion inside a framed health bar.
    /// </summary>
    /// <param name="barBounds">The complete outer bar bounds.</param>
    /// <param name="hitPoints">The current hit points.</param>
    /// <param name="maximumHitPoints">The positive maximum hit points.</param>
    /// <returns>The inset filled health rectangle.</returns>
    internal static Rectangle GetHealthFillBounds(
        Rectangle barBounds,
        int hitPoints,
        int maximumHitPoints)
    {
        return GetFillBounds(barBounds, hitPoints, maximumHitPoints);
    }

    /// <summary>
    /// Gets the framed tanker-content bar directly below a health bar.
    /// </summary>
    /// <param name="healthBarBounds">The complete health-bar bounds.</param>
    /// <returns>The equally sized tanker-content bar bounds.</returns>
    internal static Rectangle GetTankBarBounds(Rectangle healthBarBounds) =>
        new(
            healthBarBounds.X,
            healthBarBounds.Bottom + ElementGap,
            healthBarBounds.Width,
            BarHeight);

    /// <summary>
    /// Gets the blue filled portion inside a framed tanker-content bar.
    /// </summary>
    /// <param name="barBounds">The complete outer tanker bar bounds.</param>
    /// <param name="tankContent">The current tanker content.</param>
    /// <param name="maximumTankContent">The positive tanker capacity.</param>
    /// <returns>The inset filled tanker-content rectangle.</returns>
    internal static Rectangle GetTankFillBounds(
        Rectangle barBounds,
        int tankContent,
        int maximumTankContent) =>
        GetFillBounds(barBounds, tankContent, maximumTankContent);

    /// <summary>
    /// Gets five framed technology-field bounds directly below a building health bar.
    /// </summary>
    /// <param name="healthBarBounds">The building health-bar bounds.</param>
    /// <returns>Five evenly distributed field rectangles.</returns>
    internal static IReadOnlyList<Rectangle> GetTechnologyFieldBounds(Rectangle healthBarBounds)
    {
        int availableWidth = healthBarBounds.Width - (FieldCount - 1) * ElementGap;
        int baseWidth = availableWidth / FieldCount;
        int remainingWidth = availableWidth % FieldCount;
        var bounds = new Rectangle[FieldCount];
        int x = healthBarBounds.X;
        for (int index = 0; index < bounds.Length; index++)
        {
            int width = baseWidth + (index < remainingWidth ? 1 : 0);
            bounds[index] = new Rectangle(
                x,
                healthBarBounds.Bottom + ElementGap,
                width,
                FieldHeight);
            x += width + ElementGap;
        }

        return bounds;
    }

    /// <summary>
    /// Interpolates the health color from red through yellow to green.
    /// </summary>
    /// <param name="hitPoints">The current hit points.</param>
    /// <param name="maximumHitPoints">The positive maximum hit points.</param>
    /// <returns>The damage-dependent bar color.</returns>
    internal static Color GetHealthColor(int hitPoints, int maximumHitPoints)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(hitPoints);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumHitPoints);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(hitPoints, maximumHitPoints);

        float health = hitPoints / (float)maximumHitPoints;
        return health >= 0.5f
            ? Color.Lerp(Color.Yellow, new Color(48, 220, 64), (health - 0.5f) * 2f)
            : Color.Lerp(new Color(220, 42, 36), Color.Yellow, health * 2f);
    }

    /// <summary>
    /// Calculates the filled interior of one framed proportional bar.
    /// </summary>
    /// <param name="barBounds">The complete outer bar bounds.</param>
    /// <param name="value">The current non-negative value.</param>
    /// <param name="maximumValue">The positive maximum value.</param>
    /// <returns>The inset filled rectangle.</returns>
    private static Rectangle GetFillBounds(
        Rectangle barBounds,
        int value,
        int maximumValue)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumValue);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(value, maximumValue);

        int innerWidth = Math.Max(0, barBounds.Width - 2);
        int filledWidth = (int)Math.Round(
            innerWidth * value / (double)maximumValue,
            MidpointRounding.AwayFromZero);
        return new Rectangle(
            barBounds.X + 1,
            barBounds.Y + 1,
            filledWidth,
            Math.Max(0, barBounds.Height - 2));
    }
}
