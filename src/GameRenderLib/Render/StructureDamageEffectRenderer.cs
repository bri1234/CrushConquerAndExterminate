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
using Microsoft.Xna.Framework;

namespace GameCoreLib.Render;

/// <summary>Resolves the smoke and fire a damaged structure carries.</summary>
internal sealed class StructureDamageEffectRenderer
{
    /// <summary>The first of the six smoke animations of the effect sprite.</summary>
    private const int SmokeFirstAnimationIndex = 9;

    /// <summary>The first of the six fire animations of the effect sprite.</summary>
    private const int FireFirstAnimationIndex = 15;

    /// <summary>The number of animations in each of the paired groups.</summary>
    private const int AnimationCount = 6;

    /// <summary>The largest distance an effect of a multi-tile structure sits from its anchor.</summary>
    private const int OffsetInPixels = 8;

    /// <summary>The first size class whose structures carry their effects off their anchor.</summary>
    private const int FirstOffsetSizeClass = 2;

    /// <summary>The height both the smoke and the fire are drawn above the structure.</summary>
    private const int HeightInPixels = 10;

    private readonly List<EntityEffectSprite> _effects = [];

    /// <summary>Resolves every smoke and fire sprite currently on a damaged structure.</summary>
    /// <param name="level">The level whose structures are damaged.</param>
    /// <param name="animationElapsedTime">The monotonic presentation time, or null when paused.</param>
    /// <returns>The effects to draw, smoke before fire per structure. The list is reused.</returns>
    internal IReadOnlyList<EntityEffectSprite> Resolve(
        GameLevel level,
        TimeSpan? animationElapsedTime)
    {
        ArgumentNullException.ThrowIfNull(level);
        TimeSpan elapsedTime = animationElapsedTime ?? TimeSpan.Zero;
        _effects.Clear();
        foreach (StructureEntity structure in level.Map.Entities.OfType<StructureEntity>())
        {
            if (!IsShowingDamage(structure, out int sizeClass))
            {
                continue;
            }

            // Both effects are drawn from the stream even while only the smoke is shown, so
            // the smoke keeps its animation and its place when the structure turns critical.
            var random = new DeterministicRandom(
                DeterministicRandom.CreateSeed(level.Map.RandomSeed, structure.Id));
            EntityEffectSprite smoke =
                Create(structure, SmokeFirstAnimationIndex, sizeClass, ref random, elapsedTime);
            EntityEffectSprite fire =
                Create(structure, FireFirstAnimationIndex, sizeClass, ref random, elapsedTime);
            _effects.Add(smoke);
            if (structure.DamageState == StructureDamageState.Critical)
            {
                _effects.Add(fire);
            }
        }

        return _effects;
    }

    /// <summary>Decides whether one structure shows an effect, and how far it may sit off centre.</summary>
    /// <param name="structure">The structure to inspect.</param>
    /// <param name="sizeClass">Receives the structure's size class when it shows an effect.</param>
    /// <returns>Whether the structure is damaged enough to show an effect.</returns>
    private static bool IsShowingDamage(StructureEntity structure, out int sizeClass)
    {
        sizeClass = 0;
        if (structure.State != StructureState.Operational ||
            structure.DamageState == StructureDamageState.Healthy ||
            !BuildingDefinitionCatalog.TryGet(structure.DefinitionId, out BuildingDefinition? building) ||
            building.Family == BuildingFamily.Barrier ||
            !CombatDefinitionCatalog.TryGet(structure.DefinitionId, out CombatDefinition? definition) ||
            definition.IsShootThrough)
        {
            return false;
        }

        sizeClass = definition.SizeClass;
        return true;
    }

    /// <summary>Resolves one effect from a group of animations.</summary>
    /// <param name="structure">The structure carrying the effect.</param>
    /// <param name="firstAnimationIndex">The first animation of the group to draw from.</param>
    /// <param name="sizeClass">The structure's size class, which sets how far the effect sits off centre.</param>
    /// <param name="random">The stream supplying animation, place, and animation phase.</param>
    /// <param name="elapsedTime">The monotonic presentation time.</param>
    /// <returns>The resolved effect.</returns>
    private static EntityEffectSprite Create(
        StructureEntity structure,
        int firstAnimationIndex,
        int sizeClass,
        ref DeterministicRandom random,
        TimeSpan elapsedTime)
    {
        int animationIndex = firstAnimationIndex + random.NextBelow(AnimationCount);
        int magnitude = sizeClass >= FirstOffsetSizeClass ? OffsetInPixels : 0;
        int offsetX = random.NextSigned(magnitude);
        int offsetY = random.NextSigned(magnitude);
        return EntityEffectSprite.CreateLooping(
            structure,
            EffectFactory.DebrisSpriteId,
            animationIndex,
            structure.Position.ToVector2() + new Vector2(offsetX, offsetY),
            HeightInPixels,
            ref random,
            elapsedTime);
    }
}
