/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using System.Security.Cryptography;
using System.Text.Json;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.LevelFiles;
using GameCoreLib.LevelFiles.Documents;
using GameCoreLib.Numerics;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>Protects the common and family-specific boundaries of entity persistence.</summary>
public sealed class EntityArchiveBoundaryTests
{
    /// <summary>Checks the current entity schema, including bunker opening and Orion X wreck state.</summary>
    [Fact]
    public void SerializedFieldsMatchTheExistingFormat()
    {
        var documents = new List<EntityDocument>();
        foreach (string kind in new[] { "building", "extractor", "tower", "fence", "infantry", "vehicle",
            "tanker", "aircraft", "oil", "bunker", "decal", "visual", "projectile", "beam", "wave", "wreck" })
        {
            foreach (bool includeOilState in new[] { false, true })
            {
                documents.Add(GameLevelArchiveData.CreateEntityDocument(
                    EntityArchiveFixtures.Create(kind), includeOilState));
            }
        }

        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(documents, GameLevelArchiveData.JsonOptions);
        string checksum = Convert.ToHexString(SHA256.HashData(bytes));
        Assert.True(checksum == "D5736601A8067366F64C1BBC853F4AD3212559693CEE513927ADDC70CFCF87B4",
            $"Unexpected entity schema checksum: {checksum}");
    }

    /// <summary>
    /// Checks that archive JSON ends its lines the same on every platform, because the state hash
    /// covers the snapshot bytes that embed it and peers on different systems compare that hash.
    /// </summary>
    [Fact]
    public void ArchiveJsonUsesThePlatformIndependentLineEnding()
    {
        string json = JsonSerializer.Serialize(
            GameLevelArchiveData.CreateEntityDocument(EntityArchiveFixtures.Create("building")),
            GameLevelArchiveData.JsonOptions);

        Assert.Equal("\n", GameLevelArchiveData.JsonOptions.NewLine);
        Assert.Contains('\n', json);
        Assert.DoesNotContain('\r', json);
    }

    /// <summary>Preserves every written field through JSON and runtime reconstruction.</summary>
    [Theory]
    [InlineData("building")]
    [InlineData("extractor")]
    [InlineData("tower")]
    [InlineData("fence")]
    [InlineData("infantry")]
    [InlineData("vehicle")]
    [InlineData("tanker")]
    [InlineData("aircraft")]
    [InlineData("oil")]
    [InlineData("bunker")]
    [InlineData("decal")]
    [InlineData("visual")]
    [InlineData("projectile")]
    [InlineData("beam")]
    [InlineData("wave")]
    [InlineData("wreck")]
    public void EntityFamilyRetainsItsSerializedState(string kind)
    {
        GameEntity source = EntityArchiveFixtures.Create(kind);
        string json = Serialize(GameLevelArchiveData.CreateEntityDocument(source));
        EntityDocument document = JsonSerializer.Deserialize<EntityDocument>(json, GameLevelArchiveData.JsonOptions)!;

        GameEntity restored = GameLevelArchiveData.CreateEntity(document);

        Assert.Equal(source.GetType(), restored.GetType());
        Assert.Equal(json, Serialize(GameLevelArchiveData.CreateEntityDocument(restored)));
    }

    /// <summary>Keeps a construction site that was destroyed before its production order released it.</summary>
    [Fact]
    public void DestroyedConstructionSiteRetainsItsProductionControl()
    {
        var source = (Building)EntityArchiveFixtures.Create("building");
        source.RestoreLifecycleState(StructureState.Destroying, Fixed64.FromRaw(Fixed64.OneRaw / 2),
            stateElapsedTicks: 3, isActive: false, isProductionManaged: true);
        string json = Serialize(GameLevelArchiveData.CreateEntityDocument(source));
        EntityDocument document = JsonSerializer.Deserialize<EntityDocument>(json, GameLevelArchiveData.JsonOptions)!;

        var restored = (Building)GameLevelArchiveData.CreateEntity(document);

        Assert.True(restored.IsProductionManaged);
        Assert.Equal(StructureState.Destroying, restored.State);
        Assert.Equal(json, Serialize(GameLevelArchiveData.CreateEntityDocument(restored)));
    }

