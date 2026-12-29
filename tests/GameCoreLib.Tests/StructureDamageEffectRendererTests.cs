/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Effects;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.Render;
using GameCoreLib.SpriteFiles;
using Microsoft.Xna.Framework;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Verifies the smoke and fire a damaged building carries.</summary>
public sealed class StructureDamageEffectRendererTests
{
    /// <summary>The definition of a normal large building.</summary>
    private const int BuildingDefinitionId = 72;

    /// <summary>The largest distance an effect may sit from the building anchor.</summary>
    private const int OffsetInPixels = 8;

    /// <summary>The height both the smoke and the fire are drawn above the building.</summary>
    private const int HeightInPixels = 10;

    /// <summary>An intact building shows nothing.</summary>
    [Fact]
    public void HealthyBuildingShowsNothing()
    {
        (GameLevel level, Building building) = CreateLevel();

        Assert.Equal(StructureDamageState.Healthy, building.DamageState);
        Assert.Empty(Resolve(level, TimeSpan.Zero));
    }

    /// <summary>A damaged building smokes and does not burn.</summary>
    [Fact]
    public void DamagedBuildingShowsSmokeOnly()
    {
        (GameLevel level, Building building) = CreateLevel();
        Damage(level, building, StructureDamageState.Damaged);

        EntityEffectSprite effect = Assert.Single(Resolve(level, TimeSpan.Zero));

        Assert.InRange(effect.AnimationIndex, 9, 14);
    }

    /// <summary>A nearly destroyed building smokes and burns.</summary>
    [Fact]
    public void CriticalBuildingShowsSmokeAndFire()
    {
        (GameLevel level, Building building) = CreateLevel();
        Damage(level, building, StructureDamageState.Critical);

        IReadOnlyList<EntityEffectSprite> effects = Resolve(level, TimeSpan.Zero);

        Assert.Equal(2, effects.Count);

        // The smoke comes first so that the fire is drawn over it, not behind it.
        Assert.InRange(effects[0].AnimationIndex, 9, 14);
        Assert.InRange(effects[1].AnimationIndex, 15, 20);
    }

    /// <summary>Both effects sit on the building instead of on the ground beside it.</summary>
    [Fact]
    public void EffectsSitOnTheBuilding()
    {
        (GameLevel level, Building building) = CreateLevel();
        Damage(level, building, StructureDamageState.Critical);
        Vector2 anchor = building.Position.ToVector2();

        foreach (EntityEffectSprite effect in Resolve(level, TimeSpan.Zero))
        {
            Assert.InRange(effect.WorldPosition.X - anchor.X, -OffsetInPixels, OffsetInPixels);
            Assert.InRange(effect.WorldPosition.Y - anchor.Y, -OffsetInPixels, OffsetInPixels);
            Assert.Equal(HeightInPixels, effect.HeightInPixels);
        }
    }

    /// <summary>Neither effect ever moves or changes its animation.</summary>
    [Fact]
    public void EffectsStayWhereTheyAre()
    {
        (GameLevel level, Building building) = CreateLevel();
        Damage(level, building, StructureDamageState.Critical);
        IReadOnlyList<EntityEffectSprite> first = Copy(Resolve(level, TimeSpan.Zero));

        for (double second = 0.05; second <= 30.0; second += 0.05)
        {
            IReadOnlyList<EntityEffectSprite> current =
                Resolve(level, TimeSpan.FromSeconds(second));

            Assert.Equal(first.Count, current.Count);
            for (int index = 0; index < first.Count; index++)
            {
                Assert.Equal(first[index].AnimationIndex, current[index].AnimationIndex);
                Assert.Equal(first[index].WorldPosition, current[index].WorldPosition);
            }
        }
    }

    /// <summary>The smoke keeps its place and animation when the building turns critical.</summary>
    [Fact]
    public void SmokeSurvivesTheBandChange()
    {
        (GameLevel level, Building building) = CreateLevel();
        Damage(level, building, StructureDamageState.Damaged);
        EntityEffectSprite damagedSmoke = Assert.Single(Resolve(level, TimeSpan.Zero));

        Damage(level, building, StructureDamageState.Critical);
        EntityEffectSprite criticalSmoke = Resolve(level, TimeSpan.Zero)[0];

        Assert.Equal(damagedSmoke.AnimationIndex, criticalSmoke.AnimationIndex);
        Assert.Equal(damagedSmoke.WorldPosition, criticalSmoke.WorldPosition);
    }

    /// <summary>The animations loop instead of ending on their last frame.</summary>
    [Fact]
    public void AnimationsLoopWithinTheirFrameCount()
    {
        (GameLevel level, Building building) = CreateLevel();
        Damage(level, building, StructureDamageState.Critical);
        var smokeFrames = new HashSet<int>();

        for (double second = 0.0; second <= 30.0; second += 0.05)
        {
            IReadOnlyList<EntityEffectSprite> effects =
                Resolve(level, TimeSpan.FromSeconds(second));
            foreach (EntityEffectSprite effect in effects)
            {
                (int frameCount, _) = EffectAnimationTable.Get(effect.SpriteId, effect.AnimationIndex);
                Assert.InRange(effect.FrameIndex, 0, frameCount - 1);
            }

            smokeFrames.Add(effects[0].FrameIndex);
        }

        EntityEffectSprite smoke = Resolve(level, TimeSpan.Zero)[0];
        (int smokeFrameCount, _) = EffectAnimationTable.Get(smoke.SpriteId, smoke.AnimationIndex);
        Assert.Equal(smokeFrameCount, smokeFrames.Count);
    }

