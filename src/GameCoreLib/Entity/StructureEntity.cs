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

using GameCoreLib.Enums;
using GameCoreLib.Buildings;

namespace GameCoreLib.Entity;

/// <summary>
/// Provides common state for a stationary, damageable structure.
/// </summary>
public abstract partial class StructureEntity : DamageableEntity
{
    private StructureState _state = StructureState.Operational;
    private Fixed64 _constructionProgress = Fixed64.FromRaw(Fixed64.OneRaw);
    private int _stateElapsedTicks;
    private int _recyclingRefund;

    /// <summary>
    /// Gets the stable source building-definition identifier.
    /// </summary>
    public int DefinitionId
    {
        get;
    }

    /// <summary>
    /// Gets or sets the current lifecycle state of the structure.
    /// </summary>
    public StructureState State
    {
        get => _state;
        set
        {
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The structure state is invalid.");
            }

            _state = value;
            _stateElapsedTicks = 0;
            _recyclingRefund = 0;
        }
    }

    /// <summary>
    /// Gets the number of deterministic simulation ticks elapsed in the current lifecycle state.
    /// </summary>
    public int StateElapsedTicks => _stateElapsedTicks;

    /// <summary>
    /// Gets the resource amount credited when recycling finishes.
    /// </summary>
    public int RecyclingRefund => _recyclingRefund;

    /// <summary>
    /// Gets whether the completed barrier, trap, or other switchable structure is active.
    /// </summary>
    public bool IsActive
    {
        get; private set;
    }

    /// <summary>
    /// Gets whether construction progress is controlled by the production economy.
    /// </summary>
    public bool IsProductionManaged
    {
        get; private set;
    }

    /// <summary>
    /// Gets or sets the normalized construction progress from zero through one.
    /// The value remains available after construction so recycling can resolve the phases
    /// in reverse without storing a visual frame.
    /// </summary>
    public Fixed64 ConstructionProgress
    {
        get => _constructionProgress;
        set
        {
            if (value.RawValue < 0 || value.RawValue > Fixed64.OneRaw)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(value),
                    value,
                    "The construction progress must be between zero and one.");
            }

            _constructionProgress = value;
        }
    }

    /// <summary>
    /// Gets the visual damage band derived from the current hit points.
    /// </summary>
    public StructureDamageState DamageState
    {
        get
        {
            long scaledHitPoints = (long)HitPoints * 3;
            if (scaledHitPoints > (long)MaximumHitPoints * 2)
            {
                return StructureDamageState.Healthy;
            }

            return scaledHitPoints >= MaximumHitPoints
                ? StructureDamageState.Damaged
                : StructureDamageState.Critical;
        }
    }

    /// <summary>
    /// Initializes a structure with full hit points.
    /// </summary>
    /// <param name="position">The initial position in world pixels.</param>
    /// <param name="maximumHitPoints">The positive maximum number of hit points.</param>
    /// <param name="ownerId">The owning player identifier.</param>
    /// <param name="definitionId">The non-negative source building-definition identifier.</param>
    /// <param name="spriteId">The stable CCS sprite identifier.</param>
    protected StructureEntity(
        FixedVector2 position,
        int maximumHitPoints,
        int ownerId,
        int definitionId,
        int spriteId)
        : base(position, maximumHitPoints, ownerId, spriteId)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(definitionId);
        if (BuildingDefinitionCatalog.TryGet(definitionId, out BuildingDefinition? definition) &&
            definition.SpriteId != spriteId)
        {
            throw new ArgumentException(
                $"Building definition {definitionId} requires CCS sprite {definition.SpriteId}.",
                nameof(spriteId));
        }

        DefinitionId = definitionId;
        _readOnlyRepairOperations = _repairOperations.AsReadOnly();
    }

    /// <summary>
    /// Resolves the zero-based construction phase for the current normalized progress.
    /// </summary>
    /// <param name="phaseCount">The positive number of construction phases in the structure definition.</param>
    /// <returns>A phase index between zero and <paramref name="phaseCount"/> minus one.</returns>
    public int GetConstructionPhase(int phaseCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(phaseCount);

        Int128 scaledProgress = (Int128)ConstructionProgress.RawValue * phaseCount;
        int phase = (int)(scaledProgress / Fixed64.OneRaw);
        return Math.Min(phase, phaseCount - 1);
    }

    /// <summary>
    /// Enters a lifecycle state with a defined construction-progress value.
    /// </summary>
    /// <param name="state">The new lifecycle state.</param>
    /// <param name="constructionProgress">The normalized progress associated with the state.</param>
    internal void EnterState(StructureState state, Fixed64 constructionProgress)
    {
        bool startedConstruction = State != StructureState.Constructing &&
            state == StructureState.Constructing;
        State = state;
        ConstructionProgress = constructionProgress;
        if (startedConstruction)
        {
            RestoreDamageState(GetConstructionHitPointCapacity(constructionProgress));
        }
    }

    /// <summary>
    /// Advances construction progress and adds the newly constructed hit-point capacity.
    /// Existing construction damage is retained.
    /// </summary>
    /// <param name="constructionProgress">The new non-decreasing normalized progress.</param>
    internal void AdvanceConstructionProgress(Fixed64 constructionProgress)
    {
        if (State != StructureState.Constructing ||
            constructionProgress < ConstructionProgress)
        {
            throw new InvalidOperationException(
                "Only a constructing structure can advance its construction progress.");
        }

        int previousCapacity = GetConstructionHitPointCapacity(ConstructionProgress);
        int nextCapacity = GetConstructionHitPointCapacity(constructionProgress);
        ConstructionProgress = constructionProgress;
        RestoreHitPoints(nextCapacity - previousCapacity);
    }

    /// <summary>
    /// Advances recycling progress backward and removes the dismantled hit-point capacity.
    /// Existing damage is retained.
    /// </summary>
    /// <param name="constructionProgress">The new non-increasing normalized progress.</param>
    internal void AdvanceRecyclingProgress(Fixed64 constructionProgress)
    {
        if (State != StructureState.Recycling ||
            constructionProgress > ConstructionProgress)
        {
            throw new InvalidOperationException(
                "Only a recycling structure can reduce its construction progress.");
        }

        int previousCapacity = GetConstructionHitPointCapacity(ConstructionProgress);
        int nextCapacity = GetConstructionHitPointCapacity(constructionProgress);
        ConstructionProgress = constructionProgress;
        ApplyDamage(previousCapacity - nextCapacity);
    }

    /// <summary>
    /// Enters recycling at the current construction progress and detaches production control.
    /// </summary>
    /// <param name="stateElapsedTicks">
    /// The reverse-construction timeline offset matching the current progress.
    /// </param>
    /// <param name="recyclingRefund">The non-negative resource amount credited on completion.</param>
    internal void EnterRecyclingState(int stateElapsedTicks, int recyclingRefund)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(stateElapsedTicks);
        ArgumentOutOfRangeException.ThrowIfNegative(recyclingRefund);
        State = StructureState.Recycling;
        _stateElapsedTicks = stateElapsedTicks;
        _recyclingRefund = recyclingRefund;
        IsProductionManaged = false;
    }

    /// <summary>
    /// Converts normalized construction progress to its available hit-point capacity.
    /// </summary>
    /// <param name="constructionProgress">The normalized construction progress.</param>
    /// <returns>The available hit points from zero through the structure maximum.</returns>
    private int GetConstructionHitPointCapacity(Fixed64 constructionProgress)
    {
        Int128 scaledProgress = (Int128)MaximumHitPoints * constructionProgress.RawValue;
        return (int)((scaledProgress + Fixed64.OneRaw - 1) / Fixed64.OneRaw);
    }

    /// <summary>
    /// Advances the elapsed time of the current lifecycle state by one deterministic tick.
    /// </summary>
    internal void AdvanceStateTick()
    {
        _stateElapsedTicks = checked(_stateElapsedTicks + 1);
    }

    /// <summary>
    /// Sets the active state used by switchable completed structures.
    /// </summary>
    /// <param name="active">Whether the structure is active.</param>
    internal void SetActive(bool active)
    {
        IsActive = active;
    }

    /// <summary>
    /// Marks a newly placed construction site as managed by the production economy.
    /// </summary>
    internal void SetProductionManaged(bool productionManaged)
    {
        IsProductionManaged = productionManaged;
    }

    /// <summary>
    /// Restores lifecycle values read from persistent state.
    /// </summary>
    /// <param name="state">The persisted lifecycle state.</param>
    /// <param name="constructionProgress">The persisted normalized construction progress.</param>
    /// <param name="stateElapsedTicks">The persisted elapsed state ticks.</param>
    /// <param name="isActive">The persisted active state.</param>
    /// <param name="isProductionManaged">Whether production controls construction progress.</param>
    /// <param name="recyclingRefund">The persisted resource credit for completed recycling.</param>
    internal void RestoreLifecycleState(
        StructureState state,
        Fixed64 constructionProgress,
        int stateElapsedTicks,
        bool isActive,
        bool isProductionManaged = false,
        int recyclingRefund = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(stateElapsedTicks);
        ArgumentOutOfRangeException.ThrowIfNegative(recyclingRefund);
        if (state != StructureState.Recycling && recyclingRefund != 0)
        {
            throw new ArgumentException(
                "Only a recycling structure can contain a recycling refund.",
                nameof(recyclingRefund));
        }

        State = state;
        ConstructionProgress = constructionProgress;
        _stateElapsedTicks = stateElapsedTicks;
        IsActive = isActive;
        IsProductionManaged = isProductionManaged;
        _recyclingRefund = recyclingRefund;
    }
}
