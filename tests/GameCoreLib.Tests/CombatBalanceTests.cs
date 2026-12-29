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

using GameCoreLib.Ai;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Multiplayer;
using GameCoreLib.Numerics;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies the editable armour and damage values of a match, their file and their persistence.
/// </summary>
public sealed class CombatBalanceTests
{
    /// <summary>The Colossus, whose default armour is fifty fractions of 256.</summary>
    private const int ColossusDefinitionId = 148;

    /// <summary>The machine gun of the Remnants' gunner.</summary>
    private const int GunnerWeaponId = 4;

    /// <summary>Uses the built-in combat values by default.</summary>
    [Fact]
    public void TheDefaultHoldsTheOriginalValues()
    {
        CombatBalance balance = CombatBalance.Default;

        Assert.All(CombatDefinitionCatalog.All, definition =>
            Assert.Equal(definition.DefaultBaseArmor, balance.GetBaseArmor(definition.DefinitionId)));
        Assert.All(WeaponCatalog.All, weapon => Assert.All(Enum.GetValues<DamageClass>(), damageClass =>
            Assert.Equal(weapon.GetDefaultBaseDamage(damageClass), balance.GetBaseDamage(weapon.WeaponId, damageClass))));
        Assert.Equal(
            [50, 10, 10, 5, 10],
            Enum.GetValues<DamageClass>().Select(damageClass => balance.GetBaseDamage(GunnerWeaponId, damageClass)));
        Assert.True(balance.IsDefault);
    }

    /// <summary>Round-trips the default combat balance through a complete file.</summary>
    [Fact]
    public void AWrittenFileReadsBackUnchanged()
    {
        string json = CombatBalanceFile.Format(CombatBalance.Default);

        CombatBalance balance = CombatBalanceFile.Parse(json);

        Assert.True(balance.IsDefault);
        Assert.Contains("\"definitions\"", json);
        Assert.Contains("\"usedBy\"", json);
        Assert.Contains("\"building\": 5", json);
    }

    /// <summary>
    /// Changes only the values a file lists and keeps every other one.
    /// </summary>
    [Fact]
    public void AFileChangesOnlyTheValuesItLists()
    {
        CombatBalance balance = CombatBalanceFile.Parse("""
            {
              // Comments and trailing commas are allowed.
              "definitions": [ { "id": 148, "armor": 128, } ],
              "weapons": [ { "id": 4, "damage": { "building": 99 } } ]
            }
            """);

        Assert.False(balance.IsDefault);
        Assert.Equal(128, balance.GetBaseArmor(ColossusDefinitionId));
        Assert.Equal(99, balance.GetBaseDamage(GunnerWeaponId, DamageClass.Building));
        Assert.Equal(50, balance.GetBaseDamage(GunnerWeaponId, DamageClass.Infantry));
        Assert.Equal(0, balance.GetBaseArmor(6));
        Assert.Equal(
            CombatBalance.Default.WithBaseArmor(ColossusDefinitionId, 128)
                .WithBaseDamage(GunnerWeaponId, DamageClass.Building, 99),
            balance);
    }

    /// <summary>
    /// Rejects a file that names something unknown, repeats an entry, or holds an invalid value.
    /// </summary>
    /// <param name="json">The rejected file content.</param>
    [Theory]
    [InlineData("""{ "definitions": [ { "id": 999, "armor": 1 } ] }""")]
    [InlineData("""{ "definitions": [ { "id": 6, "armor": 1 }, { "id": 6, "armor": 2 } ] }""")]
    [InlineData("""{ "definitions": [ { "id": 6, "armor": 256 } ] }""")]
    [InlineData("""{ "definitions": [ { "id": 6, "armor": -1 } ] }""")]
    [InlineData("""{ "definitions": [ { "id": 6, "damageClass": "vehicle" } ] }""")]
    [InlineData("""{ "weapons": [ { "id": 90, "damage": { "infantry": 1 } } ] }""")]
    [InlineData("""{ "weapons": [ { "id": 4, "damage": { "tanks": 1 } } ] }""")]
    [InlineData("""{ "weapons": [ { "id": 4, "damage": { "infantry": 4001 } } ] }""")]
    [InlineData("""{ "weapons": [ { "id": 4 }, { "id": 4 } ] }""")]
    [InlineData("""{ "weapons": [ """)]
    public void AnInvalidFileIsRejected(string json) =>
        Assert.Throws<InvalidDataException>(() => CombatBalanceFile.Parse(json));

