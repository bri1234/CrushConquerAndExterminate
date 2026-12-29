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

using GameCoreLib.Buildings;
using GameCoreLib.Actions;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies deterministic elimination and alliance changes during multiplayer matches.
/// </summary>
public sealed class MultiplayerMatchStateTests
{
    /// <summary>
    /// Keeps players with a building or mobile unit alive and eliminates an owner without either.
    /// </summary>
    [Fact]
    public void PlayersNeedABuildingOrMobileUnitToRemainActive()
    {
        LockstepGameState state = CreateState(
            MultiplayerVictoryMode.DeathMatch,
            (1, 1),
            (2, 2),
            (3, 3),
            (4, 4));
        Vehicle vehicle = AddGunner(state.Map, playerId: 1, pixelX: 160, pixelY: 160);
        Building building = AddBuilding(state.Map, playerId: 2, pixelX: 640, pixelY: 640);
        state.Map.AddEntity(new OilPatch(FixedVector2.FromPixels(320, 320), ownerId: 3, spriteId: 16));
        AddGunner(state.Map, playerId: 4, pixelX: 1120, pixelY: 1120);

        state.ApplyTick(1, []);

        Assert.False(state.Match.IsEliminated(1));
        Assert.False(state.Match.IsEliminated(2));
        Assert.True(state.Match.IsEliminated(3));

        state.Map.RemoveEntity(vehicle);
        state.ApplyTick(2, []);

        Assert.True(state.Match.IsEliminated(1));
        Assert.False(state.Match.IsEliminated(2));
        Assert.Contains(building, state.Map.Entities);

        building.ApplyDamage(building.MaximumHitPoints);
        state.ApplyTick(3, []);

        Assert.True(state.Match.IsEliminated(2));
        Assert.True(state.Match.IsComplete);
        Assert.Equal([4], state.Match.WinningPlayerIds);
    }

    /// <summary>
    /// Keeps normal targeting friendly-safe until the last opposing team dissolves the alliance.
    /// </summary>
    [Fact]
    public void DeathMatchDissolvesTheLastSurvivingAlliance()
    {
        LockstepGameState state = CreateState(
            MultiplayerVictoryMode.DeathMatch,
            (1, 1),
            (2, 1),
            (3, 2));
        Vehicle first = AddGunner(state.Map, playerId: 1, pixelX: 160, pixelY: 160);
        Vehicle ally = AddGunner(state.Map, playerId: 2, pixelX: 320, pixelY: 160);
        Vehicle enemy = AddGunner(state.Map, playerId: 3, pixelX: 960, pixelY: 960);
        GameCommand attackAlly = GameCommand.Attack(1, 1, first.Id, ally.Id);

        Assert.True(state.Match.AreAllied(1, 2));
        Assert.True(state.IsCommandValid(attackAlly));
        Assert.Null(UnitActionTargetResolver.Resolve([first], 1, ally, state.Match));
        Assert.NotNull(UnitActionTargetResolver.ResolveForcedAttack(
            [first],
            1,
            ally,
            state.Match));
        Assert.True(state.IsCommandValid(GameCommand.Attack(1, 2, first.Id, enemy.Id)));

        state.Map.RemoveEntity(enemy);
        state.ApplyTick(1, []);

        Assert.True(state.Match.IsEliminated(3));
        Assert.False(state.Match.AreAllied(1, 2));
        Assert.Equal(1, state.Match.Players[1].TeamId);
        Assert.Equal(2, state.Match.Players[2].TeamId);
        Assert.True(state.IsCommandValid(attackAlly));
        Assert.NotNull(UnitActionTargetResolver.Resolve([first], 1, ally, state.Match));

        state.Map.RemoveEntity(ally);
        state.ApplyTick(2, []);

        Assert.True(state.Match.IsComplete);
        Assert.Equal(1, state.Match.WinningTeamId);
        Assert.Equal([1], state.Match.WinningPlayerIds);
    }

    /// <summary>
    /// Applies an explicit attack command against an allied mobile unit but not an allied building.
    /// </summary>
    [Fact]
    public void ExplicitAttackCanFireAtAlliedUnitButNotAlliedBuilding()
    {
        LockstepGameState state = CreateState(
            MultiplayerVictoryMode.DeathMatch,
            (1, 1),
            (2, 1),
            (3, 2));
        Vehicle attacker = AddGunner(state.Map, playerId: 1, pixelX: 160, pixelY: 160);
        Vehicle ally = AddGunner(state.Map, playerId: 2, pixelX: 320, pixelY: 160);
        Building alliedBuilding = AddBuilding(
            state.Map,
            playerId: 2,
            pixelX: 640,
            pixelY: 640);
        AddGunner(state.Map, playerId: 3, pixelX: 1120, pixelY: 1120);
        GameCommand attackAlly = GameCommand.Attack(1, 1, attacker.Id, ally.Id);

        Assert.True(state.IsCommandValid(attackAlly));
        Assert.False(state.IsCommandValid(GameCommand.Attack(
            1,
            2,
            attacker.Id,
            alliedBuilding.Id)));

        int tick = 1;
        state.ApplyTick(tick, [attackAlly]);
        while (tick < 100 && attacker.ShotSequence == 0)
        {
            state.ApplyTick(++tick, []);
        }

        Assert.True(attacker.ShotSequence > 0);
        Assert.Equal(ally.Id, attacker.TargetEntityId);
    }

