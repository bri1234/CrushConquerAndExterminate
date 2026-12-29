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
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies that every entity carries its own reproducible random stream.
/// </summary>
public sealed class EntityRandomStreamTests
{
    /// <summary>The Remnants machine gunner used as a stand-in unit.</summary>
    private const int GunnerDefinitionId = 6;

    /// <summary>
    /// Seeds an entity when it joins a map that already knows its match seed.
    /// </summary>
    [Fact]
    public void AddingAnEntitySeedsItsStream()
    {
        var map = new GameMap(16, 16);
        map.AssignRandomSeed(4711);
        Infantry unit = CreateUnit(2, 2);

        Assert.Equal(0u, unit.RandomState);
        map.AddEntity(unit);

        Assert.NotEqual(0u, unit.RandomState);
        Assert.Equal(DeterministicRandom.CreateSeed(4711, unit.Id), unit.RandomState);
    }

    /// <summary>
    /// Seeds entities a level file placed before the match seed was known.
    /// </summary>
    /// <remarks>
    /// Level entities exist before any match does. Without this the same map would replay the
    /// same rolls for its pre-placed units in every match.
    /// </remarks>
    [Fact]
    public void AssigningTheSeedLaterSeedsExistingEntities()
    {
        var map = new GameMap(16, 16);
        Infantry unit = CreateUnit(3, 3);
        map.AddEntity(unit);
        Assert.Equal(0u, unit.RandomState);

        map.AssignRandomSeed(1234);

        Assert.Equal(DeterministicRandom.CreateSeed(1234, unit.Id), unit.RandomState);
    }

    /// <summary>
    /// Leaves a stream alone once it has advanced, so a later seed cannot rewind it.
    /// </summary>
    [Fact]
    public void AssigningTheSeedTwiceDoesNotRewindStreams()
    {
        var map = new GameMap(16, 16);
        map.AssignRandomSeed(1);
        Infantry unit = CreateUnit(4, 4);
        map.AddEntity(unit);

        unit.NextRandomBelow(100);
        uint advanced = unit.RandomState;

        map.AssignRandomSeed(2);

        Assert.Equal(advanced, unit.RandomState);
    }

    /// <summary>
    /// Gives every entity of one map a distinct stream.
    /// </summary>
    [Fact]
    public void EveryEntityGetsADistinctStream()
    {
        var map = new GameMap(64, 64);
        map.AssignRandomSeed(2024);

        for (int index = 0; index < 200; index++)
        {
            map.AddEntity(CreateUnit(index % 60 + 2, index / 60 + 2));
        }

        uint[] states = map.Entities.Select(entity => entity.RandomState).ToArray();

        Assert.Equal(200, states.Length);
        Assert.Equal(states.Length, states.Distinct().Count());
        Assert.DoesNotContain(0u, states);
    }

    /// <summary>
    /// Gives an entity the same stream regardless of when it was added.
    /// </summary>
    /// <remarks>
    /// This is the property the per-entity streams exist for: because no state is shared,
    /// iteration and insertion order cannot influence what any entity rolls.
    /// </remarks>
    [Fact]
    public void StreamsDoNotDependOnInsertionOrder()
    {
        Infantry[] units =
        [
            CreateUnit(2, 2),
            CreateUnit(3, 3),
            CreateUnit(4, 4),
            CreateUnit(5, 5),
        ];
        uint[] expected = units
            .Select(unit => DeterministicRandom.CreateSeed(77, unit.Id))
            .ToArray();

        var forward = new GameMap(16, 16);
        forward.AssignRandomSeed(77);
        foreach (Infantry unit in units)
        {
            forward.AddEntity(unit);
        }

        uint[] forwardStates = units.Select(unit => unit.RandomState).ToArray();
        foreach (Infantry unit in units)
        {
            unit.RestoreRandomState(0);
        }

        var backward = new GameMap(16, 16);
        backward.AssignRandomSeed(77);
        foreach (Infantry unit in units.Reverse())
        {
            backward.AddEntity(unit);
        }

        Assert.Equal(expected, forwardStates);
        Assert.Equal(expected, units.Select(unit => unit.RandomState));
    }

    /// <summary>
    /// Refuses to draw from a stream that was never seeded.
    /// </summary>
    /// <remarks>
    /// Silently substituting a constant would give every unseeded entity the same sequence,
    /// which is exactly the correlation the per-entity streams remove.
    /// </remarks>
    [Fact]
    public void DrawingFromAnUnseededStreamThrows()
    {
        Infantry unit = CreateUnit(2, 2);

        Assert.Throws<InvalidOperationException>(() => unit.NextRandomBelow(10));
        Assert.Throws<InvalidOperationException>(() => unit.NextRandomSigned(4));
        Assert.Throws<InvalidOperationException>(() => unit.NextRandomChance(50));
        Assert.Throws<InvalidOperationException>(() => unit.NextRandomSeed());
    }

    /// <summary>
    /// Advances the stored state on every draw so that draws do not repeat.
    /// </summary>
    [Fact]
    public void DrawingAdvancesTheStoredState()
    {
        var map = new GameMap(16, 16);
        map.AssignRandomSeed(5);
        Infantry unit = CreateUnit(2, 2);
        map.AddEntity(unit);

        uint before = unit.RandomState;
        int first = unit.NextRandomBelow(1000);
        uint after = unit.RandomState;
        int second = unit.NextRandomBelow(1000);

        Assert.NotEqual(before, after);
        Assert.NotEqual(after, unit.RandomState);
        Assert.InRange(first, 0, 999);
        Assert.InRange(second, 0, 999);
    }

    /// <summary>
    /// Carries the advanced stream through a snapshot round trip.
    /// </summary>
    /// <remarks>
    /// A peer that recovers from a desync has to continue the streams rather than restart
    /// them, or its rolls diverge from the peers that never lost sync.
    /// </remarks>
    [Fact]
    public void SnapshotsPreserveAdvancedStreams()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 99);
        var map = new GameMap(32, 32);
        state.AttachGameplayMap(map);
        Infantry unit = CreateUnit(6, 6);
        map.AddEntity(unit);

        for (int index = 0; index < 5; index++)
        {
            unit.NextRandomBelow(100);
        }

        uint advanced = unit.RandomState;
        Assert.NotEqual(DeterministicRandom.CreateSeed(99, unit.Id), advanced);

        byte[] snapshot = GameStateSnapshotCodec.Serialize(state);
        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(snapshot);

        GameEntity restoredUnit = Assert.Single(
            restored.Map.Entities,
            entity => entity.Id == unit.Id);
        Assert.Equal(advanced, restoredUnit.RandomState);
        Assert.Equal(
            GameStateHasher.Compute(state),
            GameStateHasher.Compute(restored));
    }

    /// <summary>
    /// Creates one machine gunner at a tile position.
    /// </summary>
    /// <param name="tileX">The horizontal tile coordinate.</param>
    /// <param name="tileY">The vertical tile coordinate.</param>
    /// <returns>The created unit.</returns>
    private static Infantry CreateUnit(int tileX, int tileY) =>
        new(
            new FixedVector2(
                Fixed64.FromInt32(tileX * MapTile.WidthInPixels + 16),
                Fixed64.FromInt32(tileY * MapTile.HeightInPixels + 16)),
            maximumHitPoints: 450,
            ownerId: 1,
            definitionId: GunnerDefinitionId,
            spriteId: 212);
}
