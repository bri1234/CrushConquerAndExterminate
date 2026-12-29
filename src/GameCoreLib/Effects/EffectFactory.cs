/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Buildings;
using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Effects;

/// <summary>Creates the independent effect entities a hit or a death leaves behind.</summary>
internal sealed class EffectFactory
{
    internal const int ExplosionSpriteId = 5;
    internal const int DebrisSpriteId = 21;

    /// <summary>The SOUN slot of the single heavy blast of a large building.</summary>
    private const int LargeBuildingSoundId = 147;

    /// <summary>The SOUN slot shared by the eight sub-explosions of a large building.</summary>
    private const int BuildingSubExplosionSoundId = 150;

    /// <summary>The explosion animation of the main large-building blast.</summary>
    private const int LargeBuildingExplosionAnimationIndex = 0;

    /// <summary>The debris animation thrown up by the main large-building blast.</summary>
    private const int LargeBuildingDebrisAnimationIndex = 8;

    /// <summary>The debris animation of the flame overlay an infantry unit burns under.</summary>
    private const int BurningOverlayAnimationIndex = 15;

    /// <summary>The first of the six organic debris animations.</summary>
    private const int OrganicDebrisFirstAnimationIndex = 23;

    /// <summary>The number of organic debris animations.</summary>
    private const int OrganicDebrisAnimationCount = 6;

    /// <summary>The number of light general debris animations, which start at zero.</summary>
    private const int LightDebrisAnimationCount = 8;

    /// <summary>The first of the two heavy general debris animations.</summary>
    private const int HeavyDebrisFirstAnimationIndex = 21;

    /// <summary>The number of heavy general debris animations.</summary>
    private const int HeavyDebrisAnimationCount = 2;

    /// <summary>The height the explosion of a destroyed entity is lifted by.</summary>
    private const int ExplosionHeightInPixels = 2;

    /// <summary>The height general debris is thrown to.</summary>
    private const int DebrisHeightInPixels = 10;

    /// <summary>The height organic debris and the burning overlay are drawn at.</summary>
    private const int OrganicDebrisHeightInPixels = 8;

    /// <summary>The number of small blasts a structure throws up on a worsening damage band.</summary>
    private const int DamageTransitionExplosionCount = 3;

    private readonly GameMap _map;

    /// <summary>Creates an effect factory for one map.</summary>
    /// <param name="map">The map receiving independent effects.</param>
    internal EffectFactory(GameMap map)
    {
        ArgumentNullException.ThrowIfNull(map);
        _map = map;
    }

    /// <summary>Creates one size-dependent explosion and one faction-dependent debris effect.</summary>
    /// <param name="source">The destroyed entity supplying identity and random state.</param>
    /// <param name="sizeClass">The effective visible size class from zero through four.</param>
    internal void AddCommonEffects(DamageableEntity source, int sizeClass)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (sizeClass is < 0 or > 4)
        {
            throw new ArgumentOutOfRangeException(nameof(sizeClass));
        }

