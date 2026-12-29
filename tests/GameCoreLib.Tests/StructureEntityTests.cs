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
using GameCoreLib.Enums;
using GameCoreLib.LevelFiles;
using GameCoreLib.LevelFiles.Documents;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using System.Text.Json;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies the shared structure hierarchy and its CCE document mapping.
/// </summary>
public sealed class StructureEntityTests
{
    /// <summary>
    /// Verifies that structures expose all supported lifecycle states.
    /// </summary>
    [Fact]
    public void LifecycleContainsOnlyStructureStates()
    {
        StructureState[] states = Enum.GetValues<StructureState>();

        Assert.Equal(
            [
                StructureState.Transforming,
                StructureState.Constructing,
                StructureState.Operational,
                StructureState.Destroying,
                StructureState.Recycling,
            ],
            states);
    }

    /// <summary>
    /// Verifies that pre-placed structures start operational and fully constructed.
    /// </summary>
    [Fact]
    public void StructureDefaultsToOperationalAndFullyConstructed()
    {
        var structure = new Building(FixedVector2.Zero, 100, 1, 72, 188);

        Assert.Equal(72, structure.DefinitionId);
        Assert.Equal(StructureState.Operational, structure.State);
        Assert.Equal(Fixed64.OneRaw, structure.ConstructionProgress.RawValue);
    }

    /// <summary>
    /// Retains construction damage when the structure becomes operational.
    /// </summary>
    [Fact]
    public void ConstructionCompletionRetainsDamage()
    {
        var structure = new Building(FixedVector2.Zero, 100, 1, 72, 188);
        structure.EnterState(StructureState.Constructing, Fixed64.Zero);
        structure.AdvanceConstructionProgress(Fixed64.FromRaw(Fixed64.OneRaw));
        structure.ApplyDamage(40);

        structure.EnterState(
            StructureState.Operational,
            Fixed64.FromRaw(Fixed64.OneRaw));

        Assert.Equal(StructureState.Operational, structure.State);
        Assert.Equal(Fixed64.OneRaw, structure.ConstructionProgress.RawValue);
        Assert.Equal(60, structure.HitPoints);
    }

    /// <summary>
    /// Adds construction health progressively while retaining damage until completion.
    /// </summary>
    [Fact]
    public void ConstructionProgressAddsHealthAndRetainsDamage()
    {
        var structure = new Building(FixedVector2.Zero, 100, 1, 72, 188);
        structure.EnterState(StructureState.Constructing, Fixed64.Zero);

        Assert.Equal(0, structure.HitPoints);

        structure.AdvanceConstructionProgress(Fixed64.FromRaw(Fixed64.OneRaw / 2));
        Assert.Equal(50, structure.HitPoints);

        structure.ApplyDamage(10);
        structure.AdvanceConstructionProgress(Fixed64.FromRaw(Fixed64.OneRaw * 3 / 4));
        Assert.Equal(65, structure.HitPoints);

        structure.AdvanceConstructionProgress(Fixed64.FromRaw(Fixed64.OneRaw));
        structure.EnterState(StructureState.Operational, Fixed64.FromRaw(Fixed64.OneRaw));
        Assert.Equal(90, structure.HitPoints);
    }

    /// <summary>
    /// Reaches full health when an undamaged construction completes.
    /// </summary>
    [Fact]
    public void UndamagedConstructionCompletionReachesFullHealth()
    {
        var structure = new Building(FixedVector2.Zero, 100, 1, 72, 188);
        structure.EnterState(StructureState.Constructing, Fixed64.Zero);

        structure.AdvanceConstructionProgress(Fixed64.FromRaw(Fixed64.OneRaw));
        structure.EnterState(StructureState.Operational, Fixed64.FromRaw(Fixed64.OneRaw));

        Assert.Equal(structure.MaximumHitPoints, structure.HitPoints);
    }