    /// <summary>
    /// Retains the final alliance when the lobby selected the shared ally-win rule.
    /// </summary>
    [Fact]
    public void AllyWinRetainsTheLastSurvivingAlliance()
    {
        LockstepGameState state = CreateState(
            MultiplayerVictoryMode.AllyWin,
            (1, 1),
            (2, 1),
            (3, 2));
        AddGunner(state.Map, playerId: 1, pixelX: 160, pixelY: 160);
        AddGunner(state.Map, playerId: 2, pixelX: 320, pixelY: 160);

        state.ApplyTick(1, []);

        Assert.True(state.Match.IsEliminated(3));
        Assert.True(state.Match.AreAllied(1, 2));
        Assert.Equal(1, state.Match.Players[1].TeamId);
        Assert.Equal(1, state.Match.Players[2].TeamId);
        Assert.True(state.Match.IsComplete);
        Assert.Equal(1, state.Match.WinningTeamId);
        Assert.Equal([1, 2], state.Match.WinningPlayerIds);
    }

    /// <summary>
    /// Carries eliminated players and dissolved teams through canonical snapshot recovery.
    /// </summary>
    [Fact]
    public void MatchStateSurvivesASnapshotRoundTrip()
    {
        LockstepGameState state = CreateState(
            MultiplayerVictoryMode.DeathMatch,
            (1, 1),
            (2, 1),
            (3, 2));
        AddGunner(state.Map, playerId: 1, pixelX: 160, pixelY: 160);
        Vehicle ally = AddGunner(state.Map, playerId: 2, pixelX: 320, pixelY: 160);
        state.ApplyTick(1, []);
        state.Map.RemoveEntity(ally);
        state.ApplyTick(2, []);

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(
            GameStateSnapshotCodec.Serialize(state));

        Assert.Equal(MultiplayerVictoryMode.DeathMatch, restored.Match.VictoryMode);
        Assert.True(restored.Match.IsEliminated(3));
        Assert.False(restored.Match.AreAllied(1, 2));
        Assert.True(restored.Match.IsComplete);
        Assert.Equal([1], restored.Match.WinningPlayerIds);
        Assert.Equal(GameStateHasher.Compute(state), GameStateHasher.Compute(restored));
    }

    /// <summary>
    /// Creates a state with an empty gameplay map and explicit teams.
    /// </summary>
    /// <param name="victoryMode">The selected victory rule.</param>
    /// <param name="players">Player and team identifier pairs.</param>
    /// <returns>The configured state.</returns>
    private static LockstepGameState CreateState(
        MultiplayerVictoryMode victoryMode,
        params (int PlayerId, int TeamId)[] players)
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(
            players.Select(player => player.PlayerId),
            randomSeed: 42);
        state.ConfigureMatch(
            players.ToDictionary(player => player.PlayerId, player => player.TeamId),
            victoryMode);
        state.AttachGameplayMap(new GameMap(40, 40));
        return state;
    }

    /// <summary>Adds one armed vehicle owned by a player.</summary>
    /// <param name="map">The receiving map.</param>
    /// <param name="playerId">The owner identifier.</param>
    /// <param name="pixelX">The horizontal world position.</param>
    /// <param name="pixelY">The vertical world position.</param>
    /// <returns>The added vehicle.</returns>
    private static Vehicle AddGunner(GameMap map, int playerId, int pixelX, int pixelY)
    {
        var vehicle = new Vehicle(
            FixedVector2.FromPixels(pixelX, pixelY),
            maximumHitPoints: 750,
            playerId,
            definitionId: 52,
            spriteId: 226);
        vehicle.RestorePersistentState(new Guid($"00000000-0000-0000-0000-{playerId:D12}"));
        map.AddEntity(vehicle);
        return vehicle;
    }

    /// <summary>Adds one operational building owned by a player.</summary>
    /// <param name="map">The receiving map.</param>
    /// <param name="playerId">The owner identifier.</param>
    /// <param name="pixelX">The horizontal world position.</param>
    /// <param name="pixelY">The vertical world position.</param>
    /// <returns>The added building.</returns>
    private static Building AddBuilding(GameMap map, int playerId, int pixelX, int pixelY)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(75);
        var building = new Building(
            FixedVector2.FromPixels(pixelX, pixelY),
            definition.MaximumHitPoints,
            playerId,
            definition.Id,
            definition.SpriteId);
        building.RestorePersistentState(new Guid($"10000000-0000-0000-0000-{playerId:D12}"));
        map.AddEntity(building);
        return building;
    }
}
