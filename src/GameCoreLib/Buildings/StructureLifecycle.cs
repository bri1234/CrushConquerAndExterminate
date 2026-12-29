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

namespace GameCoreLib.Buildings;

/// <summary>
/// Advances deterministic structure lifecycle state.
/// </summary>
internal static class StructureLifecycle
{
    /// <summary>
    /// Advances one structure and reports whether it completed removal.
    /// </summary>
    /// <param name="structure">The structure to advance.</param>
    /// <returns>Whether the structure must be removed from the map.</returns>
    internal static bool Advance(StructureEntity structure)
    {
        ArgumentNullException.ThrowIfNull(structure);
        BuildingDefinition definition = BuildingDefinitionCatalog.Get(structure.DefinitionId);
        switch (structure.State)
        {
            case StructureState.Transforming:
                structure.AdvanceStateTick();
                BuildingTransformationAnimation transformation = definition.TransformationAnimation
                    ?? throw new InvalidOperationException(
                        $"Transforming building definition {definition.Id} has no transformation animation.");
                if (transformation.IsComplete(structure.StateElapsedTicks))
                {
                    structure.EnterState(
                        StructureState.Operational,
                        Fixed64.FromRaw(Fixed64.OneRaw));
                }

                return false;

            case StructureState.Constructing:
                if (structure.IsProductionManaged)
                {
                    return false;
                }

                structure.AdvanceStateTick();
                structure.AdvanceConstructionProgress(
                    GetForwardProgress(
                        structure.StateElapsedTicks,
                        definition.ConstructionDurationTicks));
                if (structure.StateElapsedTicks >= definition.ConstructionDurationTicks)
                {
                    structure.EnterState(
                        StructureState.Operational,
                        Fixed64.FromRaw(Fixed64.OneRaw));
                }

                return false;

            case StructureState.Recycling:
                structure.AdvanceStateTick();
                structure.AdvanceRecyclingProgress(GetReverseProgress(
                    structure.StateElapsedTicks,
                    definition.ConstructionDurationTicks));
                return structure.StateElapsedTicks >= definition.ConstructionDurationTicks;

            case StructureState.Destroying:
                structure.AdvanceStateTick();
                return structure.DestructionPhase == DestructionPhase.Complete;

            case StructureState.Operational:
                return false;

            default:
                throw new InvalidOperationException(
                    $"Structure {structure.Id} has unsupported state {structure.State}.");
        }
    }

    /// <summary>
    /// Calculates normalized forward progress for an elapsed tick count.
    /// </summary>
    /// <param name="elapsedTicks">The elapsed ticks.</param>
    /// <param name="durationTicks">The complete duration.</param>
    /// <returns>The normalized construction progress.</returns>
    private static Fixed64 GetForwardProgress(int elapsedTicks, int durationTicks)
    {
        long raw = (long)Math.Min(elapsedTicks, durationTicks) * Fixed64.OneRaw / durationTicks;
        return Fixed64.FromRaw(raw);
    }

    /// <summary>
    /// Calculates normalized reverse progress for an elapsed tick count.
    /// </summary>
    /// <param name="elapsedTicks">The elapsed ticks.</param>
    /// <param name="durationTicks">The complete duration.</param>
    /// <returns>The normalized recycling progress.</returns>
    private static Fixed64 GetReverseProgress(int elapsedTicks, int durationTicks)
    {
        long raw = Fixed64.OneRaw -
            (long)Math.Min(elapsedTicks, durationTicks) * Fixed64.OneRaw / durationTicks;
        return Fixed64.FromRaw(raw);
    }
}
