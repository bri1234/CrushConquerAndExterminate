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

using GameApp.GameScreen;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Navigation;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameApp.Tests;

/// <summary>
/// Verifies collision-footprint placement for the debug overlay.
/// </summary>
public sealed class EntityCollisionOverlayLayoutTests
{
    /// <summary>
    /// Uses the occupied sub-cell of a unit that shares tiles.
    /// </summary>
    /// <param name="slot">The sub-cell slot the unit stands in.</param>
    /// <param name="expectedLeft">The expected left world pixel coordinate.</param>
    /// <param name="expectedTop">The expected top world pixel coordinate.</param>
    [Theory]
    [InlineData(0, 320, 320)]
    [InlineData(1, 336, 336)]
    [InlineData(2, 336, 320)]
    [InlineData(3, 320, 336)]
    public void SubCellUnitBoundsUseTheOccupiedSubCell(int slot, int expectedLeft, int expectedTop)
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(6);
        var infantry = new Infantry(
            UnitSubCell.GetWorldPosition(new Point(10, 10), slot),
            definition.MaximumHitPoints,
            ownerId: 1,
            definition.DefinitionId,
            definition.SpriteId);

        Rectangle bounds = EntityCollisionOverlayLayout.GetWorldBounds(infantry);

        Assert.Equal(
            new Rectangle(expectedLeft, expectedTop, UnitSubCell.SizeInPixels, UnitSubCell.SizeInPixels),
            bounds);
    }

    /// <summary>
    /// Uses the complete two-tile navigation footprint of a tanker vehicle.
    /// </summary>
    [Fact]
    public void VehicleBoundsUseNavigationFootprint()
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(55);
        var vehicle = new Vehicle(
            FixedVector2.FromPixels(320, 320),
            definition.MaximumHitPoints,
            ownerId: 1,
            definition.DefinitionId,
            definition.SpriteId);

        Rectangle bounds = EntityCollisionOverlayLayout.GetWorldBounds(vehicle);
        Assert.Equal(new Rectangle(288, 288, 64, 64), bounds);
    }

    /// <summary>
    /// Reports only the masked cells of a building as blocking areas.
    /// </summary>
    [Fact]
    public void StructureCollisionBoundsCoverOnlyTheMaskedCells()
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(72);
        var building = new Building(
            FixedVector2.FromPixels(320, 320),
            definition.MaximumHitPoints,
            ownerId: 1,
            definition.Id,
            definition.SpriteId);

        Rectangle[] bounds = EntityCollisionOverlayLayout
            .EnumerateCollisionBounds(building)
            .ToArray();

        Assert.Equal(8, bounds.Length);
        Assert.All(bounds, area => Assert.Equal(new Point(32, 32), new Point(area.Width, area.Height)));
        Assert.Equal(256, bounds.Min(area => area.Left));
        Assert.Equal(384, bounds.Max(area => area.Right));
        Assert.Equal(320, bounds.Min(area => area.Top));
        Assert.Equal(384, bounds.Max(area => area.Bottom));
    }

    /// <summary>
    /// Uses the complete rectangular footprint of a building.
    /// </summary>
    [Fact]
    public void StructureBoundsUseBuildingFootprint()
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(72);
        var building = new Building(
            FixedVector2.FromPixels(320, 320),
            definition.MaximumHitPoints,
            ownerId: 1,
            definition.Id,
            definition.SpriteId);

        Rectangle bounds = EntityCollisionOverlayLayout.GetWorldBounds(building);
        Assert.Equal(new Rectangle(256, 256, 128, 160), bounds);
    }

    /// <summary>
    /// Uses the first sub-cell for a unit standing exactly on a tile anchor.
    /// </summary>
    /// <remarks>
    /// A level file can place a unit that shares tiles on a plain tile anchor instead of on
    /// a sub-cell center. That position belongs to the first sub-cell.
    /// </remarks>
    [Fact]
    public void InfantryBoundsOnATileAnchorUseTheFirstSubCell()
    {
        UnitDefinition definition = UnitDefinitionCatalog.Get(6);
        var infantry = new Infantry(
            FixedVector2.FromPixels(320, 320),
            definition.MaximumHitPoints,
            ownerId: 1,
            definition.DefinitionId,
            definition.SpriteId);

        Rectangle bounds = EntityCollisionOverlayLayout.GetWorldBounds(infantry);

        Assert.Equal(
            new Rectangle(320, 320, UnitSubCell.SizeInPixels, UnitSubCell.SizeInPixels),
            bounds);
    }

    /// <summary>
    /// Uses the complete two-tile footprint of an oil patch.
    /// </summary>
    [Fact]
    public void OilPatchBoundsUseTwoTileFootprint()
    {
        var oilPatch = new OilPatch(
            FixedVector2.FromPixels(325, 350),
            ownerId: 0,
            spriteId: 16);

        Rectangle bounds = EntityCollisionOverlayLayout.GetWorldBounds(oilPatch);
        Assert.Equal(new Rectangle(288, 288, 64, 64), bounds);
    }

    /// <summary>
    /// Gives entities without a specialized collision definition a one-tile footprint.
    /// </summary>
    [Fact]
    public void VisualEffectBoundsUseContainingTile()
    {
        var effect = new VisualEffectEntity(
            FixedVector2.FromPixels(65, 95),
            ownerId: 0,
            spriteId: 1,
            animationIndex: 0,
            frameCount: 1);

        Rectangle bounds = EntityCollisionOverlayLayout.GetWorldBounds(effect);
        Assert.Equal(new Rectangle(64, 64, 32, 32), bounds);
    }

    /// <summary>
    /// Applies camera offset, viewport offset, and zoom to world collision bounds.
    /// </summary>
    [Fact]
    public void WorldBoundsConvertToZoomedScreenBounds()
    {
        Rectangle bounds = EntityCollisionOverlayLayout.GetScreenBounds(
            new Rectangle(96, 64, 64, 32),
            new Rectangle(64, 32, 320, 240),
            new Rectangle(10, 20, 480, 360),
            zoom: 1.5f);

        Assert.Equal(new Rectangle(58, 68, 96, 48), bounds);
    }
}
