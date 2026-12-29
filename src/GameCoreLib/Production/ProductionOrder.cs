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

namespace GameCoreLib.Production;

/// <summary>
/// Stores the complete deterministic state of one active or paused product or upgrade order.
/// </summary>
public sealed class ProductionOrder
{
    private const int ResourceProgressScale = ProductionTiming.ResourceScale;

    /// <summary>Gets the deterministic order identifier.</summary>
    public Guid Id
    {
        get;
    }

    /// <summary>Gets the player that owns and pays for the order.</summary>
    public int PlayerId
    {
        get;
    }

    /// <summary>Gets the concrete building processing the order.</summary>
    public Guid ProducerEntityId
    {
        get;
    }

    /// <summary>Gets the product or upgrade completion kind.</summary>
    public ProductionOrderKind Kind
    {
        get;
    }

    /// <summary>Gets the product definition identifier, or the upgraded building definition.</summary>
    public int DefinitionId
    {
        get;
    }

    /// <summary>
    /// Gets the configuration word of an ordered prototype, or zero for a regular product.
    /// </summary>
    public int PrototypeConfigurationWord
    {
        get;
    }

    /// <summary>Gets the placed construction-site or upgrade-target identifier, when applicable.</summary>
    public Guid? TargetEntityId
    {
        get;
    }

    /// <summary>Gets the full price of one produced copy.</summary>
    public int TotalCost
    {
        get;
    }

    /// <summary>Gets the unpaid resource units of the current copy.</summary>
    public int RemainingCost
    {
        get; private set;
    }

    /// <summary>Gets the number of copies still including the current copy.</summary>
    public int RemainingCount
    {
        get; private set;
    }

    /// <summary>
    /// Gets whether the order runs as continuous production rather than as a counted queue.
    /// </summary>
    public bool IsContinuous => RemainingCount > ProductionSystem.MaximumProductQueueCount;

    /// <summary>Gets the number of copies already completed by this order.</summary>
    public int CompletedCount
    {
        get; private set;
    }

    /// <summary>Gets the fixed-point progress remainder below or at one resource unit.</summary>
    public int ProgressAccumulator
    {
        get; private set;
    }

    /// <summary>Gets the unshared progress increment per 30-Hz production step.</summary>
    public int BaseTickRate
    {
        get;
    }

    /// <summary>Gets whether a building upgrade is paused while retaining its progress.</summary>
    public bool IsPaused
    {
        get; private set;
    }

    /// <summary>Gets the amount already paid for the current copy.</summary>
    public int PaidCost => TotalCost - RemainingCost;

    /// <summary>Gets normalized current-copy progress for UI and construction visuals.</summary>
    public Fixed64 Progress
    {
        get
        {
            if (RemainingCost == 0)
            {
                return Fixed64.FromRaw(Fixed64.OneRaw);
            }

            long numerator = (long)PaidCost * ResourceProgressScale +
                Math.Min(ProgressAccumulator, ResourceProgressScale - 1);
            long denominator = (long)TotalCost * ResourceProgressScale;
            return Fixed64.FromRaw((long)((Int128)numerator * Fixed64.OneRaw / denominator));
        }
    }

