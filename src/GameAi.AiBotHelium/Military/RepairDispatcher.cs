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

using GameAi.AiBotHelium.Economy;
using GameAi.AiBotHelium.Knowledge;
using GameCoreLib.Actions;
using GameCoreLib.Ai;
using GameCoreLib.Buildings;
using GameCoreLib.Enums;

namespace GameAi.AiBotHelium.Military;

/// <summary>Assigns technicians to damaged buildings.</summary>
internal static class RepairDispatcher
{
    /// <summary>The share of 256 below which a building counts as damaged.</summary>
    public const int DamagedShare = 200;

    /// <summary>Sends at most one technician to the building to repair.</summary>
    /// <param name="commands">The command issuer of the decision.</param>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="roles">The role definitions of Helium's faction.</param>
    /// <param name="damage">The hit memory, already updated for the decision.</param>
    /// <param name="oil">The oil chain of the decision.</param>
    public static void Dispatch(AiCommandIssuer commands, Situation situation, HeliumRoles roles, DamageMemory damage, OilSupply oil)
    {
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(situation);
        ArgumentNullException.ThrowIfNull(roles);
        ArgumentNullException.ThrowIfNull(damage);
        ArgumentNullException.ThrowIfNull(oil);

        if (FindTarget(situation, roles, damage, oil) is not Guid targetId)
        {
            return;
        }

        int technicianId = roles.Camp.TechnicianDefinitionId;
        AiMobileObservation[] technicians = situation.OwnUnits
            .Where(unit => unit.DefinitionId == technicianId && unit.HitPoints > 0 && unit.ContainerEntityId is null)
            .OrderBy(unit => unit.Id)
            .ToArray();
        if (technicians.Any(technician => technician.PendingActionKind == UnitActionKind.RepairBuilding &&
                technician.TargetEntityId == targetId))
        {
            return;
        }

        if (technicians.FirstOrDefault(technician => technician.PendingActionKind is null) is { } free &&
            commands.RemainingBudget > 0)
        {
            commands.RepairBuilding(free.Id, targetId);
        }
    }

    /// <summary>Finds the building a technician should repair.</summary>
    /// <param name="situation">The facts of the decision.</param>
    /// <param name="roles">The role definitions of Helium's faction.</param>
    /// <param name="damage">The hit memory, already updated for the decision.</param>
    /// <param name="oil">The oil chain of the decision.</param>
    /// <returns>The target, or null while no building is below 200/256 of its hit points.</returns>
    public static Guid? FindTarget(Situation situation, HeliumRoles roles, DamageMemory damage, OilSupply oil)
    {
        ArgumentNullException.ThrowIfNull(situation);
        ArgumentNullException.ThrowIfNull(roles);
        ArgumentNullException.ThrowIfNull(damage);
        ArgumentNullException.ThrowIfNull(oil);

        AiStructureObservation[] candidates = situation.OwnStructures
            .Where(structure => IsCandidate(structure))
            .OrderBy(structure => structure.Id)
            .ToArray();
        AiStructureObservation? damaged = candidates
            .Where(structure => (long)structure.HitPoints * 256 / Math.Max(structure.MaximumHitPoints, 1) < DamagedShare)
            .OrderBy(structure => (long)structure.HitPoints * 256 / Math.Max(structure.MaximumHitPoints, 1))
            .FirstOrDefault();
        if (damaged is null)
        {
            return null;
        }

        int extractorId = roles.Camp.OilExtractorDefinitionId;
        AiStructureObservation? hit = candidates
            .Where(structure => structure.DefinitionId != extractorId && damage.WasRecentlyHit(structure.Id, situation.CurrentTick))
            .OrderBy(structure => structure.HitPoints)
            .FirstOrDefault();
        if (oil.ThreatenedExtractorId is Guid threatened && candidates.Any(structure => structure.Id == threatened))
        {
            return threatened;
        }

        return hit?.Id ?? damaged.Id;
    }

    /// <summary>Gets whether a technician may repair a structure: a damaged operational building that is not being repaired.</summary>
    /// <param name="structure">The own structure.</param>
    /// <returns>Whether the structure is a candidate; towers and fences never are.</returns>
    private static bool IsCandidate(AiStructureObservation structure) =>
        structure.State == StructureState.Operational &&
        structure.HitPoints > 0 &&
        structure.HitPoints < structure.MaximumHitPoints &&
        structure.ActiveRepairOperationCount == 0 &&
        !DefinitionTraits.IsFence(structure.DefinitionId) &&
        BuildingDefinitionCatalog.TryGet(structure.DefinitionId, out BuildingDefinition? definition) &&
        definition.Family != BuildingFamily.Tower;
}
