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
using GameCoreLib.Production.Prototypes;

namespace GameCoreLib.Production;

/// <summary>Validates factory designs and translates saved slots into production orders.</summary>
internal sealed class PrototypeProductionService(ProductionSystem production, ProductionQueue queue)
{
    /// <summary>
    /// Saves one prototype design on a numbered slot of a vehicle factory.
    /// </summary>
    /// <param name="playerId">The player owning the factory.</param>
    /// <param name="factoryEntityId">The vehicle factory holding the slot.</param>
    /// <param name="designSlotIndex">The zero-based design slot.</param>
    /// <param name="configuration">The design to save.</param>
    /// <remarks>
    /// A slot can be overwritten at any time. Replacing a design cancels its running order unless
    /// another slot of the same factory still holds the identical design.
    /// </remarks>
    public void SavePrototypeDesign(
        int playerId,
        Guid factoryEntityId,
        int designSlotIndex,
        PrototypeConfiguration configuration)
    {
        PlayerProductionState player = production.GetPlayer(playerId);
        if (!CanSavePrototypeDesign(playerId, factoryEntityId, designSlotIndex, configuration))
        {
            throw new InvalidOperationException(
                $"Player {playerId} cannot save this design on slot {designSlotIndex} " +
                $"of factory {factoryEntityId}.");
        }

        PrototypeConfiguration? replaced = production.PrototypeDesigns.Save(
            factoryEntityId,
            playerId,
            designSlotIndex,
            configuration);
        if (replaced is not PrototypeConfiguration previous ||
            previous == configuration ||
            production.PrototypeDesigns.IsSavedInAnotherSlot(factoryEntityId, designSlotIndex, previous))
        {
            return;
        }

        ProductionOrder? running = queue.FindUnitOrder(
            playerId,
            factoryEntityId,
            PrototypeChassisResolver.GetDefinitionId(previous, player.Faction),
            previous.ToConfigurationWord());
        if (running is not null)
        {
            production.CancelOrder(running, refund: true);
        }
    }

    /// <summary>
    /// Starts one modular prototype from a saved design slot.
    /// </summary>
    /// <param name="orderId">The deterministic order identifier of a newly created order.</param>
    /// <param name="playerId">The ordering player.</param>
    /// <param name="factoryEntityId">The vehicle factory holding the design.</param>
    /// <param name="designSlotIndex">The zero-based design slot.</param>
    /// <param name="quantity">The number of sequential copies.</param>
    /// <returns>The new order, or the existing order of the same design whose counter grew.</returns>
    /// <remarks>
    /// Cost and production time are the sums the configurator charges, not the values of the
    /// chassis entity definition. Designs of the same chassis but different modules are separate
    /// products and never share a queue. A saved design stays buildable even after the player has
    /// lost the research that unlocked its weapon.
    /// </remarks>
    public ProductionOrder StartPrototypeProduct(
        Guid orderId,
        int playerId,
        Guid factoryEntityId,
        int designSlotIndex,
        int quantity = 1)
    {
        PlayerProductionState player = production.GetPlayer(playerId);
        if (!production.PrototypeDesigns.TryGetDesign(factoryEntityId, designSlotIndex, out PrototypeDesign design))
        {
            throw new InvalidOperationException(
                $"Factory {factoryEntityId} has no design on slot {designSlotIndex}.");
        }

        return StartPrototypeOrder(orderId, player, factoryEntityId, design.Configuration, quantity);
    }

    /// <summary>
    /// Removes one queued copy from the order of a saved design.
    /// </summary>
    /// <param name="playerId">The player that owns the order.</param>
    /// <param name="factoryEntityId">The vehicle factory holding the design.</param>
    /// <param name="designSlotIndex">The zero-based design slot.</param>
    /// <returns>The remaining queue counter, which is zero when the order was cancelled.</returns>
    public int DecreasePrototypeQuantity(int playerId, Guid factoryEntityId, int designSlotIndex)
    {
        PlayerProductionState player = production.GetPlayer(playerId);
        if (!production.PrototypeDesigns.TryGetDesign(factoryEntityId, designSlotIndex, out PrototypeDesign design))
        {
            throw new KeyNotFoundException(
                $"Factory {factoryEntityId} has no design on slot {designSlotIndex}.");
        }

        return production.DecreaseProductQuantity(
            playerId,
            factoryEntityId,
            PrototypeChassisResolver.GetDefinitionId(design.Configuration, player.Faction),
            design.ConfigurationWord);
    }