    /// <summary>
    /// Creates a validated production order.
    /// </summary>
    internal ProductionOrder(
        Guid id,
        int playerId,
        Guid producerEntityId,
        ProductionOrderKind kind,
        int definitionId,
        Guid? targetEntityId,
        int totalCost,
        int productionTimeSeconds,
        int remainingCount,
        int prototypeConfigurationWord = 0)
        : this(
            id,
            playerId,
            producerEntityId,
            kind,
            definitionId,
            targetEntityId,
            totalCost,
            remainingCount,
            CalculateBaseTickRate(totalCost, productionTimeSeconds),
            hasCalculatedRate: true,
            prototypeConfigurationWord)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(productionTimeSeconds);
    }

    /// <summary>Calculates the 30-Hz fixed-point scheduler increment.</summary>
    private static int CalculateBaseTickRate(int totalCost, int productionTimeSeconds)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(totalCost);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(productionTimeSeconds);
        return ProductionTiming.BaseRate(totalCost, productionTimeSeconds);
    }

    /// <summary>
    /// Creates a production order around an already calculated scheduler rate.
    /// </summary>
    private ProductionOrder(
        Guid id,
        int playerId,
        Guid producerEntityId,
        ProductionOrderKind kind,
        int definitionId,
        Guid? targetEntityId,
        int totalCost,
        int remainingCount,
        int baseTickRate,
        bool hasCalculatedRate,
        int prototypeConfigurationWord)
    {
        if (id == Guid.Empty || producerEntityId == Guid.Empty || targetEntityId == Guid.Empty)
        {
            throw new ArgumentException("Production order identifiers must not be empty.");
        }

        ArgumentOutOfRangeException.ThrowIfNegative(playerId);
        ArgumentOutOfRangeException.ThrowIfNegative(definitionId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(totalCost);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(remainingCount);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(baseTickRate);
        if (!hasCalculatedRate)
        {
            throw new ArgumentException("The scheduler rate must be explicitly calculated.", nameof(hasCalculatedRate));
        }
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind));
        }

        if (prototypeConfigurationWord != 0 &&
            (kind != ProductionOrderKind.Product ||
                (uint)prototypeConfigurationWord > ushort.MaxValue ||
                !Prototypes.PrototypeConfiguration.TryFromConfigurationWord(
                    (ushort)prototypeConfigurationWord,
                    out _)))
        {
            throw new ArgumentOutOfRangeException(nameof(prototypeConfigurationWord));
        }

        Id = id;
        PlayerId = playerId;
        ProducerEntityId = producerEntityId;
        Kind = kind;
        DefinitionId = definitionId;
        PrototypeConfigurationWord = prototypeConfigurationWord;
        TargetEntityId = targetEntityId;
        TotalCost = totalCost;
        RemainingCost = totalCost;
        RemainingCount = remainingCount;
        BaseTickRate = baseTickRate;
    }

    /// <summary>
    /// Reconstructs a complete order from validated canonical persistent state.
    /// </summary>
    internal static ProductionOrder Restore(
        Guid id,
        int playerId,
        Guid producerEntityId,
        ProductionOrderKind kind,
        int definitionId,
        Guid? targetEntityId,
        int totalCost,
        int remainingCost,
        int remainingCount,
        int completedCount,
        int progressAccumulator,
        int baseTickRate,
        bool isPaused = false,
        int prototypeConfigurationWord = 0)
    {
        var order = new ProductionOrder(
            id,
            playerId,
            producerEntityId,
            kind,
            definitionId,
            targetEntityId,
            totalCost,
            remainingCount,
            baseTickRate,
            hasCalculatedRate: true,
            prototypeConfigurationWord);
        order.RestoreProgress(
            remainingCost,
            remainingCount,
            completedCount,
            progressAccumulator);
        if (isPaused)
        {
            order.Pause();
        }

        return order;
    }

    /// <summary>
    /// Pauses a building upgrade without refunding its paid resources or losing progress.
    /// </summary>
    internal void Pause()
    {
        if (Kind != ProductionOrderKind.BuildingUpgrade)
        {
            throw new InvalidOperationException("Only building upgrades can be paused.");
        }

        IsPaused = true;
    }

    /// <summary>
    /// Resumes a paused building upgrade at its retained progress.
    /// </summary>
    internal void Resume()
    {
        if (Kind != ProductionOrderKind.BuildingUpgrade || !IsPaused)
        {
            throw new InvalidOperationException("Only a paused building upgrade can be resumed.");
        }

        IsPaused = false;
    }

    /// <summary>
    /// Adds further queued copies to a repeatable unit order.
    /// </summary>
    /// <param name="amount">The positive number of additional copies.</param>
    internal void IncreaseRemainingCount(int amount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);
        RemainingCount = checked(RemainingCount + amount);
    }

    /// <summary>
    /// Removes one queued copy from a repeatable unit order, or ends its continuous production.
    /// </summary>
    /// <returns><see langword="true"/> when no copy remains and the order must be cancelled.</returns>
    internal bool DecreaseRemainingCount()
    {
        RemainingCount = IsContinuous
            ? ProductionSystem.ContinuousStepDownCount
            : RemainingCount - 1;
        return RemainingCount == 0;
    }

    /// <summary>
    /// Adds one effective scheduler increment and pays crossed resource boundaries.
    /// </summary>
    /// <returns><see langword="true"/> when the current copy is fully paid.</returns>
    internal bool AdvancePayment(int effectiveTickRate, PlayerProductionState player)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(effectiveTickRate);
        ArgumentNullException.ThrowIfNull(player);
        if (RemainingCost == 0)
        {
            return true;
        }

        ProgressAccumulator = checked(ProgressAccumulator + effectiveTickRate);
        while (ProgressAccumulator >= ResourceProgressScale && RemainingCost > 0)
        {
            if (!player.TryDebitResource())
            {
                return false;
            }

            ProgressAccumulator -= ResourceProgressScale;
            RemainingCost--;
        }

        return RemainingCost == 0;
    }

    /// <summary>
    /// Completes the current copy and resets the order for a remaining repetition.
    /// </summary>
    /// <returns><see langword="true"/> when another copy remains.</returns>
    internal bool CompleteCurrentCopy()
    {
        if (RemainingCost != 0)
        {
            throw new InvalidOperationException("An unpaid production copy cannot be completed.");
        }

        RemainingCount--;
        CompletedCount++;
        if (RemainingCount == 0)
        {
            return false;
        }

        RemainingCost = TotalCost;
        ProgressAccumulator = 0;
        return true;
    }

    /// <summary>
    /// Restores mutable scheduler state from a canonical snapshot.
    /// </summary>
    internal void RestoreProgress(
        int remainingCost,
        int remainingCount,
        int completedCount,
        int progressAccumulator)
    {
        if ((uint)remainingCost > (uint)TotalCost || remainingCount <= 0 || completedCount < 0 ||
            progressAccumulator < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(remainingCost));
        }

        RemainingCost = remainingCost;
        RemainingCount = remainingCount;
        CompletedCount = completedCount;
        ProgressAccumulator = progressAccumulator;
    }
}
