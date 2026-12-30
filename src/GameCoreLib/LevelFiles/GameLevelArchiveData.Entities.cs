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
using GameCoreLib.LevelFiles.Documents;
using static GameCoreLib.LevelFiles.CommonEntityArchiveCodec;

namespace GameCoreLib.LevelFiles;

/// <summary>Coordinates entity conversion without owning family-specific archive rules.</summary>
internal static partial class GameLevelArchiveData
{
    /// <summary>Validates and writes one entity through its family codec.</summary>
    internal static EntityDocument CreateEntityDocument(GameEntity entity, bool includeOilState = true)
    {
        ValidateEntityState(entity);
        return entity switch
        {
            Building value => StructureEntityArchiveCodec.CreateBuildingDocument(value, includeOilState),
            Tower value => StructureEntityArchiveCodec.CreateTowerDocument(value),
            Fence value => StructureEntityArchiveCodec.CreateFenceDocument(value),
            Vehicle value => MobileEntityArchiveCodec.CreateVehicleDocument(value),
            Infantry value => MobileEntityArchiveCodec.CreateInfantryDocument(value),
            Aircraft value => MobileEntityArchiveCodec.CreateAircraftDocument(value),
            OilPatch value => PassiveEntityArchiveCodec.CreateOilPatchDocument(value, includeOilState),
            TechBunker value => PassiveEntityArchiveCodec.CreateTechBunkerDocument(value),
            GroundDecalEntity value => PassiveEntityArchiveCodec.CreateGroundDecalDocument(value),
            VisualEffectEntity value => EffectEntityArchiveCodec.CreateVisualEffectDocument(value),
            Projectile value => EffectEntityArchiveCodec.CreateProjectileDocument(value),
            BeamEffectEntity value => EffectEntityArchiveCodec.CreateBeamEffectDocument(value),
            WaveEffectEntity value => EffectEntityArchiveCodec.CreateWaveEffectDocument(value),
            FallingAircraftWreckEntity value => EffectEntityArchiveCodec.CreateFallingAircraftWreckDocument(value),
            _ => throw new NotSupportedException(
                $"Entities of type '{entity.GetType().FullName}' are not supported by the CCE format."),
        };
    }

    /// <summary>Restores common and family-specific state, then validates the complete entity.</summary>
    internal static GameEntity CreateEntity(EntityDocument document, bool restoreOilState = true)
    {
        if (document.Bomber is not null && document.Type != EntityDocument.AircraftType)
        {
            throw new InvalidDataException("Only aircraft can have a bomber sortie.");
        }

        FixedVector2 position = GetVector(document.Position, "position");
        var visual = GetVisualState(document);
        try
        {
            GameEntity entity = document.Type switch
            {
                EntityDocument.BuildingType =>
                    StructureEntityArchiveCodec.CreateBuilding(document, position, visual.SpriteId, restoreOilState),
                EntityDocument.TowerType =>
                    StructureEntityArchiveCodec.CreateTower(document, position, visual.SpriteId),
                EntityDocument.FenceType =>
                    StructureEntityArchiveCodec.CreateFence(document, position, visual.SpriteId),
                EntityDocument.VehicleType =>
                    MobileEntityArchiveCodec.CreateVehicle(document, position, visual.SpriteId),
                EntityDocument.InfantryType =>
                    MobileEntityArchiveCodec.CreateInfantry(document, position, visual.SpriteId),
                EntityDocument.AircraftType =>
                    MobileEntityArchiveCodec.CreateAircraft(document, position, visual.SpriteId),
                EntityDocument.OilPatchType =>
                    PassiveEntityArchiveCodec.CreateOilPatch(document, position, visual.SpriteId, restoreOilState),
                EntityDocument.TechBunkerType =>
                    PassiveEntityArchiveCodec.CreateTechBunker(document, position, visual.SpriteId),
                EntityDocument.GroundDecalType =>
                    PassiveEntityArchiveCodec.CreateGroundDecal(document, position, visual.SpriteId, visual.AnimationIndex),
                EntityDocument.VisualEffectType =>
                    EffectEntityArchiveCodec.CreateVisualEffect(document, position, visual.SpriteId, visual.AnimationIndex),
                EntityDocument.ProjectileType =>
                    EffectEntityArchiveCodec.CreateProjectile(document, position, visual.SpriteId),
                EntityDocument.BeamEffectType =>
                    EffectEntityArchiveCodec.CreateBeamEffect(document, position),
                EntityDocument.WaveEffectType =>
                    EffectEntityArchiveCodec.CreateWaveEffect(document, position),
                EntityDocument.FallingAircraftWreckType =>
                    EffectEntityArchiveCodec.CreateFallingAircraftWreck(document, position, visual.SpriteId),
                _ => throw new InvalidDataException($"Unknown entity type '{document.Type}'."),
            };
            RestoreCommonState(entity, document);
            switch (entity)
            {
                case Building value:
                    StructureEntityArchiveCodec.RestoreState(value, document);
                    break;
                case VisualEffectEntity value:
                    EffectEntityArchiveCodec.RestoreState(value, document);
                    break;
                case BeamEffectEntity value:
                    EffectEntityArchiveCodec.RestoreState(value, document);
                    break;
                case WaveEffectEntity value:
                    EffectEntityArchiveCodec.RestoreState(value, document);
                    break;
                case Projectile value:
                    EffectEntityArchiveCodec.RestoreState(value, document);
                    break;
            }
            ValidateEntityState(entity);
            return entity;
        }
        catch (ArgumentException exception)
        {
            throw new InvalidDataException("The persisted entity state is invalid.", exception);
        }
    }

    /// <summary>Coordinates common, structure, mobile, and special-state validation.</summary>
    private static void ValidateEntityState(GameEntity entity)
    {
        ValidateCommonState(entity);
        ValidateDamageState(entity);
        switch (entity)
        {
            case StructureEntity structure:
                StructureEntityArchiveCodec.ValidateState(structure);
                break;
            case MobileEntity mobile:
                MobileEntityArchiveCodec.ValidateState(mobile);
                break;
            case OilPatch oil:
                PassiveEntityArchiveCodec.ValidateOilPatchState(oil);
                break;
            case VisualEffectEntity value:
                EffectEntityArchiveCodec.ValidateState(value);
                break;
            case BeamEffectEntity value:
                EffectEntityArchiveCodec.ValidateState(value);
                break;
            case WaveEffectEntity value:
                EffectEntityArchiveCodec.ValidateState(value);
                break;
            case FallingAircraftWreckEntity value:
                EffectEntityArchiveCodec.ValidateState(value);
                break;
            case Projectile value:
                EffectEntityArchiveCodec.ValidateState(value);
                break;
        }
    }
}