    /// <summary>A construction site works up through the damage bands without smoking.</summary>
    [Fact]
    public void ConstructionSiteShowsNothing()
    {
        GameLevel level = CreateLevel(out GameMap map);
        StructureEntity site = new BuildingSystem(map).StartDirectConstruction(
            Guid.NewGuid(),
            BuildingDefinitionId,
            FixedVector2.FromPixels(160, 160),
            ownerId: 1);

        Assert.Equal(StructureState.Constructing, site.State);
        Assert.Equal(StructureDamageState.Critical, site.DamageState);
        Assert.Empty(Resolve(level, TimeSpan.Zero));
    }

    /// <summary>A repaired building stops showing both effects.</summary>
    [Fact]
    public void RepairedBuildingShowsNothing()
    {
        (GameLevel level, Building building) = CreateLevel();
        Damage(level, building, StructureDamageState.Critical);

        Assert.NotEmpty(Resolve(level, TimeSpan.Zero));

        building.RestoreHitPoints(building.MaximumHitPoints);

        Assert.Equal(StructureDamageState.Healthy, building.DamageState);
        Assert.Empty(Resolve(level, TimeSpan.Zero));
    }

    /// <summary>The effects leave with the building they belong to.</summary>
    [Fact]
    public void EffectsLeaveWithTheirBuilding()
    {
        (GameLevel level, Building building) = CreateLevel();
        Damage(level, building, StructureDamageState.Critical);

        Assert.NotEmpty(Resolve(level, TimeSpan.Zero));

        level.Map.RemoveEntity(building);

        Assert.Empty(Resolve(level, TimeSpan.Zero));
    }

    /// <summary>Towers and energy barriers do not emit smoke.</summary>
    /// <param name="definitionId">The tower or barrier definition to damage.</param>
    [Theory]
    [InlineData(103)]
    [InlineData(114)]
    [InlineData(118)]
    [InlineData(120)]
    public void TowersAndBarriersShowNothing(int definitionId)
    {
        GameLevel level = CreateDamagedStructure(definitionId, StructureDamageState.Critical);

        Assert.Empty(Resolve(level, TimeSpan.Zero));
    }

    /// <summary>A plain wall smokes and burns, its effects sitting on its single tile.</summary>
    /// <param name="definitionId">The wall definition to damage.</param>
    [Theory]
    [InlineData(115)]
    [InlineData(117)]
    public void PlainWallsShowSmokeAndFire(int definitionId)
    {
        GameLevel level = CreateDamagedStructure(definitionId, StructureDamageState.Critical);
        StructureEntity wall = level.Map.Entities.OfType<StructureEntity>().Single();

        IReadOnlyList<EntityEffectSprite> effects = Resolve(level, TimeSpan.Zero);

        Assert.Equal(2, effects.Count);
        Assert.Single(effects, effect => effect.AnimationIndex is >= 9 and <= 14);
        Assert.Single(effects, effect => effect.AnimationIndex is >= 15 and <= 20);

        // A one-tile structure is size class 1, whose offset stays below half a pixel.
        Assert.All(effects, effect => Assert.Equal(wall.Position.ToVector2(), effect.WorldPosition));
    }

    /// <summary>Creates a level holding one damaged structure of a definition.</summary>
    private static GameLevel CreateDamagedStructure(int definitionId, StructureDamageState state)
    {
        GameLevel level = CreateLevel(out GameMap map);
        StructureEntity structure = StructureFactory.Create(
            BuildingDefinitionCatalog.Get(definitionId),
            FixedVector2.FromPixels(160, 160),
            ownerId: 1);
        map.AddEntity(structure);
        structure.EnterState(StructureState.Operational, Fixed64.FromRaw(Fixed64.OneRaw));
        Damage(level, structure, state);
        return level;
    }

    /// <summary>Resolves the effects of one level at a presentation time.</summary>
    private static IReadOnlyList<EntityEffectSprite> Resolve(GameLevel level, TimeSpan elapsedTime) =>
        new StructureDamageEffectRenderer().Resolve(level, elapsedTime);

    /// <summary>Copies a resolved list, which the renderer reuses between calls.</summary>
    private static IReadOnlyList<EntityEffectSprite> Copy(
        IReadOnlyList<EntityEffectSprite> effects) => effects.ToArray();

    /// <summary>Creates a level with one finished building and its owner.</summary>
    private static (GameLevel Level, Building Building) CreateLevel()
    {
        GameLevel level = CreateLevel(out GameMap map);
        Building building = Assert.IsType<Building>(StructureFactory.Create(
            BuildingDefinitionCatalog.Get(BuildingDefinitionId),
            FixedVector2.FromPixels(160, 160),
            ownerId: 1));
        map.AddEntity(building);
        building.EnterState(StructureState.Operational, Fixed64.FromRaw(Fixed64.OneRaw));
        return (level, building);
    }

    /// <summary>Creates an empty level with one player.</summary>
    private static GameLevel CreateLevel(out GameMap map)
    {
        map = new GameMap(32, 32);
        map.AssignRandomSeed(4711);
        var level = new GameLevel(map);
        level.AddPlayer(new GamePlayer(1, GameSpriteFaction.Remnants, colorIndex: 0));
        return level;
    }

    /// <summary>Damages a structure until it reaches the requested band.</summary>
    private static void Damage(GameLevel level, StructureEntity structure, StructureDamageState state)
    {
        var damage = new DamageResolver(level.Map);
        while (structure.DamageState < state)
        {
            damage.Apply(structure, 1);
        }

        Assert.Equal(state, structure.DamageState);
    }
}