    /// <summary>
    /// Verifies that structures reject a negative source definition identifier.
    /// </summary>
    [Fact]
    public void StructureDefinitionIdMustBeValid()
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => new Building(FixedVector2.Zero, 100, 1, -1, 188));
        Assert.Throws<ArgumentException>(
            () => new Building(FixedVector2.Zero, 100, 1, 72, 37));
        Assert.Throws<ArgumentException>(
            () => new Building(FixedVector2.Zero, 100, 1, 103, 217));
    }

    /// <summary>
    /// Verifies construction phase selection for different phase counts and progress boundaries.
    /// </summary>
    [Theory]
    [InlineData(0, 5, 0)]
    [InlineData(858993459, 5, 0)]
    [InlineData(858993460, 5, 1)]
    [InlineData(3435973836, 5, 3)]
    [InlineData(3435973837, 5, 4)]
    [InlineData(Fixed64.OneRaw, 5, 4)]
    [InlineData(Fixed64.OneRaw, 3, 2)]
    public void ConstructionProgressSelectsPhase(long progressRaw, int phaseCount, int expectedPhase)
    {
        var structure = new Building(FixedVector2.Zero, 100, 1, 72, 188)
        {
            State = StructureState.Constructing,
            ConstructionProgress = Fixed64.FromRaw(progressRaw),
        };

        Assert.Equal(expectedPhase, structure.GetConstructionPhase(phaseCount));
    }

    /// <summary>
    /// Verifies that construction progress and phase counts reject values outside their domains.
    /// </summary>
    [Fact]
    public void ConstructionProgressAndPhaseCountMustBeValid()
    {
        var structure = new Building(FixedVector2.Zero, 100, 1, 72, 188);

        Assert.Throws<ArgumentOutOfRangeException>(
            () => structure.ConstructionProgress = Fixed64.FromRaw(-1));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => structure.ConstructionProgress = Fixed64.FromRaw(Fixed64.OneRaw + 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => structure.GetConstructionPhase(0));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => structure.State = (StructureState)int.MaxValue);
    }

    /// <summary>
    /// Verifies that visual damage bands are derived from hit points at the documented thirds.
    /// </summary>
    [Fact]
    public void DamageStateIsDerivedFromHitPoints()
    {
        var structure = new Building(FixedVector2.Zero, 300, 1, 72, 188);

        Assert.Equal(StructureDamageState.Healthy, structure.DamageState);

        structure.ApplyDamage(100);
        Assert.Equal(StructureDamageState.Damaged, structure.DamageState);

        structure.ApplyDamage(100);
        Assert.Equal(StructureDamageState.Damaged, structure.DamageState);

        structure.ApplyDamage(1);
        Assert.Equal(StructureDamageState.Critical, structure.DamageState);

        structure.RestoreHitPoints(102);
        Assert.Equal(StructureDamageState.Healthy, structure.DamageState);
    }

    /// <summary>
    /// Verifies that all concrete structures share damage and lifecycle behavior.
    /// </summary>
    [Fact]
    public void StructuresShareDamageAndLifecycleBehavior()
    {
        StructureEntity[] structures =
        [
            new Building(FixedVector2.Zero, 10, 1, 72, 188),
            new Tower(FixedVector2.Zero, 10, 1, 103, 217, TowerKind.GuardGun),
            new Fence(FixedVector2.Zero, 10, 1, 115, 249, FenceKind.Barricade),
        ];

        foreach (StructureEntity structure in structures)
        {
            structure.State = StructureState.Constructing;
            structure.ApplyDamage(structure.MaximumHitPoints);

            Assert.Equal(StructureState.Constructing, structure.State);
            Assert.True(structure.IsDestroyed);
        }
    }

    /// <summary>
    /// Verifies that tower, fence, and secondary visual state survives a CCE document roundtrip.
    /// </summary>
    [Fact]
    public void TowerAndFenceStateRoundTripsThroughCceDocument()
    {
        GameLevel level = CreateLevel();
        var target = new Building(FixedVector2.FromPixels(16, 16), 100, 1, 72, 188);
        var tower = new Tower(FixedVector2.FromPixels(32, 32), 80, 1, 103, 217, TowerKind.GuardGun)
        {
            State = StructureState.Operational,
            TargetEntityId = target.Id,
            SecondarySprite = new SecondarySpriteState(218)
            {
                AnimationIndex = 3,
                DirectionTableIndex = 1,
                Direction = 7,
                Angle = 0x70,
                FrameIndex = 2,
            },
        };
        var fence = new Fence(FixedVector2.FromPixels(64, 32), 40, 1, 115, 249, FenceKind.Barricade)
        {
            State = StructureState.Constructing,
        };
        tower.ApplyDamage(5);
        fence.ApplyDamage(10);
        level.Map.AddEntity(target);
        level.Map.AddEntity(tower);
        level.Map.AddEntity(fence);

        LevelDocument document = GameLevelArchiveData.CreateLevelDocument(level, 1);
        string json = JsonSerializer.Serialize(document, GameLevelArchiveData.JsonOptions);
        LevelDocument restoredDocument = JsonSerializer.Deserialize<LevelDocument>(
            json,
            GameLevelArchiveData.JsonOptions)!;
        GameLevel restoredLevel = GameLevelArchiveData.CreateGameLevel(restoredDocument, 1);

        Building restoredTarget = Assert.IsType<Building>(restoredLevel.Map.Entities[0]);
        Assert.Equal(72, restoredTarget.DefinitionId);

        Tower restoredTower = Assert.IsType<Tower>(restoredLevel.Map.Entities[1]);
        Assert.Equal(103, restoredTower.DefinitionId);
        Assert.Equal(TowerKind.GuardGun, restoredTower.Kind);
        Assert.Equal(tower.TargetEntityId, restoredTower.TargetEntityId);
        Assert.Equal(tower.AttackCooldownTicks, restoredTower.AttackCooldownTicks);
        Assert.Equal(tower.HitPoints, restoredTower.HitPoints);
        Assert.NotNull(restoredTower.SecondarySprite);
        Assert.Equal(218, restoredTower.SecondarySprite.SpriteId);
        Assert.Equal(3, restoredTower.SecondarySprite.AnimationIndex);
        Assert.Equal(1, restoredTower.SecondarySprite.DirectionTableIndex);
        Assert.Equal(7, restoredTower.SecondarySprite.Direction);
        Assert.Equal(0x70, restoredTower.SecondarySprite.Angle);
        Assert.Equal(2, restoredTower.SecondarySprite.FrameIndex);

        Fence restoredFence = Assert.IsType<Fence>(restoredLevel.Map.Entities[2]);
        Assert.Equal(115, restoredFence.DefinitionId);
        Assert.Equal(FenceKind.Barricade, restoredFence.Kind);
        Assert.Equal(StructureState.Constructing, restoredFence.State);
        Assert.Equal(fence.HitPoints, restoredFence.HitPoints);
    }

    /// <summary>
    /// Verifies that CCE structures require their stable source definition identifier.
    /// </summary>
    [Fact]
    public void StructureDefinitionIdIsRequiredInCceDocument()
    {
        GameLevel level = CreateLevel();
        level.Map.AddEntity(new Building(FixedVector2.Zero, 100, 1, 72, 188));
        LevelDocument document = GameLevelArchiveData.CreateLevelDocument(level, 1);
        document.Entities![0].DefinitionId = null;

        Assert.Throws<InvalidDataException>(() => GameLevelArchiveData.CreateGameLevel(document, 1));
    }

    /// <summary>
    /// Verifies persistence of structure progress, active state, vehicle definitions, and transient effects.
    /// </summary>
    [Fact]
    public void CompleteBuildingRuntimeStateRoundTripsThroughCceDocument()
    {
        GameLevel level = CreateLevel();
        var barrier = new Fence(
            FixedVector2.Zero,
            7500,
            1,
            118,
            250,
            FenceKind.EnergyBarrier);
        barrier.RestoreLifecycleState(
            StructureState.Operational,
            Fixed64.FromRaw(Fixed64.OneRaw),
            0,
            isActive: true);
        var vehicle = new Vehicle(FixedVector2.Zero, 1000, 1, 42, 237);
        var effect = new VisualEffectEntity(FixedVector2.Zero, 1, 5, 6, 18);
        effect.RestoreElapsedTicks(7);
        level.Map.AddEntity(barrier);
        level.Map.AddEntity(vehicle);
        level.Map.AddEntity(effect);

        LevelDocument document = GameLevelArchiveData.CreateLevelDocument(level, 1);
        GameLevel restored = GameLevelArchiveData.CreateGameLevel(document, 1);

        Fence restoredBarrier = Assert.IsType<Fence>(restored.Map.Entities[0]);
        Assert.Equal(Fixed64.OneRaw, restoredBarrier.ConstructionProgress.RawValue);
        Assert.Equal(0, restoredBarrier.StateElapsedTicks);
        Assert.True(restoredBarrier.IsActive);

        Vehicle restoredVehicle = Assert.IsType<Vehicle>(restored.Map.Entities[1]);
        Assert.Equal(42, restoredVehicle.DefinitionId);
        Assert.Equal(237, restoredVehicle.SpriteId);

        VisualEffectEntity restoredEffect = Assert.IsType<VisualEffectEntity>(restored.Map.Entities[2]);
        Assert.Equal(18, restoredEffect.FrameCount);
        Assert.Equal(12, restoredEffect.DurationTicks);
        Assert.Equal(7, restoredEffect.ElapsedTicks);
        Assert.Equal(10, restoredEffect.FrameIndex);
    }

    /// <summary>
    /// Verifies that CCE structures require deterministic lifecycle progress fields.
    /// </summary>
    [Fact]
    public void StructureLifecycleProgressIsRequiredInCceDocument()
    {
        GameLevel level = CreateLevel();
        level.Map.AddEntity(new Building(FixedVector2.Zero, 100, 1, 72, 188));
        LevelDocument document = GameLevelArchiveData.CreateLevelDocument(level, 1);
        document.Entities![0].ConstructionProgressRaw = null;

        Assert.Throws<InvalidDataException>(() => GameLevelArchiveData.CreateGameLevel(document, 1));
    }

    /// <summary>
    /// Verifies that a tower cannot persist a target outside its level.
    /// </summary>
    [Fact]
    public void TowerTargetMustReferenceEntityInLevel()
    {
        GameLevel level = CreateLevel();
        level.Map.AddEntity(new Tower(FixedVector2.Zero, 80, 1, 103, 217, TowerKind.GuardGun)
        {
            TargetEntityId = Guid.NewGuid(),
        });

        Assert.Throws<InvalidDataException>(
            () => GameLevelArchiveData.CreateLevelDocument(level, 1));
    }

    /// <summary>
    /// Verifies that an invalid secondary sprite state cannot be persisted.
    /// </summary>
    [Fact]
    public void SecondarySpriteStateMustBeValid()
    {
        GameLevel level = CreateLevel();
        level.Map.AddEntity(new Building(FixedVector2.Zero, 80, 1, 72, 188)
        {
            SecondarySprite = new SecondarySpriteState(218)
            {
                DirectionTableIndex = -2,
            },
        });

        Assert.Throws<InvalidDataException>(
            () => GameLevelArchiveData.CreateLevelDocument(level, 1));
    }

    /// <summary>
    /// Creates the minimal valid level used by structure serialization tests.
    /// </summary>
    /// <returns>A level with one terrain tile and one player.</returns>
    private static GameLevel CreateLevel()
    {
        var level = new GameLevel(new GameMap(1, 1));
        level.AddPlayer(new GamePlayer(1, GameSpriteFaction.Remnants, 0));
        return level;
    }
}
