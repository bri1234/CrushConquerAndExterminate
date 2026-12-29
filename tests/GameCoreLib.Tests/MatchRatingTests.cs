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
using GameCoreLib.Multiplayer.Lobby;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies multiplayer ratings, score ownership, and resource-credit persistence.</summary>
public sealed class MatchRatingTests
{
    /// <summary>Truncates the ratio and handles integer extremes without overflow.</summary>
    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(1, 0, 4)]
    [InlineData(5, 2, 6)]
    [InlineData(10, 2, 10)]
    [InlineData(int.MaxValue, 0, 10)]
    [InlineData(int.MaxValue, int.MaxValue, 3)]
    public void RankUsesKillsAndLosses(int kills, int losses, int expected) =>
        Assert.Equal(expected, MatchRating.GetRankIndex(kills, losses));

    /// <summary>Selects the faction labels at both ends of the rank table.</summary>
    [Theory]
    [InlineData(GameSpriteFaction.Remnants, "11. Potato Peeler", "1. Superman")]
    [InlineData(GameSpriteFaction.Ashborn, "11. Symmetrical", "1. Totally Mutated")]
    [InlineData(GameSpriteFaction.Mechanoids, "11. Run of the Mill", "1. Self-Aware")]
    public void RankNamesDependOnFaction(GameSpriteFaction faction, string worst, string best)
    {
        Assert.Equal(worst, MatchRating.GetRankName(faction, 0));
        Assert.Equal(best, MatchRating.GetRankName(faction, 10));
        Assert.Equal(11, Enumerable.Range(0, 11).Select(rank => MatchRating.GetRankName(faction, rank)).Distinct().Count());
    }

    /// <summary>Counts only subsequent credits and retains them together with the score through snapshots.</summary>
    [Fact]
    public void ResourceIncomeSurvivesSnapshotsAndAffectsTheirHash()
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 42);
        PlayerProductionState player = state.Production.Players[1];
        Assert.Equal(0, player.EarnedResources);
        player.AddResources(150);
        player.AddResources(250);
        player.AddResources(100, isIncome: false);
        Assert.True(player.TryDebitResource());
        player.RestoreCombatRecord(5, 2, 1, 1);

        byte[] snapshot = GameStateSnapshotCodec.Serialize(state);
        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(snapshot);
        PlayerProductionState restoredPlayer = restored.Production.Players[1];
        Assert.Equal(player.Resources, restoredPlayer.Resources);
        Assert.Equal(400, restoredPlayer.EarnedResources);
        Assert.Equal(6, MatchRating.GetRankIndex(restoredPlayer.Kills, restoredPlayer.Losses));
        Assert.Equal(snapshot, GameStateSnapshotCodec.Serialize(restored));

        ulong previousHash = GameStateHasher.Compute(restored);
        restoredPlayer.RestoreEarnedResources(401);
        Assert.NotEqual(previousHash, GameStateHasher.Compute(restored));
    }

    /// <summary>Uses owner identity, rather than alliance membership, to classify friendly fire.</summary>
    [Theory]
    [InlineData(1, 0, 1)]
    [InlineData(2, 1, 0)]
    public void FriendlyFireMeansSameOwner(int victimOwner, int kills, int friendlyFire)
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 42);
        state.ConfigureMatch(new Dictionary<int, int> { [1] = 1, [2] = 1 }, MultiplayerVictoryMode.AllyWin);
        var map = new GameMap(32, 32);
        var attacker = new Infantry(FixedVector2.FromPixels(100, 100), 450, 1, 6, 212);
        var victim = new Infantry(FixedVector2.FromPixels(200, 100), 450, victimOwner, 6, 212);
        map.AddEntity(attacker);
        map.AddEntity(victim);

        new DamageResolver(map, state.Production.Players, state.Match).Apply(victim, 500, attacker);

        Assert.Equal(kills, state.Production.Players[1].Kills);
        Assert.Equal(friendlyFire, state.Production.Players[1].FriendlyFireKills);
        Assert.Equal(1, state.Production.Players[victimOwner].Losses);
    }

    /// <summary>Does not record a combat statistic when either owner is neutral or missing.</summary>
    [Theory]
    [InlineData(0, 2)]
    [InlineData(1, 0)]
    [InlineData(3, 2)]
    public void BothOwnersMustBeParticipatingPlayers(int attackerOwner, int victimOwner)
    {
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 42);
        var map = new GameMap(32, 32);
        var attacker = new Infantry(FixedVector2.FromPixels(100, 100), 450, attackerOwner, 6, 212);
        var victim = new Infantry(FixedVector2.FromPixels(200, 100), 450, victimOwner, 6, 212);
        map.AddEntity(attacker);
        map.AddEntity(victim);

        new DamageResolver(map, state.Production.Players).Apply(victim, 500, attacker);

        Assert.True(victim.IsDestroyed);
        Assert.All(state.Production.Players.Values, player =>
        {
            Assert.Equal(0, player.Kills);
            Assert.Equal(0, player.Losses);
        });
    }
}