    /// <summary>
    /// Finds the running order of the design saved on one slot.
    /// </summary>
    /// <param name="playerId">The player that owns the order.</param>
    /// <param name="factoryEntityId">The vehicle factory holding the design.</param>
    /// <param name="designSlotIndex">The zero-based design slot.</param>
    /// <returns>The order identifier, or <see langword="null"/> without a running order.</returns>
    public Guid? FindPrototypeOrderId(int playerId, Guid factoryEntityId, int designSlotIndex) =>
        production.Players.TryGetValue(playerId, out PlayerProductionState? player) &&
        production.PrototypeDesigns.TryGetDesign(factoryEntityId, designSlotIndex, out PrototypeDesign design)
            ? queue.FindUnitOrder(
                playerId,
                factoryEntityId,
                PrototypeChassisResolver.GetDefinitionId(design.Configuration, player.Faction),
                design.ConfigurationWord)?.Id
            : null;

    /// <summary>
    /// Gets the queue counter one factory currently holds for a saved design.
    /// </summary>
    /// <param name="playerId">The player that owns the order.</param>
    /// <param name="factoryEntityId">The vehicle factory holding the design.</param>
    /// <param name="designSlotIndex">The zero-based design slot.</param>
    /// <returns>The queued copy count, or zero without a design or matching order.</returns>
    public int GetPrototypeQuantity(int playerId, Guid factoryEntityId, int designSlotIndex) =>
        production.Players.TryGetValue(playerId, out PlayerProductionState? player) &&
        production.PrototypeDesigns.TryGetDesign(factoryEntityId, designSlotIndex, out PrototypeDesign design)
            ? production.GetProductQuantity(
                playerId,
                factoryEntityId,
                PrototypeChassisResolver.GetDefinitionId(design.Configuration, player.Faction),
                design.ConfigurationWord)
            : 0;

    /// <summary>
    /// Starts one prototype order for an already resolved design.
    /// </summary>
    /// <param name="orderId">The deterministic order identifier of a newly created order.</param>
    /// <param name="player">The ordering player's production state.</param>
    /// <param name="producerEntityId">The vehicle factory holding the design.</param>
    /// <param name="configuration">The design to build.</param>
    /// <param name="quantity">The number of sequential copies.</param>
    /// <returns>The new order, or the existing order of the same design whose counter grew.</returns>
    private ProductionOrder StartPrototypeOrder(
        Guid orderId,
        PlayerProductionState player,
        Guid producerEntityId,
        PrototypeConfiguration configuration,
        int quantity)
    {
        int playerId = player.PlayerId;
        return production.StartProductOrder(
            orderId,
            playerId,
            producerEntityId,
            ProductionDefinitionCatalog.Get(
                PrototypeChassisResolver.GetDefinitionId(configuration, player.Faction)),
            configuration.TotalCost,
            configuration.TotalProductionTimeSeconds,
            configuration.ToConfigurationWord(),
            quantity,
            placementPosition: null,
            constructionSiteId: null);
    }

    /// <summary>
    /// Determines whether one player can save a design on a factory slot.
    /// </summary>
    /// <param name="playerId">The player owning the factory.</param>
    /// <param name="factoryEntityId">The vehicle factory holding the slot.</param>
    /// <param name="designSlotIndex">The zero-based design slot.</param>
    /// <param name="configuration">The design to save.</param>
    /// <returns>
    /// <see langword="true"/> when the slot exists, the design fits its chassis, and the factory
    /// and the weapons research currently unlock every mounted module.
    /// </returns>
    public bool CanSavePrototypeDesign(
        int playerId,
        Guid factoryEntityId,
        int designSlotIndex,
        PrototypeConfiguration configuration) =>
        EvaluatePrototypeDesign(
            playerId,
            factoryEntityId,
            designSlotIndex,
            configuration) == PrototypeDesignSaveStatus.CanSave;

