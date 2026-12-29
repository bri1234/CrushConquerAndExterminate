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

using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Enums;
using GameCoreLib.LevelFiles;
using GameCoreLib.LevelFiles.Documents;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.Production;
using GameCoreLib.Production.Prototypes;
using GameCoreLib.SpriteFiles;
using Xunit;

namespace GameCoreLib.Tests;

/// <summary>
/// Verifies that saved prototype designs survive the CCE level document.
/// </summary>
public sealed class PrototypeDesignPersistenceTests
{
    private const int PlayerId = 1;
    private static readonly Guid FactoryId = CreateId(1);

    /// <summary>
    /// Verifies that designs are written to and restored from the level document.
    /// </summary>
    [Fact]
    public void DesignsSurviveTheLevelDocumentRoundTrip()
    {
        GameLevel level = CreateLevel();
        ProductionSystem production = EnableProduction(level);
        var design = new PrototypeConfiguration(PrototypeChassisSize.Large, 9)
            .WithSupportModule(37, true);
        production.SavePrototypeDesign(
            PlayerId,
            FactoryId,
            0,
            new PrototypeConfiguration(PrototypeChassisSize.Small, 9));
        production.SavePrototypeDesign(PlayerId, FactoryId, 6, design);

        LevelDocument document = GameLevelArchiveData.CreateLevelDocument(level, tilesetTileCount: 1);
        Assert.NotNull(document.PrototypeDesigns);
        Assert.Equal(2, document.PrototypeDesigns!.Length);

        GameLevel restored = GameLevelArchiveData.CreateGameLevel(document, tilesetTileCount: 1);
        PrototypeDesignStore designs = restored.Production!.PrototypeDesigns;
        Assert.Equal([0, 6], designs.GetDesigns(FactoryId).Select(entry => entry.SlotIndex));
        Assert.True(designs.TryGetDesign(FactoryId, 6, out PrototypeDesign saved));
        Assert.Equal(design, saved.Configuration);
        Assert.Equal(5, WeaponsBuildingLevel.Get(restored.Map, PlayerId));
    }

    /// <summary>Rejects a level document that assigns two weapons buildings to one player.</summary>
    [Fact]
    public void LevelDocumentRejectsDuplicateWeaponsBuildings()
    {
        GameLevel level = CreateLevel();
        LevelDocument document = GameLevelArchiveData.CreateLevelDocument(level, tilesetTileCount: 1);
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(82);
        var duplicate = new Building(FixedVector2.Zero, definition.MaximumHitPoints,
            PlayerId, definition.Id, definition.SpriteId);
        duplicate.RestorePersistentState(CreateId(4));
        document.Entities = [..document.Entities!, GameLevelArchiveData.CreateEntityDocument(duplicate)];

        Assert.Throws<InvalidDataException>(() => GameLevelArchiveData.CreateGameLevel(document, tilesetTileCount: 1));
    }

    /// <summary>
    /// Verifies that a corrupted design document is rejected instead of silently dropped.
    /// </summary>
    [Fact]
    public void CorruptedDesignDocumentsAreRejected()
    {
        GameLevel level = CreateLevel();
        ProductionSystem production = EnableProduction(level);
        production.SavePrototypeDesign(
            PlayerId,
            FactoryId,
            0,
            new PrototypeConfiguration(PrototypeChassisSize.Small, 9));
        LevelDocument document = GameLevelArchiveData.CreateLevelDocument(level, tilesetTileCount: 1);

        document.PrototypeDesigns![0].ConfigurationWord = 0x0009;

        Assert.Throws<InvalidDataException>(() =>
            GameLevelArchiveData.CreateGameLevel(document, tilesetTileCount: 1));
    }

    /// <summary>
    /// Verifies that a design cannot be restored onto an unrelated operational building.
    /// </summary>
    [Fact]
    public void DesignsAttachedToNonFactoryBuildingsAreRejected()
    {
        GameLevel level = CreateLevel();
        ProductionSystem production = EnableProduction(level);
        production.SavePrototypeDesign(
            PlayerId,
            FactoryId,
            0,
            new PrototypeConfiguration(PrototypeChassisSize.Small, 9));
        Guid unrelatedBuildingId = CreateId(2);
        AddOperationalBuilding(level, unrelatedBuildingId, definitionId: 75);
        LevelDocument document = GameLevelArchiveData.CreateLevelDocument(level, tilesetTileCount: 1);

        document.PrototypeDesigns![0].FactoryEntityId = unrelatedBuildingId;

        Assert.Throws<InvalidDataException>(() =>
            GameLevelArchiveData.CreateGameLevel(document, tilesetTileCount: 1));
    }

    /// <summary>
    /// Enables production and raises the weapons research to its match limit.
    /// </summary>
    /// <param name="level">The level receiving the production simulation.</param>
    /// <returns>The attached production system.</returns>
    private static ProductionSystem EnableProduction(GameLevel level)
    {
        ProductionSystem production = level.EnableProduction();
        production.Players[PlayerId].Restore(5000);
        return production;
    }

    /// <summary>
    /// Creates a one-tile level with one operational Remnants vehicle factory.
    /// </summary>
    private static GameLevel CreateLevel()
    {
        var level = new GameLevel(new GameMap(1, 1));
        level.AddPlayer(new GamePlayer(PlayerId, GameSpriteFaction.Remnants, colorIndex: 0, 5000));
        AddOperationalBuilding(level, FactoryId, definitionId: 78).RestoreUpgradeLevel(5);
        AddOperationalBuilding(level, CreateId(3), definitionId: 81).RestoreUpgradeLevel(5);
        return level;
    }

    /// <summary>
    /// Adds one operational building with a deterministic runtime identifier.
    /// </summary>
    /// <param name="level">The level receiving the building.</param>
    /// <param name="buildingId">The building runtime identifier.</param>
    /// <param name="definitionId">The building definition identifier.</param>
    /// <returns>The added building.</returns>
    private static Building AddOperationalBuilding(
        GameLevel level,
        Guid buildingId,
        int definitionId)
    {
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(definitionId);
        var building = new Building(
            FixedVector2.Zero,
            definition.MaximumHitPoints,
            PlayerId,
            definition.Id,
            definition.SpriteId);
        building.RestorePersistentState(buildingId);
        level.Map.AddEntity(building);
        return building;
    }

    /// <summary>
    /// Creates a deterministic non-empty identifier from a small integer.
    /// </summary>
    private static Guid CreateId(int value)
    {
        Span<byte> bytes = stackalloc byte[16];
        BitConverter.TryWriteBytes(bytes, value);
        bytes[15] = 1;
        return new Guid(bytes);
    }
}