        int animationIndex = SelectExplosion(source, sizeClass);
        AddEffect(
            source,
            source.Position,
            ExplosionSpriteId,
            animationIndex,
            ExplosionHeightInPixels);
        AddDebris(source, source.Position);
    }

    /// <summary>Creates one common explosion/debris pair for an aircraft crash aftermath.</summary>
    /// <param name="wreck">The persistent aircraft wreck state.</param>
    /// <param name="sizeClass">The visible size class.</param>
    internal void AddAircraftEffects(FallingAircraftWreckEntity wreck, int sizeClass)
    {
        ArgumentNullException.ThrowIfNull(wreck);
        if (sizeClass is < 0 or > 4)
        {
            throw new ArgumentOutOfRangeException(nameof(sizeClass));
        }

        int animationIndex = SelectExplosion(wreck, sizeClass);
        AddAircraftEffect(wreck, ExplosionSpriteId, animationIndex, ExplosionHeightInPixels);
        AddAircraftDebris(wreck);
    }

    /// <summary>Creates the main pair of the large stationary-building destruction.</summary>
    /// <param name="source">The destroyed building.</param>
    internal void AddLargeBuildingMainEffects(DamageableEntity source)
    {
        AddEffect(
            source,
            source.Position,
            ExplosionSpriteId,
            LargeBuildingExplosionAnimationIndex,
            ExplosionHeightInPixels,
            LargeBuildingSoundId);
        AddEffect(
            source,
            source.Position,
            DebrisSpriteId,
            LargeBuildingDebrisAnimationIndex,
            DebrisHeightInPixels);
    }

    /// <summary>Creates one randomly positioned large-building sub-explosion and debris pair.</summary>
    /// <param name="source">The destroyed structure.</param>
    /// <param name="position">The already selected position within its footprint.</param>
    internal void AddBuildingSubExplosion(DamageableEntity source, FixedVector2 position)
    {
        int animationIndex = source.NextRandomBelow(2) == 0 ? 4 : 6;
        AddEffect(
            source,
            position,
            ExplosionSpriteId,
            animationIndex,
            ExplosionHeightInPixels,
            BuildingSubExplosionSoundId);
        AddGeneralDebris(source, position);
    }

    /// <summary>Seeds the deterministic stream of an entity that has never drawn from it.</summary>
    /// <param name="entity">The entity that is about to draw random numbers.</param>
    /// <remarks>
    /// An entity added before its map knew the match seed carries no stream. Effects are usually
    /// the first thing to draw from it, so the seed is derived here rather than letting the draw
    /// fail on an entity that is otherwise perfectly usable.
    /// </remarks>
    internal void EnsureRandomStream(GameEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        if (entity.RandomState == 0)
        {
            entity.RestoreRandomState(DeterministicRandom.CreateSeed(_map.RandomSeed, entity.Id));
        }
    }

    /// <summary>Creates the small blasts a structure throws up when its damage band worsens.</summary>
    /// <param name="structure">The structure that just dropped into a worse damage band.</param>
    internal void AddDamageTransitionExplosions(StructureEntity structure)
    {
        ArgumentNullException.ThrowIfNull(structure);
        EnsureRandomStream(structure);
        int magnitude = GetTransitionScatterInPixels(structure);
        for (int index = 0; index < DamageTransitionExplosionCount; index++)
        {
            var position = new FixedVector2(
                structure.Position.X + Fixed64.FromInt32(structure.NextRandomSigned(magnitude)),
                structure.Position.Y + Fixed64.FromInt32(structure.NextRandomSigned(magnitude)));
            AddEffect(
                structure,
                position,
                ExplosionSpriteId,
                structure.NextRandomBelow(2) == 0 ? 4 : 6,
                DebrisHeightInPixels,
                BuildingSubExplosionSoundId);
        }
    }

    /// <summary>Gets how far the blasts of a worsening damage band scatter.</summary>
    /// <param name="structure">The structure throwing up the blasts.</param>
    /// <returns>The largest distance from the structure anchor in pixels.</returns>
    private static int GetTransitionScatterInPixels(StructureEntity structure) =>
        CombatDefinitionCatalog.TryGet(structure.DefinitionId, out CombatDefinition? definition)
            ? definition.SizeClass switch
            {
                2 => 4,
                3 => 32,
                _ => 8,
            }
            : 8;

    /// <summary>Draws a random point from the tiles one structure covers.</summary>
    /// <param name="structure">The structure supplying the footprint and the random stream.</param>
    /// <returns>A world position inside the structure's footprint.</returns>
    internal static FixedVector2 NextFootprintPosition(StructureEntity structure)
    {
        ArgumentNullException.ThrowIfNull(structure);
        BuildingFootprint footprint = BuildingDefinitionCatalog.Get(structure.DefinitionId).Footprint;
        int offsetX = (footprint.XOffsetInTiles * CombatDefinition.PixelsPerTile) +
            structure.NextRandomBelow(footprint.WidthInTiles * CombatDefinition.PixelsPerTile);
        int offsetY = (footprint.YOffsetInTiles * CombatDefinition.PixelsPerTile) +
            structure.NextRandomBelow(footprint.HeightInTiles * CombatDefinition.PixelsPerTile);
        return new FixedVector2(
            structure.Position.X + Fixed64.FromInt32(offsetX),
            structure.Position.Y + Fixed64.FromInt32(offsetY));
    }

    /// <summary>Creates the burning overlay used before an infantry unit's alternative death.</summary>
    /// <param name="source">The burning infantry unit.</param>
    internal void AddBurningOverlay(DamageableEntity source) => AddEffect(
        source,
        source.Position,
        DebrisSpriteId,
        BurningOverlayAnimationIndex,
        OrganicDebrisHeightInPixels);

    /// <summary>Selects the explosion animation for an effective size class.</summary>
    private static int SelectExplosion(
        GameEntity source,
        int sizeClass) => sizeClass switch
        {
            0 => 6,
            1 => source.NextRandomBelow(2) == 0 ? 4 : 5,
            2 => source.NextRandomBelow(2) == 0 ? 2 : 3,
            3 or 4 => 1,
            _ => throw new ArgumentOutOfRangeException(nameof(sizeClass)),
        };

    /// <summary>Selects organic or general debris from the source definition's faction.</summary>
    private void AddDebris(DamageableEntity source, FixedVector2 position)
    {
        int definitionId = source switch
        {
            MobileEntity mobile => mobile.DefinitionId,
            StructureEntity structure => structure.DefinitionId,
            _ => -1,
        };
        bool organic = definitionId >= 0 &&
            ProductionDefinitionCatalog.TryGet(definitionId, out ProductionDefinition? definition) &&
            definition.Faction == GameSpriteFaction.Ashborn;
        if (organic)
        {
            int variant = source.NextRandomBelow(OrganicDebrisAnimationCount);
            AddEffect(
                source,
                position,
                DebrisSpriteId,
                OrganicDebrisFirstAnimationIndex + variant,
                OrganicDebrisHeightInPixels);
            return;
        }

        AddGeneralDebris(source, position);
    }

    /// <summary>Selects organic or general debris for one aircraft wreck.</summary>
    private void AddAircraftDebris(FallingAircraftWreckEntity wreck)
    {
        bool organic = ProductionDefinitionCatalog.TryGet(
                wreck.DefinitionId,
                out ProductionDefinition? definition) &&
            definition.Faction == GameSpriteFaction.Ashborn;
        if (organic)
        {
            int variant = wreck.NextRandomBelow(OrganicDebrisAnimationCount);
            AddAircraftEffect(
                wreck,
                DebrisSpriteId,
                OrganicDebrisFirstAnimationIndex + variant,
                OrganicDebrisHeightInPixels);
            return;
        }

        if (wreck.NextRandomBelow(2) == 0)
        {
            int animationIndex = wreck.NextRandomBelow(LightDebrisAnimationCount);
            AddAircraftEffect(wreck, DebrisSpriteId, animationIndex, DebrisHeightInPixels);
            return;
        }

        AddAircraftEffect(
            wreck,
            DebrisSpriteId,
            HeavyDebrisFirstAnimationIndex + wreck.NextRandomBelow(HeavyDebrisAnimationCount),
            DebrisHeightInPixels);
    }

    /// <summary>Selects one entry from the two weighted general debris groups.</summary>
    private void AddGeneralDebris(DamageableEntity source, FixedVector2 position)
    {
        if (source.NextRandomBelow(2) == 0)
        {
            int animationIndex = source.NextRandomBelow(LightDebrisAnimationCount);
            AddEffect(source, position, DebrisSpriteId, animationIndex, DebrisHeightInPixels);
            return;
        }

        int heavyAnimationIndex =
            HeavyDebrisFirstAnimationIndex + source.NextRandomBelow(HeavyDebrisAnimationCount);
        AddEffect(source, position, DebrisSpriteId, heavyAnimationIndex, DebrisHeightInPixels);
    }

    /// <summary>Adds one fully detached effect with a deterministic child identifier.</summary>
    private void AddEffect(
        DamageableEntity source,
        FixedVector2 position,
        int spriteId,
        int animationIndex,
        int heightInPixels,
        int soundId = -1)
    {
        (int frameCount, uint timingValue) =
            EffectAnimationTable.Get(spriteId, animationIndex);
        var effect = new VisualEffectEntity(
            position,
            source.OwnerId,
            spriteId,
            animationIndex,
            frameCount,
            timingValue)
        {
            HeightInPixels = heightInPixels,
            SoundId = soundId,
        };
        effect.RestorePersistentState(DeterministicEntityId.Derive(
            source.Id,
            source.NextEffectSequence(),
            DeterministicEntityId.EffectSalt));
        _map.AddEntity(effect);
    }

    /// <summary>Adds one effect whose deterministic sequence is owned by an aircraft wreck.</summary>
    private void AddAircraftEffect(
        FallingAircraftWreckEntity wreck,
        int spriteId,
        int animationIndex,
        int heightInPixels)
    {
        (int frameCount, uint timingValue) =
            EffectAnimationTable.Get(spriteId, animationIndex);
        var effect = new VisualEffectEntity(
            wreck.Position,
            wreck.OwnerId,
            spriteId,
            animationIndex,
            frameCount,
            timingValue)
        {
            HeightInPixels = heightInPixels,
        };
        effect.RestorePersistentState(DeterministicEntityId.Derive(
            wreck.SourceEntityId,
            wreck.NextExplosionSequence(),
            DeterministicEntityId.EffectSalt));
        _map.AddEntity(effect);
    }
}
