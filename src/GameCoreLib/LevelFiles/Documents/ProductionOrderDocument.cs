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

using GameCoreLib.Production;

namespace GameCoreLib.LevelFiles.Documents;

/// <summary>
/// Describes one active or paused production order persisted in a CCE level document.
/// </summary>
internal sealed class ProductionOrderDocument
{
    /// <summary>Gets or sets the deterministic order identifier.</summary>
    public Guid Id
    {
        get; set;
    }

    /// <summary>Gets or sets the paying player identifier.</summary>
    public int PlayerId
    {
        get; set;
    }

    /// <summary>Gets or sets the concrete producer building identifier.</summary>
    public Guid ProducerEntityId
    {
        get; set;
    }

    /// <summary>Gets or sets the order completion kind.</summary>
    public ProductionOrderKind Kind
    {
        get; set;
    }

    /// <summary>Gets or sets the product or upgraded building definition identifier.</summary>
    public int DefinitionId
    {
        get; set;
    }

    /// <summary>
    /// Gets or sets the configuration word of an ordered prototype, or zero for a regular product.
    /// </summary>
    public int PrototypeConfigurationWord
    {
        get; set;
    }

    /// <summary>Gets or sets the construction site or upgrade target identifier.</summary>
    public Guid? TargetEntityId
    {
        get; set;
    }

    /// <summary>Gets or sets the full cost of one copy.</summary>
    public int TotalCost
    {
        get; set;
    }

    /// <summary>Gets or sets the unpaid cost of the current copy.</summary>
    public int RemainingCost
    {
        get; set;
    }

    /// <summary>Gets or sets the number of copies including the current copy.</summary>
    public int RemainingCount
    {
        get; set;
    }

    /// <summary>Gets or sets the number of already completed copies.</summary>
    public int CompletedCount
    {
        get; set;
    }

    /// <summary>Gets or sets the fixed-point payment progress remainder.</summary>
    public int ProgressAccumulator
    {
        get; set;
    }

    /// <summary>Gets or sets the per-step progress rate.</summary>
    public int BaseTickRate
    {
        get; set;
    }

    /// <summary>Gets or sets whether a building upgrade is paused.</summary>
    public bool IsPaused
    {
        get; set;
    }
}
