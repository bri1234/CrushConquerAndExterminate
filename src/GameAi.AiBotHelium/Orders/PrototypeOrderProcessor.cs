/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Ai;
using GameCoreLib.Production.Prototypes;

namespace GameAi.AiBotHelium.Orders;

/// <summary>Executes modular unit orders through the existing CCE design slots and production commands.</summary>
internal static class PrototypeOrderProcessor
{
    /// <summary>Starts a saved design or saves it for a later decision without reserving its production cost.</summary>
    /// <param name="order">The modular unit order.</param>
    /// <param name="world">The detached observations of the decision.</param>
    /// <param name="commands">The validated command issuer.</param>
    /// <param name="busyProducers">Factories already producing or assigned a command in this decision.</param>
    /// <returns>Whether production started; saving a design alone returns false.</returns>
    /// <remarks>
    /// Accepted commands are applied after the decision, so a newly saved slot can only be used
    /// in a later decision. A factory receiving a save command is kept busy for this decision to
    /// prevent duplicate saves or a regular product from occupying it before the design is used.
    /// </remarks>
    public static bool TryStart(HeliumOrder order, AiWorldView world, AiCommandIssuer commands,
        HashSet<Guid> busyProducers)
    {
        if (order.PrototypeConfiguration is not PrototypeConfiguration configuration)
        {
            return false;
        }

        AiStructureObservation[] factories = world.FindProducers(order.DefinitionId)
            .Where(factory => !busyProducers.Contains(factory.Id) && world.CanStart(order.DefinitionId, factory.Id))
            .ToArray();
        foreach (AiStructureObservation factory in factories)
        {
            AiPrototypeDesignObservation? saved = world.OwnPrototypeDesigns.FirstOrDefault(design =>
                design.FactoryEntityId == factory.Id && design.Configuration == configuration);
            if (saved is not null &&
                commands.StartPrototypeProduct(factory.Id, saved.SlotIndex).Status == AiCommandStatus.Accepted)
            {
                busyProducers.Add(factory.Id);
                return true;
            }
        }

        foreach (AiStructureObservation factory in factories)
        {
            int slot = FindSaveSlot(world, factory.Id);
            if (world.CanSavePrototypeDesign(factory.Id, slot, configuration) &&
                commands.SavePrototypeDesign(factory.Id, slot, configuration).Status == AiCommandStatus.Accepted)
            {
                busyProducers.Add(factory.Id);
                return false;
            }
        }

        return false;
    }

    /// <summary>Uses an empty slot first, then replaces the first slot of an idle factory.</summary>
    /// <param name="world">The detached observations of the decision.</param>
    /// <param name="factoryId">The idle factory receiving the design.</param>
    /// <returns>The deterministic slot to use.</returns>
    private static int FindSaveSlot(AiWorldView world, Guid factoryId)
    {
        for (int slot = 0; slot < PrototypeDesignStore.SlotCount; slot++)
        {
            if (!world.OwnPrototypeDesigns.Any(design => design.FactoryEntityId == factoryId && design.SlotIndex == slot))
            {
                return slot;
            }
        }

        return 0;
    }
}
