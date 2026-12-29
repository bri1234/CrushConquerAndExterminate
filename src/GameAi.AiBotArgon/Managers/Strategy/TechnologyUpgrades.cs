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

using GameAi.AiBotArgon.Managers.CampDefense;
using GameAi.AiBotArgon.Managers.Combat;
using GameAi.AiBotArgon.Managers.Production;
using GameAi.AiBotArgon.Managers.Units;
using GameAi.AiBotArgon.Perception;
using GameAi.BuildingPlacement.Common;
using GameCoreLib.Ai;
using GameCoreLib.Combat;
using GameCoreLib.Enums;
using GameCoreLib.Production;
using Microsoft.Xna.Framework;

namespace GameAi.AiBotArgon.Managers.Strategy;

/// <summary>Chooses the next building upgrade after the opening, in <see cref="BudgetClass.Technology"/>.</summary>
/// <remarks>
/// <para>
/// The game runs one upgrade at a time, so there is at most one request. The rules, in this order:
/// </para>
/// <list type="number">
/// <item><description>While an enemy bunker reward is known, the factory level that unlocks a fighter a quarter more
/// valuable against it per cost (<see cref="CampDefenseProductionPlanner.SelectUpgradeAgainstStrong"/>), also while a
/// threat makes production urgent: a reward is usually the threat, and without the level the camp keeps producing
/// infantry that the reward destroys in pairs.</description></item>
/// <item><description>A factory below the highest level of its kind, so that a second factory builds what the first
/// one builds.</description></item>
/// <item><description>The weapons building, when the tower the camp wants next
/// (<see cref="SurplusTowers.WantedTower"/>) needs a higher level.</description></item>
/// <item><description>A factory level that unlocks a fighter with a quarter more strength per cost against the army's
/// expected enemies than any fighter now (<see cref="CampDefenseProductionPlanner.SelectUpgrade"/>).</description></item>
/// <item><description>The power station whose next level pays for itself within 10 min. A level adds 5 % of the base
/// conversion, so it pays off when 5 % of the station's deliveries of the last 5 min, doubled, exceed the
/// price.</description></item>
/// <item><description>Once the army attacked, the vehicle factory level the air raids' aircraft need
/// (<see cref="AirRaid.AircraftLevel"/>). Without this rule no factory reached it: in the first A9 matrix of two
/// against two, Argon's vehicle factories stopped at level 2, and no aircraft was ever ordered.</description></item>
/// </list>
/// <para>
/// The research building is never upgraded: a level saves 20 resources and one second per later upgrade (350 to
/// 330), which pays off only after about 17 upgrades. Apart from the first rule, upgrades wait while a threat makes
/// production urgent, and the resources free in the class have to pay the price. No rule upgrades a building beyond the level the skill allows
/// (<see cref="SkillHandicap.MaximumUpgradeLevel"/>) or the match allows.
/// </para>
/// </remarks>
internal sealed class TechnologyUpgrades : IProductionOrderClient
{
    /// <summary>The extra conversion one power station level adds, in percent of the base.</summary>
    private const int PowerLevelGainPercent = 5;

    /// <summary>How long a power station level has to pay for itself, in multiples of the delivery window.</summary>
    private const int PowerPaybackWindows = 2;

    /// <summary>The highest level the skill level lets these rules reach.</summary>
    private readonly int _maximumLevel;

    /// <summary>The upgrade request not yet carried out, or null.</summary>
    private ProductionRequest? _pendingRequest;

    /// <summary>The request the game accepted, before its order appears among the observations.</summary>
    private Guid? _acceptedRequestId;

    /// <summary>Creates the upgrade rules of one player.</summary>
    /// <param name="maximumLevel">The highest level the skill level lets these rules reach.</param>
    internal TechnologyUpgrades(int maximumLevel)
    {
        _maximumLevel = maximumLevel;
    }

    /// <summary>Requests the next upgrade the rules ask for, and withdraws the request otherwise.</summary>
    /// <param name="context">The current decision.</param>
    /// <param name="camp">The faction's camp buildings.</param>
    /// <param name="deliveries">The recent deliveries of every power station.</param>
    /// <param name="mayUpgrade">Whether no threat makes production urgent.</param>
    /// <param name="goal">The army's attack target or rally, or null.</param>
    /// <param name="wantsAircraft">Whether the army attacked, so that the air raids want their aircraft.</param>
    internal void Update(DecisionContext context, CampBuildingSet camp, PowerDeliveries deliveries, bool mayUpgrade,
        Point? goal, bool wantsAircraft)
    {
        ProductionManager production = context.Manager<ProductionManager>();
        if (_acceptedRequestId is Guid accepted && _pendingRequest?.Id == accepted)
        {
            // The accepted order shows up a few ticks later; until then a new request would pay a level twice.
            _pendingRequest = null;
            _acceptedRequestId = null;
            return;
        }

        AiWorldView world = context.World;
        bool hasResearch = world.OwnStructureObservations.Any(structure =>
            structure.DefinitionId == camp.ResearchBuildingDefinitionId &&
            structure.State == StructureState.Operational);
        bool isRunning = world.OwnOrders.Any(order => order.Kind == ProductionOrderKind.BuildingUpgrade);
        int price = ProductionBudget.UpgradePrice(world);
        int maximumLevel = Math.Min(world.MaximumTechnologyLevel, _maximumLevel);
        EnemyKind[] rewards = KnownRewards(context.WorldModel);
        (AiStructureObservation Target, string Reason)? upgrade =
            hasResearch && !isRunning && production.FreeResources(world, BudgetClass.Technology) >= price
                ? rewards.Length > 0 &&
                  CampDefenseProductionPlanner.SelectUpgradeAgainstStrong(context, rewards, maximumLevel) is { } counter
                    ? (counter.Factory, "a higher factory level unlocks a fighter clearly better against a bunker reward")
                    : mayUpgrade ? Choose(context, camp, deliveries, price, goal, wantsAircraft, maximumLevel) : null
                : null;

        if (_pendingRequest is not null && _pendingRequest.TargetEntityId != upgrade?.Target.Id)
        {
            production.Cancel(_pendingRequest.Id);
            _pendingRequest = null;
        }

        if (upgrade is not { } chosen)
        {
            return;
        }

        if (_pendingRequest is null)
        {
            _pendingRequest = new ProductionRequest(Guid.NewGuid(), ProductionRequestKind.Upgrade,
                chosen.Target.DefinitionId, Class: BudgetClass.Technology, TargetEntityId: chosen.Target.Id);
            world.Decisions.Record(nameof(StrategyManager), "RequestUpgrade", chosen.Reason, _pendingRequest.Id,
                chosen.Target.Id, new Dictionary<string, object?>
                {
                    ["definitionId"] = chosen.Target.DefinitionId,
                    ["level"] = chosen.Target.UpgradeLevel,
                    ["price"] = price,
                });
        }

        production.Submit(_pendingRequest, this);
    }

