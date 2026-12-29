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

using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies the small mutation boundary of a game map.
/// </summary>
public sealed class GameMapTests
{
    /// <summary>
    /// Rejects adding the same entity identifier twice.
    /// </summary>
    [Fact]
    public void AddEntityRejectsDuplicateIdentifier()
    {
        var map = new GameMap(1, 1);
        var entity = new OilPatch(FixedVector2.Zero, 0, 16);

        map.AddEntity(entity);

        Assert.Throws<InvalidOperationException>(() => map.AddEntity(entity));
    }

    /// <summary>
    /// Retains the collection order when replacing an entity.
    /// </summary>
    [Fact]
    public void ReplaceEntityRetainsCollectionOrder()
    {
        var map = new GameMap(1, 1);
        var first = new OilPatch(FixedVector2.Zero, 0, 16);
        var second = new OilPatch(FixedVector2.Zero, 0, 17);
        var replacement = new OilPatch(FixedVector2.Zero, 0, 18);
        map.AddEntity(first);
        map.AddEntity(second);

        map.ReplaceEntity(first, replacement);

        Assert.Same(replacement, map.Entities[0]);
        Assert.Same(second, map.Entities[1]);
    }

    /// <summary>
    /// Keeps identifier lookup synchronized with every map mutation.
    /// </summary>
    [Fact]
    public void EntityLookupTracksMapMutations()
    {
        var map = new GameMap(1, 1);
        var first = new OilPatch(FixedVector2.Zero, 0, 16);
        var second = new OilPatch(FixedVector2.Zero, 0, 17);
        var replacement = new OilPatch(FixedVector2.Zero, 0, 18);

        map.AddEntity(first);
        map.AddEntity(second);
        Assert.True(map.TryGetEntity(first.Id, out GameEntity? found));
        Assert.Same(first, found);

        map.ReplaceEntity(first, replacement);
        Assert.False(map.TryGetEntity(first.Id, out _));
        Assert.True(map.TryGetEntity(replacement.Id, out found));
        Assert.Same(replacement, found);

        Assert.True(map.RemoveEntity(replacement));
        Assert.False(map.TryGetEntity(replacement.Id, out _));

        Assert.Equal(1, map.RemoveEntities(entity => entity == second));
        Assert.False(map.TryGetEntity(second.Id, out _));
    }

    /// <summary>
    /// Copies every terrain tile from an equally sized map.
    /// </summary>
    [Fact]
    public void CopyTerrainFromReplacesEveryTile()
    {
        var source = new GameMap(4, 3);
        var target = new GameMap(4, 3);
        source.Tiles[2, 1] = new MapTile
        {
            Terrain = Enums.TerrainAttribute.DeepWater,
            TerrainTileId = 12,
            OverlayTileId = 5,
        };

        target.CopyTerrainFrom(source);

        Assert.Equal(Enums.TerrainAttribute.DeepWater, target.Tiles[2, 1].Terrain);
        Assert.Equal(12, target.Tiles[2, 1].TerrainTileId);
        Assert.Equal(5, target.Tiles[2, 1].OverlayTileId);
        Assert.Equal(Enums.TerrainAttribute.Open, target.Tiles[0, 0].Terrain);
    }

    /// <summary>
    /// Rejects terrain from a map of different dimensions.
    /// </summary>
    [Fact]
    public void CopyTerrainFromRejectsADifferentSize()
    {
        var target = new GameMap(4, 3);

        Assert.Throws<ArgumentException>(() => target.CopyTerrainFrom(new GameMap(4, 4)));
    }
}
