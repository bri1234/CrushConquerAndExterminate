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
using GameCoreLib.LevelFiles.Documents;

namespace GameCoreLib.LevelFiles;

/// <summary>Maps and validates identity, visuals, damage, and other shared archive fields.</summary>
internal static class CommonEntityArchiveCodec
{
    /// <summary>Validates the persisted common state.</summary>
    internal static void ValidateCommonState(GameEntity entity)
    {
        if (entity.SpriteId < 0 ||
            entity.AnimationIndex < 0 ||
            entity.DirectionTableIndex < -1 ||
            entity.Direction < 0 ||
            entity.FrameIndex < 0 ||
            entity.RawAnimationSelector < -1)
        {
            throw new InvalidDataException("The entity visual state is invalid.");
        }

        if (entity.SecondarySprite is SecondarySpriteState secondarySprite &&
            (secondarySprite.SpriteId < 0 ||
            secondarySprite.AnimationIndex < 0 ||
            secondarySprite.DirectionTableIndex < -1 ||
            secondarySprite.Direction < 0 ||
            secondarySprite.FrameIndex < 0))
        {
            throw new InvalidDataException("The attached secondary sprite visual state is invalid.");
        }
    }

    /// <summary>Validates the persisted damage state.</summary>
    internal static void ValidateDamageState(GameEntity entity)
    {
        if (entity is DamageableEntity damageableEntity &&
            (damageableEntity.MaximumHitPoints <= 0 ||
            damageableEntity.HitPoints < 0 ||
            damageableEntity.HitPoints > damageableEntity.MaximumHitPoints ||
            damageableEntity.AttackCooldownSteps < 0 ||
            damageableEntity.VolleyShotIndex < 0 ||
            damageableEntity.SecondaryAttackCooldownSteps < 0 ||
            damageableEntity.SecondaryVolleyShotIndex < 0 ||
            damageableEntity.MuzzleGroupIndex < 0 ||
            damageableEntity.SecondaryMuzzleGroupIndex < 0 ||
            damageableEntity.FiringSteps < 0 ||
            (uint)damageableEntity.CombatStepRemainder >= GameRules.TicksPerSecond ||
            !Enum.IsDefined(damageableEntity.DestructionPhase) ||
            !Enum.IsDefined(damageableEntity.DeathCause) ||
            damageableEntity.DestructionElapsedTicks < 0 ||
            damageableEntity.DestructionStep < 0 ||
            damageableEntity.DestructionSoundId < -1 ||
            (damageableEntity.DestructionPhase != DestructionPhase.None &&
             !damageableEntity.IsDestroyed) ||
            damageableEntity.DestructionEventTicks.Count is not 0 and not 8 ||
            damageableEntity.DestructionEventTicks.Any(tick => tick is < 0 or > 31)))
        {
            throw new InvalidDataException("The entity hit-point values are invalid.");
        }
    }