    /// <summary>Rejects missing fields, invalid ranges, and state belonging to another family.</summary>
    [Theory]
    [InlineData("building", "visual")]
    [InlineData("oil", "position")]
    [InlineData("bunker", "unknownType")]
    [InlineData("infantry", "damage")]
    [InlineData("vehicle", "destruction")]
    [InlineData("building", "lifecycle")]
    [InlineData("building", "mobileData")]
    [InlineData("building", "definitionFamily")]
    [InlineData("tower", "towerKind")]
    [InlineData("fence", "fenceKind")]
    [InlineData("infantry", "navigation")]
    [InlineData("vehicle", "structureData")]
    [InlineData("aircraft", "flight")]
    [InlineData("tanker", "tankContent")]
    [InlineData("vehicle", "repairBay")]
    [InlineData("infantry", "action")]
    [InlineData("infantry", "suicide")]
    [InlineData("vehicle", "yielding")]
    [InlineData("building", "yieldingData")]
    [InlineData("oil", "oilContent")]
    [InlineData("extractor", "oilContent")]
    [InlineData("bunker", "damageData")]
    [InlineData("decal", "mobileData")]
    [InlineData("visual", "mobileData")]
    [InlineData("visual", "timing")]
    [InlineData("beam", "nodes")]
    [InlineData("wave", "duration")]
    [InlineData("wreck", "source")]
    [InlineData("projectile", "weapon")]
    public void InvalidFamilyStateIsRejected(string kind, string invalidState)
    {
        EntityDocument document = GameLevelArchiveData.CreateEntityDocument(EntityArchiveFixtures.Create(kind));
        switch (invalidState)
        {
            case "visual":
                document.SpriteId = -1;
                break;
            case "position":
                document.Position = null;
                break;
            case "unknownType":
                document.Type = "unknown";
                break;
            case "damage":
                document.HitPoints = document.MaximumHitPoints + 1;
                break;
            case "destruction":
                document.DestructionEventTicks = null;
                break;
            case "lifecycle":
                document.State = (StructureState)999;
                break;
            case "mobileData":
                document.Destination = VectorDocument.FromVector(FixedVector2.Zero);
                break;
            case "definitionFamily":
                document.DefinitionId = 103;
                break;
            case "towerKind":
                document.TowerKind = (TowerKind)999;
                break;
            case "fenceKind":
                document.FenceKind = (FenceKind)999;
                break;
            case "navigation":
                document.NavigationPath = null;
                break;
            case "structureData":
                document.State = StructureState.Operational;
                break;
            case "flight":
                document.HeightRaw = 0;
                break;
            case "tankContent":
                document.TankContent = Vehicle.MaximumTankerContent + 1;
                break;
            case "repairBay":
                document.RepairBay = new RepairBayDocument { State = RepairBayState.None };
                break;
            case "action":
                document.TargetEntityId = Guid.Empty;
                break;
            case "suicide":
                document.SuicidePreparationElapsedTicks = null;
                break;
            case "yielding":
                document.YieldingToEntityId = document.Id;
                break;
            case "yieldingData":
                document.YieldingToEntityId = new Guid("00000000-0000-0000-0000-000000000002");
                break;
            case "oilContent":
                document.OilContent = OilPatch.MaximumOilContent + 1;
                break;
            case "damageData":
                document.HitPoints = 1;
                break;
            case "timing":
                document.EffectElapsedTicks = int.MaxValue;
                break;
            case "nodes":
                document.BeamNodes = [];
                break;
            case "duration":
                document.WaveDurationTicks = 0;
                break;
            case "source":
                document.WreckSourceEntityId = Guid.Empty;
                break;
            case "weapon":
                document.WeaponId = int.MaxValue;
                break;
            default:
                throw new ArgumentException("Unknown invalid state.", nameof(invalidState));
        }

        Assert.Throws<InvalidDataException>(() => GameLevelArchiveData.CreateEntity(document));
    }

    /// <summary>Validates runtime state before any family document is written.</summary>
    [Theory]
    [InlineData("building")]
    [InlineData("infantry")]
    [InlineData("oil")]
    [InlineData("visual")]
    public void InvalidRuntimeVisualStateIsRejected(string kind)
    {
        GameEntity entity = EntityArchiveFixtures.Create(kind);
        entity.FrameIndex = -1;

        Assert.Throws<InvalidDataException>(() => GameLevelArchiveData.CreateEntityDocument(entity));
    }

    /// <summary>Runs family-specific validation even when the shared visual state is valid.</summary>
    [Theory]
    [InlineData("building")]
    [InlineData("tower")]
    [InlineData("fence")]
    [InlineData("visual")]
    [InlineData("beam")]
    public void InvalidRuntimeFamilyStateIsRejected(string kind)
    {
        GameEntity entity = EntityArchiveFixtures.Create(kind);
        switch (entity)
        {
            case Building building:
                building.RestoreLifecycleState(StructureState.Operational, Fixed64.FromInt32(1),
                    stateElapsedTicks: 0, isActive: false, isProductionManaged: true);
                break;
            case Tower tower:
                tower.TargetEntityId = Guid.Empty;
                break;
            case Fence fence:
                fence.ArcToRight = new FenceArc(new Guid("00000000-0000-0000-0000-000000000002"));
                break;
            case VisualEffectEntity visual:
                visual.SoundId = -2;
                break;
            case BeamEffectEntity beam:
                beam.SecondarySprite = new SecondarySpriteState(3);
                break;
        }

        Assert.Throws<InvalidDataException>(() => GameLevelArchiveData.CreateEntityDocument(entity));
    }

    /// <summary>Keeps static map oil fields absent while preserving runtime oil in saved matches.</summary>
    [Theory]
    [InlineData("oil")]
    [InlineData("extractor")]
    public void OilStateFollowsTheArchiveMode(string kind)
    {
        GameEntity entity = EntityArchiveFixtures.Create(kind);
        EntityDocument staticDocument = GameLevelArchiveData.CreateEntityDocument(entity, includeOilState: false);
        Assert.Null(staticDocument.OilContent);
        Assert.Null(staticDocument.IsOilUnlimited);
        GameEntity restored = GameLevelArchiveData.CreateEntity(staticDocument, restoreOilState: false);
        Assert.Equal(Serialize(staticDocument),
            Serialize(GameLevelArchiveData.CreateEntityDocument(restored, includeOilState: false)));
        Assert.Throws<InvalidDataException>(() => GameLevelArchiveData.CreateEntity(staticDocument));
    }

    /// <summary>Uses the production JSON settings, including omitted optional values.</summary>
    private static string Serialize(EntityDocument document) =>
        JsonSerializer.Serialize(document, GameLevelArchiveData.JsonOptions);
}
