/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/
using GameCoreLib.Actions;
using GameCoreLib.Enums;

namespace GameCoreLib.Entity;

/// <summary>Retains deterministic technician repair work for buildings and towers.</summary>
public abstract partial class StructureEntity
{
    private readonly List<BuildingRepairOperation> _repairOperations = [];
    private readonly IReadOnlyList<BuildingRepairOperation> _readOnlyRepairOperations;

    /// <summary>Gets the active repair work retained by this building.</summary>
    internal IReadOnlyList<BuildingRepairOperation> RepairOperations => _readOnlyRepairOperations;

    /// <summary>
    /// Retains the complete repair work supplied by one consumed repair unit.
    /// </summary>
    /// <param name="ownerId">The owner of the repair unit.</param>
    internal void StartRepairOperation(int ownerId)
    {
        if (this is not (Building or Tower) || ownerId != OwnerId || State != StructureState.Operational || IsDestroyed)
        {
            throw new InvalidOperationException("Only an operational owned building can start repair work.");
        }

        _repairOperations.Add(new BuildingRepairOperation(ownerId));
    }

    /// <summary>
    /// Advances all retained repair operations and drops completed or invalid work.
    /// </summary>
    internal void AdvanceRepairOperations()
    {
        if (State != StructureState.Operational || IsDestroyed)
        {
            _repairOperations.Clear();
            return;
        }

        for (int index = _repairOperations.Count - 1; index >= 0; index--)
        {
            BuildingRepairOperation operation = _repairOperations[index];
            if (operation.OwnerId != OwnerId || !operation.Advance(this))
            {
                _repairOperations.RemoveAt(index);
            }
        }
    }

    /// <summary>
    /// Restores all active repair work from a deterministic snapshot.
    /// </summary>
    /// <param name="operations">The persisted operations in stable order.</param>
    internal void RestoreRepairOperations(IEnumerable<BuildingRepairOperation> operations)
    {
        ArgumentNullException.ThrowIfNull(operations);
        _repairOperations.Clear();
        foreach (BuildingRepairOperation operation in operations)
        {
            if (this is not (Building or Tower) || operation.OwnerId != OwnerId)
            {
                throw new ArgumentException("Repair work must belong to the building owner.", nameof(operations));
            }

            _repairOperations.Add(operation);
        }
    }

}
