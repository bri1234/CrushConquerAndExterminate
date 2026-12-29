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
using GameCoreLib.LevelFiles.Documents;
using GameCoreLib.SpriteFiles;
using static GameCoreLib.LevelFiles.CommonEntityArchiveCodec;

namespace GameCoreLib.LevelFiles;

/// <summary>Reads, writes, and validates transient visual, projectile, beam, wave, and wreck state.</summary>
internal static class EffectEntityArchiveCodec
{
    /// <summary>Validates the persisted  state.</summary>
    internal static void ValidateState(VisualEffectEntity effect)
    {
        if (effect.FrameCount <= 0 ||
             effect.ElapsedTicks < 0 ||
             effect.ElapsedTicks > effect.DurationTicks ||
             effect.FrameIndex >= effect.FrameCount ||
             effect.FrameIndex < 0 ||
             effect.SoundId < -1 ||
             effect.HeightInPixels < 0 ||
             effect.SecondarySprite is not null)
        {
            throw new InvalidDataException("The visual effect state is invalid.");
        }
    }

    /// <summary>Validates the persisted  state.</summary>
    internal static void ValidateState(BeamEffectEntity beam)
    {
        if (beam.Nodes.Count == 0 ||
             (uint)beam.Style >= WeaponDefinition.BeamStyleCount ||
             beam.DurationTicks <= 0 ||
             (uint)beam.ElapsedTicks > (uint)beam.DurationTicks ||
             beam.SecondarySprite is not null)
        {
            throw new InvalidDataException("The beam effect state is invalid.");
        }
    }

    /// <summary>Validates the persisted  state.</summary>
    internal static void ValidateState(WaveEffectEntity wave)
    {
        if (wave.MaximumRadiusInPixels <= 0 ||
             wave.DurationTicks <= 0 ||
             (uint)wave.ElapsedTicks > (uint)wave.DurationTicks ||
             wave.SecondarySprite is not null)
        {
            throw new InvalidDataException("The wave effect state is invalid.");
        }
    }

    /// <summary>Validates the persisted  state.</summary>
    internal static void ValidateState(FallingAircraftWreckEntity wreck)
    {
        if (wreck.SourceEntityId == Guid.Empty ||
             wreck.DefinitionId < 0 ||
             wreck.HeightInPixels < 0 ||
             wreck.FallSpeedInPixelsPerTick <= 0 ||
             wreck.AftermathTicksRemaining is < -1 or > 20 ||
             (wreck.IsInAftermath && !wreck.HasLanded) ||
             wreck.SecondarySprite is not null)
        {
            throw new InvalidDataException("The falling aircraft wreck state is invalid.");
        }
    }

    /// <summary>Validates the persisted  state.</summary>
    internal static void ValidateState(Projectile projectile)
    {
        if (!WeaponCatalog.TryGet(projectile.WeaponId, out WeaponDefinition? projectileWeapon) ||
             projectile.ShooterId == Guid.Empty ||
             projectile.ElapsedTicks < 0 ||
             projectile.TotalFlightTicks < 0 ||
             (projectileWeapon.Kind != ProjectileKind.Homing &&
              projectile.ElapsedTicks > projectile.TotalFlightTicks) ||
             projectile.SecondarySprite is not null)
        {
            throw new InvalidDataException("The projectile state is invalid.");
        }
    }

