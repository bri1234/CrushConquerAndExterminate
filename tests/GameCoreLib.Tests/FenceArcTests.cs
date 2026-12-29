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
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies the connections and the arcs of the three energy fences.
/// </summary>
public sealed class FenceArcTests
{
    /// <summary>The Remnants energy barrier.</summary>
    private const int EnergyBarrierDefinitionId = 118;

    /// <summary>The Remnants barricade, a plain wall without arcs.</summary>
    private const int BarricadeDefinitionId = 115;

    /// <summary>The Remnants machine gunner, used as a victim.</summary>
    private const int GunnerDefinitionId = 6;

    /// <summary>
    /// Connects two pylons over the largest possible gap but not over one tile more.
    /// </summary>
    /// <param name="spanInTiles">The distance between both pylons.</param>
    /// <param name="expectsArc">Whether an arc is expected to stand.</param>
    [Theory]
    [InlineData(2, true)]
    [InlineData(7, true)]
    [InlineData(8, false)]
    public void ArcReachesAtMostSevenTiles(int spanInTiles, bool expectsArc)
    {
        var map = CreateMap();
        Fence left = AddPylon(map, column: 2, row: 5, ownerId: 1);
        Fence right = AddPylon(map, column: 2 + spanInTiles, row: 5, ownerId: 1);

        Advance(map);

        Assert.Equal(expectsArc, left.ArcToRight is not null);
        Assert.Equal(expectsArc, left.IsActive);
        Assert.Equal(expectsArc, right.IsActive);
        if (expectsArc)
        {
            Assert.Equal(right.Id, left.ArcToRight!.PartnerId);
        }
    }

    /// <summary>
    /// Connects two neighbouring pylons without stretching an arc between them.
    /// </summary>
    [Fact]
    public void NeighbouringPylonsConnectWithoutAnArc()
    {
        var map = CreateMap();
        Fence left = AddPylon(map, column: 2, row: 5, ownerId: 1);
        Fence right = AddPylon(map, column: 3, row: 5, ownerId: 1);

        Advance(map);

        Assert.Null(left.ArcToRight);
        Assert.True(left.IsActive);
        Assert.True(right.IsActive);
    }

    /// <summary>
    /// Connects vertically as well, with the arc held by the upper pylon.
    /// </summary>
    [Fact]
    public void VerticalPairIsHeldByTheUpperPylon()
    {
        var map = CreateMap();
        Fence upper = AddPylon(map, column: 5, row: 2, ownerId: 1);
        Fence lower = AddPylon(map, column: 5, row: 6, ownerId: 1);

        Advance(map);

        Assert.NotNull(upper.ArcDown);
        Assert.Equal(lower.Id, upper.ArcDown!.PartnerId);
        Assert.Null(lower.ArcDown);
        Assert.Null(lower.ArcToRight);
    }

    /// <summary>
    /// Refuses a connection across a structure standing in the way.
    /// </summary>
    [Fact]
    public void StructureBetweenPylonsPreventsTheArc()
    {
        var map = CreateMap();
        Fence left = AddPylon(map, column: 2, row: 5, ownerId: 1);
        Fence right = AddPylon(map, column: 6, row: 5, ownerId: 1);
        AddWall(map, column: 4, row: 5, ownerId: 1);

        Advance(map);

        Assert.Null(left.ArcToRight);
        Assert.False(left.IsActive);
        Assert.False(right.IsActive);
    }

    /// <summary>
    /// Refuses a connection across impassable terrain.
    /// </summary>
    [Fact]
    public void ImpassableTerrainBetweenPylonsPreventsTheArc()
    {
        var map = CreateMap();
        map.Tiles[4, 5].Terrain = TerrainAttribute.Impassable;
        Fence left = AddPylon(map, column: 2, row: 5, ownerId: 1);
        AddPylon(map, column: 6, row: 5, ownerId: 1);

        Advance(map);

        Assert.Null(left.ArcToRight);
    }

    /// <summary>
    /// Lets only one of two crossing pairs hold its arc.
    /// </summary>
    [Fact]
    public void CrossingArcsExcludeEachOther()
    {
        var map = CreateMap();
        Fence left = AddPylon(map, column: 2, row: 5, ownerId: 1);
        AddPylon(map, column: 6, row: 5, ownerId: 1);
        Fence upper = AddPylon(map, column: 4, row: 3, ownerId: 1);
        AddPylon(map, column: 4, row: 7, ownerId: 1);

        Advance(map);

        Assert.True((left.ArcToRight is null) != (upper.ArcDown is null));
    }

    /// <summary>
    /// Refuses a connection between pylons of two different players.
    /// </summary>
    [Fact]
    public void PylonsOfDifferentPlayersDoNotConnect()
    {
        var map = CreateMap();
        Fence left = AddPylon(map, column: 2, row: 5, ownerId: 1);
        Fence right = AddPylon(map, column: 6, row: 5, ownerId: 2);

        Advance(map);

        Assert.Null(left.ArcToRight);
        Assert.False(left.IsActive);
        Assert.False(right.IsActive);
    }

