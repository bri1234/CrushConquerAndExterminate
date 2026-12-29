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

using GameCoreLib;
using GameCoreLib.Ai;

namespace GameAi.AiBotArgon.Perception;

/// <summary>
/// Remembers every enemy unit seen until its loss was witnessed or it stayed out of sight for too long.
/// </summary>
/// <remarks>
/// An army that left sight still exists, so forgetting it the moment it disappears would make every
/// retreating enemy look like a victory. A unit is forgotten when its destruction was witnessed, when it
/// deployed into a structure, or after <see cref="ForgetTicks"/> without a sighting: by then it has most
/// likely died out of sight or is hidden where it does not matter. Its position is marked stale as soon as
/// its tile is visible and the unit is not there. A player with full vision knows every unit that exists, so a unit
/// that is not listed any more is gone at once.
/// </remarks>
internal sealed class EnemyUnitMemory
{
    /// <summary>How long an unseen unit still counts toward the enemy's strength: three minutes.</summary>
    internal const int ForgetTicks = 3 * 60 * GameRules.TicksPerSecond;

    private readonly Dictionary<Guid, RememberedUnit> _units = [];

    /// <summary>Gets every remembered enemy unit, in an unspecified but reproducible order.</summary>
    internal IReadOnlyCollection<RememberedUnit> Units => _units.Values;

    /// <summary>Forgets every unit whose owner is no longer an enemy.</summary>
    /// <param name="isEnemy">Tells whether an owner is still an enemy.</param>
    internal void ForgetOwners(Func<int, bool> isEnemy)
    {
        ArgumentNullException.ThrowIfNull(isEnemy);
        foreach (RememberedUnit known in _units.Values.Where(unit => !isEnemy(unit.OwnerId)).ToArray())
        {
            _units.Remove(known.Id);
        }
    }

    /// <summary>Records the visible enemy units and forgets or marks the ones that are not visible.</summary>
    /// <param name="current">The observation of this tick.</param>
    /// <param name="map">The terrain and visibility view of this decision, which is not retained.</param>
    /// <param name="forgetsUnlisted">Whether a unit the observation does not list no longer exists.</param>
    internal void Update(WorldObservation current, AiMapView map, bool forgetsUnlisted)
    {
        foreach (AiMobileObservation unit in current.KnownEnemyUnits)
        {
            _units[unit.Id] = new RememberedUnit(unit.Id, unit.OwnerId, unit.DefinitionId,
                unit.PrototypeConfigurationWord, unit.Kind, unit.Position, unit.HitPoints, unit.ArmorPercent,
                unit.IsAirborne, current.Tick, IsPositionStale: false);
        }

        HashSet<Guid> structureIds = current.KnownEnemyStructures.Select(structure => structure.Id).ToHashSet();
        foreach (RememberedUnit known in _units.Values.ToArray())
        {
            if (known.LastSeenTick == current.Tick)
            {
                continue;
            }

            // A deploying vehicle becomes a structure with the same identifier.
            if (forgetsUnlisted || current.ObservedDestroyedEntityIds.Contains(known.Id) ||
                structureIds.Contains(known.Id) || current.Tick - known.LastSeenTick > ForgetTicks)
            {
                _units.Remove(known.Id);
                continue;
            }

            if (!known.IsPositionStale && WorldModel.IsTileVisible(map, known.Position))
            {
                _units[known.Id] = known with { IsPositionStale = true };
            }
        }
    }
}