    /// <summary>Writes identity, visual, combat, and destruction values shared by entity families.</summary>
    internal static EntityDocument CreateCommonDocument(GameEntity entity, string type)
    {
        var document = new EntityDocument
        {
            Type = type,
            Id = entity.Id,
            RandomState = entity.RandomState,
            Position = VectorDocument.FromVector(entity.Position),
            OwnerId = entity.OwnerId,
            SpriteId = entity.SpriteId,
            AnimationIndex = entity.AnimationIndex,
            RawAnimationSelector = entity.RawAnimationSelector,
            DirectionTableIndex = entity.DirectionTableIndex,
            Direction = entity.Direction,
            FrameIndex = entity.FrameIndex,
            SecondarySprite = CreateSecondarySpriteDocument(entity.SecondarySprite),
        };

        if (entity is DamageableEntity damageableEntity)
        {
            document.MaximumHitPoints = damageableEntity.MaximumHitPoints;
            document.HitPoints = damageableEntity.HitPoints;
            document.AttackCooldownSteps = damageableEntity.AttackCooldownSteps;
            document.VolleyShotIndex = damageableEntity.VolleyShotIndex;
            document.SecondaryAttackCooldownSteps = damageableEntity.SecondaryAttackCooldownSteps;
            document.SecondaryVolleyShotIndex = damageableEntity.SecondaryVolleyShotIndex;
            document.MuzzleGroupIndex = damageableEntity.MuzzleGroupIndex;
            document.SecondaryMuzzleGroupIndex = damageableEntity.SecondaryMuzzleGroupIndex;
            document.FiringSteps = damageableEntity.FiringSteps;
            document.FiringStartAngle = damageableEntity.FiringStartAngle;
            document.CombatStepRemainder = damageableEntity.CombatStepRemainder;
            document.ShotSequence = damageableEntity.ShotSequence;
            document.Experience = damageableEntity.Experience;
            document.VeteranRank = damageableEntity.VeteranRank;
            document.RegenerationAccumulator = damageableEntity.RegenerationAccumulator;
            document.DestructionPhase = damageableEntity.DestructionPhase;
            document.DeathCause = damageableEntity.DeathCause;
            document.DestructionElapsedTicks = damageableEntity.DestructionElapsedTicks;
            document.DestructionStep = damageableEntity.DestructionStep;
            document.EffectSequence = damageableEntity.EffectSequence;
            document.DestructionSoundId = damageableEntity.DestructionSoundId;
            document.DestructionEventTicks = damageableEntity.DestructionEventTicks.ToArray();
        }

        return document;
    }

    /// <summary>Restores common values after the required visual fields have been validated.</summary>
    internal static void RestoreCommonState(GameEntity entity, EntityDocument document)
    {
        entity.AnimationIndex = document.AnimationIndex!.Value;
        entity.RawAnimationSelector = document.RawAnimationSelector ?? -1;
        entity.DirectionTableIndex = document.DirectionTableIndex!.Value;
        entity.Direction = document.Direction!.Value;
        entity.FrameIndex = document.FrameIndex!.Value;
        entity.SecondarySprite = CreateSecondarySpriteState(document.SecondarySprite);
        entity.RestorePersistentState(document.Id);
        entity.RestoreRandomState(document.RandomState);
        if (entity is DamageableEntity damageableEntity)
        {
            damageableEntity.RestoreDamageState(document.HitPoints!.Value);
            damageableEntity.RestoreCombatState(
              document.AttackCooldownSteps ?? 0,
              document.VolleyShotIndex ?? 0,
              document.ShotSequence ?? 0,
              document.Experience ?? 0,
              document.VeteranRank ?? 0,
              document.RegenerationAccumulator ?? 0,
              document.SecondaryAttackCooldownSteps ?? 0,
              document.SecondaryVolleyShotIndex ?? 0,
              document.MuzzleGroupIndex ?? 0,
              document.SecondaryMuzzleGroupIndex ?? 0,
              document.FiringSteps ?? 0,
              document.FiringStartAngle ?? 0,
              document.CombatStepRemainder ?? throw new InvalidDataException("Missing combat clock remainder."));
            if (document.DestructionPhase is not DestructionPhase destructionPhase ||
              document.DeathCause is not EntityDeathCause deathCause ||
              document.DestructionElapsedTicks is not int destructionElapsedTicks ||
              document.DestructionStep is not int destructionStep ||
              document.EffectSequence is not uint effectSequence ||
              document.DestructionSoundId is not int destructionSoundId ||
              document.DestructionEventTicks is not int[] destructionEventTicks)
            {
                throw new InvalidDataException(
                    "A damageable entity must contain complete destruction state.");
            }

            damageableEntity.RestoreDestructionState(
              destructionPhase,
              deathCause,
              destructionElapsedTicks,
              destructionStep,
              effectSequence,
              destructionSoundId,
              destructionEventTicks);
        }
    }