    /// <summary>
    /// Ensures that a visual effect contains only its required transient timing state.
    /// </summary>
    /// <param name="document">The visual-effect document to validate.</param>
    private static void RequireVisualEffectState(EntityDocument document)
    {
        if (document.MaximumHitPoints is not null ||
            document.HitPoints is not null ||
            document.DefinitionId is not null ||
            document.State is not null ||
            document.ConstructionProgressRaw is not null ||
            document.StateElapsedTicks is not null ||
            document.RecyclingRefund is not null ||
            document.IsActive is not null ||
            document.IsProductionManaged is not null ||
            document.UpgradeLevel is not null ||
            document.RallyPoint is not null ||
            document.TowerKind is not null ||
            document.OrderedTargetEntityId is not null ||
            document.FenceKind is not null ||
            document.ArcToRight is not null ||
            document.ArcDown is not null ||
            document.TargetEntityId is not null ||
            document.PendingActionKind is not null ||
            document.RepairEntryOrigin is not null ||
            document.AttackGroundPosition is not null ||
            document.RepairOperations is not null ||
            document.Destination is not null ||
            document.Velocity is not null ||
            document.NavigationPath is not null ||
            document.RouteWaypoints is not null ||
            document.RoutePathId is not null ||
            document.BlockedMovementTicks is not null ||
            document.YieldingToEntityId is not null ||
            document.LeavingProducerTicks is not null ||
            document.RallyPointDestination is not null ||
            document.BodyAngle is not null ||
            document.HeightRaw is not null ||
            document.FlightState is not null ||
            document.FlightStateElapsedTicks is not null ||
            document.ArmorUpgradeLevel is not null ||
            document.PrototypeConfigurationWord is not null ||
            document.TankContent is not null ||
            document.TankerControlMode is not null ||
            document.TankerState is not null ||
            document.TankerTargetEntityId is not null ||
            document.PendingTankerTargetEntityId is not null ||
            document.PendingTankerDestination is not null ||
            document.TankerOilConversionFactor is not null ||
            document.TankerConversionRemainder is not null ||
            document.TankerLoadingDelaySteps is not null ||
            document.TankerUnloadResources is not null ||
            document.AutomaticOilExtractorId is not null ||
            document.AutomaticPowerStationId is not null ||
            document.TankerQueueTicket is not null ||
            document.RepairBay is not null ||
            document.IdleBehavior is not null ||
            document.OilContent is not null ||
            document.IsOilUnlimited is not null ||
            document.IsBurning is not null ||
            document.BurnCooldownTicks is not null ||
            document.EffectFrameCount is not int frameCount ||
            frameCount <= 0 ||
            document.EffectTimingValue is not uint timingValue ||
            timingValue == 0 ||
            document.EffectElapsedTicks is not int elapsedTicks ||
            elapsedTicks < 0 ||
            elapsedTicks > VisualEffectEntity.ToDurationTicks(frameCount, timingValue) ||
            document.FrameIndex != GameSpriteAnimationTiming.GetFrameIndex(
              elapsedTicks,
              frameCount,
              timingValue,
              GameRules.TicksPerSecond) ||
            document.EffectSoundId is not int effectSoundId || effectSoundId < -1 ||
            document.EffectHeightInPixels is not int effectHeight || effectHeight < 0 ||
            document.SecondarySprite is not null)
        {
            throw new InvalidDataException("A visual effect must contain valid transient timing state.");
        }
    }

    /// <summary>
    /// Reconstructs and validates one persisted projectile.
    /// </summary>
    /// <param name="document">The projectile document.</param>
    /// <param name="position">The validated launch-independent current position.</param>
    /// <param name="spriteId">The validated projectile sprite identifier.</param>
    /// <returns>The restored projectile.</returns>
    internal static Projectile CreateProjectile(
        EntityDocument document,
        FixedVector2 position,
        int spriteId)
    {
        if (document.WeaponId is not int weaponId ||
            !WeaponCatalog.TryGet(weaponId, out _) ||
            document.ShooterId is not Guid shooterId ||
            shooterId == Guid.Empty ||
            document.TargetPosition is not VectorDocument targetPosition ||
            document.ProjectileLaunchPosition is not VectorDocument ||
            document.ProjectileDamage is not int[] damage ||
            document.ProjectileElapsedTicks is not int elapsedTicks ||
            elapsedTicks < 0)
        {
            throw new InvalidDataException("A projectile must contain valid flight state.");
        }

        return new Projectile(
            position,
            document.OwnerId,
            spriteId,
            weaponId,
            shooterId,
            document.TargetEntityId ?? Guid.Empty,
            GetVector(targetPosition, "projectile target position"),
            damage);
    }

    /// <summary>
    /// Reconstructs and validates one persisted beam bolt.
    /// </summary>
    /// <param name="document">The beam document.</param>
    /// <param name="position">The validated bolt origin.</param>
    /// <returns>The restored bolt.</returns>
    internal static BeamEffectEntity CreateBeamEffect(EntityDocument document, FixedVector2 position)
    {
        if (document.BeamNodes is not VectorDocument[] nodes ||
            nodes.Length == 0 ||
            document.BeamStyle is not int style ||
            (uint)style >= WeaponDefinition.BeamStyleCount ||
            document.BeamDurationTicks is not int durationTicks ||
            durationTicks <= 0 ||
            document.BeamElapsedTicks is not int elapsedTicks ||
            (uint)elapsedTicks > (uint)durationTicks)
        {
            throw new InvalidDataException("A beam effect must contain valid polyline state.");
        }

        return new BeamEffectEntity(
            position,
            document.OwnerId,
            nodes.Select(node => GetVector(node, "beam node")).ToArray(),
            style,
            durationTicks);
    }

