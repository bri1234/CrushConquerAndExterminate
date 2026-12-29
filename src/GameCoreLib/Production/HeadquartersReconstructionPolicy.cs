/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Buildings;
using GameCoreLib.Entity;
using GameCoreLib.Map;

namespace GameCoreLib.Production;

/// <summary>Validates headquarters reconstruction without an existing producer.</summary>
public static class HeadquartersReconstructionPolicy
{
    /// <summary>Checks faction, headquarters inventory, technology, and physical placement.</summary>
    /// <param name="map">The authoritative map.</param>
    /// <param name="player">The player paying for reconstruction.</param>
    /// <param name="definitionId">The headquarters definition to reconstruct.</param>
    /// <param name="position">The prospective construction position.</param>
    /// <returns>Whether a missing headquarters can be reconstructed at the position.</returns>
    /// <remarks>Reconstruction keeps terrain and occupancy rules but needs no nearby building.</remarks>
    public static bool CanStart(GameMap map, PlayerProductionState player, int definitionId, FixedVector2 position)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(player);

        if (definitionId is < 72 or > 74 ||
            !ProductionDefinitionCatalog.TryGet(definitionId, out ProductionDefinition? product) ||
            product.Faction != player.Faction ||
            product.RequiredUpgradeLevel > player.MaximumTechnologyLevel)
        {
            return false;
        }

        bool hasHeadquarters = map.Entities.Any(entity => entity.OwnerId == player.PlayerId &&
            (entity is StructureEntity { DefinitionId: >= 72 and <= 74 } ||
             entity is MobileEntity { DefinitionId: >= 42 and <= 44 }));
        return !hasHeadquarters &&
            BuildingCountLimitPolicy.CanCreate(map, player.PlayerId, definitionId) &&
            new BuildingSystem(map).CanPlace(definitionId, position);
    }
}
