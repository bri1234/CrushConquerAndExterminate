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

using GameApp.BuildingInteraction;
using GameApp.GameScreen;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies selection health-bar and building technology-field layout.
/// </summary>
public sealed class EntitySelectionOverlayLayoutTests
{
    /// <summary>
    /// Places a unit health bar immediately above its selection bounds.
    /// </summary>
    [Fact]
    public void UnitHealthBarIsNarrowAndAboveUnit()
    {
        var status = new EntitySelectionStatus(
            new Rectangle(84, 64, 32, 32),
            HitPoints: 100,
            MaximumHitPoints: 100,
            IsBuilding: false,
            TechnologyLevel: 0);

        Rectangle bounds = EntitySelectionOverlayLayout.GetHealthBarBounds(
            status,
            new Rectangle(64, 32, 640, 480));

        Assert.Equal(new Rectangle(22, 18, 28, 5), bounds);
    }

    /// <summary>
    /// Places the group digit immediately left of the health bar and centered on it.
    /// </summary>
    [Fact]
    public void ControlGroupSitsLeftOfTheHealthBar()
    {
        var healthBar = new Rectangle(40, 20, 28, 5);

        Rectangle bounds = EntitySelectionOverlayLayout.GetControlGroupBounds(healthBar);

        Assert.True(
            bounds.Right < healthBar.Left,
            $"The digit at {bounds} overlaps the health bar at {healthBar}.");
        Assert.Equal(1, healthBar.Left - bounds.Right);
        Assert.Equal(healthBar.Center.Y, bounds.Center.Y);
        Assert.True(bounds.Width > 0 && bounds.Height > 0);
    }

    /// <summary>
    /// Centers an infantry health bar above the corrected tile-centered visual bounds.
    /// </summary>
    [Fact]
    public void InfantryHealthBarFollowsCorrectedVisualAnchor()
    {
        var status = new EntitySelectionStatus(
            new Rectangle(96, 64, 32, 32),
            HitPoints: 100,
            MaximumHitPoints: 100,
            IsBuilding: false,
            TechnologyLevel: 0);

        Rectangle bounds = EntitySelectionOverlayLayout.GetHealthBarBounds(
            status,
            new Rectangle(64, 32, 640, 480));

        Assert.Equal(new Rectangle(34, 18, 28, 5), bounds);
    }

    /// <summary>
    /// Places five framed fields below a building bar while keeping the complete overlay above it.
    /// </summary>
    [Fact]
    public void BuildingTechnologyFieldsAreBelowHealthBar()
    {
        var status = new EntitySelectionStatus(
            new Rectangle(256, 256, 128, 160),
            HitPoints: 100,
            MaximumHitPoints: 100,
            IsBuilding: true,
            TechnologyLevel: 3);

        Rectangle healthBar = EntitySelectionOverlayLayout.GetHealthBarBounds(
            status,
            Rectangle.Empty);
        IReadOnlyList<Rectangle> fields =
            EntitySelectionOverlayLayout.GetTechnologyFieldBounds(healthBar);

        Assert.Equal(new Rectangle(284, 237, 72, 5), healthBar);
        Assert.Equal(5, fields.Count);
        Assert.Equal(new Rectangle(284, 243, 14, 10), fields[0]);
        Assert.Equal(new Rectangle(343, 243, 13, 10), fields[4]);
        Assert.True(fields.All(field => field.Bottom < status.WorldBounds.Top));
        Assert.Equal(new Color(214, 214, 0), EntitySelectionOverlayLayout.TechnologyFillColor);
    }

    /// <summary>
    /// Moves the selection status above a reserved upgrade bar without overlap.
    /// </summary>
    [Fact]
    public void BuildingStatusReservesSpaceForUpgradeBar()
    {
        var status = new EntitySelectionStatus(
            new Rectangle(256, 256, 128, 160),
            HitPoints: 100,
            MaximumHitPoints: 100,
            IsBuilding: true,
            TechnologyLevel: 3);

        Rectangle healthBar = EntitySelectionOverlayLayout.GetHealthBarBounds(
            status,
            Rectangle.Empty,
            bottomReservedHeight: BuildingUpgradeProgressBarLayout.Height + 1);
        IReadOnlyList<Rectangle> fields =
            EntitySelectionOverlayLayout.GetTechnologyFieldBounds(healthBar);
        Rectangle upgradeBar = BuildingUpgradeProgressBarLayout.GetBounds(
            status.WorldBounds,
            Rectangle.Empty);

        Assert.Equal(240, fields[^1].Bottom);
        Assert.Equal(241, upgradeBar.Top);
    }

    /// <summary>
    /// Reserves only bar height below a drillrig health bar instead of technology-field height.
    /// </summary>
    [Fact]
    public void DrillrigOilBarReplacesTechnologyFieldArea()
    {
        var status = new EntitySelectionStatus(
            new Rectangle(256, 256, 128, 160),
            HitPoints: 100,
            MaximumHitPoints: 100,
            IsBuilding: true,
            TechnologyLevel: 0,
            OilContent: 50_000,
            MaximumOilContent: 100_000);

        Rectangle healthBar = EntitySelectionOverlayLayout.GetHealthBarBounds(
            status,
            Rectangle.Empty);
        Rectangle oilBar = EntitySelectionOverlayLayout.GetTankBarBounds(healthBar);

        Assert.Equal(new Rectangle(284, 242, 72, 5), healthBar);
        Assert.Equal(new Rectangle(284, 248, 72, 5), oilBar);
        Assert.True(oilBar.Bottom < status.WorldBounds.Top);
    }

    /// <summary>
    /// Scales the colored health interior to the remaining hit-point ratio.
    /// </summary>
    [Fact]
    public void HealthFillReflectsRemainingHitPoints()
    {
        Rectangle fill = EntitySelectionOverlayLayout.GetHealthFillBounds(
            new Rectangle(10, 20, 28, 5),
            hitPoints: 25,
            maximumHitPoints: 100);

        Assert.Equal(new Rectangle(11, 21, 7, 3), fill);
    }

    /// <summary>
    /// Transitions from red through yellow to green as health increases.
    /// </summary>
    [Fact]
    public void HealthColorUsesDamageGradient()
    {
        Assert.Equal(
            new Color(220, 42, 36),
            EntitySelectionOverlayLayout.GetHealthColor(0, 100));
        Assert.Equal(Color.Yellow, EntitySelectionOverlayLayout.GetHealthColor(50, 100));
        Assert.Equal(
            new Color(48, 220, 64),
            EntitySelectionOverlayLayout.GetHealthColor(100, 100));
    }

    /// <summary>
    /// Places a blue framed tanker bar below the health bar and scales its fill to capacity.
    /// </summary>
    [Fact]
    public void TankBarIsBelowHealthBarAndUsesBlueProportionalFill()
    {
        var healthBar = new Rectangle(10, 20, 28, 5);

        Rectangle tankBar = EntitySelectionOverlayLayout.GetTankBarBounds(healthBar);
        Rectangle tankFill = EntitySelectionOverlayLayout.GetTankFillBounds(
            tankBar,
            tankContent: 100,
            maximumTankContent: 400);

        Assert.Equal(new Rectangle(10, 26, 28, 5), tankBar);
        Assert.Equal(new Rectangle(11, 27, 7, 3), tankFill);
        Assert.Equal(new Color(45, 132, 235), EntitySelectionOverlayLayout.TankFillColor);
    }
}