    /// <summary>Reconstructs and validates one visual effect document.</summary>
    internal static VisualEffectEntity CreateVisualEffect(EntityDocument document, FixedVector2 position, int spriteId, int animationIndex)
    {
        RequireVisualEffectState(document);
        return new VisualEffectEntity(
            position,
            document.OwnerId,
            spriteId,
            animationIndex,
            document.EffectFrameCount!.Value,
            document.EffectTimingValue!.Value);
    }

    /// <summary>Reconstructs and validates one wave effect document.</summary>
    internal static WaveEffectEntity CreateWaveEffect(EntityDocument document, FixedVector2 position)
    {
        if (document.WaveMaximumRadiusInPixels is not int radius || radius <= 0 ||
            document.WaveDurationTicks is not int waveDuration || waveDuration <= 0 ||
            document.WaveElapsedTicks is not int waveElapsed ||
            (uint)waveElapsed > (uint)waveDuration)
        {
            throw new InvalidDataException("A wave effect must contain valid timing state.");
        }

        return new WaveEffectEntity(
            position,
            document.OwnerId,
            radius,
            waveDuration);
    }

    /// <summary>Reconstructs and validates one falling aircraft wreck document.</summary>
    internal static FallingAircraftWreckEntity CreateFallingAircraftWreck(EntityDocument document, FixedVector2 position, int spriteId)
    {
        if (document.WreckSourceEntityId is not Guid wreckSourceId ||
            wreckSourceId == Guid.Empty ||
            document.WreckHeightInPixels is not int wreckHeight || wreckHeight < 0 ||
            document.WreckFallSpeedInPixelsPerTick is not int wreckFallSpeed ||
            wreckFallSpeed <= 0 ||
            document.WreckHorizontalVelocity is null ||
            document.DefinitionId is not int wreckDefinitionId || wreckDefinitionId < 0 ||
            document.BodyAngle is not int wreckBodyAngle || (uint)wreckBodyAngle > byte.MaxValue ||
            document.WreckAppliesCrashDamage is not bool wreckAppliesCrashDamage ||
            document.WreckIsOrionX is not bool wreckIsOrionX ||
            document.WreckAftermathTicksRemaining is not int wreckAftermathTicks ||
            wreckAftermathTicks is < -1 or > 20 ||
            document.WreckExplosionSequence is not uint wreckExplosionSequence)
        {
            throw new InvalidDataException("A falling wreck must contain valid flight state.");
        }

        var wreck = new FallingAircraftWreckEntity(
            position,
            document.OwnerId,
            spriteId,
            wreckSourceId,
            wreckDefinitionId,
            (byte)wreckBodyAngle,
            wreckHeight,
            wreckAppliesCrashDamage,
            wreckIsOrionX,
            wreckFallSpeed,
            GetVector(document.WreckHorizontalVelocity, "wreck horizontal velocity"));
        wreck.RestoreCrashState(
            wreckAftermathTicks,
            wreckExplosionSequence);
        return wreck;
    }

    /// <summary>Restores the remaining visual effect state after common state.</summary>
    internal static void RestoreState(VisualEffectEntity entity, EntityDocument document)
    {
        entity.RestoreElapsedTicks(document.EffectElapsedTicks!.Value);
        entity.SourceWeaponId = document.EffectSourceWeaponId ?? -1;
        entity.SoundId = document.EffectSoundId ?? -1;
        entity.HeightInPixels = document.EffectHeightInPixels ?? 0;
    }

    /// <summary>Restores the remaining beam effect state after common state.</summary>
    internal static void RestoreState(BeamEffectEntity entity, EntityDocument document)
    {
        entity.RestoreElapsedTicks(document.BeamElapsedTicks!.Value);
    }

    /// <summary>Restores the remaining wave effect state after common state.</summary>
    internal static void RestoreState(WaveEffectEntity entity, EntityDocument document)
    {
        entity.RestoreElapsedTicks(document.WaveElapsedTicks!.Value);
    }

