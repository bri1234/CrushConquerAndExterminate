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

namespace GameCoreLib.Ai;

/// <summary>
/// Describes one running production or upgrade order without exposing the live order.
/// </summary>
/// <remarks>
/// A <see cref="ProductionOrder"/> keeps changing while the simulation runs, so an order a
/// computer player remembers from one decision to the next would silently disagree with itself.
/// This snapshot is taken once per decision and never changes afterwards.
/// </remarks>
public sealed class AiProductionOrderObservation
{
    /// <summary>Gets the stable runtime identifier of the order.</summary>
    public Guid Id
    {
        get;
    }

    /// <summary>Gets the building working on the order.</summary>
    public Guid ProducerEntityId
    {
        get;
    }

    /// <summary>Gets whether the order produces a product or raises an upgrade level.</summary>
    public ProductionOrderKind Kind
    {
        get;
    }

    /// <summary>Gets the produced definition, or the upgraded building definition.</summary>
    public int DefinitionId
    {
        get;
    }

    /// <summary>Gets the modular prototype configuration, or zero.</summary>
    public int PrototypeConfigurationWord
    {
        get;
    }

    /// <summary>Gets the construction site or upgraded building targeted by the order, when present.</summary>
    public Guid? TargetEntityId
    {
        get;
    }

    /// <summary>Gets the full price of the order.</summary>
    public int TotalCost
    {
        get;
    }

    /// <summary>Gets the part of the price not yet paid.</summary>
    public int RemainingCost
    {
        get;
    }

    /// <summary>Gets the copies still queued.</summary>
    public int RemainingCount
    {
        get;
    }

    /// <summary>Gets the copies already finished.</summary>
    public int CompletedCount
    {
        get;
    }

    /// <summary>Gets whether the order currently makes no progress.</summary>
    public bool IsPaused
    {
        get;
    }

    /// <summary>Creates one immutable production-order observation.</summary>
    /// <param name="id">The stable runtime identifier.</param>
    /// <param name="producerEntityId">The building working on the order.</param>
    /// <param name="kind">The order kind.</param>
    /// <param name="definitionId">The produced or upgraded definition.</param>
    /// <param name="prototypeConfigurationWord">The prototype configuration, or zero.</param>
    /// <param name="targetEntityId">The optional construction site or upgraded building.</param>
    /// <param name="totalCost">The full price.</param>
    /// <param name="remainingCost">The unpaid price.</param>
    /// <param name="remainingCount">The copies still queued.</param>
    /// <param name="completedCount">The copies already finished.</param>
    /// <param name="isPaused">Whether the order is paused.</param>
    internal AiProductionOrderObservation(
        Guid id,
        Guid producerEntityId,
        ProductionOrderKind kind,
        int definitionId,
        int prototypeConfigurationWord,
        Guid? targetEntityId,
        int totalCost,
        int remainingCost,
        int remainingCount,
        int completedCount,
        bool isPaused)
    {
        Id = id;
        ProducerEntityId = producerEntityId;
        Kind = kind;
        DefinitionId = definitionId;
        PrototypeConfigurationWord = prototypeConfigurationWord;
        TargetEntityId = targetEntityId;
        TotalCost = totalCost;
        RemainingCost = remainingCost;
        RemainingCount = remainingCount;
        CompletedCount = completedCount;
        IsPaused = isPaused;
    }
}
