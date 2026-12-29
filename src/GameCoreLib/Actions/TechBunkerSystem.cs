/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only
*/

using GameCoreLib.Combat;
using GameCoreLib.Entity;
using GameCoreLib.Map;
using GameCoreLib.Navigation;
using GameCoreLib.Production;

namespace GameCoreLib.Actions;

/// <summary>Consumes an entering technician and releases one bunker reward exactly once.</summary>
/// <param name="map">The authoritative map containing technicians and bunkers.</param>
internal sealed class TechBunkerSystem(GameMap map)
{
    private static readonly int[] Rewards = [150, 147, 148, 149, 154, 155];

    /// <summary>Advances bunker entries in a deterministic order after unit movement.</summary>
    internal void AdvanceTick()
    {
        foreach (MobileEntity unit in map.Entities.OfType<MobileEntity>()
            .Where(unit => unit.PendingActionKind == UnitActionKind.RepairBuilding)
            .OrderBy(unit => unit.Id).ToArray())
        {
            if (unit.TargetEntityId is not Guid targetId ||
                !map.TryGetEntity(targetId, out GameEntity? target) || target is not TechBunker bunker)
            {
                continue;
            }

            if (!TechBunkerPolicy.CanEnter(unit, bunker, unit.OwnerId) || unit.BlockedMovementTicks >= 30)
            {
                unit.CancelBuildingRepairEntry();
                continue;
            }

            if (unit.Position != unit.Destination)
            {
                continue;
            }

            if (!unit.RepairEntryOrigin.HasValue)
            {
                unit.BeginBuildingRepairEntry(bunker.Position);
                continue;
            }

            if (bunker.RewardDefinitionId is null)
            {
                bunker.SelectReward(Rewards[bunker.NextRandomBelow(Rewards.Length)]);
            }

            UnitDefinition reward = UnitDefinitionCatalog.Get(bunker.RewardDefinitionId!.Value);
            FixedVector2? position = new UnitSpawnPositionResolver(map)
                .FindNearestFreePosition(reward, TechBunkerPolicy.GetBounds(bunker));
            if (position is not FixedVector2 spawn)
            {
                continue;
            }

            Guid rewardId = CreateRewardId(bunker.Id, unit.OwnerId);
            MobileEntity released = UnitFactory.Create(reward, spawn, unit.OwnerId, rewardId, armorUpgradeLevel: 0);
            map.AddEntity(released);
            bunker.Open(unit.OwnerId);
            map.RemoveEntity(unit);
        }
    }

    /// <summary>Finds a deterministic unused identity in the bunker's reward namespace.</summary>
    private Guid CreateRewardId(Guid bunkerId, int playerId)
    {
        Guid rewardNamespace = DeterministicEntityId.Derive(bunkerId, 0, DeterministicEntityId.RewardSalt);
        for (int index = 0; ; index++)
        {
            Guid candidate = ProductionSystem.CreateProducedEntityId(rewardNamespace, playerId, index);
            if (candidate != Guid.Empty && !map.TryGetEntity(candidate, out _))
            {
                return candidate;
            }
        }
    }
}