    /// <summary>Evaluates why one player can or cannot save a design on a factory slot.</summary>
    /// <param name="playerId">The player owning the factory.</param>
    /// <param name="factoryEntityId">The vehicle factory holding the slot.</param>
    /// <param name="designSlotIndex">The zero-based design slot.</param>
    /// <param name="configuration">The design to save.</param>
    /// <returns>The first rule preventing the save, or a successful status.</returns>
    public PrototypeDesignSaveStatus EvaluatePrototypeDesign(
        int playerId,
        Guid factoryEntityId,
        int designSlotIndex,
        PrototypeConfiguration configuration)
    {
        if ((uint)designSlotIndex >= PrototypeDesignStore.SlotCount)
        {
            return PrototypeDesignSaveStatus.InvalidSlot;
        }

        if (!configuration.IsWithinLoadCapacity)
        {
            return PrototypeDesignSaveStatus.LoadCapacityExceeded;
        }

        if (!production.Players.TryGetValue(playerId, out PlayerProductionState? player))
        {
            return PrototypeDesignSaveStatus.PlayerUnavailable;
        }

        ProductionDefinition chassis = ProductionDefinitionCatalog.Get(
            PrototypeChassisResolver.GetDefinitionId(configuration, player.Faction));
        if (!production.Map.TryGetEntity(factoryEntityId, out GameEntity? factoryEntity) ||
            factoryEntity is not Building factory ||
            factory.OwnerId != playerId ||
            factory.State != StructureState.Operational ||
            factory.DefinitionId != chassis.ProducerDefinitionId)
        {
            return PrototypeDesignSaveStatus.FactoryUnavailable;
        }

        int[] moduleIndices =
        [
            PrototypeModuleCatalog.GetChassisIndex(configuration.ChassisSize),
            configuration.WeaponIndex,
            .. configuration.GetSupportModules().Select(module => module.Index),
        ];
        return moduleIndices.All(moduleIndex => PrototypeUnlockService.IsUnlocked(
            moduleIndex,
            factory.UpgradeLevel,
            WeaponsBuildingLevel.Get(production.Map, player.PlayerId),
            player.Faction))
            ? PrototypeDesignSaveStatus.CanSave
            : PrototypeDesignSaveStatus.ModuleLocked;
    }

    /// <summary>
    /// Restores one already validated prototype design while loading a canonical snapshot.
    /// </summary>
    /// <param name="factoryEntityId">The vehicle factory holding the slot.</param>
    /// <param name="designSlotIndex">The zero-based design slot.</param>
    /// <param name="configuration">The saved design.</param>
    internal void RestorePrototypeDesign(
        Guid factoryEntityId,
        int designSlotIndex,
        PrototypeConfiguration configuration)
    {
        if (production.PrototypeDesigns.TryGetDesign(factoryEntityId, designSlotIndex, out _))
        {
            throw new InvalidDataException(
                $"Factory {factoryEntityId} has two designs on slot {designSlotIndex}.");
        }

        if (!production.Map.TryGetEntity(factoryEntityId, out GameEntity? factoryEntity) ||
            factoryEntity is not Building factory)
        {
            throw new InvalidDataException(
                $"Prototype factory {factoryEntityId} does not exist.");
        }
        if (factory.State != StructureState.Operational ||
            !production.Players.TryGetValue(factory.OwnerId, out PlayerProductionState? owner))
        {
            throw new InvalidDataException(
                $"Prototype factory {factoryEntityId} is not an operational player building.");
        }

        ProductionDefinition chassis = ProductionDefinitionCatalog.Get(
            PrototypeChassisResolver.GetDefinitionId(configuration, owner.Faction));
        if (factory.DefinitionId != chassis.ProducerDefinitionId)
        {
            throw new InvalidDataException(
                $"Building {factoryEntityId} cannot hold prototype designs for its owner.");
        }

        production.PrototypeDesigns.Save(factoryEntityId, factory.OwnerId, designSlotIndex, configuration);
    }

    /// <summary>
    /// Drops the saved designs of every factory the player no longer owns.
    /// </summary>
    internal void RemoveDesignsOfLostFactories()
    {
        foreach (Guid factoryEntityId in production.PrototypeDesigns.Factories.ToArray())
        {
            bool hasSavedOwner = production.PrototypeDesigns.TryGetOwnerId(factoryEntityId, out int ownerId);
            if (!hasSavedOwner ||
                !production.Map.TryGetEntity(factoryEntityId, out GameEntity? factoryEntity) ||
                factoryEntity is not Building factory ||
                factory.OwnerId != ownerId ||
                factory.State != StructureState.Operational)
            {
                production.PrototypeDesigns.Remove(factoryEntityId);
            }
        }
    }
}
