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

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using GameAssetFormatsLib.ContainerFormat;
using GameAssetFormatsLib.CplcFormat;
using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Numerics;
using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Helper;

/// <summary>
/// Imports supported CPLC objects into the shared runtime level model.
/// </summary>
internal static class KkndEntityImporter
{
    private const int MainEntryIndex = 0;
    private const int MultiplayerStartPositionEntityId = 8;
    private const int OilPatchEntityId = 16;
    private const int TechBunkerEntityId = 18;
    private const int OptionalTechBunkerEntityId = 274;
    private const int SinglePlayerTechBunkerEntityId = 155;
    private const int NeutralPlayerId = 0;
    private const int NeutralPlayerColorIndex = 0;
    private const int TeamMetadataOffset = 0x18;

    /// <summary>
    /// Imports supported objects from the main CPLC entry.
    /// </summary>
    /// <param name="container">The parsed original map container.</param>
    /// <param name="gameLevel">The target runtime level.</param>
    /// <param name="sourceKey">The stable source-map key used for entity identifiers.</param>
    /// <param name="layoutOnly">Keeps only starts, oil and neutral bunkers for portable layouts.</param>
    internal static void Import(Container container, GameLevel gameLevel, string sourceKey, bool layoutOnly = false)
    {
        ArgumentNullException.ThrowIfNull(container);
        ArgumentNullException.ThrowIfNull(gameLevel);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceKey);
        ContainerEntry? entry = container.EntryLists
            .FirstOrDefault(list => list.Type == "CPLC")?
            .Entries.FirstOrDefault(candidate => candidate.Index == MainEntryIndex);
        if (entry is null)
        {
            return;
        }

        var cplcFile = new CplcFile();
        cplcFile.Read(entry.Data, entry.ContainerOffset);
        var spriteClassifier = new SpriteClassifier();
        var buildings = new List<(CplcEntity Entity, int SpriteId, int Team, int Sequence)>();
        var playerFactions = new Dictionary<int, GameSpriteFaction>();

        for (int sequence = 0; sequence < cplcFile.Entities.Count; sequence++)
        {
            CplcEntity entity = cplcFile.Entities[sequence];
            switch (entity.Id)
            {
                case MultiplayerStartPositionEntityId:
                    gameLevel.AddStartPosition(new StartPosition { PosX = entity.X, PosY = entity.Y });
                    break;
                case OilPatchEntityId:
                    var oilPatch = new OilPatch(
                        FixedVector2.FromPixels(entity.X, entity.Y),
                        NeutralPlayerId,
                        ReadSpriteId(entity));
                    RestoreImportedId(oilPatch, sourceKey, "oil", entity, sequence);
                    gameLevel.Map.AddEntity(oilPatch);
                    AddPlayerFaction(playerFactions, NeutralPlayerId, GameSpriteFaction.None);
                    break;
                case TechBunkerEntityId:
                case OptionalTechBunkerEntityId:
                case SinglePlayerTechBunkerEntityId:
                    var techBunker = new TechBunker(
                        FixedVector2.FromPixels(entity.X, entity.Y),
                        NeutralPlayerId,
                        ReadSpriteId(entity));
                    RestoreImportedId(techBunker, sourceKey, "tech-bunker", entity, sequence);
                    gameLevel.Map.AddEntity(techBunker);
                    AddPlayerFaction(playerFactions, NeutralPlayerId, GameSpriteFaction.None);
                    break;
                default:
                    if (layoutOnly) break;
                    int spriteId = ReadSpriteId(entity);
                    if (spriteClassifier.Classify(spriteId) != GameSpriteCategory.Building)
                    {
                        break;
                    }

                    int team = ReadTeam(entity);
                    buildings.Add((entity, spriteId, team, sequence));
                    AddPlayerFaction(
                        playerFactions,
                        team,
                        SpriteClassifier.ClassifyFaction(spriteId));
                    break;
            }
        }

        foreach ((int playerId, GameSpriteFaction faction) in playerFactions.OrderBy(item => item.Key))
        {
            gameLevel.AddPlayer(new GamePlayer(playerId, faction, GetPlayerColorIndex(playerId)));
        }

