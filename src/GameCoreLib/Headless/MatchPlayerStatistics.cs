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
using GameCoreLib.Multiplayer;
using GameCoreLib.Production;
using GameCoreLib.SpriteFiles;

namespace GameCoreLib.Headless;

/// <summary>
/// Summarizes what one player owns at one point of a match.
/// </summary>
/// <param name="PlayerId">The player slot.</param>
/// <param name="Faction">The faction the slot plays.</param>
/// <param name="TeamId">The alliance the slot belongs to.</param>
/// <param name="IsEliminated">Whether the player has lost every unit and structure.</param>
/// <param name="UnitCount">The number of surviving mobile units.</param>
/// <param name="BuildingCount">The number of surviving structures.</param>
/// <param name="Resources">The currently available resource units.</param>
/// <param name="Kills">The entities of other players this player destroyed.</param>
/// <param name="Losses">The own entities this player lost.</param>
/// <param name="FriendlyFireKills">The player's own entities it destroyed.</param>
/// <param name="CrushedLosses">The own units run over rather than shot.</param>
/// <remarks>
/// This is reporting only. Nothing collected here is part of the simulation, and collecting it
/// does not change a single tick. The kill and loss counters are not: they are simulation state
/// and travel in the snapshot, which is what makes them reproducible across a rerun.
/// </remarks>
public readonly record struct MatchPlayerStatistics(
    int PlayerId,
    GameSpriteFaction Faction,
    int TeamId,
    bool IsEliminated,
    int UnitCount,
    int BuildingCount,
    int Resources,
    int Kills,
    int Losses,
    int FriendlyFireKills,
    int CrushedLosses)
{
    /// <summary>
    /// Collects the current situation of every participating player.
    /// </summary>
    /// <param name="state">The state to summarize.</param>
    /// <returns>The per-player summary ordered by player slot.</returns>
    public static IReadOnlyList<MatchPlayerStatistics> Collect(LockstepGameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var unitCounts = new Dictionary<int, int>();
        var buildingCounts = new Dictionary<int, int>();
        foreach (GameEntity entity in state.Map.Entities)
        {
            if (entity is not DamageableEntity { IsDestroyed: false } damageable)
            {
                continue;
            }

            switch (damageable)
            {
                case MobileEntity:
                    unitCounts[damageable.OwnerId] = unitCounts.GetValueOrDefault(damageable.OwnerId) + 1;
                    break;
                case StructureEntity:
                    buildingCounts[damageable.OwnerId] = buildingCounts.GetValueOrDefault(damageable.OwnerId) + 1;
                    break;
            }
        }

        return state.Production.Players.Values
            .OrderBy(player => player.PlayerId)
            .Select(player => Create(state, player, unitCounts, buildingCounts))
            .ToArray();
    }

    /// <summary>
    /// Creates the summary of one player.
    /// </summary>
    /// <param name="state">The state being summarized.</param>
    /// <param name="player">The player's economy state.</param>
    /// <param name="unitCounts">The surviving mobile units per owner.</param>
    /// <param name="buildingCounts">The surviving structures per owner.</param>
    /// <returns>The player's summary.</returns>
    private static MatchPlayerStatistics Create(
        LockstepGameState state,
        PlayerProductionState player,
        IReadOnlyDictionary<int, int> unitCounts,
        IReadOnlyDictionary<int, int> buildingCounts) =>
        new(
            player.PlayerId,
            player.Faction,
            state.Match.Players[player.PlayerId].TeamId,
            state.Match.IsEliminated(player.PlayerId),
            unitCounts.GetValueOrDefault(player.PlayerId),
            buildingCounts.GetValueOrDefault(player.PlayerId),
            player.Resources,
            player.Kills,
            player.Losses,
            player.FriendlyFireKills,
            player.CrushedLosses);
}
