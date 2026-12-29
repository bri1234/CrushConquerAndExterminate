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

namespace GameCoreLib.LevelFiles.Documents;

/// <summary>
/// Represents the persisted repair-bay order of one vehicle.
/// </summary>
internal sealed class RepairBayDocument
{
    /// <summary>Gets or sets the repair phase of the vehicle.</summary>
    public RepairBayState State
    {
        get; set;
    }

    /// <summary>Gets or sets the repair bay the vehicle is driving to or standing in.</summary>
    public Guid? RepairBayEntityId
    {
        get; set;
    }

    /// <summary>Gets or sets the column of the remembered origin cell.</summary>
    public int? OriginCellColumn
    {
        get; set;
    }

    /// <summary>Gets or sets the row of the remembered origin cell.</summary>
    public int? OriginCellRow
    {
        get; set;
    }

    /// <summary>Gets or sets the arrival ticket ordering the vehicle in the waiting queue.</summary>
    public int QueueTicket
    {
        get; set;
    }

    /// <summary>Gets or sets the fraction of a hit point carried between repair ticks.</summary>
    public int RepairAccumulator
    {
        get; set;
    }

    /// <summary>Gets or sets whether a new order is waiting for the vehicle to drive out.</summary>
    public bool IsOrderCancelled
    {
        get; set;
    }

    /// <summary>Gets or sets the destination of that new order, when one is waiting.</summary>
    public VectorDocument? PendingDestination
    {
        get; set;
    }
}