    /// <summary>
    /// Reads the required sprite, animation, direction, and frame selection of an entity.
    /// </summary>
    /// <param name="document">The entity document containing the visual state.</param>
    /// <returns>The validated visual-state values.</returns>
    internal static (
        int SpriteId,
        int AnimationIndex,
        int DirectionTableIndex,
        int Direction,
        int FrameIndex) GetVisualState(EntityDocument document)
    {
        if (document.SpriteId is not int spriteId || spriteId < 0 ||
            document.AnimationIndex is not int animationIndex || animationIndex < 0 ||
            document.DirectionTableIndex is not int directionTableIndex || directionTableIndex < -1 ||
            document.Direction is not int direction || direction < 0 ||
            document.FrameIndex is not int frameIndex || frameIndex < 0 ||
            document.RawAnimationSelector is not int rawAnimationSelector || rawAnimationSelector < -1)
        {
            throw new InvalidDataException(
              "An entity must contain valid sprite, animation, direction, and frame values.");
        }

        return (spriteId, animationIndex, directionTableIndex, direction, frameIndex);
    }

    /// <summary>
    /// Converts an optional runtime secondary sprite state into its persisted representation.
    /// </summary>
    /// <param name="state">The optional runtime secondary sprite state.</param>
    /// <returns>The persisted state, or <see langword="null"/> when no secondary sprite is attached.</returns>
    private static SecondarySpriteDocument? CreateSecondarySpriteDocument(SecondarySpriteState? state)
    {
        if (state is null)
        {
            return null;
        }

        return new SecondarySpriteDocument
        {
            SpriteId = state.SpriteId,
            AnimationIndex = state.AnimationIndex,
            DirectionTableIndex = state.DirectionTableIndex,
            Direction = state.Direction,
            Angle = state.Angle,
            FrameIndex = state.FrameIndex,
        };
    }

    /// <summary>
    /// Reconstructs and validates an optional persisted secondary sprite state.
    /// </summary>
    /// <param name="document">The optional persisted secondary sprite state.</param>
    /// <returns>The runtime state, or <see langword="null"/> when no secondary sprite is attached.</returns>
    private static SecondarySpriteState? CreateSecondarySpriteState(SecondarySpriteDocument? document)
    {
        if (document is null)
        {
            return null;
        }

        if (document.SpriteId is not int spriteId || spriteId < 0 ||
            document.AnimationIndex is not int animationIndex || animationIndex < 0 ||
            document.DirectionTableIndex is not int directionTableIndex || directionTableIndex < -1 ||
            document.Direction is not int direction || direction < 0 ||
            document.Angle is not int angle || (uint)angle > byte.MaxValue ||
            document.FrameIndex is not int frameIndex || frameIndex < 0)
        {
            throw new InvalidDataException("An attached secondary sprite must contain valid visual state.");
        }

        return new SecondarySpriteState(spriteId)
        {
            AnimationIndex = animationIndex,
            DirectionTableIndex = directionTableIndex,
            Direction = direction,
            Angle = checked((byte)angle),
            FrameIndex = frameIndex,
        };
    }

    /// <summary>
    /// Reads and validates the required hit-point state of a damageable entity.
    /// </summary>
    /// <param name="document">The document containing the hit-point values.</param>
    /// <returns>The validated maximum and current hit-point values.</returns>
    internal static (int MaximumHitPoints, int HitPoints) GetDamageState(EntityDocument document)
    {
        if (document.MaximumHitPoints is not int maximumHitPoints ||
            document.HitPoints is not int hitPoints ||
            maximumHitPoints <= 0 ||
            hitPoints < 0 ||
            hitPoints > maximumHitPoints)
        {
            throw new InvalidDataException(
              "A damageable entity must contain valid hit-point values.");
        }

        return (maximumHitPoints, hitPoints);
    }

    /// <summary>
    /// Reads a required fixed-point vector from a serialized entity document.
    /// </summary>
    /// <param name="document">The vector document, or <see langword="null"/> when absent.</param>
    /// <param name="name">The logical vector name used in validation errors.</param>
    /// <returns>The reconstructed runtime vector.</returns>
    internal static FixedVector2 GetVector(VectorDocument? document, string name)
    {
        if (document is null)
        {
            throw new InvalidDataException($"The entity {name} must contain coordinates.");
        }

        return FixedVector2.FromRaw(document.XRaw, document.YRaw);
    }
}