    /// <summary>
    /// Damages a hostile unit standing between the pylons in a fixed rhythm.
    /// </summary>
    [Fact]
    public void HostileUnitBetweenPylonsIsDamagedPeriodically()
    {
        var map = CreateMap();
        AddPylon(map, column: 2, row: 5, ownerId: 1);
        AddPylon(map, column: 6, row: 5, ownerId: 1);
        Infantry victim = AddUnit(map, ownerId: 2, column: 4, row: 5);

        Advance(map, FenceArc.DamageIntervalTicks - 1);
        Assert.Equal(victim.MaximumHitPoints, victim.HitPoints);

        Advance(map);
        int afterFirstSweep = victim.HitPoints;
        Assert.True(afterFirstSweep < victim.MaximumHitPoints);

        Advance(map, FenceArc.DamageIntervalTicks - 1);
        Assert.Equal(afterFirstSweep, victim.HitPoints);

        Advance(map);
        Assert.True(victim.HitPoints < afterFirstSweep);
    }

    /// <summary>
    /// Leaves a unit outside the bridged tiles alone.
    /// </summary>
    [Fact]
    public void UnitBesideTheArcIsNotDamaged()
    {
        var map = CreateMap();
        AddPylon(map, column: 2, row: 5, ownerId: 1);
        AddPylon(map, column: 6, row: 5, ownerId: 1);
        Infantry bystander = AddUnit(map, ownerId: 2, column: 4, row: 6);

        Advance(map, FenceArc.DamageIntervalTicks * 2);

        Assert.Equal(bystander.MaximumHitPoints, bystander.HitPoints);
    }

    /// <summary>
    /// Switches the arc off while an own unit walks through, hostile company included.
    /// </summary>
    [Fact]
    public void OwnUnitSwitchesTheArcOffForEverybody()
    {
        var map = CreateMap();
        Fence left = AddPylon(map, column: 2, row: 5, ownerId: 1);
        AddPylon(map, column: 6, row: 5, ownerId: 1);
        Infantry passenger = AddUnit(map, ownerId: 1, column: 4, row: 5);
        Infantry intruder = AddUnit(map, ownerId: 2, column: 3, row: 5);

        Advance(map, FenceArc.DamageIntervalTicks * 2);

        Assert.True(left.ArcToRight!.IsSuppressed);
        Assert.Equal(passenger.MaximumHitPoints, passenger.HitPoints);
        Assert.Equal(intruder.MaximumHitPoints, intruder.HitPoints);
    }

    /// <summary>
    /// Comes back one second after the last own unit has left.
    /// </summary>
    [Fact]
    public void ArcComesBackAfterTheOwnUnitHasLeft()
    {
        var map = CreateMap();
        Fence left = AddPylon(map, column: 2, row: 5, ownerId: 1);
        AddPylon(map, column: 6, row: 5, ownerId: 1);
        Infantry passenger = AddUnit(map, ownerId: 1, column: 4, row: 5);

        Advance(map);
        Assert.True(left.ArcToRight!.IsSuppressed);

        passenger.Position = TileCentre(column: 4, row: 9);
        Advance(map, FenceArc.RearmDelayTicks - 1);
        Assert.True(left.ArcToRight!.IsSuppressed);

        Advance(map);
        Assert.False(left.ArcToRight!.IsSuppressed);
    }

    /// <summary>
    /// Drops the arc as soon as one of its two pylons is gone.
    /// </summary>
    [Fact]
    public void RemovedPylonDropsTheArc()
    {
        var map = CreateMap();
        Fence left = AddPylon(map, column: 2, row: 5, ownerId: 1);
        Fence right = AddPylon(map, column: 6, row: 5, ownerId: 1);

        Advance(map);
        Assert.NotNull(left.ArcToRight);

        map.RemoveEntity(right);
        Advance(map);

        Assert.Null(left.ArcToRight);
        Assert.False(left.IsActive);
    }

    /// <summary>
    /// Drops the arc as soon as one of its pylons starts being recycled.
    /// </summary>
    [Fact]
    public void RecycledPylonDropsTheArc()
    {
        var map = CreateMap();
        Fence left = AddPylon(map, column: 2, row: 5, ownerId: 1);
        Fence right = AddPylon(map, column: 6, row: 5, ownerId: 1);

        Advance(map);
        Assert.NotNull(left.ArcToRight);

        right.State = StructureState.Recycling;
        Advance(map);

        Assert.Null(left.ArcToRight);
        Assert.False(left.IsActive);
        Assert.False(right.IsActive);
    }

