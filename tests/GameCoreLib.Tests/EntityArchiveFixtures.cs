/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.Numerics;
using GameCoreLib.Production;

namespace GameCoreLib.Tests;

/// <summary>Creates deterministic archive examples covering every entity family.</summary>
internal static class EntityArchiveFixtures
{
    /// <summary>Creates one supported entity with reproducible identity and non-default state.</summary>
    internal static GameEntity Create(string kind)
    {
        FixedVector2 position = FixedVector2.FromPixels(160, 192);
        Guid sourceId = new("00000000-0000-0000-0000-000000000002");
        GameEntity entity = kind switch
        {
            "building" => new Building(position, 500, 1, 75, 183),
            "extractor" => new Building(position, 500, 1, 87, 186),
            "tower" => new Tower(position, 300, 1, 103, 217, TowerKind.GuardGun),
            "fence" => new Fence(position, 500, 1, 115, 249, FenceKind.Barricade),
            "infantry" => new Infantry(position, 100, 1, 6, UnitDefinitionCatalog.Get(6).SpriteId),
            "vehicle" => new Vehicle(position, 200, 1, 46, UnitDefinitionCatalog.Get(46).SpriteId),
            "tanker" => new Vehicle(position, 200, 1, 48, UnitDefinitionCatalog.Get(48).SpriteId),
            "aircraft" => new Aircraft(position, 200, 1, 60, UnitDefinitionCatalog.Get(60).SpriteId),
            "oil" => new OilPatch(position, 0, 16),
            "bunker" => new TechBunker(position, 0, 18),
            "decal" => new GroundDecalEntity(position, 0, 0, 1),
            "visual" => new VisualEffectEntity(position, 1, 0, 1, 8),
            "projectile" => new Projectile(position, 1, 0, WeaponCatalog.AircraftCrashWeaponId,
                sourceId, Guid.Empty, FixedVector2.FromPixels(320, 256),
                Enumerable.Repeat(17, WeaponDefinition.DamageClassCount).ToArray()),
            "beam" => new BeamEffectEntity(position, 1, [position, FixedVector2.FromPixels(224, 256)], 1, 20),
            "wave" => new WaveEffectEntity(position, 1, 128, 20),
            "wreck" => new FallingAircraftWreckEntity(position, 1, 0, sourceId, 60, 64, 48,
                horizontalVelocity: FixedVector2.FromPixels(1, 2)),
            _ => throw new ArgumentException("Unknown fixture kind.", nameof(kind)),
        };
        entity.RestorePersistentState(new Guid("00000000-0000-0000-0000-000000000001"));
        entity.RestoreRandomState(12345);
        if (entity is DamageableEntity damageable)
        {
            damageable.RestoreDamageState(damageable.MaximumHitPoints - 10);
            entity.SecondarySprite = new SecondarySpriteState(3) { Direction = 2, Angle = 32 };
        }
        if (entity is MobileEntity mobile)
        {
            mobile.RestoreMovementState(FixedVector2.FromPixels(256, 256), FixedVector2.Zero,
                [FixedVector2.FromPixels(192, 224), FixedVector2.FromPixels(256, 256)], 2);
            mobile.BodyAngle = 64;
        }
        switch (entity)
        {
            case Building building when building.IsOilExtractor:
                building.RestoreOilState(350, false);
                break;
            case Building building:
                building.SetRallyPoint(FixedVector2.FromPixels(224, 224));
                break;
            case Vehicle { IsTanker: true } tanker:
                tanker.RestoreTankContent(275);
                tanker.ParkTanker();
                break;
            case Vehicle vehicle:
                vehicle.BeginYielding(sourceId);
                break;
            case Aircraft aircraft:
                aircraft.RestoreFlightState(AircraftFlightState.Landing, Fixed64.FromInt32(48), 3);
                break;
            case OilPatch oil:
                oil.RestoreOilState(350, false);
                break;
            case VisualEffectEntity visual:
                visual.RestoreElapsedTicks(2);
                visual.SoundId = 7;
                visual.HeightInPixels = 4;
                break;
            case BeamEffectEntity beam:
                beam.RestoreElapsedTicks(3);
                break;
            case WaveEffectEntity wave:
                wave.RestoreElapsedTicks(4);
                break;
        }
        return entity;
    }
}