    /// <summary>Restores the remaining projectile state after common state.</summary>
    internal static void RestoreState(Projectile entity, EntityDocument document)
    {
        entity.RestoreFlightState(
            document.ProjectileElapsedTicks!.Value,
            document.ProjectileTotalFlightTicks ?? 0,
            document.ProjectileApexHeightInPixels ?? 0,
            document.ProjectileLaunchHeightInPixels ?? 0,
            document.ProjectileImpactHeightInPixels ?? 0,
            GetVector(
              document.ProjectileLaunchPosition!,
              "projectile launch position"));
    }

    /// <summary>Writes one visual effect using the existing entity document fields.</summary>
    internal static EntityDocument CreateVisualEffectDocument(VisualEffectEntity entity)
    {
        var document = CreateCommonDocument(entity, EntityDocument.VisualEffectType);
        document.EffectFrameCount = entity.FrameCount;
        document.EffectTimingValue = entity.TimingValue;
        document.EffectElapsedTicks = entity.ElapsedTicks;
        document.EffectSourceWeaponId = entity.SourceWeaponId;
        document.EffectSoundId = entity.SoundId;
        document.EffectHeightInPixels = entity.HeightInPixels;
        return document;
    }

    /// <summary>Writes one projectile using the existing entity document fields.</summary>
    internal static EntityDocument CreateProjectileDocument(Projectile entity)
    {
        var document = CreateCommonDocument(entity, EntityDocument.ProjectileType);
        document.WeaponId = entity.WeaponId;
        document.ShooterId = entity.ShooterId;
        document.TargetEntityId = entity.TargetEntityId;
        document.TargetPosition = VectorDocument.FromVector(entity.TargetPosition);
        document.ProjectileLaunchPosition = VectorDocument.FromVector(entity.LaunchPosition);
        document.ProjectileDamage = Enum.GetValues<DamageClass>()
            .Select(entity.GetDamage)
            .ToArray();
        document.ProjectileElapsedTicks = entity.ElapsedTicks;
        document.ProjectileTotalFlightTicks = entity.TotalFlightTicks;
        document.ProjectileApexHeightInPixels = entity.ApexHeightInPixels;
        document.ProjectileLaunchHeightInPixels = entity.LaunchHeightInPixels;
        document.ProjectileImpactHeightInPixels = entity.ImpactHeightInPixels;
        return document;
    }

    /// <summary>Writes one beam effect using the existing entity document fields.</summary>
    internal static EntityDocument CreateBeamEffectDocument(BeamEffectEntity entity)
    {
        var document = CreateCommonDocument(entity, EntityDocument.BeamEffectType);
        document.BeamNodes = entity.Nodes.Select(VectorDocument.FromVector).ToArray();
        document.BeamStyle = entity.Style;
        document.BeamDurationTicks = entity.DurationTicks;
        document.BeamElapsedTicks = entity.ElapsedTicks;
        return document;
    }

    /// <summary>Writes one wave effect using the existing entity document fields.</summary>
    internal static EntityDocument CreateWaveEffectDocument(WaveEffectEntity entity)
    {
        var document = CreateCommonDocument(entity, EntityDocument.WaveEffectType);
        document.WaveMaximumRadiusInPixels = entity.MaximumRadiusInPixels;
        document.WaveDurationTicks = entity.DurationTicks;
        document.WaveElapsedTicks = entity.ElapsedTicks;
        return document;
    }

    /// <summary>Writes one falling aircraft wreck using the existing entity document fields.</summary>
    internal static EntityDocument CreateFallingAircraftWreckDocument(FallingAircraftWreckEntity entity)
    {
        var document = CreateCommonDocument(entity, EntityDocument.FallingAircraftWreckType);
        document.WreckSourceEntityId = entity.SourceEntityId;
        document.WreckHeightInPixels = entity.HeightInPixels;
        document.WreckFallSpeedInPixelsPerTick = entity.FallSpeedInPixelsPerTick;
        document.WreckHorizontalVelocity = VectorDocument.FromVector(entity.HorizontalVelocity);
        document.DefinitionId = entity.DefinitionId;
        document.BodyAngle = entity.BodyAngle;
        document.WreckAppliesCrashDamage = entity.AppliesCrashDamage;
        document.WreckIsOrionX = entity.IsOrionX;
        document.WreckAftermathTicksRemaining = entity.AftermathTicksRemaining;
        document.WreckExplosionSequence = entity.ExplosionSequence;
        return document;
    }
}