        foreach ((CplcEntity entity, int spriteId, int team, int sequence) in buildings)
        {
            if (!TryCreateStructure(
                    spriteId,
                    team,
                    FixedVector2.FromPixels(entity.X, entity.Y),
                    out StructureEntity? structure))
            {
                continue;
            }

            RestoreImportedId(structure, sourceKey, "structure", entity, sequence);
            gameLevel.Map.AddEntity(structure);
        }
    }

    /// <summary>
    /// Restores an identifier derived exclusively from stable source data.
    /// </summary>
    private static void RestoreImportedId(
        GameEntity entity,
        string sourceKey,
        string kind,
        CplcEntity sourceEntity,
        int sequence)
    {
        entity.RestorePersistentState(ImportedMapEntityId.Create(
            sourceKey,
            kind,
            sourceEntity.X,
            sourceEntity.Y,
            ReadSpriteId(sourceEntity),
            sequence));
    }

    /// <summary>
    /// Creates an imported structure from the building definition of its sprite.
    /// </summary>
    /// <param name="spriteId">The sprite identifier.</param>
    /// <param name="team">The owning CPLC team.</param>
    /// <param name="position">The world position.</param>
    /// <param name="structure">Receives the created structure.</param>
    /// <returns>Whether a building definition exists for the sprite.</returns>
    internal static bool TryCreateStructure(
        int spriteId,
        int team,
        FixedVector2 position,
        [NotNullWhen(true)] out StructureEntity? structure)
    {
        if (!BuildingDefinitionCatalog.TryGetBySpriteId(spriteId, out BuildingDefinition? definition))
        {
            structure = null;
            return false;
        }

        structure = StructureFactory.Create(definition, position, team);
        return true;
    }

    /// <summary>
    /// Combines the faction inferred for one CPLC team from its placed buildings.
    /// </summary>
    private static void AddPlayerFaction(
        IDictionary<int, GameSpriteFaction> playerFactions,
        int team,
        GameSpriteFaction faction)
    {
        if (!playerFactions.TryGetValue(team, out GameSpriteFaction existingFaction))
        {
            playerFactions.Add(team, faction);
            return;
        }

        if (existingFaction == GameSpriteFaction.None)
        {
            playerFactions[team] = faction;
            return;
        }

        if (faction != GameSpriteFaction.None && faction != existingFaction)
        {
            throw new InvalidDataException(
                $"CPLC team {team} contains both {existingFaction} and {faction} buildings.");
        }
    }

    /// <summary>
    /// Converts a CPLC team identifier to a zero-based player-color index.
    /// </summary>
    private static int GetPlayerColorIndex(int team)
    {
        if ((uint)team > GameRules.MaximumPlayerCount)
        {
            throw new InvalidDataException(
                $"CPLC team identifier {team} is outside the supported range.");
        }

        return team == NeutralPlayerId ? NeutralPlayerColorIndex : team - 1;
    }

    /// <summary>
    /// Reads the stable sprite identifier from CPLC metadata.
    /// </summary>
    private static int ReadSpriteId(CplcEntity entity)
    {
        if (entity.Metadata.Length < sizeof(int))
        {
            throw new InvalidDataException($"CPLC entity type {entity.Id} has no sprite identifier.");
        }

        int spriteId = BinaryPrimitives.ReadInt32LittleEndian(entity.Metadata.Span);
        if (spriteId < 0)
        {
            throw new InvalidDataException(
                $"CPLC entity type {entity.Id} has invalid sprite identifier {spriteId}.");
        }

        return spriteId;
    }

    /// <summary>
    /// Reads the CPLC team identifier shared by normal building records.
    /// </summary>
    private static int ReadTeam(CplcEntity entity)
    {
        if (entity.Metadata.Length < TeamMetadataOffset + sizeof(ushort))
        {
            throw new InvalidDataException($"CPLC building type {entity.Id} has no team identifier.");
        }

        return BinaryPrimitives.ReadUInt16LittleEndian(entity.Metadata.Span[TeamMetadataOffset..]);
    }
}