    /// <summary>Reduces a hit by the armour of the match instead of the default armour.</summary>
    [Fact]
    public void TheArmorOfTheMatchReducesAHit()
    {
        var map = new GameMap(32, 32);
        map.AssignCombatBalance(CombatBalance.Default.WithBaseArmor(ColossusDefinitionId, 128));
        var colossus = new Vehicle(FixedVector2.FromPixels(300, 300), 2000, 2, ColossusDefinitionId, 0);
        map.AddEntity(colossus);

        Assert.Equal(250, new DamageResolver(map).Apply(colossus, 500));
    }

    /// <summary>
    /// Carries the balance through a snapshot and makes it part of the state hash.
    /// </summary>
    [Fact]
    public void TheBalanceTravelsWithTheSnapshotAndTheHash()
    {
        CombatBalance custom = CombatBalance.Default.WithBaseDamage(GunnerWeaponId, DamageClass.Vehicle, 77);
        LockstepGameState original = LockstepGameState.CreateInitialState(2, randomSeed: 5);
        LockstepGameState changed = LockstepGameState.CreateInitialState(2, randomSeed: 5);
        changed.ConfigureCombatBalance(custom);

        LockstepGameState restored = GameStateSnapshotCodec.Deserialize(GameStateSnapshotCodec.Serialize(changed));

        Assert.Equal(custom, restored.CombatBalance);
        Assert.Same(restored.CombatBalance, restored.Map.CombatBalance);
        Assert.NotEqual(GameStateHasher.Compute(original), GameStateHasher.Compute(changed));
        Assert.Same(
            CombatBalance.Default,
            GameStateSnapshotCodec.Deserialize(GameStateSnapshotCodec.Serialize(original)).CombatBalance);
    }

    /// <summary>
    /// Keeps the balance when the gameplay map replaces the initial one, and fixes it once the match runs.
    /// </summary>
    [Fact]
    public void TheBalanceIsChosenBeforeTheMatchRuns()
    {
        CombatBalance custom = CombatBalance.Default.WithBaseArmor(6, 10);
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 5);
        state.ConfigureCombatBalance(custom);

        state.AttachGameplayMap(new GameMap(48, 48));
        state.ApplyTick(1, []);

        Assert.Equal(custom, state.CombatBalance);
        Assert.Throws<InvalidOperationException>(() => state.ConfigureCombatBalance(CombatBalance.Default));
    }

    /// <summary>
    /// Lets a computer player rate with the balance of its match while it decides, and only then.
    /// </summary>
    [Fact]
    public void AComputerPlayerDecidesWithTheBalanceOfItsMatch()
    {
        CombatBalance custom = CombatBalance.Default.WithBaseArmor(6, 10);
        LockstepGameState state = LockstepGameState.CreateInitialState(2, randomSeed: 5);
        state.ConfigureCombatBalance(custom);
        CombatBalance? seen = null;
        var player = new RecordingPlayerAi(
            1,
            new AiSkillProfile(GameCoreLib.Multiplayer.Lobby.MultiplayerAiSkill.Normal, 1, 8),
            (_, _) => seen = AiCombatBalance.Current);

        new AiDirector([player]).Advance(state, 1, _ => true);

        Assert.Same(custom, seen);
        Assert.Same(CombatBalance.Default, AiCombatBalance.Current);
    }
}