    /// <summary>Applies the rules in their order.</summary>
    /// <param name="maximumLevel">The highest level an upgrade may reach.</param>
    /// <returns>The building to upgrade and why, or null.</returns>
    private static (AiStructureObservation Target, string Reason)? Choose(DecisionContext context,
        CampBuildingSet camp, PowerDeliveries deliveries, int price, Point? goal, bool wantsAircraft, int maximumLevel)
    {
        AiWorldView world = context.World;
        foreach (int factoryDefinitionId in new[] { camp.VehicleFactoryDefinitionId, camp.InfantryFactoryDefinitionId })
        {
            AiStructureObservation[] factories = Operational(world, factoryDefinitionId);
            if (factories.Length > 1 && factories[0].UpgradeLevel > factories[^1].UpgradeLevel &&
                factories[^1].UpgradeLevel < maximumLevel)
            {
                return (factories[^1], "a factory is below the level of the other one of its kind");
            }
        }

        int tower = SurplusTowers.WantedTower(context, camp);
        AiStructureObservation? weapons = Operational(world, camp.WeaponsBuildingDefinitionId).FirstOrDefault();
        int towerLevel = ProductionDefinitionCatalog.Get(tower).RequiredUpgradeLevel;
        if (weapons is not null && weapons.UpgradeLevel < towerLevel && towerLevel <= maximumLevel)
        {
            return (weapons, "the tower the camp wants next needs a higher weapons level");
        }

        if (CampDefenseProductionPlanner.SelectUpgrade(context,
                ArmyThreats.ExpectedEnemies(context.WorldModel, goal), maximumLevel) is { } factory)
        {
            return (factory.Factory, "a higher factory level unlocks a fighter clearly stronger per cost");
        }

        AiStructureObservation? station = !deliveries.IsWindowFull(world.CurrentTick) ? null
            : Operational(world, camp.PowerStationDefinitionId)
                .Where(candidate => candidate.UpgradeLevel < maximumLevel)
                .OrderByDescending(candidate => deliveries.Delivered(candidate.Id))
                .ThenBy(candidate => candidate.Id)
                .FirstOrDefault();
        if (station is not null && (long)deliveries.Delivered(station.Id) * PowerLevelGainPercent *
            PowerPaybackWindows > (long)price * 100)
        {
            return (station, "the next power station level pays for itself within ten minutes");
        }

        AiStructureObservation? vehicleFactory = Operational(world, camp.VehicleFactoryDefinitionId).FirstOrDefault();
        return wantsAircraft && AirRaid.AircraftLevel(world.Faction) is int level &&
            level <= maximumLevel && vehicleFactory is not null && vehicleFactory.UpgradeLevel < level
                ? (vehicleFactory, "the air raids need a higher vehicle factory level")
                : null;
    }

    /// <summary>Gets the armed enemy ground units the world model knows that no factory produces: bunker rewards.</summary>
    /// <param name="worldModel">The world model with the remembered enemy units.</param>
    /// <returns>One enemy kind per kind of reward.</returns>
    private static EnemyKind[] KnownRewards(WorldModel worldModel) =>
    [
        .. worldModel.EnemyUnits
            .Where(unit => unit.Kind != ProductionProductKind.Aircraft &&
                !ProductionDefinitionCatalog.TryGet(unit.DefinitionId, out _) &&
                CombatDefinitionCatalog.TryGet(unit.DefinitionId, out CombatDefinition? combat) &&
                combat.IsArmed && combat.HasUsableRange)
            .Select(unit => unit.DefinitionId)
            .Distinct()
            .Order()
            .Select(definitionId => new EnemyKind(CombatDefinitionCatalog.Get(definitionId), false, 1)),
    ];

    /// <summary>Gets the operational buildings of a definition, the highest level first.</summary>
    private static AiStructureObservation[] Operational(AiWorldView world, int definitionId) =>
    [
        .. world.OwnStructureObservations
            .Where(structure => structure.DefinitionId == definitionId && structure.State == StructureState.Operational)
            .OrderByDescending(structure => structure.UpgradeLevel)
            .ThenBy(structure => structure.Id),
    ];

    /// <inheritdoc/>
    void IProductionOrderClient.OnCommandResult(Guid requestId, AiCommandResult result)
    {
        if (result.Accepted && _pendingRequest?.Id == requestId)
        {
            _acceptedRequestId = requestId;
        }
    }
}
