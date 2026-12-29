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

namespace GameCoreLib.Production.Prototypes;

/// <summary>
/// Holds the saved prototype designs of every vehicle factory.
/// </summary>
public sealed class PrototypeDesignStore
{
    /// <summary>The number of design slots every vehicle factory owns.</summary>
    public const int SlotCount = 7;

    private readonly Dictionary<Guid, (int OwnerId, PrototypeConfiguration?[] Slots)>
        _designsByFactory = [];

    /// <summary>Gets the factories that currently hold at least one design.</summary>
    public IEnumerable<Guid> Factories => _designsByFactory.Keys.Order();

    /// <summary>
    /// Gets the occupied design slots of one factory.
    /// </summary>
    /// <param name="factoryEntityId">The vehicle factory holding the designs.</param>
    /// <returns>The saved designs ordered by slot, which is empty for an unknown factory.</returns>
    public IReadOnlyList<PrototypeDesign> GetDesigns(Guid factoryEntityId)
    {
        if (!_designsByFactory.TryGetValue(
                factoryEntityId,
                out (int OwnerId, PrototypeConfiguration?[] Slots) factory))
        {
            return [];
        }

        var designs = new List<PrototypeDesign>(SlotCount);
        for (int slotIndex = 0; slotIndex < SlotCount; slotIndex++)
        {
            if (factory.Slots[slotIndex] is PrototypeConfiguration configuration)
            {
                designs.Add(new PrototypeDesign(slotIndex, configuration));
            }
        }

        return designs;
    }

    /// <summary>
    /// Tries to get the design saved on one slot.
    /// </summary>
    /// <param name="factoryEntityId">The vehicle factory holding the design.</param>
    /// <param name="slotIndex">The zero-based design slot.</param>
    /// <param name="design">Receives the saved design.</param>
    /// <returns><see langword="true"/> when the slot holds a design.</returns>
    public bool TryGetDesign(Guid factoryEntityId, int slotIndex, out PrototypeDesign design)
    {
        design = default;
        if ((uint)slotIndex >= SlotCount ||
            !_designsByFactory.TryGetValue(
                factoryEntityId,
                out (int OwnerId, PrototypeConfiguration?[] Slots) factory) ||
            factory.Slots[slotIndex] is not PrototypeConfiguration configuration)
        {
            return false;
        }

        design = new PrototypeDesign(slotIndex, configuration);
        return true;
    }

    /// <summary>
    /// Saves one design and returns the design it replaced.
    /// </summary>
    /// <param name="factoryEntityId">The vehicle factory holding the slot.</param>
    /// <param name="ownerId">The player that currently owns the factory.</param>
    /// <param name="slotIndex">The zero-based design slot.</param>
    /// <param name="configuration">The design to save.</param>
    /// <returns>The replaced design, or <see langword="null"/> for a previously empty slot.</returns>
    internal PrototypeConfiguration? Save(
        Guid factoryEntityId,
        int ownerId,
        int slotIndex,
        PrototypeConfiguration configuration)
    {
        if (factoryEntityId == Guid.Empty)
        {
            throw new ArgumentException("The factory identifier must not be empty.", nameof(factoryEntityId));
        }

        if ((uint)slotIndex >= SlotCount)
        {
            throw new ArgumentOutOfRangeException(nameof(slotIndex));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(ownerId);

        if (!configuration.IsWithinLoadCapacity)
        {
            throw new ArgumentOutOfRangeException(
                nameof(configuration),
                "A saved design must stay within the load capacity of its chassis.");
        }

        if (!_designsByFactory.TryGetValue(
                factoryEntityId,
                out (int OwnerId, PrototypeConfiguration?[] Slots) factory) ||
            factory.OwnerId != ownerId)
        {
            factory = (ownerId, new PrototypeConfiguration?[SlotCount]);
            _designsByFactory[factoryEntityId] = factory;
        }

        PrototypeConfiguration? replaced = factory.Slots[slotIndex];
        factory.Slots[slotIndex] = configuration;
        return replaced;
    }

    /// <summary>
    /// Determines whether any other slot of one factory still holds a design.
    /// </summary>
    /// <param name="factoryEntityId">The vehicle factory holding the slots.</param>
    /// <param name="slotIndex">The slot excluded from the search.</param>
    /// <param name="configuration">The design to look for.</param>
    /// <returns><see langword="true"/> when another slot holds the same design.</returns>
    internal bool IsSavedInAnotherSlot(
        Guid factoryEntityId,
        int slotIndex,
        PrototypeConfiguration configuration) =>
        GetDesigns(factoryEntityId).Any(design =>
            design.SlotIndex != slotIndex && design.Configuration == configuration);

    /// <summary>
    /// Tries to get the player that owned a factory when its designs were saved.
    /// </summary>
    /// <param name="factoryEntityId">The factory whose saved owner is requested.</param>
    /// <param name="ownerId">Receives the saved owner identifier.</param>
    /// <returns><see langword="true"/> when the factory currently holds designs.</returns>
    internal bool TryGetOwnerId(Guid factoryEntityId, out int ownerId)
    {
        bool found = _designsByFactory.TryGetValue(
            factoryEntityId,
            out (int OwnerId, PrototypeConfiguration?[] Slots) factory);
        ownerId = factory.OwnerId;
        return found;
    }

    /// <summary>
    /// Drops all designs of one factory that no longer exists.
    /// </summary>
    /// <param name="factoryEntityId">The removed vehicle factory.</param>
    internal void Remove(Guid factoryEntityId)
    {
        _designsByFactory.Remove(factoryEntityId);
    }
}
