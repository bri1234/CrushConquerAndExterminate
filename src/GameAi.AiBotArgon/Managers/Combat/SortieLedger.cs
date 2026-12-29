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

using GameAi.AiBotArgon.Perception;
using GameCoreLib.Ai;
using GameCoreLib.Ai.Support;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Combat;

/// <summary>Counts the value a sortie destroyed and lost, as far as the player can observe it.</summary>
/// <remarks>
/// The squad's members, those that joined it on the way included, count as lost when the world model reports their
/// loss. An enemy counts as destroyed when the player witnessed its destruction and it stood within
/// <see cref="SquadTargeting.AwarenessRadiusInTiles"/> of the squad's center in an earlier decision of the sortie.
/// Values are catalog prices; a structure without one counts 1000, as the attack decision values it.
/// </remarks>
internal sealed class SortieLedger
{
    /// <summary>The value of a structure that cannot be produced, such as a deployed headquarters.</summary>
    private const int UnpricedStructureValue = 1000;

    /// <summary>The members of the sortie with their prices.</summary>
    private readonly Dictionary<Guid, int> _members = [];

    /// <summary>The enemies seen near the squad with their prices.</summary>
    private readonly Dictionary<Guid, int> _nearEnemies = [];

    /// <summary>The members whose loss was counted.</summary>
    private readonly HashSet<Guid> _lost = [];

    /// <summary>The enemies whose destruction was counted.</summary>
    private readonly HashSet<Guid> _killed = [];

    /// <summary>Gets whether a sortie is being counted.</summary>
    internal bool IsOpen { get; private set; }

    /// <summary>Gets the value the sortie destroyed so far.</summary>
    internal int Killed { get; private set; }

    /// <summary>Gets the value the sortie lost so far.</summary>
    internal int Lost { get; private set; }

    /// <summary>Starts counting a new sortie.</summary>
    internal void Open()
    {
        _members.Clear();
        _nearEnemies.Clear();
        _lost.Clear();
        _killed.Clear();
        Killed = 0;
        Lost = 0;
        IsOpen = true;
    }

    /// <summary>Stops counting; the totals stay readable until the next sortie opens.</summary>
    internal void Close() => IsOpen = false;

    /// <summary>Counts one decision of the sortie.</summary>
    /// <param name="world">The world view of the current decision.</param>
    /// <param name="model">The world model with the losses of the current decision.</param>
    /// <param name="members">The squad's members in the current decision.</param>
    /// <param name="center">The squad's center.</param>
    internal void Observe(AiWorldView world, WorldModel model, IReadOnlyList<AiMobileObservation> members, Point center)
    {
        if (!IsOpen)
        {
            return;
        }

        foreach (AiMobileObservation member in members)
        {
            _members.TryAdd(member.Id, Price(member.DefinitionId, fallback: 0));
        }

        foreach (WorldEvent loss in model.Events.Where(loss => loss.Kind == WorldEventKind.OwnUnitLost))
        {
            if (_members.TryGetValue(loss.EntityId, out int price) && _lost.Add(loss.EntityId))
            {
                Lost += price;
            }
        }

        foreach ((Guid enemyId, int price) in _nearEnemies)
        {
            if (world.ObservedDestroyedEntityIds.Contains(enemyId) && _killed.Add(enemyId))
            {
                Killed += price;
            }
        }

        const int radiusSquared = SquadTargeting.AwarenessRadiusInTiles * SquadTargeting.AwarenessRadiusInTiles;
        foreach (AiMobileObservation enemy in world.VisibleEnemyUnitObservations)
        {
            if (SquadTargeting.SquaredDistance(AiGeometry.GetTile(enemy.Position), center) <= radiusSquared)
            {
                _nearEnemies.TryAdd(enemy.Id, Price(enemy.DefinitionId, fallback: 0));
            }
        }

        foreach (AiStructureObservation enemy in world.VisibleEnemyStructureObservations)
        {
            if (SquadTargeting.SquaredDistance(AiGeometry.GetTile(enemy.Position), center) <= radiusSquared)
            {
                _nearEnemies.TryAdd(enemy.Id, Price(enemy.DefinitionId, UnpricedStructureValue));
            }
        }
    }

    /// <summary>Gets the catalog price of a product, or a fallback for one that cannot be produced.</summary>
    private static int Price(int definitionId, int fallback) =>
        ProductionDefinitionCatalog.TryGet(definitionId, out ProductionDefinition? product) ? product.Cost : fallback;
}
