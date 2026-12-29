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


using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies the spatial lookups of the combat tick index.
/// </summary>
public sealed class CombatTickIndexTests
{
    /// <summary>
    /// Verifies that the window enumeration meets entities in the order of a full tile-by-tile walk.
    /// </summary>
    [Fact]
    public void WindowEnumerationMatchesATileByTileWalk()
    {
        var map = new GameMap(30, 30);
        var random = new Random(5);
        for (int index = 1; index <= 40; index++)
        {
            // Few distinct cells make several units share a tile.
            map.AddEntity(UnitFactory.Create(
                UnitDefinitionCatalog.Get(6),
                CellPosition(random.Next(4, 26), random.Next(4, 26)),
                ownerId: 1 + index % 2,
                CreateId(index),
                armorUpgradeLevel: 0));
        }

        var tickIndex = new CombatTickIndex(map);
        for (int sample = 0; sample < 50; sample++)
        {
            var centre = new Point(random.Next(-2, 32), random.Next(-2, 32));
            int radius = random.Next(0, 9);
            var expected = new List<DamageableEntity>();
            for (int row = centre.Y - radius; row <= centre.Y + radius; row++)
            {
                for (int column = centre.X - radius; column <= centre.X + radius; column++)
                {
                    expected.AddRange(tickIndex.GetDamageable(new Point(column, row)));
                }
            }

            Assert.Equal(expected, tickIndex.EnumerateDamageable(centre, radius));
        }
    }

    /// <summary>
    /// Converts a tile-grid cell to its exact world position.
    /// </summary>
    private static FixedVector2 CellPosition(int column, int row) =>
        FixedVector2.FromPixels(
            column * MapTile.WidthInPixels,
            row * MapTile.HeightInPixels);

    /// <summary>
    /// Creates a stable non-empty entity identifier.
    /// </summary>
    private static Guid CreateId(int index) =>
        new($"00000000-0000-0000-0000-{index:000000000000}");
}