    /// <summary>
    /// Keeps the arc counters running while the combat system drives the tick.
    /// </summary>
    [Fact]
    public void CombatSystemDrivesTheArcs()
    {
        var map = CreateMap();
        Fence left = AddPylon(map, column: 2, row: 5, ownerId: 1);
        AddPylon(map, column: 6, row: 5, ownerId: 1);
        Infantry victim = AddUnit(map, ownerId: 2, column: 4, row: 5);

        var combat = new CombatSystem(map);
        for (int tick = 0; tick < FenceArc.DamageIntervalTicks; tick++)
        {
            combat.AdvanceTick();
        }

        Assert.NotNull(left.ArcToRight);
        Assert.True(victim.HitPoints < victim.MaximumHitPoints);
    }

    /// <summary>
    /// Carries the rhythm and the switched-off state of an arc through a snapshot round trip.
    /// </summary>
    [Fact]
    public void ArcsSurviveASnapshotRoundTrip()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 555);
        var map = CreateMap();
        state.AttachGameplayMap(map);
        Fence left = AddPylon(map, column: 2, row: 5, ownerId: 1);
        Fence right = AddPylon(map, column: 6, row: 5, ownerId: 1);
        AddUnit(map, ownerId: 1, column: 4, row: 5);

        state.ApplyTick(1, []);
        Assert.NotNull(left.ArcToRight);
        FenceArc arc = left.ArcToRight!;

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));

        Fence restoredLeft = Assert.Single(
            restored.Map.Entities.OfType<Fence>(),
            fence => fence.Id == left.Id);
        Assert.NotNull(restoredLeft.ArcToRight);
        FenceArc restoredArc = restoredLeft.ArcToRight!;
        Assert.Equal(right.Id, restoredArc.PartnerId);
        Assert.Equal(arc.IsSuppressed, restoredArc.IsSuppressed);
        Assert.Equal(arc.RemainingRearmTicks, restoredArc.RemainingRearmTicks);
        Assert.Equal(arc.RemainingDamageTicks, restoredArc.RemainingDamageTicks);
        Assert.Null(restoredLeft.ArcDown);

        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>Advances the arc system by the requested number of ticks.</summary>
    /// <param name="map">The simulated map.</param>
    /// <param name="ticks">The number of ticks.</param>
    private static void Advance(GameMap map, int ticks = 1)
    {
        var system = new FenceArcSystem(map, new DamageResolver(map));
        for (int tick = 0; tick < ticks; tick++)
        {
            system.AdvanceTick(new CombatTickIndex(map));
        }
    }

    /// <summary>Creates an empty map.</summary>
    /// <returns>The map.</returns>
    private static GameMap CreateMap()
    {
        var map = new GameMap(40, 40);
        map.AssignRandomSeed(31337);
        return map;
    }

    /// <summary>Gets the world position of a tile centre.</summary>
    /// <param name="column">The tile column.</param>
    /// <param name="row">The tile row.</param>
    /// <returns>The centre position.</returns>
    private static FixedVector2 TileCentre(int column, int row) => FixedVector2.FromPixels(
        (column * MapTile.WidthInPixels) + (MapTile.WidthInPixels / 2),
        (row * MapTile.HeightInPixels) + (MapTile.HeightInPixels / 2));

    /// <summary>Adds one completed energy barrier.</summary>
    /// <param name="map">The map receiving the pylon.</param>
    /// <param name="column">The tile column.</param>
    /// <param name="row">The tile row.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <returns>The added pylon.</returns>
    private static Fence AddPylon(GameMap map, int column, int row, int ownerId)
    {
        var pylon = new Fence(
            TileCentre(column, row),
            maximumHitPoints: 7500,
            ownerId,
            EnergyBarrierDefinitionId,
            spriteId: 250,
            FenceKind.EnergyBarrier);
        map.AddEntity(pylon);
        return pylon;
    }

    /// <summary>Adds one plain wall.</summary>
    /// <param name="map">The map receiving the wall.</param>
    /// <param name="column">The tile column.</param>
    /// <param name="row">The tile row.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <returns>The added wall.</returns>
    private static Fence AddWall(GameMap map, int column, int row, int ownerId)
    {
        var wall = new Fence(
            TileCentre(column, row),
            maximumHitPoints: 500,
            ownerId,
            BarricadeDefinitionId,
            spriteId: 249,
            FenceKind.Barricade);
        map.AddEntity(wall);
        return wall;
    }

    /// <summary>Adds one infantry unit with enough hit points to survive several sweeps.</summary>
    /// <param name="map">The map receiving the unit.</param>
    /// <param name="ownerId">The owning player.</param>
    /// <param name="column">The tile column.</param>
    /// <param name="row">The tile row.</param>
    /// <returns>The added unit.</returns>
    private static Infantry AddUnit(GameMap map, int ownerId, int column, int row)
    {
        var unit = new Infantry(
            TileCentre(column, row),
            maximumHitPoints: 100000,
            ownerId,
            GunnerDefinitionId,
            spriteId: 212);
        map.AddEntity(unit);
        return unit;
    }
}
